using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.GameScreens.Armory;
using SDGraphics;
using SDGraphics.Input;
using Color = Microsoft.Xna.Framework.Color;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Troops;

/// <summary>
/// Ground weapons come in classes: an infantry squad carries Infantry weapons, a vehicle squad Vehicle weapons whatever
/// its mounts, and a weapon file naming no class is left out. A weapon's picture is named in its file. A weapon a body comes with can be used in
/// designs once the empire has that body. A creature's natural weapons fit its body but are never offered, and creature
/// bodies are not listed. Saving a design as its body's default takes the default from the body's other designs, and of
/// two defaults found at load only one stays. The designer starts a body's design from its standard loadout under a free
/// name. Each team (a fireteam of 4 soldiers, or one vehicle) carries a weapon, an armor piece and a gear piece: an item
/// clicked in the list rides on the cursor and goes to each team's slot clicked until a right-click lets it go, an item
/// dropped on a team's slot goes to that team, a double-click gives it to every team, Copy to all gives every team one
/// team's loadout, Clear gives a team its standard loadout back, and a right-click empties an armor or gear slot but
/// never a weapon. The squad it shows is built and priced team by team, and a table under the cards shows each team's
/// stats, five rows at a time. With no body to design the screen shows only a note, and leaving it for another screen hands
/// that screen its pause.
/// </summary>
[TestClass]
public class TroopDesignerTests : StarDriveTest
{
    const string Rifle = "TEST_TDRifle";
    const string Cannon = "TEST_TDCannon";
    const string Locked = "TEST_TDLocked";
    const string Carbine = "TEST_TDCarbine";
    readonly string Folder;
    readonly Troop Tank;
    readonly int TankWeaponSlots, TankGearSlots, TankSoldiers;
    TroopDesignEditor Editor;

    public TroopDesignerTests()
    {
        CreateUniverseAndPlayerEmpire();
        Folder = Path.Combine(Path.GetTempPath(), "SD_TroopDesigner_" + Guid.NewGuid().ToString("N"));
        ResourceManager.PlayerTroopDesignsFolderForTesting = Folder;
        AddWeapon(Rifle, GroundMount.Infantry, cost: 5f);
        AddWeapon(Cannon, GroundMount.Vehicle, cost: 9f);
        AddWeapon(Locked, GroundMount.Infantry, cost: 6f);
        AddWeapon(Carbine, GroundMount.Infantry, cost: 4f);
        Player.UnlockEmpireGroundWeapon(Rifle);
        Player.UnlockEmpireGroundWeapon(Cannon);
        Player.UnlockEmpireGroundWeapon(Carbine);
        Player.UnlockEmpireTroop("Space Marine");
        Player.UnlockEmpireTroop("Spider Tank");
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Spider Tank", out Tank), "setup: the Spider Tank");
        TankWeaponSlots = Tank.WeaponSlots;
        TankGearSlots = Tank.GearSlots;
        TankSoldiers = Tank.Soldiers;
        Editor = new TroopDesignEditor(Player);
    }

    [TestCleanup]
    public void RestoreContent()
    {
        Tank.WeaponSlots = TankWeaponSlots;
        Tank.GearSlots = TankGearSlots;
        Tank.Soldiers = TankSoldiers;
        foreach (TroopDesign design in ResourceManager.TroopDesigns.Where(d => d.IsPlayerDesign).ToArray())
            ResourceManager.RemoveTroopDesignForTesting(design.Name);
        ResourceManager.PlayerTroopDesignsFolderForTesting = null;
        if (Directory.Exists(Folder))
            Directory.Delete(Folder, recursive: true);
        foreach (string uid in new[] { Rifle, Cannon, Locked, Carbine })
            ResourceManager.RemoveGroundWeaponForTesting(uid);
    }

    static void AddWeapon(string uid, GroundMount mount, float cost)
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = uid, Name = uid, DamageAmount = 2f, HitChance = 50f, FireDelay = 1f, GroundEffectiveRange = 20f, GroundMaxRange = 40f,
            GroundMount = mount, GroundCost = cost,
        });
    }

    static TroopDesign Design(string body, string weapons)
        => TroopDesign.Parse("x", $"Version=4\nName=TEST_Design\nTroop={body}\nWeapons={weapons}\n");

    static bool Valid(string body, string weapons) => ResourceManager.IsValidTroopDesign(Design(body, weapons), "x");

    TroopDesignEditor EditMarines()
    {
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out Troop marine), "setup: the Space Marine");
        Assert.IsTrue(Editor.NewDesign(marine), "setup: a marine design");
        return Editor;
    }

    [TestMethod]
    public void EveryVanillaGroundWeaponHasItsClassAndEveryPremadeDesignFitsIt()
    {
        string[] vehicle = { "Autocannon", "Heavy Laser", "Spider Tank Cannon", "Mass Driver", "Plasma Cannon",
                             "Remnant Pulse Cannon", "Photon Cannon", "Hypervelocity Cannon", "Polaron Cannon" };
        string[] natural = { "Skeleton Claws", "Antlion Mandibles", "Wyvern Talons" };
        foreach (IWeaponTemplate w in ResourceManager.GroundWeapons.Where(w => !w.UID.StartsWith("TEST_")))
        {
            GroundMount expected = vehicle.Contains(w.UID) ? GroundMount.Vehicle
                                 : natural.Contains(w.UID) ? GroundMount.Creature : GroundMount.Infantry;
            Assert.AreEqual(expected, w.GroundMount, $"{w.UID}: rifles, throwers and launchers are infantry's, cannons vehicles' (3062 A)");
        }
        AssertEqual(Directory.GetFiles("Content/GroundWeapons", "*.xml").Length, ResourceManager.GroundWeapons.Count(w => !w.UID.StartsWith("TEST_")),
                    "every vanilla ground weapon file names its class, so none is left out (3150)");

        AssertEqual(17, ResourceManager.TroopTypes.Count, "every vanilla troop keeps its premade design, so none is left out");
        foreach (string body in ResourceManager.TroopTypes)
            Assert.IsTrue(ResourceManager.IsValidTroopDesign(ResourceManager.PremadeTroopDesign(body), body), $"{body}'s premade gear fits its body");
    }

    [TestMethod]
    public void AnInfantrySquadCarriesInfantryWeaponsAndAVehicleSquadVehicleWeapons()
    {
        Assert.IsTrue(Valid("Space Marine", Rifle), "a rifle on a soldier");
        Assert.IsFalse(Valid("Space Marine", Cannon), "not a cannon");
        Assert.IsTrue(Valid("Spider Tank", Cannon), "a cannon on a tank");
        Assert.IsFalse(Valid("Spider Tank", Rifle), "but not a rifle");

        Tank.WeaponSlots = 2;
        Assert.IsFalse(Valid("Spider Tank", $"{Cannon} + {Rifle}"), "not even in a second weapon slot (3082)");
        var tanks = new TroopDesignEditor(Player);
        Assert.IsTrue(tanks.NewDesign(Tank), "setup: a tank design");
        IWeaponTemplate cannon = ResourceManager.GetGroundWeaponOrNull(Cannon);
        AssertEqual(0.001f, cannon.GroundCost * Tank.SoldierShare * Player.TroopCostModifier, tanks.ActualItemCost(cannon),
                    "a weapon's price is for each slot it fills, each vehicle at its share of the squad (3219)");
    }

    [TestMethod]
    public void AGroundWeaponNamingNoClassIsLeftOutSoADesignCarryingItFailsToLoad()
    {
        const string noClass = "TEST_TDNoClass";
        var weapon = new WeaponTemplate
        {
            UID = noClass, Name = noClass, DamageAmount = 2f, HitChance = 50f, FireDelay = 1f, GroundEffectiveRange = 20f, GroundMaxRange = 40f,
            GroundCost = 4f,
        };
        try
        {
            Assert.IsFalse(ResourceManager.AddLoadedGroundWeapon(weapon), "a ground weapon naming no class is left out (3150)");
            Assert.IsNull(ResourceManager.GetGroundWeaponOrNull(noClass), "so the game has no such weapon");
            Assert.IsFalse(Valid("Space Marine", noClass) || Valid("Spider Tank", noClass), "and a design carrying it fails to load");

            weapon.GroundMount = GroundMount.Infantry;
            Assert.IsTrue(ResourceManager.AddLoadedGroundWeapon(weapon), "naming its class, it loads");
            Assert.IsTrue(Valid("Space Marine", noClass), "and fits the body of its class");
        }
        finally
        {
            ResourceManager.RemoveGroundWeaponForTesting(noClass);
        }
    }

    [TestMethod]
    public void AGroundWeaponsPictureIsNamedInItsFileAndOneThatDoesNotExistLeavesItsBoxEmpty()
    {
        const string uid = "TEST_TDPictured";
        WeaponTemplate Weapon(string picture) => new()
        {
            UID = uid, Name = uid, DamageAmount = 2f, HitChance = 50f, FireDelay = 1f, GroundMount = GroundMount.Infantry, GroundPicture = picture,
        };
        try
        {
            Assert.IsTrue(ResourceManager.AddLoadedGroundWeapon(Weapon("NewUI/x_red")), "setup: a weapon naming a picture that exists");
            Assert.AreEqual("NewUI/x_red", ResourceManager.GetGroundWeaponOrNull(uid).GroundPicture, "keeps it (3151)");
            Assert.IsNotNull(ArmoryScreen.PictureOf(ResourceManager.GetGroundWeaponOrNull(uid)), "and the Armory draws it");

            Assert.IsTrue(ResourceManager.AddLoadedGroundWeapon(Weapon("NewUI/TEST_no_such_picture")), "a missing picture never leaves the weapon out");
            Assert.IsNull(ResourceManager.GetGroundWeaponOrNull(uid).GroundPicture, "it is dropped at load, so its box stays empty");
            Assert.IsNull(ArmoryScreen.PictureOf(ResourceManager.GetGroundWeaponOrNull(uid)));

            foreach ((string weapon, string path) in new[] { ("Basic Rifle", "GroundWeapons/BasicRifle"), ("Laser Rifle", "GroundWeapons/LaserRifle"),
                                                                      ("Magrail Rifle", "GroundWeapons/MagrailRifle"), ("Rail Rifle", "GroundWeapons/RailRifle"),
                                                                      ("Photon Rifle", "GroundWeapons/PhotonRifle"), ("Polaron Rifle", "GroundWeapons/PolaronRifle"),
                                                                      ("Hypervelocity Rifle", "GroundWeapons/HypervelocityRifle"), ("Plasma Thrower", "GroundWeapons/PlasmaThrower"),
                                                                      ("Rocket Launcher", "GroundWeapons/RocketLauncher"), ("Fusion Beam Rifle", "GroundWeapons/FusionBeamRifle"),
                                                                      ("Phasor Beam Rifle", "GroundWeapons/PhasorBeamRifle") })
            {
                IWeaponTemplate rifle = ResourceManager.GetGroundWeaponOrNull(weapon);
                Assert.AreEqual(path, rifle.GroundPicture, $"vanilla's {weapon} has its picture");
                SubTexture picture = ArmoryScreen.PictureOf(rifle);
                Assert.IsTrue(picture != null && picture.Width == 144 && picture.Height == 96, "at an infantry weapon's 3x2, 144 x 96");
            }
        }
        finally
        {
            ResourceManager.RemoveGroundWeaponForTesting(uid);
        }
    }

    [TestMethod]
    public void EveryVanillaVehicleWeaponHasItsPictureAtThreeByThreeTiles()
    {
        foreach (string weapon in new[] { "Autocannon", "Mass Driver", "Heavy Laser", "Spider Tank Cannon", "Photon Cannon",
                                          "Plasma Cannon", "Hypervelocity Cannon", "Polaron Cannon", "Remnant Pulse Cannon" })
        {
            IWeaponTemplate cannon = ResourceManager.GetGroundWeaponOrNull(weapon);
            Assert.AreEqual("GroundWeapons/" + weapon.Replace(" ", ""), cannon.GroundPicture, $"vanilla's {weapon} has its picture (3269)");
            SubTexture picture = ArmoryScreen.PictureOf(cannon);
            Assert.IsTrue(picture != null && picture.Width == 144 && picture.Height == 144, $"{weapon}'s is a vehicle weapon's 3x3, 144 x 144");
        }
    }

    [TestMethod]
    public void AWeaponABodyComesWithCanBeUsedInDesignsOnceTheEmpireHasThatBody()
    {
        Assert.IsFalse(Player.WeCanBuildTroop("Ancient Assault Drone"), "setup: the player has no Ancient Assault Drones");
        Assert.IsFalse(Player.IsGroundWeaponUnlocked("Remnant Pulse Cannon"), "setup: no research unlocks their cannon");
        TroopDesign pulseTanks = Design("Spider Tank", "Remnant Pulse Cannon");
        pulseTanks.Name = "TEST_PulseTanks";
        Assert.IsFalse(Player.CanBuildTroopDesign(pulseTanks), "so a tank design carrying it cannot be built");

        Player.UnlockEmpireTroop("Ancient Assault Drone");

        Assert.IsTrue(Player.IsGroundWeaponAvailableForDesigns("Remnant Pulse Cannon"), "the drone brings its cannon");
        Assert.IsTrue(Player.CanBuildTroopDesign(pulseTanks), "for any design that can carry it");
        Assert.IsFalse(Player.IsGroundWeaponUnlocked("Remnant Pulse Cannon"), "while buildings still fire only what research unlocked");
    }

    [TestMethod]
    public void SavingADefaultDesignTakesTheDefaultFromItsBodysOtherDesigns()
    {
        TroopDesign first = Design("Space Marine", Rifle);
        first.Name = "TEST_First";
        first.IsDefault = true;
        TroopDesign tanks = Design("Spider Tank", Cannon);
        tanks.Name = "TEST_Tanks";
        tanks.IsDefault = true;
        Assert.IsTrue(ResourceManager.SaveTroopDesign(first) && ResourceManager.SaveTroopDesign(tanks), "setup: two defaults");

        TroopDesign second = Design("Space Marine", Carbine);
        second.Name = "TEST_Second";
        second.IsDefault = true;
        Assert.IsTrue(ResourceManager.SaveTroopDesign(second));

        Assert.IsTrue(ResourceManager.GetTroopDesign("TEST_First", out TroopDesign firstNow) && !firstNow.IsDefault, "the marines' old default is not one now");
        Assert.IsFalse(TroopDesign.Parse(firstNow.Source).IsDefault, "in its file too");
        Assert.IsTrue(ResourceManager.GetTroopDesign("TEST_Second", out TroopDesign secondNow) && secondNow.IsDefault, "the new one is");
        Assert.IsTrue(ResourceManager.GetTroopDesign("TEST_Tanks", out TroopDesign tanksNow) && tanksNow.IsDefault, "another body's default stays");
    }

    [TestMethod]
    public void TheDesignerStartsABodysDesignFromItsStandardGearUnderAFreeName()
    {
        TroopDesignEditor editor = EditMarines();

        Assert.AreEqual("Space Marine 2", editor.Design.Name, "a premade design's name is reserved, so the next free one");
        CollectionAssert.AreEqual(Enumerable.Repeat("Basic Rifle", 3).ToArray(), Teams(editor), "the body's standard rifle for every team");
        Assert.IsFalse(editor.Changed, "nothing to save yet");
        Assert.IsFalse(editor.Design.IsPremade || editor.Design.IsPlayerDesign, "a design being made is neither premade nor saved");
        Assert.IsTrue(ResourceManager.TryCreateTroop(ResourceManager.PremadeTroopDesign("Space Marine"), Player, out Troop standard),
                      "setup: a squad of the premade design");
        AssertEqual(0.001f, standard.ActualCost(Player), editor.Cost, "it costs what the troop does");
        AssertEqual(0.001f, editor.Cost, editor.BodyCost + editor.LoadoutCost, "its body and its gear");
    }

    [TestMethod]
    public void TheDesignerListsOnlyAvailableWeaponsThatFitTheBody()
    {
        Player.UnlockEmpireTroop("Wyvern");
        Assert.IsTrue(Player.IsGroundWeaponAvailableForDesigns("Wyvern Talons"), "setup: the Wyvern brings its talons");
        TroopDesignEditor editor = EditMarines();
        string[] listed = editor.WeaponsFor().Select(w => w.UID).ToArray();

        CollectionAssert.Contains(listed, Rifle, "an unlocked infantry weapon");
        CollectionAssert.Contains(listed, Carbine, "and another");
        CollectionAssert.DoesNotContain(listed, Cannon, "not a vehicle's");
        CollectionAssert.DoesNotContain(listed, Locked, "not one still locked");
        CollectionAssert.DoesNotContain(listed, "Wyvern Talons", "never a creature's");
        Assert.IsFalse(editor.Bodies().Any(b => b.Name == "Wyvern"), "nor is a creature a body to design");
        Assert.IsTrue(Valid("Wyvern", "Wyvern Talons"), "though its own design still fits it");
    }

    [TestMethod]
    public void OfTwoDefaultsForOneBodyFoundAtLoadOnlyOneStays()
    {
        Directory.CreateDirectory(Folder);
        foreach (string name in new[] { "TEST_DefaultA", "TEST_DefaultB" })
        {
            TroopDesign design = Design("Space Marine", Rifle);
            design.Name = name;
            design.IsDefault = true;
            File.WriteAllText(Path.Combine(Folder, name + ".troop"), design.ToText());
        }

        ResourceManager.LoadPlayerTroopDesigns();

        AssertEqual(1, ResourceManager.TroopDesigns.Count(d => d.IsPlayerDesign && d.IsDefault && d.Troop == "Space Marine"), "one default for the marines");
    }

    [TestMethod]
    public void TheDesignerDoesNothingWithoutADesign()
    {
        var editor = new TroopDesignEditor(Player);
        editor.SetName("TEST_None");
        editor.SetDefault(true);
        Assert.IsFalse(editor.SetColor(0, Color.Red) || editor.SetAllColors(Color.Red) || editor.PutAll(LoadoutKind.Weapons, Rifle) || editor.Put(LoadoutKind.Weapons, 0, Rifle)
                       || editor.Remove(LoadoutKind.Armor, 0) || editor.CopyToAll(0) || editor.Clear(0) || editor.Save() || editor.IsValid,
                       "nothing to change or save");
        AssertEqual(0, editor.WeaponsFor().Count, "and no gear to offer");
        Assert.IsFalse(editor.Changed);
    }

    [TestMethod]
    public void WithNoBodyToDesignTheScreenShowsOnlyANote()
    {
        bool paused = UState.Paused;
        var hidden = new Array<TroopDesign>();
        foreach (Troop body in Player.GetUnlockedTroops())
            if (ResourceManager.PremadeTroopDesign(body.Name) is TroopDesign premade)
                hidden.Add(premade);
        var screen = new ArmoryScreen(Universe, null);
        try
        {
            foreach (TroopDesign premade in hidden)
                ResourceManager.RemoveTroopDesignForTesting(premade.Name);
            screen.LoadContent();
            Assert.IsNull(screen.Editor.Design, "nothing to design");
            Assert.IsNull(screen.BodyListForTesting, "so none of the designer's controls are there to click");
        }
        finally
        {
            foreach (TroopDesign premade in hidden)
                ResourceManager.AddTroopDesignForTesting(premade);
            screen.Dispose();
            UState.Paused = paused;
        }
    }

    [TestMethod]
    public void LeavingTheDesignerForAnotherScreenHandsThatScreenItsPause()
    {
        bool paused = UState.Paused;
        UState.Paused = false;
        var designer = new ArmoryScreen(Universe, null);
        var shipyard = new ShipDesignScreen(Universe, null);
        try
        {
            Assert.IsTrue(UState.Paused, "setup: the designer paused the universe");
            designer.HandPauseTo(shipyard);
            designer.ExitScreen();
            Assert.IsTrue(UState.Paused, "the shipyard it opened keeps the universe paused");
        }
        finally
        {
            designer.Dispose();
            shipyard.Dispose();
            UState.Paused = paused;
        }
    }

    static string[] Teams(TroopDesignEditor editor)
        => Enumerable.Range(0, editor.Figures).Select(f => editor.ItemOf(LoadoutKind.Weapons, f)).ToArray();

    [TestMethod]
    public void AnItemPutOnATeamGoesToItsSoldiersAndTheSquadIsPricedTeamByTeam()
    {
        TroopDesignEditor editor = EditMarines();
        AssertEqual(3, editor.Figures, "setup: twelve marines in three teams");
        float before = editor.Cost;

        Assert.IsTrue(editor.Put(LoadoutKind.Weapons, 1, Rifle), "the second team takes a rifle");
        CollectionAssert.AreEqual(new[] { "Basic Rifle", Rifle, "Basic Rifle" }, Teams(editor), "that team only");
        Assert.IsTrue(editor.Changed);
        Assert.IsTrue(editor.Squad.Units.Skip(4).Take(4).All(u => u.Weapon == Rifle) && editor.Squad.Units.Count(u => u.Weapon == Rifle) == 4,
                      "its four soldiers carry it in the squad shown");
        float basic = ResourceManager.GetGroundWeaponOrNull("Basic Rifle").GroundCost;
        AssertEqual(0.001f, before + 4 * (5f - basic) * (10f / 12f) * editor.Cost / editor.Squad.BaseCost, editor.Cost,
                    "and the squad pays for four rifles, each soldier at his share, 10 units over 12 soldiers");
        float modifier = (1 + Player.DifficultyModifiers.TroopCostMod) * Player.Universe.ProductionPace;
        AssertEqual(0.001f, 5f * (10f / 12f) * modifier, editor.ActualItemCost(ResourceManager.GetGroundWeaponOrNull(Rifle)),
                    "the gear list prices a rifle for one soldier at his share");

        Assert.IsTrue(editor.PutAll(LoadoutKind.Weapons, Carbine), "a double-click gives a weapon to every team");
        CollectionAssert.AreEqual(Enumerable.Repeat(Carbine, 3).ToArray(), Teams(editor));
        Assert.IsFalse(editor.Put(LoadoutKind.Weapons, 0, Cannon), "not a weapon the body cannot carry");
        Assert.IsFalse(editor.Put(LoadoutKind.Armor, 0, Rifle), "nor a weapon in an armor slot");
        Assert.IsFalse(editor.Put(LoadoutKind.Weapons, 3, Rifle), "nor a team the squad does not have");
        CollectionAssert.AreEqual(Enumerable.Repeat(Carbine, 3).ToArray(), Teams(editor), "which leave the teams as they were");
    }

    [TestMethod]
    public void CopyToAllClearAndEmptyingWorkTeamByTeamButAWeaponIsNeverEmptied()
    {
        TroopDesignEditor editor = EditMarines();
        editor.Put(LoadoutKind.Weapons, 2, Rifle);
        Assert.IsTrue(editor.CopyToAll(2), "the third team's loadout copied");
        CollectionAssert.AreEqual(Enumerable.Repeat(Rifle, 3).ToArray(), Teams(editor), "to every team");
        Assert.IsTrue(editor.Clear(0), "the first team cleared");
        CollectionAssert.AreEqual(new[] { "Basic Rifle", Rifle, Rifle }, Teams(editor), "back to its body's standard loadout");

        editor.Design.Armor = new[] { "", "Plate", "" };
        Assert.IsTrue(editor.SetClosesIn(1, false), "the second team keeps its range");
        Assert.IsTrue(editor.CopyToAll(1), "the second team's loadout copied");
        Assert.IsTrue(Enumerable.Range(0, 3).All(f => editor.ItemOf(LoadoutKind.Armor, f) == "Plate" && !editor.ClosesIn(f)),
                      "every team wears its armor and keeps its range");
        Assert.IsTrue(editor.Clear(2), "the third team cleared");
        Assert.IsNull(editor.ItemOf(LoadoutKind.Armor, 2), "Clear takes its armor off");
        Assert.IsTrue(editor.ClosesIn(2) && !editor.ClosesIn(1), "and has it close in again, as its body's standard loadout does");

        editor.Design.Armor = new[] { "", "Plate", "" };
        Assert.IsTrue(editor.Remove(LoadoutKind.Armor, 1), "an armor slot is emptied");
        Assert.IsNull(editor.ItemOf(LoadoutKind.Armor, 1));
        Assert.IsFalse(editor.Remove(LoadoutKind.Armor, 1), "and then has nothing to empty");
        Assert.IsFalse(editor.Remove(LoadoutKind.Weapons, 1), "a weapon slot is never emptied");
        Assert.IsFalse(editor.CopyToAll(3) || editor.Clear(-1), "nor is a team outside the squad touched");
        Assert.IsTrue(editor.IsValid, "the design stays valid throughout");
    }

    void Update() => Universe.Input.Update(new UpdateTimes(1 / 60f, 0f));

    void Drag(Vector2 from, Vector2 to, System.Func<InputState, bool> handle)
    {
        try
        {
            MockInput.MousePos = from;
            Update();
            MockInput.LeftMouse = ButtonState.Pressed;
            Update();
            handle(Universe.Input);
            MockInput.MousePos = to;
            Update();
            handle(Universe.Input);
        }
        finally
        {
            MockInput.LeftMouse = ButtonState.Released;
            Update();
            handle(Universe.Input);
        }
    }

    void DoubleClick(Vector2 at, System.Func<InputState, bool> handle)
    {
        MockInput.MousePos = at;
        Update();
        for (int i = 0; i < 2; ++i)
        {
            MockInput.LeftMouse = ButtonState.Pressed;
            Update();
            handle(Universe.Input);
            MockInput.LeftMouse = ButtonState.Released;
            Update();
            handle(Universe.Input);
        }
    }

    [TestMethod]
    public void ASwatchDraggedOntoATeamsCardColorsThatTeamAndADoubleClickColorsEveryTeam()
    {
        bool paused = UState.Paused;
        var screen = new ArmoryScreen(Universe, null);
        try
        {
            screen.LoadContent();
            Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out Troop marine), "setup: the Space Marine");
            Assert.IsTrue(screen.Editor.NewDesign(marine), "setup: a marine design");
            screen.OnDesignChanged();
            TroopDesign design = screen.Editor.Design;
            Assert.IsNull(design.ColorOf(0), "a new design starts on Original");
            var orange = new Color(235, 125, 40);

            Drag(screen.SwatchRectForTesting(3).Center, screen.CardRectForTesting(1).Center, screen.HandleInput);
            design = screen.Editor.Design;
            Assert.AreEqual(orange, design.ColorOf(1), "the second team takes the swatch dragged onto its card");
            Assert.IsTrue(design.ColorOf(0) == null && design.ColorOf(2) == null, "the others keep theirs");
            Assert.IsTrue(screen.Editor.Changed, "a change to save");

            Drag(screen.SwatchRectForTesting(4).Center, screen.TeamChecksForTesting[2].Center, screen.HandleInput);
            Assert.AreEqual(new Color(230, 200, 50), screen.Editor.Design.ColorOf(2), "a drop on a card's Close in box colors that team");
            Assert.IsTrue(screen.Editor.ClosesIn(2), "and leaves the box as it was");
            CollectionAssert.AreEqual(new Color?[] { null, orange, new Color(230, 200, 50) }, screen.Editor.Design.Colors,
                                      "one entry per team once a team is colored");

            Drag(screen.SwatchRectForTesting(1).Center, screen.CardRectForTesting(0).Center, screen.HandleInput);
            Assert.AreEqual(TroopDesign.OwnersColor, screen.Editor.Design.ColorOf(0), "the empire's swatch gives that team the empire's color");
            Drag(screen.SwatchRectForTesting(2).Center, new Vector2(5f, 5f), screen.HandleInput);
            Assert.IsFalse(Enumerable.Range(0, 3).Any(f => screen.Editor.Design.ColorOf(f) == new Color(200, 50, 50)),
                           "a swatch dropped off every card colors nobody");

            UIButton copySecond = screen.TeamButtonsForTesting[2];
            copySecond.OnClick(copySecond);
            Assert.IsTrue(Enumerable.Range(0, 3).All(f => screen.Editor.Design.ColorOf(f) == orange), "Copy to all gives every team its color");
            UIButton clearFirst = screen.TeamButtonsForTesting[1];
            clearFirst.OnClick(clearFirst);
            Assert.IsNull(screen.Editor.Design.ColorOf(0), "Clear sets the team back to Original");

            DoubleClick(screen.SwatchRectForTesting(1).Center, screen.HandleInput);
            Assert.IsTrue(Enumerable.Range(0, 3).All(f => screen.Editor.Design.ColorOf(f) == TroopDesign.OwnersColor),
                          "a double-click on a swatch colors every team");

            MockInput.MousePos = screen.SwatchRectForTesting(5).Center;
            Update();
            MockInput.LeftMouse = ButtonState.Pressed;
            Update();
            screen.HandleInput(Universe.Input);
            Assert.IsTrue(screen.DraggingSwatchForTesting, "setup: a swatch is being dragged");
            screen.Edit(screen.Editor.Design);
            Assert.IsFalse(screen.DraggingSwatchForTesting, "another screen or design ends the drag, so it never drops later");
            MockInput.LeftMouse = ButtonState.Released;
            Update();
        }
        finally
        {
            screen.Dispose();
            UState.Paused = paused;
        }
    }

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

    [TestMethod]
    public void AClickPicksAnItemUpADoubleClickArmsEveryTeamADropArmsTheTeamItLandsOnAndEachTeamHasItsButtons()
    {
        bool paused = UState.Paused;
        var screen = new ArmoryScreen(Universe, null);
        try
        {
            screen.LoadContent();
            Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out Troop marine), "setup: the Space Marine");
            Assert.IsTrue(screen.Editor.NewDesign(marine), "setup: a marine design");
            screen.OnDesignChanged();
            ScrollList<ArmoryItem> list = screen.GearListForTesting;
            ArmoryItem rifle = screen.ListedGearForTesting.First(e => e.Weapon?.UID == Rifle);
            ArmoryItem carbine = screen.ListedGearForTesting.First(e => e.Weapon?.UID == Carbine);
            string[] standard = Teams(screen.Editor);

            list.OnItemClicked(rifle);
            CollectionAssert.AreEqual(standard, Teams(screen.Editor), "a click, which also starts every drag, gives it to nobody");
            list.OnItemDoubleClicked(rifle);
            CollectionAssert.AreEqual(Enumerable.Repeat(Rifle, 3).ToArray(), Teams(screen.Editor), "a double-click gives it to every team");

            MockInput.MousePos = screen.SlotRectForTesting(1, LoadoutKind.Weapons).Center;
            Update();
            list.OnItemClicked(carbine);
            list.OnItemDragged(carbine, DragEvent.Begin, false);
            list.OnItemDragged(carbine, DragEvent.End, true);
            CollectionAssert.AreEqual(new[] { Rifle, Carbine, Rifle }, Teams(screen.Editor), "a drop on a team's weapon slot arms that team");
            Assert.IsNull(screen.HeldGearForTesting, "and leaves nothing on the cursor, as a drag did before (3149)");

            screen.Editor.Design.Armor = new[] { "", "", "Plate" };
            Press(screen.SlotRectForTesting(2, LoadoutKind.Armor).Center, right: true, screen.HandleInput);
            Assert.IsNull(screen.Editor.ItemOf(LoadoutKind.Armor, 2), "a right-click empties an armor slot");
            Press(screen.SlotRectForTesting(1, LoadoutKind.Weapons).Center, right: true, screen.HandleInput);
            Assert.AreEqual(Carbine, screen.Editor.ItemOf(LoadoutKind.Weapons, 1), "but never a weapon slot");

            AssertEqual(6, screen.TeamButtonsForTesting.Count, "each of the three teams has Copy to all and Clear");
            UIButton copySecond = screen.TeamButtonsForTesting[2];
            copySecond.OnClick(copySecond);
            CollectionAssert.AreEqual(Enumerable.Repeat(Carbine, 3).ToArray(), Teams(screen.Editor), "the second team's Copy to all");
            UIButton clearFirst = screen.TeamButtonsForTesting[1];
            clearFirst.OnClick(clearFirst);
            Assert.AreEqual(standard[0], Teams(screen.Editor)[0], "the first team's Clear");

            AssertEqual(3, screen.TeamChecksForTesting.Count, "and a Close in box");
            Assert.IsTrue(screen.TeamChecksForTesting[1].Checked, "checked, as every team closes in at first");
            Press(screen.TeamChecksForTesting[1].Center, right: false, screen.HandleInput);
            Assert.IsFalse(screen.Editor.ClosesIn(1), "unchecking it keeps that team at range");
            Assert.IsTrue(screen.Editor.ClosesIn(0) && screen.Editor.ClosesIn(2), "only that team");

            Assert.IsTrue(screen.Editor.NewDesign(Tank), "setup: a tank design");
            screen.OnDesignChanged();
            AssertEqual(6, screen.TeamButtonsForTesting.Count, "a squad of 3 tanks gets 3 cards");
            AssertEqual(3, screen.TeamChecksForTesting.Count);
        }
        finally
        {
            screen.Dispose();
            UState.Paused = paused;
        }
    }

    static void AssertCategories(ArmoryScreen screen, int tab, params string[] expected)
    {
        screen.SelectGearTabForTesting(tab);
        string[] headers = screen.GearListForTesting.AllEntries.Where(e => e.IsHeader).Select(e => e.HeaderText).ToArray();
        CollectionAssert.AreEqual(expected, headers, $"tab {tab}: its categories, in order (3192)");
        string[] grouped = screen.ListedGearForTesting
            .Select(i => i.Weapon != null ? ArmoryScreen.WeaponCategory(i.Weapon) : ArmoryScreen.PieceCategory(i.Piece)).Distinct().ToArray();
        CollectionAssert.AreEqual(expected, grouped, $"tab {tab}: every item under its own category");
        Assert.IsTrue(screen.GearListForTesting.AllEntries.All(e => e.IsHeader), $"tab {tab}: no item outside a category");
    }

    [TestMethod]
    public void TheArmorysListGroupsItsItemsUnderCategoriesAsTheShipyardDoes()
    {
        bool paused = UState.Paused;
        const string beam = "TEST_TDBeam";
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = beam, Name = beam, DamageAmount = 2f, HitChance = 50f, FireDelay = 1f, GroundMount = GroundMount.Infantry, WeaponType = "Zz Beam",
        });
        foreach (string uid in new[] { "Laser Rifle", "Plasma Thrower", "Rocket Launcher", "Heavy Laser", beam })
            Player.UnlockEmpireGroundWeapon(uid);
        foreach (string uid in new[] { "Flak Vest", "Heavy Plate", "Personal Shield", "Medkit" })
            Player.UnlockEmpireGroundGear(uid);
        var screen = new ArmoryScreen(Universe, null);
        try
        {
            screen.LoadContent();
            Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out Troop marine), "setup: the Space Marine");
            Assert.IsTrue(screen.Editor.NewDesign(marine), "setup: a marine design");
            screen.OnDesignChanged();
            AssertCategories(screen, 0, "Kinetic", "Energy", "Plasma", "Missile", "Zz Beam", "Other");
            AssertCategories(screen, 1, "Armor");
            AssertCategories(screen, 2, "Shields", "Kits");
            Assert.AreEqual("Armor", ArmoryScreen.PieceCategory(ResourceManager.GetGroundGearOrNull("Heavy Plate")), "armor that slows too (3211)");
            Assert.AreEqual("Shields", ArmoryScreen.PieceCategory(new GroundGear { Slot = GearSlot.Equipment, ShieldPowerMax = 1f, HealPerSecond = 1f }),
                            "a piece with a shield and healing goes under its shield");
            Assert.AreEqual("Other", ArmoryScreen.WeaponCategory(ResourceManager.GetGroundWeaponOrNull(Rifle)),
                            "a weapon with no damage type or weapon type, under Other, last, after a mod's own weapon type");

            screen.SelectGearTabForTesting(0);
            screen.GearListForTesting.AllEntries.First(e => e.HeaderText == "Energy").Expand(false);
            screen.SelectGearTabForTesting(1);
            screen.SelectGearTabForTesting(0);
            Assert.IsFalse(screen.GearListForTesting.AllEntries.First(e => e.HeaderText == "Energy").Expanded,
                           "a category the player closed stays closed");
            Assert.IsTrue(screen.GearListForTesting.AllEntries.First(e => e.HeaderText == "Kinetic").Expanded, "the others open");
            screen.SelectGearTabForTesting(3);
            Assert.IsTrue(screen.GearListForTesting.AllEntries.First(e => e.HeaderText == "Energy").Expanded,
                          "and the Buildings tab's Energy, a category of another tab, stays open");

            screen.SelectGearTabForTesting(0);
            ArmoryItem laser = screen.ListedGearForTesting.First(e => e.Weapon?.UID == "Laser Rifle");
            screen.GearListForTesting.OnItemClicked(laser);
            ArmoryItem kinetic = screen.GearListForTesting.AllEntries.First(e => e.HeaderText == "Kinetic");
            screen.GearListForTesting.OnItemClicked(kinetic);
            screen.GearListForTesting.OnItemDragged(kinetic, DragEvent.Begin, false);
            Assert.AreSame(laser, screen.HeldGearForTesting, "clicking or dragging a header keeps the item on the cursor, as in the shipyard");
        }
        finally
        {
            screen.Dispose();
            UState.Paused = paused;
            ResourceManager.RemoveGroundWeaponForTesting(beam);
        }
    }

    [TestMethod]
    public void AnItemClickedInTheListRidesOnTheCursorToEachSlotClickedUntilARightClickLetsItGo()
    {
        bool paused = UState.Paused;
        var screen = new ArmoryScreen(Universe, null);
        try
        {
            screen.LoadContent();
            Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out Troop marine), "setup: the Space Marine");
            Assert.IsTrue(screen.Editor.NewDesign(marine), "setup: a marine design");
            screen.OnDesignChanged();
            ScrollList<ArmoryItem> list = screen.GearListForTesting;
            ArmoryItem carbine = screen.ListedGearForTesting.First(e => e.Weapon?.UID == Carbine);
            string[] standard = Teams(screen.Editor);

            list.OnItemClicked(carbine);
            Assert.AreEqual(Carbine, screen.HeldGearForTesting?.UID, "a click picks the item up (3149)");
            CollectionAssert.AreEqual(standard, Teams(screen.Editor), "and gives it to nobody yet");
            Press(screen.SlotRectForTesting(0, LoadoutKind.Weapons).Center, right: false, screen.HandleInput);
            Press(screen.SlotRectForTesting(2, LoadoutKind.Weapons).Center, right: false, screen.HandleInput);
            CollectionAssert.AreEqual(new[] { Carbine, standard[1], Carbine }, Teams(screen.Editor),
                                      "each team's slot clicked gets it, the item staying on the cursor for the next");

            screen.Editor.Design.Armor = new[] { "", "", "Plate" };
            Press(screen.SlotRectForTesting(2, LoadoutKind.Armor).Center, right: true, screen.HandleInput);
            Assert.IsNull(screen.HeldGearForTesting, "a right-click lets it go");
            Assert.AreEqual("Plate", screen.Editor.ItemOf(LoadoutKind.Armor, 2), "and empties no slot while letting go");
            Press(screen.SlotRectForTesting(1, LoadoutKind.Weapons).Center, right: false, screen.HandleInput);
            Assert.AreEqual(standard[1], Teams(screen.Editor)[1], "with nothing held a click on a slot gives nothing");

            list.OnItemClicked(carbine);
            Press(screen.SwatchRectForTesting(3).Center, right: false, screen.HandleInput);
            Assert.IsNull(screen.HeldGearForTesting, "picking up a color lets the item go");
            list.OnItemClicked(carbine);
            list.OnItemDoubleClicked(carbine);
            Assert.IsNull(screen.HeldGearForTesting, "as does a double-click, which gives it to every team");
            list.OnItemClicked(carbine);
            screen.SelectGearTabForTesting(1);
            Assert.IsNull(screen.HeldGearForTesting, "and another tab of the list");
        }
        finally
        {
            screen.Dispose();
            UState.Paused = paused;
        }
    }

    [TestMethod]
    public void EachCardShowsItsGearPicturesAtModuleScaleAndFitsTheLowestScreen()
    {
        IWeaponTemplate rifle = ResourceManager.GetGroundWeaponOrNull(Rifle);
        IWeaponTemplate cannon = ResourceManager.GetGroundWeaponOrNull(Cannon);
        Assert.AreEqual(new Vector2(144f, 96f), ArmoryScreen.PictureSize(rifle), "an infantry weapon is 3x2 tiles of 48 px (3148)");
        Assert.AreEqual(new Vector2(144f, 144f), ArmoryScreen.PictureSize(cannon), "a vehicle weapon 3x3");
        Assert.AreEqual("(3x2)", ArmoryScreen.PictureSizeText(rifle));
        Assert.AreEqual("(3x3)", ArmoryScreen.PictureSizeText(cannon));

        bool paused = UState.Paused;
        var screen = new ArmoryScreen(Universe, null);
        try
        {
            screen.LoadContent();
            foreach (string body in new[] { "Space Marine", "Spider Tank" })
            {
                Assert.IsTrue(ResourceManager.GetTroopTemplate(body, out Troop troop), $"setup: the {body}");
                Assert.IsTrue(screen.Editor.NewDesign(troop), $"setup: a {body} design");
                screen.OnDesignChanged();
                bool vehicle = troop.IsVehicle;
                RectF weapon = screen.SlotRectForTesting(0, LoadoutKind.Weapons);
                RectF armor = screen.SlotRectForTesting(0, LoadoutKind.Armor);
                RectF gear = screen.SlotRectForTesting(0, LoadoutKind.Gear);
                RectF picture = screen.PictureRectForTesting(0, LoadoutKind.Weapons);
                AssertEqual(0.01f, picture.H + 20f, weapon.H,
                            $"{body}: the weapon slot holds its picture under its title, its name shown when the cursor is on it (3227)");
                RectF armorPicture = screen.PictureRectForTesting(0, LoadoutKind.Armor);
                AssertEqual(0.01f, 1f, armorPicture.W / armorPicture.H, $"{body}: armor and gear are 2x2");
                Assert.IsTrue(armor.Y >= weapon.Bottom && gear.Y >= armor.Bottom, $"{body}: the slots never overlap");
                AssertEqual(0.01f, vehicle ? 1f : 1.5f, picture.W / picture.H, $"{body}: a card too narrow shrinks the picture, never stretches it");
                Assert.IsTrue(picture.X >= weapon.X && picture.Right <= weapon.Right && picture.Y >= weapon.Y && picture.Bottom <= weapon.Bottom,
                              $"{body}: and keeps it inside its slot");
                RectF table = screen.TeamTableFrameForTesting;
                Assert.IsTrue(screen.CardRectForTesting(0).Bottom <= table.Y && table.Bottom + 40f <= 1050f - 70f,
                              $"{body}: the cards, the team table under them and the hint fit a 1050 px screen");
            }
            Tank.Soldiers = 1;
            Assert.IsTrue(screen.Editor.NewDesign(Tank), "setup: a lone tank's design");
            screen.OnDesignChanged();
            Assert.AreEqual(new Vector2(144f, 144f), screen.PictureRectForTesting(0, LoadoutKind.Weapons).Size,
                            "a card wide enough shows its picture full size");
        }
        finally
        {
            screen.Dispose();
            UState.Paused = paused;
        }
    }

    ArmoryScreen TankScreen()
    {
        var screen = new ArmoryScreen(Universe, null);
        screen.LoadContent();
        Assert.IsTrue(screen.Editor.NewDesign(Tank), "setup: a tank design");
        screen.OnDesignChanged();
        return screen;
    }

    void DropOn(ArmoryScreen screen, Vector2 at, string weapon)
    {
        ArmoryItem item = screen.ListedGearForTesting.First(e => e.Weapon?.UID == weapon);
        MockInput.MousePos = at;
        Update();
        screen.GearListForTesting.OnItemClicked(item);
        screen.GearListForTesting.OnItemDragged(item, DragEvent.Begin, false);
        screen.GearListForTesting.OnItemDragged(item, DragEvent.End, true);
    }

    [TestMethod]
    public void AVehiclesWeaponSlotsGoThreeToALineAShortLastLineCenteredAndADropFillsTheSlotItLandsOn()
    {
        Tank.WeaponSlots = 4;
        Tank.GearSlots = 2;
        bool paused = UState.Paused;
        ArmoryScreen screen = TankScreen();
        try
        {
            RectF card = screen.CardRectForTesting(0);
            RectF first = screen.SlotRectForTesting(0, LoadoutKind.Weapons, 0);
            RectF second = screen.SlotRectForTesting(0, LoadoutKind.Weapons, 1);
            RectF third = screen.SlotRectForTesting(0, LoadoutKind.Weapons, 2);
            RectF fourth = screen.SlotRectForTesting(0, LoadoutKind.Weapons, 3);
            Assert.IsTrue(first.Y == third.Y && second.X >= first.Right && third.X >= second.Right, "three weapon slots share a line (3225)");
            Assert.IsTrue(fourth.Y >= first.Bottom, "a fourth goes on the next line");
            AssertEqual(0.5f, card.CenterX, fourth.CenterX, "centered");
            RectF armor = screen.SlotRectForTesting(0, LoadoutKind.Armor);
            RectF gear = screen.SlotRectForTesting(0, LoadoutKind.Gear, 0);
            RectF otherGear = screen.SlotRectForTesting(0, LoadoutKind.Gear, 1);
            Assert.IsTrue(armor.Y >= fourth.Bottom && gear.Y >= armor.Bottom && gear.Y == otherGear.Y,
                          "then the armor, then both gear slots on one line");
            RectF picture = screen.PictureRectForTesting(0, LoadoutKind.Weapons, 1);
            AssertEqual(0.01f, 1f, picture.W / picture.H, "a 3x3 weapon keeps its shape in a third-width slot");
            Assert.IsTrue(picture.X >= second.X && picture.Right <= second.Right && picture.Bottom <= second.Bottom, "inside its slot");

            Assert.IsFalse(screen.SlotsLitForTesting(LoadoutKind.Weapons), "setup: nothing on the cursor, no slot lit");
            screen.GearListForTesting.OnItemClicked(screen.ListedGearForTesting.First(e => e.Weapon?.UID == Cannon));
            Assert.IsTrue(screen.SlotsLitForTesting(LoadoutKind.Weapons), "a weapon on the cursor lights every weapon slot green (3228)");
            Assert.IsFalse(screen.SlotsLitForTesting(LoadoutKind.Armor) || screen.SlotsLitForTesting(LoadoutKind.Gear),
                           "but not the armor or gear slots");
            Press(screen.SlotRectForTesting(0, LoadoutKind.Weapons, 0).Center, right: true, screen.HandleInput);
            Assert.IsFalse(screen.SlotsLitForTesting(LoadoutKind.Weapons), "and lets go of them when it is let go");

            DropOn(screen, screen.SlotRectForTesting(1, LoadoutKind.Weapons, 2).Center, Cannon);
            Assert.AreEqual(Cannon, screen.Editor.ItemOf(LoadoutKind.Weapons, 1, 2), "a drop fills the slot it lands on");
            Press(screen.SlotRectForTesting(1, LoadoutKind.Weapons, 2).Center, right: true, screen.HandleInput);
            Assert.IsNull(screen.Editor.ItemOf(LoadoutKind.Weapons, 1, 2), "a right-click empties an extra weapon slot");
        }
        finally
        {
            screen.Dispose();
            UState.Paused = paused;
        }
    }

    [TestMethod]
    public void ACardWithSixWeaponAndFourGearSlotsStillFitsTheLowestScreen()
    {
        Tank.WeaponSlots = 6;
        Tank.GearSlots = 4;
        Tank.Soldiers = 1;
        bool paused = UState.Paused;
        ArmoryScreen screen = TankScreen();
        try
        {
            screen.SetCardsAreaForTesting(new RectF(335f, 150f, 1010f, 830f));
            RectF card = screen.CardRectForTesting(0);
            Assert.IsTrue(screen.CardScaleForTesting < 1f,
                          "at 1680 x 1050 a lone tank's wide card is too tall at full size, so its pictures shrink (3225)");
            RectF table = screen.TeamTableFrameForTesting;
            Assert.IsTrue(card.Bottom <= table.Y && table.Bottom + 40f <= screen.CardsAreaForTesting.Bottom,
                          "until the card, the team table and the hint fit the screen");
            RectF firstGear = screen.SlotRectForTesting(0, LoadoutKind.Gear, 0);
            RectF lastGear = screen.SlotRectForTesting(0, LoadoutKind.Gear, 3);
            Assert.IsTrue(lastGear.Y == firstGear.Y && lastGear.X > firstGear.Right,
                          "all four gear slots share one line, a 2x2 picture being smaller (3225)");
            Assert.IsTrue(lastGear.Right <= card.Right && lastGear.Bottom <= card.Bottom, "every slot inside the card");
            RectF fourthWeapon = screen.SlotRectForTesting(0, LoadoutKind.Weapons, 3);
            Assert.IsTrue(fourthWeapon.Y > screen.SlotRectForTesting(0, LoadoutKind.Weapons, 2).Y
                          && screen.SlotRectForTesting(0, LoadoutKind.Weapons, 5).Y == fourthWeapon.Y,
                          "while weapon slots go three to a line, six on two lines");
            RectF picture = screen.PictureRectForTesting(0, LoadoutKind.Weapons, 5);
            AssertEqual(0.01f, 1f, picture.W / picture.H, "each picture keeps its shape");
        }
        finally
        {
            screen.Dispose();
            UState.Paused = paused;
        }
    }

    [TestMethod]
    public void MoreThanFiveTeamsScrollALineOfFiveAtATime()
    {
        Tank.Soldiers = 12;
        bool paused = UState.Paused;
        ArmoryScreen screen = TankScreen();
        try
        {
            Assert.IsTrue(screen.CardsScrollForTesting, "twelve teams need more lines than fit (3226)");
            Assert.IsTrue(screen.CardShownForTesting(0) && screen.CardShownForTesting(4) && !screen.CardShownForTesting(5),
                          "the first line shows teams 1 to 5");
            AssertEqual(0.5f, screen.CardRectForTesting(0).Y, screen.CardRectForTesting(4).Y, "five to a line");
            AssertEqual(10, screen.TeamButtonsForTesting.Count, "only the cards shown have their buttons");

            MockInput.MousePos = screen.CardRectForTesting(0).Center;
            Update();
            MockInput.ScrollWheel -= 120;
            Update();
            screen.HandleInput(Universe.Input);
            Assert.IsTrue(screen.CardShownForTesting(5) && screen.CardShownForTesting(9) && !screen.CardShownForTesting(0),
                          "the wheel scrolls a line down");
            AssertEqual(0.5f, screen.CardRectForTesting(0 + 5).Y, screen.CardsAreaForTesting.Y, "the second line now at the top");

            DropOn(screen, screen.SlotRectForTesting(6, LoadoutKind.Weapons).Center, Cannon);
            Assert.AreEqual(Cannon, screen.Editor.ItemOf(LoadoutKind.Weapons, 6), "a drop on a card scrolled to arms that team");
            Assert.AreNotEqual(Cannon, screen.Editor.ItemOf(LoadoutKind.Weapons, 1), "not the one that was there before");
        }
        finally
        {
            MockInput.ScrollWheel = 0;
            screen.Dispose();
            UState.Paused = paused;
        }
    }

    [TestMethod]
    public void TheTeamTableShowsEachTeamsStatsFromItsLoadoutAndTheyAddUpToTheSquads()
    {
        Player.UnlockEmpireGroundGear("Jump Jets");
        Player.UnlockEmpireGroundGear("Medkit");
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out Troop marine), "setup: the Space Marine");
        int soldiers = marine.Soldiers;
        bool paused = UState.Paused;
        ArmoryScreen screen = null;
        try
        {
            marine.Soldiers = 16;
            screen = new ArmoryScreen(Universe, null);
            screen.LoadContent();
            TroopDesignEditor editor = screen.Editor;
            Assert.IsTrue(editor.NewDesign(marine) && editor.PutAll(LoadoutKind.Weapons, Rifle) && editor.Put(LoadoutKind.Weapons, 1, Carbine)
                          && editor.Put(LoadoutKind.Gear, 2, "Jump Jets") && editor.Put(LoadoutKind.Gear, 3, "Medkit"),
                          "setup: 16 soldiers in four teams, rifles, a carbine team, a Jump Jets team and a Medkit team");
            screen.OnDesignChanged();

            TroopDesignEditor.TeamStats rifles = editor.StatsOf(0);
            TroopDesignEditor.TeamStats carbines = editor.StatsOf(1);
            TroopDesignEditor.TeamStats jets = editor.StatsOf(2);
            TroopDesignEditor.TeamStats medics = editor.StatsOf(3);
            AssertEqual(0.01f, rifles.Speed + ResourceManager.GetGroundGearOrNull("Jump Jets").GroundSpeed, jets.Speed,
                        "Jump Jets make their own team faster (3250, 3277)");
            AssertEqual(0.0001f, 4f * ResourceManager.GetGroundGearOrNull("Medkit").HealPerSecond, medics.Healing,
                        "the Medkit team heals by its four kits");
            Assert.AreEqual(0f, rifles.Healing, "a team without kits heals nothing");
            Assert.AreEqual(Carbine, carbines.Weapon?.UID, "a team shows its own weapon's range");
            AssertEqual(0.01f, 4f * (5f - 4f) * marine.SoldierShare * Player.TroopCostModifier, rifles.Cost - carbines.Cost,
                        "a team's cost counts its own weapon");

            float cost = 0f, dps = 0f;
            for (int f = 0; f < editor.Figures; ++f)
            {
                cost += editor.StatsOf(f).Cost;
                dps += editor.StatsOf(f).DamagePerSecond;
            }
            AssertEqual(0.01f, editor.Cost, cost, "the teams' costs add up to the squad's");
            AssertEqual(0.001f, editor.Squad.GroundDamagePerSecond(Player), dps, "and their damage to its damage per second");
            Assert.IsTrue(rifles.DamagePerSecond > 0f && rifles.DamagePerSecond < dps, "each team counting only its own");

            AssertEqual(editor.Figures, screen.TeamTableForTesting.NumEntries, "the table under the cards has a row for every team");
            RectF table = screen.TeamTableFrameForTesting;
            Assert.IsTrue(table.Y >= screen.CardRectForTesting(0).Bottom && table.Bottom <= screen.CardsAreaForTesting.Bottom,
                          "under the cards, on the screen");

            marine.Soldiers = 18;
            Assert.IsTrue(editor.NewDesign(marine), "setup: 18 soldiers, so a last team of 2");
            screen.OnDesignChanged();
            cost = 0f;
            for (int f = 0; f < editor.Figures; ++f)
                cost += editor.StatsOf(f).Cost;
            AssertEqual(0.01f, editor.Cost, cost, "a smaller last team's cost still adds up to the squad's");
            AssertEqual(0.01f, editor.StatsOf(0).Cost / 2f, editor.StatsOf(4).Cost, "the last team, of 2, costs half one of 4");
        }
        finally
        {
            marine.Soldiers = soldiers;
            screen?.Dispose();
            UState.Paused = paused;
        }
    }

    [TestMethod]
    public void TheTeamTableShowsFiveRowsAndTheWheelOverItScrollsTheRest()
    {
        Tank.Soldiers = 12;
        bool paused = UState.Paused;
        ArmoryScreen screen = TankScreen();
        try
        {
            Tank.Soldiers = 5;
            Assert.IsTrue(screen.Editor.NewDesign(Tank), "setup: five vehicles");
            screen.OnDesignChanged();
            float fiveRows = screen.TeamTableFrameForTesting.H;
            Tank.Soldiers = 12;
            Assert.IsTrue(screen.Editor.NewDesign(Tank), "setup: twelve vehicles");
            screen.OnDesignChanged();
            ScrollList<TeamStatsItem> table = screen.TeamTableForTesting;
            AssertEqual(12, table.NumEntries, "a row for each of twelve vehicles (3277)");
            AssertEqual(0.01f, fiveRows, screen.TeamTableFrameForTesting.H, "in a table no taller than five rows");
            screen.Update(1f / 60f);
            AssertEqual(0, table.ItemAtTop.Figure, "starting from the first");

            MockInput.MousePos = screen.TeamTableFrameForTesting.Center;
            Update();
            MockInput.ScrollWheel -= 120;
            Update();
            screen.HandleInput(Universe.Input);
            screen.Update(1f / 60f);
            Assert.IsTrue(table.ItemAtTop.Figure > 0, "five rows show, and the wheel over the table scrolls to the rest");
            Assert.IsTrue(screen.CardShownForTesting(0), "leaving the cards where they were");
        }
        finally
        {
            MockInput.ScrollWheel = 0;
            screen.Dispose();
            UState.Paused = paused;
        }
    }

    [TestMethod]
    public void TheArmoryOpensOnADesignOfThePlayersFirstBody()
    {
        bool paused = UState.Paused;
        var screen = new ArmoryScreen(Universe, null);
        try
        {
            screen.LoadContent();
            Assert.IsNotNull(screen.Editor.Design, "it lays itself out on a design of the player's first body");
            Assert.AreEqual(Player.GetUnlockedTroops().First(t => ResourceManager.PremadeTroopDesign(t.Name) != null).Name,
                            screen.Editor.Body.Name);
            var groups = screen.BodyListForTesting.AllEntries;
            CollectionAssert.AreEqual(new[] { "Infantry", "Vehicles" }, groups.Select(g => g.HeaderText).ToArray(), "the bodies in their groups");
            Assert.IsTrue(groups.All(g => g.NumSubItems > 0), "each group lists its bodies");
        }
        finally
        {
            screen.Dispose();
            UState.Paused = paused;
        }
    }

    [TestMethod]
    public void ADesignerOpenedFromAnotherTakesItsPauseSoTheUniverseStaysPaused()
    {
        UState.Paused = false;
        var first = new ArmoryScreen(Universe, null);
        Assert.IsTrue(UState.Paused, "setup: opening a designer pauses the universe");
        var second = new ArmoryScreen(Universe, null);
        second.TakePauseFrom(first);

        first.ExitScreen();
        Assert.IsTrue(UState.Paused, "the first one leaving keeps it paused");
        second.ExitScreen();
        Assert.IsFalse(UState.Paused, "the one that took the pause gives it back");
        first.Dispose();
        second.Dispose();
    }

    [TestMethod]
    public void EditingTheirOwnDesignKeepsItsNameAndSavingItStoresIt()
    {
        TroopDesignEditor editor = EditMarines();
        editor.Put(LoadoutKind.Weapons, 1, Rifle);
        editor.SetName("TEST_Mine");
        editor.SetColor(1, new Color(60, 100, 220));
        editor.SetDefault(true);

        Assert.IsTrue(editor.Save(), "the design saves");
        Assert.IsFalse(editor.Changed, "and has nothing left to save");
        Assert.IsTrue(ResourceManager.GetTroopDesign("TEST_Mine", out TroopDesign saved) && saved.IsPlayerDesign);
        Assert.IsTrue(saved.IsDefault && saved.ColorOf(1) == new Color(60, 100, 220) && saved.ColorOf(0) == null,
                      "with its second team's color and its default box");

        var again = new TroopDesignEditor(Player);
        Assert.IsTrue(again.Edit(saved));
        Assert.AreEqual("TEST_Mine", again.Design.Name, "the player's own design keeps its name, so saving replaces it");
        Assert.AreEqual(Rifle, again.Design.WeaponOf(1), "and its teams' weapons");
    }
}
