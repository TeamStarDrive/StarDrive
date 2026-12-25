using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.GameScreens.Armory;
using Ship_Game.GameScreens.LoadGame;
using Color = Microsoft.Xna.Framework.Color;
using Vector2 = SDGraphics.Vector2;
using static UnitTests.Troops.FieldSetup;

namespace UnitTests.Troops;

/// <summary>
/// Armor pieces are GroundGear files, one per piece, each naming the Armor group and its class (3165): an armor piece adds to its
/// wearer's armor, taken off every hit as the body's is, and the heavier pieces slow their wearer (3163). Techs unlock
/// them with a GroundGearUnlocked list and the research screen shows them; designs wear them per team at their cost per
/// unit carrying them; a squad's strength counts its average armor, and each team moves at its own speed. The AI's
/// automatic design wears the strongest armor that does not slow, and the Armory's Gear tab lists the pieces a body
/// can wear (3167, 3168), armor among them; a team wears one armor piece, in any equipment slot. A weapon whose armor piercing level is above its target's AP resist, its body's and its
/// pieces' added up, ignores the target's whole armor, and otherwise the whole armor comes off, a hit no stronger than
/// it deflected (3438, 3465). The Armory shows a weapon's effective and max range as two rows (3172). The armor
/// piercing technologies add to kinetic ground weapons as to kinetic ship weapons (3174).
/// </summary>
[TestClass]
public class GroundArmorTests : StarDriveTest
{
    const string Gun = "TEST_ArmorGun";
    const string Piercer = "TEST_ArmorPiercer";
    const string Kinetic = "TEST_KineticPiercer";
    const string Vest = "TEST_Vest";
    const string Thick = "TEST_ThickVest";
    const string Heavy = "TEST_HeavyVest";
    const string Plate = "TEST_Plate";
    const string ResistPlate = "TEST_ResistPlate";
    const string ResistPack = "TEST_ResistPack";
    static readonly string[] TestPieces = { Vest, Thick, Heavy, Plate, ResistPlate, ResistPack, "TEST_Quick", "TEST_Slow", "TEST_Light", "TEST_Strong", "TEST_VehiclePlate" };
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
        foreach (string uid in TestPieces)
            ResourceManager.RemoveGroundGearForTesting(uid);
        foreach (TroopDesign design in ResourceManager.TroopDesigns.Where(d => d.Name.StartsWith("TEST_")).ToArray())
            ResourceManager.RemoveTroopDesignForTesting(design.Name);
    }

    static TroopDesign Marines(string armor, string weapon = "Basic Rifle", string body = "Space Marine")
        => TroopDesign.Parse("x", $"Version=4\nName=TEST_Armored\nTroop={body}\nWeapons={weapon}\nGear={armor}\n");

    static GroundGear Piece(string uid) => ResourceManager.GetGroundGearOrNull(uid);

    static GroundGear AddPiece(string uid, int armor, int resist = 0, float speed = 0f, string group = GroundGear.ArmorGroup,
                               GroundMount mount = GroundMount.Infantry)
    {
        var piece = new GroundGear { UID = uid, Group = group, GroundMount = mount, Armor = armor, APResist = resist, GroundSpeed = speed };
        ResourceManager.AddGroundGearForTesting(piece);
        return piece;
    }

    [TestMethod]
    public void EveryVanillaArmorPieceLoadsWithItsGroupClassAndName()
    {
        var expected = new (string uid, GroundMount mount)[]
        {
            ("Flak Vest", GroundMount.Infantry), ("Ceramic Vest", GroundMount.Infantry), ("Heavy Plate", GroundMount.Infantry),
            ("Composite Vest", GroundMount.Infantry), ("Crystal Weave", GroundMount.Infantry),
            ("Vehicle Plating", GroundMount.Vehicle), ("Ceramic Hull Plates", GroundMount.Vehicle), ("Composite Hull Plates", GroundMount.Vehicle),
            ("Heavy Reactive Plates", GroundMount.Vehicle), ("Crystal Hull Plates", GroundMount.Vehicle),
        };
        AssertEqual(expected.Length, ResourceManager.AllGroundGear.Count(p => p.Group == GroundGear.ArmorGroup), "ten armor pieces");
        Assert.IsNull(Piece("Powered Armor"), "Powered Armor is gone (3207)");
        foreach ((string uid, GroundMount mount) in expected)
        {
            GroundGear piece = Piece(uid);
            Assert.IsNotNull(piece, $"{uid} loads (3167)");
            Assert.AreEqual(GroundGear.ArmorGroup, piece.Group, uid);
            Assert.AreEqual(mount, piece.GroundMount, uid);
            Assert.IsTrue(piece.Armor > 0, $"{uid} adds armor");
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
        Assert.AreEqual(" (Vehicles)", ResearchPopup.CommentOf(tanks.First(u => u.groundWeapon?.UID == "Autocannon"), Player),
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
            Assert.AreEqual(picture, piece.Picture, $"{uid} has its picture (3267, 3268)");
            var texture = ArmoryScreen.PictureOf(piece);
            Assert.IsTrue(texture != null && texture.Width == 96 && texture.Height == 96, $"{uid}'s is 2x2 tiles, 96 x 96");
        }
    }

    [TestMethod]
    public void APieceNamingNoClassIsLeftOutAndBadNumbersAreMadeValid()
    {
        try
        {
            Assert.IsTrue(ResourceManager.AddLoadedGroundGear(new GroundGear { UID = "TEST_NoGroup", GroundMount = GroundMount.Infantry }),
                          "a piece naming no group loads, sharing a group with no other piece");
            Assert.IsFalse(Piece("TEST_NoGroup").SameGroup(new GroundGear { UID = "TEST_AlsoNoGroup", GroundMount = GroundMount.Infantry }),
                           "two pieces naming no group can be worn together");
            Assert.IsFalse(ResourceManager.AddLoadedGroundGear(new GroundGear { UID = "TEST_NoClass", Group = GroundGear.ArmorGroup }),
                           "a piece naming no class is left out (3165)");
            Assert.IsFalse(ResourceManager.AddLoadedGroundGear(new GroundGear { UID = "TEST_BadLetter", Group = GroundGear.ArmorGroup, GroundMountLetters = "C" }),
                           "nor one mounting on a letter that is no kind of body (3485)");
            Assert.IsNull(Piece("TEST_NoClass") ?? Piece("TEST_BadLetter"));

            var odd = new GroundGear
            {
                UID = "TEST_Odd", Group = GroundGear.ArmorGroup, GroundMount = GroundMount.Infantry, Armor = -1, APResist = -1, GroundSpeed = -5000f,
                GroundCost = float.NaN, Picture = "NewUI/TEST_no_such_picture",
            };
            Assert.IsTrue(ResourceManager.AddLoadedGroundGear(odd), "bad numbers never leave a piece out");
            Assert.AreEqual(0, odd.Armor, "armor below 0 becomes 0");
            Assert.AreEqual(0, odd.APResist, "and so does AP resist");
            AssertEqual(-ResourceManager.MostGroundSpeed, odd.GroundSpeed, "a speed past the most a piece can give is cut to it");
            AssertEqual(0f, odd.GroundCost, "a cost that is not a number becomes 0");
            Assert.IsNull(odd.Picture, "a picture that does not exist is dropped, so its box stays empty");
        }
        finally
        {
            ResourceManager.RemoveGroundGearForTesting("TEST_NoGroup");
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
        Assert.AreEqual(UnlockItem.GroundGearStats(Piece("Ceramic Vest")), shown.Description, "with the piece's stats");
        GroundGear sample = AddPiece(Heavy, armor: 3, resist: 2, speed: -0.75f);
        Assert.AreEqual(string.Format(Localizer.Token(GameText.GroundArmorStats), 3) + " " + string.Format(Localizer.Token(GameText.GroundResistStats), 2)
                        + " " + string.Format(Localizer.Token(GameText.GroundGearSlows), "0.75"), UnlockItem.GroundGearStats(sample),
                        "the armor it adds, its AP resist (3447) and how much it slows");
        Assert.AreEqual(string.Format(Localizer.Token(GameText.GroundArmorStats), 3), UnlockItem.GroundGearStats(AddPiece(Vest, armor: 3)),
                        "no AP resist sentence for a piece with none");
        Array<UnlockItem> plasteel = UnlockItem.CreateUnlocksList(ResourceManager.Tech("Advanced Materials"), Player);
        UnlockItem heavy = plasteel.First(u => u.groundGear?.UID == "Heavy Plate");
        Assert.AreEqual(UnlockItem.GroundGearStats(Piece("Heavy Plate")), heavy.Description, "and a heavy one's");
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
    public void ADesignWearsArmorOfItsBodysClassInAnyEquipmentSlotAndPaysForEachUnitCarryingIt()
    {
        Assert.IsTrue(ResourceManager.IsValidTroopDesign(Marines("Flak Vest"), "x"), "infantry wear infantry armor");
        Assert.IsFalse(ResourceManager.IsValidTroopDesign(Marines("Vehicle Plating"), "x"), "not a vehicle's");
        Assert.IsFalse(ResourceManager.IsValidTroopDesign(Marines("TEST_NoSuchPiece"), "x"), "nor a piece that does not exist");
        Assert.IsTrue(ResourceManager.IsValidTroopDesign(Marines("- + Flak Vest"), "x"), "armor goes in any equipment slot, not only the first");
        Assert.IsTrue(ResourceManager.IsValidTroopDesign(Marines("Vehicle Plating", "Autocannon", "Spider Tank"), "x"),
                      "vehicles wear vehicle armor");
        StringAssert.EndsWith(Marines("Flak Vest; -").LoadoutSummary(5, vehicles: false), "; " + Piece("Flak Vest").DisplayName,
                              "the build list's loadout line names the armor its teams wear");

        TroopDesign plain = Marines("-");
        TroopDesign vests = Marines("Flak Vest; -");
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out Troop marine), "setup: the Space Marine");
        float perVest = Piece("Flak Vest").GroundCost;
        AssertEqual(0.001f, ResourceManager.TroopDesignCost(plain) + perVest * 4, ResourceManager.TroopDesignCost(vests),
                    "team 1's four soldiers pay for their vests in full (3042 A, 3471)");
        Assert.IsTrue(ResourceManager.TryCreateTroop(vests, Player, out Troop squad), "setup: the squad");
        AssertEqual(0.001f, ResourceManager.TroopDesignCost(vests), squad.BaseCost, "a squad costs what its design does");

        TroopDesign crystal = Marines("Crystal Weave");
        Assert.IsFalse(Player.CanBuildTroopDesign(crystal), "a piece not yet unlocked keeps the design from being built");
        Player.UnlockEmpireGroundGear("Crystal Weave");
        Assert.IsTrue(Player.CanBuildTroopDesign(crystal), "until the empire has it");
    }

    [TestMethod]
    public void ArmorTakesOffEveryHitAWeakerHitIsDeflectedHeavyArmorSlowsAndTheSquadsStrengthCountsItsAverageArmor()
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = Gun, Name = Gun, GroundDamageSoft = 2f, GroundDamageHard = 2f, HitChance = 100f, FireDelay = 100f, GroundEffectiveRange = 5f,
            GroundMaxRange = 10f, GroundMount = GroundMount.Infantry,
        });
        AddPiece(Vest, armor: 1);
        AddPiece(Thick, armor: 6);
        AddPiece(Heavy, armor: 1, speed: -0.75f);
        DisarmBuildings(Homeworld);
        Assert.IsTrue(ResourceManager.TryCreateTroop(Marines("-"), Player, out Troop defenders));
        Assert.IsTrue(ResourceManager.TryCreateTroop(Marines("-"), Enemy, out Troop attackers));
        Homeworld.AddTroop(defenders);
        Homeworld.AddTroop(attackers);
        for (int i = 0; i < defenders.Units.Count; ++i)
        {
            TroopUnit d = defenders.Units[i];
            TroopUnit a = attackers.Units[i];
            d.Weapon = null;
            d.HP = 100f;
            d.Equipment = i == 0 ? Vest : i == 2 ? Thick : null;
            d.X = 65f;
            d.Y = a.Y = 6f * i;
            a.Weapon = Gun;
            a.Cooldown = 0f;
            a.Target = d;
            a.X = 60f;
        }
        GroundFight.Update(Homeworld, 0.02f);
        AssertEqual(0.001f, 99f, defenders.Units[0].HP, "a hit loses the wearer's armor of 1 (3163)");
        AssertEqual(0.001f, 98f, defenders.Units[1].HP, "an unarmored soldier takes it all");
        AssertEqual(0.001f, 100f, defenders.Units[2].HP, "and a hit no stronger than the armor is deflected (3465)");

        attackers.Units[0].Equipment = Heavy;
        AssertEqual(0.001f, attackers.UnitSpeed - 0.75f, attackers.SpeedOf(attackers.Units[0]), "a heavy piece slows its wearer (3243)");
        AssertEqual(attackers.UnitSpeed, attackers.SpeedOf(attackers.Units[1]), "the others keep their speed");
        AssertEqual(0.001f, attackers.UnitSpeed - 0.75f, attackers.SlowestSpeed, "the squad shows its slowest");
        attackers.Units[0].X = attackers.Units[1].X = 60f;
        defenders.Units[0].X = defenders.Units[1].X = 160f;
        attackers.Units[0].Cooldown = attackers.Units[1].Cooldown = 100f;
        GroundFight.Update(Homeworld, 0.5f);
        AssertEqual(0.01f, 60f + (attackers.Units[1].X - 60f) * (attackers.UnitSpeed - 0.75f) / attackers.UnitSpeed, attackers.Units[0].X,
                    "the slowed soldier covers 0.75 less ground a second");
        Assert.IsTrue(attackers.Units[1].X > 60f, "setup: they walk toward their targets");

        Assert.IsTrue(ResourceManager.TryCreateTroop(Marines("-"), Player, out Troop rated), "setup: a squad to rate");
        float bare = rated.StrengthFor(Player);
        Assert.IsTrue(bare > 0f, "setup: it rates above 0");
        for (int i = 0; i < rated.Units.Count; i += 2)
            rated.Units[i].Equipment = Thick;
        AssertEqual(0.001f, 3f, rated.AverageArmor(livingOnly: false), "half the soldiers in thick vests: half the vest's armor on average");
        foreach (TroopUnit unit in rated.Units)
            unit.Equipment = Thick;
        AssertEqual(0.001f, 6f, rated.AverageArmor(livingOnly: false), "all of them: the vest's");
        Assert.IsTrue(rated.StrengthFor(Player) > bare * 1.15f, "and its strength counts it");
    }

    [TestMethod]
    public void TheAIsAutomaticDesignWearsTheStrongestArmorATieGoingToTheFasterPiece()
    {
        Enemy.UnlockEmpireTroop("Space Marine");
        Enemy.UnlockEmpireTroop("Spider Tank");
        AddPiece("TEST_Light", armor: 2, speed: -0.25f);
        AddPiece("TEST_Slow", armor: 4, speed: -0.75f);
        AddPiece("TEST_VehiclePlate", armor: 5, mount: GroundMount.Vehicle);
        Enemy.UnlockEmpireGroundGear("TEST_Light");
        Enemy.UnlockEmpireGroundGear("TEST_Slow");
        Enemy.UnlockEmpireGroundGear("TEST_VehiclePlate");
        Assert.AreEqual("TEST_Slow", ArmorWornBy(Enemy.ReferenceTroopDesign("Space Marine"), 0),
                        "the piece adding more armor, and slowing no longer keeps the AI from wearing it (3244)");
        AddPiece("TEST_Quick", armor: 4, speed: -0.25f);
        Enemy.UnlockEmpireGroundGear("TEST_Quick");
        Assert.AreEqual("TEST_Quick", ArmorWornBy(Enemy.ReferenceTroopDesign("Space Marine"), 0), "as much armor slowing less wins the tie");
        Assert.AreEqual("TEST_VehiclePlate", ArmorWornBy(Enemy.ReferenceTroopDesign("Spider Tank"), 0), "vehicles wear vehicle armor");

        AddPiece("TEST_Strong", armor: 7, speed: -0.25f);
        Enemy.UnlockEmpireGroundGear("TEST_Strong");
        Assert.AreEqual("TEST_Strong", ArmorWornBy(Enemy.ReferenceTroopDesign("Space Marine"), 3), "a stronger one, on every team, at once");
    }

    [TestMethod]
    public void TheGearTabListsTheArmorTheBodyCanWearAndItIsPutOnATeamAsWeaponsAre()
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
            GroundGear[] listed = screen.ListedGearForTesting.Select(e => e.Piece).ToArray();
            CollectionAssert.AreEquivalent(new[] { "Flak Vest", "Ceramic Vest" },
                                           listed.Where(p => p.Group == GroundGear.ArmorGroup).Select(p => p.UID).ToArray(),
                                           "the unlocked infantry armor, not the vehicles' nor locked pieces");
            Assert.IsTrue(listed.All(p => p.GroundMount == GroundMount.Infantry && Player.IsGroundGearUnlocked(p.UID)),
                          "beside the other pieces the soldier can wear");

            ArmoryItem vest = screen.ListedGearForTesting.First(e => e.UID == "Ceramic Vest");
            list.OnItemClicked(vest);
            Press(screen.SlotRectForTesting(2, LoadoutKind.Gear, 1).Center, screen);
            Assert.AreEqual("Ceramic Vest", screen.Editor.ItemOf(LoadoutKind.Gear, 2, 1), "a click on a team's equipment slot puts it on");
            Press(screen.SlotRectForTesting(3, LoadoutKind.Weapons).Center, screen);
            Assert.AreNotEqual("Ceramic Vest", screen.Editor.ItemOf(LoadoutKind.Weapons, 3), "never in a weapon slot");
            list.OnItemDoubleClicked(screen.ListedGearForTesting.First(e => e.UID == "Flak Vest"));
            Assert.IsTrue(Enumerable.Range(0, screen.Editor.Figures).All(f => ArmorWornBy(screen.Editor.Design, f) == "Flak Vest"),
                          "a double-click gives every team one");
            Assert.AreEqual("Flak Vest", screen.Editor.ItemOf(LoadoutKind.Gear, 2, 1), "in place of team 3's other armor");
            Assert.IsTrue(screen.Editor.Cost > ResourceManager.TroopDesignCost(ResourceManager.PremadeTroopDesign("Space Marine")) * Player.TroopCostModifier,
                          "and the squad costs more for it");
        }
        finally
        {
            screen.Dispose();
            UState.Paused = paused;
        }
    }

    static WeaponTemplate AddPiercer(float damage, int armorPiercing, bool kinetic = false)
    {
        string uid = kinetic ? Kinetic : Piercer;
        ResourceManager.RemoveGroundWeaponForTesting(uid);
        var w = new WeaponTemplate
        {
            UID = uid, Name = uid, GroundDamageSoft = damage, GroundDamageHard = damage, HitChance = 100f, FireDelay = 100f, GroundEffectiveRange = 500f,
            GroundMaxRange = 500f, GroundArmorPiercing = armorPiercing, GroundMount = GroundMount.Vehicle, Tag_Kinetic = kinetic,
        };
        ResourceManager.AddGroundWeaponForTesting(w);
        return w;
    }

    [TestMethod]
    public void ArmorPiercingAboveTheAddedUpAPResistIgnoresTheWholeArmorOfASoldierOrABuilding()
    {
        AddPiercer(damage: 4f, armorPiercing: 1);
        AddPiece(Plate, armor: 3);
        AddPiece(ResistPlate, armor: 3, resist: 1);
        AddPiece(ResistPack, armor: 0, resist: 1, group: null);
        DisarmBuildings(Homeworld);
        Assert.IsTrue(ResourceManager.TryCreateTroop(Marines("-"), Player, out Troop defenders));
        Assert.IsTrue(ResourceManager.TryCreateTroop(Marines("-"), Enemy, out Troop attackers));
        Homeworld.AddTroop(defenders);
        Homeworld.AddTroop(attackers);
        void Fire()
        {
            for (int i = 0; i < defenders.Units.Count; ++i)
            {
                TroopUnit d = defenders.Units[i];
                TroopUnit a = attackers.Units[i];
                d.Weapon = null;
                d.HP = 100f;
                d.X = 65f;
                d.Y = a.Y = 6f * i;
                a.Weapon = Piercer;
                a.Cooldown = 0f;
                a.Target = d;
                a.X = 60f;
            }
            GroundFight.Update(Homeworld, 0.02f);
        }
        for (int i = 0; i < defenders.Units.Count; ++i)
        {
            TroopUnit d = defenders.Units[i];
            d.Equipment = i % 4 == 1 ? ResistPlate : i % 4 == 3 ? null : Plate;
            d.MoreGear[0] = i % 4 == 2 ? ResistPack : null;
        }
        Fire();
        AssertEqual(0.001f, 96f, defenders.Units[0].HP, "armor piercing 1 above an AP resist of 0 ignores the whole armor of 3 (3438)");
        AssertEqual(0.001f, 99f, defenders.Units[1].HP, "at a resist of 1 the whole armor counts: 4 less 3");
        AssertEqual(0.001f, 99f, defenders.Units[2].HP, "a gear piece's resist adds to the armor piece's");
        AssertEqual(0.001f, 96f, defenders.Units[3].HP, "and no armor takes it all");

        defenders.UnitAPResist = 1;
        Fire();
        AssertEqual(0.001f, 99f, defenders.Units[0].HP, "so does the body's resist (3439)");
        AssertEqual(0.001f, 96f, defenders.Units[3].HP, "with nothing to take off, resist changes nothing");

        Planet fort = AddHomeWorldToEmpire(new Vector2(600_000), Player);
        Building b = OnlyArmedBuilding(fort);
        Building template = ResourceManager.GetBuildingTemplate(b.BID);
        int armorBefore = template.GroundArmor, resistBefore = template.APResist;
        try
        {
            template.GroundArmor = 10;
            template.APResist = 1;
            Assert.IsTrue(ResourceManager.TryCreateTroop(Marines("-"), Enemy, out Troop raiders));
            fort.AddTroop(raiders);
            Deploy(raiders);
            foreach (TroopUnit unit in raiders.Units)
            {
                unit.Weapon = null;
                unit.HP = 1000f;
            }
            for (int slot = 0; slot < b.GroundSlots; ++slot)
                b.GroundSlotCooldowns[slot] = 1000f;
            AddPiercer(damage: 20f, armorPiercing: 1);
            raiders.Units[0].Weapon = Piercer;
            raiders.Units[0].Cooldown = 0f;
            float hp = b.GroundHP;
            GroundFight.Update(fort, 0.02f);
            AssertEqual(0.001f, hp - 10f, b.GroundHP, "20 less the building's armor of 10, its resist of 1 not pierced, is 10 HP");
            AddPiercer(damage: 20f, armorPiercing: 2);
            raiders.Units[0].Weapon = Piercer;
            raiders.Units[0].Cooldown = 0f;
            GroundFight.Update(fort, 0.02f);
            AssertEqual(0.001f, hp - 30f, b.GroundHP, "armor piercing 2 ignores it: 20 HP more");
        }
        finally
        {
            template.GroundArmor = armorBefore;
            template.APResist = resistBefore;
        }
    }

    [TestMethod]
    public void TheArmorPiercingTechnologiesAddToKineticGroundWeaponsOnly()
    {
        AddPiercer(damage: 4f, armorPiercing: 0);
        AddPiercer(damage: 4f, armorPiercing: 0, kinetic: true);
        AddPiece(Plate, armor: 3);
        Enemy.UnlockTech("Armor Piercing", TechUnlockType.Normal);
        AssertEqual(1, Enemy.data.ArmorPiercingBonus, "setup: Armor Piercing gives 1");
        DisarmBuildings(Homeworld);
        Assert.IsTrue(ResourceManager.TryCreateTroop(Marines("-"), Player, out Troop defenders));
        Assert.IsTrue(ResourceManager.TryCreateTroop(Marines("-"), Enemy, out Troop attackers));
        Homeworld.AddTroop(defenders);
        Homeworld.AddTroop(attackers);
        for (int i = 0; i < defenders.Units.Count; ++i)
        {
            TroopUnit d = defenders.Units[i];
            TroopUnit a = attackers.Units[i];
            d.Weapon = null;
            d.HP = 100f;
            d.Equipment = Plate;
            d.X = 65f;
            d.Y = a.Y = 6f * i;
            a.Weapon = i % 2 == 0 ? Kinetic : Piercer;
            a.Cooldown = 0f;
            a.Target = d;
            a.X = 60f;
        }
        GroundFight.Update(Homeworld, 0.02f);
        AssertEqual(0.001f, 96f, defenders.Units[0].HP, "the technology's level 1 lets a kinetic weapon pierce an AP resist of 0 (3174)");
        AssertEqual(0.001f, 99f, defenders.Units[1].HP, "another does not");

        IWeaponTemplate kinetic = ResourceManager.GetGroundWeaponOrNull(Kinetic);
        var armored = new ArmorAndResist(3f, 1f);
        float before = Player.BuildingPickDamagePerSecond(kinetic, armored);
        Player.UnlockTech("Armor Phasing", TechUnlockType.Normal);
        AssertEqual(2, Player.data.ArmorPiercingBonus, "setup: Armor Phasing gives 2");
        Assert.IsTrue(Player.BuildingPickDamagePerSecond(kinetic, armored) > before * 3.9f,
                      "the AI's building pick counts it: level 2 pierces a resist of 1, so 4 of 4 gets through, not 1");
    }

    [TestMethod]
    public void TheAIsBuildingWeaponPickCountsArmorPiercingAgainstTheEnemysVehicles()
    {
        IWeaponTemplate plain = AddPiercer(damage: 4f, armorPiercing: 0);
        AssertEqual(0.001f, Player.BuildingPickDamagePerSecond(plain, default) / 4f, Player.BuildingPickDamagePerSecond(plain, new ArmorAndResist(3f, 1f)),
                    "setup: an armor of 3 leaves 1 of 4");
        AssertEqual(0f, Player.BuildingPickDamagePerSecond(plain, new ArmorAndResist(5f, 1f)), "and an armor of 5 deflects it all (3465)");
        IWeaponTemplate level1 = AddPiercer(damage: 4f, armorPiercing: 1);
        AssertEqual(0.001f, Player.BuildingPickDamagePerSecond(level1, default) / 4f, Player.BuildingPickDamagePerSecond(level1, new ArmorAndResist(3f, 1f)),
                    "armor piercing 1 does not pierce an AP resist of 1 (3438)");
        IWeaponTemplate level2 = AddPiercer(damage: 4f, armorPiercing: 2);
        AssertEqual(0.001f, Player.BuildingPickDamagePerSecond(level2, default), Player.BuildingPickDamagePerSecond(level2, new ArmorAndResist(30f, 1f)),
                    "armor piercing 2 does, gets it all through whatever the armor, and no more");
    }

    [TestMethod]
    public void ASquadsReferenceFightCountsWhetherItsWeaponPiercesTheEnemysAPResist()
    {
        AddPiercer(damage: 4f, armorPiercing: 1);
        Assert.IsTrue(ResourceManager.TryCreateTroop(Marines("-"), Player, out Troop squad), "setup: a squad");
        foreach (TroopUnit unit in squad.Units)
            unit.Weapon = Piercer;
        float Dealt(int resist)
        {
            var enemy = new FightSide
            {
                Teams = new[] { new FightTeam { Units = 1, UnitHP = 100_000f, Armor = 3f, Resist = resist, Kind = GroundMount.GroundVehicle } },
            };
            ReferenceFight.Run(ReferenceFight.SideOf(squad, Player), enemy, out _, out _, out _, out float dealt, out _);
            return dealt;
        }
        float held = Dealt(resist: 1);
        Assert.IsTrue(held > 0f, "setup: 1 of 4 gets through an armor of 3");
        AssertEqual(0.0001f, held * 4f, Dealt(resist: 0),
                    "against an AP resist of 0 its level 1 gets all 4 through, four times as much as the fight does (3438, 3770)");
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
            Assert.AreEqual(rail.GroundArmorPiercing.ToString(), rows[GameText.ItemArmorPiercing], "the armor piercing level is shown (3440)");
            Assert.AreEqual(Color.White, colors[GameText.ItemArmorPiercing], "in white while no technology raises it");
            Player.UnlockTech("Armor Phasing", TechUnlockType.Normal);
            screen.WeaponStatRows(rail, (label, value, color) => { rows[label] = value; colors[label] = color; });
            Assert.AreEqual((rail.GroundArmorPiercing + 2).ToString(), rows[GameText.ItemArmorPiercing],
                            "with the empire's armor piercing technologies, the Rail Rifle being kinetic (3174)");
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
