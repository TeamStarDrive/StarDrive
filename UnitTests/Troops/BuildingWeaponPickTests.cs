using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDGraphics.Input;
using SDUtils;
using Ship_Game;
using Ship_Game.GameScreens.Armory;
using Ship_Game.Gameplay;
using Ship_Game.UI;
using Color = Microsoft.Xna.Framework.Color;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Troops;

/// <summary>
/// Every empire arms its combat buildings slot by slot: a building with two slots fires slots 1 and 2 (2904). Only
/// vehicle weapons fit a building slot (3113, 3150). The player drags them onto the slot list
/// of the Armory's Building weapons panel from its Buildings tab (3116) and presses Execute, which arms every combat
/// building of the player's at no cost (3117); a slot left on Automatic fires the AI's pick for it (3115). The AI's
/// picks (3114): at peace every slot takes the strongest weapon; at war slot 1 takes the strongest against the enemies'
/// share of vehicles, slot 2 the best against infantry and slot 3 the best against vehicles, and further slots slot
/// 1's. A building fighting on its tile keeps the weapons it had when the fight started until the fight is over
/// (3118).
/// </summary>
[TestClass]
public class BuildingWeaponPickTests : StarDriveTest
{
    const string Light = "TEST_LightGun";
    const string Heavy = "TEST_HeavyGun";
    const string Cheap = "TEST_CheapGun";
    const string Rifle = "TEST_PickRifle";
    const string Locked = "TEST_LockedGun";
    readonly Planet Homeworld;

    public BuildingWeaponPickTests()
    {
        CreateUniverseAndPlayerEmpire();
        UState.Paused = false;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
        AddWeapon(Light, GroundMount.Vehicle, damage: 1000f, delay: 0.5f, cost: 6f);
        AddWeapon(Heavy, GroundMount.Vehicle, damage: 6000f, delay: 4f, cost: 9f);
        AddWeapon(Cheap, GroundMount.Vehicle, damage: 500f, delay: 1f, cost: 4f);
        AddWeapon(Rifle, GroundMount.Infantry, damage: 10000f, delay: 1f, cost: 5f);
        AddWeapon(Locked, GroundMount.Vehicle, damage: 100000f, delay: 1f, cost: 20f);
        foreach (string uid in new[] { Light, Heavy, Cheap, Rifle })
            Player.UnlockEmpireGroundWeapon(uid);
    }

    [TestCleanup]
    public void RemoveTestWeapons()
    {
        foreach (string uid in new[] { Light, Heavy, Cheap, Rifle, Locked })
            ResourceManager.RemoveGroundWeaponForTesting(uid);
    }

    static void AddWeapon(string uid, GroundMount mount, float damage, float delay, float cost)
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = uid, Name = uid, DamageAmount = damage, HitChance = 100f, FireDelay = delay, GroundMount = mount,
            GroundTarget = GroundTarget.Buildings, GroundEffectiveRange = 100f, GroundMaxRange = 100f, GroundCost = cost,
        });
    }

    string[] Slots(int count) => Enumerable.Range(0, count).Select(s => Player.GroundWeaponForSlot(s)?.UID).ToArray();

    void Update() => Universe.Input.Update(new UpdateTimes(1 / 60f, 0f));

    void Hover(Vector2 at, ArmoryScreen screen)
    {
        MockInput.MousePos = at;
        Update();
        screen.HandleInput(Universe.Input);
    }

    static void LayOut(ArmoryScreen screen) => screen.Update(1f / 60f);

    void Press(Vector2 at, bool right, System.Func<InputState, bool> handle)
    {
        try
        {
            MockInput.MousePos = at;
            Update();
            if (right)
                MockInput.RightMouse = ButtonState.Pressed;
            else
                MockInput.LeftMouse = ButtonState.Pressed;
            Update();
            handle(Universe.Input);
        }
        finally
        {
            MockInput.LeftMouse = MockInput.RightMouse = ButtonState.Released;
            Update();
            handle(Universe.Input);
        }
    }

    static void SetWar(Empire a, Empire b, bool atWar)
    {
        a.GetRelations(b).AtWar = atWar;
        b.GetRelations(a).AtWar = atWar;
    }

    [TestMethod]
    public void OnlyVehicleWeaponsFitABuildingSlot()
    {
        Assert.IsTrue(Empire.FitsBuildings(ResourceManager.GetGroundWeaponOrNull(Light)), "a vehicle weapon");
        Assert.IsFalse(Empire.FitsBuildings(new WeaponTemplate { UID = "TEST_NoClass", DamageAmount = 500f, HitChance = 100f, FireDelay = 1f }),
                       "never a weapon naming no class, which never loads (3150)");
        Assert.IsFalse(Empire.FitsBuildings(ResourceManager.GetGroundWeaponOrNull(Rifle)), "never an infantry weapon");
        Assert.IsFalse(Empire.FitsBuildings(ResourceManager.GetGroundWeaponOrNull("Antlion Mandibles")), "nor a creature's");
        string[] listed = Player.BuildingWeapons().Select(w => w.UID).Where(uid => uid.StartsWith("TEST_")).ToArray();
        CollectionAssert.AreEqual(new[] { Cheap, Light, Heavy }, listed, "the Buildings tab lists the unlocked ones that fit, cheapest first");
    }

    [TestMethod]
    public void AtPeaceEverySlotTakesTheStrongestWeapon()
    {
        Player.SetEnemySquadsForTesting(-1f, 750f);
        Assert.AreEqual(Light, Player.StrongestGroundWeapon().UID, "2000 per second unarmored, to the heavy gun's 1500");
        CollectionAssert.AreEqual(new[] { Light, Light, Light, Light }, Slots(4));
    }

    [TestMethod]
    public void AtWarSlotOneWeighsTheEnemiesVehiclesSlotTwoFightsInfantryAndSlotThreeVehicles()
    {
        Player.SetEnemySquadsForTesting(0.2f, 750f);
        CollectionAssert.AreEqual(new[] { Light, Light, Heavy, Light }, Slots(4),
            "a fifth vehicles: the light gun's 1700 beats the heavy's 1462 in slot 1; the light is best against infantry, "
            + "the heavy against 750 armor (1312 to 500); a fourth slot fires slot 1's weapon");
        Player.SetEnemySquadsForTesting(0.8f, 750f);
        CollectionAssert.AreEqual(new[] { Heavy, Light, Heavy, Heavy }, Slots(4), "four fifths vehicles: the heavy gun takes slot 1");
        Player.SetEnemySquadsForTesting(0.8f, 0f);
        Assert.AreEqual(Light, Player.GroundWeaponForSlot(0).UID, "against vehicles without armor the light gun is better again");
    }

    [TestMethod]
    public void ThePlayersPicksFillTheirSlotsAndTheRestStayAutomatic()
    {
        Player.SetEnemySquadsForTesting(-1f, 750f);
        Player.SetBuildingWeaponPicks(new[] { null, Heavy, Rifle, Locked, null });
        CollectionAssert.AreEqual(new[] { Light, Heavy, Light, Light }, Slots(4),
            "slot 2 fires the pick; an infantry weapon and one not unlocked are refused, so those slots stay automatic");
        AssertEqual(2, Player.BuildingWeaponPicksCopy().Length, "only up to the last pick kept");
        Player.UnlockEmpireGroundWeapon(Locked);
        Player.SetBuildingWeaponPicks(new[] { Locked });
        Assert.AreEqual(Locked, Player.GroundWeaponForSlot(0).UID, "once unlocked it can be picked");
        Player.SetBuildingWeaponPicks(new string[0]);
        Assert.AreEqual(Locked, Player.GroundWeaponForSlot(0).UID, "and Automatic takes it as the strongest");
    }

    [TestMethod]
    public void AnEmpireMeasuresTheVehiclesAmongTheSquadsOfTheEmpiresAtWarWithIt()
    {
        Planet theirs = AddHomeWorldToEmpire(new Vector2(400_000), Enemy);
        foreach (Troop t in theirs.Troops.GetTroopsOf(Enemy).ToArray())
            theirs.Troops.TryRemoveTroop(theirs.TilesList.First(tile => tile.TroopsHere.ContainsRef(t)), t, quiet: true);
        PlanetGridSquare[] free = theirs.TilesList.Where(t => t.NothingOnTile).ToArray();
        for (int i = 0; i < 3; ++i)
            theirs.AddTroop(ResourceManager.CreateTroop("Space Marine", Enemy), free[i]);
        Troop tank = ResourceManager.CreateTroop("Spider Tank", Enemy);
        tank.UnitArmor = 0.6f;
        theirs.AddTroop(tank, free[3]);

        SetWar(Player, Enemy, false);
        Player.UpdateHeavyTeams();
        AssertEqual(-1f, Player.VehicleShareOfEnemies, "at peace nothing is measured");

        SetWar(Player, Enemy, true);
        Player.UpdateHeavyTeams();
        AssertEqual(0.25f, Player.VehicleShareOfEnemies, "one tank squad of four squads; their combat buildings do not count");
        AssertEqual(0.6f, Player.VehicleArmorOfEnemies, "the armor of their vehicles");
    }

    [TestMethod]
    public void AFightingBuildingKeepsItsWeaponsUntilTheFightIsOver()
    {
        Player.SetEnemySquadsForTesting(-1f, 750f);
        PlanetGridSquare tile = Homeworld.TilesList.First(t => t.CombatBuildingOnTile && t.NoTroopsOnTile);
        Building b = tile.Building;
        Assert.AreEqual(Light, b.GroundWeapon(0, Player).UID, "setup: the building fires the strongest");
        Troop raiders = ResourceManager.CreateTroop("Space Marine", Enemy);
        Homeworld.AddTroop(raiders, tile);
        TileFight.Update(tile, Homeworld, 0.02f);
        Assert.IsTrue(tile.Fighting, "setup: the fight started");

        Player.SetBuildingWeaponPicks(new[] { Heavy });
        Assert.AreEqual(Light, b.GroundWeapon(0, Player).UID, "the fight goes on with the weapon it started with");
        Assert.AreEqual(Heavy, Player.GroundWeaponForSlot(0).UID, "while a building not fighting takes the new pick at once");

        Homeworld.Troops.TryRemoveTroop(tile, raiders, quiet: true);
        for (int i = 0; i < 500 && tile.Fighting; ++i)
            TileFight.Update(tile, Homeworld, 0.02f);
        Assert.IsFalse(tile.Fighting, "setup: the fight is over");
        Assert.AreEqual(Heavy, b.GroundWeapon(0, Player).UID, "then it re-arms");
    }

    [TestMethod]
    public void ABuildingFinishedDuringAFightLocksItsWeaponsWhenItFirstFights()
    {
        Player.SetEnemySquadsForTesting(-1f, 750f);
        PlanetGridSquare tile = Homeworld.TilesList.First(t => t.CombatBuildingOnTile && t.NoTroopsOnTile);
        Building b = tile.Building;
        Homeworld.AddTroop(ResourceManager.CreateTroop("Space Marine", Enemy), tile);
        TileFight.Update(tile, Homeworld, 0.02f);
        Assert.IsTrue(tile.Fighting, "setup: the fight started");
        b.GroundSlotWeapons = null;
        Player.SetBuildingWeaponPicks(new[] { Heavy });
        TileFight.Update(tile, Homeworld, 0.02f);
        TileFight.Update(tile, Homeworld, 0.02f);
        Player.SetBuildingWeaponPicks(new[] { Cheap });
        Assert.AreEqual(Heavy, b.GroundWeapon(0, Player).UID, "it locks the pick it had when it first fought");
    }

    [TestMethod]
    public void ArmorNoWeaponGetsThroughLeavesTheStrongestInTheVehicleSlot()
    {
        Player.SetEnemySquadsForTesting(0.5f, 1_000_000f);
        Assert.AreEqual(Light, Player.GroundWeaponForSlot(2).UID, "the strongest, not the building's own default weapon");
        Assert.AreEqual(Light, Player.GroundWeaponForSlot(0).UID, "and slot 1 still weighs infantry");
    }

    [TestMethod]
    public void PicksTheEnemyMixAndAFightingBuildingsWeaponsAreSaved()
    {
        Player.SetEnemySquadsForTesting(0.4f, 0.5f);
        Player.SetBuildingWeaponPicks(new[] { null, Heavy });
        PlanetGridSquare tile = Homeworld.TilesList.First(t => t.CombatBuildingOnTile && t.NoTroopsOnTile);
        tile.Building.GroundSlotWeapons = new[] { Cheap };
        UState.StarDate = 1001f;

        SavedGame save = Universe.Save("UnitTest.BuildingWeaponPicks", throwOnError: true);
        UniverseScreen loaded = LoadSave(save.SaveFile);
        Empire player = loaded.UState.Player;

        CollectionAssert.AreEqual(new[] { null, Heavy }, player.BuildingWeaponPicksCopy());
        AssertEqual(0.4f, player.VehicleShareOfEnemies);
        AssertEqual(0.5f, player.VehicleArmorOfEnemies);
        Building back = loaded.UState.GetPlanet(Homeworld.Id).TilesList.First(t => t.X == tile.X && t.Y == tile.Y).Building;
        Assert.AreEqual(Cheap, back.GroundWeapon(0, player).UID, "the weapon a fighting building locked");
    }

    [TestMethod]
    public void TheArmoryListsBuildingWeaponsInItsOwnTabAndExecuteArmsTheBuildings()
    {
        Player.SetEnemySquadsForTesting(-1f, 750f);
        bool paused = UState.Paused;
        var screen = new ArmoryScreen(Universe, null);
        try
        {
            screen.LoadContent();
            screen.SelectGearTabForTesting(3);
            ScrollList<ArmoryItem> gear = screen.GearListForTesting;
            string[] listed = screen.ListedGearForTesting.Where(e => e.Weapon != null).Select(e => e.Weapon.UID).ToArray();
            Assert.IsTrue(listed.Contains(Light) && listed.Contains(Cheap) && !listed.Contains(Rifle), "the Buildings tab: vehicle weapons only");

            LayOut(screen);
            Assert.IsTrue(screen.NameBoxForTesting.Y > screen.ScreenHeight - 60 && screen.NameEntryForTesting.Color == Color.White,
                          "the design's name sits at the bottom, white while saved, as in the shipyard");
            screen.Editor.SetName("TEST_Renamed");
            LayOut(screen);
            Assert.AreEqual(Color.OrangeRed, screen.NameEntryForTesting.Color, "and orange-red with changes not saved");
            ScrollList<BuildingSlotItem> slots = screen.SlotListForTesting;
            int most = ResourceManager.BuildingsDict.Values.Max(Building.GroundSlotsOf);
            AssertEqual(most, slots.AllEntries.Count, "a row for every slot a building can have");

            Hover(slots.AllEntries[1].Center, screen);
            gear.OnItemDragged(screen.ListedGearForTesting.First(e => e.Weapon?.UID == Heavy), DragEvent.End, true);
            Assert.AreEqual(Heavy, screen.PendingBuildingWeapon(1)?.UID, "a drop on slot 2 picks it");
            Assert.IsTrue(screen.BuildingPicksPending && screen.IsSlotChanged(1), "not executed yet");
            Assert.AreEqual(Light, Player.GroundWeaponForSlot(1).UID, "so the buildings keep firing the old weapon");

            MockInput.MousePos = new Vector2(5f, 5f);
            Update();
            gear.OnItemDragged(screen.ListedGearForTesting.First(e => e.Weapon?.UID == Light), DragEvent.End, true);
            Assert.AreEqual(Heavy, screen.PendingBuildingWeapon(1)?.UID, "a drop after the mouse left the row picks nothing there");

            screen.ExecuteButtonForTesting.OnClick(screen.ExecuteButtonForTesting);
            Assert.AreEqual(Heavy, Player.GroundWeaponForSlot(1).UID, "Execute arms the buildings");
            Assert.IsFalse(screen.BuildingPicksPending, "and nothing is pending");

            Press(slots.AllEntries[1].Center, right: true, screen.HandleInput);
            Assert.IsNull(screen.PendingBuildingWeapon(1), "a right-click sets the slot back to Automatic");

            gear.OnItemDoubleClicked(screen.ListedGearForTesting.First(e => e.Weapon?.UID == Cheap));
            Assert.IsTrue(Enumerable.Range(0, most).All(s => screen.PendingBuildingWeapon(s)?.UID == Cheap), "a double-click picks it for every slot");
            gear.OnItemClicked(screen.ListedGearForTesting.First(e => e.Weapon?.UID == Light));
            Press(slots.AllEntries[2].Center, right: false, screen.HandleInput);
            Assert.AreEqual(Light, screen.PendingBuildingWeapon(2)?.UID, "a weapon clicked in the list goes to the slot clicked next (3149)");
            Assert.AreEqual(Cheap, screen.PendingBuildingWeapon(1)?.UID, "only that one");
            Assert.IsFalse(screen.SetBuildingSlot(0, Rifle), "an infantry weapon never fits");
        }
        finally
        {
            screen.Dispose();
            UState.Paused = paused;
        }
    }
}
