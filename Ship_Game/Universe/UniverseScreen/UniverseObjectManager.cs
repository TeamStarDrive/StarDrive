using System;
using System.Collections.Generic;
using System.Threading;
using SDUtils;
using Ship_Game.AI;
using Ship_Game.Gameplay;
using Ship_Game.Ships;
using Ship_Game.Spatial;
using Ship_Game.Universe;
using Ship_Game.Utils;

namespace Ship_Game
{
    /// <summary>
    /// Encapsulates universe object and entity management
    /// </summary>
    public class UniverseObjectManager
    {
        public UniverseScreen Universe;
        readonly UniverseState UState;
        readonly SpatialManager Spatial;

        /// <summary>
        /// Should be TRUE by default. Can be used to detect threading issues.
        /// </summary>
        public bool EnableParallelUpdate = true;

        /// <summary>
        /// Maximum parallel tasks if EnableParallelUpdate is turned on
        /// </summary>
        public readonly int MaxTaskCores = Parallel.NumPhysicalCores - 1;

        /// <summary>
        /// All objects: ships, projectiles, beams
        /// </summary>
        readonly GameObjectList<GameObject> Objects = new();

        /// <summary>
        /// All ships
        /// </summary>
        readonly GameObjectList<Ship> Ships = new();

        /// <summary>
        /// All projectiles: projectiles, beams
        /// </summary>
        readonly GameObjectList<Projectile> Projectiles = new();

        readonly Array<Ship> Touchdowns = new();
        readonly Array<Ship> FleetHeals = new();

        public readonly AggregatePerfTimer TotalTime = new();
        public readonly AggregatePerfTimer ListTime = new();
        public readonly AggregatePerfTimer SysShipsPerf = new();
        public readonly AggregatePerfTimer SysPerf   = new();
        public readonly AggregatePerfTimer ShipsPerf = new();
        public readonly AggregatePerfTimer ShipAiPerf = new();
        public readonly AggregatePerfTimer ProjPerf  = new();
        public readonly AggregatePerfTimer SensorPerf = new();
        public readonly AggregatePerfTimer VisPerf   = new();
        public readonly AggregatePerfTimer ObjectRemoval = new();

        public Ship[] VisibleShips { get; private set; } = Empty<Ship>.Array;
        public Projectile[] VisibleProjectiles { get; private set; } = Empty<Projectile>.Array;
        public Beam[] VisibleBeams { get; private set; } = Empty<Beam>.Array;

        /// <summary>
        /// Number of currently tracked ships
        /// </summary>
        public int NumShips => Ships.NumBackingItems;

        /// <summary>
        /// Number of currently tracked projectiles
        /// </summary>
        public int NumProjectiles => Projectiles.NumBackingItems;

        /// <summary>
        /// Currently submitted objects (excludes pending)
        /// </summary>
        public Ship[] GetShips() => Ships.GetItems();

        /// <summary>
        /// Currently submitted projectiles and beams
        /// </summary>
        public Projectile[] GetProjectiles() => Projectiles.GetItems();

        public UniverseObjectManager(UniverseScreen uScreen, UniverseState uState, SpatialManager spatial)
        {
            Universe = uScreen;
            UState = uState;
            Spatial = spatial;
        }

        // For TESTING
        public Ship FindShip(int id) => Ships.Find(id);
        public bool ContainsShip(int id) => Ships.Contains(id);

        // SLOW: a locked copy of every projectile and beam, pending ones included; for rare events and unit tests
        public Projectile[] GetAllProjectilesAndBeams()
        {
            return Projectiles.GetBackItemsSlow();
        }

        // SLOW: a locked copy of every ship, pending ones included; for rare events
        public Ship[] GetAllShipsSlow() => Ships.GetBackItemsSlow();

        // NOTE: SLOW !! Should only be used for UNIT TESTS
        // Only returns projectiles NOT BEAMS
        public Projectile[] GetProjectiles(Ship ship)
        {
            var projectiles = Projectiles.GetBackItemsSlow();
            return projectiles.Filter(
                p => p.Active && p.Type == GameObjectType.Proj && p.Owner == ship);
        }

        /// <summary>DEFERRED: Thread-safely Adds a new Object to the Universe</summary>
        public void Add(GameObject go)
        {
            if (go.Type == GameObjectType.Ship)
            {
                Add((Ship)go);
            }
            else if (go.Type == GameObjectType.Beam || go.Type == GameObjectType.Proj)
            {
                Add((Projectile)go);
            }
        }
        /// <summary>Thread-safely Adds a new Ship to the Universe</summary>
        public void Add(Ship ship)
        {
            ship.ReinsertSpatial = true;
            Ships.Add(ship);
            Objects.Add(ship);
            UState.OnShipAdded(ship);
        }
        /// <summary>Thread-safely Adds a new PROJECTILE or BEAM to the Universe</summary>
        public void Add(Projectile projectile)
        {
            projectile.ReinsertSpatial = true;
            Projectiles.Add(projectile);
            Objects.Add(projectile);
        }

        /// <summary>Thread-safely Adds Ships to the Universe</summary>
        public void AddRange(IReadOnlyList<Ship> ships)
        {
            Ships.AddRange(ships);
            Objects.AddRange(ships);
            foreach (Ship ship in ships)
            {
                ship.ReinsertSpatial = true;
                UState.OnShipAdded(ship);
            }
        }
        /// <summary>Thread-safely Adds Projectiles to the Universe</summary>
        public void AddRange(IReadOnlyList<Projectile> projectiles)
        {
            Projectiles.AddRange(projectiles);
            Objects.AddRange(projectiles);
            foreach (Projectile projectile in projectiles)
            {
                projectile.ReinsertSpatial = true;
                if (projectile is ChainBeam { Active: true })
                    ChainBoltBorn();
            }
        }

        public void Clear()
        {
            Ships.ApplyChanges();

            var ships = Ships.GetItems();
            for (int i = 0; i < ships.Length; ++i)
                ships[i].RemoveFromUniverseUnsafe();

            Ships.ClearAndApplyChanges();
            Projectiles.ClearAndApplyChanges();
            Objects.ClearAndApplyChanges();
            ChainBoltsAlive = 0;
            lock (Touchdowns)
                Touchdowns.Clear();
            lock (FleetHeals)
                FleetHeals.Clear();
            lock (Settlings)
                Settlings.Clear();

            Spatial.Clear();
        }
        
        /// <summary>
        /// Perform multiple steps to update all universe objects
        /// -) Updates object lists, removing dead objects
        /// -) Updates all systems, assigning ships to systems
        /// -) Updates all ships and modules
        /// -) Updates spatial subdivision information for world objects
        /// -) Resolves collisions between all world objects
        /// -) Updates list of visible Ships, Projectiles, Beams
        /// </summary>
        /// <param name="timeStep"></param>
        public void Update(FixedSimTime timeStep)
        {
            // crash in findnearby when on game over screen
            if (UState.GameOver || Universe.IsExiting)
                return;

            TotalTime.Start();
            UState.SimSeconds += timeStep.FixedTime;

            bool isRunning = timeStep.FixedTime > 0f;

            // only remove and kill objects if game is not paused; while saving, loyalty changes wait until the save is written
            UpdateLists(removeInactiveObjects: isRunning, applyLoyaltyChanges: !Universe.IsSaving);
            UpdateAllSystems(timeStep);
            UpdateAllShips(timeStep);
            HandOverTouchdowns();
            HandOverFleetHeals();
            UpdateAllProjectiles(timeStep);

            if (isRunning)
            {
                // spatial update will automatically:
                //   add objects with no spatial Id
                //   remove objects that are !Active
                //   update objects that have spatial Id
                {
                    var objects = Objects.GetItems();
                    Spatial.Update(objects);
                    // remove inactive objects only after Spatial has seen them as inactive
                    ObjectRemoval.Start();
                    Objects.RemoveInActiveAndApplyChanges();
                    ObjectRemoval.Stop();
                }

                // trigger all Hit events
                Spatial.CollideAll(timeStep, showCollisions: UState.Debug);

                FireChainPulses();
                
                // update empire borders after ships were moved
                // TODO: this should be split into two stages
                UpdateAllEmpireContactsAndBorders(timeStep);

                // update sensors AFTER spatial update, but only if we are not paused!
                // more like ScanForTargets ?
                UpdateAllSensors(timeStep);

                // now that we have a complete view of the universe
                // allow ships to make decisions
                UpdateAllShipAI(timeStep);
                SettleQueuedColonies();
            }

            UpdateVisibleObjects();

            TotalTime.Stop();
        }

        /// <summary>
        /// Run once after save is loaded to restore object visibility
        /// </summary>
        public void InitializeFromSave()
        {
            UpdateLists(removeInactiveObjects: true);
            UpdateAllSystems(FixedSimTime.Zero);
            {
                var objects = Objects.GetItems();
                Spatial.Update(objects);
            }
            UpdateAllSensors(FixedSimTime.Zero);
            UpdateAllEmpireContactsAndBorders(FixedSimTime.Zero);
            UpdateVisibleObjects();
        }

        /// <summary>
        /// Updates master objects lists, removing inactive objects.
        /// This can be called multiple times without serious side effects.
        /// It makes sure cached lists are synced to current universe state
        /// </summary>
        public void UpdateLists(bool removeInactiveObjects = true, bool applyLoyaltyChanges = true)
        {
            ListTime.Start();

            Ships.ApplyChanges();
            Projectiles.ApplyChanges();
            Objects.ApplyChanges();

            var ships = Ships.GetItems();
            for (int i = 0; i < ships.Length; ++i)
            {
                Ship ship = ships[i];
                if (ship.Active && applyLoyaltyChanges)
                {
                    // apply loyalty change and make sure it's reinserted to Spatial with new loyalty
                    bool loyaltyChanged = ship.LoyaltyTracker.Update(ship);
                    if (loyaltyChanged)
                        ship.ReinsertSpatial = true;
                }

                // a ship can be removed as it changes hands, so this comes after the loyalty change
                if (!ship.Active && removeInactiveObjects)
                {
                    UState.OnShipRemoved(ship);
                    ship.LeaveDerelict();
                    ship.RemoveFromUniverseUnsafe();
                }
            }

            if (removeInactiveObjects)
            {
                Ships.RemoveInActiveAndApplyChanges();

                var projectiles = Projectiles.GetItems();
                for (int i = 0; i < projectiles.Length; ++i)
                {
                    Projectile proj = projectiles[i];
                    if (proj.Active)
                    {
                        if (proj.DieNextFrame || 
                            (proj.Type == GameObjectType.Beam && proj.Owner?.Active == false))
                        {
                            proj.Die(proj, false);
                        }
                    }
                }

                Projectiles.RemoveInActiveAndApplyChanges();
            }

            for (int x = 0; x < UState.Empires.Count; x++)
            {
                var empire = UState.Empires[x];
                empire.EmpireShips.UpdatePublicLists();
            }

            ListTime.Stop();
        }

        void UpdateAllSystems(FixedSimTime timeStep)
        {
            if (Universe.IsExiting)
                return;

            SysShipsPerf.Start();
            UpdateSolarSystemShips();
            SysShipsPerf.Stop();

            SysPerf.Start();
            {
                for (int i = 0; i < UState.Systems.Count; ++i)
                {
                    // TODO: SolarSystem.Update is not thread safe because of resource loading
                    SolarSystem system = UState.Systems[i];
                    // also updates all planet positions
                    system.Update(timeStep, Universe);
                }

                UState.PlanetsTree.UpdateAll(UState.Planets.ToArr());
            }
            SysPerf.Stop();
        }

        readonly HashSet<int> ShipsInSystems = new(); // by Ship.Id
        // ships that entered a system with salvageable derelicts this step, and the player's that entered any, for its drifting ones, gathered under the ShipsInSystems lock
        readonly Array<Ship> EnteredDerelictSystems = new();

        void UpdateSolarSystemShips()
        {
            Ship[] allShips = Ships.GetItems();
            ShipsInSystems.Clear();

            void UpdateSystems(int start, int end)
            {
                HashSet<int> shipsInSystems = new();
                Array<Ship> entered = null;
                for (int i = start; i < end; ++i)
                {
                    SolarSystem system = UState.Systems[i];
                    system.ShipList.Clear();
                    if (allShips.Length == 0)
                        continue; // all ships were killed, nothing to do here

                    //int debugId = (system.Name == "Opteris") ? 11 : 0;
                    SpatialObjectBase[] shipsInSystem = Spatial.FindNearby(GameObjectType.Ship,
                                                                           system.Position, system.Radius,
                                                                           maxResults:allShips.Length/*, debugId:debugId*/);
                    for (int j = 0; j < shipsInSystem.Length; ++j)
                    {
                        var ship = (Ship)shipsInSystem[j];

                        system.ShipList.Add(ship);
                        shipsInSystems.Add(ship.Id); // this ship was seen in a system

                        if (ship.System != system && (system.Derelicts.Count > 0 || ship.Loyalty.isPlayer))
                            (entered ??= new()).Add(ship);
                        ship.SetSystem(system);
                    }
                }

                lock (ShipsInSystems)
                {
                    foreach (int id in shipsInSystems)
                        ShipsInSystems.Add(id);
                    if (entered != null)
                        EnteredDerelictSystems.AddRange(entered);
                }
            }

            //UpdateSystems(0, UState.Systems.Count);
            Parallel.For(UState.Systems.Count, UpdateSystems, MaxTaskCores);

            try
            {
                for (int i = 0; i < EnteredDerelictSystems.Count; ++i)
                    UState.Derelicts.Enter(EnteredDerelictSystems[i]);
            }
            finally
            {
                EnteredDerelictSystems.Clear();
            }
        }

        void UpdateAllShips(FixedSimTime timeStep)
        {
            ShipsPerf.Start();

            Ship[] allShips = Ships.GetItems();

            void UpdateShips(int start, int end)
            {
                bool debug = UState.Debug;
                for (int i = start; i < end; ++i)
                {
                    Ship ship = allShips[i];
                    ship.Update(timeStep);
                    ship.UpdateModulePositions(timeStep);
                    // make sure dying ships can be seen. and show all ships in DEBUG
                    if ((ship.Loyalty.AlliedWithPlayer ||
                        ship.Dying && ship.KnownByEmpires.KnownByPlayer(UState))
                        || debug)
                    {
                        ship.KnownByEmpires.SetSeen(UState.Player);
                    }
                }
            }

            if (EnableParallelUpdate)
                Parallel.For(allShips.Length, UpdateShips, MaxTaskCores);
            else
                UpdateShips(0, allShips.Length);

            ShipsPerf.Stop();
        }

        public void QueueTouchdown(Ship ship)
        {
            lock (Touchdowns)
                Touchdowns.Add(ship);
        }

        void HandOverTouchdowns()
        {
            Ship[] touchdowns;
            lock (Touchdowns)
            {
                if (Touchdowns.IsEmpty)
                    return;
                touchdowns = Touchdowns.ToArray();
                Touchdowns.Clear();
            }

            foreach (Ship ship in touchdowns)
                ship.HandOverAfterTouchdown();
        }

        public void QueueFleetHeal(Ship ship)
        {
            lock (FleetHeals)
                FleetHeals.Add(ship);
        }

        static readonly IComparer<Ship> ById = Comparer<Ship>.Create((a, b) => a.Id.CompareTo(b.Id));

        void HandOverFleetHeals()
        {
            lock (FleetHeals)
            {
                if (FleetHeals.IsEmpty)
                    return;
                try
                {
                    FleetHeals.Sort(ById);
                    for (int i = 0; i < FleetHeals.Count; ++i)
                        FleetHeals[i].HealFleetSquads();
                }
                finally
                {
                    FleetHeals.Clear();
                }
            }
        }

        // colony ships at their planet, queued from the parallel ship AI
        readonly Array<(Ship Ship, ShipAI.ShipGoal Goal)> Settlings = new();
        static readonly IComparer<(Ship Ship, ShipAI.ShipGoal Goal)> BySettlerId =
            Comparer<(Ship Ship, ShipAI.ShipGoal Goal)>.Create((a, b) => a.Ship.Id.CompareTo(b.Ship.Id));

        public void QueueSettling(Ship colonyShip, ShipAI.ShipGoal goal)
        {
            lock (Settlings)
                Settlings.Add((colonyShip, goal));
        }

        void SettleQueuedColonies()
        {
            if (Settlings.IsEmpty)
                return;
            try
            {
                if (Settlings.Count > 1) // in ship order
                    Settlings.Sort(BySettlerId);
                for (int i = 0; i < Settlings.Count; ++i)
                    Settlings[i].Ship.AI.Settle(Settlings[i].Goal);
            }
            finally
            {
                Settlings.Clear();
            }
        }

        // chain lightning bolts with a pulse due, queued from the parallel projectile update
        readonly Array<ChainBeam> DueChainPulses = new();
        int ChainBoltsAlive; // changed on the parallel updates
        public bool HasChainBolts => ChainBoltsAlive > 0;
        internal void ChainBoltBorn() => Interlocked.Increment(ref ChainBoltsAlive);
        internal void ChainBoltDied() => Interlocked.Decrement(ref ChainBoltsAlive);
        static readonly IComparer<ChainBeam> ByBoltId = Comparer<ChainBeam>.Create((a, b) => a.Id.CompareTo(b.Id));

        public void QueueChainPulse(ChainBeam bolt)
        {
            lock (DueChainPulses)
                DueChainPulses.Add(bolt);
        }

        public void FireChainPulses()
        {
            if (DueChainPulses.Count == 0)
                return;
            try
            {
                if (DueChainPulses.Count > 1) // in bolt order
                    DueChainPulses.Sort(ByBoltId);
                for (int i = 0; i < DueChainPulses.Count; ++i)
                    DueChainPulses[i].FireDuePulses();
            }
            finally
            {
                for (int i = 0; i < DueChainPulses.Count; ++i)
                    DueChainPulses[i].Queued = false; // they queue again next step
                DueChainPulses.Clear();
            }
        }

        void UpdateAllProjectiles(FixedSimTime timeStep)
        {
            ProjPerf.Start();

            if (timeStep.FixedTime > 0)
            {
                Projectile[] allProjectiles = Projectiles.GetItems();
                void UpdateProjectiles(int start, int end)
                {
                    for (int i = start; i < end; ++i)
                    {
                        Projectile proj = allProjectiles[i];
                        proj.Update(timeStep);
                    }
                }

                if (EnableParallelUpdate)
                    Parallel.For(allProjectiles.Length, UpdateProjectiles, MaxTaskCores);
                else
                    UpdateProjectiles(0, allProjectiles.Length);
            }

            ProjPerf.Stop();
        }

        public int Scans;
        public int ScansPerSec;
        int ScansAcc;

        void UpdateAllSensors(FixedSimTime timeStep)
        {
            SensorPerf.Start();
            Scans = 0;

            Ship[] allShips = Ships.GetItems();
            void UpdateSensors(int start, int end)
            {
                for (int i = start; i < end; ++i)
                {
                    Ship ship = allShips[i];
                    if (ship.Active && !ship.Dying)
                        ship.UpdateSensors(timeStep);
                }
            }

            if (EnableParallelUpdate)
                Parallel.For(allShips.Length, UpdateSensors, MaxTaskCores);
            else
                UpdateSensors(0, allShips.Length);

            ScansAcc += Scans;

            if (SensorPerf.Stop())
            {
                ScansPerSec = ScansAcc;
                ScansAcc = 0;
            }
        }

        void UpdateAllEmpireContactsAndBorders(FixedSimTime timeStep)
        {
            // sensor scan is heavy
            Universe.EmpireInfluPerf.Start();

            Empire[] allEmpires = UState.Empires.ToArr();
            void UpdateContactsAndBorders(int start, int end)
            {
                for (int i = start; i < end; ++i)
                {
                    Empire empireToUpdate = allEmpires[i];
                    empireToUpdate.UpdateContactsAndBorders(Universe, timeStep);
                }
            }

            if (EnableParallelUpdate)
                Parallel.For(allEmpires.Length, UpdateContactsAndBorders, MaxTaskCores);
            else
                UpdateContactsAndBorders(0, allEmpires.Length);

            Universe.EmpireInfluPerf.Stop();
        }

        void UpdateAllShipAI(FixedSimTime timeStep)
        {
            ShipAiPerf.Start();
            Ship[] allShips = Ships.GetItems();
            void UpdateAI(int start, int end)
            {
                for (int i = start; i < end; ++i)
                {
                    Ship ship = allShips[i];
                    if (ship.Active && !ship.Dying && !ship.EMPDisabled && !ship.IsLanding)
                        ship.AI.Update(timeStep);
                }
            }

            if (EnableParallelUpdate)
                Parallel.For(allShips.Length, UpdateAI, MaxTaskCores);
            else
                UpdateAI(0, allShips.Length);

            ShipAiPerf.Stop();
        }

        void UpdateVisibleObjects()
        {
            VisPerf.Start();

            AABoundingBox2D visibleWorld = Universe.VisibleWorldRect;

            Projectile[] projs = Empty<Projectile>.Array;
            Beam[] beams = Empty<Beam>.Array;

            // Visible-rect query caps raised from 1024 ships / 2048 projs / 2048
            // beams to 8192 each. The old caps were fine for vanilla battles but
            // megabattles (Combined Arms) routinely exceed 1024 ships in frame —
            // capped queries dropped the far ones, flagged them InFrustum=false
            // even when geometrically on screen, and their SOs flipped to
            // Visibility.None. Players saw ships intermittently disappear while
            // their projectiles kept firing. 8192 covers any realistic battle;
            // the qtree walk cost is bounded by rect size, not by this number.
            if (UState.IsPlanetViewOrCloser)
            {
                projs = Spatial.FindNearby(GameObjectType.Proj, visibleWorld, 8192)
                               .FastCast<SpatialObjectBase, Projectile>();

                beams = Spatial.FindNearby(GameObjectType.Beam, visibleWorld, 8192)
                               .FastCast<SpatialObjectBase, Beam>();
            }

            Ship[] ships = Spatial.FindNearby(GameObjectType.Ship, visibleWorld, 8192)
                                  .FastCast<SpatialObjectBase, Ship>();

            // Reset frustum value for ship visible in previous frame
            SetInFrustum(VisibleProjectiles, false);
            SetInFrustum(VisibleBeams, false);
            SetInFrustum(VisibleShips, false);

            // And now set this frame's objects as visible
            SetInFrustum(projs, true);
            SetInFrustum(beams, true);
            SetInFrustum(ships, true);

            VisibleProjectiles = projs;
            VisibleBeams = beams;
            VisibleShips = ships;

            VisPerf.Stop();
        }

        static void SetInFrustum<T>(T[] objects, bool inFrustum) where T : GameObject
        {
            for (int i = 0; i < objects.Length; ++i)
                objects[i].InFrustum = inFrustum;
        }
    }
}
