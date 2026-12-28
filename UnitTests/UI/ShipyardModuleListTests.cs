using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Ships;
using Ship_Game.UI;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.UI;

/// <summary>
/// Each tab of the shipyard's module list opens the categories the player left open in it,
/// and the list opens on the tab the player last used.
/// </summary>
[TestClass]
public class ShipyardModuleListTests : StarDriveTest
{
    const int Weapons = 0, Power = 1, Defense = 2, Special = 3;

    readonly ShipDesignScreen Shipyard;
    readonly ModuleSelection Modules;
    readonly ShipHull Dreadnought;
    ModuleSelectScrollList List => Modules.ModuleSelectList;

    public ShipyardModuleListTests()
    {
        CreateUniverseAndPlayerEmpire();
        foreach (ShipModule m in ResourceManager.ShipModuleTemplates)
            if (m.ModuleType != ShipModuleType.Hangar && !m.IsSupplyBay && !m.IsMiningBay && !m.IsSalvageBay)
                Player.UnlockEmpireShipModule(m.UID); // the craft that hangars and bays launch are not loaded in tests

        Assert.IsTrue(ResourceManager.Hull("Terran/Dreadnought", out Dreadnought), "setup: hull");
        Shipyard = new ShipDesignScreen(Universe, null);
        SetHull(Dreadnought);
        Modules = new ModuleSelection(Shipyard, new LocalPos(5, 100), new Vector2(305, 600));
    }

    [TestCleanup]
    public override void Cleanup()
    {
        Shipyard.Dispose();
        base.Cleanup();
    }

    void SetHull(ShipHull hull)
    {
        Shipyard.CurrentDesign = new ShipDesign(hull, "ZzModuleList");
        Shipyard.ModuleGrid = new DesignModuleGrid(Shipyard, Shipyard.CurrentDesign);
    }

    ModuleSelectListItem Header(string text)
    {
        for (int i = 0; i < List.NumEntries; ++i)
            if (List[i].HeaderText == text)
                return List[i];
        Assert.Fail($"the list shows no '{text}' category");
        return null;
    }

    string[] Headers() => List.AllEntries.Select(h => h.HeaderText).ToArray();
    string OpenHeaders() => string.Join(", ", List.AllEntries.Where(h => h.Expanded).Select(h => h.HeaderText));

    void Click(ModuleSelectListItem header)
    {
        header.Expand(!header.Expanded);
        List.OnItemClicked(header);
    }

    [TestMethod]
    public void ATabOpensTheCategoriesThePlayerLeftOpen()
    {
        Modules.SelectedIndex = Power;
        Assert.AreEqual("PowerPlant", OpenHeaders(), "setup: the Pwr tab first opens on the power plants");

        Click(Header("PowerPlant"));
        Click(Header("Engine"));
        Modules.SelectedIndex = Defense;
        Modules.SelectedIndex = Power;
        Assert.AreEqual("Engine", OpenHeaders(), "back on the Pwr tab, the engines are open and the power plants closed");

        Modules.ResetActiveCategory();
        Assert.AreEqual("Engine", OpenHeaders(), "a rebuilt list, as after the obsolete filter or a new tech, keeps them");
    }

    [TestMethod]
    public void ATabThePlayerClosedStaysClosed()
    {
        Modules.SelectedIndex = Weapons;
        Assert.AreNotEqual("", OpenHeaders(), "setup: the Wpn tab first opens on a category");

        Click(List.AllEntries.First(h => h.Expanded));
        Modules.SelectedIndex = Special;
        Modules.SelectedIndex = Weapons;
        Assert.AreEqual("", OpenHeaders(), "back on the Wpn tab, every category is still closed");
    }

    [TestMethod]
    public void ATabThePlayerNeverTouchedOpensItsDefault()
    {
        Modules.SelectedIndex = Power;
        Click(Header("PowerPlant"));
        Assert.AreEqual("", OpenHeaders(), "setup: every category of the Pwr tab closed");
        Modules.SelectedIndex = Defense;
        Assert.AreEqual("Shield", OpenHeaders(), "each tab keeps its own categories");
    }

    [TestMethod]
    public void ACategoryKeepsItsStateAcrossHulls()
    {
        ShipHull fighter = ResourceManager.Hulls.First(h => h.Role == RoleName.fighter);
        SetHull(fighter);
        Modules.SelectedIndex = Weapons;
        string[] fighterHeaders = Headers();
        Assert.AreNotEqual(0, fighterHeaders.Length, "setup: the fighter hull shows weapon categories");

        SetHull(Dreadnought);
        Modules.ResetActiveCategory();
        string onlyOnDreadnought = Headers().FirstOrDefault(h => !fighterHeaders.Contains(h));
        string onBoth = Headers().FirstOrDefault(h => fighterHeaders.Contains(h));
        Assert.IsNotNull(onlyOnDreadnought, "setup: a weapon category the fighter hull does not show");
        Assert.IsNotNull(onBoth, "setup: a weapon category both hulls show");

        Click(List.AllEntries.First(h => h.Expanded));
        Click(Header(onlyOnDreadnought));
        Assert.AreEqual(onlyOnDreadnought, OpenHeaders(), "setup");

        SetHull(fighter);
        Modules.ResetActiveCategory();
        Assert.AreEqual("", OpenHeaders(), "the fighter shows no category the player left open on the Dreadnought");

        Click(Header(onBoth));
        SetHull(Dreadnought);
        Modules.ResetActiveCategory();
        string bothOpen = string.Join(", ", Headers().Where(h => h == onBoth || h == onlyOnDreadnought));
        Assert.AreEqual(bothOpen, OpenHeaders(), "the category opened on the fighter, and the one the fighter does not show");
    }

    string[] ModulesUnder(string header)
    {
        ModuleSelectListItem item = Header(header);
        item.Expand(true);
        var entries = new Array<ScrollListItemBase>();
        item.GetFlattenedVisibleExpandedEntries(entries);
        return entries.Skip(1).Select(e => ((ModuleSelectListItem)e).Module.UID).ToArray();
    }

    [TestMethod]
    public void ASpecialModuleIsListedUnderItsCategory()
    {
        Modules.SelectedIndex = Special;
        CollectionAssert.Contains(ModulesUnder("Food"), "TEST_HabitatFarmModule", "a Special module with <ModuleCategory>Food</ModuleCategory>");
        CollectionAssert.DoesNotContain(ModulesUnder("Special"), "TEST_HabitatFarmModule", "is not under Special as well");
        CollectionAssert.Contains(ModulesUnder("Special"), "TEST_HabitatModule", "a Special module without a category stays under Special");
    }

    [TestMethod]
    public void APowerModuleIsListedUnderItsCategory()
    {
        Modules.SelectedIndex = Power;
        Assert.AreEqual("PowerPlant", OpenHeaders(), "the tab still opens on the power plants");
        string[] engine = Headers().Where(h => h.Equals("Engine", System.StringComparison.OrdinalIgnoreCase)).ToArray();
        AssertEqual(1, engine.Length, "<ModuleCategory>engine</ModuleCategory> joins the Engine heading, whatever its case");
        Assert.AreEqual("Engine", engine[0], "which keeps its own spelling");
        CollectionAssert.Contains(ModulesUnder(engine[0]), "TEST_CategoryReactor", "a reactor with that category is listed there");
        CollectionAssert.Contains(ModulesUnder(engine[0]), "Engine", "beside the engines");
        CollectionAssert.DoesNotContain(ModulesUnder("PowerPlant"), "TEST_CategoryReactor", "and not under PowerPlant as well");
        CollectionAssert.Contains(ModulesUnder("PowerPlant"), "NuclearReactorSmall", "a reactor without a category stays under PowerPlant");
    }

    [TestMethod]
    public void ADefenseModuleIsListedUnderItsCategory()
    {
        Modules.SelectedIndex = Defense;
        Assert.AreEqual("Shield", OpenHeaders(), "the tab still opens on the shields");
        CollectionAssert.Contains(ModulesUnder("Test Plating"), "TEST_CategoryArmor", "an armor module with <ModuleCategory>Test Plating</ModuleCategory>");
        CollectionAssert.DoesNotContain(ModulesUnder("Armor"), "TEST_CategoryArmor", "is not under Armor as well");
        CollectionAssert.Contains(ModulesUnder("Armor"), "Ceramic Armor Small", "an armor module without a category stays under Armor");
    }

    [TestMethod]
    public void AWeaponKeepsItsWeaponTypeHeadingWhateverItsCategory()
    {
        Modules.SelectedIndex = Weapons;
        CollectionAssert.DoesNotContain(Headers(), "Test Lasers", "the Weapons tab does not read <ModuleCategory>");
        string heading = ResourceManager.GetWeaponTemplate("LaserBeam").WeaponType;
        CollectionAssert.Contains(ModulesUnder(heading), "TEST_CategoryLaser", "a weapon is listed under its weapon type");
    }

    [TestMethod]
    public void TheListOpensOnTheLastTab()
    {
        Modules.SelectedIndex = Defense;

        using var shipyard = new ShipDesignScreen(Universe, null) { CurrentDesign = Shipyard.CurrentDesign, ModuleGrid = Shipyard.ModuleGrid };
        var reopened = new ModuleSelection(shipyard, new LocalPos(5, 100), new Vector2(305, 600));
        AssertEqual(-1, reopened.SelectedIndex, "setup: a new shipyard has no tab yet");
        reopened.ResetActiveCategory();
        AssertEqual(Defense, reopened.SelectedIndex, "the shipyard opens on the tab last used");
    }
}
