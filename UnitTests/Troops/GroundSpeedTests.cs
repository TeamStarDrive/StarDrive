using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.GameScreens.Armory;
using Vector2 = SDGraphics.Vector2;
using static UnitTests.Troops.FieldSetup;

namespace UnitTests.Troops;

/// <summary>
/// Every ground weapon and every armor and gear piece has a GroundSpeed, the points it adds to the speed of the unit
/// carrying it: negative slows, positive speeds up. A unit's speed is its body's plus all of its weapons' and pieces',
/// never below 0, and a unit at 0 stays where it stands and fires from there. The Armory and the research screen show
/// each item's speed. The AI's automatic design skips any weapon or piece that would bring a unit's speed to 0, unless
/// its body stands still anyway.
/// </summary>
[TestClass]
public class GroundSpeedTests : StarDriveTest
{
    const string Heavy = "TEST_SpeedHeavyGun";
    const string Anchor = "TEST_SpeedAnchor";
    const string Jets = "TEST_SpeedJets";
    const string LastStraw = "TEST_SpeedLastStraw";
    const string LightCannon = "TEST_SpeedLightCannon";
    const string Lead = "TEST_SpeedLeadArmor";
    const string HeavySiege = "TEST_SpeedHeavySiege";
    static readonly string[] TankGear = { "TEST_SpeedTankGearA", "TEST_SpeedTankGearB", "TEST_SpeedTankGearC" };
    readonly Planet Homeworld;
    readonly Troop TankBody;
    readonly Troop MarineBody;
    readonly int TankWeaponSlots, TankGearSlots;
    readonly float TankSpeed, MarineSpeed;

    public GroundSpeedTests()
    {
        CreateUniverseAndPlayerEmpire();
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Spider Tank", out TankBody), "setup: the Spider Tank");
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out MarineBody), "setup: the Space Marine");
        TankWeaponSlots = TankBody.WeaponSlots;
        TankGearSlots = TankBody.GearSlots;
        TankSpeed = TankBody.UnitSpeed;
        MarineSpeed = MarineBody.UnitSpeed;
    }

    [TestCleanup]
    public void RestoreContent()
    {
        TankBody.WeaponSlots = TankWeaponSlots;
        TankBody.GearSlots = TankGearSlots;
        TankBody.UnitSpeed = TankSpeed;
        MarineBody.UnitSpeed = MarineSpeed;
        ResourceManager.RemoveGroundWeaponForTesting(Heavy);
        ResourceManager.RemoveGroundWeaponForTesting(LightCannon);
        ResourceManager.RemoveGroundWeaponForTesting(HeavySiege);
        ResourceManager.RemoveGroundGearForTesting(Anchor);
        ResourceManager.RemoveGroundGearForTesting(Jets);
        ResourceManager.RemoveGroundGearForTesting(LastStraw);
        ResourceManager.RemoveGroundGearForTesting(Lead);
        foreach (string uid in TankGear)
            ResourceManager.RemoveGroundGearForTesting(uid);
    }

    static GroundGear Piece(string uid) => ResourceManager.GetGroundGearOrNull(uid);
    static IWeaponTemplate Weapon(string uid) => ResourceManager.GetGroundWeaponOrNull(uid);

    [TestMethod]
    public void EveryVanillaWeaponAndPieceHasItsSpeed()
    {
        var weapons = new Dictionary<string, float>
        {
            ["Basic Rifle"] = 0f, ["Laser Rifle"] = 0f, ["Magrail Rifle"] = -0.25f, ["Rail Rifle"] = -0.25f,
            ["Photon Rifle"] = -0.25f, ["Polaron Rifle"] = -0.25f, ["Hypervelocity Rifle"] = -0.25f,
            ["Fusion Beam Rifle"] = -0.25f, ["Phasor Beam Rifle"] = -0.25f, ["Plasma Thrower"] = -0.5f, ["Rocket Launcher"] = -0.5f,
            ["Autocannon"] = -0.5f, ["Heavy Laser"] = -0.5f, ["Hypervelocity Cannon"] = -0.5f, ["Mass Driver"] = -0.5f,
            ["Photon Cannon"] = -0.5f, ["Plasma Cannon"] = -0.5f, ["Polaron Cannon"] = -0.5f, ["Remnant Pulse Cannon"] = -0.5f,
            ["Spider Tank Cannon"] = -0.5f, ["Antlion Mandibles"] = 0f, ["Skeleton Claws"] = 0f, ["Wyvern Talons"] = 0f,
        };
        foreach ((string uid, float speed) in weapons)
        {
            Assert.IsNotNull(Weapon(uid), $"setup: {uid}");
            AssertEqual(0.001f, speed, Weapon(uid).GroundSpeed, $"{uid}'s speed (3231, 3243)");
        }
        AssertEqual(weapons.Count, ResourceManager.GroundWeapons.Count(w => !w.UID.StartsWith("TEST_")),
                    "every vanilla ground weapon is in the table");

        var gear = new Dictionary<string, float>
        {
            ["Personal Shield"] = -0.25f, ["Heavy Personal Shield"] = -0.25f, ["Vehicle Shield Projector"] = -0.25f,
            ["Heavy Vehicle Shield"] = -0.25f, ["Medkit"] = 0f, ["Field Surgery Kit"] = 0f, ["Repair Kit"] = 0f,
            ["Scope"] = 0f, ["Jump Jets"] = 3f, ["Stabilizers"] = 0f,
        };
        foreach ((string uid, float speed) in gear)
        {
            Assert.IsNotNull(Piece(uid), $"setup: {uid}");
            AssertEqual(0.001f, speed, Piece(uid).GroundSpeed, $"{uid}'s speed (3231, 3243)");
        }
        AssertEqual(gear.Count, ResourceManager.AllGroundGear.Count(p => p.Slot == GearSlot.Equipment && !p.UID.StartsWith("TEST_")),
                    "every vanilla gear piece is in the table; the armor pieces have their own");
    }

    [TestMethod]
    public void AUnitsSpeedIsItsBodysPlusEveryWeaponAndPieceItCarriesNeverBelowZero()
    {
        Troop marines = ResourceManager.CreateTroop("Space Marine", Player);
        TroopUnit soldier = marines.Units[0];
        soldier.Weapon = "Rail Rifle";
        soldier.Armor = "Heavy Plate";
        soldier.Equipment = "Personal Shield";
        AssertEqual(0.001f, marines.UnitSpeed - 0.25f - 0.75f - 0.25f, marines.SpeedOf(soldier),
                    "its body's speed plus its weapon's, its armor's and its gear's (3243)");
        foreach (TroopUnit other in marines.Units)
        {
            if (other == soldier)
                continue;
            other.Weapon = "Basic Rifle";
            other.Armor = other.Equipment = null;
        }
        Assert.AreEqual($"{(marines.UnitSpeed - 1.25f).String(2)}-{marines.UnitSpeed.String(2)}", ArmoryScreen.SpeedRange(marines),
                        "the Armory shows the squad's speed from its slowest team to its fastest (3249)");
        soldier.Weapon = "Basic Rifle";
        soldier.Armor = soldier.Equipment = null;
        Assert.AreEqual(marines.UnitSpeed.String(2), ArmoryScreen.SpeedRange(marines), "and one number when they all walk as fast");
        soldier.Weapon = "Rail Rifle";
        soldier.Armor = "Heavy Plate";
        soldier.Equipment = "Personal Shield";

        TankBody.WeaponSlots = 2;
        TankBody.GearSlots = 2;
        Troop tanks = ResourceManager.CreateTroop("Spider Tank", Player);
        TroopUnit tank = tanks.Units[0];
        tank.SetMoreSlots(2, 2);
        tank.Weapon = "Spider Tank Cannon";
        tank.MoreWeapons[0] = "Mass Driver";
        tank.Armor = "Vehicle Plating";
        tank.Equipment = "Vehicle Shield Projector";
        tank.MoreGear[0] = "Heavy Vehicle Shield";
        AssertEqual(0.001f, tanks.UnitSpeed - 0.5f - 0.5f - 0.5f - 0.25f - 0.25f, tanks.SpeedOf(tank), "a vehicle's every slot counts");

        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = Anchor, Slot = GearSlot.Equipment, GroundMount = GroundMount.Infantry, GroundSpeed = -100f,
        });
        soldier.Equipment = Anchor;
        AssertEqual(0f, marines.SpeedOf(soldier), "never below 0");

        DisarmBuildings(Homeworld);
        Troop enemies = ResourceManager.CreateTroop("Space Marine", Enemy);
        Homeworld.AddTroop(marines);
        Homeworld.AddTroop(enemies);
        Assert.IsTrue(Homeworld.Troops.Field.Fighting, "setup: a fight");
        foreach (TroopUnit unit in marines.Units)
        {
            unit.X = 60f;
            unit.Y = 60f;
            unit.HP = 1000f;
        }
        foreach (TroopUnit unit in enemies.Units)
        {
            unit.X = 200f;
            unit.Y = 60f;
            unit.Cooldown = 1000f;
        }
        TroopUnit walker = marines.Units[1];
        walker.Weapon = "Basic Rifle";
        walker.Armor = walker.Equipment = null;
        int landed = 0;
        UState.EvtOnGroundShot += shot => { if (shot.ShooterUnit == soldier) ++landed; };
        int Fired() => landed + (Homeworld.Troops.Field.ShotsInFlight?.Count(s => s.ShooterUnit == soldier) ?? 0);
        GroundFight.Update(Homeworld, 0.5f);
        AssertEqual(60f, soldier.X, "a unit slowed to 0 stays where it stands");
        Assert.IsTrue(walker.X > 60f, "setup: the others walk toward their targets");

        Assert.AreEqual(0, Fired(), "with nothing in its reach it holds its fire");
        TroopUnit target = enemies.Units[0];
        target.X = 90f;
        target.Y = 60f;
        Assert.IsTrue(target.X - 60f > Weapon("Rail Rifle").GroundEffectiveRange && target.X - 60f < Weapon("Rail Rifle").GroundMaxRange,
                      "setup: the enemy comes within the Rail Rifle's reach, short of its full-chance range");
        soldier.Cooldown = 0f;
        GroundFight.Update(Homeworld, 0.02f);
        Assert.IsTrue(Fired() > 0, "it turns to the enemy that came within its reach and fires");
        Assert.AreSame(target, soldier.Target, "at him");
        AssertEqual(60f, soldier.X, "from where it stands, never closing in");
    }

    [TestMethod]
    public void ADesignThatWouldLeaveATeamStandingCannotBeBuilt()
    {
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = Anchor, Slot = GearSlot.Equipment, GroundMount = GroundMount.Infantry, GroundSpeed = -100f,
        });
        Player.UnlockEmpireGroundGear(Anchor);
        string rifle = Player.AutomaticTroopDesign("Space Marine").WeaponOf(0);
        TroopDesign stuck = TroopDesign.Parse("x", $"Version=5\nName=TEST_Stuck\nTroop=Space Marine\nWeapons={rifle}\nArmor=-\nGear=-;{Anchor}\n");
        TroopDesign moving = TroopDesign.Parse("x", $"Version=5\nName=TEST_Moving\nTroop=Space Marine\nWeapons={rifle}\nArmor=-\nGear=-\n");
        Assert.IsTrue(Player.IsTroopDesignUnlocked(stuck), "setup: everything in it is unlocked");
        Assert.IsTrue(Player.CanBuildTroopDesign(moving), "setup: the same design without the piece can be built");
        Assert.IsTrue(ResourceManager.TroopDesignCannotMove(stuck), "its first team would move, but the others would stand still");
        Assert.IsFalse(Player.CanBuildTroopDesign(stuck), "so neither the player nor the AI can build it (3248)");
        Assert.AreEqual(GameText.TroopDesignCannotMove, ArmoryLoadScreen.WhyNotBuildable(stuck, Player),
                        "the Armory's Load list says why, not that it needs research");
        Assert.IsNull(ArmoryLoadScreen.WhyNotBuildable(moving, Player), "and nothing for one that can be built");
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = Lead, Slot = GearSlot.Armor, GroundMount = GroundMount.Infantry, Armor = 1, GroundSpeed = -100f,
        });
        TroopDesign armored = TroopDesign.Parse("x", $"Version=5\nName=TEST_Lead\nTroop=Space Marine\nWeapons={rifle}\nArmor={Lead}\nGear=-\n");
        Assert.IsTrue(ResourceManager.TroopDesignCannotMove(armored), "its armor counts too");

        var editor = new TroopDesignEditor(Player);
        Assert.IsTrue(editor.NewDesign(MarineBody), "setup: a marine design");
        Assert.IsFalse(editor.CannotMove, "setup: it moves");
        Assert.IsTrue(editor.Put(LoadoutKind.Gear, 1, Anchor, 0), "setup: the piece on its second team");
        Assert.IsTrue(editor.CannotMove && !editor.CanBuild, "the Armory knows it cannot be built because a team cannot move");

        MarineBody.UnitSpeed = 0f;
        Assert.IsFalse(ResourceManager.TroopDesignCannotMove(stuck), "a body that stands still anyway is built to stand");
        Assert.IsTrue(Player.CanBuildTroopDesign(stuck));
    }

    [TestMethod]
    public void ASpeedThatIsNoNumberLoadsAsNoneAndOnePastTheMostIsCut()
    {
        var odd = new WeaponTemplate { UID = "TEST_OddSpeedGun", Name = "TEST_OddSpeedGun", FireDelay = 1f, GroundSpeed = float.NaN };
        ResourceManager.ValidateGroundWeaponStats(odd);
        AssertEqual(0f, odd.GroundSpeed, "a weapon's speed that is not a number becomes 0");
        odd.GroundSpeed = 5000f;
        ResourceManager.ValidateGroundWeaponStats(odd);
        AssertEqual(ResourceManager.MostGroundSpeed, odd.GroundSpeed, "one past the most is cut to it");

        var piece = new GroundGear { UID = Anchor, Slot = GearSlot.Equipment, GroundMount = GroundMount.Infantry, GroundSpeed = float.NaN };
        Assert.IsTrue(ResourceManager.AddLoadedGroundGear(piece), "setup: the piece loads");
        AssertEqual(0f, piece.GroundSpeed, "a piece's speed that is not a number becomes 0, neither slowing nor speeding it");
    }

    [TestMethod]
    public void AnAirborneVehicleTakesAnItemsAirborneSpeedAndItsGroundSpeedWhenItHasNone()
    {
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = Lead, Slot = GearSlot.Armor, GroundMount = GroundMount.Vehicle, GroundSpeed = -1f, AirborneSpeed = -3f,
        });
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = LightCannon, Name = LightCannon, FireDelay = 1f, GroundMount = GroundMount.Vehicle, GroundSpeed = -0.5f, AirborneSpeed = 0f,
        });
        Troop gunships = ResourceManager.CreateTroop("Federation Gunship", Player);
        Troop tanks = ResourceManager.CreateTroop("Spider Tank", Player);
        Assert.IsTrue(gunships.IsAirborne && !tanks.IsAirborne, "setup: an airborne and a ground vehicle");
        foreach (Troop squad in new[] { gunships, tanks })
        {
            TroopUnit unit = squad.Units[0];
            unit.Weapon = LightCannon;
            for (int s = 1; s < unit.WeaponSlots; ++s)
                unit.MoreWeapons[s - 1] = null;
            unit.Armor = Lead;
            unit.Equipment = null;
        }
        AssertEqual(0.001f, gunships.UnitSpeed - 3f, gunships.SpeedOf(gunships.Units[0]),
                    "on an airborne vehicle an item takes its AirborneSpeed: the piece's -3 and the cannon's 0 (3487)");
        AssertEqual(0.001f, tanks.UnitSpeed - 1f - 0.5f, tanks.SpeedOf(tanks.Units[0]), "on a ground vehicle its GroundSpeed");

        Piece(Lead).AirborneSpeed = float.NaN;
        AssertEqual(0.001f, gunships.UnitSpeed - 1f, gunships.SpeedOf(gunships.Units[0]), "left out, an airborne vehicle takes its GroundSpeed");

        Piece(Lead).AirborneSpeed = -1000f;
        Piece(Lead).Armor = 20;
        TroopDesign tankDesign = TroopDesign.Parse("x", $"Version=5\nName=TEST_LeadTank\nTroop=Spider Tank\nWeapons={LightCannon}\nArmor={Lead}\nGear=-\n");
        TroopDesign gunshipDesign = TroopDesign.Parse("x", $"Version=5\nName=TEST_LeadGunship\nTroop=Federation Gunship\nWeapons={LightCannon}\nArmor={Lead}\nGear=-\n");
        Assert.IsFalse(ResourceManager.TroopDesignCannotMove(tankDesign), "a piece whose AirborneSpeed would stop an airborne vehicle leaves a ground one moving");
        Assert.IsTrue(ResourceManager.TroopDesignCannotMove(gunshipDesign), "but a design that puts it on an airborne vehicle cannot move");
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = Heavy, Name = Heavy, GroundDamageSoft = 50f, GroundDamageHard = 50f, HitChance = 100f, FireDelay = 1f, GroundEffectiveRange = 20f,
            GroundMaxRange = 40f, GroundMount = GroundMount.Vehicle,
        });
        Enemy.UnlockEmpireTroop("Spider Tank");
        Enemy.UnlockEmpireTroop("Federation Gunship");
        Enemy.UnlockEmpireGroundWeapon(Heavy);
        Enemy.UnlockEmpireGroundGear(Lead);
        Assert.AreEqual(Lead, Enemy.AutomaticTroopDesign("Spider Tank").ArmorOf(0), "setup: the AI wears it on a ground vehicle");
        Assert.AreNotEqual(Lead, Enemy.AutomaticTroopDesign("Federation Gunship").ArmorOf(0), "and never on an airborne one, where it would stop it");
        Piece(Lead).Armor = 0;

        Piece(Lead).AirborneSpeed = -3f;
        StringAssert.Contains(UnlockItem.GroundGearStats(Piece(Lead)), string.Format(Localizer.Token(GameText.GroundAirborneSlows), "3"),
                              "the research screen gives a different airborne speed");
        StringAssert.Contains(UnlockItem.GroundWeaponStats(Weapon(LightCannon)), Localizer.Token(GameText.GroundAirborneSameSpeed),
                              "including none");
        Piece(Lead).AirborneSpeed = float.NaN;
        Assert.IsFalse(UnlockItem.GroundGearStats(Piece(Lead)).Contains(Localizer.Token(GameText.GroundAirborneSlows).Split('{')[0].Trim()),
                       "and no airborne sentence when it has none");
    }

    [TestMethod]
    public void TheArmoryAndTheResearchScreenShowEachItemsSpeed()
    {
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = Jets, Slot = GearSlot.Equipment, GroundMount = GroundMount.Infantry, GroundSpeed = 3f,
        });
        bool paused = UState.Paused;
        var screen = new ArmoryScreen(Universe, null);
        try
        {
            screen.LoadContent();
            var rows = new Map<GameText, string>();
            screen.PieceStatRows(Piece("Heavy Plate"), (label, value) => rows.Add(label, value));
            Assert.AreEqual("-0.75", rows[GameText.ItemSpeed], "a slowing piece's speed, with its sign (3243)");
            rows.Clear();
            screen.PieceStatRows(Piece(Jets), (label, value) => rows.Add(label, value));
            Assert.AreEqual("+3", rows[GameText.ItemSpeed], "a piece that speeds its wearer up");
            rows.Clear();
            screen.PieceStatRows(Piece("Medkit"), (label, value) => rows.Add(label, value));
            Assert.IsFalse(rows.ContainsKey(GameText.ItemSpeed), "no speed, no row");

            var weaponRows = new Map<GameText, string>();
            screen.WeaponStatRows(Weapon("Rail Rifle"), (label, value, _) => weaponRows.Add(label, value));
            Assert.AreEqual("-0.25", weaponRows[GameText.ItemSpeed], "a weapon's speed");
            weaponRows.Clear();
            screen.WeaponStatRows(Weapon("Basic Rifle"), (label, value, _) => weaponRows.Add(label, value));
            Assert.IsFalse(weaponRows.ContainsKey(GameText.ItemSpeed), "the Basic Rifle has none");
            weaponRows.Clear();
            ArmoryScreen.WeaponStatRows(Weapon("Mass Driver"), Player, (label, value, _) => weaponRows.Add(label, value), forBuilding: true);
            Assert.IsFalse(weaponRows.ContainsKey(GameText.ItemSpeed), "a building's weapon shows none, since buildings never move");
        }
        finally
        {
            screen.Dispose();
            UState.Paused = paused;
        }

        string slows = string.Format(Localizer.Token(GameText.GroundGearSlows), "0.25");
        StringAssert.Contains(UnlockItem.GroundWeaponStats(Weapon("Rail Rifle")), slows, "the research screen gives a weapon's speed");
        string slowsStart = Localizer.Token(GameText.GroundGearSlows).Split('{')[0];
        Assert.IsFalse(UnlockItem.GroundWeaponStats(Weapon("Basic Rifle")).Contains(slowsStart), "and none for a weapon without one");
        Assert.AreEqual(string.Format(Localizer.Token(GameText.GroundGearSpeedsUp), "3"), UnlockItem.GroundGearStats(Piece(Jets)),
                        "and a piece's, slowing or speeding up");
    }

    [TestMethod]
    public void TheAIsAutomaticDesignNeverBringsASoldiersSpeedToZero()
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = Heavy, Name = Heavy, GroundDamageSoft = 50f, GroundDamageHard = 50f, HitChance = 100f, FireDelay = 1f, GroundEffectiveRange = 30f,
            GroundMaxRange = 60f, GroundMount = GroundMount.Infantry, GroundTarget = GroundTarget.Units, GroundSpeed = -10f,
        });
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = Anchor, Slot = GearSlot.Armor, GroundMount = GroundMount.Infantry, Armor = 5, GroundSpeed = -10f,
        });
        Enemy.UnlockEmpireTroop("Space Marine");
        Enemy.UnlockEmpireGroundWeapon(Heavy);
        Enemy.UnlockEmpireGroundGear(Anchor);
        Enemy.UnlockEmpireGroundGear("Flak Vest");
        TroopDesign design = Enemy.AutomaticTroopDesign("Space Marine");
        Assert.AreNotEqual(Heavy, design.WeaponOf(0), "the strongest weapon would stop the soldier, so it carries another (3237, 3244)");
        Assert.AreEqual("Flak Vest", design.ArmorOf(0), "the strongest armor would stop him too, so he wears the next");

        float afterWeapon = MarineBody.UnitSpeed + Weapon(design.WeaponOf(0)).GroundSpeed;
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = LastStraw, Slot = GearSlot.Equipment, GroundMount = GroundMount.Infantry, ShieldPowerMax = 100f,
            ShieldRechargeDelay = 4f, GroundSpeed = -(afterWeapon - 0.1f),
        });
        Enemy.UnlockEmpireGroundGear(LastStraw);
        TroopDesign withVest = Enemy.AutomaticTroopDesign("Space Marine");
        Assert.AreEqual("Flak Vest", withVest.ArmorOf(0), "setup: the vest takes 0.25");
        Assert.AreNotEqual(LastStraw, withVest.GearOf(0),
                           "the strongest gear would leave 0.1 without the vest, but the vest is counted, so it would stop him");

        MarineBody.UnitSpeed = 0f;
        Enemy.UnlockEmpireGroundGear("Medkit");
        TroopDesign standing = Enemy.AutomaticTroopDesign("Space Marine");
        Assert.AreEqual(Heavy, standing.WeaponOf(0), "a body that stands still anyway carries the strongest");
        Assert.AreEqual(Anchor, standing.ArmorOf(0), "and wears it");
    }

    [TestMethod]
    public void TheAIFillsAVehiclesExtraSlotsOnlyWhileItStillMoves()
    {
        TankBody.WeaponSlots = 3;
        TankBody.GearSlots = 3;
        TankBody.UnitSpeed = 11f;
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = Heavy, Name = Heavy, GroundDamageSoft = 50f, GroundDamageHard = 50f, HitChance = 100f, FireDelay = 1f, GroundEffectiveRange = 20f,
            GroundMaxRange = 40f, GroundMount = GroundMount.Vehicle, GroundTarget = GroundTarget.Buildings, GroundSpeed = -4f,
        });
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = Lead, Slot = GearSlot.Armor, GroundMount = GroundMount.Vehicle, Armor = 1, GroundSpeed = -3.5f,
        });
        float[] speeds = { -1f, -1f, -1.5f };
        float[] shields = { 5000f, 3000f, 100f };
        for (int i = 0; i < TankGear.Length; ++i)
        {
            ResourceManager.AddGroundGearForTesting(new GroundGear
            {
                UID = TankGear[i], Slot = GearSlot.Equipment, GroundMount = GroundMount.Vehicle, ShieldPowerMax = shields[i],
                ShieldRechargeDelay = 4f, GroundSpeed = speeds[i],
            });
            Enemy.UnlockEmpireGroundGear(TankGear[i]);
        }
        Enemy.UnlockEmpireTroop("Spider Tank");
        Enemy.UnlockEmpireGroundWeapon(Heavy);
        Enemy.UnlockEmpireGroundGear(Lead);
        TroopDesign tank = Enemy.AutomaticTroopDesign("Spider Tank");
        Assert.AreEqual(Heavy, tank.WeaponAt(0, 0), "setup: its weapon takes 4 off its 11");
        Assert.AreEqual(Heavy, tank.WeaponAt(0, 1), "a second leaves it 3");
        Assert.IsNull(tank.WeaponAt(0, 2), "a third would stop it, so that slot stays empty (3244)");
        Assert.IsNull(tank.ArmorOf(0), "and so would its heavy armor");
        Assert.AreEqual(TankGear[0], tank.GearAt(0, 0), "its strongest gear leaves it 2");
        Assert.AreEqual(TankGear[1], tank.GearAt(0, 1), "the next leaves it 1");
        Assert.IsNull(tank.GearAt(0, 2), "the third would stop it: every piece already worn counts");
        Assert.IsTrue(ResourceManager.IsValidTroopDesign(tank, "x"), "a design it can build");
    }

    [TestMethod]
    public void AnExtraSlotTheAlternatingWeaponWouldStopTakesTheMainOne()
    {
        TankBody.WeaponSlots = 4;
        TankBody.UnitSpeed = 4.1f;
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = LightCannon, Name = LightCannon, GroundDamageSoft = 100f, GroundDamageHard = 100f, HitChance = 100f, FireDelay = 1f, GroundEffectiveRange = 30f,
            GroundMaxRange = 60f, GroundMount = GroundMount.Vehicle, GroundTarget = GroundTarget.Units, GroundSpeed = -0.1f,
        });
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = HeavySiege, Name = HeavySiege, GroundDamageSoft = 90f, GroundDamageHard = 90f, HitChance = 100f, FireDelay = 1f, GroundEffectiveRange = 30f,
            GroundMaxRange = 60f, GroundMount = GroundMount.Vehicle, GroundTarget = GroundTarget.Buildings, GroundSpeed = -2f,
        });
        Enemy.UnlockEmpireTroop("Spider Tank");
        Enemy.UnlockEmpireGroundWeapon(LightCannon);
        Enemy.UnlockEmpireGroundWeapon(HeavySiege);
        TroopDesign tank = Enemy.AutomaticTroopDesign("Spider Tank");
        Assert.AreEqual(LightCannon, tank.WeaponAt(0, 0), "setup: its strongest weapon first, leaving 4 of its 4.1");
        Assert.AreEqual(HeavySiege, tank.WeaponAt(0, 1), "setup: its best for buildings second, leaving 2");
        Assert.AreEqual(LightCannon, tank.WeaponAt(0, 2), "setup: the main one again third, leaving 1.9");
        Assert.AreEqual(LightCannon, tank.WeaponAt(0, 3),
                        "the siege weapon would stop it in the fourth slot, so the main weapon goes there, leaving 1.8 (3244)");
    }
}
