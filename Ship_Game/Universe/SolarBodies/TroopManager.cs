using Ship_Game.Gameplay;
using System;
using System.Linq;
using SDGraphics;
using SDUtils;
using Ship_Game.GameScreens.DiplomacyScreen;
using Ship_Game.Data.Serialization;
using System.Collections.Generic;
using Ship_Game.Utils;

// ReSharper disable once CheckNamespace
namespace Ship_Game
{
    [StarDataType]
    public class TroopManager // Refactored by Fat Bastard. Feb 6, 2019
    {
        public const int MaxSquadsASide = 35;

        [StarData] readonly Planet Ground;
        [StarData] readonly Array<Troop> TroopsHere = new();
        [StarData] public readonly GroundField Field = new();

        // optimized bit-set for which faction troops are present here
        [StarData] SmallBitSet FactionTroopsPresentHere;

        Empire Owner => Ground.Owner;
        public int Count => TroopsHere.Count;

        public bool RecentCombat => InCombatTimer > 0f && ForeignTroopHere(Owner);
        bool NoTroopsOnPlanet  => TroopsHere.IsEmpty;

        internal Array<Troop> FieldTroops => TroopsHere;

        public Troop[] TroopsSafeToRead(out int count)
        {
            Troop[] items = TroopsHere.GetInternalArrayItems();
            count = Math.Min(TroopsHere.Count, items.Length);
            return items;
        }

        Array<PlanetGridSquare> TilesList => Ground.TilesList;
        SolarSystem ParentSystem => Ground.System;

        // TODO: refactor these getters
        public bool WeAreInvadingHere(Empire us) => Ground.Owner != us && WeHaveTroopsHere(us);
        public bool MightBeAWarZone(Empire us) => RecentCombat || Ground.SpaceCombatNearPlanet || ForeignTroopHere(us);
        public float OwnerTroopStrength
        {
            get
            {
                lock (TroopsHere)
                    return TroopsHere.Sum(troop => troop.Loyalty == Owner ? troop.Strength : 0);
            }
        }

        public int NumDefendingTroopCount => NumTroopsHere(Owner);

        public int NumTroopsCanLaunchFor(Empire empire)
        {
            lock (TroopsHere)
                return TroopsHere.Count(t => t.Loyalty == empire && t.CanLaunch);
        }

        public int NumBoardersCanLaunchFor(Empire empire)
        {
            int boarders = 0;
            lock (TroopsHere)
            {
                for (int i = 0; i < TroopsHere.Count; ++i)
                    if (TroopsHere[i] is { CanBoard: true, CanLaunch: true } troop && troop.Loyalty == empire)
                        ++boarders;
            }
            return boarders;
        }

        [StarData]  float InCombatTimer;
        [StarData]  float GroundTurnTimer;
        int NumInvadersLast;
        bool Init = true; // Force initial timers update in case of combat when the class is created

        public float SecondsToNextTurn => Math.Max(GroundTurnTimer, 0f);
        public int WholeSecondsToNextTurn => (int)Math.Ceiling(SecondsToNextTurn);

        public void SetInCombat(float timer = 1)
        {
            InCombatTimer = timer;
        }

        [StarDataConstructor] TroopManager() {}

        public TroopManager(Planet planet)
        {
            Ground = planet;
        }

        public void SettleShields()
        {
            lock (TroopsHere)
            {
                for (int i = 0; i < TroopsHere.Count; ++i)
                    TroopsHere[i].SettleShields();
            }
        }

        #region Troop List Add/Remove

        public bool Contains(Troop troop) // troop exists here?
        {
            return TroopsHere.ContainsRef(troop);
        }

        public void AddTroop(Troop troop)
        {
            lock (TroopsHere)
            {
                if (TroopsHere.AddUniqueRef(troop))
                {
                    FactionTroopsPresentHere.Set(troop.Loyalty.Id);
                    GroundFight.OnTroopEntered(Ground, troop);
                }
            }
        }

        // quiet: caller knows the troop may already be gone (concurrent removal race) and
        // doesn't want this surfaced to Sentry. Used by Troop.LaunchToSpace where parallel
        // ship updates can pick the same launchable troop.
        public bool TryRemoveTroop(Troop troop, bool quiet = false)
        {
            lock (TroopsHere)
            {
                // not using RemoveSwapLast since the order of troop is important for allied invasion
                if (TroopsHere.Remove(troop))
                {
                    troop.ShownTile = null;
                    GroundFight.ClearFightState(troop);
                    UpdateFactionTroopsPresentHere(troop.Loyalty);
                    return true;
                }

                if (!quiet)
                    Log.Error($"Could not remove troop {troop} on planet {Ground.Name}");
                return false;
            }
        }

        // quiet: UniverseObjectManager.UpdateAllShips runs ship updates in parallel, so two
        // ships' ProcessResupply → GetTroopShipForRebase calls can pick the same launchable
        // troop from the same planet. The loser hits TryRemoveTroop after the winner already
        // removed it — benign (caller gets null, retries next tick) but used to spam Sentry.
        public bool TryRemoveTroopToLaunch(Troop troop)
        {
            lock (TroopsHere)
            {
                if (InFight(troop))
                    return false;
                return TryRemoveTroop(troop, quiet: true);
            }
        }

        public bool AnyFight => ForeignTroopHere(Owner) && GroundFight.HasFight(Ground);

        public bool FightsOnlyBetween(Empire a, Empire b) => GroundFight.IsOnlyBetween(Ground, a, b);

        public bool InFight(Troop troop)
        {
            if (!ForeignTroopHere(Owner))
                return false;
            return GroundFight.Fights(Ground, troop);
        }

        public void UpdateFactionTroopsPresentHere(Empire empire)
        {
            bool anyLeftHere = WeHaveTroopsHereUncached(empire);
            FactionTroopsPresentHere.SetValue(empire.Id, anyLeftHere);
        }

        #endregion

        public void Update(FixedSimTime timeStep)
        {
            if (Ground.Universe.Paused) 
                return;

            if (Init)
                ChangeLoyaltyAbsorbed();

            bool turn = UpdateGroundTurn(timeStep);
            if (turn)
                LaunchSquadsOverRoom();
            bool startCombatTimer = turn && MakeCombatDecisions();
            if (InCombatTimer > 0 || Init || startCombatTimer)
            {
                InCombatTimer -= timeStep.FixedTime;
                ResolvePlanetaryBattle(timeStep, ref startCombatTimer);
                CheckCombatBuildings(ref startCombatTimer);
                DoTroopTimers(timeStep, ref startCombatTimer);
                Init = false;
            }

            if (startCombatTimer) // continue the setting the timer until nothing needs update
                SetInCombat();
        }

        bool UpdateGroundTurn(FixedSimTime timeStep)
        {
            GroundTurnTimer -= timeStep.FixedTime;
            if (GroundTurnTimer > 0f)
                return false;

            GroundTurnTimer = Ground.Universe.P.TurnTimer;
            lock (TroopsHere)
            {
                for (int i = 0; i < TroopsHere.Count; ++i)
                    TroopsHere[i].LandedThisTurn = false;
            }
            return true;
        }

        void LaunchSquadsOverRoom()
        {
            int buildings = GroundFight.CombatBuildings(Ground);
            if (Owner == null || TroopsHere.Count + buildings <= MaxSquadsASide)
                return;
            Troop[] troops;
            lock (TroopsHere)
                troops = TroopsHere.ToArray();
            int over = buildings - MaxSquadsASide;
            for (int i = 0; i < troops.Length; ++i)
                if (GroundFight.OnOwnersSide(troops[i], Ground))
                    ++over;
            if (over <= 0 || GroundFight.HasFight(Ground))
                return;

            for (int i = troops.Length - 1; i >= 0 && over > 0; --i)
                if (troops[i].Loyalty == Owner && troops[i].Launch(forceLaunch: true) != null)
                    --over;
            for (int i = troops.Length - 1; i >= 0 && over > 0; --i)
                if (troops[i].Loyalty != Owner && GroundFight.OnOwnersSide(troops[i], Ground)
                    && troops[i].Launch(forceLaunch: true) != null)
                    --over;
        }

        bool MakeCombatDecisions()
        {
            if (NoTroopsOnPlanet || !ForeignTroopHere(Owner) && !Ground.EventsOnTiles())
                return false;

            if (!GroundFight.HasFight(Ground))
                TriggerEvents();
            return true;
        }

        void TriggerEvents()
        {
            Troop[] troops;
            lock (TroopsHere)
                troops = TroopsHere.ToArray();

            for (int i = 0; i < TilesList.Count; ++i)
            {
                PlanetGridSquare tile = TilesList[i];
                if (!tile.EventOnTile)
                    continue;
                for (int t = 0; t < troops.Length; ++t)
                {
                    Troop troop = troops[t];
                    if (!troop.IsDead && IsEventTarget(tile, troop.Loyalty))
                    {
                        tile.CheckAndTriggerEvent(Ground, troop.Loyalty);
                        if (GroundFight.HasFight(Ground))
                            return;
                        break;
                    }
                }
            }
        }

        // This is a workaround to solve troop loyalties not changed from some reason after federation on some planets.
        // It runs only after a save is loaded
        // To reproduce - need a before federation save
        void ChangeLoyaltyAbsorbed()
        {
            foreach (Troop t in TroopsHere)
            {
                if (t.Loyalty.data.AbsorbedBy.NotEmpty())
                    t.ChangeLoyalty(Ground.Universe.GetEmpireByName(t.Loyalty.data.AbsorbedBy));
            }
        }

        internal bool IsEventTarget(PlanetGridSquare tile, Empire us)
        {
            // Events will not be targeted if there is a space battle near the planet, since its
            // useless to potentially recover damaged ships right into battle.
            return tile.EventOnTile && !Ground.SpaceCombatNearPlanet && !us.IsFaction // factions wont explore events
                && (!tile.IsCrashSiteActive || Owner == null || Owner == us);
        }

        bool InvadersWon(out Empire newOwner)
        {
            newOwner = null;
            if (Owner == null || GroundFight.AnyCombatBuilding(Ground))
                return false;

            lock (TroopsHere)
            {
                bool invaders = false;
                for (int i = 0; i < TroopsHere.Count; ++i)
                {
                    Troop troop = TroopsHere[i];
                    if (troop.IsDead)
                        continue;
                    if (troop.Loyalty == Owner)
                        return false;
                    if (GroundFight.AtWar(troop.Loyalty, Owner))
                        invaders = true;
                }
                if (!invaders)
                    return false;

                for (int i = 0; i < TroopsHere.Count; ++i)
                {
                    if (TroopsHere[i].IsDead)
                        continue;
                    for (int j = i + 1; j < TroopsHere.Count; ++j)
                        if (!TroopsHere[j].IsDead && GroundFight.AreHostile(TroopsHere[i], TroopsHere[j]))
                            return false;
                }

                int most = 0;
                for (int i = 0; i < TroopsHere.Count; ++i)
                {
                    Empire empire = TroopsHere[i].Loyalty;
                    if (GroundFight.AtWar(empire, Owner))
                        most = Math.Max(most, NumTroopsHere(empire));
                }

                for (int i = 0; i < TroopsHere.Count; ++i)
                {
                    Empire empire = TroopsHere[i].Loyalty;
                    if (GroundFight.AtWar(empire, Owner) && NumTroopsHere(empire) == most)
                    {
                        newOwner = empire;
                        return true;
                    }
                }
            }
            return false;
        }

        private void CheckCombatBuildings(ref bool startCombatTimer)
        {
            if (Ground.NumBuildings == 0 || Owner == null || !ForeignTroopHere(Owner))
                return;

            foreach (Building b in Ground.Buildings)
            {
                if (b.IsAttackable)
                {
                    startCombatTimer = true;
                    return;
                }
            }
        }

        private void DoTroopTimers(FixedSimTime timeStep, ref bool startCombatTimer)
        {
            if (NoTroopsOnPlanet)
                return;

            for (int x = TroopsHere.Count - 1; x >= 0; x--)
            {
                Troop troop = TroopsHere[x];
                if (troop == null)
                    continue;

                if (troop.IsDead)
                {
                    TryRemoveTroop(troop);
                    Log.Warning($"Removed dead troop: {troop}");
                    continue;
                }

                if (Owner != null && troop.Loyalty != Owner)
                    startCombatTimer = true;
            }
        }

        internal bool UpdateFight(FixedSimTime timeStep, out bool shotsInFlight)
        {
            bool fighting = (TroopsHere.NotEmpty || Field.Fighting || Field.ShotsInFlight != null) && GroundFight.Update(Ground, timeStep.FixedTime);
            shotsInFlight = Field.ShotsInFlight != null;
            return fighting;
        }

        private void ResolveDiplomacy(int invadingForces, Array<Empire> invadingEmpires)
        {
            if (Owner == null || invadingForces <= NumInvadersLast || invadingEmpires.Count == 0)
                return; // FB - nothing to change if no new troops invade

            Empire player = Ground.Universe.Player;
            if (invadingEmpires.Any(e => e.isPlayer) && !Owner.IsFaction && !player.IsAtWarWith(Owner))
            {
                if (player.IsNAPactWith(Owner))
                {
                    DiplomacyScreen.Show(Owner, "Invaded NA Pact", ParentSystem);
                    Owner.AI.DeclareWarOn(player, WarType.ImperialistWar);
                    Owner.GetRelations(player).Trust -= 50f;
                    Owner.GetRelations(player).AddAngerDiplomaticConflict(50);
                }
                else
                {
                    DiplomacyScreen.Show(Owner, "Invaded Start War", ParentSystem);
                    Owner.AI.DeclareWarOn(player, WarType.ImperialistWar);
                    Owner.GetRelations(player).Trust -= 25f;
                    Owner.GetRelations(player).AddAngerDiplomaticConflict(25);
                }
            }
        }

        private void ResolvePlanetaryBattle(FixedSimTime timeStep, ref bool startCombatTimer)
        {
            bool combatBeingResolved = UpdateFight(timeStep, out bool shotsInFlight);
            if (combatBeingResolved || shotsInFlight)
                startCombatTimer = true;

            var forces = new Forces(Owner, Ground);
            ResolveDiplomacy(forces.InvadingForces, forces.InvadingEmpires);
            NumInvadersLast = forces.InvadingForces;

            if (InvadersWon(out Empire newOwner)) // Invaders have won
                ChangeOwnerByInvasion(newOwner, forces.InvadingEmpires);
            else if (combatBeingResolved && forces.DefendingForces > 0 && forces.InvadingForces == 0) // Defenders have won
            {
                Ground.LaunchNonOwnerTroops();
                Ground.AbortLandingPlayerFleets();
                IncreaseTrustAlliesWon(Owner, forces.DefendingEmpires);
            }
        }

        void ChangeOwnerByInvasion(Empire newOwner, Array<Empire> empires)
        {
            if (FactionTroopsPresentHere.IsSet(Owner.Id))
            {
                // work around since sometimes this is not unset and  it looks like the planet is under invasion forever
                FactionTroopsPresentHere.Unset(Owner.Id);
                Log.Error($"{Ground.Name} - {Owner.Name} is still set in FactionTroopsPresentHere");
            }

            Ground.ChangeOwnerByInvasion(newOwner, Ground.Level);
            IncreaseTrustAlliesWon(newOwner, empires);
        }

        void IncreaseTrustAlliesWon(Empire newOwner, Array<Empire> empires)
        {
            if (newOwner == null || newOwner.isPlayer || newOwner.IsFaction)
                return;

            for (int i = 0; i < empires.Count; i++)
            {
                Empire e = empires[i];
                if (e != newOwner && !e.IsFaction)
                {
                    Relationship rel = newOwner.GetRelations(e);
                    rel.Trust += newOwner.data.DiplomaticPersonality.Territorialism / 5f;
                }
            }
        }

        public float GroundStrength(Empire empire)
        {
            float strength = 0;
            if (Owner == empire)
                strength += Ground.SumBuildings(BuildingCombatStrength);

            lock (TroopsHere)
                strength += TroopsHere.Sum(t => t.Loyalty == empire ? t.ActualStrengthMax : 0);
            return strength;
        }

        // on a planet with no owner only troops at war with the empire fight it; a colony ship sends the rest off
        public float GroundStrengthOther(Empire allButThisEmpire)
        {
            bool noOwner = Owner == null;
            float enemyTroopStrength = 0f;
            lock (TroopsHere)
            {
                foreach (Troop t in TroopsHere)
                    if (t.Loyalty != allButThisEmpire && (!noOwner || allButThisEmpire.IsAtWarWith(t.Loyalty)))
                        enemyTroopStrength += t.ActualStrengthMax;
            }

            if (noOwner || Owner == allButThisEmpire)
                return enemyTroopStrength; // the planet is ours, or a colony ship takes it over buildings and all

            foreach (Building b in Ground.Buildings)
            {
                enemyTroopStrength += BuildingCombatStrength(b);
            }
            return enemyTroopStrength;            
        }

        float BuildingCombatStrength(Building b)
        {
            if (b == null)
                return 0;

            float strength = b.InvadeInjurePoints * Ground.TileArea / 2f;
            if (b.IsAttackable)
                strength += b.GroundHP / Building.GroundHPPerStrength;

            return strength;
        }

        public int NumTroopsHere(Empire empire)
        {
            int count = 0;
            lock (TroopsHere)
            {
                for (int i = 0; i < TroopsHere.Count; ++i) // using loop for perf
                    if (TroopsHere[i].Loyalty == empire) ++count;
            }
            return count;
        }

        public bool WeHaveTroopsHereUncached(Empire empire)
        {
            lock (TroopsHere)
            {
                for (int i = 0; i < TroopsHere.Count; ++i) // using loop for perf
                    if (TroopsHere[i].Loyalty == empire) return true;
            }
            return false;
        }

        public bool WeHaveTroopsHere(Empire empire)
        {
            if (empire == null)
                return false;
            return FactionTroopsPresentHere.IsSet(empire.Id);
        }

        public bool ForeignTroopHere(Empire us)
        {
            if (us == null)
                return FactionTroopsPresentHere.IsAnyBitsSet;
            return FactionTroopsPresentHere.IsAnyBitsSetExcept(us.Id);
        }

        public bool TroopsHereAreEnemies(Empire empire)
        {
            lock (TroopsHere)
            {
                foreach (Troop t in TroopsHere)
                    if (t.Loyalty != empire && empire.IsAtWarWith(t.Loyalty))
                        return true;
            }
            return false;
        }

        public int RoomToTrain => Math.Max(2 * (TilesList.Count - GroundFight.CombatBuildings(Ground)) - TroopsHere.Count, 0);

        public int RoomFor(Empire empire)
        {
            if (empire == null || TilesList.Count == 0)
                return 0;

            bool ownersSide = GroundFight.OnOwnersSide(empire, Ground);
            int side = 0;
            lock (TroopsHere)
            {
                for (int i = 0; i < TroopsHere.Count; ++i)
                {
                    Empire loyalty = TroopsHere[i].Loyalty;
                    if (ownersSide ? GroundFight.OnOwnersSide(loyalty, Ground) : loyalty == empire || loyalty.IsAlliedWith(empire))
                        ++side;
                }
            }
            if (ownersSide)
                side += GroundFight.CombatBuildings(Ground);
            return Math.Max(MaxSquadsASide - side, 0);
        }

        // tries to take up to N Launchable troops
        // Snapshots under lock: callers (and parallel ship updates) can launch troops,
        // mutating TroopsHere; a lazy iterator would index a shrinking list and throw.
        public IEnumerable<Troop> GetLaunchableTroops(Empire of, int maxToTake = int.MaxValue, bool forceLaunch = false)
        {
            Array<Troop> result = null;
            lock (TroopsHere)
            {
                for (int i = TroopsHere.Count - 1; i >= 0 && (result?.Count ?? 0) < maxToTake; --i)
                {
                    Troop troop = TroopsHere[i];
                    if (troop.Loyalty == of && (troop.CanLaunch || forceLaunch))
                        (result ??= new Array<Troop>()).Add(troop);
                }
            }
            return result ?? (IEnumerable<Troop>)Empty<Troop>.Array;
        }

        public IEnumerable<Troop> GetTroopsOf(Empire of)
        {
            Array<Troop> result = null;
            lock (TroopsHere)
            {
                for (int i = TroopsHere.Count - 1; i >= 0; --i)
                {
                    Troop troop = TroopsHere[i];
                    if (troop.Loyalty == of)
                        (result ??= new Array<Troop>()).Add(troop);
                }
            }
            return result ?? (IEnumerable<Troop>)Empty<Troop>.Array;
        }

        public IEnumerable<Troop> GetTroopsNotOf(Empire notOf)
        {
            Array<Troop> result = null;
            lock (TroopsHere)
            {
                for (int i = TroopsHere.Count - 1; i >= 0; --i)
                {
                    Troop troop = TroopsHere[i];
                    if (troop.Loyalty != notOf)
                        (result ??= new Array<Troop>()).Add(troop);
                }
            }
            return result ?? (IEnumerable<Troop>)Empty<Troop>.Array;
        }

        // Added by McShooterz: heal builds and troops every turn
        public void HealTroops(int healAmount)
        {
            if (RecentCombat)
                return;

            foreach (Troop troop in TroopsHere)
            {
                if (Ground.CanRepairOrHeal())
                    troop.HealTroop(healAmount);
            }
        }

        public struct Forces
        {
            public readonly int DefendingForces;
            public readonly int InvadingForces;
            public readonly Array<Empire> InvadingEmpires;
            public readonly Array<Empire> DefendingEmpires;

            public Forces(Empire planetOwner, Planet ground)
            {
                InvadingForces = 0;
                InvadingEmpires = new();
                DefendingEmpires = new();

                if (ground.Owner != null)
                    DefendingEmpires.Add(ground.Owner);
                DefendingForces = ground.Troops.NumDefendingTroopCount;

                foreach (Troop t in ground.Troops.GetTroopsNotOf(planetOwner))
                {
                    if (!t.Loyalty.IsAlliedWith(planetOwner))
                    {
                        InvadingForces += 1;
                        InvadingEmpires.AddUnique(t.Loyalty);
                    }
                    else
                    {
                        DefendingForces += 1;
                        DefendingEmpires.AddUnique(t.Loyalty);
                    }
                }

                // PERF TODO: Maybe cache these? It is quite intensive
                foreach (Building b in ground.Buildings)
                    if (b.IsAttackable)
                        ++DefendingForces;
            }
        }
    }

    public enum TargetType
    {
        Soft,
        Hard
    }
}