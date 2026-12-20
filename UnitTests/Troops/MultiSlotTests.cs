using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.GameScreens.LoadGame;
using Vector2 = SDGraphics.Vector2;
using static UnitTests.Troops.FieldSetup;

namespace UnitTests.Troops;

/// <summary>
/// A vehicle troop type's XML sets how many weapon slots and gear slots each vehicle has, at most 4 of each; infantry
/// always has one weapon, one armor piece and one gear piece. A design names each slot's item, an older design file
/// loads with one of each, and an extra weapon slot may stay empty. Each weapon slot fires on its own, with its own
/// cooldown and its own target picked by its weapon's preference, an extra one only at targets in its reach since the
/// vehicle drives for its first weapon. Gear in every slot adds up, a piece goes on a vehicle once, and strength,
/// price and a troop type's rating count every slot. The AI fills extra weapon slots with its best weapon for the other
/// kind of target, then its best again, and extra gear slots with its next best pieces.
/// </summary>
[TestClass]
public class MultiSlotTests : StarDriveTest
{
    const string Cannon = "TEST_MSCannon";
    const string Rifle = "TEST_MSRifle";
    const string Short = "TEST_MSShort";
    const string Big = "TEST_MSBig";
    const string Siege = "TEST_MSSiege";
    readonly Planet Homeworld;
    readonly Troop TankBody;
    readonly Troop MarineBody;
    readonly int TankWeaponSlots, TankGearSlots, MarineWeaponSlots;

    public MultiSlotTests()
    {
        CreateUniverseAndPlayerEmpire();
        UState.Paused = false;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Spider Tank", out TankBody), "setup: the Spider Tank");
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out MarineBody), "setup: the Space Marine");
        TankWeaponSlots = TankBody.WeaponSlots;
        TankGearSlots = TankBody.GearSlots;
        MarineWeaponSlots = MarineBody.WeaponSlots;
        TankBody.WeaponSlots = 2;
        TankBody.GearSlots = 2;
        AddWeapon(Cannon, delay: 3f, range: 100f, target: GroundTarget.Buildings, cost: 7f);
        AddWeapon(Rifle, delay: 1f, range: 100f, target: GroundTarget.Units, cost: 4.5f);
        AddWeapon(Short, delay: 1f, range: 20f, target: GroundTarget.Units, cost: 1f);
    }

    [TestCleanup]
    public void RestoreContent()
    {
        TankBody.WeaponSlots = TankWeaponSlots;
        TankBody.GearSlots = TankGearSlots;
        MarineBody.WeaponSlots = MarineWeaponSlots;
        ResourceManager.RemoveTroopDesignForTesting("TEST_Twin");
        foreach (string uid in new[] { Cannon, Rifle, Short, Big, Siege })
            ResourceManager.RemoveGroundWeaponForTesting(uid);
    }

    static void AddWeapon(string uid, float delay, float range, GroundTarget target, float cost, float damage = 0.001f)
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = uid, Name = uid, GroundDamageSoft = damage, GroundDamageHard = damage, HitChance = 100f, FireDelay = delay, GroundEffectiveRange = range / 2f,
            GroundMaxRange = range, GroundTarget = target, GroundCost = cost, GroundMount = GroundMount.Vehicle,
        });
    }

    static TroopDesign Tanks(string weapons, string gear = null, int version = TroopDesign.Version)
        => TroopDesign.Parse("x", $"Version={version}\nName=TEST_Twin\nTroop=Spider Tank\nWeapons={weapons}\n"
                                  + (gear != null ? $"Gear={gear}\n" : ""));

    [TestMethod]
    public void AVehicleTypeSetsItsSlotsInItsXmlAndInfantryAlwaysHasOneOfEach()
    {
        TankBody.WeaponSlots = 0;
        TankBody.GearSlots = 0;
        Assert.IsTrue(TankBody.WeaponSlotCount == 1 && TankBody.GearSlotCount == 1, "a vehicle whose XML sets none has one of each (3217)");
        TankBody.WeaponSlots = 3;
        TankBody.GearSlots = 2;
        Assert.IsTrue(TankBody.WeaponSlotCount == 3 && TankBody.GearSlotCount == 2, "and as many as its XML sets");
        TankBody.WeaponSlots = 9;
        TankBody.GearSlots = 9;
        AssertEqual(6, TankBody.WeaponSlotCount, "at most 6 weapon slots");
        AssertEqual(4, TankBody.GearSlotCount, "and 4 gear slots");
        MarineBody.WeaponSlots = 3;
        AssertEqual(1, MarineBody.WeaponSlotCount, "a soldier always has one weapon slot");
        AssertEqual(1, MarineBody.GearSlotCount, "and one gear slot");
    }

    [TestMethod]
    public void ADesignNamesEachSlotsItemAndAnOlderFileLoadsWithOneOfEach()
    {
        TroopDesign design = Tanks($"{Cannon} + {Rifle}", "Vehicle Shield Projector + Repair Kit");
        Assert.IsNotNull(design, "a version 5 file loads");
        Assert.IsTrue(design.WeaponAt(2, 0) == Cannon && design.WeaponAt(2, 1) == Rifle, "each team's slots, in order");
        Assert.IsTrue(design.GearAt(0, 0) == "Vehicle Shield Projector" && design.GearAt(0, 1) == "Repair Kit");
        StringAssert.Contains(design.ToText(), $"Weapons={Cannon} + {Rifle}\n", "and saves them on one line, joined by +");
        StringAssert.Contains(design.ToText(), "Version=5\n");
        Assert.IsTrue(design.SurvivesSave(), "reading back what it saved");
        TroopDesign odd = Tanks(Cannon);
        odd.Weapons = new[] { "TEST_Odd+Gun" };
        Assert.IsFalse(odd.SurvivesSave(), "a weapon whose name holds a + would read back as two slots, so it is not saved");

        TroopDesign old = Tanks(Cannon, version: 4);
        Assert.IsNotNull(old, "a version 4 file still loads");
        Assert.IsTrue(old.WeaponAt(0, 0) == Cannon && old.WeaponAt(0, 1) == null, "with one weapon a team and the rest empty");
        Assert.IsTrue(ResourceManager.TryCreateTroop(old, Enemy, out Troop squad), "setup: a squad of it");
        Assert.IsTrue(squad.Units.All(u => u.WeaponSlots == 2 && u.WeaponIn(1) == null && u.Pieces == 3),
                      "each tank has its body's two weapon slots and two gear slots, the extra ones empty");
        Assert.IsTrue(ResourceManager.IsValidTroopDesign(old, "x"), "an empty extra weapon slot is allowed");
        Assert.IsFalse(ResourceManager.IsValidTroopDesign(Tanks($"- + {Cannon}"), "x"), "but the first weapon slot needs a weapon");
    }

    void Place(Troop tanks, Troop marines, float tankX, float marineX, float y = GroundFight.MiddleY)
    {
        tanks.UnitSpeed = 0f;
        foreach (TroopUnit unit in tanks.Units)
        {
            unit.X = tankX;
            unit.Y = y;
            unit.Cooldown = 0f;
            unit.SalvoLeft = 0;
            unit.EnsureMoreWeaponState();
            for (int i = 0; i < unit.WeaponSlots - 1; ++i)
            {
                unit.MoreCooldowns[i] = 0f;
                unit.MoreSalvoLeft[i] = 0;
            }
            unit.ClearTarget();
        }
        foreach (TroopUnit unit in marines.Units)
        {
            unit.Weapon = null;
            unit.HP = 1_000_000f;
            unit.X = marineX;
            unit.Y = y;
        }
    }

    Map<string, int> ShotsInSixSeconds(string weapons, float marineX = 100f)
    {
        DisarmBuildings(Homeworld);
        Assert.IsTrue(ResourceManager.TryCreateTroop(Tanks(weapons), Enemy, out Troop tanks), "setup: a squad of the design");
        Homeworld.AddTroop(tanks);
        Troop marines = ResourceManager.CreateTroop("Space Marine", Player);
        Homeworld.AddTroop(marines);
        Place(tanks, marines, 50f, marineX);

        var shots = new Map<string, int>();
        void Count(GroundShot shot)
        {
            if (shot.ShooterTroop == tanks)
                shots[shot.Weapon.UID] = shots.TryGetValue(shot.Weapon.UID, out int n) ? n + 1 : 1;
        }
        UState.EvtOnGroundShot += Count;
        for (int i = 0; i < 60; ++i)
            GroundFight.Update(Homeworld, 0.1f);
        UState.EvtOnGroundShot -= Count;
        Homeworld.Troops.TryRemoveTroop(tanks, quiet: true);
        Homeworld.Troops.TryRemoveTroop(marines, quiet: true);
        return shots;
    }

    static int Of(Map<string, int> shots, string weapon) => shots.TryGetValue(weapon, out int n) ? n : 0;

    [TestMethod]
    public void EachWeaponSlotFiresOnItsOwn()
    {
        int cannonAlone = Of(ShotsInSixSeconds(Cannon), Cannon);
        int rifleAlone = Of(ShotsInSixSeconds(Rifle), Rifle);
        Map<string, int> both = ShotsInSixSeconds($"{Cannon} + {Rifle}");
        AssertEqual(6, cannonAlone, "setup: each of the 3 tanks fires its cannon at once and again 3 s later, every 3 s at its full share");
        Assert.IsTrue(rifleAlone > cannonAlone, "setup: the rifle fires more often");
        AssertEqual(cannonAlone, Of(both, Cannon), "the cannon keeps its own rate beside the rifle (3219)");
        AssertEqual(rifleAlone, Of(both, Rifle), "and the rifle its own");
    }

    [TestMethod]
    public void AVehiclesOtherWeaponsCoolDownWhileItCrossesTheStagingArea()
    {
        DisarmBuildings(Homeworld);
        Homeworld.AddTroop(ResourceManager.CreateTroop("Space Marine", Player));
        Assert.IsTrue(ResourceManager.TryCreateTroop(Tanks($"{Cannon} + {Rifle}"), Enemy, out Troop tanks), "setup: a squad");
        Homeworld.AddTroop(tanks);
        TroopUnit tank = tanks.Units[0];
        Assert.IsTrue(GroundFight.InStaging(tank), "setup: it enters in the staging area");
        tank.MoreCooldowns[0] = 5f;
        GroundFight.Update(Homeworld, 1f);
        Assert.IsTrue(GroundFight.InStaging(tank), "setup: still crossing it");
        AssertEqual(0.001f, 4f, tank.MoreCooldowns[0], "its rifle's cooldown runs down as its cannon's does");
    }

    [TestMethod]
    public void EachWeaponSlotPicksItsOwnTarget()
    {
        Building b = OnlyArmedBuilding(Homeworld);
        Assert.IsTrue(ResourceManager.TryCreateTroop(Tanks($"{Cannon} + {Rifle}"), Enemy, out Troop tanks), "setup: a squad");
        Homeworld.AddTroop(tanks);
        Troop marines = ResourceManager.CreateTroop("Space Marine", Player);
        Homeworld.AddTroop(marines);
        Place(tanks, marines, b.FieldX - 40f, b.FieldX - 60f, b.FieldY);
        GroundFight.Update(Homeworld, 0.02f);
        TroopUnit tank = tanks.Units[0];
        Assert.AreSame(b, tank.TargetBuilding, "the cannon, preferring buildings, aims at the combat building");
        Assert.IsTrue(tank.MoreTargetBuildings[0] == null && marines.Units.Contains(tank.MoreTargets[0]),
                      "while the rifle, preferring troops, aims at a soldier (3219)");
    }

    [TestMethod]
    public void AnExtraWeaponFiresOnlyAtTargetsInItsReach()
    {
        Map<string, int> far = ShotsInSixSeconds($"{Cannon} + {Short}", marineX: 100f);
        Assert.IsTrue(Of(far, Cannon) > 0, "the cannon reaches the soldiers 50 away");
        AssertEqual(0, Of(far, Short), "the short gun, its reach 20, holds fire while the tank does not drive closer for it (3219)");
        Map<string, int> near = ShotsInSixSeconds($"{Cannon} + {Short}", marineX: 60f);
        Assert.IsTrue(Of(near, Short) > 0, "and fires once a soldier is within its reach");
    }

    [TestMethod]
    public void StrengthPriceAndATroopTypesRatingCountEverySlot()
    {
        Assert.IsTrue(ResourceManager.TryCreateTroop(Tanks($"{Cannon} + {Rifle}"), Enemy, out Troop tanks), "setup: a squad");
        float cannon = WeaponTemplate.GroundDamagePerSecond(ResourceManager.GetGroundWeaponOrNull(Cannon), hard: false);
        float rifle = WeaponTemplate.GroundDamagePerSecond(ResourceManager.GetGroundWeaponOrNull(Rifle), hard: false);
        AssertEqual(0.0001f, 3 * (cannon + rifle) * tanks.LevelDamageMultiplier, tanks.GroundDamagePerSecond(null, hard: false),
                    "both slots' damage, for the 3 tanks' worth the squad weighs (3219)");
        AssertEqual(0.001f, ResourceManager.TroopBodyCost("Spider Tank") + 3 * (7f + 4.5f), tanks.BaseCost, "and both slots' price");
        AssertEqual(0.001f, tanks.BaseCost, ResourceManager.TroopDesignCost(Tanks($"{Cannon} + {Rifle}")), "a design's price too");
        StringAssert.Contains(tanks.WeaponNames(), Rifle, "both weapons are named");
        StringAssert.Contains(tanks.WeaponNames(), Cannon);

        TroopDesign premade = ResourceManager.PremadeTroopDesign("Spider Tank");
        TroopDesign twinPremade = Tanks($"{Cannon} + {Cannon}");
        twinPremade.Name = "Spider Tank";
        try
        {
            ResourceManager.AddTroopDesignForTesting(twinPremade);
            AssertEqual(0.0001f, 3 * 2 * cannon, TankBody.GroundDamagePerSecond(null, hard: false), "a troop type rates its premade design's every slot");
        }
        finally
        {
            ResourceManager.AddTroopDesignForTesting(premade);
        }
    }

    [TestMethod]
    public void GearInEverySlotAddsUpAndAPieceGoesOnOnce()
    {
        TroopDesign design = Tanks(Cannon, "Vehicle Shield Projector + Repair Kit");
        Assert.IsTrue(ResourceManager.IsValidTroopDesign(design, "x"), "a shield and a repair kit");
        Assert.IsTrue(ResourceManager.TryCreateTroop(design, Enemy, out Troop tanks), "setup: a squad");
        TroopUnit tank = tanks.Units[0];
        Assert.IsTrue(tank.Equipment == "Vehicle Shield Projector" && tank.MoreGear[0] == "Repair Kit", "each in its slot");
        AssertEqual(0.001f, 10f, tanks.ShieldMaxOf(tank), "the shield counts");
        AssertEqual(0.001f, 0.4f, Troop.HealRateOf(tank), "and the kit beside it (3219)");
        float pieces = ResourceManager.PieceCost("Vehicle Shield Projector") + ResourceManager.PieceCost("Repair Kit");
        AssertEqual(0.001f, ResourceManager.TroopBodyCost("Spider Tank") + 3 * (7f + pieces), tanks.BaseCost, "and both are paid for");

        Assert.IsFalse(ResourceManager.IsValidTroopDesign(Tanks(Cannon, "Repair Kit + Repair Kit"), "x"),
                       "the same piece twice on a vehicle is not allowed (3220)");
        Assert.IsFalse(ResourceManager.IsValidTroopDesign(Tanks($"{Cannon} + {Rifle} + {Cannon}"), "x"),
                       "nor more weapons than the body's slots");
        Assert.IsFalse(ResourceManager.IsValidTroopDesign(Tanks(Cannon, "Vehicle Shield Projector + Repair Kit + Heavy Vehicle Shield"), "x"),
                       "nor more gear than its slots");
    }

    [TestMethod]
    public void TheAIFillsExtraWeaponSlotsWithTheOtherKindAndExtraGearWithItsNextBestPieces()
    {
        TankBody.WeaponSlots = 3;
        AddWeapon(Big, delay: 1f, range: 100f, target: GroundTarget.Units, cost: 5f, damage: 100f);
        AddWeapon(Siege, delay: 1f, range: 100f, target: GroundTarget.Buildings, cost: 5f, damage: 90f);
        Enemy.UnlockEmpireTroop("Spider Tank");
        Enemy.UnlockEmpireGroundWeapon(Big);
        Enemy.UnlockEmpireGroundWeapon(Siege);
        Enemy.UnlockEmpireGroundGear("Vehicle Shield Projector");
        Enemy.UnlockEmpireGroundGear("Heavy Vehicle Shield");
        Enemy.UnlockEmpireGroundGear("Repair Kit");
        TroopDesign design = Enemy.AutomaticTroopDesign("Spider Tank");
        Assert.IsTrue(design.WeaponAt(0, 0) == Big && design.WeaponAt(0, 1) == Siege && design.WeaponAt(0, 2) == Big,
                      "its best weapon, then its best for buildings, then its best again (3221)");
        string first = design.GearAt(0, 0);
        string second = design.GearAt(0, 1);
        Assert.AreEqual("Heavy Vehicle Shield", first, "its best piece first");
        Assert.IsTrue(second != null && second != first, "then its next best, never the same piece twice");
        Assert.IsTrue(ResourceManager.IsValidTroopDesign(design, "x"), "a design it can build");
    }

    [TestMethod]
    public void TheEditorFillsEmptiesCopiesAndClearsEachSlot()
    {
        var editor = new TroopDesignEditor(Player);
        Assert.IsTrue(editor.NewDesign(TankBody), "setup: a tank design");
        Assert.IsTrue(editor.WeaponSlots == 2 && editor.GearSlots == 2, "the editor knows the body's slots");
        Assert.IsTrue(editor.Put(LoadoutKind.Weapons, 0, Rifle, 1), "a weapon in the second slot");
        Assert.AreEqual(Rifle, editor.ItemOf(LoadoutKind.Weapons, 0, 1));
        Assert.IsTrue(editor.Remove(LoadoutKind.Weapons, 0, 1), "an extra weapon slot can be emptied");
        Assert.IsNull(editor.ItemOf(LoadoutKind.Weapons, 0, 1));
        Assert.IsFalse(editor.Remove(LoadoutKind.Weapons, 0, 0), "the first cannot");
        Assert.IsFalse(editor.Put(LoadoutKind.Weapons, 0, Rifle, 2), "nor is there a third slot");

        Assert.IsTrue(editor.Put(LoadoutKind.Gear, 0, "Repair Kit", 0), "setup: a kit in the first gear slot");
        Assert.IsTrue(editor.Put(LoadoutKind.Gear, 0, "Repair Kit", 1), "putting it in the second");
        Assert.IsTrue(editor.ItemOf(LoadoutKind.Gear, 0, 0) == null && editor.ItemOf(LoadoutKind.Gear, 0, 1) == "Repair Kit",
                      "moves it there, since a piece goes on once (3220)");

        Assert.IsTrue(editor.Put(LoadoutKind.Weapons, 0, Rifle, 1), "setup: the rifle back in the second slot");
        Assert.IsTrue(editor.CopyToAll(0), "Copy to all");
        Assert.IsTrue(editor.ItemOf(LoadoutKind.Weapons, 2, 1) == Rifle && editor.ItemOf(LoadoutKind.Gear, 2, 1) == "Repair Kit",
                      "copies every slot to every team");
        Assert.IsTrue(editor.Clear(2), "Clear");
        Assert.IsTrue(editor.ItemOf(LoadoutKind.Weapons, 2, 1) == null && editor.ItemOf(LoadoutKind.Gear, 2, 1) == null,
                      "gives the team its standard loadout back, the extra slots empty when it names none");
        Assert.IsTrue(editor.Squad.Units[0].MoreWeapons[0] == Rifle, "and the squad it shows carries what the design says");
    }

    [TestMethod]
    public void ADesignEditedOneSlotAtATimeSavesAndReadsBackTheSame()
    {
        var editor = new TroopDesignEditor(Player);
        Assert.IsTrue(editor.NewDesign(TankBody), "setup: a tank design whose premade names one weapon for every team");
        Assert.IsTrue(editor.Put(LoadoutKind.Weapons, 1, Rifle, 1), "setup: a rifle in team 2's second slot");
        Assert.IsTrue(editor.Design.SurvivesSave(), "it saves (3224)");
        TroopDesign back = TroopDesign.Parse("x", editor.Design.ToText());
        Assert.IsTrue(back.WeaponAt(0, 0) == editor.Design.WeaponAt(0, 0) && back.WeaponAt(1, 1) == Rifle && back.WeaponAt(2, 1) == null,
                      "and every team reads back as it was");

        Assert.IsTrue(editor.Edit(Tanks($"{Cannon} + {Rifle}")), "setup: a design whose one entry arms every team with both");
        Assert.IsTrue(editor.Put(LoadoutKind.Weapons, 1, Short, 0), "setup: another first weapon for team 2");
        back = TroopDesign.Parse("x", editor.Design.ToText());
        Assert.IsTrue(back.WeaponAt(1, 0) == Short && back.WeaponAt(1, 1) == Rifle && back.WeaponAt(2, 1) == Rifle,
                      "every team keeps the second weapon the shared entry gave it");
        Assert.IsTrue(editor.Design.SurvivesSave());
    }

    [TestMethod]
    public void ASquadsExtraSlotsSurviveASave()
    {
        Assert.IsTrue(ResourceManager.TryCreateTroop(Tanks($"{Cannon} + {Rifle}", "Vehicle Shield Projector + Repair Kit"), Enemy, out Troop tanks),
                      "setup: a squad");
        TroopDesign twin = Tanks($"{Cannon} + {Rifle}", "Vehicle Shield Projector + Repair Kit");
        ResourceManager.AddTroopDesignForTesting(twin);
        Homeworld.AddTroop(tanks);
        tanks.Units[0].MoreCooldowns[0] = 0.75f;
        AddHomeWorldToEmpire(new Vector2(-400_000), Enemy);

        var save = Universe.Save("UnitTest.MultiSlot", throwOnError: true);
        UniverseScreen loaded = LoadSave(save.SaveFile);
        Troop back = loaded.UState.GetPlanet(Homeworld.Id).Troops.FieldTroops.First();
        TroopUnit tank = back.Units[0];
        Assert.IsTrue(tank.WeaponIn(1) == Rifle && tank.MoreGear[0] == "Repair Kit", "a loaded tank keeps its extra weapon and gear");
        AssertEqual(0.001f, 0.75f, tank.MoreCooldowns[0], "and where its extra weapon's cooldown stood");
    }
}
