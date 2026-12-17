using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.GameScreens.Armory;
using Ship_Game.GameScreens.LoadGame;
using Color = Microsoft.Xna.Framework.Color;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Troops;

/// <summary>
/// Armor pieces are GroundGear files, one per piece, each naming its slot and class (3165): an armor piece adds to its
/// wearer's armor, taken off every hit as the body's is, and the heavier pieces slow their wearer (3163). Techs unlock
/// them with a GroundGearUnlocked list and the research screen shows them; designs wear them per team at their cost per
/// unit carrying them; a squad's strength counts its average armor, and each team moves at its own speed. The AI's
/// automatic design wears the strongest armor that does not slow, and the Armory's Armor tab lists the pieces a body
/// can wear (3167, 3168). A weapon's armor piercing ignores that much of its target's armor (3170, 3171), and the
/// Armory shows a weapon's effective and max range as two rows (3172). The armor piercing technologies add to kinetic
/// ground weapons as to kinetic ship weapons (3174).
/// </summary>
[TestClass]
public class GroundArmorTests : StarDriveTest
{
    const string Gun = "TEST_ArmorGun";
    const string Piercer = "TEST_ArmorPiercer";
    const string Kinetic = "TEST_KineticPiercer";
    readonly Planet Homeworld;

    public GroundArmorTests()
    {
        CreateUniverseAndPlayerEmpire();
        UState.Paused = false;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
        Player.UnlockEmpireTroop("Space Marine");
        Player.UnlockEmpireTroop("Spider Tank");
    }

    [TestCleanup]
    public void RemoveTestContent()
    {
        ResourceManager.RemoveGroundWeaponForTesting(Gun);
        ResourceManager.RemoveGroundWeaponForTesting(Piercer);
        ResourceManager.RemoveGroundWeaponForTesting(Kinetic);
        foreach (TroopDesign design in ResourceManager.TroopDesigns.Where(d => d.Name.StartsWith("TEST_")).ToArray())
            ResourceManager.RemoveTroopDesignForTesting(design.Name);
    }

    static TroopDesign Marines(string armor, string weapon = "Basic Rifle", string body = "Space Marine")
        => TroopDesign.Parse("x", $"Version=4\nName=TEST_Armored\nTroop={body}\nWeapons={weapon}\nArmor={armor}\n");

    static GroundGear Piece(string uid) => ResourceManager.GetGroundGearOrNull(uid);

    [TestMethod]
    public void EveryVanillaArmorPieceLoadsWithItsClassArmorSpeedAndCost()
    {
        var expected = new (string uid, GroundMount mount, float armor, float speed, float cost)[]
        {
            ("Flak Vest", GroundMount.Infantry, 0.3f, -0.25f, 1f), ("Ceramic Vest", GroundMount.Infantry, 0.6f, -0.25f, 2f),
            ("Heavy Plate", GroundMount.Infantry, 0.6f, -0.75f, 1.5f), ("Composite Vest", GroundMount.Infantry, 0.9f, -0.25f, 3.5f),
            ("Crystal Weave", GroundMount.Infantry, 1.2f, -0.25f, 5f),
            ("Vehicle Plating", GroundMount.Vehicle, 0.5f, -0.5f, 4f), ("Ceramic Hull Plates", GroundMount.Vehicle, 1f, -0.5f, 8f),
            ("Composite Hull Plates", GroundMount.Vehicle, 1.5f, -0.5f, 12f), ("Heavy Reactive Plates", GroundMount.Vehicle, 1f, -0.5f, 6f),
            ("Crystal Hull Plates", GroundMount.Vehicle, 2f, -0.5f, 18f),
        };
        AssertEqual(expected.Length, ResourceManager.AllGroundGear.Count(p => p.Slot == GearSlot.Armor), "ten armor pieces");
        Assert.IsNull(Piece("Powered Armor"), "Powered Armor is gone (3207)");
        foreach ((string uid, GroundMount mount, float armor, float speed, float cost) in expected)
        {
            GroundGear piece = Piece(uid);
            Assert.IsNotNull(piece, $"{uid} loads (3167)");
            Assert.AreEqual(GearSlot.Armor, piece.Slot, uid);
            Assert.AreEqual(mount, piece.GroundMount, uid);
            AssertEqual(0.001f, armor, piece.Armor, uid);
            AssertEqual(0.001f, speed, piece.GroundSpeed, $"{uid}'s speed (3231, 3243)");
            AssertEqual(0.001f, cost, piece.GroundCost, uid);
            Assert.IsTrue(Localizer.Contains(piece.NameIndex), $"{uid} has its name in the text file");
            Assert.AreEqual(Localizer.Token(piece.NameIndex), piece.DisplayName, uid);
        }
    }

    [TestMethod]
    public void TheResearchPopupMarksEachGroundUnlockAsForInfantryOrVehicles()
    {
        Array<UnlockItem> steel = UnlockItem.CreateUnlocksList(ResourceManager.Tech("ArmorTheory"), Player);
        Assert.AreEqual(" (Infantry)", ResearchPopup.CommentOf(steel.First(u => u.groundGear?.UID == "Flak Vest"), Player),
                        "after its name, as a ship module has its size (3210)");
        Assert.AreEqual(" (Vehicles)", ResearchPopup.CommentOf(steel.First(u => u.groundGear?.UID == "Vehicle Plating"), Player),
                        "Armor Theory, the steel armor technology, unlocks the vehicles' Vehicle Plating too (3209)");
        Assert.AreEqual(" (1x1)", ResearchPopup.CommentOf(steel.First(u => u.module?.UID == "SteelArmorSmall"), Player),
                        "a module keeps its size");

        Array<UnlockItem> tanks = UnlockItem.CreateUnlocksList(ResourceManager.Tech("Armor"), Player);
        Assert.AreEqual(" (Vehicles)", ResearchPopup.CommentOf(tanks.First(u => u.groundWeapon?.UID == "Spider Tank Cannon"), Player),
                        "a vehicle weapon");
        Assert.IsFalse(tanks.Any(u => u.Type == UnlockType.GroundGear), "and the Armor technology that brings the Spider Tank no armor piece");
        UnlockItem beam = UnlockItem.CreateUnlocksList(ResourceManager.Tech("Fusion Beam"), Player)
                                    .First(u => u.groundWeapon?.UID == "Fusion Beam Rifle");
        Assert.AreEqual(" (Infantry)", ResearchPopup.CommentOf(beam, Player), "an infantry weapon");
    }

    [TestMethod]
    public void EveryVanillaArmorPieceHasItsOwnPictureAtTwoByTwoTiles()
    {
        var expected = new (string uid, string picture)[]
        {
            ("Flak Vest", "GroundGear/FlakVest"), ("Ceramic Vest", "GroundGear/CeramicVest"), ("Heavy Plate", "GroundGear/HeavyPlate"),
            ("Composite Vest", "GroundGear/CompositeVest"), ("Crystal Weave", "GroundGear/CrystalWeave"),
            ("Vehicle Plating", "GroundGear/VehiclePlating"), ("Ceramic Hull Plates", "GroundGear/CeramicHullPlates"),
            ("Heavy Reactive Plates", "GroundGear/HeavyReactivePlates"), ("Composite Hull Plates", "GroundGear/CompositeHullPlates"),
            ("Crystal Hull Plates", "GroundGear/CrystalHullPlates"),
        };
        foreach ((string uid, string picture) in expected)
        {
            GroundGear piece = Piece(uid);
            Assert.AreEqual(picture, piece.Picture, $"{uid} has its picture (3205, 3267)");
            var texture = ArmoryScreen.PictureOf(piece);
            Assert.IsTrue(texture != null && texture.Width == 96 && texture.Height == 96, $"{uid}'s is 2x2 tiles, 96 x 96");
        }
    }

    [TestMethod]
    public void APieceNamingNoSlotOrClassIsLeftOutAndBadNumbersAreMadeValid()
    {
        try
        {
            Assert.IsFalse(ResourceManager.AddLoadedGroundGear(new GroundGear { UID = "TEST_NoSlot", GroundMount = GroundMount.Infantry }),
                           "a piece naming no slot is left out (3165)");
            Assert.IsFalse(ResourceManager.AddLoadedGroundGear(new GroundGear { UID = "TEST_NoClass", Slot = GearSlot.Armor }),
                           "and one naming no class");
            Assert.IsFalse(ResourceManager.AddLoadedGroundGear(new GroundGear { UID = "TEST_Creature", Slot = GearSlot.Armor, GroundMount = GroundMount.Creature }),
                           "creatures wear no pieces");
            Assert.IsNull(Piece("TEST_NoSlot") ?? Piece("TEST_NoClass") ?? Piece("TEST_Creature"));

            var odd = new GroundGear
            {
                UID = "TEST_Odd", Slot = GearSlot.Armor, GroundMount = GroundMount.Infantry, Armor = -1f, GroundSpeed = -5000f,
                GroundCost = float.NaN, Picture = "NewUI/TEST_no_such_picture",
            };
            Assert.IsTrue(ResourceManager.AddLoadedGroundGear(odd), "bad numbers never leave a piece out");
            AssertEqual(0f, odd.Armor, "armor below 0 becomes 0");
            AssertEqual(-ResourceManager.MostGroundSpeed, odd.GroundSpeed, "a speed past the most a piece can give is cut to it");
            AssertEqual(0f, odd.GroundCost, "a cost that is not a number becomes 0");
            Assert.IsNull(odd.Picture, "a picture that does not exist is dropped, so its box stays empty");
        }
        finally
        {
            ResourceManager.RemoveGroundGearForTesting("TEST_Odd");
        }
    }

    [TestMethod]
    public void TechsUnlockThePiecesTheResearchScreenShowsThemAndAFederationAndASaveKeepThem()
    {
        Assert.IsFalse(Player.IsGroundGearUnlocked("Ceramic Vest"), "setup: not yet");
        Player.UnlockTech("CeramicArmor", TechUnlockType.Normal);
        Assert.IsTrue(Player.IsGroundGearUnlocked("Ceramic Vest") && Player.IsGroundGearUnlocked("Ceramic Hull Plates"),
                      "Ceramic Armor unlocks both its pieces");

        UnlockItem shown = UnlockItem.CreateUnlocksList(ResourceManager.Tech("CeramicArmor"), Player)
                                     .FirstOrDefault(u => u.Type == UnlockType.GroundGear && u.groundGear?.UID == "Ceramic Vest");
        Assert.IsNotNull(shown, "the research screen lists the piece among the tech's unlocks");
        Assert.AreEqual(Piece("Ceramic Vest").DisplayName, shown.Title);
        Assert.AreEqual(string.Format(Localizer.Token(GameText.GroundArmorStats), "0.6") + " "
                        + string.Format(Localizer.Token(GameText.GroundGearSlows), "0.25"), shown.Description,
                        "with the armor it adds and how much it slows");
        Array<UnlockItem> plasteel = UnlockItem.CreateUnlocksList(ResourceManager.Tech("Advanced Materials"), Player);
        UnlockItem heavy = plasteel.First(u => u.groundGear?.UID == "Heavy Plate");
        Assert.AreEqual(string.Format(Localizer.Token(GameText.GroundArmorStats), "0.6") + " " + string.Format(Localizer.Token(GameText.GroundGearSlows), "0.75"),
                        heavy.Description, "and how much a heavy one slows");
        Assert.IsTrue(plasteel.Any(u => u.groundGear?.UID == "Heavy Reactive Plates"),
                      "Advanced Materials unlocks both heavy pieces (3208)");
        Assert.IsFalse(UnlockItem.CreateUnlocksList(ResourceManager.Tech("Reactive Armor"), Player).Any(u => u.Type == UnlockType.GroundGear),
                       "and Reactive Armor none");

        Player.UnlockEmpireGroundGear("Composite Vest");
        AddHomeWorldToEmpire(new Vector2(-400_000), Enemy);
        SavedGame save = Universe.Save("UnitTest.GroundArmor", throwOnError: true);
        UniverseScreen loaded = LoadSave(save.SaveFile);
        Assert.IsTrue(loaded.UState.Player.IsGroundGearUnlocked("Ceramic Vest"), "the unlocked pieces come back");
        Assert.IsTrue(loaded.UState.Player.IsGroundGearUnlocked("Composite Vest"), "one gained without its tech, as from a federation, too");
        Assert.IsFalse(loaded.UState.Player.IsGroundGearUnlocked("Crystal Weave"), "and only those");

        Enemy.UnlockEmpireGroundGear("Crystal Weave");
        Player.AbsorbEmpire(Enemy);
        Assert.IsTrue(Player.IsGroundGearUnlocked("Crystal Weave"), "a federation gets its members' pieces");
    }

    [TestMethod]
    public void ADesignWearsArmorOfItsBodysClassInTheArmorSlotAndPaysForEachUnitCarryingIt()
    {
        Assert.IsTrue(ResourceManager.IsValidTroopDesign(Marines("Flak Vest"), "x"), "infantry wear infantry armor");
        Assert.IsFalse(ResourceManager.IsValidTroopDesign(Marines("Vehicle Plating"), "x"), "not a vehicle's");
        Assert.IsFalse(ResourceManager.IsValidTroopDesign(Marines("TEST_NoSuchPiece"), "x"), "nor a piece that does not exist");
        Assert.IsFalse(ResourceManager.IsValidTroopDesign(
            TroopDesign.Parse("x", "Version=4\nName=TEST_Armored\nTroop=Space Marine\nWeapons=Basic Rifle\nGear=Flak Vest\n"), "x"),
            "and armor never goes in the gear slot");
        Assert.IsTrue(ResourceManager.IsValidTroopDesign(Marines("Vehicle Plating", "Spider Tank Cannon", "Spider Tank"), "x"),
                      "vehicles wear vehicle armor");
        StringAssert.EndsWith(Marines("Flak Vest; -").LoadoutSummary(5, vehicles: false), "; " + Piece("Flak Vest").DisplayName,
                              "the build list's loadout line names the armor its teams wear");

        TroopDesign plain = Marines("-");
        TroopDesign vests = Marines("Flak Vest; -");
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out Troop marine), "setup: the Space Marine");
        float perVest = Piece("Flak Vest").GroundCost * marine.SoldierShare;
        AssertEqual(0.001f, ResourceManager.TroopDesignCost(plain) + perVest * 4, ResourceManager.TroopDesignCost(vests),
                    "team 1's four soldiers pay for their vests, at their share (3042 A)");
        Assert.IsTrue(ResourceManager.TryCreateTroop(vests, Player, out Troop squad), "setup: the squad");
        AssertEqual(0.001f, ResourceManager.TroopDesignCost(vests), squad.BaseCost, "a squad costs what its design does");

        TroopDesign crystal = Marines("Crystal Weave");
        Assert.IsFalse(Player.CanBuildTroopDesign(crystal), "a piece not yet unlocked keeps the design from being built");
        Player.UnlockEmpireGroundGear("Crystal Weave");
        Assert.IsTrue(Player.CanBuildTroopDesign(crystal), "until the empire has it");
    }

    [TestMethod]
    public void ArmorTakesOffEveryHitHeavyArmorSlowsItsTeamAndTheSquadsStrengthCountsItsAverageArmor()
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = Gun, Name = Gun, DamageAmount = 2f, HitChance = 100f, FireDelay = 100f, GroundEffectiveRange = 5f,
            GroundMaxRange = 10f, GroundMount = GroundMount.Infantry,
        });
        PlanetGridSquare tile = Homeworld.TilesList.First(t => t.NothingOnTile);
        Assert.IsTrue(ResourceManager.TryCreateTroop(Marines("-"), Player, out Troop defenders));
        Assert.IsTrue(ResourceManager.TryCreateTroop(Marines("-"), Enemy, out Troop attackers));
        Homeworld.AddTroop(defenders, tile);
        Homeworld.AddTroop(attackers, tile);
        for (int i = 0; i < defenders.Units.Count; ++i)
        {
            TroopUnit d = defenders.Units[i];
            TroopUnit a = attackers.Units[i];
            d.Weapon = null;
            d.HP = 100f;
            d.Armor = i == 0 ? "Ceramic Vest" : null;
            d.X = 5f;
            d.Y = a.Y = 6f * i;
            a.Weapon = Gun;
            a.Cooldown = 0f;
            a.Target = d;
            a.X = 0f;
        }
        TileFight.Update(tile, Homeworld, 0.02f);
        AssertEqual(0.001f, 100f - (2f - 0.6f), defenders.Units[0].HP, "a hit loses the wearer's armor (3163)");
        AssertEqual(0.001f, 98f, defenders.Units[1].HP, "an unarmored soldier takes it all");

        attackers.Units[0].Armor = "Heavy Plate";
        AssertEqual(0.001f, attackers.UnitSpeed - 0.75f, attackers.SpeedOf(attackers.Units[0]), "Heavy Plate takes 0.75 off its wearer's speed (3243)");
        AssertEqual(attackers.UnitSpeed, attackers.SpeedOf(attackers.Units[1]), "the others keep their speed");
        AssertEqual(0.001f, attackers.UnitSpeed - 0.75f, attackers.SlowestSpeed, "the squad shows its slowest");
        attackers.Units[0].X = attackers.Units[1].X = 0f;
        defenders.Units[0].X = defenders.Units[1].X = 100f;
        attackers.Units[0].Cooldown = attackers.Units[1].Cooldown = 100f;
        TileFight.Update(tile, Homeworld, 0.5f);
        AssertEqual(0.01f, attackers.Units[1].X * (attackers.UnitSpeed - 0.75f) / attackers.UnitSpeed, attackers.Units[0].X,
                    "the slowed soldier covers 0.75 less ground a second");
        Assert.IsTrue(attackers.Units[1].X > 0f, "setup: they walk toward their targets");

        Assert.IsTrue(ResourceManager.TryCreateTroop(Marines("-"), Player, out Troop rated), "setup: a squad to rate");
        float bare = rated.StrengthFor(Player);
        Assert.IsTrue(bare > 0f, "setup: it rates above 0");
        for (int i = 0; i < rated.Units.Count; i += 2)
            rated.Units[i].Armor = "Ceramic Vest";
        AssertEqual(0.001f, 0.3f, rated.AverageArmor(livingOnly: false), "half the soldiers in vests: half the vest's armor on average");
        foreach (TroopUnit unit in rated.Units)
            unit.Armor = "Ceramic Vest";
        AssertEqual(0.001f, 0.6f, rated.AverageArmor(livingOnly: false), "all of them: the vest's");
        Assert.IsTrue(rated.StrengthFor(Player) > bare * 1.15f, "and its strength counts it");
    }

    [TestMethod]
    public void TheAIsAutomaticDesignWearsTheStrongestArmorATieGoingToTheFasterPiece()
    {
        Enemy.UnlockEmpireTroop("Space Marine");
        Enemy.UnlockEmpireTroop("Spider Tank");
        Enemy.UnlockEmpireGroundGear("Flak Vest");
        Enemy.UnlockEmpireGroundGear("Heavy Plate");
        Enemy.UnlockEmpireGroundGear("Vehicle Plating");
        Assert.AreEqual("Heavy Plate", Enemy.AutomaticTroopDesign("Space Marine").ArmorOf(0),
                        "Heavy Plate adds more armor, and slowing no longer keeps the AI from wearing it (3244)");
        Enemy.UnlockEmpireGroundGear("Ceramic Vest");
        Assert.AreEqual("Ceramic Vest", Enemy.AutomaticTroopDesign("Space Marine").ArmorOf(0),
                        "the Ceramic Vest adds as much and slows less, so it wins the tie");
        Assert.AreEqual("Vehicle Plating", Enemy.AutomaticTroopDesign("Spider Tank").ArmorOf(0), "vehicles wear vehicle armor");

        Enemy.UnlockEmpireGroundGear("Composite Vest");
        Assert.AreEqual("Composite Vest", Enemy.AutomaticTroopDesign("Space Marine").ArmorOf(3), "a stronger one, on every team, at once");
    }

    [TestMethod]
    public void TheArmorTabListsThePiecesTheBodyCanWearAndTheyArePutOnATeamAsWeaponsAre()
    {
        Player.UnlockEmpireGroundGear("Flak Vest");
        Player.UnlockEmpireGroundGear("Ceramic Vest");
        Player.UnlockEmpireGroundGear("Vehicle Plating");
        bool paused = UState.Paused;
        var screen = new ArmoryScreen(Universe, null);
        try
        {
            screen.LoadContent();
            Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out Troop marine), "setup: the Space Marine");
            Assert.IsTrue(screen.Editor.NewDesign(marine), "setup: a marine design");
            screen.OnDesignChanged();
            screen.SelectGearTabForTesting(1);
            var list = screen.GearListForTesting;
            string[] listed = screen.ListedGearForTesting.Select(e => e.UID).ToArray();
            CollectionAssert.AreEquivalent(new[] { "Flak Vest", "Ceramic Vest" }, listed,
                                           "the unlocked infantry armor, not the vehicles' nor locked pieces");

            ArmoryItem vest = screen.ListedGearForTesting.First(e => e.UID == "Ceramic Vest");
            list.OnItemClicked(vest);
            Press(screen.SlotRectForTesting(2, LoadoutKind.Armor).Center, screen);
            Assert.AreEqual("Ceramic Vest", screen.Editor.ItemOf(LoadoutKind.Armor, 2), "a click on a team's armor slot puts it on");
            Press(screen.SlotRectForTesting(3, LoadoutKind.Weapons).Center, screen);
            Assert.AreNotEqual("Ceramic Vest", screen.Editor.ItemOf(LoadoutKind.Weapons, 3), "never in a weapon slot");
            list.OnItemDoubleClicked(screen.ListedGearForTesting.First(e => e.UID == "Flak Vest"));
            Assert.IsTrue(Enumerable.Range(0, screen.Editor.Figures).All(f => screen.Editor.ItemOf(LoadoutKind.Armor, f) == "Flak Vest"),
                          "a double-click gives every team one");
            Assert.IsTrue(screen.Editor.Cost > ResourceManager.TroopDesignCost(ResourceManager.PremadeTroopDesign("Space Marine")) * Player.TroopCostModifier,
                          "and the squad costs more for it");
        }
        finally
        {
            screen.Dispose();
            UState.Paused = paused;
        }
    }

    static WeaponTemplate AddPiercer(float damage, float armorPiercing, bool kinetic = false)
    {
        string uid = kinetic ? Kinetic : Piercer;
        ResourceManager.RemoveGroundWeaponForTesting(uid);
        var w = new WeaponTemplate
        {
            UID = uid, Name = uid, DamageAmount = damage, HitChance = 100f, FireDelay = 100f, GroundEffectiveRange = 500f,
            GroundMaxRange = 500f, GroundArmorPiercing = armorPiercing, GroundMount = GroundMount.Vehicle, Tag_Kinetic = kinetic,
        };
        ResourceManager.AddGroundWeaponForTesting(w);
        return w;
    }

    [TestMethod]
    public void TheRailMagrailAndHypervelocityRiflesAndThePlasmaThrowerPierceOnePointOfArmorAndNoOtherVanillaWeaponDoes()
    {
        var piercing = new[] { "Rail Rifle", "Magrail Rifle", "Hypervelocity Rifle", "Plasma Thrower" };
        foreach (string file in Directory.GetFiles("Content/GroundWeapons", "*.xml"))
        {
            string uid = Path.GetFileNameWithoutExtension(file);
            IWeaponTemplate w = ResourceManager.GetGroundWeaponOrNull(uid);
            Assert.IsNotNull(w, $"setup: {uid} loads");
            AssertEqual(0.001f, piercing.Contains(uid) ? 1f : 0f, w.GroundArmorPiercing, uid + " (3171)");
        }
    }

    [TestMethod]
    public void ArmorPiercingIgnoresThatMuchOfASoldiersOrABuildingsArmorAndNeverAddsDamage()
    {
        AddPiercer(damage: 2f, armorPiercing: 1f);
        PlanetGridSquare tile = Homeworld.TilesList.First(t => t.NothingOnTile);
        Assert.IsTrue(ResourceManager.TryCreateTroop(Marines("-"), Player, out Troop defenders));
        Assert.IsTrue(ResourceManager.TryCreateTroop(Marines("-"), Enemy, out Troop attackers));
        Homeworld.AddTroop(defenders, tile);
        Homeworld.AddTroop(attackers, tile);
        string[] worn = { "Crystal Weave", "Flak Vest", null };
        for (int i = 0; i < defenders.Units.Count; ++i)
        {
            TroopUnit d = defenders.Units[i];
            TroopUnit a = attackers.Units[i];
            d.Weapon = null;
            d.HP = 100f;
            d.Armor = worn[i % worn.Length];
            d.X = 5f;
            d.Y = a.Y = 6f * i;
            a.Weapon = Piercer;
            a.Cooldown = 0f;
            a.Target = d;
            a.X = 0f;
        }
        TileFight.Update(tile, Homeworld, 0.02f);
        AssertEqual(0.001f, 100f - (2f - (1.2f - 1f)), defenders.Units[0].HP, "armor piercing 1 ignores a point of the Crystal Weave's 1.2 (3170)");
        AssertEqual(0.001f, 98f, defenders.Units[1].HP, "and adds nothing against a Flak Vest's 0.3");
        AssertEqual(0.001f, 98f, defenders.Units[2].HP, "nor against no armor");

        AddPiercer(damage: 10.25f, armorPiercing: 0.5f);
        PlanetGridSquare buildingTile = Homeworld.TilesList.First(t => t.CombatBuildingOnTile && t.NoTroopsOnTile);
        Building b = buildingTile.Building;
        AssertEqual(0.001f, 0.75f, b.ActualGroundArmor, "setup: a combat building's armor");
        Assert.IsTrue(ResourceManager.TryCreateTroop(Marines("-"), Enemy, out Troop raiders));
        Homeworld.AddTroop(raiders, buildingTile);
        foreach (TroopUnit unit in raiders.Units)
        {
            unit.Weapon = null;
            unit.HP = 1000f;
        }
        raiders.Units[0].Weapon = Piercer;
        raiders.Units[0].Cooldown = 0f;
        raiders.UnitCount = raiders.Units.Count;
        for (int slot = 0; slot < b.GroundSlots; ++slot)
            b.GroundSlotCooldowns[slot] = 1000f;
        int strength = b.Strength;
        TileFight.Update(buildingTile, Homeworld, 0.02f);
        AssertEqual(strength - 1, b.Strength, "10.25 less 0.25 of the building's 0.75 armor is 10 HP, a point of Strength");
    }

    [TestMethod]
    public void TheArmorPiercingTechnologiesAddToKineticGroundWeaponsOnly()
    {
        AddPiercer(damage: 2f, armorPiercing: 0f);
        AddPiercer(damage: 2f, armorPiercing: 0f, kinetic: true);
        Enemy.UnlockTech("Armor Piercing", TechUnlockType.Normal);
        AssertEqual(1, Enemy.data.ArmorPiercingBonus, "setup: Armor Piercing gives 1");
        PlanetGridSquare tile = Homeworld.TilesList.First(t => t.NothingOnTile);
        Assert.IsTrue(ResourceManager.TryCreateTroop(Marines("-"), Player, out Troop defenders));
        Assert.IsTrue(ResourceManager.TryCreateTroop(Marines("-"), Enemy, out Troop attackers));
        Homeworld.AddTroop(defenders, tile);
        Homeworld.AddTroop(attackers, tile);
        for (int i = 0; i < defenders.Units.Count; ++i)
        {
            TroopUnit d = defenders.Units[i];
            TroopUnit a = attackers.Units[i];
            d.Weapon = null;
            d.HP = 100f;
            d.Armor = "Ceramic Vest";
            d.X = 5f;
            d.Y = a.Y = 6f * i;
            a.Weapon = i % 2 == 0 ? Kinetic : Piercer;
            a.Cooldown = 0f;
            a.Target = d;
            a.X = 0f;
        }
        TileFight.Update(tile, Homeworld, 0.02f);
        AssertEqual(0.001f, 98f, defenders.Units[0].HP, "a kinetic weapon ignores the technology's point of the vest's 0.6 (3174)");
        AssertEqual(0.001f, 100f - (2f - 0.6f), defenders.Units[1].HP, "another does not");

        IWeaponTemplate kinetic = ResourceManager.GetGroundWeaponOrNull(Kinetic);
        float before = Player.BuildingPickDamagePerSecond(kinetic, 1.5f);
        Player.UnlockTech("Armor Phasing", TechUnlockType.Normal);
        AssertEqual(2, Player.data.ArmorPiercingBonus, "setup: Armor Phasing gives 2");
        Assert.IsTrue(Player.BuildingPickDamagePerSecond(kinetic, 1.5f) > before * 3.9f, "the AI's building pick counts it: 2 of 2 through 1.5 armor, not 0.5");
    }

    [TestMethod]
    public void TheAIsBuildingWeaponPickCountsArmorPiercingAgainstTheEnemysVehicles()
    {
        IWeaponTemplate plain = AddPiercer(damage: 2f, armorPiercing: 0f);
        AssertEqual(0.001f, Player.BuildingPickDamagePerSecond(plain) * 0.5f / 2f, Player.BuildingPickDamagePerSecond(plain, 1.5f),
                    "setup: 1.5 armor leaves 0.5 of 2");
        IWeaponTemplate piercing = AddPiercer(damage: 2f, armorPiercing: 1f);
        AssertEqual(0.001f, Player.BuildingPickDamagePerSecond(piercing) * 1.5f / 2f, Player.BuildingPickDamagePerSecond(piercing, 1.5f),
                    "armor piercing 1 leaves 1.5 (3170)");
        AssertEqual(0.001f, Player.BuildingPickDamagePerSecond(piercing), Player.BuildingPickDamagePerSecond(piercing, 0.75f),
                    "and against less armor it gets it all through, no more");
    }

    [TestMethod]
    public void TheActiveItemShowsAWeaponsEffectiveAndMaxRangeAsTwoRowsAndItsArmorPiercing()
    {
        bool paused = UState.Paused;
        var screen = new ArmoryScreen(Universe, null);
        try
        {
            screen.LoadContent();
            Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out Troop marine), "setup: the Space Marine");
            Assert.IsTrue(screen.Editor.NewDesign(marine), "setup: a marine design");
            IWeaponTemplate rail = ResourceManager.GetGroundWeaponOrNull("Rail Rifle");
            var rows = new Map<GameText, string>();
            var colors = new Map<GameText, Color>();
            screen.WeaponStatRows(rail, (label, value, color) => { rows.Add(label, value); colors.Add(label, color); });
            Assert.AreEqual(rail.GroundEffectiveRange.String(), rows[GameText.ItemEffectiveRange], "the effective range has its own row (3172)");
            Assert.AreEqual(rail.GroundMaxRange.String(), rows[GameText.ItemMaxRange], "and so has the max range");
            Assert.IsTrue(rail.GroundMaxRange > rail.GroundEffectiveRange, "setup: two different numbers");
            Assert.IsFalse(rows.ContainsKey(GameText.Range), "no row gives both in one");
            Assert.AreEqual("1", rows[GameText.ItemArmorPiercing], "the armor piercing is shown (3170)");
            Assert.AreEqual(Color.White, colors[GameText.ItemArmorPiercing], "in white while no technology raises it");
            Player.UnlockTech("Armor Phasing", TechUnlockType.Normal);
            screen.WeaponStatRows(rail, (label, value, color) => { rows[label] = value; colors[label] = color; });
            Assert.AreEqual("3", rows[GameText.ItemArmorPiercing], "with the empire's armor piercing technologies, the Rail Rifle being kinetic (3174)");
            Assert.AreEqual(Color.Gold, colors[GameText.ItemArmorPiercing], "in gold, as the ship designer marks a stat a bonus raised");
        }
        finally
        {
            screen.Dispose();
            UState.Paused = paused;
        }
    }

    void Update() => Universe.Input.Update(new UpdateTimes(1 / 60f, 0f));

    void Press(Vector2 at, ArmoryScreen screen)
    {
        try
        {
            MockInput.MousePos = at;
            Update();
            MockInput.LeftMouse = SDGraphics.Input.ButtonState.Pressed;
            Update();
            screen.HandleInput(Universe.Input);
        }
        finally
        {
            MockInput.LeftMouse = SDGraphics.Input.ButtonState.Released;
            Update();
            screen.HandleInput(Universe.Input);
        }
    }
}
