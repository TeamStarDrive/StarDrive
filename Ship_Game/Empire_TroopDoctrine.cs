using System;
using System.Collections.Generic;
using System.Threading;
using SDUtils;
using Ship_Game.Data.Serialization;
using Ship_Game.Gameplay;
using Ship_Game.Ships;

namespace Ship_Game
{
    public readonly struct DoctrineRefit
    {
        public readonly Ship Ship;
        public readonly Troop Squad;
        public readonly TroopDesign Design;

        public DoctrineRefit(Ship ship, Troop squad, TroopDesign design)
        {
            Ship = ship;
            Squad = squad;
            Design = design;
        }
    }

    public partial class Empire
    {
        public const string AutomaticDesignMark = "*";

        [StarData] TroopDoctrine Doctrine;

        sealed record DoctrinePicks(AutomaticTroopDesigns Designs, object TroopDesigns, Array<string> Obsolete,
                                    TroopDesign[] Infantry, TroopDesign[] Vehicles,
                                    Dictionary<TroopDesign, (float VsSoldiers, float VsVehicles)> Strengths);

        sealed record DoctrineTechs(int Weapons, int Gear, int Bonus, int Bodies);

        DoctrinePicks Picks;
        DoctrineTechs CheckedDoctrineTechs;
        TroopDesign[] CheckedDoctrineDesigns;

        public TroopDoctrine CurrentDoctrine() => Filled(Doctrine);

        public TroopDoctrine Filled(TroopDoctrine doctrine)
        {
            doctrine ??= new TroopDoctrine();
            return new TroopDoctrine
            {
                Infantry = FilledColumn(doctrine.Infantry, vehicles: false),
                Vehicles = FilledColumn(doctrine.Vehicles, vehicles: true),
                GarrisonInfantry = IsDoctrineSettingValid(doctrine.GarrisonInfantry, vehicles: false) ? doctrine.GarrisonInfantry : BalancedAutomatic,
                GarrisonVehicles = IsDoctrineSettingValid(doctrine.GarrisonVehicles, vehicles: true) ? doctrine.GarrisonVehicles : BalancedAutomatic,
                GarrisonVehiclePercent = Math.Clamp(doctrine.GarrisonVehiclePercent, 0, 100),
                AttackInfantryPercent = doctrine.ResolvePercent(GroundMount.Infantry, defending: false),
                AttackVehiclesPercent = doctrine.ResolvePercent(GroundMount.GroundVehicle, defending: false),
                AttackAirbornePercent = doctrine.ResolvePercent(GroundMount.Airborne, defending: false),
                DefendInfantryPercent = doctrine.ResolvePercent(GroundMount.Infantry, defending: true),
                DefendVehiclesPercent = doctrine.ResolvePercent(GroundMount.GroundVehicle, defending: true),
                DefendAirbornePercent = doctrine.ResolvePercent(GroundMount.Airborne, defending: true),
            };
        }

        public float FallBackShare(Troop troop, bool defending)
        {
            if (IsFaction)
                return 0f;
            int percent;
            if (troop.OwnResolve != TroopDesign.DoctrineResolve) // its design's own share before the doctrine's or the personality's (4108)
                percent = troop.OwnResolve;
            else if (isPlayer)
                percent = Doctrine?.ResolvePercent(troop.MountKind, defending) ?? TroopDoctrine.DefaultResolvePercent;
            else if (PersonalityModifiers is { } personality)
                percent = defending ? personality.DefendResolve : personality.AttackResolve;
            else
                percent = TroopDoctrine.DefaultResolvePercent;
            return percent / 100f;
        }

        string[] FilledColumn(string[] settings, bool vehicles)
        {
            var filled = new string[TroopDoctrine.Slots];
            for (int slot = 0; slot < filled.Length; ++slot)
                filled[slot] = settings != null && slot < settings.Length && IsDoctrineSettingValid(settings[slot], vehicles)
                             ? settings[slot] : DefaultSlotSetting(slot);
            return filled;
        }

        public bool IsDoctrineSettingValid(string setting, bool vehicles)
            => IsAutomaticSetting(setting) || ResourceManager.GetTroopDesign(setting, out TroopDesign design) && FitsDoctrine(design, vehicles);

        public bool FitsDoctrine(TroopDesign design, bool vehicles)
            => design != null && !design.IsCreature && IsVehicleDesign(design) == vehicles && CanBuildTroopDesign(design);

        public static bool IsVehicleDesign(TroopDesign design)
            => design?.Troop != null && ResourceManager.GetTroopTemplate(design.Troop, out Troop body) && body.IsVehicle;

        public TroopDesign DoctrinePick(string setting, bool vehicles)
        {
            DoctrinePicks picks = DoctrinePicksNow();
            TroopDesign[] automatic = vehicles ? picks.Vehicles : picks.Infantry;
            int focus = Array.IndexOf(AutomaticSettings, setting);
            if (focus >= 0)
                return automatic[focus];
            return ResourceManager.GetTroopDesign(setting, out TroopDesign design) && FitsDoctrine(design, vehicles) ? design : automatic[0];
        }

        public void DoctrineStrengths(TroopDesign design, out float vsSoldiers, out float vsVehicles)
        {
            DoctrinePicks picks = DoctrinePicksNow();
            if (design != null && picks.Strengths.TryGetValue(design, out (float VsSoldiers, float VsVehicles) rated))
            {
                vsSoldiers = rated.VsSoldiers;
                vsVehicles = rated.VsVehicles;
                return;
            }
            FreshStrengths(design, out vsSoldiers, out vsVehicles);
        }

        void FreshStrengths(TroopDesign design, out float vsSoldiers, out float vsVehicles)
        {
            vsSoldiers = vsVehicles = 0f;
            if (design?.Troop == null || !ResourceManager.GetTroopTemplate(design.Troop, out Troop body))
                return;
            Troop squad = body.Clone();
            squad.FillUnits(design);
            squad.Level = data.MinimumTroopLevel;
            squad.StrengthsFor(this, out vsSoldiers, out vsVehicles);
        }

        DoctrinePicks DoctrinePicksNow()
        {
            AutomaticTroopDesigns designs = AutomaticDesigns();
            object troopDesigns = ResourceManager.TroopDesignsVersion;
            Array<string> obsolete = ObsoletePremadeTroopDesigns;
            DoctrinePicks current = Picks;
            if (current != null && current.Designs == designs && current.TroopDesigns == troopDesigns && current.Obsolete == obsolete)
                return current;

            var strengths = new Dictionary<TroopDesign, (float VsSoldiers, float VsVehicles)>();
            var infantry = new TroopDesign[AutomaticSettings.Length];
            var vehicles = new TroopDesign[AutomaticSettings.Length];
            PickDoctrineDesigns(DoctrineCandidates(vehicles: false), infantry, strengths);
            PickDoctrineDesigns(DoctrineCandidates(vehicles: true), vehicles, strengths);
            current = new(designs, troopDesigns, obsolete, infantry, vehicles, strengths);
            Picks = current;
            return current;
        }

        public Array<TroopDesign> DoctrineCandidates(bool vehicles)
        {
            var designs = new Array<TroopDesign>();
            for (int i = 0; i < UnlockedTroops.Count; ++i)
            {
                Troop body = UnlockedTroops[i];
                if (body.IsVehicle != vehicles || ResourceManager.PremadeTroopDesign(body.Name) is not { IsCreature: false } premade)
                    continue;
                if (IsFaction)
                {
                    designs.Add(premade);
                    continue;
                }
                if (!isPlayer)
                {
                    if (AITroopDesign(body.Name) is { IsCreature: false } chosen && !designs.ContainsRef(chosen))
                        designs.Add(chosen);
                    continue;
                }
                Array<TroopDesign> listed = BuildListTroopDesigns(body.Name, withObsolete: false);
                for (int j = 0; j < listed.Count; ++j)
                    if (!listed[j].IsCreature && CanBuildTroopDesign(listed[j]) && !designs.ContainsRef(listed[j]))
                        designs.Add(listed[j]);
            }
            return designs;
        }

        void PickDoctrineDesigns(Array<TroopDesign> candidates, TroopDesign[] picks,
                                 Dictionary<TroopDesign, (float VsSoldiers, float VsVehicles)> strengths)
        {
            float bestWeaker = 0f, bestAverage = 0f, bestSoft = 0f, bestHard = 0f;
            for (int i = 0; i < candidates.Count; ++i)
            {
                TroopDesign design = candidates[i];
                FreshStrengths(design, out float soft, out float hard);
                strengths[design] = (soft, hard);
                float weaker = Math.Min(soft, hard);
                float average = (soft + hard) / 2f;
                if (picks[0] == null || weaker > bestWeaker
                    || weaker == bestWeaker && (average > bestAverage || average == bestAverage && NamedFirst(design, picks[0])))
                {
                    picks[0] = design;
                    bestWeaker = weaker;
                    bestAverage = average;
                }
                if (picks[1] == null || soft > bestSoft || soft == bestSoft && NamedFirst(design, picks[1]))
                {
                    picks[1] = design;
                    bestSoft = soft;
                }
                if (picks[2] == null || hard > bestHard || hard == bestHard && NamedFirst(design, picks[2]))
                {
                    picks[2] = design;
                    bestHard = hard;
                }
            }
        }

        static bool NamedFirst(TroopDesign a, TroopDesign b) => string.CompareOrdinal(TieName(a), TieName(b)) < 0;

        static string TieName(TroopDesign design) => design.IsAutomatic ? design.Troop : design.Name;

        public Array<TroopDesign> SquadDesignsFor(Ship ship)
            => IsFaction && FactionTroopDesign(vehicle: false) is { } infantry ? FactionSquadDesigns(ship, infantry) : SquadDesignsFor(ship, CurrentDoctrine());

        public TroopDesign FactionTroopDesign(bool vehicle)
        {
            Array<string> names = vehicle ? data.FactionVehicleDesigns : data.FactionInfantryDesigns;
            if (names.IsEmpty)
                return null;
            int tier = Pirates?.Tier ?? 0;
            return ResourceManager.GetTroopDesign(names[Math.Min(tier, names.Count - 1)], out TroopDesign design) ? design : null;
        }

        public TroopDesign FactionSquadDesign() => FactionTroopDesign(vehicle: false) ?? FallbackSquadDesign();

        Array<TroopDesign> FactionSquadDesigns(Ship ship, TroopDesign infantry)
        {
            var designs = new Array<TroopDesign>();
            int squads = ship.Modules.Sum(m => m.TroopsSupplied);
            int bays = ship.Carrier.AllTroopBays.Length;
            TroopDesign vehicle = FactionTroopDesign(vehicle: true);
            int vehicles = vehicle != null ? Math.Clamp(Math.Min(bays, squads - bays), 0, squads) : 0;
            for (int n = vehicles; n < squads; ++n)
                designs.Add(infantry);
            for (int n = 0; n < vehicles; ++n)
                designs.Add(vehicle);
            return designs;
        }

        Array<TroopDesign> SquadDesignsFor(Ship ship, TroopDoctrine doctrine)
        {
            var designs = new Array<TroopDesign>();
            ShipModule[] modules = ship.Modules;
            int squads = modules.Sum(m => m.TroopsSupplied);
            if (squads <= 0)
                return designs;

            int bays = ship.Carrier.AllTroopBays.Length;
            int chosenVehicles = 0, doctrineSquads = 0, overBays = 0;
            for (int i = 0; i < modules.Length; ++i)
            {
                ShipModule module = modules[i];
                if (module.TroopsSupplied <= 0)
                    continue;
                TroopDesign named = TroopModuleChoice.Takes(module) ? TroopModuleChoice.DesignFor(module.HangarShipUID, this) : null;
                bool vehicle = IsVehicleDesign(named);
                for (int n = 0; n < module.TroopsSupplied; ++n)
                {
                    if (named == null)
                    {
                        ++doctrineSquads;
                    }
                    else if (vehicle && chosenVehicles >= bays)
                    {
                        ++overBays;
                    }
                    else
                    {
                        if (vehicle)
                            ++chosenVehicles;
                        designs.Add(named);
                    }
                }
            }

            int vehicles = Math.Clamp(Math.Min(bays, squads - bays) - chosenVehicles, 0, doctrineSquads);
            int infantry = doctrineSquads + overBays - vehicles;
            var vehicleDesigns = new Array<TroopDesign>();
            for (int n = 0; n < vehicles; ++n)
            {
                TroopDesign design = DoctrinePick(doctrine.Vehicles[n % TroopDoctrine.Slots], vehicles: true);
                if (design != null)
                    vehicleDesigns.Add(design);
                else
                    ++infantry;
            }
            for (int n = 0; n < infantry; ++n)
                if ((DoctrinePick(doctrine.Infantry[n % TroopDoctrine.Slots], vehicles: false) ?? FallbackSquadDesign()) is { } design)
                    designs.Add(design);
            designs.AddRange(vehicleDesigns);
            return designs;
        }

        TroopDesign FallbackSquadDesign()
        {
            Troop best = UnlockedTroops.FindMaxFiltered(t => !t.IsVehicle, t => t.SoftAttack);
            return TroopDesignFor(best?.Name ?? "Wyvern");
        }

        public static bool HasBarracks(Ship ship)
        {
            ShipModule[] modules = ship.Modules;
            for (int i = 0; i < modules.Length; ++i)
                if (modules[i].TroopsSupplied > 0)
                    return true;
            return false;
        }

        public static string RefitMarkOf(TroopDesign design) => design.IsAutomatic ? AutomaticDesignMark + design.Troop : design.Name;

        public static bool WearsDoctrine(Troop squad, TroopDesign design)
            => design.IsAutomatic ? squad.WearsLoadoutOf(design) : squad.Wears(design);

        public Array<DoctrineRefit> DoctrineRefits(TroopDoctrine doctrine, Array<Troop> staleMarks = null)
        {
            TroopDoctrine filled = Filled(doctrine);
            var refits = new Array<DoctrineRefit>();
            IReadOnlyList<Ship> ships = OwnedShips;
            for (int i = 0; i < ships.Count; ++i)
                if (ships[i].HasOurTroops)
                    AddDoctrineRefits(ships[i], filled, refits, staleMarks);
            return refits;
        }

        void AddDoctrineRefits(Ship ship, TroopDoctrine doctrine, Array<DoctrineRefit> refits, Array<Troop> staleMarks)
        {
            Array<TroopDesign> open = SquadDesignsFor(ship, doctrine);
            if (open.Count == 0)
                return;
            IReadOnlyList<Troop> aboard = ship.GetOurTroops();
            var others = new Array<Troop>();
            for (int i = 0; i < aboard.Count; ++i)
                others.Add(aboard[i]);
            for (int pass = 0; pass < 2; ++pass)
            {
                int i = 0;
                while (i < others.Count && open.Count > 0)
                {
                    int worn = IndexOfWorn(others[i], open, exact: pass == 0);
                    if (worn < 0)
                    {
                        ++i;
                        continue;
                    }
                    if (others[i].RefitTo != null)
                        staleMarks?.Add(others[i]);
                    open.RemoveAt(worn);
                    others.RemoveAt(i);
                }
            }
            for (int pass = 0; pass < 3; ++pass)
            {
                int i = 0;
                while (i < others.Count && open.Count > 0)
                {
                    int target = RefitTargetIn(others[i], open, pass);
                    if (target < 0)
                    {
                        ++i;
                        continue;
                    }
                    refits.Add(new(ship, others[i], open[target]));
                    open.RemoveAt(target);
                    others.RemoveAt(i);
                }
            }
        }

        static int IndexOfWorn(Troop squad, Array<TroopDesign> designs, bool exact)
        {
            for (int i = 0; i < designs.Count; ++i)
                if (exact ? squad.Wears(designs[i]) : WearsDoctrine(squad, designs[i]))
                    return i;
            return -1;
        }

        static int RefitTargetIn(Troop squad, Array<TroopDesign> designs, int pass)
        {
            for (int i = 0; i < designs.Count; ++i)
            {
                TroopDesign design = designs[i];
                if (!CanRefitTo(squad, design))
                    continue;
                bool fits = pass switch
                {
                    0 => squad.RefitTo == RefitMarkOf(design),
                    1 => design.Troop == squad.Name,
                    _ => true,
                };
                if (fits)
                    return i;
            }
            return -1;
        }

        public void ExecuteDoctrine(TroopDoctrine doctrine)
        {
            SetDoctrine(doctrine);
            MarkDoctrineRefits();
        }

        public void SetDoctrine(TroopDoctrine doctrine) => Doctrine = Filled(doctrine);

        public void MarkDoctrineRefits()
        {
            if (CheckedDoctrineDesigns != null)
                CheckedDoctrineDesigns = DoctrineSlotDesigns(CurrentDoctrine());
            var stale = new Array<Troop>();
            Array<DoctrineRefit> refits = DoctrineRefits(CurrentDoctrine(), stale);
            for (int i = 0; i < refits.Count; ++i)
                refits[i].Squad.RefitTo = RefitMarkOf(refits[i].Design);
            for (int i = 0; i < stale.Count; ++i)
                stale[i].RefitTo = null;
        }

        void CheckDoctrineTechs()
        {
            var techs = new DoctrineTechs(GroundWeaponsSnapshot.Length, GroundGearSnapshot.Length,
                                          Volatile.Read(ref GroundWeaponBonusVersion), UnlockedTroops.Count);
            if (techs == CheckedDoctrineTechs)
                return;
            CheckedDoctrineTechs = techs;
            TroopDesign[] before = CheckedDoctrineDesigns;
            TroopDesign[] now = DoctrineSlotDesigns(CurrentDoctrine());
            CheckedDoctrineDesigns = now;
            if (before != null && !SameDesigns(before, now))
                MarkDoctrineRefits();
        }

        TroopDesign[] DoctrineSlotDesigns(TroopDoctrine doctrine)
        {
            var designs = new TroopDesign[2 * TroopDoctrine.Slots];
            for (int slot = 0; slot < TroopDoctrine.Slots; ++slot)
            {
                designs[slot] = DoctrinePick(doctrine.Infantry[slot], vehicles: false);
                designs[TroopDoctrine.Slots + slot] = DoctrinePick(doctrine.Vehicles[slot], vehicles: true);
            }
            return designs;
        }

        static bool SameDesigns(TroopDesign[] a, TroopDesign[] b) => a.EqualElements(b, SameLoadout);

        public static bool SameLoadout(TroopDesign a, TroopDesign b)
        {
            if (a == b)
                return true;
            if (a == null || b == null || a.Troop != b.Troop || a.IsAutomatic != b.IsAutomatic || !a.IsAutomatic && a.Name != b.Name)
                return false;
            return SameSettings(a.Weapons, b.Weapons) && SameSettings(a.Gear, b.Gear)
                && SameSettings(a.Ranges, b.Ranges) && SameSettings(a.BackAway, b.BackAway)
                && a.KeepFormation == b.KeepFormation && a.Resolve == b.Resolve
                && SameSlots(a.MoreWeapons, b.MoreWeapons) && SameSlots(a.MoreGear, b.MoreGear);
        }

        static bool SameSlots(string[][] a, string[][] b)
            => a.EqualElements(b, (x, y) => x == y || x != null && y != null && SameSettings(x, y));

        public TroopDesign NextGarrisonDesign(Planet planet)
        {
            int squads = 0, vehicles = 0;
            foreach (Troop squad in planet.Troops.GetTroopsOf(this))
            {
                ++squads;
                if (squad.IsVehicle)
                    ++vehicles;
            }
            return GarrisonPick(squads, vehicles);
        }

        public TroopDesign NextPlannedTroopDesign()
        {
            int squads = 0, vehicles = 0;
            for (int i = 0; i < OwnedPlanets.Count; ++i)
            {
                Planet planet = OwnedPlanets[i];
                foreach (Troop squad in planet.Troops.GetTroopsOf(this))
                {
                    ++squads;
                    if (squad.IsVehicle)
                        ++vehicles;
                }
                IReadOnlyList<QueueItem> queue = planet.ConstructionQueue;
                for (int q = 0; q < queue.Count; ++q)
                {
                    if (!queue[q].TroopStaysHere || !ResourceManager.GetTroopTemplate(queue[q].TroopType, out Troop body))
                        continue;
                    ++squads;
                    if (body.IsVehicle)
                        ++vehicles;
                }
            }
            return GarrisonPick(squads, vehicles);
        }

        TroopDesign GarrisonPick(int squads, int vehicles)
        {
            TroopDoctrine doctrine = CurrentDoctrine();
            TroopDesign vehicle = DoctrinePick(doctrine.GarrisonVehicles, vehicles: true);
            if (vehicle != null && (vehicles + 1) * 100 <= (squads + 1) * doctrine.GarrisonVehiclePercent)
                return vehicle;
            TroopDesign infantry = DoctrinePick(doctrine.GarrisonInfantry, vehicles: false) ?? FallbackSquadDesign();
            return infantry != null && CanBuildTroopDesign(infantry) ? infantry : null;
        }

        public string DoctrineSlotsHolding(string designName, TroopDoctrine draft = null)
        {
            TroopDoctrine doctrine = CurrentDoctrine();
            TroopDoctrine edited = draft != null ? Filled(draft) : doctrine;
            var slots = new Array<string>();
            for (int slot = 0; slot < TroopDoctrine.Slots; ++slot)
                if (doctrine.Infantry[slot] == designName || edited.Infantry[slot] == designName)
                    slots.Add(string.Format(Localizer.Token(GameText.DoctrineInfantrySlot), slot + 1));
            for (int slot = 0; slot < TroopDoctrine.Slots; ++slot)
                if (doctrine.Vehicles[slot] == designName || edited.Vehicles[slot] == designName)
                    slots.Add(string.Format(Localizer.Token(GameText.DoctrineVehicleSlot), slot + 1));
            if (doctrine.GarrisonInfantry == designName || edited.GarrisonInfantry == designName)
                slots.Add(Localizer.Token(GameText.GarrisonInfantrySlot));
            if (doctrine.GarrisonVehicles == designName || edited.GarrisonVehicles == designName)
                slots.Add(Localizer.Token(GameText.GarrisonVehicleSlot));
            return string.Join(", ", slots);
        }

        public string ShipDesignsNaming(string troopDesign)
        {
            var names = new Array<string>();
            IReadOnlyList<IShipDesign> designs = ResourceManager.Ships.Designs;
            for (int i = 0; i < designs.Count; ++i)
                if (designs[i].IsPlayerDesign && NamesTroopDesign(designs[i], troopDesign))
                    names.AddUnique(designs[i].Name);
            IReadOnlyList<Ship> ships = OwnedShips;
            for (int i = 0; i < ships.Count; ++i)
                if (!names.Contains(ships[i].ShipData.Name) && NamesTroopDesign(ships[i].ShipData, troopDesign))
                    names.Add(ships[i].ShipData.Name);
            names.Sort(string.CompareOrdinal);
            return string.Join(", ", names);
        }

        static bool NamesTroopDesign(IShipDesign design, string troopDesign)
        {
            DesignSlot[] slots = design.GetOrLoadDesignSlots();
            for (int i = 0; i < slots.Length; ++i)
                if (slots[i].HangarShipUID == troopDesign && ResourceManager.GetModuleTemplate(slots[i].ModuleUID, out ShipModule m)
                    && TroopModuleChoice.Takes(m))
                    return true;
            return false;
        }

        internal void SetDoctrineForTesting(TroopDoctrine doctrine) => Doctrine = doctrine;
    }
}
