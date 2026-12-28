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
/// name. Each team (a fireteam of 4 soldiers, or one vehicle) carries a weapon and wears pieces, armor among them, in its
/// equipment slots: an item clicked in the list rides on the cursor and goes to each team's slot clicked until a
/// right-click lets it go, an item dropped on a team's slot goes to that team, a double-click gives it to every team,
/// Copy to all gives every team one team's loadout, Clear gives a team its standard loadout back, and a right-click
/// empties an equipment slot but never a weapon. The squad it shows is built and priced team by team, and each team's card is framed as the screen's
/// panels are, with its name in the frame's tab, and shows its slots as bare picture boxes that name their kind while
/// empty, and its own stats under them, with a line above its slots, one above and one under its stats and one
/// between their two columns. With no body to design the screen shows only a note, and leaving it for another screen
/// hands that screen its pause.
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
    readonly int TankWeaponSlots, TankGearSlots, TankTeams;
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
        TankTeams = Tank.TeamCount;
        Editor = new TroopDesignEditor(Player);
    }

    [TestCleanup]
    public void RestoreContent()
    {
        Tank.WeaponSlots = TankWeaponSlots;
        Tank.GearSlots = TankGearSlots;
        Tank.TeamCount = TankTeams;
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
            UID = uid, Name = uid, GroundDamageSoft = 2f, GroundDamageHard = 2f, HitChance = 50f, FireDelay = 1f, GroundEffectiveRange = 20f, GroundMaxRange = 40f,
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
        string[] vehicle = { "Autocannon", "Heavy Laser", "Mass Driver", "Remnant Pulse Cannon", "Photon Cannon",
                             "Hypervelocity Cannon", "Polaron Cannon" };
        foreach (IWeaponTemplate w in ResourceManager.GroundWeapons.Where(w => !w.UID.StartsWith("TEST_")))
        {
            GroundMount expected = w.UID is "Plasma Cannon" or "Basic Cannon" ? GroundMount.GroundVehicle
                                 : w.UID == "Multibarrel Cannon" ? GroundMount.Airborne
                                 : vehicle.Contains(w.UID) ? GroundMount.Vehicle : GroundMount.Infantry;
            Assert.AreEqual(expected, w.GroundMount, $"{w.UID}: rifles, throwers, launchers and the creatures' own are infantry's (I), "
                                                     + "cannons vehicles' (VA), the Plasma Cannon ground vehicles' (V), the Basic "
                                                     + "Cannon combat buildings fire by default V and the Multibarrel Cannon "
                                                     + "airborne vehicles' (A) (3062 A, 3485, 3506, 3509, 3516)");
        }
        AssertEqual(Directory.GetFiles("Content/GroundWeapons", "*.xml").Length, ResourceManager.GroundWeapons.Count(w => !w.UID.StartsWith("TEST_")),
                    "every vanilla ground weapon file names its class, so none is left out (3150)");

        AssertEqual(28, ResourceManager.TroopTypes.Count, "every vanilla troop keeps its premade design, so none is left out");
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
        AssertEqual(0.001f, cannon.GroundCost * Player.TroopCostModifier, tanks.ActualItemCost(cannon),
                    "a weapon's price is for each slot it fills, each vehicle paying in full (3219, 3471)");
    }

    [TestMethod]
    public void AGroundWeaponNamingNoClassIsLeftOutSoADesignCarryingItFailsToLoad()
    {
        const string noClass = "TEST_TDNoClass";
        var weapon = new WeaponTemplate
        {
            UID = noClass, Name = noClass, GroundDamageSoft = 2f, GroundDamageHard = 2f, HitChance = 50f, FireDelay = 1f, GroundEffectiveRange = 20f, GroundMaxRange = 40f,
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
            UID = uid, Name = uid, GroundDamageSoft = 2f, GroundDamageHard = 2f, HitChance = 50f, FireDelay = 1f, GroundMount = GroundMount.Infantry, GroundPicture = picture,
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
        foreach (string weapon in new[] { "Autocannon", "Mass Driver", "Heavy Laser", "Multibarrel Cannon", "Photon Cannon",
                                          "Plasma Cannon", "Hypervelocity Cannon", "Polaron Cannon", "Remnant Pulse Cannon",
                                          "Basic Cannon" })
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
        Assert.IsFalse(Player.IsGroundWeaponAvailableForDesigns("Wyvern Talons"), "a creature brings its own weapons to no design (3485)");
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
        Assert.IsFalse(editor.SetColor(Color.Red) || editor.PutAll(LoadoutKind.Weapons, Rifle) || editor.Put(LoadoutKind.Weapons, 0, Rifle)
                       || editor.Remove(LoadoutKind.Gear, 0) || editor.CopyToAll(0) || editor.Clear(0) || editor.Save() || editor.IsValid,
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
        AssertEqual(0.001f, before + 4 * (5f - basic) * editor.Cost / editor.Squad.BaseCost, editor.Cost,
                    "and the squad pays for four rifles, each soldier in full (3471)");
        float modifier = (1 + Player.DifficultyModifiers.TroopCostMod) * Player.Universe.ProductionPace;
        AssertEqual(0.001f, 5f * modifier, editor.ActualItemCost(ResourceManager.GetGroundWeaponOrNull(Rifle)),
                    "the gear list prices a rifle for one soldier, in full");

        Assert.IsTrue(editor.PutAll(LoadoutKind.Weapons, Carbine), "a double-click gives a weapon to every team");
        CollectionAssert.AreEqual(Enumerable.Repeat(Carbine, 3).ToArray(), Teams(editor));
        Assert.IsFalse(editor.Put(LoadoutKind.Weapons, 0, Cannon), "not a weapon the body cannot carry");
        Assert.IsFalse(editor.Put(LoadoutKind.Gear, 0, Rifle), "nor a weapon in an equipment slot");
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

        editor.Design.Gear = new[] { "", "Plate", "" };
        Assert.IsTrue(editor.SetClosesIn(1, false), "the second team keeps its range");
        Assert.IsTrue(editor.CopyToAll(1), "the second team's loadout copied");
        Assert.IsTrue(Enumerable.Range(0, 3).All(f => editor.ItemOf(LoadoutKind.Gear, f) == "Plate" && !editor.ClosesIn(f)),
                      "every team wears its armor and keeps its range");
        Assert.IsTrue(editor.Clear(2), "the third team cleared");
        Assert.IsNull(editor.ItemOf(LoadoutKind.Gear, 2), "Clear takes its armor off");
        Assert.IsTrue(editor.ClosesIn(2) && !editor.ClosesIn(1), "and has it close in again, as its body's standard loadout does");

        editor.Design.Gear = new[] { "", "Plate", "" };
        Assert.IsTrue(editor.Remove(LoadoutKind.Gear, 1), "an equipment slot is emptied");
        Assert.IsNull(editor.ItemOf(LoadoutKind.Gear, 1));
        Assert.IsFalse(editor.Remove(LoadoutKind.Gear, 1), "and then has nothing to empty");
        Assert.IsFalse(editor.Remove(LoadoutKind.Weapons, 1), "a weapon slot is never emptied");
        Assert.IsFalse(editor.CopyToAll(3) || editor.Clear(-1), "nor is a team outside the squad touched");
        Assert.IsTrue(editor.IsValid, "the design stays valid throughout");
    }

    void Update() => Universe.Input.Update(new UpdateTimes(1 / 60f, 0f));

    [TestMethod]
    public void AClickOnASwatchColorsTheWholeSquadAndCopyToAllAndClearLeaveItsColor()
    {
        bool paused = UState.Paused;
        var screen = new ArmoryScreen(Universe, null);
        try
        {
            screen.LoadContent();
            Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out Troop marine), "setup: the Space Marine");
            Assert.IsTrue(screen.Editor.NewDesign(marine), "setup: a marine design");
            screen.OnDesignChanged();
            Assert.IsNull(screen.Editor.Design.SquadColor, "a new design starts on Original");
            Assert.IsTrue(screen.SwatchChosenForTesting(0), "with the Original swatch framed");
            var orange = new Color(235, 125, 40);

            Press(screen.SwatchRectForTesting(3).Center, right: false, screen.HandleInput);
            Assert.AreEqual(orange, screen.Editor.Design.SquadColor, "a click on a swatch colors the squad (3347)");
            Assert.IsTrue(screen.Editor.Changed, "a change to save");
            Assert.IsTrue(screen.SwatchChosenForTesting(3) && !screen.SwatchChosenForTesting(0), "and frames that swatch in place of Original");

            Press(screen.SwatchRectForTesting(1).Center, right: false, screen.HandleInput);
            Assert.AreEqual(TroopDesign.OwnersColor, screen.Editor.Design.SquadColor, "the empire's swatch gives it the empire's color");

            UIButton copySecond = screen.TeamButtonsForTesting[2];
            copySecond.OnClick(copySecond);
            UIButton clearFirst = screen.TeamButtonsForTesting[1];
            clearFirst.OnClick(clearFirst);
            Assert.AreEqual(TroopDesign.OwnersColor, screen.Editor.Design.SquadColor, "Copy to all and Clear leave the squad's color");

            Press(screen.SwatchRectForTesting(0).Center, right: false, screen.HandleInput);
            Assert.IsNull(screen.Editor.Design.SquadColor, "and the Original swatch gives back the art's own colors");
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
    public void AClickPicksAnItemUpADoubleClickArmsEveryTeamAClickOnASlotArmsThatTeamAndEachTeamHasItsButtons()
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
            CollectionAssert.AreEqual(standard, Teams(screen.Editor), "a click picks it up and gives it to nobody");
            list.OnItemDoubleClicked(rifle);
            CollectionAssert.AreEqual(Enumerable.Repeat(Rifle, 3).ToArray(), Teams(screen.Editor), "a double-click gives it to every team");

            Assert.IsFalse(list.EnableDragOutEvents, "an item is never dragged out of the list (3369)");
            list.OnItemClicked(carbine);
            Press(screen.SlotRectForTesting(1, LoadoutKind.Weapons).Center, right: false, screen.HandleInput);
            CollectionAssert.AreEqual(new[] { Rifle, Carbine, Rifle }, Teams(screen.Editor), "a click on a team's weapon slot with it picked up arms that team");
            Assert.AreSame(carbine, screen.HeldGearForTesting, "and it stays on the cursor for the next team (3149)");
            Press(new Vector2(2f, 2f), right: true, screen.HandleInput);
            Assert.IsNull(screen.HeldGearForTesting, "until a right-click lets it go");

            screen.Editor.Design.Gear = new[] { "", "", "Plate" };
            Press(screen.SlotRectForTesting(2, LoadoutKind.Gear).Center, right: true, screen.HandleInput);
            Assert.IsNull(screen.Editor.ItemOf(LoadoutKind.Gear, 2), "a right-click empties an equipment slot");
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
            UID = beam, Name = beam, GroundDamageSoft = 2f, GroundDamageHard = 2f, HitChance = 50f, FireDelay = 1f, GroundMount = GroundMount.Infantry, WeaponType = "Zz Beam",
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
            AssertCategories(screen, 1, "Armor", "Shields", "Kits");
            Assert.AreEqual("Armor", ArmoryScreen.PieceCategory(ResourceManager.GetGroundGearOrNull("Heavy Plate")), "armor that slows too (3211)");
            Assert.AreEqual("Shields", ArmoryScreen.PieceCategory(new GroundGear { Group = GroundGear.ShieldGroup, ShieldPowerMax = 1f, HealPerSecond = 1f }),
                            "a piece of the Shield group goes under Shields, though it heals too (3479)");
            Assert.AreEqual("Other", ArmoryScreen.WeaponCategory(ResourceManager.GetGroundWeaponOrNull(Rifle)),
                            "a weapon with no damage type or weapon type, under Other, last, after a mod's own weapon type");

            screen.SelectGearTabForTesting(0);
            screen.GearListForTesting.AllEntries.First(e => e.HeaderText == "Energy").Expand(false);
            screen.SelectGearTabForTesting(1);
            screen.SelectGearTabForTesting(0);
            Assert.IsFalse(screen.GearListForTesting.AllEntries.First(e => e.HeaderText == "Energy").Expanded,
                           "a category the player closed stays closed");
            Assert.IsTrue(screen.GearListForTesting.AllEntries.First(e => e.HeaderText == "Kinetic").Expanded, "the others open");

            screen.SelectGearTabForTesting(0);
            ArmoryItem laser = screen.ListedGearForTesting.First(e => e.Weapon?.UID == "Laser Rifle");
            screen.GearListForTesting.OnItemClicked(laser);
            ArmoryItem kinetic = screen.GearListForTesting.AllEntries.First(e => e.HeaderText == "Kinetic");
            screen.GearListForTesting.OnItemClicked(kinetic);
            Assert.AreSame(laser, screen.HeldGearForTesting, "clicking a header keeps the item on the cursor, as in the shipyard");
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

            screen.Editor.Design.Gear = new[] { "", "", "Plate" };
            Press(screen.SlotRectForTesting(2, LoadoutKind.Gear).Center, right: true, screen.HandleInput);
            Assert.IsNull(screen.HeldGearForTesting, "a right-click lets it go");
            Assert.AreEqual("Plate", screen.Editor.ItemOf(LoadoutKind.Gear, 2), "and empties no slot while letting go");
            Press(screen.SlotRectForTesting(1, LoadoutKind.Weapons).Center, right: false, screen.HandleInput);
            Assert.AreEqual(standard[1], Teams(screen.Editor)[1], "with nothing held a click on a slot gives nothing");

            list.OnItemClicked(carbine);
            Press(screen.SwatchRectForTesting(3).Center, right: false, screen.HandleInput);
            Assert.IsNull(screen.HeldGearForTesting, "a click on a color lets the item go");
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
        Game.SetVirtualScreen(1680, 1050); // the lowest screen the layout is made for, whatever window the tests run in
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
                RectF gear = screen.SlotRectForTesting(0, LoadoutKind.Gear, 0);
                RectF second = screen.SlotRectForTesting(0, LoadoutKind.Gear, 1);
                AssertEqual(0.01f, vehicle ? 1f : 1.5f, weapon.W / weapon.H,
                            $"{body}: a weapon slot is its picture's box alone, with no wider frame or title around it (3344); a card too narrow shrinks the picture, never stretches it");
                AssertEqual(0.01f, 1f, gear.W / gear.H, $"{body}: armor and gear are 2x2");
                AssertEqual(0.01f, 1f, second.W / second.H, $"{body}: in every equipment slot");
                Assert.IsTrue(gear.Y >= weapon.Bottom && second.Y == gear.Y && second.X >= gear.Right, $"{body}: the slots never overlap");
                RectF card = screen.CardRectForTesting(0);
                Assert.IsTrue(weapon.X >= card.X && weapon.Right <= card.Right, $"{body}: and stay inside the card");
                Assert.IsTrue(card.Bottom <= 1050f - 70f, $"{body}: the cards fit a 1050 px screen");
            }
            Tank.TeamCount = 1;
            Assert.IsTrue(screen.Editor.NewDesign(Tank), "setup: a lone tank's design");
            screen.OnDesignChanged();
            Assert.AreEqual(new Vector2(144f, 144f), screen.SlotRectForTesting(0, LoadoutKind.Weapons).Size,
                            "a card wide enough shows its picture full size");
        }
        finally
        {
            screen.Dispose();
            UState.Paused = paused;
            Game.RestoreScreen();
        }
    }

    [TestMethod]
    public void AVehiclesCardDrawsItFromItsLargeFramesAndOneWithoutThemAtUpToTwiceItsFrames()
    {
        bool paused = UState.Paused;
        var screen = new ArmoryScreen(Universe, null);
        try
        {
            screen.LoadContent();
            var room = new RectF(0f, 0f, 600f, 300f);
            Troop gunship = ResourceManager.CreateTroop("Federation Gunship", Player);
            SubTexture frame = gunship.UnitFrame(UState, 0f);
            ArmoryScreen.VehicleLook large = screen.LookOfVehicle(gunship, room, 0f, Color.Orange);
            AssertEqual(2 * frame.Width, large.Frame.Width, "a vehicle with large frames is drawn from them, twice its frames' size (3351)");
            Assert.IsTrue(large.Paint != null && large.Paint.Width == large.Frame.Width, "and painted from them");
            Assert.IsTrue(large.Solid.Width < large.Frame.Width && large.Solid.Height < large.Frame.Height, "cut to its solid pixels");
            Troop kite = ResourceManager.CreateTroop("Kulrathi Kite Gunship", Player);
            Rectangle kiteSolid = screen.LookOfVehicle(kite, room, 0f, null).Solid;
            bool differ = false;
            Rectangle firstSolid = SolidPixels("Textures/" + kite.LargeFramePath(0.125f));
            for (int i = 0; i < 4; ++i)
            {
                Rectangle solid = SolidPixels("Textures/" + kite.LargeFramePath((i + 0.5f) / 4f));
                differ |= !solid.Equals(firstSolid);
                Assert.IsTrue(solid.X >= kiteSolid.X && solid.Y >= kiteSolid.Y && solid.Right <= kiteSolid.Right
                              && solid.Bottom <= kiteSolid.Bottom, $"the solid pixels hold every idle frame's, frame {i + 1}'s too");
            }
            Assert.IsTrue(differ, "setup: the kite gunship's frames differ in outline");
            AssertEqual(0.5f, large.Solid.Width, large.Drawn.W, "at their own size where there is room, never stretched");
            ArmoryScreen.VehicleLook narrow = screen.LookOfVehicle(gunship, new RectF(0f, 0f, 60f, 104f), 0f, null);
            AssertEqual(0.5f, 60f, narrow.Drawn.W, "shrunk to fit a narrower card");
            Assert.IsNull(narrow.Paint, "and with no paint for a squad on Original");

            ArmoryScreen.VehicleLook small = screen.LookOfVehicle(Tank, room, 0f, null);
            AssertEqual(Tank.UnitFrame(UState, 0f).Width, small.Frame.Width, "a vehicle without large frames is drawn from its frames");
            AssertEqual(0.5f, 2f * small.Solid.Width, small.Drawn.W, "at up to twice their size");
            bool offAtlasCorner = false;
            for (int i = 0; i < 4; ++i)
            {
                ArmoryScreen.VehicleLook look = screen.LookOfVehicle(Tank, room, (i + 0.5f) / 4f, null);
                Rectangle sub = look.Frame.Rect;
                offAtlasCorner |= sub.X > 0 || sub.Y > 0;
                Assert.IsTrue(look.Source.X >= sub.X && look.Source.Y >= sub.Y && look.Source.Right <= sub.Right && look.Source.Bottom <= sub.Bottom,
                              $"frame {i + 1}: its solid pixels taken from its own place in the frames' atlas");
            }
            Assert.IsTrue(offAtlasCorner, "setup: a frame away from the atlas's corner");
            Assert.AreSame(Fonts.Arial12Bold, ArmoryScreen.SlotTitleFont("Weapon", 200f), "an empty slot's name in bold (3352)");
            Assert.AreSame(Fonts.Arial8Bold, ArmoryScreen.SlotTitleFont("Weapon", 30f), "and in the small bold print where it does not fit (3349)");
        }
        finally
        {
            screen.Dispose();
            UState.Paused = paused;
        }
    }

    static Rectangle SolidPixels(string picture)
    {
        Color[] pixels = TroopPaint.LoadPixels(picture, out int width, out int height);
        Assert.IsNotNull(pixels, $"setup: {picture} reads");
        int left = width, top = height, right = -1, bottom = -1;
        for (int y = 0; y < height; ++y)
            for (int x = 0; x < width; ++x)
                if (pixels[y * width + x].A > 16)
                {
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y);
                }
        return new Rectangle(left, top, right - left + 1, bottom - top + 1);
    }

    ArmoryScreen TankScreen()
    {
        var screen = new ArmoryScreen(Universe, null);
        screen.LoadContent();
        Assert.IsTrue(screen.Editor.NewDesign(Tank), "setup: a tank design");
        screen.OnDesignChanged();
        return screen;
    }

    void PlaceOn(ArmoryScreen screen, Vector2 at, string weapon)
    {
        screen.GearListForTesting.OnItemClicked(screen.ListedGearForTesting.First(e => e.Weapon?.UID == weapon));
        Press(at, right: false, screen.HandleInput);
        Press(new Vector2(2f, 2f), right: true, screen.HandleInput);
    }

    [TestMethod]
    public void AVehiclesWeaponSlotsGoThreeToALineAShortLastLineCenteredAndAClickFillsTheSlotClicked()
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
            RectF gear = screen.SlotRectForTesting(0, LoadoutKind.Gear, 0);
            RectF otherGear = screen.SlotRectForTesting(0, LoadoutKind.Gear, 1);
            Assert.IsTrue(gear.Y >= fourth.Bottom && gear.Y == otherGear.Y, "then both equipment slots on one line");
            AssertEqual(0.01f, 1f, second.W / second.H, "a 3x3 weapon keeps its shape in a third of the card");
            Assert.IsTrue(first.X >= card.X && third.Right <= card.Right, "inside the card");

            Assert.IsFalse(screen.SlotsLitForTesting(LoadoutKind.Weapons), "setup: nothing on the cursor, no slot lit");
            screen.GearListForTesting.OnItemClicked(screen.ListedGearForTesting.First(e => e.Weapon?.UID == Cannon));
            Assert.IsTrue(screen.SlotsLitForTesting(LoadoutKind.Weapons), "a weapon on the cursor lights every weapon slot green (3228)");
            Assert.IsFalse(screen.SlotsLitForTesting(LoadoutKind.Gear), "but not the equipment slots");
            MockInput.MousePos = screen.SlotRectForTesting(0, LoadoutKind.Weapons, 1).Center;
            Update();
            Assert.IsTrue(screen.SlotHoverLitForTesting(0, LoadoutKind.Weapons, 1), "the weapon slot under the cursor is framed in white (3370)");
            Assert.IsFalse(screen.SlotHoverLitForTesting(0, LoadoutKind.Weapons, 0), "not the others");
            MockInput.MousePos = screen.SlotRectForTesting(0, LoadoutKind.Gear).Center;
            Update();
            Assert.IsFalse(screen.SlotHoverLitForTesting(0, LoadoutKind.Gear, 0), "nor an equipment slot the weapon cannot go in");
            Press(screen.SlotRectForTesting(0, LoadoutKind.Weapons, 0).Center, right: true, screen.HandleInput);
            Assert.IsFalse(screen.SlotsLitForTesting(LoadoutKind.Weapons), "and lets go of them when it is let go");

            PlaceOn(screen, screen.SlotRectForTesting(1, LoadoutKind.Weapons, 2).Center, Cannon);
            Assert.AreEqual(Cannon, screen.Editor.ItemOf(LoadoutKind.Weapons, 1, 2), "a click fills the slot clicked");
            RectF filled = screen.SlotRectForTesting(1, LoadoutKind.Weapons, 2);
            Assert.IsTrue(filled.Right + 4f < screen.CardRectForTesting(1).Right, "setup: room on the card beside the last slot of the line");
            Press(new Vector2(filled.Right + 3f, filled.CenterY), right: true, screen.HandleInput);
            Assert.AreEqual(Cannon, screen.Editor.ItemOf(LoadoutKind.Weapons, 1, 2), "a right-click beside a slot's box leaves it: the box alone takes the click (3344)");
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
    public void ACardWithSixWeaponAndEightEquipmentSlotsStillFitsTheLowestScreen()
    {
        Tank.WeaponSlots = 6;
        Tank.GearSlots = 8;
        Tank.TeamCount = 1;
        bool paused = UState.Paused;
        ArmoryScreen screen = TankScreen();
        try
        {
            screen.SetCardsAreaForTesting(new RectF(335f, 150f, 1010f, 830f));
            RectF card = screen.CardRectForTesting(0);
            Assert.IsTrue(screen.CardScaleForTesting < 1f,
                          "at 1680 x 1050 a lone tank's wide card is too tall at full size, so its pictures shrink (3225)");
            Assert.IsTrue(card.Bottom <= screen.CardsAreaForTesting.Bottom + 0.01f, "until the card fits the screen");
            RectF firstGear = screen.SlotRectForTesting(0, LoadoutKind.Gear, 0);
            RectF fourthGear = screen.SlotRectForTesting(0, LoadoutKind.Gear, 3);
            RectF fifthGear = screen.SlotRectForTesting(0, LoadoutKind.Gear, 4);
            RectF lastGear = screen.SlotRectForTesting(0, LoadoutKind.Gear, 7);
            Assert.IsTrue(fourthGear.Y == firstGear.Y && fourthGear.X > firstGear.Right,
                          "four equipment slots share a line, a 2x2 picture being smaller (3225)");
            Assert.IsTrue(fifthGear.Y >= firstGear.Bottom && lastGear.Y == fifthGear.Y, "eight on two lines");
            Assert.IsTrue(lastGear.Right <= card.Right && lastGear.Bottom <= card.Bottom, "every slot inside the card");
            RectF fourthWeapon = screen.SlotRectForTesting(0, LoadoutKind.Weapons, 3);
            Assert.IsTrue(fourthWeapon.Y > screen.SlotRectForTesting(0, LoadoutKind.Weapons, 2).Y
                          && screen.SlotRectForTesting(0, LoadoutKind.Weapons, 5).Y == fourthWeapon.Y,
                          "while weapon slots go three to a line, six on two lines");
            RectF sixth = screen.SlotRectForTesting(0, LoadoutKind.Weapons, 5);
            AssertEqual(0.01f, 1f, sixth.W / sixth.H, "each picture keeps its shape");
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
        Tank.TeamCount = 12;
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

            PlaceOn(screen, screen.SlotRectForTesting(6, LoadoutKind.Weapons).Center, Cannon);
            Assert.AreEqual(Cannon, screen.Editor.ItemOf(LoadoutKind.Weapons, 6), "a click on a card scrolled to arms that team");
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
    public void EachCardShowsItsOwnTeamsStatsUnderItsSlotsAndTheyAddUpToTheSquads()
    {
        Player.UnlockEmpireGroundGear("Jump Jets");
        Player.UnlockEmpireGroundGear("Medkit");
        Player.UnlockEmpireGroundGear("Scope");
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = "TEST_CardVest", Group = GroundGear.ArmorGroup, GroundMount = GroundMount.Infantry, Armor = 1, APResist = 2,
        });
        Player.UnlockEmpireGroundGear("TEST_CardVest");
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out Troop marine), "setup: the Space Marine");
        int teams = marine.TeamCount;
        bool paused = UState.Paused;
        ArmoryScreen screen = null;
        try
        {
            marine.TeamCount = 4;
            screen = new ArmoryScreen(Universe, null);
            screen.LoadContent();
            TroopDesignEditor editor = screen.Editor;
            Assert.IsTrue(editor.NewDesign(marine) && editor.PutAll(LoadoutKind.Weapons, Rifle) && editor.Put(LoadoutKind.Weapons, 1, Carbine)
                          && editor.Put(LoadoutKind.Gear, 2, "Jump Jets") && editor.Put(LoadoutKind.Gear, 3, "Medkit")
                          && editor.Put(LoadoutKind.Gear, 0, "TEST_CardVest", 1),
                          "setup: 16 soldiers in four teams, rifles, a carbine team, a Jump Jets team and a Medkit team, the first in vests");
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
            AssertEqual(marine.UnitAPResist + 2, rifles.Resist, "a team's AP resist is its body's and its pieces' (3438)");
            AssertEqual(marine.UnitAPResist, carbines.Resist, "and only its own team's");
            Assert.AreEqual(Carbine, carbines.Weapon?.UID, "a team shows its own weapon's range");
            AssertEqual(0.01f, 4f * (5f - 4f) * Player.TroopCostModifier, rifles.Cost - carbines.Cost,
                        "a team's cost counts its own weapon");

            float cost = 0f, dps = 0f;
            for (int f = 0; f < editor.Figures; ++f)
            {
                cost += editor.StatsOf(f).Cost;
                dps += editor.StatsOf(f).SoftDamagePerSecond;
            }
            AssertEqual(0.01f, editor.Cost, cost, "the teams' costs add up to the squad's");
            AssertEqual(0.001f, editor.Squad.GroundDamagePerSecond(Player, hard: false), dps, "and their damage to its damage per second");
            Assert.IsTrue(rifles.SoftDamagePerSecond > 0f && rifles.SoftDamagePerSecond < dps, "each team counting only its own");

            for (int f = 0; f < editor.Figures; ++f)
            {
                TroopDesignEditor.TeamStats s = editor.StatsOf(f);
                var shown = new Array<string>();
                var labels = new Array<GameText>();
                screen.TeamStatRows(f, (label, value, color) =>
                {
                    shown.Add(value);
                    labels.Add(label);
                });
                AssertEqual(9, shown.Count, "hit chance, damage, range, speed and cost, then armor, AP resist, shield and healing");
                Assert.IsTrue(labels[0] == GameText.ItemHitChance && labels[1] == GameText.GroundDpsSoftHard,
                              $"card {f + 1}: hit chance at the top, above damage per second (3353)");
                Assert.IsTrue(labels[4] == GameText.Cost && labels[5] == GameText.TroopArmor && labels[6] == GameText.ItemAPResist
                              && labels[7] == GameText.ItemShieldPower,
                              $"card {f + 1}: cost at the foot of the first column, armor at the top of the second, above AP resist and shield");
                Assert.AreEqual($"{s.HitChance.String(0)}%", shown[0], $"card {f + 1} shows its own team's hit chance first (3353)");
                Assert.AreEqual(WeaponTemplate.SoftHardText(s.SoftDamagePerSecond, s.HardDamagePerSecond, 2), shown[1], $"card {f + 1} its own damage per second (3345)");
                Assert.AreEqual(s.Speed.String(2), shown[3], $"card {f + 1} its own speed");
                Assert.AreEqual(s.Cost.String(1), shown[4], $"card {f + 1} its own cost");
                Assert.AreEqual(s.Armor.ToString(), shown[5], $"card {f + 1} its own armor");
                Assert.AreEqual(s.Resist.ToString(), shown[6], $"card {f + 1} its own AP resist (3439)");
                Assert.AreEqual(s.Healing.String(2), shown[8], $"card {f + 1} its own healing");
                RectF card = screen.CardRectForTesting(f);
                RectF stats = screen.TeamStatsRectForTesting(f);
                Assert.IsTrue(stats.Y >= screen.SlotRectForTesting(f, LoadoutKind.Gear).Bottom && stats.Bottom <= screen.TeamChecksForTesting[f].Y
                              && stats.X >= card.X && stats.Right <= card.Right,
                              $"card {f + 1}: the stats under its slots, above its Close in box, on the card");
                RectF first = ArmoryScreen.TeamStatCell(stats, 0);
                RectF fifth = ArmoryScreen.TeamStatCell(stats, 4);
                RectF sixth = ArmoryScreen.TeamStatCell(stats, 5);
                RectF last = ArmoryScreen.TeamStatCell(stats, 8);
                Assert.IsTrue(first.X == stats.X && fifth.X == stats.X && fifth.Y > first.Y && fifth.Bottom <= stats.Bottom + 0.5f,
                              $"card {f + 1}: hit chance, damage, range, speed and cost down the left column (3350, 3353)");
                Assert.IsTrue(sixth.X >= first.Right && sixth.Y == first.Y && last.Right <= stats.Right + 0.5f && last.Bottom <= stats.Bottom + 0.5f,
                              $"card {f + 1}: armor, AP resist, shield and healing down the right one, room for one more");
            }
            Assert.AreNotEqual(rifles.Speed.String(2), jets.Speed.String(2), "setup: the Jump Jets team's speed differs from the rifles'");

            IWeaponTemplate carbine = ResourceManager.GetGroundWeaponOrNull(Carbine);
            Assert.IsTrue(carbine.HitChance < 100f, "setup: the carbine can miss");
            AssertEqual(0.01f, carbine.HitChance, editor.StatsOf(1).HitChance, "a team's hit chance is its weapon's");
            Assert.IsTrue(editor.Put(LoadoutKind.Gear, 1, "Scope"), "setup: a Scope for the carbine team");
            AssertEqual(0.01f, GroundFight.HitChanceWith(carbine, ResourceManager.GetGroundGearOrNull("Scope").HitChanceBonus),
                        editor.StatsOf(1).HitChance, "with its gear's better aim, as the fight counts it");
            Assert.IsTrue(editor.StatsOf(1).HitChance > carbine.HitChance, "so the Scope raises it");

        }
        finally
        {
            marine.TeamCount = teams;
            screen?.Dispose();
            UState.Paused = paused;
            ResourceManager.RemoveGroundGearForTesting("TEST_CardVest");
        }
    }

    static bool DrawnAlong(Color[] pixels, int width, in RectF line)
    {
        for (int k = 1; k <= 3; ++k)
        {
            int x = (int)(line.X + line.W * k / 4f);
            int y = (int)(line.Y + line.H * k / 4f);
            bool found = false;
            for (int dy = -1; dy <= 1; ++dy)
                for (int dx = -1; dx <= 1; ++dx)
                    found |= pixels[(y + dy) * width + x + dx] == ArmoryScreen.SeparatorColor;
            if (!found)
                return false;
        }
        return true;
    }

    [TestMethod]
    public void ACardDrawsALineAboveItsSlotsAboveAndUnderItsStatsAndBetweenItsTwoStatColumns()
    {
        bool paused = UState.Paused;
        ArmoryScreen screen = TankScreen();
        try
        {
            Assert.IsTrue(screen.Editor.Figures > 1, "setup: more than one card");
            for (int f = 0; f < screen.Editor.Figures; ++f)
            {
                RectF card = screen.CardRectForTesting(f);
                RectF stats = screen.TeamStatsRectForTesting(f);
                RectF gear = screen.SlotRectForTesting(f, LoadoutKind.Gear, screen.Editor.SlotsOf(LoadoutKind.Gear) - 1);
                RectF aboveSlots = screen.Separator(f, 0);
                RectF aboveStats = screen.Separator(f, 1);
                RectF underStats = screen.Separator(f, 2);
                RectF between = screen.Separator(f, 3);
                Assert.IsTrue(aboveSlots.Y - screen.SoldiersRectForTesting(f).Bottom >= 5f
                              && screen.SlotRectForTesting(f, LoadoutKind.Weapons).Y - aboveSlots.Bottom >= 5f,
                              $"card {f + 1}: a line in the space between its pictures and its Weapon slots (3355)");
                Assert.IsTrue(aboveStats.Y - gear.Bottom >= 5f && stats.Y - aboveStats.Bottom >= 5f,
                              $"card {f + 1}: one in the space between its Gear slots and its stats");
                Assert.IsTrue(underStats.Y >= stats.Bottom && screen.TeamChecksForTesting[f].Y - underStats.Bottom >= 5f,
                              $"card {f + 1}: one between its stats and its Close in box");
                foreach (RectF line in new[] { aboveSlots, aboveStats, underStats })
                    Assert.IsTrue(line.H == 1f && line.X > card.X && line.X <= card.X + 10.5f && line.Right < card.Right && line.Right >= card.Right - 10.5f,
                                  $"card {f + 1}: each across the card, inside its frame");
                Assert.IsTrue(between.W == 1f && between.X > ArmoryScreen.TeamStatCell(stats, 0).Right
                              && between.Right < ArmoryScreen.TeamStatCell(stats, 5).X && between.Y >= stats.Y && between.Bottom <= stats.Bottom,
                              $"card {f + 1}: and one down between its two stat columns");
            }

            int width = GameBase.ScreenWidth;
            Color[] drawn = RenderSprites(width, GameBase.ScreenHeight, screen.DrawCardsForTesting);
            for (int f = 0; f < screen.Editor.Figures; ++f)
                for (int i = 0; i < ArmoryScreen.Separators; ++i)
                    Assert.IsTrue(DrawnAlong(drawn, width, screen.Separator(f, i)), $"card {f + 1}: line {i + 1} drawn in the separators' color");
        }
        finally
        {
            screen.Dispose();
            UState.Paused = paused;
        }
    }

    [TestMethod]
    public void ACardIsFramedAsThePanelsAreWithItsNumberInTheFramesTabAboveItsPictures()
    {
        Tank.TeamCount = 10;
        bool paused = UState.Paused;
        ArmoryScreen screen = TankScreen();
        try
        {
            screen.SetCardsAreaForTesting(new RectF(335f, 150f, 1010f, 830f));
            Assert.IsTrue(screen.CardShownForTesting(4) && !screen.CardShownForTesting(5),
                          "setup: at 1680 x 1050, five cards to a line, as narrow as they get");
            Color[] drawn = RenderSprites(1680, 1050, screen.DrawCardsForTesting);
            for (int f = 0; f < 5; ++f)
            {
                RectF card = screen.CardRectForTesting(f);
                Submenu frame = screen.CardFrameForTesting(f);
                Assert.IsTrue(Math.Abs(frame.RectF.X - card.X) < 1f && Math.Abs(frame.RectF.Y - card.Y) < 1f
                              && Math.Abs(frame.RectF.W - card.W) < 1f && Math.Abs(frame.RectF.H - card.H) < 1f,
                              $"card {f + 1}: framed as the screen's panels are (3357)");
                Assert.AreEqual(1, frame.NumTabs, $"card {f + 1}: with one tab");
                Submenu.Tab tab = frame.Tabs[0];
                Assert.AreEqual(string.Format(Localizer.Token(GameText.TroopVehicleNumber), f + 1), tab.Title, $"card {f + 1}: its Vehicle number in it");
                Assert.IsTrue(Math.Abs(tab.Rect.Y - card.Y) < 1f && tab.Rect.Bottom <= screen.SoldiersRectForTesting(f).Y && tab.Rect.Right <= card.Right,
                              $"card {f + 1}: the tab at its top, on one line, above its vehicle (3341, 3357)");
                int covered = 0, pixels = 0;
                for (int y = (int)tab.Rect.Y + 2; y < (int)tab.Rect.Bottom - 2; ++y)
                    for (int x = (int)tab.Rect.X + 2; x < (int)tab.Rect.Right - 2; ++x, ++pixels)
                        if (drawn[y * 1680 + x] != ArmoryScreen.CardFill && drawn[y * 1680 + x] != Color.White)
                            ++covered;
                Assert.IsTrue(covered > pixels / 2, $"card {f + 1}: the tab is drawn ({covered} of {pixels} pixels)");
                int beside = 0;
                for (int y = (int)card.Y + 2; y < (int)card.Y + 18; ++y)
                    for (int x = (int)tab.Rect.Right + 4; x < (int)card.Right - 4; ++x)
                        if (drawn[y * 1680 + x] != Color.White)
                            ++beside;
                AssertEqual(0, beside, $"card {f + 1}: nothing drawn beside its tab, as beside a side panel's");
                Color inside = drawn[(int)(card.Y + 40) * 1680 + (int)card.X + 4];
                Assert.AreEqual(ArmoryScreen.CardFill, inside, $"card {f + 1}: its own fill inside the frame");
            }
            Assert.IsNull(screen.CardFrameForTesting(5), "a card off the screen has no frame");

            MockInput.MousePos = screen.CardRectForTesting(0).Center;
            Update();
            MockInput.ScrollWheel -= 120;
            Update();
            screen.HandleInput(Universe.Input);
            Assert.IsTrue(screen.CardShownForTesting(9), "setup: scrolled to the second line");
            Submenu.Tab tenth = screen.CardFrameForTesting(9).Tabs[0];
            Assert.AreEqual(string.Format(Localizer.Token(GameText.TroopVehicleNumber), 10), tenth.Title, "Vehicle 10");
            Assert.IsTrue(tenth.Rect.Bottom <= screen.SoldiersRectForTesting(9).Y, "its tab too on one line, above its vehicle");

            Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out Troop marine) && screen.Editor.NewDesign(marine),
                          "setup: a marine design");
            screen.OnDesignChanged();
            Assert.AreEqual(string.Format(Localizer.Token(GameText.TroopTeamNumber), 1), screen.CardFrameForTesting(0).Tabs[0].Title,
                            "an infantry card's tab names its team");
        }
        finally
        {
            screen.Dispose();
            UState.Paused = paused;
        }
    }

    [TestMethod]
    public void ACardsPicturesStandAboveItsSlotsAndAnEmptySlotNamesItsKindInItsBox()
    {
        Tank.WeaponSlots = 2;
        Tank.GearSlots = 2;
        bool paused = UState.Paused;
        ArmoryScreen screen = TankScreen();
        try
        {
            for (int f = 0; f < screen.Editor.Figures; ++f)
                Assert.IsTrue(screen.SoldiersRectForTesting(f).Bottom <= screen.SlotRectForTesting(f, LoadoutKind.Weapons).Y,
                              $"card {f + 1}: its pictures above its slots");

            TroopDesignEditor editor = screen.Editor;
            Assert.IsTrue(editor.ItemOf(LoadoutKind.Weapons, 0, 0) != null && editor.ItemOf(LoadoutKind.Weapons, 0, 1) == null
                          && editor.ItemOf(LoadoutKind.Gear, 0, 0) == null && editor.ItemOf(LoadoutKind.Gear, 0, 1) == null,
                          "setup: the premade design arms the first weapon slot only");
            Assert.AreEqual(Localizer.Token(GameText.TroopWeapon), screen.EmptySlotTitleForTesting(0, LoadoutKind.Weapons, 1),
                            "an empty slot names its kind in its box, Weapon with no number though the kind has two slots (3342, 3349)");
            Assert.AreEqual(Localizer.Token(GameText.ArmoryGear), screen.EmptySlotTitleForTesting(0, LoadoutKind.Gear, 0),
                            "and Gear in every equipment slot, armor having no slot of its own");
            Assert.AreEqual(Localizer.Token(GameText.ArmoryGear), screen.EmptySlotTitleForTesting(0, LoadoutKind.Gear, 1));
            Assert.IsNull(screen.EmptySlotTitleForTesting(0, LoadoutKind.Weapons, 0), "a filled slot shows only its item");
            PlaceOn(screen, screen.SlotRectForTesting(0, LoadoutKind.Weapons, 1).Center, Cannon);
            Assert.AreEqual(Cannon, editor.ItemOf(LoadoutKind.Weapons, 0, 1), "setup: a cannon put in the empty slot");
            Assert.IsNull(screen.EmptySlotTitleForTesting(0, LoadoutKind.Weapons, 1), "which no longer names its kind");
        }
        finally
        {
            screen.Dispose();
            UState.Paused = paused;
        }
    }

    [TestMethod]
    public void TheColorPanelSitsAboveTheSquadStats()
    {
        bool paused = UState.Paused;
        ArmoryScreen screen = TankScreen();
        try
        {
            RectF colors = screen.ColorRectForTesting;
            RectF stats = screen.StatsRectForTesting;
            Assert.IsTrue(colors.Bottom <= stats.Y, "the color panel sits above the squad stats (3346)");
            RectF swatch = screen.SwatchRectForTesting(1);
            Assert.IsTrue(swatch.Y >= colors.Y && swatch.Bottom <= colors.Bottom, "its swatches with it");
        }
        finally
        {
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
        editor.SetColor(new Color(60, 100, 220));
        editor.SetDefault(true);

        Assert.IsTrue(editor.Save(), "the design saves");
        Assert.IsFalse(editor.Changed, "and has nothing left to save");
        Assert.IsTrue(ResourceManager.GetTroopDesign("TEST_Mine", out TroopDesign saved) && saved.IsPlayerDesign);
        Assert.IsTrue(saved.IsDefault && saved.SquadColor == new Color(60, 100, 220), "with its color and its default box");

        var again = new TroopDesignEditor(Player);
        Assert.IsTrue(again.Edit(saved));
        Assert.AreEqual("TEST_Mine", again.Design.Name, "the player's own design keeps its name, so saving replaces it");
        Assert.AreEqual(Rifle, again.Design.WeaponOf(1), "and its teams' weapons");
    }
}
