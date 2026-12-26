using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Ship_Game;
using Ship_Game.AI;
using Ship_Game.AI.Tasks;
using Ship_Game.Fleets;
using Ship_Game.Ships;
using Ship_Game.Universe;
using ResourceManager = Ship_Game.ResourceManager;

namespace UnitTests.Probes;

/// <summary>
/// The probe's ground combat counts for each AI empire, written to ground.tsv and ground_designs.tsv: landing crafts
/// coming in at enemy planets and shot down, against the chance they faced; squads landed on enemy planets; ground
/// fights attacking and defending, won, lost and their length; squads fielded by kind and by design; squads lost on
/// the ground and in the air; wounded squads waiting on their own planets to heal; and the troop strength each
/// invasion asked for against the strength that landed. A build without Saturn's ground combat leaves this file out,
/// and the probe still runs.
/// </summary>
public partial class AiGameProbe
{
    GroundTracker Ground;

    partial void GroundStart(UniverseState u, float stepSeconds) => Ground = new GroundTracker(u, stepSeconds);
    partial void GroundStep() => Ground.OnStep();
    partial void GroundTurn(int turn) => Ground.OnTurn(turn);
    partial void GroundWrite(RunSettings run, string galaxy, string stop, int turns) => Ground.Write(run, galaxy, stop, turns);

    sealed class DesignCount
    {
        public string Body, Design, Source, Kind;
        public int Fielded, Lost;
        public double FieldedStr;
    }

    sealed class GroundStats
    {
        public Empire E;
        public int TurnsAlive;
        public int Crafts, ShotDown, Landed;
        public double ExpectedShotDown;
        public int Attacks, AttacksWon, Defenses, DefensesWon;
        public double AttackSeconds, DefenseSeconds;
        public int Fielded, Soldiers, GroundVehicles, Airborne, RaceDesigns, Automatic, Premade, OtherDesigns;
        public double FieldedStr, TypicalStr;
        public int LostGround, LostAir;
        public double LostGroundStr, LostAirStr;
        public int HealWaits, HealWaitTurns, Waiting;
        public int Invasions, InvasionsLanded, InvasionsWon, InvasionSquads;
        public double AskedStr, LandedStr;
        public readonly Dictionary<string, DesignCount> Designs = new();
    }

    sealed class SquadInfo
    {
        public GroundStats Owner;
        public float Strength;
        public DesignCount Design;
        public int SeenTurn;
        public int WoundedSince = -1;
        public Planet LandedOn;
    }

    sealed class ApproachInfo
    {
        public GroundStats Owner;
        public MilitaryTask Task;
        public Troop[] Aboard;
        public bool Landed, Hit;
        public int SeenStep;
    }

    sealed class FightInfo
    {
        public Empire StartOwner;
        public int StartStep;
        public readonly HashSet<Empire> Sides = new();
    }

    sealed class InvasionInfo
    {
        public GroundStats Owner;
        public MilitaryTask Task;
        public Planet Target;
        public int Asked, LandedSquads;
        public double LandedStr;
        public bool Won;
    }

    sealed class GroundTracker
    {
        static readonly object Seen = new();

        readonly UniverseState U;
        readonly float StepSeconds;
        readonly GroundStats[] Stats;
        readonly Dictionary<Troop, SquadInfo> Squads = new();
        readonly ConditionalWeakTable<Troop, object> FieldedOnce = new();
        readonly Dictionary<FieldApproach, ApproachInfo> Approaches = new();
        readonly Dictionary<Planet, FightInfo> Fights = new();
        readonly Dictionary<(MilitaryTask, Planet), InvasionInfo> Invasions = new();
        readonly HashSet<MilitaryTask> TasksAlive = new();
        readonly Dictionary<Ship, MilitaryTask> LandingFor = new();
        int Step, Turn;

        public GroundTracker(UniverseState u, float stepSeconds)
        {
            U = u;
            StepSeconds = stepSeconds;
            var stats = new List<GroundStats>();
            foreach (Empire e in u.MajorEmpires)
                if (!e.isPlayer)
                    stats.Add(new GroundStats { E = e });
            Stats = stats.ToArray();
        }

        GroundStats StatsOf(Empire e)
        {
            for (int i = 0; i < Stats.Length; ++i)
                if (Stats[i].E == e)
                    return Stats[i];
            return null;
        }

        static string KindOf(Troop troop) => troop.MountKind switch
        {
            GroundMount.Infantry => "soldiers",
            GroundMount.GroundVehicle => "ground",
            _ => "airborne",
        };

        // a race design from GroundUnitsDesigns, the empire's automatic design, the body's premade design or none
        static string SourceOf(Troop troop)
        {
            if (troop.Design == null)
                return "none";
            if (!ResourceManager.GetTroopDesign(troop.Design, out TroopDesign design))
                return "automatic";
            return design.IsAIDesign ? "race" : design.IsPremade ? "premade" : design.IsPlayerDesign ? "player" : "other";
        }

        static DesignCount DesignOf(GroundStats owner, Troop troop)
        {
            string design = troop.Design ?? "-";
            string key = troop.Name + "|" + design;
            if (!owner.Designs.TryGetValue(key, out DesignCount count))
                owner.Designs[key] = count = new DesignCount
                {
                    Body = troop.Name, Design = design, Source = SourceOf(troop), Kind = KindOf(troop),
                };
            return count;
        }

        SquadInfo SquadOf(Troop troop)
        {
            if (Squads.TryGetValue(troop, out SquadInfo squad))
            {
                squad.SeenTurn = Turn;
                return squad;
            }
            GroundStats owner = StatsOf(troop.Loyalty);
            if (owner == null)
                return null;
            squad = new SquadInfo
            {
                Owner = owner, Strength = troop.ActualStrengthMax, Design = DesignOf(owner, troop), SeenTurn = Turn,
            };
            Squads[troop] = squad;
            return squad;
        }

        public void OnStep()
        {
            ++Step;
            NoteTroopShipsSent();
            IReadOnlyList<Planet> planets = U.Planets;
            for (int i = 0; i < planets.Count; ++i)
            {
                Planet p = planets[i];
                GroundField field = p.Troops.Field;
                FightInfo fight = null;
                if (field.Fighting)
                {
                    if (!Fights.TryGetValue(p, out fight))
                        Fights[p] = fight = new FightInfo { StartOwner = p.Owner, StartStep = Step };
                    ScanFight(p, fight);
                }
                else if (Fights.Remove(p, out FightInfo ended))
                {
                    EndFight(p, ended);
                }
                if (field.Approaches is { } approaches)
                    ScanApproaches(p, approaches, fight);
            }
        }

        // a fleet lets go of a troop ship once it starts landing, so the task that sent it is noted while it flies in
        void NoteTroopShipsSent()
        {
            for (int s = 0; s < Stats.Length; ++s)
            {
                Empire e = Stats[s].E;
                if (e.IsDefeated)
                    continue;
                foreach (Fleet fleet in e.ActiveFleets)
                {
                    if (fleet.FleetTask is not { } task)
                        continue;
                    for (int i = 0; i < fleet.Ships.Count; ++i)
                        if (fleet.Ships[i] is { IsTroopShip: true } ship && ship.AI.State == AIState.AssaultPlanet)
                            LandingFor[ship] = task;
                }
            }
        }

        MilitaryTask TaskOf(Ship ship)
            => ship == null ? null : LandingFor.TryGetValue(ship, out MilitaryTask task) ? task : ship.Fleet?.FleetTask;

        void ForgetTroopShipsGone()
        {
            List<Ship> gone = null;
            foreach (KeyValuePair<Ship, MilitaryTask> kv in LandingFor)
                if (!kv.Key.Active || !kv.Key.IsLanding && kv.Key.AI.State != AIState.AssaultPlanet)
                    (gone ??= new()).Add(kv.Key);
            if (gone != null)
                for (int i = 0; i < gone.Count; ++i)
                    LandingFor.Remove(gone[i]);
        }

        void ScanFight(Planet p, FightInfo fight)
        {
            Troop[] troops = p.Troops.TroopsSafeToRead(out int count);
            for (int i = 0; i < count; ++i)
            {
                Troop troop = troops[i];
                if (troop?.Units == null || troop.IsDead)
                    continue;
                fight.Sides.Add(troop.Loyalty);
                if (SquadOf(troop) is { } squad && !FieldedOnce.TryGetValue(troop, out _))
                {
                    FieldedOnce.Add(troop, Seen);
                    Field(squad, troop);
                }
            }
        }

        static void Field(SquadInfo squad, Troop troop)
        {
            GroundStats s = squad.Owner;
            ++s.Fielded;
            s.FieldedStr += squad.Strength;
            ++squad.Design.Fielded;
            squad.Design.FieldedStr += squad.Strength;
            switch (troop.MountKind)
            {
                case GroundMount.Infantry: ++s.Soldiers; break;
                case GroundMount.GroundVehicle: ++s.GroundVehicles; break;
                default: ++s.Airborne; break;
            }
            switch (squad.Design.Source)
            {
                case "race": ++s.RaceDesigns; break;
                case "automatic": ++s.Automatic; break;
                case "premade": ++s.Premade; break;
                default: ++s.OtherDesigns; break;
            }
        }

        void EndFight(Planet p, FightInfo fight)
        {
            Empire start = fight.StartOwner;
            if (start == null)
                return;
            fight.Sides.Add(start);
            double seconds = (Step - fight.StartStep) * (double)StepSeconds;
            Empire now = p.Owner;
            foreach (Empire e in fight.Sides)
            {
                if (StatsOf(e) is not { } s)
                    continue;
                if (e == start || e.IsAlliedWith(start))
                {
                    ++s.Defenses;
                    s.DefenseSeconds += seconds;
                    if (now == start)
                        ++s.DefensesWon;
                }
                else
                {
                    ++s.Attacks;
                    s.AttackSeconds += seconds;
                    if (now != null && now != start && (now == e || now.IsAlliedWith(e)))
                        ++s.AttacksWon;
                }
            }
        }

        void ScanApproaches(Planet p, FieldApproach[] approaches, FightInfo fight)
        {
            for (int i = 0; i < approaches.Length; ++i)
            {
                FieldApproach approach = approaches[i];
                if (approach?.Squad == null || !approach.Hostile)
                    continue;
                if (fight != null && approach.Loyalty != null)
                    fight.Sides.Add(approach.Loyalty);
                if (!Approaches.TryGetValue(approach, out ApproachInfo info))
                    Approaches[approach] = info = FirstSeen(p, approach);
                info.SeenStep = Step;
                if (info.Owner == null)
                    continue;

                if (approach.Hit && !info.Hit)
                {
                    info.Hit = true;
                    ++info.Owner.ShotDown;
                    for (int t = 0; t < info.Aboard.Length; ++t)
                        LostInTheAir(info.Aboard[t]);
                }
                else if (approach.Landed && !approach.Hit && !info.Landed)
                {
                    info.Landed = true;
                    for (int t = 0; t < info.Aboard.Length; ++t)
                        if (info.Aboard[t].HostPlanet == p)
                            LandedOnEnemy(info.Aboard[t], p, info.Task);
                }
            }
        }

        ApproachInfo FirstSeen(Planet p, FieldApproach approach)
        {
            var info = new ApproachInfo { Aboard = System.Array.Empty<Troop>() };
            GroundStats owner = StatsOf(approach.Squad.Loyalty);
            if (owner == null || p.Owner == null)
                return info;
            info.Owner = owner;
            Ship craft = approach.Craft;
            info.Task = TaskOf(craft) ?? TaskOf(craft?.Mothership);
            ++owner.Crafts;
            owner.ExpectedShotDown += AirDefense.ChanceAgainst(p, approach.Squad, approach.Craft) / 100.0;
            IReadOnlyList<Troop> aboard = approach.Craft?.GetOurTroops();
            if (aboard == null || aboard.Count == 0)
            {
                info.Aboard = new[] { approach.Squad };
                return info;
            }
            info.Aboard = new Troop[aboard.Count];
            for (int i = 0; i < aboard.Count; ++i)
                info.Aboard[i] = aboard[i];
            return info;
        }

        void LostInTheAir(Troop troop)
        {
            if (troop == null || StatsOf(troop.Loyalty) is not { } s)
                return;
            Squads.Remove(troop);
            ++s.LostAir;
            s.LostAirStr += troop.ActualStrengthMax;
            ++DesignOf(s, troop).Lost;
        }

        // the invasion of the task that sent the craft, or failing that any of the empire's invasions of the planet
        void LandedOnEnemy(Troop troop, Planet p, MilitaryTask task)
        {
            if (SquadOf(troop) is not { } squad || squad.LandedOn == p)
                return;
            squad.LandedOn = p;
            ++squad.Owner.Landed;
            InvasionInfo invasion = null;
            if (task != null && !Invasions.TryGetValue((task, p), out invasion) && task.TargetPlanet == p)
                invasion = Track(task, squad.Owner);
            if (invasion == null)
            {
                foreach (InvasionInfo other in Invasions.Values)
                {
                    if (other.Owner == squad.Owner && other.Target == p)
                    {
                        invasion = other;
                        break;
                    }
                }
            }
            if (invasion == null)
                return;
            ++invasion.LandedSquads;
            invasion.LandedStr += squad.Strength;
        }

        // one invasion per planet a task asks troops for, open while the task lives: its fleet moves on before a planet falls
        InvasionInfo Track(MilitaryTask task, GroundStats owner)
        {
            Planet target = task.TargetPlanet;
            if (target == null)
                return null;
            if (!Invasions.TryGetValue((task, target), out InvasionInfo invasion))
            {
                if (task.NeededTroopStrength <= 0)
                    return null;
                Invasions[(task, target)] = invasion = new InvasionInfo { Owner = owner, Task = task, Target = target };
            }
            if (invasion.LandedSquads == 0 && task.NeededTroopStrength > 0)
                invasion.Asked = task.NeededTroopStrength;
            return invasion;
        }

        public void OnTurn(int turn)
        {
            Turn = turn;
            IReadOnlyList<Planet> planets = U.Planets;
            for (int i = 0; i < planets.Count; ++i)
            {
                Planet p = planets[i];
                bool fighting = p.Troops.Field.Fighting;
                Troop[] troops = p.Troops.TroopsSafeToRead(out int count);
                for (int t = 0; t < count; ++t)
                {
                    Troop troop = troops[t];
                    if (troop != null && !troop.IsDead && SquadOf(troop) is { } squad)
                        WaitToHeal(squad, troop, p, fighting, turn);
                }
            }
            CountSquadsGone();

            for (int i = 0; i < Stats.Length; ++i)
            {
                GroundStats s = Stats[i];
                if (s.E.IsDefeated)
                    continue;
                ++s.TurnsAlive;
                s.TypicalStr += s.E.GetTypicalTroopStrength();
            }
            CountInvasions();
            ForgetApproachesGone();
            ForgetTroopShipsGone();
        }

        // a wounded squad on its own planet out of a fight, which the AI does not launch until it is healed
        static void WaitToHeal(SquadInfo squad, Troop troop, Planet p, bool fighting, int turn)
        {
            bool home = p.Owner == troop.Loyalty && !fighting;
            if (home && troop.IsWounded)
            {
                if (squad.WoundedSince < 0)
                    squad.WoundedSince = turn;
                ++squad.Owner.Waiting;
            }
            else if (squad.WoundedSince >= 0)
            {
                if (home)
                {
                    ++squad.Owner.HealWaits;
                    squad.Owner.HealWaitTurns += turn - squad.WoundedSince;
                }
                squad.WoundedSince = -1;
            }
        }

        void CountSquadsGone()
        {
            List<Troop> gone = null;
            foreach (KeyValuePair<Troop, SquadInfo> kv in Squads)
            {
                if (kv.Value.SeenTurn == Turn)
                    continue;
                (gone ??= new()).Add(kv.Key);
                if (!kv.Key.IsDead)
                    continue;
                SquadInfo squad = kv.Value;
                ++squad.Owner.LostGround;
                squad.Owner.LostGroundStr += squad.Strength;
                ++squad.Design.Lost;
            }
            if (gone != null)
                for (int i = 0; i < gone.Count; ++i)
                    Squads.Remove(gone[i]);
        }

        void CountInvasions()
        {
            TasksAlive.Clear();
            for (int s = 0; s < Stats.Length; ++s)
            {
                GroundStats stats = Stats[s];
                if (stats.E.IsDefeated)
                    continue;
                IReadOnlyList<MilitaryTask> tasks = stats.E.AI.GetTasks();
                for (int i = 0; i < tasks.Count; ++i)
                {
                    TasksAlive.Add(tasks[i]);
                    Track(tasks[i], stats);
                }
            }

            List<(MilitaryTask, Planet)> ended = null;
            foreach (KeyValuePair<(MilitaryTask, Planet), InvasionInfo> kv in Invasions)
            {
                InvasionInfo invasion = kv.Value;
                if (invasion.Target.Owner == invasion.Owner.E)
                    invasion.Won = true;
                if (TasksAlive.Contains(invasion.Task)
                    || invasion.LandedSquads > 0 && !invasion.Won && StillFought(invasion.Target))
                    continue;
                (ended ??= new()).Add(kv.Key);
                EndInvasion(invasion);
            }
            if (ended != null)
                for (int i = 0; i < ended.Count; ++i)
                    Invasions.Remove(ended[i]);
        }

        // the AI ends an invasion's task once its troops are down, while they may still take the planet
        static bool StillFought(Planet p) => p.Troops.Field.Fighting || p.Troops.Field.Approaches != null;

        static void EndInvasion(InvasionInfo invasion)
        {
            GroundStats s = invasion.Owner;
            ++s.Invasions;
            if (invasion.LandedSquads == 0)
                return;
            ++s.InvasionsLanded;
            s.InvasionSquads += invasion.LandedSquads;
            s.AskedStr += invasion.Asked;
            s.LandedStr += invasion.LandedStr;
            if (invasion.Won || invasion.Target.Owner == s.E)
                ++s.InvasionsWon;
        }

        void ForgetApproachesGone()
        {
            List<FieldApproach> gone = null;
            foreach (KeyValuePair<FieldApproach, ApproachInfo> kv in Approaches)
                if (kv.Value.SeenStep != Step)
                    (gone ??= new()).Add(kv.Key);
            if (gone != null)
                for (int i = 0; i < gone.Count; ++i)
                    Approaches.Remove(gone[i]);
        }

        public const string SummaryHeader =
            "arm\tgalaxy\tstop\tturns\tempire\tcrafts\tshot_down\texpected_shot_down\tlanded" +
            "\tattacks\tattacks_won\tattacks_lost\tattack_seconds\tdefenses\tdefenses_won\tdefenses_lost\tdefense_seconds" +
            "\tfielded\tsoldiers\tground_vehicles\tairborne\trace_designs\tautomatic\tpremade\tother_designs" +
            "\tfielded_str_total\ttypical_str_avg\tlost_ground\tlost_ground_str\tlost_air\tlost_air_str" +
            "\theal_waits\theal_wait_turns_total\twaiting_avg\tinvasions\tinvasions_landed\tinvasions_won\tinvasion_squads\tasked_str\tlanded_str";

        public const string DesignsHeader =
            "arm\tgalaxy\tempire\tbody\tdesign\tsource\tkind\tfielded\tlost\tfielded_str_avg";

        public void Write(RunSettings run, string galaxy, string stop, int turns)
        {
            foreach (InvasionInfo invasion in Invasions.Values)
                EndInvasion(invasion);
            Invasions.Clear();

            foreach (GroundStats s in Stats)
            {
                double alive = System.Math.Max(1, s.TurnsAlive);
                Append(run.PathOf("ground.tsv"), SummaryHeader,
                    $"{run.Arm}\t{galaxy}\t{stop}\t{turns}\t{s.E.Name}\t{s.Crafts}\t{s.ShotDown}\t{F(s.ExpectedShotDown)}\t{s.Landed}" +
                    $"\t{s.Attacks}\t{s.AttacksWon}\t{s.Attacks - s.AttacksWon}\t{F(s.AttackSeconds)}" +
                    $"\t{s.Defenses}\t{s.DefensesWon}\t{s.Defenses - s.DefensesWon}\t{F(s.DefenseSeconds)}" +
                    $"\t{s.Fielded}\t{s.Soldiers}\t{s.GroundVehicles}\t{s.Airborne}" +
                    $"\t{s.RaceDesigns}\t{s.Automatic}\t{s.Premade}\t{s.OtherDesigns}" +
                    $"\t{F(s.FieldedStr)}\t{F(s.TypicalStr / alive)}\t{s.LostGround}\t{F(s.LostGroundStr)}\t{s.LostAir}\t{F(s.LostAirStr)}" +
                    $"\t{s.HealWaits}\t{s.HealWaitTurns}\t{F(s.Waiting / alive)}" +
                    $"\t{s.Invasions}\t{s.InvasionsLanded}\t{s.InvasionsWon}\t{s.InvasionSquads}\t{F(s.AskedStr)}\t{F(s.LandedStr)}");

                foreach (DesignCount d in s.Designs.Values)
                {
                    if (d.Fielded == 0 && d.Lost == 0)
                        continue;
                    Append(run.PathOf("ground_designs.tsv"), DesignsHeader,
                        $"{run.Arm}\t{galaxy}\t{s.E.Name}\t{d.Body}\t{OneLine(d.Design)}\t{d.Source}\t{d.Kind}" +
                        $"\t{d.Fielded}\t{d.Lost}\t{F(d.Fielded > 0 ? d.FieldedStr / d.Fielded : 0)}");
                }
            }
        }
    }
}
