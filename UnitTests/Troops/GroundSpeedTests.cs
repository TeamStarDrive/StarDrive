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
/// never below 0, and a unit at 0 stays where it stands and fires from there. The Armory shows each item's speed.
/// The AI's automatic design skips any weapon or piece that would bring a unit's speed to 0, or a soldier's below half
/// its body's (3886), unless its body stands still anyway.
/// </summary>
[TestClass]
public class GroundSpeedTests : StarDriveTest
{
    const string Heavy = "TEST_SpeedHeavyGun";
    const string Anchor = "TEST_SpeedAnchor";
    const string Jets = "TEST_SpeedJets";
    const string LastStraw = "TEST_SpeedLastStraw";
    const string Sniper = "TEST_SpeedSniper";
    const string Plate = "TEST_SpeedPlate";
    const string LightCannon = "TEST_SpeedLightCannon";
    const string Lead = "TEST_SpeedLeadArmor";
    const string HeavySiege = "TEST_SpeedHeavySiege";
    static readonly string[] TankGear = { "TEST_SpeedTankGearA", "TEST_SpeedTankGearB", "TEST_SpeedTankGearC" };
    readonly Planet Homeworld;
    readonly Troop TankBody;
    readonly Troop MarineBody;
    readonly int TankWeaponSlots, TankGearSlots;
    readonly float TankSpeed, MarineSpeed;

    readonly bool AutomaticDesignsWereOn = Empire.AutomaticTroopDesignsOn;

    public GroundSpeedTests()
    {
        Empire.AutomaticTroopDesignsOn = true;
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
        Empire.AutomaticTroopDesignsOn = AutomaticDesignsWereOn;
        TankBody.WeaponSlots = TankWeaponSlots;
        TankBody.GearSlots = TankGearSlots;
        TankBody.UnitSpeed = TankSpeed;
        MarineBody.UnitSpeed = MarineSpeed;
        ResourceManager.RemoveGroundWeaponForTesting(Heavy);
        ResourceManager.RemoveGroundWeaponForTesting(LightCannon);
        ResourceManager.RemoveGroundWeaponForTesting(HeavySiege);
        ResourceManager.RemoveGroundWeaponForTesting(Sniper);
        ResourceManager.RemoveGroundGearForTesting(Anchor);
        ResourceManager.RemoveGroundGearForTesting(Jets);
        ResourceManager.RemoveGroundGearForTesting(LastStraw);
        ResourceManager.RemoveGroundGearForTesting(Plate);
        ResourceManager.RemoveGroundGearForTesting(Lead);
        foreach (string uid in TankGear)
            ResourceManager.RemoveGroundGearForTesting(uid);
    }

    static GroundGear Piece(string uid) => ResourceManager.GetGroundGearOrNull(uid);
    static IWeaponTemplate Weapon(string uid) => ResourceManager.GetGroundWeaponOrNull(uid);

    [TestMethod]
    public void AUnitsSpeedIsItsBodysPlusEveryWeaponAndPieceItCarriesNeverBelowZero()
    {
        Troop marines = ResourceManager.CreateTroop("Space Marine", Player);
        TroopUnit soldier = marines.Units[0];
        soldier.Weapon = "Rail Rifle";
        soldier.Equipment = "Heavy Plate";
        soldier.MoreGear[0] = "Personal Shield";
        float loaded = marines.UnitSpeed + Weapon("Rail Rifle").GroundSpeed + Piece("Heavy Plate").GroundSpeed
                     + Piece("Personal Shield").GroundSpeed;
        Assert.IsTrue(loaded > 0f && loaded < marines.UnitSpeed, "setup: the loaded soldier is slower, but moves");
        AssertEqual(0.001f, loaded, marines.SpeedOf(soldier), "its body's speed plus its weapon's, its armor's and its gear's (3243)");
        foreach (TroopUnit other in marines.Units)
        {
            if (other == soldier)
                continue;
            other.Weapon = "Basic Rifle";
            other.Equipment = other.MoreGear[0] = null;
        }
        AssertEqual(0f, Weapon("Basic Rifle").GroundSpeed, "setup: the others' rifle weighs nothing");
        Assert.AreEqual($"{loaded.String(2)}-{marines.UnitSpeed.String(2)}", ArmoryScreen.SpeedRange(marines),
                        "the Armory shows the squad's speed from its slowest team to its fastest (3249)");
        soldier.Weapon = "Basic Rifle";
        soldier.Equipment = soldier.MoreGear[0] = null;
        Assert.AreEqual(marines.UnitSpeed.String(2), ArmoryScreen.SpeedRange(marines), "and one number when they all walk as fast");
        soldier.Weapon = "Rail Rifle";
        soldier.Equipment = "Heavy Plate";
        soldier.MoreGear[0] = "Personal Shield";

        TankBody.WeaponSlots = 2;
        TankBody.GearSlots = 2;
        Troop tanks = ResourceManager.CreateTroop("Spider Tank", Player);
        TroopUnit tank = tanks.Units[0];
        tank.SetMoreSlots(2, 2);
        tank.Weapon = "Autocannon";
        tank.MoreWeapons[0] = "Mass Driver";
        tank.Equipment = "Vehicle Plating";
        tank.MoreGear[0] = "Vehicle Shield Projector";
        float tankLoaded = tanks.UnitSpeed + Weapon("Autocannon").GroundSpeed + Weapon("Mass Driver").GroundSpeed
                         + Piece("Vehicle Plating").GroundSpeed + Piece("Vehicle Shield Projector").GroundSpeed;
        Assert.IsTrue(tankLoaded > 0f, "setup: the loaded tank still moves");
        AssertEqual(0.001f, tankLoaded, tanks.SpeedOf(tank), "a vehicle's every slot counts");

        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = Anchor, GroundMount = GroundMount.Infantry, GroundSpeed = -100f,
        });
        soldier.MoreGear[0] = Anchor;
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
        walker.Equipment = walker.MoreGear[0] = null;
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
            UID = Anchor, GroundMount = GroundMount.Infantry, GroundSpeed = -100f,
        });
        Player.UnlockEmpireGroundGear(Anchor);
        string rifle = Player.AutomaticTroopDesign("Space Marine").WeaponOf(0);
        TroopDesign stuck = TroopDesign.Parse("x", $"Version=5\nName=TEST_Stuck\nTroop=Space Marine\nWeapons={rifle}\nGear=-;{Anchor}\n");
        TroopDesign moving = TroopDesign.Parse("x", $"Version=5\nName=TEST_Moving\nTroop=Space Marine\nWeapons={rifle}\nGear=-\n");
        Assert.IsTrue(Player.IsTroopDesignUnlocked(stuck), "setup: everything in it is unlocked");
        Assert.IsTrue(Player.CanBuildTroopDesign(moving), "setup: the same design without the piece can be built");
        Assert.IsTrue(ResourceManager.TroopDesignCannotMove(stuck), "its first team would move, but the others would stand still");
        Assert.IsFalse(Player.CanBuildTroopDesign(stuck), "so neither the player nor the AI can build it (3248)");
        Assert.AreEqual(GameText.TroopDesignCannotMove, ArmoryLoadScreen.WhyNotBuildable(stuck, Player),
                        "the Armory's Load list says why, not that it needs research");
        Assert.IsNull(ArmoryLoadScreen.WhyNotBuildable(moving, Player), "and nothing for one that can be built");
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = Lead, Group = GroundGear.ArmorGroup, GroundMount = GroundMount.Infantry, Armor = 1, GroundSpeed = -100f,
        });
        TroopDesign armored = TroopDesign.Parse("x", $"Version=5\nName=TEST_Lead\nTroop=Space Marine\nWeapons={rifle}\nGear=- + {Lead}\n");
        Assert.IsTrue(ResourceManager.TroopDesignCannotMove(armored), "its armor counts too, in whichever equipment slot");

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

        var piece = new GroundGear { UID = Anchor, GroundMount = GroundMount.Infantry, GroundSpeed = float.NaN };
        Assert.IsTrue(ResourceManager.AddLoadedGroundGear(piece), "setup: the piece loads");
        AssertEqual(0f, piece.GroundSpeed, "a piece's speed that is not a number becomes 0, neither slowing nor speeding it");
    }

    [TestMethod]
    public void AnAirborneVehicleTakesAnItemsAirborneSpeedAndItsGroundSpeedWhenItHasNone()
    {
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = Lead, Group = GroundGear.ArmorGroup, GroundMount = GroundMount.Vehicle, GroundSpeed = -1f, AirborneSpeed = -3f,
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
            unit.Equipment = Lead;
            for (int p = 1; p < unit.Pieces; ++p)
                unit.MoreGear[p - 1] = null;
        }
        AssertEqual(0.001f, gunships.UnitSpeed - 3f, gunships.SpeedOf(gunships.Units[0]),
                    "on an airborne vehicle an item takes its AirborneSpeed: the piece's -3 and the cannon's 0 (3487)");
        AssertEqual(0.001f, tanks.UnitSpeed - 1f - 0.5f, tanks.SpeedOf(tanks.Units[0]), "on a ground vehicle its GroundSpeed");

        Piece(Lead).AirborneSpeed = float.NaN;
        AssertEqual(0.001f, gunships.UnitSpeed - 1f, gunships.SpeedOf(gunships.Units[0]), "left out, an airborne vehicle takes its GroundSpeed");

        Piece(Lead).AirborneSpeed = -1000f;
        Piece(Lead).Armor = 20;
        TroopDesign tankDesign = TroopDesign.Parse("x", $"Version=5\nName=TEST_LeadTank\nTroop=Spider Tank\nWeapons={LightCannon}\nGear={Lead}\n");
        TroopDesign gunshipDesign = TroopDesign.Parse("x", $"Version=5\nName=TEST_LeadGunship\nTroop=Federation Gunship\nWeapons={LightCannon}\nGear={Lead}\n");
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
        Assert.IsTrue(WearsPiece(Enemy.ReferenceTroopDesign("Spider Tank"), 0, Lead), "setup: the AI wears it on a ground vehicle");
        Assert.IsFalse(WearsPiece(Enemy.ReferenceTroopDesign("Federation Gunship"), 0, Lead), "and never on an airborne one, where it would stop it");
    }

    [TestMethod]
    public void TheArmoryShowsEachItemsSpeed()
    {
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = Jets, GroundMount = GroundMount.Infantry, GroundSpeed = 3f,
        });
        bool paused = UState.Paused;
        var screen = new ArmoryScreen(Universe, null);
        try
        {
            screen.LoadContent();
            var rows = new Map<GameText, string>();
            screen.PieceStatRows(Piece("Heavy Plate"), (label, value) => rows.Add(label, value));
            Assert.IsTrue(Piece("Heavy Plate").GroundSpeed < 0f, "setup: the Heavy Plate slows");
            Assert.AreEqual(ArmoryScreen.SignedSpeed(Piece("Heavy Plate").GroundSpeed), rows[GameText.ItemSpeed],
                            "a slowing piece's speed, with its sign (3243)");
            rows.Clear();
            screen.PieceStatRows(Piece(Jets), (label, value) => rows.Add(label, value));
            Assert.AreEqual("+3", rows[GameText.ItemSpeed], "a piece that speeds its wearer up");
            rows.Clear();
            AssertEqual(0f, Piece("Scope").GroundSpeed, "setup: the Scope does not slow");
            screen.PieceStatRows(Piece("Scope"), (label, value) => rows.Add(label, value));
            Assert.IsFalse(rows.ContainsKey(GameText.ItemSpeed), "no speed, no row");

            var weaponRows = new Map<GameText, string>();
            screen.WeaponStatRows(Weapon("Rail Rifle"), (label, value, _) => weaponRows.Add(label, value));
            Assert.IsTrue(Weapon("Rail Rifle").GroundSpeed < 0f, "setup: the Rail Rifle slows");
            Assert.AreEqual(ArmoryScreen.SignedSpeed(Weapon("Rail Rifle").GroundSpeed), weaponRows[GameText.ItemSpeed], "a weapon's speed");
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
            UID = Anchor, Group = GroundGear.ArmorGroup, GroundMount = GroundMount.Infantry, Armor = 5, GroundSpeed = -10f,
        });
        Enemy.UnlockEmpireTroop("Space Marine");
        Enemy.UnlockEmpireGroundWeapon(Heavy);
        Enemy.UnlockEmpireGroundGear(Anchor);
        Enemy.UnlockEmpireGroundGear("Flak Vest");
        TroopDesign design = Enemy.ReferenceTroopDesign("Space Marine");
        Assert.AreNotEqual(Heavy, design.WeaponOf(0), "the strongest weapon would stop the soldier, so it carries another (3237, 3244)");
        Assert.AreEqual("Flak Vest", ArmorWornBy(design, 0), "the strongest armor would stop him too, so he wears the next");

        float each = 0.6f * (MarineBody.UnitSpeed + Weapon(design.WeaponOf(0)).GroundSpeed - MarineBody.UnitSpeed * Empire.LeastSoldierSpeedShare);
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = LastStraw, GroundMount = GroundMount.Infantry, ShieldPowerMax = 150f, ShieldRechargeDelay = 4f, GroundSpeed = -each,
        });
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = Plate, Group = GroundGear.ArmorGroup, GroundMount = GroundMount.Infantry, Armor = 11, GroundSpeed = -each,
        });
        Enemy.UnlockEmpireGroundGear(LastStraw);
        Enemy.UnlockEmpireGroundGear(Plate);
        TroopDesign onePiece = Enemy.ReferenceTroopDesign("Space Marine");
        bool shield = WearsPiece(onePiece, 0, LastStraw), plate = ArmorWornBy(onePiece, 0) == Plate;
        Assert.IsTrue(shield || plate, "setup: the stronger of the two goes on first");
        Assert.IsFalse(shield && plate, "each leaves him above half his speed, but not both, since the piece worn first is counted (3886)");
        ResourceManager.RemoveGroundGearForTesting(Plate);

        MarineBody.UnitSpeed = 0f;
        Enemy.UnlockEmpireGroundGear("Medkit");
        TroopDesign standing = Enemy.ReferenceTroopDesign("Space Marine");
        Assert.AreEqual(Heavy, standing.WeaponOf(0), "a body that stands still anyway carries the strongest");
        Assert.AreEqual(Anchor, ArmorWornBy(standing, 0), "and wears it");

        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = Sniper, Name = Sniper, GroundDamageSoft = 40f, GroundDamageHard = 40f, HitChance = 100f, FireDelay = 1f, GroundEffectiveRange = 200f,
            GroundMaxRange = 200f, GroundMount = GroundMount.Infantry, GroundTarget = GroundTarget.Units, GroundSpeed = -10f,
        });
        Enemy.UnlockEmpireGroundWeapon(Sniper);
        Assert.AreEqual(Heavy, Enemy.ReferenceTroopDesign("Space Marine").WeaponOf(0), "setup: the reference design keeps the stronger weapon");
        Assert.AreEqual(Sniper, Enemy.AutomaticTroopDesign("Space Marine").WeaponOf(0),
                        "and the automatic design takes one that would stop a moving soldier too, here the one that reaches the enemy (3886)");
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
            GroundMaxRange = 40f, GroundMount = GroundMount.Vehicle, GroundTarget = GroundTarget.Any, GroundSpeed = -4f,
        });
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = Lead, Group = GroundGear.ArmorGroup, GroundMount = GroundMount.Vehicle, Armor = 1, GroundSpeed = -3.5f,
        });
        float[] speeds = { -1f, -1f, -1.5f };
        float[] shields = { 5000f, 3000f, 100f };
        for (int i = 0; i < TankGear.Length; ++i)
        {
            ResourceManager.AddGroundGearForTesting(new GroundGear
            {
                UID = TankGear[i], GroundMount = GroundMount.Vehicle, ShieldPowerMax = shields[i],
                ShieldRechargeDelay = 4f, GroundSpeed = speeds[i],
            });
            Enemy.UnlockEmpireGroundGear(TankGear[i]);
        }
        Enemy.UnlockEmpireTroop("Spider Tank");
        Enemy.UnlockEmpireGroundWeapon(Heavy);
        Enemy.UnlockEmpireGroundGear(Lead);
        TroopDesign tank = Enemy.ReferenceTroopDesign("Spider Tank");
        Assert.AreEqual(Heavy, tank.WeaponAt(0, 0), "setup: its weapon takes 4 off its 11");
        Assert.AreEqual(Heavy, tank.WeaponAt(0, 1), "a second leaves it 3");
        Assert.IsNull(tank.WeaponAt(0, 2), "a third would stop it, so that slot stays empty (3244)");
        Assert.IsFalse(WearsPiece(tank, 0, Lead), "and so would its heavy armor");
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
        TroopDesign tank = Enemy.ReferenceTroopDesign("Spider Tank");
        Assert.AreEqual(LightCannon, tank.WeaponAt(0, 0), "setup: its strongest weapon first, leaving 4 of its 4.1");
        Assert.AreEqual(HeavySiege, tank.WeaponAt(0, 1), "setup: its best for buildings second, leaving 2");
        Assert.AreEqual(LightCannon, tank.WeaponAt(0, 2), "setup: the main one again third, leaving 1.9");
        Assert.AreEqual(LightCannon, tank.WeaponAt(0, 3),
                        "the siege weapon would stop it in the fourth slot, so the main weapon goes there, leaving 1.8 (3244)");
    }
}
