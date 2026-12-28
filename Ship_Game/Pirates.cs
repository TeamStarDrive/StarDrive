using System;
using Ship_Game.AI;
using Ship_Game.Commands.Goals;
using Ship_Game.Ships;
using System.Collections.Generic;
using System.Linq;
using SDGraphics;
using SDUtils;
using Ship_Game.Data.Serialization;
using Ship_Game.ExtensionMethods;
using Ship_Game.Universe;
using Vector2 = SDGraphics.Vector2;
using Ship_Game.Utils;
#pragma warning disable CA1065

namespace Ship_Game
{
    using static HelperFunctions;

    [StarDataType]
    public class Pirates // Created by Fat Bastard April 2020
    {
        // Pirates Class is created for factions which are defined as pirates in their XML
        // An init goal will be created for the pirates (PirateAI.cs) That goal will launch
        // A Payment director for each major empire, which will be responsible for collecting
        // Money by set period (defined in the race XML). 
        // If the player or the AI refuse to pay, the payment Director will create a Raid
        // Director goal for the relevant empire, and that raid director will decide which
        // raids to launch vs the target empire. 
        // Pirates go up in levels when successfully completing raids, but its harder for
        // them to level when they are get more powerful. 
        // When Pirates level up, they create more bases in the galaxy - in asteroid belts,
        // Lone systems and even in deep space not located in sensor ranges.
        // Pirates have threat level per empire and this sets how aggressive and how many
        // Raids they can have vs. that empire in any given time. 
        // When their bases are destroyed, they level down and their threat level goes down
        // across the board as well.

        // Note that multiple pirate factions is supported. Modders can add their own.
        // Pirates which got paid might even protect targets from other pirates factions.

        public const int MaxLevel = 20;
        [StarData] public readonly Empire Owner;
        public UniverseState Universe => Owner.Universe ?? throw new NullReferenceException("Pirates.Owner.Universe must not be null");
        public RandomBase Random => Owner.Random;

        [StarData] public Map<int, int> ThreatLevels { get; private set; }    = new();  // Empire IDs are used here
        [StarData] public Map<int, int> PaymentTimers { get; private set; }   = new(); // Empire IDs are used here
        [StarData] public Array<int> SpawnedShips { get; private set; }       = new();
        [StarData] public Array<string> ShipsWeCanSpawn { get; private set; } = new();
        [StarData] public int Level { get; private set; }

        // whether to log Pirates status
        public bool Verbose;

        [StarDataConstructor]
        Pirates() {}

        public Pirates(Empire owner, EmpireAI ai)
        {
            Owner = owner;
            Owner.ApplyFactionShipCostMod();
            ai.AddGoal(new PirateAI(Owner));
        }

        public int MinimumColoniesForPayment   => Owner.data.MinimumColoniesForStartPayment;
        // not scaled by pace: tribute is demanded on the same turns at every pace
        int PaymentPeriodTurns                 => Owner.data.PiratePaymentPeriodTurns;
        // scaled by pace: the threat each refusal adds keeps the game's pace
        int RefusedPaymentPeriodTurns          => (int)(PaymentPeriodTurns * Owner.Universe.ProductionPace);
        public bool PaidBy(Empire victim)      => !Owner.IsAtWarWith(victim);

        public void AddGoalDirectorPayment(Empire victim) => 
            AddGoal(victim, GoalType.PirateDirectorPayment, null);

        public void AddGoalDirectorRaid(Empire victim) => 
            AddGoal(victim, GoalType.PirateDirectorRaid, null);

        public void AddGoalBase(Ship ship, string sysName) => 
            AddGoal(null, GoalType.PirateBase, ship, sysName);

        public void AddGoalRaidTransport(Empire victim) => 
            AddGoal(victim, GoalType.PirateRaidTransport, null);

        public void AddGoalRaidOrbital(Empire victim) =>
            AddGoal(victim, GoalType.PirateRaidOrbital, null);

        public void AddGoalRaidProjector(Empire victim) =>
            AddGoal(victim, GoalType.PirateRaidProjector, null);

        public void AddGoalRaidCombatShip(Empire victim) =>
            AddGoal(victim, GoalType.PirateRaidCombatShip, null);

        public void AddGoalDefendBase(Empire victim, Ship baseToDefend) =>
            AddGoal(victim, GoalType.PirateDefendBase, baseToDefend);

        public void AddGoalProtection(Empire victim, Ship shipToDefend) =>
            AddGoal(victim, GoalType.PirateProtection, shipToDefend);

        void AddGoal(Empire victim, GoalType type, Ship ship, string systemName = "")
        {
            switch (type)
            {
                case GoalType.PirateDirectorPayment: AddGoal(new PirateDirectorPayment(Owner, victim));  break;
                case GoalType.PirateDirectorRaid:    AddGoal(new PirateDirectorRaid(Owner, victim));     break;
                case GoalType.PirateBase:            AddGoal(new PirateBase(Owner, ship, systemName));   break;
                case GoalType.PirateRaidTransport:   AddGoal(new PirateRaidTransport(Owner, victim));    break;
                case GoalType.PirateRaidOrbital:     AddGoal(new PirateRaidOrbital(Owner, victim));      break;
                case GoalType.PirateRaidProjector:   AddGoal(new PirateRaidProjector(Owner, victim));    break;
                case GoalType.PirateRaidCombatShip:  AddGoal(new PirateRaidCombatShip(Owner, victim));   break;
                case GoalType.PirateDefendBase:      AddGoal(new PirateDefendBase(Owner, ship));         break;
                case GoalType.PirateProtection:      AddGoal(new PirateProtection(Owner, victim, ship)); break;
                default:                             Log.Warning($"Goal type {type} invalid for Pirates"); break;
            }
        }

        void AddGoal(Goal goal)
        {
            Owner.AI.AddGoal(goal);
        }

        public void Init() // New Game
        {
            foreach (Empire empire in Universe.MajorEmpires)
            {
                ThreatLevels.Add(empire.Id, -1);
                PaymentTimers.Add(empire.Id, PaymentPeriodTurns);
            }

            PopulateDefaultBasicShips(fromSave: false);
        }

        [StarDataDeserialized]
        void OnDeserialized()
        {
            PopulateDefaultBasicShips(fromSave: true);
        }

        public int PaymentTimerFor(Empire victim)          => PaymentTimers[victim.Id];
        public void DecreasePaymentTimerFor(Empire victim) => PaymentTimers[victim.Id] -= 1;
        public void ResetPaymentTimerFor(Empire victim)    => PaymentTimers[victim.Id] = PaymentPeriodTurns;
        public void ResetRefusedPaymentTimerFor(Empire victim) => PaymentTimers[victim.Id] = RefusedPaymentPeriodTurns;

        public void IncreaseThreatLevelFor(Empire victim) => SetThreatLevelFor(victim, ThreatLevels[victim.Id] + 1);
        public void DecreaseThreatLevelFor(Empire victim) => SetThreatLevelFor(victim,  ThreatLevels[victim.Id] - 1);
        public void ResetThreatLevelFor(Empire victim) => SetThreatLevelFor(victim, 1);
        void SetThreatLevelFor(Empire victim, int value)  => ThreatLevels[victim.Id] = value.Clamped(1, MaxLevel);

        // For the Pirates themselves
        public void SetLevel(int value)   => Level = value;
        public void IncreaseLevel()       => SetLevel(Level + 1);
        void DecreaseLevel()              => SetLevel(Level - 1);

        public int ThreatLevelFor(Empire victim) => ThreatLevels[victim.Id];

        bool GetOrbitals(out Array<Ship> orbitals, string[] orbitalNames)
        {
            orbitals = new Array<Ship>();
            var shipList = Owner.OwnedShips;
            for (int i = 0; i < shipList.Count; i++)
            {
                Ship ship = shipList[i];
                if (orbitalNames.Contains(ship.Name))
                    orbitals.Add(ship);
            }

            return orbitals.Count > 0;
        }

        public bool IsBase(Ship ship) => GetBaseNames().Contains(ship.Name);

        public bool GetBases(out Array<Ship> bases)    => GetOrbitals(out bases, GetBaseNames());
        public bool GetStations(out Array<Ship> bases) => GetOrbitals(out bases, GetStationNames());

        string[] BaseNames;
        string[] StationNames;

        public string[] GetBaseNames()
        {
            return BaseNames ??= new[]
            {
                Owner.data.PirateBaseBasic,
                Owner.data.PirateBaseImproved,
                Owner.data.PirateBaseAdvanced
            };
        }

        public string[] GetStationNames()
        {
            return StationNames ??= new[]
            {
                Owner.data.PirateStationBasic,
                Owner.data.PirateStationImproved,
                Owner.data.PirateStationAdvanced
            };
        }

        bool GetOrbitalsOrbitingPlanets(out Array<Ship> planetBases)
        {
            planetBases = new Array<Ship>();
            GetBases(out Array<Ship> bases);
            GetStations(out Array<Ship> stations);
            bases.AddRange(stations);

            for (int i = 0; i < bases.Count; i++)
            {
                Ship pirateBase = bases[i];
                if (pirateBase.GetTether() != null)
                    planetBases.AddUnique(pirateBase);
            }

            return planetBases.Count > 0;
        }

        public int GetMoneyModifier(Empire victim, float basePercentage)
        {
            float multiplier         = victim.DifficultyModifiers.PiratePayModifier;
            float minimumPayment     = Level * 100 * multiplier;
            float victimNetPotential = (victim.PotentialIncome - victim.AllSpending).LowerBound(0) * multiplier;
            float payment            = (victimNetPotential*PaymentPeriodTurns) * basePercentage/100;
            payment                 *= (Level / 2).LowerBound(1);

            return (payment * multiplier).LowerBound(minimumPayment).RoundTo10();
        }

        public bool VictimIsDefeated(Empire victim)
        {
            return victim.IsDefeated;
        }

        public void LevelDown()
        {
            var empires = Universe.MajorEmpires;
            for (int i = 0; i < empires.Length; i++)
            {
                Empire empire = empires[i];
                DecreaseThreatLevelFor(empire);
            }

            DecreaseLevel();
            RemovePiratePresenceFromSystem();
            if (Level < 1)
            {
                Owner.AI.ClearGoals();
                Owner.SetAsDefeated();
                Owner.Universe.Notifications.AddEmpireDiedNotification(Owner);
            }
            else
            {
                AlertPlayerAboutPirateOps(PirateOpsWarning.LevelDown);
            }
        }

        public void TryLevelUp(UniverseState u, bool alwaysLevelUp = false)
        {
            if (Level == MaxLevel)
                return;

            int dieRoll = (int)(Level * Universe.P.Pace + Universe.ActiveMajorEmpires.Length / 2f);
            if (alwaysLevelUp || Random.RollDie(dieRoll) == 1)
            {
                int newLevel = Level + 1;
                if (SpawnForLevel(newLevel, () => NewLevelOperations(u, newLevel)))
                {
                    IncreaseLevel();
                    AlertPlayerAboutPirateOps(PirateOpsWarning.LevelUp);
                    Log.Info(ConsoleColor.Green, $"---- Pirates: {Owner.Name} are now level {Level} ----");
                }
            }
        }

        void AlertPlayerAboutPirateOps(PirateOpsWarning warningType)
        {
            if (!Owner.IsKnown(Universe.Player))
                return;

            float espionageStr = Universe.Player.GetEspionageDefenseStrVsPiratesOrRemnants(MaxLevel);
            if (espionageStr >= Level)
            {
                switch (warningType)
                {
                    case PirateOpsWarning.LevelUp:   Owner.Universe.Notifications.AddPiratesAreGettingStronger(Owner, Level); break;
                    case PirateOpsWarning.LevelDown: Owner.Universe.Notifications.AddPiratesAreGettingWeaker(Owner, Level);   break;
                    case PirateOpsWarning.Flagship:  Owner.Universe.Notifications.AddPiratesFlagshipSighted(Owner);           break;
                }
            }
        }

        bool NewLevelOperations(UniverseState u, int level)
        {
            bool success;
            NewBaseSpot spotType = (NewBaseSpot)Random.Int(0, 4);
            switch (spotType)
            {
                case NewBaseSpot.GasGiant:
                case NewBaseSpot.Habitable:    success = BuildBaseOrbitingPlanet(u, spotType, level); break;
                case NewBaseSpot.AsteroidBelt: success = BuildBaseInAsteroids(u, level);              break;
                case NewBaseSpot.DeepSpace:    success = BuildBaseInDeepSpace(level);                 break;
                case NewBaseSpot.LoneSystem:   success = BuildBaseInLoneSystem(u, level);             break;
                default:                       success = false;                                       break;
            }

            if (success)
            {
                AdvanceInTech(level);
                AdvanceInShips(level);
                BuildStation(level);
                SpawnFlagShip(level);
            }

            return success;
        }

        void SpawnFlagShip(int level)
        {
            if (level != MaxLevel / 2)
                return;

            var shipList = Owner.OwnedShips;
            {
                if (shipList.Any(s => s.Name == Owner.data.PirateFlagShip))
                    return;
            }

            if (GetOrbitalsOrbitingPlanets(out Array<Ship> planetBases))
            {
                Ship pirateBase = Random.Item(planetBases);
                Planet planet   = pirateBase.GetTether();
                if (SpawnShip(PirateShipType.FlagShip, planet.Position, level, out Ship flagShip))
                {
                    flagShip.OrderToOrbit(planet, clearOrders:true);
                    AlertPlayerAboutPirateOps(PirateOpsWarning.Flagship);
                }
            }
            else if (GetBases(out Array<Ship> bases))
            {
                Ship pirateBase = Random.Item(bases);
                Vector2 pos     = pirateBase.Position.GenerateRandomPointOnCircle(2000, Random);
                if (SpawnShip(PirateShipType.FlagShip, pos, level, out Ship flagShip))
                {
                    flagShip.AI.AddEscortGoal(pirateBase);
                    AlertPlayerAboutPirateOps(PirateOpsWarning.Flagship);
                }
            }
        }

        void BuildStation(int level)
        {
            if (level % 3 != 0)
                return; // Build a station every 3 levels

            GetStations(out Array<Ship> stations);
            if (stations.Count >= level / 2)
                return; // too many stations

            if (GetBases(out Array<Ship> bases))
            {
                Ship selectedBase = Random.Item(bases);
                Planet planet     = selectedBase.GetTether();
                Vector2 pos       = planet?.Position ?? selectedBase.Position;

                Vector2 stationPos = pos.GenerateRandomPointOnCircle(2000, Random);
                if (SpawnShip(PirateShipType.Station, stationPos, level, out Ship station) && planet != null)
                    station.TetherToPlanet(planet);
            }
        }

        void AdvanceInTech(int level)
        {
            switch (level)
            {
                case 2: Owner.data.FuelCellModifier      = 1.2f.LowerBound(Owner.data.FuelCellModifier); break;
                case 3: Owner.data.FuelCellModifier      = 1.4f.LowerBound(Owner.data.FuelCellModifier); break;
                case 4: Owner.data.FTLPowerDrainModifier = 0.8f;                                         break;
            }

            Owner.data.SalvageSpeedMultiplier = 1f + 0.1f * (level - 2).LowerBound(0); // a tenth more salvage speed a level from level 3
            Owner.data.BaseShipLevel = level / 4;
            EmpireHullBonuses.RefreshBonuses(Owner);
        }

        bool BuildBaseInDeepSpace(int level)
        {
            if (!GetBaseSpotDeepSpace(out Vector2 pos))
                return false;

            if (!SpawnShip(PirateShipType.Base, pos, level, out Ship pirateBase)) 
                return false;

            AddGoalBase(pirateBase, pirateBase.SystemName); // SystemName is "Deep Space"
            return true;
        }

        bool BuildBaseInAsteroids(UniverseState u, int level)
        {
            if (GetBaseAsteroidsSpot(u, out Vector2 pos, out SolarSystem system)
                && SpawnShip(PirateShipType.Base, pos, level, out Ship pirateBase))
            {
                AddGoalBase(pirateBase, system.Name);
                system.SetPiratePresence(true);
                return true;
            }

            return BuildBaseInDeepSpace(level);
        }

        bool BuildBaseInLoneSystem(UniverseState u, int level)
        {
            if (GetLoneSystem(u, out SolarSystem system, includeReseachable: false))
            {
                Vector2 pos = system.Position.GenerateRandomPointOnCircle((system.Radius * 0.75f).LowerBound(10000), Random);
                if (SpawnShip(PirateShipType.Base, pos, level, out Ship pirateBase))
                {
                    AddGoalBase(pirateBase, system.Name);
                    system.SetPiratePresence(true);
                    return true;
                }
            }

            return BuildBaseInDeepSpace(level);
        }

        bool BuildBaseOrbitingPlanet(UniverseState u, NewBaseSpot spot, int level)
        {
            if (GetBasePlanet(u, spot, out Planet planet))
            {
                Vector2 pos = planet.Position.GenerateRandomPointOnCircle(planet.Radius + 2000, Random);
                if (SpawnShip(PirateShipType.Base, pos, level, out Ship pirateBase))
                {
                    pirateBase.TetherToPlanet(planet);
                    AddGoalBase(pirateBase, planet.System.Name);
                    planet.System.SetPiratePresence(true);
                    return true;
                }
            }

            return BuildBaseInDeepSpace(level);
        }

        bool GetBaseSpotDeepSpace(out Vector2 position)
        {
            position = Vector2.Zero;
            var sortedThreatLevels = ThreatLevels.SortedDescending(l => l.Value);
            var empires = new Array<Empire>();

            foreach (KeyValuePair<int, int> threatLevel in sortedThreatLevels)
                empires.Add(Universe.GetEmpireById(threatLevel.Key));

            // search for a hidden place near an empire from 400K to 300K
            bool tried = false;
            for (int i = 0; i <= 50; i++)
            {
                int spaceReduction = i * 2000;
                foreach (Empire victim in empires.Filter(e => !e.IsDefeated && e.GetOwnedSystems().Count > 0))
                {
                    SolarSystem system = Random.Item(victim.GetOwnedSystems());
                    var pos = PickAPositionNearSystem(system, 400000 - spaceReduction);
                    position = pos;
                    tried = true;
                    if (empires.Any(e => e.SensorNodes.Any(n => n.Position.InRadius(pos, n.Radius))))
                        continue; // seen by an empire, try another place

                    return true; // We found a position not in sensor range of any empire
                }
            }

            return tried; // no hidden place, so the base goes to the last place tried
        }

        Vector2 PickAPositionNearSystem(SolarSystem system, float radius)
        {
            Vector2 pos;
            do
            {
                pos = system.Position.GenerateRandomPointOnCircle(radius, Random);
            } while (!IsInUniverseBounds(system.Universe.Size, pos));

            return pos;
        }

        bool GetBaseAsteroidsSpot(UniverseState u, out Vector2 position, out SolarSystem system)
        {
            position   = Vector2.Zero;
            system     = null;

            if (!GetUnownedNormalSystems(u, out SolarSystem[] systems))
                return false;

            SolarSystem selectedSystem = Random.ItemFilter(systems,
                s => s.RingList.Any(r => r.Asteroids && s.InSafeDistanceFromRadiation(r.OrbitalDistance)));

            if (selectedSystem == null)
                return false;

            // Asteroids are guaranteed to be found because `selectedSystem` is filtered by r.Asteroids
            SolarSystem.Ring selectedRing = Random.ItemFilter(selectedSystem.RingList, r => r.Asteroids);
            float ringRadius = selectedRing.OrbitalDistance + Random.Int(-250, 250);
            position         = selectedSystem.Position.GenerateRandomPointOnCircle(ringRadius, Random);
            system           = selectedSystem;

            return position != Vector2.Zero;
        }

        bool GetBasePlanet(UniverseState u, NewBaseSpot spot, out Planet selectedPlanet)
        {
            selectedPlanet = null;
            if (!GetUnownedNormalSystems(u, out SolarSystem[] systems))
                return false;

            Array<Planet> planets = new Array<Planet>();
            for (int i = 0; i < systems.Length; i++)
            {
                SolarSystem system = systems[i];
                switch (spot)
                {
                    case NewBaseSpot.Habitable: 
                        planets.AddRange(system.PlanetList.Filter(p => p.Habitable 
                                         && p.InSafeDistanceFromRadiation())); 
                        break;
                    case NewBaseSpot.GasGiant: 
                        planets.AddRange(system.PlanetList.Filter(p => p.Category == PlanetCategory.GasGiant
                                         && !p.IsResearchable
                                         && p.InSafeDistanceFromRadiation())); 
                        break;
                }
            }

            if (planets.Count == 0)
                return false;

            selectedPlanet = Random.Item(planets);
            return selectedPlanet != null;
        }

        public bool RaidingThisShip(Ship ship)
        {
            return Owner.AI.HasGoal(g => g.TargetShip == ship);
        }

        void RemovePiratePresenceFromSystem()
        {
            foreach (SolarSystem system in Owner.Universe.Systems)
            {
                if (!system.ShipList.Any(s => s.IsPlatformOrStation && s.Loyalty.WeArePirates))
                    system.SetPiratePresence(false);
            }
        }

        public void ProcessShip(Ship ship, Ship pirateBase)
        {
            if (StaysAtBase(ship))
            {
                if (ship.AI.State != AIState.Orbit
                    && ship.AI.State != AIState.Escort
                    && ship.AI.State != AIState.Resupply)
                {
                    // We might use this ship for defense or future attacks
                    ship.AI.AddEscortGoal(pirateBase);
                }
            }
            else if (!ship.IsLanding && !ship.AI.FindGoal(ShipAI.Plan.LandOnPirateBase, out _))
            {
                ship.AI.OrderLandOnPirateBase(pirateBase);
            }
        }

        bool StaysAtBase(Ship ship)
        {
            if (ship.Name == Owner.data.PirateFlagShip || Remnants.IsRemnantDesign(Owner.Universe, ship.ShipData)) // a Remnant ship is kept and never taken in
                return true;

            return !ship.IsDefaultAssaultShuttle
                   && !SpawnedShips.Contains(ship.Id)
                   && !IsHauler(ship)
                   && !ShouldSalvageCombatShip(ship)
                   && !ShipsWeCanSpawn.Contains(ship.Name);
        }

        public void TakeInLandedShip(Ship ship)
        {
            if (ship.IsDefaultAssaultShuttle || SpawnedShips.Contains(ship.Id))
            {
                // We cannot salvage ships that we spawned
                // remove it with no benefits
                SpawnedShips.RemoveSwapLast(ship.Id);
                ship.QueueTotalRemoval();
                CleanUpSpawnedShips();
            }
            else
            {
                SalvageShip(ship);
            }
        }

        void CleanUpSpawnedShips()
        {
            for (int i = SpawnedShips.Count - 1; i >= 0;  i--)
            {
                int shipId = SpawnedShips[i];
                {
                    if (Owner.OwnedShips.All(s => s.Id != shipId))
                        SpawnedShips.RemoveAtSwapLast(i);
                }
            }
        }

        public void AdvanceInShips(int level)
        {
            string shipToAdd;
            switch (level)
            {
                case 5:  shipToAdd = Owner.data.PirateFighterImproved; break;
                case 6:  shipToAdd = Owner.data.PirateSlaverImproved;  break;
                case 7:  shipToAdd = Owner.data.PirateFrigateImproved; break;
                case 8:  shipToAdd = Owner.data.PirateFighterAdvanced; break;
                case 9:  shipToAdd = Owner.data.PirateSlaverAdvanced;  break;
                case 10: shipToAdd = Owner.data.PirateFrigateAdvanced; break;
                default:                                               return;
            }

            if (shipToAdd.NotEmpty())
            {
                ShipsWeCanSpawn.AddUnique(shipToAdd);
                IShipDesign fighter = ResourceManager.Ships.GetDesign(shipToAdd, throwIfError: false);
                if (fighter != null && fighter.HullRole == RoleName.fighter
                                    && !Owner.CanBuildShip(shipToAdd))
                {
                    Owner.AddBuildableShip(fighter); // For carriers to spawn the default fighters
                }
            }
            else
            {
                Log.Warning($"Could not find a default ship to add for {Owner.Name}, " +
                            "check their default ships in the race XML");
            }
        }

        int LevelSpawning;

        internal bool SpawnForLevel(int level, Func<bool> spawn)
        {
            try
            {
                LevelSpawning = level;
                return spawn();
            }
            finally
            {
                LevelSpawning = 0;
            }
        }

        public int Tier => TierAt(Owner.Universe, Math.Max(Level, LevelSpawning));

        public static int TierAt(UniverseState universe, int level)
        {
            float levelMultiplier = 1;
            switch (universe.P.Difficulty) // Don't let pirates spawn advanced tech too early at lower difficulty
            {
                case GameDifficulty.Normal: levelMultiplier = 0.7f; break;
                case GameDifficulty.Hard:   levelMultiplier = 0.8f; break;
            }

            float effectiveLevel = level * levelMultiplier;
            return effectiveLevel <= 4 ? 0 : effectiveLevel <= 9 ? 1 : 2;
        }

        public struct PirateForces
        {
            public readonly string Fighter;
            public readonly string Frigate;
            public readonly string BoardingShip;
            public readonly string Base;
            public readonly string Station;
            public readonly string FlagShip;
            public readonly string Random;

            public PirateForces(Empire pirates, int level) : this()
            {
                FlagShip = pirates.data.PirateFlagShip;
                int tier = TierAt(pirates.Universe, level);
                if (tier == 0)
                {
                    Fighter      = pirates.data.PirateFighterBasic;
                    Frigate      = pirates.data.PirateFrigateBasic;
                    BoardingShip = pirates.data.PirateSlaverBasic;
                    Base         = pirates.data.PirateBaseBasic;
                    Station      = pirates.data.PirateStationBasic;
                }
                else if (tier == 1)
                {
                    Fighter      = pirates.data.PirateFighterImproved;
                    Frigate      = pirates.data.PirateFrigateImproved;
                    BoardingShip = pirates.data.PirateSlaverImproved;
                    Base         = pirates.data.PirateBaseImproved;
                    Station      = pirates.data.PirateStationImproved;
                }
                else
                {
                    Fighter      = pirates.data.PirateFighterAdvanced;
                    Frigate      = pirates.data.PirateFrigateAdvanced;
                    BoardingShip = pirates.data.PirateSlaverAdvanced;
                    Base         = pirates.data.PirateBaseAdvanced;
                    Station      = pirates.data.PirateStationAdvanced;
                }

                Random = GetRandomShipFromSpawnList(pirates, out string shipName)
                       ? shipName : GetRandomDefaultShip(pirates);
            }

            bool GetRandomShipFromSpawnList(Empire empire, out string shipName)
            {
                shipName = "";
                if (empire.Pirates.ShipsWeCanSpawn?.Count > 0)
                    shipName = empire.Random.Item(empire.Pirates.ShipsWeCanSpawn);

                return shipName.NotEmpty();
            }

            string GetRandomDefaultShip(Empire empire) => empire.Random.RollDice(75) ? Fighter : Frigate;
        }

        public bool GetTarget(Empire victim, TargetType type, out Ship target)
        {
            target = null;
            Array<Ship> targets = new(); 
            var victimShips = type == TargetType.Projector ? victim.OwnedProjectors : victim.OwnedShips;
            
            for (int i = 0; i < victimShips.Count; i++)
            {
                Ship ship = victimShips[i];
                if (RaidingThisShip(ship) || ship.IsLaunchingOrLanding || ship.IsSalvagePlatform && type != TargetType.SalvagePlatform)
                    continue;

                switch (type)
                {
                    case TargetType.Shipyard         when ship.ShipData.IsShipyard:
                    case TargetType.FreighterAtWarp  when IsFreighterNoOwnedSystem(ship):
                    case TargetType.CombatShipAtWarp when IsCombatShipAtWarp(ship):
                    case TargetType.Research         when ship.IsResearchStation: 
                    case TargetType.Station          when ship.IsStation:
                    case TargetType.Platform         when ship.IsPlatform:
                    case TargetType.SalvagePlatform  when ship.IsSalvagePlatform && !ship.Dismantling: // one at work, not one taking itself apart
                    case TargetType.Projector:       targets.Add(ship); break; // Add all of above cases into targets
                }
            }

            if (targets.Count == 0)
                return false;

            if (type == TargetType.FreighterAtWarp)
            {
                var colonyShips = targets.Filter(t => t.ShipData.IsColonyShip);
                if (colonyShips.Length > 0 && Random.RollDice(30 + Level * 3))
                {
                    target = Random.Item(colonyShips);
                    return target != null;
                }
            }

            target = Random.Item(targets);
            return target != null;

            bool IsFreighterNoOwnedSystem(Ship ship)
            {
                return (ship.ShipData.IsColonyShip || ship.IsFreighter && ship.AI.FindGoal(ShipAI.Plan.DropOffGoods, out _)) 
                       && (ship.System == null || !ship.System.HasPlanetsOwnedBy(ship.Loyalty));
            }

            bool IsCombatShipAtWarp(Ship ship)
            {
                return !ship.IsPlatformOrStation && ship.BaseStrength > 0 && ship.IsInWarp;
            }
        }

        public void OrderEscortShip(Ship shipToEscort, Array<Ship> force)
        {
            if (force.Count == 0 || shipToEscort == null)
                return;

            for (int i = 0; i < force.Count; i++)
            {
                Ship ship = force[i];
                ship.AI.AddEscortGoal(shipToEscort);
            }
        }

        public void OrderAttackShip(Ship target, Array<Ship> force)
        {
            if (force.Count == 0 || target == null)
                return;

            for (int i = 0; i < force.Count; i++)
            {
                Ship ship = force[i];
                ship.AI.OrderAttackPriorityTarget(target);
            }
        }

        public bool SpawnBoardingShip(Ship targetShip, Vector2 where, out Ship boardingShip)
        {
            if (SpawnShip(PirateShipType.Boarding, where, Level, out boardingShip))
                boardingShip.AI.OrderAttackSpecificTarget(targetShip);

            return boardingShip != null;
        }

        float GaugeNeededStrForForce(Ship targetShip)
        {
            if (targetShip == null)
                return 0;

            float enemyStr = targetShip.AI.FriendliesNearby.Sum(s => s.BaseStrength);

            float maxStrModifier       = ((int)Universe.P.Difficulty + 1) * 0.25f; // easy will be 25%
            float availableStrModifier = (float)Level / MaxLevel;

            return (enemyStr * maxStrModifier * availableStrModifier).LowerBound(Level * 1000);
        }

        public bool SpawnForce(Ship targetShip, Vector2 pos, float radius, out Array<Ship> force)
        {
            float currentStr = GaugeNeededStrForForce(targetShip);
            force = new Array<Ship>();
            while (currentStr.Greater(0) && force.Count <= Level * 10) 
            {
                Vector2 finalPos = pos.GenerateRandomPointOnCircle(radius, Random);
                if (SpawnShip(PirateShipType.Random, finalPos, Level, out Ship ship))
                {
                    force.Add(ship);
                    currentStr -= ship.BaseStrength;
                    continue;
                }

                currentStr -= 1000; // Safety exit
            }

            return force.Count > 0;
        }

        bool SpawnShip(PirateShipType shipType, Vector2 where, int level, out Ship pirateShip)
        {
            PirateForces forces = new PirateForces(Owner, level);
            string shipName = "";
            pirateShip = null;

            switch (shipType)
            {
                case PirateShipType.Fighter:  shipName = forces.Fighter;      break;
                case PirateShipType.Frigate:  shipName = forces.Frigate;      break;
                case PirateShipType.Boarding: shipName = forces.BoardingShip; break;
                case PirateShipType.Base:     shipName = forces.Base;         break;
                case PirateShipType.Station:  shipName = forces.Station;      break;
                case PirateShipType.FlagShip: shipName = forces.FlagShip;     break;
                case PirateShipType.Random:   shipName = forces.Random;       break;
            }

            if (shipName.NotEmpty())
            {
                pirateShip = Ship.CreateShipAtPoint(Owner.Universe, shipName, Owner, where);
                if (pirateShip != null)
                    SpawnedShips.Add(pirateShip.Id);
                else
                    Log.Warning($"Could not spawn required pirate ship named {shipName} for {Owner.Name}, check race xml");
            }
            else
            {
                Log.Warning($"Pirate ship name was empty for {Owner.Name}, check race xml for typos");
            }

            return shipName.NotEmpty() && pirateShip != null;
        }

        void SalvageShip(Ship ship)
        {
            if (IsHauler(ship))
                SalvageFreighter(ship);
            else 
                SalvageCombatShip(ship);
        }

        // a freighter, a colony ship or a salvage ship, which a base takes in for a chance to level up, never keeping it or spawning its like
        public static bool IsHauler(Ship ship) => ship.IsFreighter || ship.IsSalvageShip || ship.ShipData.IsColonyShip;

        void SalvageFreighter(Ship freighter)
        {
            TryLevelUp(freighter.Universe);
            freighter.QueueTotalRemoval();
        }

        void SalvageCombatShip(Ship ship)
        {
            if (ShouldSalvageCombatShip(ship)) 
            {
                // We can use this ship in future endeavors, ha ha ha!
                if (ship.BaseStrength.Greater(0))
                    ShipsWeCanSpawn.AddUnique(ship.Name);

                TryLevelUp(ship.Universe);
            }

            ship.QueueTotalRemoval();
        }

        bool ShouldSalvageCombatShip(Ship ship)
        {
            if (ship.BaseStrength.AlmostZero())
                return true;

            // we can salvage ships which are not in our spawn list.
            // But we always keep the big ships. Pirates cannot spawn bigger ships
            if (ShipsWeCanSpawn.Contains(ship.Name))
                return false;

            return ship.ShipData.HullRole != RoleName.capital
                   && ship.ShipData.HullRole != RoleName.battleship
                   && ship.ShipData.HullRole != RoleName.cruiser;
        }

        void PopulateDefaultBasicShips(bool fromSave)
        {
            Owner.ClearShipsWeCanBuild();
            if (Owner.data.PirateFighterBasic.NotEmpty() &&
                !Owner.CanBuildShip(Owner.data.PirateFighterBasic))
            {
                if (ResourceManager.Ships.GetDesign(Owner.data.PirateFighterBasic, out IShipDesign fighter))
                    Owner.AddBuildableShip(fighter); // For carriers
            }

            if (!fromSave)
            {
                AddToShipWeCanSpawn(Owner.data.PirateFighterBasic, "Basic Fighter");
                AddToShipWeCanSpawn(Owner.data.PirateFrigateBasic, "Basic Frigate");
                AddToShipWeCanSpawn(Owner.data.PirateSlaverBasic, "Basic Slaver");
            }
            else
            {
                // TODO - restore fighters to ship we can build
            }

            void AddToShipWeCanSpawn(string shipName, string whichType)
            {
                if (shipName.NotEmpty())
                    ShipsWeCanSpawn.AddUnique(shipName);
                else
                    Log.Warning($"Could not find a {whichType} in {Owner.Name} race xml");
            }
        }

        public void ExecuteProtectionContracts(Empire victim, Ship shipToDefend)
        {
            foreach (Empire faction in Universe.PirateFactions.Filter(f => f != Owner))
            {
                if (victim.IsNAPactWith(faction))
                {
                    int executeChance = faction.Pirates.Level * 3;
                    if (Random.RollDice(executeChance))
                    {
                        faction.Pirates.AddGoalProtection(victim, shipToDefend);
                        return;
                    }
                }
            }
        }

        public void ExecuteVictimRetaliation(Empire victim)
        {
            if (victim.isPlayer || !victim.CanBuildFrigates)
                return; // Players should attack pirate bases themselves and Ai should attack them only if they have frigates

            int currentAssaultGoals = victim.AI.SearchForGoals(GoalType.AssaultPirateBase).Count;
            int maxAssaultGoals     = ((int)(Universe.P.Difficulty + 1)).UpperBound(3);
            if (currentAssaultGoals >= maxAssaultGoals || victim.data.TaxRate > 0.8f) 
                return;

            if (FoundClosestKnownUntargetedPirateBase(victim, out Ship pirateBase) || Random.RollDice(Level))
            {
                Goal goal = new AssaultPirateBase(victim, Owner, pirateBase);
                victim.AI.AddGoal(goal);
            }
        }

        public void KillBaseReward(Empire killer, Ship killedShip)
        {
            if (!GetBases(out Array<Ship> bases)    
                || !bases.Any(b => b == killedShip)
                || killer.IsFaction)
            {
                return; // The killed ship is not a pirate base or not relevant
            }

            float reward = (500 + Random.RollDie(1000) + Level * 100).RoundUpToMultipleOf(10);
            killer.AddMoney(reward);
            if (killer.isPlayer)
                Owner.Universe.Notifications.AddDestroyedPirateBase(killedShip, reward);
        }

        bool FoundClosestKnownUntargetedPirateBase(Empire victim, out Ship pirateBase)
        {
            pirateBase = null;
            if (!GetBases(out Array<Ship> bases))
                return false;

            var potentialClusters = victim.AI.ThreatMatrix.GetPirateBases(Owner);
            if (potentialClusters.Length == 0)
                return false;

            Vector2 center = victim.WeightedCenter;
            var sortedClusters = potentialClusters.Sorted(c => c.Position.SqDist(center));
            foreach (var cluster in sortedClusters)
            {
                for (int i = 0; i < cluster.Ships.Length; i++)
                {
                    Ship ship = cluster.Ships[i];
                    if (bases.Any(b => b == ship) && !victim.AI.HasAssaultPirateBaseTask(ship, out _))
                    {
                        pirateBase = ship;
                        return true;
                    }
                }
            }

            return false;
        }

        public bool CanDoAnotherRaid(out int numRaids)
        {
            numRaids = Owner.AI.CountGoals(g => g.IsRaid);
            return numRaids < Level;
        }

        enum NewBaseSpot
        {
            AsteroidBelt,
            GasGiant,
            Habitable,
            DeepSpace,
            LoneSystem
        }

        enum PirateOpsWarning
        {
            LevelUp,
            LevelDown,
            Flagship
        }

        public enum TargetType
        {
            FreighterAtWarp,
            CombatShipAtWarp,
            Projector,
            Shipyard,
            Station,
            Platform,
            Research,
            SalvagePlatform
        }
    }

    public enum PirateShipType
    {
        Fighter,
        Frigate,
        Boarding,
        Base,
        Station,
        FlagShip,
        Random
    }
}
