using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.Ships;
using Ship_Game.UI;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Ships;

/// <summary>
/// A new ship's barracks and sickbays come with troops (3094, 3106-3109). In the ship designer each such module is set
/// to the Doctrine or to one design by name, saved with the design in the slot's hangar column (3403). The Doctrine
/// gives vehicles only for the squads beyond the ship's troop bays, up to their number, and infantry for the rest; a
/// ship without troop bays gets no vehicles. A design the empire cannot build, a body's current design saved before the
/// Doctrine, and every module of an AI ship, follow the Doctrine. The designer lists vehicles only for a design with
/// troop bays and refuses a module or a choice that would give the ship more vehicle squads than troop bays; vehicles
/// chosen on a ship whose bays are gone come as infantry. Creatures are never chosen.
/// </summary>
[TestClass]
public class ShipTroopModuleTests : StarDriveTest
{
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    const string CarrierName = "TEST_Excalibur-Class Supercarrier";
    const string Marine = "Space Marine";
    const string Tank = "Spider Tank";
    const string TankDesign = "Spider Tank Basic";
    const string MarineDesign = "Space Marine Basic";
    const string Barracks = "MarineBarracks2x2";
    const string BigBarracks = "MarineBarracks8x4";
    const string Bay = "TroopAssaultBay";
    ShipHull Hull;

    public ShipTroopModuleTests()
    {
        LoadStarterShips(CarrierName);
        CreateUniverseAndPlayerEmpire();
        LoadStarterShips(Player.data.DefaultAssaultShuttle, Player.data.DefaultTroopShip);
        Assert.IsTrue(ResourceManager.Hull("Terran/Dreadnought", out Hull), "setup: hull");
    }

    [TestCleanup]
    public void RemoveTestDesigns()
    {
        foreach (TroopDesign design in ResourceManager.TroopDesigns.Where(d => d.Name.StartsWith("TEST_")).ToArray())
            ResourceManager.RemoveTroopDesignForTesting(design.Name);
    }

    static TroopDesign AddDesign(string name, string body, bool isDefault = false, string[] weapons = null)
    {
        var design = new TroopDesign
        {
            Name = name, Troop = body, Weapons = weapons ?? ResourceManager.PremadeTroopDesign(body).Weapons,
            IsPlayerDesign = true, IsDefault = isDefault,
        };
        ResourceManager.AddTroopDesignForTesting(design);
        return design;
    }

    // the test carrier, 8 barracks and 2 troop bays, with its first barracks kept and set to the choice
    Ship Carrier(Empire owner, string choice = null, int barracks = 8, bool bays = true)
    {
        Assert.IsTrue(ResourceManager.Ships.GetDesign(CarrierName, out IShipDesign from), "setup: the carrier design");
        ShipDesign design = ((ShipDesign)from).GetClone($"{CarrierName} {choice} {barracks} {bays}");
        var slots = new Array<DesignSlot>();
        int kept = 0;
        foreach (DesignSlot slot in from.GetOrLoadDesignSlots())
        {
            if (slot.ModuleUID == Bay && !bays)
                continue;
            if (slot.ModuleUID == Barracks)
            {
                if (kept++ < barracks)
                    slots.Add(new DesignSlot(slot) { HangarShipUID = choice });
                continue;
            }
            slots.Add(slot);
        }
        design.SetDesignSlots(slots.ToArray(), updateRole: false);
        return SpawnShip(Ship.CreateNewShipTemplate(Empire.Void, design), owner, new Vector2(-200_000));
    }

    static Troop[] Aboard(Ship ship) => ship.GetOurTroops().ToArray();
    static int Vehicles(Ship ship) => Aboard(ship).Count(t => t.IsVehicle);

    [TestMethod]
    public void TheDoctrineGivesVehiclesOnlyForSquadsBeyondTheBays()
    {
        Ship noVehicleBody = Carrier(Player);
        AssertEqual(8, Aboard(noVehicleBody).Length, "8 barracks, 8 squads");
        Assert.IsTrue(Aboard(noVehicleBody).All(t => t.Name == Marine), "infantry, with no vehicle researched");

        Player.UnlockEmpireTroop(Tank);
        AssertEqual(2, Vehicles(Carrier(Player)), "8 squads and 2 bays: tanks for the squads beyond the bays, up to their number");
        AssertEqual(1, Vehicles(Carrier(Player, barracks: 3)), "3 squads and 2 bays: 1 beyond them");
        AssertEqual(0, Vehicles(Carrier(Player, barracks: 2)), "2 squads and 2 bays: none beyond them");
        AssertEqual(0, Vehicles(Carrier(Player, bays: false)), "no bays, no tanks");
        Assert.IsTrue(Aboard(Carrier(Player)).Where(t => t.IsVehicle).All(t => t.Name == Tank));
    }

    [TestMethod]
    public void ACreatureIsNeverTheDoctrinesInfantry()
    {
        Player.UnlockEmpireTroop("Wyvern");
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Wyvern").SoftAttack > ResourceManager.GetTroopTemplate(Marine).SoftAttack,
                      "setup: the Wyvern attacks troops harder");
        Assert.IsTrue(Aboard(Carrier(Player)).All(t => t.Name == Marine));
    }

    [TestMethod]
    public void AModuleSetToADesignGivesItsSquadsThatDesign()
    {
        AddDesign("TEST_ShipMarines", Marine);
        Ship ship = Carrier(Player, "TEST_ShipMarines", barracks: 3);
        Assert.IsTrue(Aboard(ship).Length == 3 && Aboard(ship).All(t => t.Design == "TEST_ShipMarines"));
    }

    [TestMethod]
    public void ABodysCurrentDesignSavedBeforeTheDoctrineFollowsIt()
    {
        Player.UnlockEmpireTroop(Tank);
        Troop[] squads = Aboard(Carrier(Player, "*" + Tank, barracks: 2));
        AssertEqual(2, squads.Length);
        AssertEqual(0, squads.Count(t => t.IsVehicle), "2 squads for 2 bays, which the Doctrine makes infantry, where the tanks' current design gave tanks");
    }

    [TestMethod]
    public void ADesignTheEmpireCannotBuildFollowsTheDoctrine()
    {
        AddDesign("TEST_Locked", Marine, weapons: new[] { "Polaron Rifle" });
        Assert.IsFalse(Player.CanBuildTroopDesign(ResourceManager.GetTroopDesign("TEST_Locked", out TroopDesign d) ? d : null), "setup: locked");
        string[] designs = Aboard(Carrier(Player, "TEST_Locked", barracks: 2)).Select(t => t.Design).ToArray();
        CollectionAssert.AreEqual(new[] { Player.DoctrinePick(Empire.BalancedAutomatic, vehicles: false).Name,
                                          Player.DoctrinePick(Empire.InfantryAutomatic, vehicles: false).Name }, designs,
                                  "infantry slots 1 and 2");
    }

    [TestMethod]
    public void AnAIShipAlwaysFollowsItsDoctrine()
    {
        AddDesign("TEST_ShipMarines", Marine);
        Enemy.UnlockEmpireTroop(Marine);
        Ship theirs = Carrier(Enemy, "TEST_ShipMarines", barracks: 2);
        Assert.IsTrue(Aboard(theirs).Length == 2 && Aboard(theirs).All(t => t.Design != "TEST_ShipMarines"), "a design by name");
        Enemy.UnlockEmpireTroop(Tank);
        theirs = Carrier(Enemy, TankDesign, barracks: 2);
        AssertEqual(0, Vehicles(theirs), "2 squads for 2 bays come as infantry");
    }

    [TestMethod]
    public void VehiclesChosenBeyondTheBaysComeAsInfantry()
    {
        Player.UnlockEmpireTroop(Tank);
        AssertEqual(2, Vehicles(Carrier(Player, TankDesign, barracks: 3)), "3 barracks set to tanks and 2 bays: 2 tanks");
        AssertEqual(3, Aboard(Carrier(Player, TankDesign, barracks: 3)).Length, "and an infantry squad");
        AssertEqual(0, Vehicles(Carrier(Player, TankDesign, barracks: 3, bays: false)), "with the bays gone, infantry");
    }

    [TestMethod]
    public void AModulesChoiceIsSavedWithTheDesign()
    {
        string file = Path.Combine(Path.GetTempPath(), $"SD_TroopChoice_{Guid.NewGuid():N}.design");
        try
        {
            Assert.IsTrue(ResourceManager.Ships.GetDesign(CarrierName, out IShipDesign from), "setup: the carrier design");
            ShipDesign design = ((ShipDesign)from).GetClone("TEST_TroopChoice");
            AddDesign("TEST_ShipMarines", Marine);
            DesignSlot[] slots = from.GetOrLoadDesignSlots().Select(s => s.ModuleUID == Barracks ? new DesignSlot(s) { HangarShipUID = "TEST_ShipMarines" } : s).ToArray();
            design.SetDesignSlots(slots, updateRole: false);
            design.Save(file);
            ShipDesign back = ShipDesign.Parse(file);
            Ship ship = SpawnShip(Ship.CreateNewShipTemplate(Empire.Void, back), Player, new Vector2(-200_000));
            Assert.IsTrue(Aboard(ship).Length == 8 && Aboard(ship).All(t => t.Design == "TEST_ShipMarines"),
                          "a ship built from the design read back gets its barracks' design");
        }
        finally
        {
            File.Delete(file);
        }
    }

    [TestMethod]
    public void TheDesignerKeepsATroopModulesChoiceAndDropsAnyOther()
    {
        AddDesign("TEST_ShipMarines", Marine);
        Assert.IsNull(Module(Barracks, "*Space Marine").HangarShipUID, "a body's current design, saved before the Doctrine, is the Doctrine");
        AssertEqual("TEST_ShipMarines", Module(Barracks, "TEST_ShipMarines").HangarShipUID, "a design");
        Assert.IsNull(Module(Barracks, "DynamicLaunch").HangarShipUID, "a hangar's setting is the Doctrine");
        Assert.IsNull(Module(Barracks, "TEST_NoSuchDesign").HangarShipUID, "and so is a design that is gone");
        Assert.IsNull(Module("PowerConduit", "TEST_ShipMarines").HangarShipUID, "a module that brings no troops takes none");
        Assert.IsFalse(TroopModuleChoice.Takes(ResourceManager.GetModuleTemplate("PirateAssaultBay")),
                       "nor a hangar that does, the pirates' assault bay, which keeps its shuttle");
    }

    DesignModuleGrid Grid() => new(null, "TroopCapTest", Hull);

    ShipModule Module(string uid, string choice = null)
        => ShipModule.CreateDesignModule(UState, uid, ModuleOrientation.Normal, 0, choice, Hull);

    static SlotStruct FreeFor(DesignModuleGrid grid, ShipModule module)
    {
        foreach (SlotStruct s in grid.SlotsList)
            if (s.Root.Module == null && grid.ModuleFitsAtSlot(s, module))
            {
                bool clear = true;
                for (int x = 0; x < module.XSize && clear; ++x)
                for (int y = 0; y < module.YSize && clear; ++y)
                    clear = grid.Get(new Point(s.Pos.X + x, s.Pos.Y + y))?.Root.Module == null;
                if (clear)
                    return s;
            }
        Assert.Fail($"setup: room for {module.UID}");
        return null;
    }

    [TestMethod]
    public void TheGridRefusesVehicleSquadsBeyondItsTroopBays()
    {
        Player.UnlockEmpireTroop(Tank);
        string tanks = TankDesign;
        DesignModuleGrid grid = Grid();
        ShipModule tankBarracks = Module(Barracks, tanks);
        Assert.IsTrue(grid.VehiclesPastTroopBaysAfterInstalls(FreeFor(grid, tankBarracks), tankBarracks, null, null), "no bays");
        Assert.IsFalse(grid.VehiclesPastTroopBaysAfterInstalls(FreeFor(grid, Module(Barracks)), Module(Barracks), null, null), "infantry need none");

        ShipModule bay = Module(Bay);
        SlotStruct bayAt = FreeFor(grid, bay);
        grid.InstallModule(bayAt, bay);
        SlotStruct tankAt = FreeFor(grid, tankBarracks);
        grid.ClearSlots(bayAt, bay);
        Assert.IsFalse(grid.VehiclesPastTroopBaysAfterInstalls(bayAt, bay, tankAt, tankBarracks), "a bay placed with the tanks counts");

        grid.InstallModule(FreeFor(grid, bay), bay);
        AssertEqual(1, grid.TroopBays());
        Assert.IsFalse(grid.VehiclesPastTroopBaysAfterInstalls(FreeFor(grid, tankBarracks), tankBarracks, null, null), "one tank squad, one bay");
        SlotStruct placed = FreeFor(grid, tankBarracks);
        grid.InstallModule(placed, tankBarracks);
        AssertEqual(1, grid.VehicleSquads());
        Assert.IsFalse(grid.VehiclesPastTroopBaysAfterInstalls(placed, Module(Barracks, tanks), null, null), "a tank squad laid over the one there");
        ShipModule second = Module(Barracks, tanks);
        Assert.IsTrue(grid.VehiclesPastTroopBaysAfterInstalls(FreeFor(grid, second), second, null, null), "a second tank squad");
        Assert.IsTrue(grid.VehiclesPastTroopBaysAfterReplace(Module(BigBarracks, tanks), Barracks), "or more tanks in its place");
        Assert.IsFalse(grid.VehiclesPastTroopBaysAfterReplace(Module(Barracks), Barracks), "infantry in its place");
        Assert.IsTrue(grid.VehiclesPastTroopBaysAfterInstalls(FreeFor(grid, second), second, FreeFor(grid, second), second), "a mirror too");
    }

    [TestMethod]
    public void ADesignOverTheCapMayShedVehiclesButNotAddThem()
    {
        Player.UnlockEmpireTroop(Tank);
        string tanks = TankDesign;
        DesignModuleGrid grid = Grid();
        SlotStruct at = FreeFor(grid, Module(Barracks, tanks));
        grid.InstallModule(at, Module(Barracks, tanks));
        AssertEqual(1, grid.VehicleSquads(), "setup: a tank squad and no bay, as a design whose bay was taken out");
        Assert.IsFalse(grid.VehiclesPastTroopBaysAfterInstalls(at, Module(Barracks), null, null), "infantry over it");
        Assert.IsFalse(grid.VehiclesPastTroopBaysAfterInstalls(FreeFor(grid, Module("PowerConduit")), Module("PowerConduit"), null, null),
                       "nor does anything else add tanks");
    }

    (ShipDesignScreen, ModuleSelection) Shipyard()
    {
        var shipyard = new ShipDesignScreen(Universe, null);
        shipyard.CurrentDesign = new ShipDesign(Hull, "ZzTroopChoice");
        shipyard.ModuleGrid = new DesignModuleGrid(shipyard, shipyard.CurrentDesign);
        return (shipyard, new ModuleSelection(shipyard, new LocalPos(5, 100), new Vector2(305, 600)));
    }

    static string[] Choices(ModuleSelection modules) => modules.ChooseTroopsSL.AllEntries.Select(e => e.Choice).ToArray();

    [TestMethod]
    public void TheListOffersTheDoctrineAndDesignsVehiclesOnlyWithBays()
    {
        Player.UnlockEmpireTroop(Tank);
        Player.UnlockEmpireTroop("Wyvern");
        AddDesign("TEST_ShipMarines", Marine);
        AddDesign("TEST_ShipTanks", Tank);
        AddDesign("TEST_ShipOld", Marine).Obsolete = true;
        foreach (TroopDesign design in ResourceManager.TroopDesigns.Where(d => d.IsAIDesign && (d.Troop == Marine || d.Troop == Tank)))
            Player.SetObsolete(design, true);
        var (shipyard, modules) = Shipyard();
        using (shipyard)
        {
            shipyard.ActiveModule = Module(Barracks);
            modules.ChooseTroopsSL.Refresh();
            CollectionAssert.AreEqual(new[] { null, MarineDesign, "TEST_ShipMarines" }, Choices(modules),
                                      "the Doctrine and the infantry's designs; no vehicles, creatures or obsolete designs");

            ShipModule bay = Module(Bay);
            shipyard.ModuleGrid.InstallModule(FreeFor(shipyard.ModuleGrid, bay), bay);
            modules.ChooseTroopsSL.Refresh();
            CollectionAssert.AreEqual(new[] { null, MarineDesign, TankDesign, "TEST_ShipMarines", "TEST_ShipTanks" },
                                      Choices(modules), "once a troop bay is placed, the vehicles too");
        }
    }

    [TestMethod]
    public void AVehicleChoiceForMoreSquadsThanBaysIsRefused()
    {
        Player.UnlockEmpireTroop(Tank);
        var (shipyard, modules) = Shipyard();
        using (shipyard)
        {
            ShipModule bay = Module(Bay);
            shipyard.ModuleGrid.InstallModule(FreeFor(shipyard.ModuleGrid, bay), bay);
            TroopChoiceScrollList list = modules.ChooseTroopsSL;
            FieldInfo saved = typeof(ShipDesignScreen).GetField("ShipSaved", Private);
            saved.SetValue(shipyard, true);

            shipyard.ActiveModule = Module(BigBarracks);
            list.Refresh();
            list.OnItemClicked(list.AllEntries.First(e => e.Choice == TankDesign));
            Assert.IsNull(shipyard.ActiveModule.HangarShipUID, "6 tank squads for 1 bay");

            shipyard.ActiveModule = Module(Barracks);
            list.Refresh();
            list.OnItemClicked(list.AllEntries.First(e => e.Choice == TankDesign));
            AssertEqual(TankDesign, shipyard.ActiveModule.HangarShipUID, "1 for 1");
            Assert.IsTrue((bool)saved.GetValue(shipyard), "a choice for the module in hand changes the design only once it is placed");
        }
    }

    [TestMethod]
    public void TheShipyardRefusesToPlaceVehiclesBeyondTheBaysAndLeavesOutAMirrorThatWould()
    {
        Player.UnlockEmpireTroop(Tank);
        var (shipyard, _) = Shipyard();
        using (shipyard)
        {
            DesignModuleGrid grid = shipyard.ModuleGrid;
            Type installType = typeof(ShipDesignScreen).GetNestedType("SlotInstall", BindingFlags.NonPublic);
            MethodInfo limits = typeof(ShipDesignScreen).GetMethod("LimitsOnShip", Private);
            object Install(ShipModule module, SlotStruct at)
            {
                object install = Activator.CreateInstance(installType, at, module);
                installType.GetMethod("UpdateCanInstallTo").Invoke(install, new object[] { grid });
                return install;
            }
            string Outcome(ShipModule module, SlotStruct mirrorAt, out object mirror)
            {
                var args = new[] { Install(module, FreeFor(grid, module)), mirrorAt == null ? Activator.CreateInstance(installType) : Install(module, mirrorAt) };
                string outcome = limits.Invoke(shipyard, args).ToString();
                mirror = args[1];
                return outcome;
            }
            string tanks = TankDesign;

            AssertEqual("RefusedForBays", Outcome(Module(Barracks, tanks), null, out _), "no bays");
            ShipModule bay = Module(Bay);
            grid.InstallModule(FreeFor(grid, bay), bay);
            AssertEqual("Within", Outcome(Module(Barracks, tanks), null, out _), "one bay, one tank squad");

            ShipModule tankBarracks = Module(Barracks, tanks);
            SlotStruct first = FreeFor(grid, tankBarracks);
            grid.InstallModule(first, Module(Barracks));
            SlotStruct second = FreeFor(grid, tankBarracks);
            grid.ClearSlots(first.Root, first.Root.Module);
            AssertEqual("MirrorLeftOutForBays", Outcome(tankBarracks, second, out object leftOut), "a tank squad and its mirror for one bay");
            Assert.IsNull(installType.GetField("Slot").GetValue(leftOut), "the mirror is left out");
        }
    }

    [TestMethod]
    public void APlacedModuleIsRefusedAVehicleChoiceBeyondTheBays()
    {
        Player.UnlockEmpireTroop(Tank);
        AddDesign("TEST_ShipTanks", Tank);
        var (shipyard, modules) = Shipyard();
        using (shipyard)
        {
            DesignModuleGrid grid = shipyard.ModuleGrid;
            ShipModule bay = Module(Bay);
            grid.InstallModule(FreeFor(grid, bay), bay);
            ShipModule tanks = Module(Barracks, TankDesign);
            grid.InstallModule(FreeFor(grid, tanks), tanks);
            ShipModule infantry = Module(Barracks);
            grid.InstallModule(FreeFor(grid, infantry), infantry);
            TroopChoiceScrollList list = modules.ChooseTroopsSL;
            shipyard.ActiveModule = null;
            FieldInfo saved = typeof(ShipDesignScreen).GetField("ShipSaved", Private);
            saved.SetValue(shipyard, true);

            shipyard.HighlightedModule = infantry;
            list.Refresh();
            list.OnItemClicked(list.AllEntries.First(e => e.Choice == TankDesign));
            Assert.IsNull(infantry.HangarShipUID, "a second tank squad for one bay");
            Assert.IsTrue((bool)saved.GetValue(shipyard), "a refused choice changes nothing");

            shipyard.HighlightedModule = tanks;
            list.Refresh();
            list.OnItemClicked(list.AllEntries.First(e => e.Choice == "TEST_ShipTanks"));
            AssertEqual("TEST_ShipTanks", tanks.HangarShipUID, "the tank squad there may change its design");
            Assert.IsFalse((bool)saved.GetValue(shipyard), "and the ship's design then has changes to save");
        }
    }

    [TestMethod]
    public void TheShipyardRefusesToReplaceModulesWithMoreVehiclesThanBays()
    {
        Player.UnlockEmpireTroop(Tank);
        var (shipyard, _) = Shipyard();
        using (shipyard)
        {
            DesignModuleGrid grid = shipyard.ModuleGrid;
            ShipModule bay = Module(Bay);
            grid.InstallModule(FreeFor(grid, bay), bay);
            SlotStruct first = FreeFor(grid, Module(Barracks));
            grid.InstallModule(first, Module(Barracks));
            grid.InstallModule(FreeFor(grid, Module(Barracks)), Module(Barracks));
            shipyard.ActiveModule = Module(Barracks, TankDesign);

            object outcome = typeof(ShipDesignScreen).GetMethod("ReplaceModulesWith", Private).Invoke(shipyard, new object[] { first, shipyard.ActiveModule });

            AssertEqual("RefusedForBays", outcome.ToString(), "both barracks turned to tanks for one bay");
            AssertEqual(0, grid.VehicleSquads(), "and none was");
        }
    }
}
