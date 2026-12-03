using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDUtils;
using Ship_Game;
using Ship_Game.AI;
using Ship_Game.Empires;
using Ship_Game.Gameplay;
using Ship_Game.Ships;
using UnitTests.Ships;
using Vector2 = SDGraphics.Vector2;
#pragma warning disable CA2213

namespace UnitTests.AITests.Ships
{
    [TestClass]
    public class ShipAICombatTests : StarDriveTest
    {
        TestShip Us, ScoutTarget, RocketFTarget, CorvetteTarget, FrigateTarget, CarrierTarget;
        readonly FixedSimTime EnemyScanInterval = new FixedSimTime(EmpireConstants.EnemyScanInterval);
        const string ScoutName = "Vulcan Scout";
        const string RocketFName = "Rocket Scout";
        const string CorvetteName = "Hornet mk2-a";
        const string FrigateName = "TEST_Spearhead mk1-a";
        const string CarrierName = "Light Carrier mk1-a";
        const string ProjectorName = "Subspace Projector";

        public ShipAICombatTests()
        {
            LoadStarterShips(ScoutName, RocketFName, CorvetteName, FrigateName, CarrierName, ProjectorName);
            CreateUniverseAndPlayerEmpire("Human");
            AssertEqual(0, UState.Objects.NumShips);

            // settings these flags to get detailed and readable debug output
            UState.Objects.EnableParallelUpdate = false;
            ShipAI.EnableTargetPriorityDebug = true;
        }

        TestShip SpawnNonCombat(string name, Ship_Game.Empire loyalty, float x, float y)
        {
            var ship = SpawnShip(name, loyalty, new Vector2(x, y));
            ship.AI.SetCombatTriggerDelay(10f); // disable firing weapons
            ship.AI.TargetProjectiles = true;
            if (ship != Us && Us != null) // Rotate to LOOK AT our ship
                ship.Rotation = ship.Position.DirectionToTarget(Us.Position).ToRadians();
            if (ship.DesignRole == RoleName.carrier)
                ship.Carrier.DisableFighterLaunch = true;
            return ship;
        }

        void SpawnOurShip(string name)
        {
            Us = SpawnNonCombat(name, Player, 0, 0.1f);
            RunObjectsSim(TestSimStep);
            Assert.IsFalse(Us.InCombat, "ship should not be in combat yet");
            Assert.IsTrue(Us.Active, "Our ship should be Active");
            AssertEqual(Us, Universe.UState.Objects.FindShip(Us.Id), "Our ship should be in UniverseObjectManager");
        }

        void SpawnEnemyShips()
        {
            ScoutTarget = SpawnNonCombat(ScoutName, Enemy, 0, -800);
            RocketFTarget = SpawnNonCombat(RocketFName, Enemy, 0, -900);
            RunObjectsSim(EnemyScanInterval);
            AssertEqual(1+2, UState.Objects.NumShips, "Expected limited # of Ships in AI Combat test");
            PrintTargets();
        }

        void SpawnStrongerEnemyGroup()
        {
            ScoutTarget = SpawnNonCombat(ScoutName, Enemy, 0, -500);
            RocketFTarget = SpawnNonCombat(RocketFName, Enemy, 0, -530);
            CorvetteTarget = SpawnNonCombat(CorvetteName, Enemy, 0, -540);
            FrigateTarget = SpawnNonCombat(FrigateName, Enemy, 0, -650);
            RunObjectsSim(EnemyScanInterval);
            AssertEqual(1+4, UState.Objects.NumShips, "Expected limited # of Ships in AI Combat test");
            PrintTargets();
        }

        void SpawnStrongEnemyGroupWithCarrier()
        {
            ScoutTarget = SpawnNonCombat(ScoutName, Enemy, 0, -500);
            RocketFTarget = SpawnNonCombat(RocketFName, Enemy, 0, -530);
            CorvetteTarget = SpawnNonCombat(CorvetteName, Enemy, 0, -560);
            FrigateTarget = SpawnNonCombat(FrigateName, Enemy, 0, -650);
            CarrierTarget = SpawnNonCombat(CarrierName, Enemy, 0, -700);
            RunObjectsSim(EnemyScanInterval);
            AssertEqual(1+5, UState.Objects.NumShips, "Expected limited # of Ships in AI Combat test");
            PrintTargets();
        }

        void PrintTargets()
        {
            Log.Write($"Targets: {Us.AI.PotentialTargets.Length}");
            Log.Write($"OurShip.Target: {Us.AI.Target}");
            foreach (Ship tgt in Us.AI.PotentialTargets)
                Log.Write($" - Dist:{tgt.Distance(Us).String()} {tgt}");
        }

        [TestMethod]
        public void EnemyShipsDetectedOnScan()
        {
            SpawnOurShip(ScoutName);
            SpawnEnemyShips();
            AssertEqual(2, Us.AI.PotentialTargets.Length);
            AssertEqual(0, Us.AI.FriendliesNearby.Length);
            AssertEqual(0, Us.AI.TrackProjectiles.Length);

            AssertEqual(1, ScoutTarget.AI.PotentialTargets.Length);
            AssertEqual(1, ScoutTarget.AI.FriendliesNearby.Length);
            AssertEqual(0, ScoutTarget.AI.TrackProjectiles.Length);
        }

        [TestMethod]
        public void HighestPriorityShipSelectedAsTarget()
        {
            SpawnOurShip(ScoutName);
            SpawnEnemyShips();
            AssertEqual(2, Us.AI.PotentialTargets.Length);
            AssertEqual(1, ScoutTarget.AI.PotentialTargets.Length);

            Assert.IsNotNull(ScoutTarget.AI.Target, "No Target! BUG in ScanForCombatTargets()");
            AssertEqual(Us, ScoutTarget.AI.Target);

            var highestPriority = Us.AI.GetHighestPriorityTarget();
            Assert.IsNotNull(Us.AI.Target, "No Target! BUG in ScanForCombatTargets()");
            AssertEqual(highestPriority, Us.AI.Target, "Expected highest priority target to be selected");
        }

        [TestMethod]
        public void FightersPreferWeakestFighters()
        {
            SpawnOurShip(ScoutName);
            SpawnStrongerEnemyGroup();
            Assert.IsNotNull(Us.AI.Target, "No Target! BUG in ScanForCombatTargets()");
            AssertEqual(ScoutTarget, Us.AI.Target, "Expected weakest fighter to be selected");
        }

        [TestMethod]
        public void FighterAntiShipPreferLargerTarget()
        {
            SpawnOurShip(ScoutName);
            var design = Us.ShipData.GetClone(null);
            design.HangarDesignation = HangarOptions.AntiShip;
            Us.ShipData = design;
            SpawnStrongerEnemyGroup();

            Assert.IsNotNull(Us.AI.Target, "No Target! BUG in ScanForCombatTargets()");
            AssertEqual(FrigateTarget, Us.AI.Target, "Expected large target to be selected since designation is AntiShip");
        }

        [TestMethod]
        public void FrigateInterceptorsPreferSmallerTarget()
        {
            SpawnOurShip(FrigateName);
            var design = Us.ShipData.GetClone(null);
            design.HangarDesignation = HangarOptions.Interceptor;
            Us.ShipData = design;
            SpawnStrongerEnemyGroup();

            Assert.IsNotNull(Us.AI.Target, "No Target! BUG in ScanForCombatTargets()");
            AssertEqual(ScoutTarget, Us.AI.Target, "Expected small target to be selected since designation is Interceptor");
        }

        [TestMethod]
        public void CorvettesPreferOtherCorvettes()
        {
            SpawnOurShip(CorvetteName);
            SpawnStrongerEnemyGroup();
            Assert.IsNotNull(Us.AI.Target, "No Target! BUG in ScanForCombatTargets()");
            AssertEqual(CorvetteTarget, Us.AI.Target, "Expected frigate to target another frigate");
        }

        [TestMethod]
        public void FrigatesPreferOtherFrigates()
        {
            SpawnOurShip(FrigateName);
            SpawnStrongerEnemyGroup();
            Assert.IsNotNull(Us.AI.Target, "No Target! BUG in ScanForCombatTargets()");
            AssertEqual(FrigateTarget, Us.AI.Target, "Expected frigate to target another frigate");
        }

        [TestMethod]
        public void FrigatesPreferJuicyCarriers()
        {
            SpawnOurShip(FrigateName);
            SpawnStrongEnemyGroupWithCarrier();
            Assert.IsNotNull(Us.AI.Target, "No Target! BUG in ScanForCombatTargets()");
            AssertEqual(CarrierTarget, Us.AI.Target, "Expected frigate to target another frigate");
        }

        [TestMethod]
        [DataRow(RoleName.carrier)]
        [DataRow(RoleName.bomber)]
        [DataRow(RoleName.support)]
        [DataRow(RoleName.troopShip)]
        public void FrigatesOfASupportRolePreferJuicyCarriersToo(RoleName role)
        {
            SpawnOurShip(FrigateName);
            var design = Us.ShipData.GetClone(null);
            typeof(ShipDesign).GetProperty(nameof(ShipDesign.Role)).SetValue(design, role);
            Us.ShipData = design;
            SpawnStrongEnemyGroupWithCarrier();
            AssertEqual(CarrierTarget, Us.AI.Target, $"a {role} the size of a frigate prefers a bigger target as warships do, not the smallest as fighters do");
        }

        [TestMethod]
        public void ShipsTakeOnAShipBeforeANearerProjector()
        {
            SpawnOurShip(ScoutName);
            SpawnNonCombat(ProjectorName, Enemy, 0, -300);
            ScoutTarget = SpawnNonCombat(ScoutName, Enemy, 0, -5000);
            RunObjectsSim(EnemyScanInterval);

            AssertEqual(2, Us.AI.PotentialTargets.Length, "setup: we see the projector and the scout");
            AssertEqual(ScoutTarget, Us.AI.Target, "a projector is the last thing worth shooting");
        }

        [TestMethod]
        public void WeCanDetectEnemyRockets()
        {
            SpawnOurShip(ScoutName);
            SpawnEnemyShips();
            AssertEqual(2, Us.AI.PotentialTargets.Length);
            AssertEqual(0, Us.AI.TrackProjectiles.Length);
            
            RocketFTarget.AI.SetCombatTriggerDelay(0f); // enable weapons
            Assert.IsNotNull(RocketFTarget.AI.Target, "No Target! BUG in ScanForCombatTargets()");
            bool didFireWeapons = RocketFTarget.AI.FireWeapons(TestSimStep);
            Assert.IsTrue(didFireWeapons, "Rocket Scout couldn't fire on our Ship. BUG!!");

            var minTime = new FixedSimTime(EmpireConstants.ProjectileScanInterval);
            RunObjectsSim(minTime);
            PrintTargets();
            AssertEqual(2, Us.AI.PotentialTargets.Length);
            AssertGreaterThan(Us.AI.TrackProjectiles.Length, 1, "Rockets weren't detected! BUG!");
        }

        [TestMethod]
        public void InCombatAutoEnterWithEnemyShips()
        {
            SpawnOurShip(ScoutName);
            SpawnEnemyShips();
            RunObjectsSim(EnemyScanInterval);
            Assert.IsTrue(Us.InCombat, "ship should be in combat");
        }

        static void InjectSteroids(TestShip s)
        {
            // inject some steroids into our vulcan cannons 
            foreach (WeaponTestWrapper w in s.Weapons)
            {
                w.TestDamageAmount = 500f;
                w.TestProjectileCount = 5;
                w.TestProjectileRadius = 50; // to make it easier to hit with
                w.TestOrdinanceRequiredToFire = 0f;
            }
            s.AI.SetCombatTriggerDelay(0f);
            s.AI.CombatState = CombatState.ShortRange;
        }

        void DebugPrintKillFailure(TestShip colonyShip)
        {
            Log.Write($"Failed to kill colony ship!: {colonyShip}");
            Log.Write($"OurShip: {Us}");
            Log.Write($"OurShip.Target = {Us.AI.Target}  CombatState = {Us.AI.CombatState} InCombat = {Us.InCombat}");
            Log.Write($"ColonyShip.CombatState = {colonyShip.AI.CombatState}  InCombat = {colonyShip.InCombat}");
            Log.Write($"ColonyShip.Health = {colonyShip.Health}  percent = {colonyShip.HealthPercent} repair = {colonyShip.CurrentRepairPerSecond}");
            foreach (var m in colonyShip.Modules)
                Log.Write($"  ColonyShip.Module {m}");
        }

        void DebugPrintStatus(TestShip target)
        {
            if (!Us.InCombat && target.Active)
            {
                Log.Write($"Ship left combat! {Us} Ord:{(Us.OrdnancePercent*100).String()}%");
                Log.Write($"Target: {target}");
            }
            else if (target.Active)
            {
                Log.Write($"ourV={Us.CurrentVelocity.String()} tgtV={target.CurrentVelocity.String()} "+
                          $"Dist={Us.Distance(target).String()} tgtHealth={target.HealthPercent:0.1}% tgtRepair={target.CurrentRepairPerSecond} "+
                          $"tgtModules={target.Modules.Count(m => m.Active)}/{target.Modules.Length}");
            }
            else
            {
                Log.Write($"Target dead! {target}");
            }
        }

        void AssertHighAlertTimesOutCorrectly()
        {
            Assert.IsTrue(Us.Active, $"Somehow our ship died! {Us}");

            Log.Write($"Target.HighAlertTimer Before: {Us.GetHighAlertTimer():0.#####}");
            double highAlertTime = RunSimWhile((simTimeout:25, fatal:false), () => Us.OnHighAlert);
            Log.Write($"Target.HighAlertTimer After: {Us.GetHighAlertTimer():0.#####}");

            // delta must be set to EnemyScanInterval, because that is the accuracy of HighAlert status
            AssertEqual(tolerance:EmpireConstants.EnemyScanInterval, Ship.HighAlertSeconds, highAlertTime,
                $"Ship should remain OnHighAlert for {Ship.HighAlertSeconds} seconds after combat was over");
        }

        [TestMethod]
        public void InCombatAutoEnterAndExitWhenColonyShipDestroyed()
        {
            SpawnOurShip(ScoutName);
            TestShip colonyShip = SpawnShip("Colony Ship", Enemy, new Vector2(0,-500));
            colonyShip.AI.OrderHoldPosition(MoveOrder.HoldPosition);
            RunObjectsSim(EnemyScanInterval);
            Assert.IsTrue(Us.InCombat, "ship should be in combat");
            InjectSteroids(Us);

            RunSimWhile((simTimeout:60, fatal:false), () => colonyShip.Active && !colonyShip.Dying, () =>
            {
                DebugPrintStatus(colonyShip);
                Assert.IsTrue(Us.InCombat || !colonyShip.Active, "ship must stay in combat until target destroyed");
                colonyShip.Velocity = Vector2.Zero; // BUG: there is a strange drift effect in sim
            });

            if (colonyShip.Active && !colonyShip.Dying)
            {
                DebugPrintKillFailure(colonyShip);
                Assert.Fail("Failed to kill colony ship");
            }

            Assert.IsFalse(Us.InCombat, "ship must exit combat after target destroyed");
            AssertHighAlertTimesOutCorrectly();
        }

        [TestMethod]
        public void InCombatAutoEnterWithCombatMoveShouldKillColonyShip()
        {
            SpawnOurShip(ScoutName);
            TestShip colonyShip = SpawnShip("Colony Ship", Enemy, new Vector2(0,-500));
            colonyShip.AI.OrderHoldPosition(MoveOrder.HoldPosition);
            RunObjectsSim(EnemyScanInterval);
            Assert.IsTrue(Us.InCombat, "ship should be in combat");
            InjectSteroids(Us);

            // now assign Aggressive move order
            Us.AI.OrderMoveTo(colonyShip.Position, Vectors.Up, AIState.AwaitingOrders, MoveOrder.Aggressive);

            Assert.IsFalse(Us.InCombat, "ship must exit combat after giving a move order, since giving a move order clears orders");
            Us.AI.CombatState = CombatState.HoldPosition;
            // Let the ship reacquire the target since giving an order caused an exit
            // combat (as it should, otherwise the ship will not enter combat again). 
            RunObjectsSim(EnemyScanInterval); 
            
            // our ship must remain in combat the whole time until enemy ship is destroyed
            RunSimWhile((simTimeout:60, fatal:false), () => colonyShip.Active, () =>
            {
                DebugPrintStatus(colonyShip);
                Assert.IsTrue(Us.InCombat || !colonyShip.Active, "ship must stay in combat until target destroyed");
                Assert.IsTrue(Us.OnHighAlert);
                colonyShip.Velocity = Vector2.Zero; // BUG: there is a strange drift effect in sim, maybe ship is Evading?
                AssertEqual(CombatState.HoldPosition, colonyShip.AI.CombatState);
            });

            if (colonyShip.Active && !colonyShip.Dying)
            {
                DebugPrintKillFailure(colonyShip);
                Assert.Fail("Failed to kill colony ship");
            }

            Assert.IsFalse(Us.InCombat, "ship must exit combat after target destroyed");
            AssertHighAlertTimesOutCorrectly();
        }

        [TestMethod]
        public void InCombatAutoExitWhenEnemyShipsDie()
        {
            SpawnOurShip(ScoutName);
            SpawnEnemyShips();
            Assert.IsTrue(Us.InCombat, "ship should be in combat");

            ScoutTarget.Die(ScoutTarget, cleanupOnly: true);
            RocketFTarget.Die(RocketFTarget, cleanupOnly: true);

            RunObjectsSim(EnemyScanInterval);
            Assert.IsFalse(Us.InCombat, "ship should have exited combat");
        }

        [TestMethod]
        public void InCombatAutoExitWhenEnemyShipsWarpAway()
        {
            SpawnOurShip(ScoutName);
            SpawnEnemyShips();
            Assert.IsTrue(Us.InCombat, "ship should be in combat");

            // move the ships to the middle of nowhere (outside sensor range)
            ScoutTarget.Position = new Vector2(200000, 200000);
            RocketFTarget.Position = new Vector2(200000, 200000);

            RunObjectsSim(EnemyScanInterval);
            Assert.IsFalse(Us.InCombat, "ship should have exited combat");
        }

        void PrintAllShipsAndProjectiles()
        {
            var ships = Universe.UState.Objects.GetShips();
            var projectiles = Universe.UState.Objects.GetAllProjectilesAndBeams();
            Log.Write($"NumShips:{ships.Length} NumProjectiles:{projectiles.Length}");

            foreach (var ship in ships)
                Log.Write($"Ship: {ship}");
            foreach (var projectile in projectiles)
                Log.Write($"Projectile: {projectile}");
        }

        [TestMethod]
        public void NotInCombatWithHostilePlanets()
        {
            SpawnOurShip(FrigateName);
            Us.EnableDebugLogging = true;
            Assert.IsFalse(Us.InCombat, "Ship should not start with InCombat set");

            AddDummyPlanetToEmpire(new Vector2(2000), Enemy);
            RunObjectsSim(EnemyScanInterval);

            Assert.IsTrue(Us.Active, "Somehow our ship died!");
            Assert.AreNotEqual(null, Us.System, "Ship.System must be valid");
            Assert.IsTrue(Us.AI.BadGuysNear, "Ship.BadGuysNear must be set by planet");

            Assert.IsFalse(Us.InCombat, "Ship should not be in combat with a planet");
            RunObjectsSim(EnemyScanInterval);
            Assert.IsTrue(Us.Active, "Somehow our ship died!");
            Assert.IsTrue(Us.OnHighAlert, "Enemy planet should set our Ship OnHighAlert");

            // now teleport ship to safety:
            Us.Position = new Vector2(200_000f);
            Us.AI.OrderHoldPosition(MoveOrder.StandGround);
            RunObjectsSim(EnemyScanInterval); // wait another scan interval to detect high alert change

            AssertHighAlertTimesOutCorrectly();
        }
    }
}
