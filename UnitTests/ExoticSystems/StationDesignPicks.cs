using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.AI;
using Ship_Game.Commands.Goals;
using Ship_Game.GameScreens.Universe.Debug;
using Ship_Game.Gameplay;
using Ship_Game.Ships;
using Point = SDGraphics.Point;
#pragma warning disable CA2213

namespace UnitTests.ExoticSystems
{
    [TestClass]
    public class StationDesignPicks : StarDriveTest
    {
        public StationDesignPicks()
        {
            CreateUniverseAndPlayerEmpire();
            ResearchDebugUnlocks.UnlockAllResearch(Player, unlockBonuses: false);
            Player.AutoPickBestResearchStation = false;
            Player.AutoPickBestMiningStation = false;
            Assert.IsTrue(Player.CanBuildResearchStations && Player.CanBuildMiningStations, "test needs station tech");
        }

        [TestMethod]
        public void AnUnsetDropdownResolvesToTheRacialDefault()
        {
            Player.data.CurrentMiningStation = "";
            Player.data.CurrentResearchStation = "";

            AssertEqual(Player.data.DefaultMiningStation, Player.data.MiningStation);
            AssertEqual(Player.data.DefaultResearchStation, Player.data.ResearchStation);
            Assert.IsNotNull(ShipBuilder.StationDesignOrNull(Player.data.MiningStation), "the default mining station must be a real design");
            Assert.IsNotNull(ShipBuilder.StationDesignOrNull(Player.data.ResearchStation), "the default research station must be a real design");
        }

        [TestMethod]
        public void ANameThatNoLongerResolvesIsNullNotAThrow()
        {
            Assert.IsNull(ShipBuilder.StationDesignOrNull("No Such Station Design"));
            Assert.IsNull(ShipBuilder.StationDesignOrNull(""));
            Assert.IsNull(ShipBuilder.StationDesignOrNull(null));

            Player.data.CurrentResearchStation = "No Such Station Design";
            AssertEqual("No Such Station Design", Player.data.ResearchStation, "the property passes a set name through unchanged");
            Assert.IsNull(ShipBuilder.StationDesignOrNull(Player.data.ResearchStation), "so the goal sees nothing to build, and no exception");
        }

        [TestMethod]
        public void AResearchStationGoalWithAStaleNameClearsItAndRetries()
        {
            AddHomeWorldToEmpire(new SDGraphics.Vector2(400000), Player);
            Player.UpdateRallyPoints();
            Planet planet = AddDummyPlanet(new SDGraphics.Vector2(10), 0, 0, 0);
            Player.data.CurrentResearchStation = "No Such Station Design";

            var goal = new ProcessResearchStation(Player, planet);
            Player.AI.AddGoalAndEvaluate(goal);

            AssertEqual("", Player.data.CurrentResearchStation, "the stale choice is cleared so the default takes over");
            Assert.IsTrue(Player.AI.HasGoal(g => g is ProcessResearchStation), "the goal waits for the next evaluation");
            Assert.IsFalse(Player.AI.HasGoal(g => g.IsBuildingOrbitalFor(planet)), "and has queued nothing yet");

            goal.Evaluate();

            Assert.IsTrue(Player.AI.HasGoal(g => g.IsBuildingOrbitalFor(planet)), "the next evaluation builds the default station");
        }

        [TestMethod]
        public void AMiningGoalWithAStaleNameClearsItAndRetries()
        {
            AddHomeWorldToEmpire(new SDGraphics.Vector2(400000), Player);
            Player.UpdateRallyPoints();
            Planet planet = AddDummyPlanet(new SDGraphics.Vector2(10), 0, 0, 0);
            planet.Mining = new Mineable(planet);
            Player.data.CurrentMiningStation = "No Such Station Design";

            var goal = new MiningOps(Player, planet);
            Player.AI.AddGoalAndEvaluate(goal);

            AssertEqual("", Player.data.CurrentMiningStation, "the stale choice is cleared so the default takes over");
            Assert.IsTrue(Player.AI.HasGoal(g => g is MiningOps), "the goal waits for the next evaluation");
            Assert.IsFalse(Player.AI.HasGoal(g => g.IsBuildingOrbitalFor(planet)), "and has queued nothing yet");

            goal.Evaluate();

            Assert.IsTrue(Player.AI.HasGoal(g => g.IsBuildingOrbitalFor(planet)), "the next evaluation builds the default station");
        }

        [TestMethod]
        public void AGoalWithNoDefaultToFallBackOnFails()
        {
            Planet planet = AddDummyPlanet(new SDGraphics.Vector2(10), 0, 0, 0);
            Player.data.CurrentResearchStation = "";
            Player.data.DefaultResearchStation = "No Such Station Design";

            Player.AI.AddGoalAndEvaluate(new ProcessResearchStation(Player, planet));

            Assert.IsFalse(Player.AI.HasGoal(g => g is ProcessResearchStation), "nothing to build, the goal removes itself");
        }

        [TestMethod]
        public void TheAutoPickerFallsBackToNullWhenTheNamedDesignIsGone()
        {
            Assert.IsFalse(Enemy.CanBuildResearchStations || Enemy.CanBuildMiningStations, "the AI empire must have nothing to pick from");
            Enemy.data.CurrentResearchStation = "No Such Station Design";
            Enemy.data.CurrentMiningStation = "No Such Station Design";

            Assert.IsNull(ShipBuilder.PickResearchStation(Enemy));
            Assert.IsNull(ShipBuilder.PickMiningStation(Enemy));
        }

        const string SturdyStation = "Sturdy Station Test";
        const string BareStation = "Bare Station Test";
        const string StarvedStation = "Starved Station Test";
        const string PlainStation = "Plain Station Test";

        static ShipModule Module(DesignSlot slot) => ResourceManager.GetModuleTemplate(slot.ModuleUID);

        ShipDesign AddStation(IShipDesign from, string name, DesignSlot[] slots)
        {
            ShipDesign design = ((ShipDesign)from).GetClone(name);
            design.SetDesignSlots(slots, updateRole: false);
            Player.AddBuildableShip(design);
            return design;
        }

        // the design plus `count` copies of one module in a strip below its grid, so no slots overlap
        ShipDesign AddStationWithExtra(IShipDesign from, string name, DesignSlot extra, int count)
        {
            ShipDesign design = ((ShipDesign)from).GetClone(name);
            ShipGridInfo info = design.GridInfo;
            var slots = new Array<DesignSlot>(from.GetOrLoadDesignSlots());
            for (int i = 0; i < count; ++i)
                slots.Add(new DesignSlot(new Point(i * extra.Size.X, info.Size.Y), extra.ModuleUID, extra.Size, 0, ModuleOrientation.Normal, null));
            info.Size = new Point(Math.Max(info.Size.X, count * extra.Size.X), info.Size.Y + extra.Size.Y);
            design.GridInfo = info;
            design.SetDesignSlots(slots.ToArray(), updateRole: false);
            Player.AddBuildableShip(design);
            return design;
        }

        [TestMethod]
        public void AutoPickTakesTheSturdierOfTwoMiningStationsThatRefineAlike()
        {
            Player.AutoPickBestMiningStation = true;
            IShipDesign best = ShipBuilder.PickMiningStation(Player);
            Assert.IsNotNull(best, "setup: the empire must have a mining station to pick");

            DesignSlot[] slots = best.GetOrLoadDesignSlots();
            DesignSlot smallestHold = slots.Filter(s => Module(s).CargoCapacity > 0 && Module(s).Refining <= 0)
                                           .FindMin(s => Module(s).CargoCapacity);
            Assert.IsNotNull(smallestHold, $"setup: '{best.Name}' needs a cargo hold");

            foreach (IShipDesign design in Player.ShipsWeCanBuildSnapshot)
                if (design.IsMiningStation)
                    Player.RemoveBuildableShip(design);
            ShipDesign sturdy = AddStation(best, SturdyStation, slots.Filter(s => s != smallestHold));
            ShipDesign bare = AddStation(best, BareStation, slots.Filter(s => Module(s).Refining > 0 || Module(s).CargoCapacity > 0));

            AssertEqual(bare.BaseRefiningPerTurn, sturdy.BaseRefiningPerTurn, "setup: both refine alike");
            Assert.IsTrue(sturdy.BaseCargoSpace * 0.5f >= ShipResupply.NumTurnsForGoodRefiningSupply,
                "setup: both hold enough to score their full refining");
            Assert.IsTrue(bare.BaseCargoSpace > sturdy.BaseCargoSpace, "setup: the bare one holds more");
            Assert.IsTrue(sturdy.GetStrength(Player) > bare.GetStrength(Player), "setup: the other one is sturdier");

            AssertEqual(SturdyStation, ShipBuilder.PickMiningStation(Player)?.Name,
                "a tie on refining goes to the sturdier station, not the one with more cargo per refining");
        }

        [TestMethod]
        public void AutoPickNeverTakesAMiningStationThatStoresTooLittleToRefine()
        {
            Player.AutoPickBestMiningStation = true;
            IShipDesign best = ShipBuilder.PickMiningStation(Player);
            Assert.IsNotNull(best, "setup: the empire must have a mining station to pick");

            DesignSlot unit = best.GetOrLoadDesignSlots().FindMax(s => Module(s).Refining);
            float suppliable = best.BaseCargoSpace / (GlobalStats.Defaults.MiningStationFoodPerOneRefining * ShipResupply.NumTurnsForGoodRefiningSupply);
            int extraUnits = (int)((suppliable - best.BaseRefiningPerTurn) / Module(unit).Refining) + 1;
            ShipDesign starved = AddStationWithExtra(best, StarvedStation, unit, extraUnits);

            Assert.IsTrue(starved.BaseCargoSpace * 0.5f >= ShipResupply.NumTurnsForGoodRefiningSupply,
                "setup: it holds enough to score its full refining");
            Assert.IsFalse(ShipResupply.HasGoodTotalSupplyForRefining(starved), "setup: but too little to supply 20 turns of it");

            AssertEqual(best.Name, ShipBuilder.PickMiningStation(Player)?.Name,
                "a station that cannot store supplies for 20 turns of refining is never picked");
        }

        [TestMethod]
        public void AutoPickNeverTakesAResearchStationThatStoresTooLittleToResearch()
        {
            Player.AutoPickBestResearchStation = true;
            IShipDesign best = ShipBuilder.PickResearchStation(Player);
            Assert.IsNotNull(best, "setup: the empire must have a research station to pick");

            DesignSlot[] slots = best.GetOrLoadDesignSlots();
            DesignSlot lab = slots.FindMax(s => Module(s).ResearchPerTurn);
            float suppliable = best.BaseCargoSpace / (GlobalStats.Defaults.ResearchStationProductionPerResearch * ShipResupply.NumTurnsForGoodResearchSupply);
            float outOfTheRunning = best.BaseResearchPerTurn / 0.8f;
            int extraLabs = (int)((Math.Max(suppliable, outOfTheRunning) - best.BaseResearchPerTurn) / Module(lab).ResearchPerTurn) + 1;

            foreach (IShipDesign design in Player.ShipsWeCanBuildSnapshot)
                if (design.IsResearchStation)
                    Player.RemoveBuildableShip(design);
            ShipDesign plain = AddStation(best, PlainStation, slots);
            ShipDesign starved = AddStationWithExtra(best, StarvedStation, lab, extraLabs);

            Assert.IsTrue(ShipResupply.HasGoodTotalSupplyForResearch(plain), "setup: one stores enough");
            Assert.IsFalse(ShipResupply.HasGoodTotalSupplyForResearch(starved), "setup: the other stores too little");
            Assert.IsTrue(plain.BaseResearchPerTurn < starved.BaseResearchPerTurn * 0.8f, "setup: and researches far more");

            AssertEqual(PlainStation, ShipBuilder.PickResearchStation(Player)?.Name,
                "a station that cannot store supplies for 30 turns of research is never picked");
        }

        Planet PlanetForStationGoals(bool mineable)
        {
            AddHomeWorldToEmpire(new SDGraphics.Vector2(400000), Player);
            Player.UpdateRallyPoints();
            Planet planet = AddDummyPlanet(new SDGraphics.Vector2(10), 0, 0, 0);
            if (mineable)
                planet.Mining = new Mineable(planet);
            return planet;
        }

        const string UnbuildableStationName = "TEST_Unbuildable Station";

        [TestCleanup]
        public void RemoveTestStations()
        {
            ResourceManager.Ships.Delete(UnbuildableStationName);
            ResourceManager.Ships.Delete(SecondStationName);
        }

        // a real design of this kind the player cannot build, as a racial default made for another race's hull;
        // if every one is buildable, a copy of one, never put on the player's build list
        IShipDesign UnbuildableStation(Func<IShipDesign, bool> kind)
        {
            IShipDesign design = ResourceManager.Ships.Designs.Find(d => kind(d) && !Player.CanBuildStation(d));
            if (design == null)
            {
                IShipDesign buildable = Player.ShipsWeCanBuildSnapshot.Find(d => kind(d));
                Assert.IsNotNull(buildable, "setup: the player must have a station of this kind to copy");
                ResourceManager.AddShipTemplate(((ShipDesign)buildable).GetClone(UnbuildableStationName), playerDesign: false);
                design = ResourceManager.Ships.GetDesign(UnbuildableStationName);
            }
            Assert.IsNotNull(design, "setup: needs a station design of this kind the player cannot build");
            Assert.IsFalse(Player.CanBuildStation(design), "setup: the player cannot build it");
            return design;
        }

        void RemoveBuildableStations(Func<IShipDesign, bool> kind)
        {
            foreach (IShipDesign design in Player.ShipsWeCanBuildSnapshot)
                if (kind(design))
                    Player.RemoveBuildableShip(design);
        }

        static bool IsMining(IShipDesign d) => d.IsMiningStation;
        static bool IsResearch(IShipDesign d) => d.IsResearchStation;

        [TestMethod]
        public void AMiningGoalNeverBuildsADefaultTheEmpireCannotBuild()
        {
            Planet planet = PlanetForStationGoals(mineable: true);
            IShipDesign unbuildable = UnbuildableStation(IsMining);
            Player.data.CurrentMiningStation = "";
            Player.data.DefaultMiningStation = unbuildable.Name;

            var goal = new MiningOps(Player, planet);
            Player.AI.AddGoalAndEvaluate(goal);

            Assert.IsNotNull(goal.ToBuild, "the goal falls back to a station it can build");
            Assert.AreNotEqual(unbuildable, goal.ToBuild, "never the default it cannot build");
            Assert.IsTrue(Player.CanBuildStation(goal.ToBuild));
            Assert.IsTrue(Player.AI.HasGoal(g => g.IsBuildingOrbitalFor(planet)));
        }

        [TestMethod]
        public void AMiningGoalWithNothingItCanBuildFails()
        {
            Planet planet = PlanetForStationGoals(mineable: true);
            Player.data.CurrentMiningStation = "";
            Player.data.DefaultMiningStation = UnbuildableStation(IsMining).Name;
            RemoveBuildableStations(IsMining);

            Player.AI.AddGoalAndEvaluate(new MiningOps(Player, planet));

            Assert.IsFalse(Player.AI.HasGoal(g => g is MiningOps), "nothing it can build, the goal removes itself");
            Assert.IsFalse(Player.AI.HasGoal(g => g.IsBuildingOrbitalFor(planet)), "and queues nothing");
        }

        [TestMethod]
        public void AMiningGoalStillBuildsABuildableDefault()
        {
            Planet planet = PlanetForStationGoals(mineable: true);
            Player.data.CurrentMiningStation = "";
            IShipDesign def = ShipBuilder.StationDesignOrNull(Player.data.DefaultMiningStation);
            Assert.IsTrue(Player.CanBuildStation(def), "setup: the racial default is buildable");

            var goal = new MiningOps(Player, planet);
            Player.AI.AddGoalAndEvaluate(goal);

            AssertEqual(def, goal.ToBuild, "a default the empire can build is still the one built");
        }

        [TestMethod]
        public void AMiningGoalWithAutoPickBuildsThePickersChoice()
        {
            Planet planet = PlanetForStationGoals(mineable: true);
            Player.AutoPickBestMiningStation = true;
            Player.data.DefaultMiningStation = UnbuildableStation(IsMining).Name;
            IShipDesign picked = ShipBuilder.PickMiningStation(Player);
            Assert.IsNotNull(picked, "setup: the picker has a station");

            var goal = new MiningOps(Player, planet);
            Player.AI.AddGoalAndEvaluate(goal);

            AssertEqual(picked, goal.ToBuild, "auto pick builds what the picker picks, as before");
        }

        [TestMethod]
        public void AResearchGoalNeverBuildsADefaultTheEmpireCannotBuild()
        {
            Planet planet = PlanetForStationGoals(mineable: false);
            IShipDesign unbuildable = UnbuildableStation(IsResearch);
            Player.data.CurrentResearchStation = "";
            Player.data.DefaultResearchStation = unbuildable.Name;

            var goal = new ProcessResearchStation(Player, planet);
            Player.AI.AddGoalAndEvaluate(goal);

            Assert.IsNotNull(goal.ToBuild, "the goal falls back to a station it can build");
            Assert.AreNotEqual(unbuildable, goal.ToBuild, "never the default it cannot build");
            Assert.IsTrue(Player.CanBuildStation(goal.ToBuild));
            Assert.IsTrue(Player.AI.HasGoal(g => g.IsBuildingOrbitalFor(planet)));
        }

        [TestMethod]
        public void AResearchGoalWithNothingItCanBuildFails()
        {
            Planet planet = PlanetForStationGoals(mineable: false);
            Player.data.CurrentResearchStation = "";
            Player.data.DefaultResearchStation = UnbuildableStation(IsResearch).Name;
            RemoveBuildableStations(IsResearch);

            Player.AI.AddGoalAndEvaluate(new ProcessResearchStation(Player, planet));

            Assert.IsFalse(Player.AI.HasGoal(g => g is ProcessResearchStation), "nothing it can build, the goal removes itself");
            Assert.IsFalse(Player.AI.HasGoal(g => g.IsBuildingOrbitalFor(planet)), "and queues nothing");
        }

        [TestMethod]
        public void AResearchGoalStillBuildsABuildableDefault()
        {
            Planet planet = PlanetForStationGoals(mineable: false);
            Player.data.CurrentResearchStation = "";
            IShipDesign def = ShipBuilder.StationDesignOrNull(Player.data.DefaultResearchStation);
            Assert.IsTrue(Player.CanBuildStation(def), "setup: the racial default is buildable");

            var goal = new ProcessResearchStation(Player, planet);
            Player.AI.AddGoalAndEvaluate(goal);

            AssertEqual(def, goal.ToBuild, "a default the empire can build is still the one built");
        }

        [TestMethod]
        public void AResearchGoalWithAutoPickBuildsThePickersChoice()
        {
            Planet planet = PlanetForStationGoals(mineable: false);
            Player.AutoPickBestResearchStation = true;
            Player.data.DefaultResearchStation = UnbuildableStation(IsResearch).Name;
            IShipDesign picked = ShipBuilder.PickResearchStation(Player);
            Assert.IsNotNull(picked, "setup: the picker has a station");

            var goal = new ProcessResearchStation(Player, planet);
            Player.AI.AddGoalAndEvaluate(goal);

            AssertEqual(picked, goal.ToBuild, "auto pick builds what the picker picks, as before");
        }

        const string SecondStationName = "TEST_Second Station";

        // two buildable stations of this kind, and the one the picker does not take, so a goal building it is told apart from one building the best
        IShipDesign BuildableNotBest(Func<IShipDesign, bool> kind, Func<Empire, IShipDesign> pickBest)
        {
            IShipDesign original = Player.ShipsWeCanBuildSnapshot.Find(d => kind(d) && Player.CanBuildStation(d));
            Assert.IsNotNull(original, "setup: the player can build a station of this kind");
            ResourceManager.AddShipTemplate(((ShipDesign)original).GetClone(SecondStationName), playerDesign: false);
            IShipDesign second = ResourceManager.Ships.GetDesign(SecondStationName);
            Player.AddBuildableShip(second);
            Assert.IsTrue(Player.CanBuildStation(second), "setup: the second one is buildable too");
            return pickBest(Player) == second ? original : second;
        }

        [TestMethod]
        public void AMiningGoalFallsBackFromAnUnbuildablePickToABuildableDefaultBeforeTheBest()
        {
            Planet planet = PlanetForStationGoals(mineable: true);
            IShipDesign def = BuildableNotBest(IsMining, ShipBuilder.PickBestMiningStation);
            Player.data.DefaultMiningStation = def.Name;
            Player.data.CurrentMiningStation = UnbuildableStation(IsMining).Name;

            var goal = new MiningOps(Player, planet);
            Player.AI.AddGoalAndEvaluate(goal);

            AssertEqual(def, goal.ToBuild, "the default the empire can build, as the automation window shows it");
        }

        [TestMethod]
        public void AResearchGoalFallsBackFromAnUnbuildablePickToABuildableDefaultBeforeTheBest()
        {
            Planet planet = PlanetForStationGoals(mineable: false);
            IShipDesign def = BuildableNotBest(IsResearch, ShipBuilder.PickBestResearchStation);
            Player.data.DefaultResearchStation = def.Name;
            Player.data.CurrentResearchStation = UnbuildableStation(IsResearch).Name;

            var goal = new ProcessResearchStation(Player, planet);
            Player.AI.AddGoalAndEvaluate(goal);

            AssertEqual(def, goal.ToBuild, "the default the empire can build, as the automation window shows it");
        }

        [TestMethod]
        public void AnAutoPickingMiningGoalWithNothingToBuildKeepsThePlayersPick()
        {
            Planet planet = PlanetForStationGoals(mineable: true);
            Player.AutoPickBestMiningStation = true;
            string pick = Player.data.DefaultMiningStation;
            Player.data.CurrentMiningStation = pick;
            RemoveBuildableStations(IsMining);

            Player.AI.AddGoalAndEvaluate(new MiningOps(Player, planet));

            Assert.IsFalse(Player.AI.HasGoal(g => g is MiningOps), "nothing it can build, the goal removes itself");
            AssertEqual(pick, Player.data.CurrentMiningStation, "the player's pick in the automation window is left as it was");
        }

        [TestMethod]
        public void AnAutoPickingResearchGoalWithNothingToBuildKeepsThePlayersPick()
        {
            Planet planet = PlanetForStationGoals(mineable: false);
            Player.AutoPickBestResearchStation = true;
            string pick = Player.data.DefaultResearchStation;
            Player.data.CurrentResearchStation = pick;
            RemoveBuildableStations(IsResearch);

            Player.AI.AddGoalAndEvaluate(new ProcessResearchStation(Player, planet));

            Assert.IsFalse(Player.AI.HasGoal(g => g is ProcessResearchStation), "nothing it can build, the goal removes itself");
            AssertEqual(pick, Player.data.CurrentResearchStation, "the player's pick in the automation window is left as it was");
        }

        [TestMethod]
        public void ThePickersNeverReturnAStationTheEmpireCannotBuild()
        {
            Player.data.CurrentMiningStation = UnbuildableStation(IsMining).Name;
            Player.data.CurrentResearchStation = UnbuildableStation(IsResearch).Name;
            Assert.IsNull(ShipBuilder.PickMiningStation(Player), "the player's own pick, unbuildable, is not returned");
            Assert.IsNull(ShipBuilder.PickResearchStation(Player), "the player's own pick, unbuildable, is not returned");

            Player.AutoPickBestMiningStation = true;
            Player.AutoPickBestResearchStation = true;
            RemoveBuildableStations(d => d.IsMiningStation || d.IsResearchStation);
            Assert.IsNull(ShipBuilder.PickMiningStation(Player), "with nothing buildable, no fallback to the unbuildable name");
            Assert.IsNull(ShipBuilder.PickResearchStation(Player), "with nothing buildable, no fallback to the unbuildable name");
        }

        [TestMethod]
        public void TheAutomationWindowShowsTheBestStationTheEmpireCanBuildWhenItsDefaultCannotBeBuilt()
        {
            string buildableMining = Player.data.DefaultMiningStation;
            Player.data.CurrentMiningStation = "";
            Player.data.CurrentResearchStation = "";
            Player.data.DefaultMiningStation = UnbuildableStation(IsMining).Name;
            Player.data.DefaultResearchStation = UnbuildableStation(IsResearch).Name;
            IShipDesign bestMining = ShipBuilder.PickBestMiningStation(Player);
            IShipDesign bestResearch = ShipBuilder.PickBestResearchStation(Player);
            Assert.IsTrue(bestMining != null && bestResearch != null, "setup: the player can build stations of both kinds");

            var window = new AutomationWindow(Universe);
            window.LoadContent();

            AssertEqual(bestMining.Name, Player.data.CurrentMiningStation, "the mining station list shows the best one the empire can build, as its goals build");
            AssertEqual(bestResearch.Name, Player.data.CurrentResearchStation, "and so does the research station list");

            Player.data.DefaultMiningStation = buildableMining;
            Player.data.CurrentMiningStation = "No Such Mining Station";
            window.UpdateDropDowns();
            AssertEqual(buildableMining, Player.data.CurrentMiningStation, "a default the empire can build is still the one shown");
        }

        [TestMethod]
        public void ARealNameResolvesToItsDesign()
        {
            string name = Player.data.MiningStation;
            IShipDesign design = ShipBuilder.StationDesignOrNull(name);
            Assert.IsNotNull(design, $"'{name}' should be a shipped design");
            AssertEqual(name, design.Name);
        }
    }
}
