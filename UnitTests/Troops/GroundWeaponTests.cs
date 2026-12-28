using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDUtils;
using Ship_Game;
using Ship_Game.Data;
using Ship_Game.Gameplay;
using Ship_Game.GameScreens.LoadGame;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Troops;

/// <summary>
/// Ground weapons load from the GroundWeapons folder in the weapon XML format, all with the Ground tag, in a mod too. No
/// weapon is made from a troop's or building's old numbers. A tech unlocks ground weapons through its
/// GroundWeaponsUnlocked list; a federation gets its members' unlocked ground weapons. A combat building has its XML's
/// slot count, or one slot when it attacks and its XML sets none, and fires in its first slot the weapon its owner's
/// Balanced automatic setting picks by each unlocked weapon's reference fights as a building's, with the empire's weapon
/// techs (3796); these tests give the empire harmless reference enemies that stop 30 away, so a fight is decided by how
/// soon the building kills them. While its owner has none, it fires the default its XML names.
/// </summary>
[TestClass]
public class GroundWeaponTests : StarDriveTest
{
    const string Carrier = "TEST_Excalibur-Class Supercarrier";
    const string Rifle = "TEST_GroundRifle";
    const string Cannon = "TEST_GroundCannon";
    const string Piece = "TEST_GroundPiece";
    readonly Planet Homeworld;

    public GroundWeaponTests()
    {
        LoadStarterShips(Carrier);
        CreateUniverseAndPlayerEmpire();
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
        FieldSetup.GiveHarmlessReferenceEnemies(Player);
    }

    readonly Array<Building> TestBuildings = new();

    [TestCleanup]
    public void RemoveTestWeapons()
    {
        ResourceManager.RemoveGroundWeaponForTesting(Rifle);
        ResourceManager.RemoveGroundWeaponForTesting(Cannon);
        ResourceManager.RemoveGroundGearForTesting(Piece);
        FieldSetup.RemoveHarmlessReferenceGun();
        for (int i = TestBuildings.Count - 1; i >= 0; --i)
            ResourceManager.RemoveBuildingForTesting(TestBuildings[i]);
    }

    Building AddGroundDefense(string name, float interceptChance, float shield)
    {
        Building b = ResourceManager.GetBuildingTemplate("Bunker").Clone();
        b.Name = name;
        b.InterceptChance = interceptChance;
        b.PlanetaryShieldStrengthAdded = shield;
        b.Maintenance = 0f;
        TestBuildings.Add(ResourceManager.AddBuildingForTesting(b));
        return b;
    }

    [TestMethod]
    public void TheAIRatesACombatBuildingByItsGroundStrengthShieldAndInterceptionAsWellAsItsSpaceWeapon()
    {
        Building defense = AddGroundDefense("TEST_GroundDefense", 0f, 0f);
        Assert.IsTrue(defense.IsMilitary && !defense.IsWeapon, "setup: a combat building with no space weapon");
        float Rated() => defense.MilitaryStrengthAt(Homeworld);

        float ground = Rated();
        AssertGreaterThan(ground, 0f, "its ground strength rates it, where only a space weapon did (3929)");
        defense.InterceptChance = 20f;
        float intercepting = Rated();
        AssertGreaterThan(intercepting, ground, "an intercept chance adds to it");
        defense.PlanetaryShieldStrengthAdded = 300f;
        AssertGreaterThan(Rated(), intercepting, "and so does a planetary shield");
    }

    [TestMethod]
    public void AColonyBuildsTheCombatBuildingThatScoresMostForItsCostNotTheFirstUnlocked()
    {
        Building weak = AddGroundDefense("TEST_WeakDefense", 0f, 0f);
        Building strong = AddGroundDefense("TEST_StrongDefense", 20f, 100_000f);
        Player.UnlockEmpireBuilding(weak.Name);
        Player.UnlockEmpireBuilding(strong.Name);
        Homeworld.GovGroundDefense = true;
        Homeworld.RefreshBuildingsWeCanBuildHere();

        Homeworld.TryBuildMilitaryBuilding(budget: 1000f);

        Assert.IsTrue(Homeworld.ConstructionQueue.Any(q => q.Building?.Name == strong.Name),
                      "the shared template is scored for this planet, so the stronger building wins (3929)");
        Assert.IsFalse(Homeworld.ConstructionQueue.Any(q => q.Building?.Name == weak.Name), "and the first unlocked one is not built");
    }

    IWeaponTemplate Picked() => Player.AutomaticBuildingWeapon(0);

    static WeaponTemplate AddWeapon(string uid, float damage, float hitChance, float fireDelay, bool kinetic = false,
                                    GroundTarget target = GroundTarget.Any, float effective = 0f, float max = 0f)
    {
        WeaponTemplate w = new()
        {
            UID = uid, Name = uid, GroundDamageSoft = damage, GroundDamageHard = damage, HitChance = hitChance, FireDelay = fireDelay, Tag_Kinetic = kinetic,
            GroundTarget = target, GroundMount = GroundMount.Vehicle, GroundEffectiveRange = effective, GroundMaxRange = max,
        };
        ResourceManager.AddGroundWeaponForTesting(w);
        return w;
    }

    static void WithTechGroundWeapons(Technology tech, System.Action test)
    {
        Technology.UnlockedGroundWeapon[] original = tech.GroundWeaponsUnlocked.ToArray();
        try
        {
            test();
        }
        finally
        {
            tech.GroundWeaponsUnlocked.Clear();
            tech.GroundWeaponsUnlocked.AddRange(original);
        }
    }

    [TestMethod]
    public void ACombatBuildingThatAttacksHasOneSlotUnlessItsXmlSetsACount()
    {
        Building bunker = ResourceManager.GetBuildingTemplate("Bunker").Clone();
        bunker.GroundWeaponSlots = 0;
        AssertEqual(1, Building.GroundSlotsOf(bunker), "Bunker with no slot count, and it attacks");
        bunker.GroundWeaponSlots = 2;
        AssertEqual(2, Building.GroundSlotsOf(bunker), "a slot count in the XML is used");
    }

    [TestMethod]
    public void ABuildingThatNeverAttacksHasNoSlots()
    {
        AssertEqual(0, Building.GroundSlotsOf(new Building { Name = "TEST_Quiet", Attackable = true }),
                    "a building troops can attack, with no attack values and no GroundWeaponSlots, has no slots");
        AssertEqual(1, Building.GroundSlotsOf(new Building { Name = "TEST_Armed", Attackable = true, SoftAttack = 1 }),
                    "with an attack value, one");
        AssertEqual(2, Building.GroundSlotsOf(new Building { Name = "TEST_Slots", Attackable = true, GroundWeaponSlots = 2 }),
                    "and with GroundWeaponSlots, that many");

        Building mine = ResourceManager.GetBuildingTemplate("Nano Mine");
        AssertEqual(0, mine.GroundSlots, "a building that cannot be attacked has no slots");
    }

    [TestMethod]
    public void ABuildingFiresItsOwnersStrongestUnlockedWeaponOrItsDefault()
    {
        Building bunker = ResourceManager.CreateBuilding(Homeworld, ResourceManager.GetBuildingTemplate("Bunker"));
        Assert.IsTrue(ResourceManager.GetGroundWeapon(bunker.DefaultGroundWeapon, out IWeaponTemplate byDefault),
                      "setup: the Bunker's XML names an existing default weapon");
        Assert.AreSame(byDefault, bunker.GroundWeapon(0, null), "no owner: the default its XML names");

        AddWeapon(Rifle, damage: 4000f, hitChance: 50f, fireDelay: 2f);
        Player.UnlockEmpireGroundWeapon(Rifle);
        for (int slot = 0; slot < bunker.GroundSlots; ++slot)
            Assert.AreEqual(Rifle, bunker.GroundWeapon(slot, Player).UID, $"slot {slot}: the owner's strongest unlocked weapon");
        Assert.IsNull(bunker.GroundWeapon(bunker.GroundSlots, Player), "past the last slot there is none");
    }

    [TestMethod]
    public void TheBuildingPickIsTheWeaponWhoseFightsGoBestWithTheEmpiresTechs()
    {
        AddWeapon(Rifle, damage: 60f, hitChance: 50f, fireDelay: 2f);
        AddWeapon(Cannon, damage: 100f, hitChance: 50f, fireDelay: 5f, kinetic: true);
        Player.UnlockEmpireGroundWeapon(Rifle);
        Player.UnlockEmpireGroundWeapon(Cannon);
        Assert.AreEqual(Rifle, Picked().UID, "the rifle's 30 a second beats the cannon's 20, against soldiers and through a tank's armor");

        Player.data.WeaponTags[WeaponTag.Kinetic].Damage = 1f;
        Player.GroundWeaponBonusesChanged();
        Assert.AreEqual(Cannon, Picked().UID, "a +100% kinetic damage tech gives the cannon 40 a second");
    }

    [TestMethod]
    public void TheBuildingWeaponPickFollowsANewUnlockAndANewWeaponTechAtOnce()
    {
        float kinetic = Player.data.WeaponTags[WeaponTag.Kinetic].Damage;
        AddWeapon(Rifle, damage: 60f, hitChance: 50f, fireDelay: 2f);
        AddWeapon(Cannon, damage: 58.2f / (1f + kinetic), hitChance: 50f, fireDelay: 2f, kinetic: true);
        Player.UnlockEmpireGroundWeapon(Cannon);
        Assert.AreEqual(Cannon, Picked().UID, "setup: the only weapon unlocked is picked");

        Player.UnlockEmpireGroundWeapon(Rifle);
        Assert.AreEqual(Rifle, Picked().UID, "a new unlock is picked at once: 60 a shot to the cannon's 58.2");

        Player.GetTechEntry("OrdnanceDevelopment").UnlockBonus(Player);
        Assert.AreEqual(Cannon, Picked().UID, "and a +5% kinetic damage tech is counted at once");
    }

    [TestMethod]
    public void ABuildingNeverPicksAWeaponThatFiresAtUnitsFirstButStillPicksTheStrongestOfTheRest()
    {
        AddWeapon(Rifle, damage: 600f, hitChance: 50f, fireDelay: 2f, target: GroundTarget.Units);
        AddWeapon(Cannon, damage: 1000f, hitChance: 50f, fireDelay: 5f, target: GroundTarget.Buildings);
        Player.UnlockEmpireGroundWeapon(Rifle);
        Player.UnlockEmpireGroundWeapon(Cannon);

        Assert.AreEqual(Cannon, Picked().UID,
                        "the rifle has more damage per second, 300 to the cannon's 200, but fires at units first");
        Building bunker = ResourceManager.CreateBuilding(Homeworld, ResourceManager.GetBuildingTemplate("Bunker"));
        Assert.AreEqual(Cannon, bunker.GroundWeapon(0, Player).UID, "so a building slot fires the cannon");
    }

    static float RawDps(IWeaponTemplate w) => w.GroundDamageSoft * w.HitChance / 100f / w.FireDelay;

    [TestMethod]
    public void AShortRangedWeaponLosesTheBuildingPickDespiteMoreDamagePerSecond()
    {
        WeaponTemplate shortGun = AddWeapon(Rifle, damage: 200f, hitChance: 60f, fireDelay: 1f, effective: 10f, max: 15f);
        WeaponTemplate longGun = AddWeapon(Cannon, damage: 120f, hitChance: 60f, fireDelay: 1f, effective: 30f, max: 60f);
        Assert.IsTrue(RawDps(shortGun) > RawDps(longGun), "setup: the short-ranged gun has more damage per second");
        Player.UnlockEmpireGroundWeapon(Rifle);
        Player.UnlockEmpireGroundWeapon(Cannon);

        Assert.IsTrue(Player.BuildingPickDamagePerSecond(shortGun) < Player.BuildingPickDamagePerSecond(longGun),
                      "at 30 units, past its max range of 15, its chance falls below the longer gun's");
        Assert.AreEqual(Cannon, Picked().UID, "so a building, its enemies stopping 30 away, takes the longer gun");
    }

    [TestMethod]
    public void AMeleeWeaponIsRatedForABuildingAtTheQuarterFloorOfItsChance()
    {
        WeaponTemplate claws = AddWeapon(Rifle, damage: 300f, hitChance: 80f, fireDelay: 1f, effective: 2.5f, max: 5f);
        WeaponTemplate gun = AddWeapon(Cannon, damage: 200f, hitChance: 60f, fireDelay: 1f, effective: 30f, max: 60f);
        Assert.IsTrue(RawDps(claws) > RawDps(gun), "setup: the claws have more damage per second and may be picked");
        Player.UnlockEmpireGroundWeapon(Rifle);
        Player.UnlockEmpireGroundWeapon(Cannon);

        AssertEqual(0.001f, RawDps(claws) * GroundFight.LeastHitShare * (claws.HitChance - GroundFight.ReferenceSoldierSpeed) / claws.HitChance,
                    Player.BuildingPickDamagePerSecond(claws),
                    "at 30 units a weapon of range 5 hits at the quarter floor of what a soldier's speed leaves of its chance (3494)");
        Assert.AreEqual(Cannon, Picked().UID, "so the ranged gun beats it for a building");
    }

    [TestMethod]
    public void BetweenEquallyStrongWeaponsTheFirstByNameIsPicked()
    {
        AddWeapon(Rifle, damage: 60f, hitChance: 50f, fireDelay: 2f);
        AddWeapon(Cannon, damage: 60f, hitChance: 50f, fireDelay: 2f);
        Player.UnlockEmpireGroundWeapon(Rifle);
        Player.UnlockEmpireGroundWeapon(Cannon);
        Assert.AreEqual(Cannon, Picked().UID, "the pick does not depend on the unlock order");
    }

    [TestMethod]
    public void AnEmpireLoadedWithoutTheGroundTagGetsIt()
    {
        EmpireData saved = new();
        saved.WeaponTags.Remove(WeaponTag.Ground);
        EmpireData data = ((IEmpireData)saved).CreateInstance(copyTraits: false);
        Assert.IsTrue(data.WeaponTags.ContainsKey(WeaponTag.Ground), "the missing tag is added with no bonus");
    }

    [TestMethod]
    public void AGroundDamageTechRaisesEveryGroundWeapon()
    {
        WeaponTemplate rifle = AddWeapon(Rifle, damage: 6f, hitChance: 50f, fireDelay: 2f);
        AssertEqual(0.001f, 1.5f, WeaponTemplate.GroundDamagePerSecondWithTechs(rifle, Player.data, hard: false), "before the tech");
        Player.data.WeaponTags[WeaponTag.Ground].Damage = 0.5f;
        AssertEqual(0.001f, 2.25f, WeaponTemplate.GroundDamagePerSecondWithTechs(rifle, Player.data, hard: false), "after a +50% ground damage tech");
    }

    [TestMethod]
    public void ATechUnlocksTheGroundWeaponsItLists()
    {
        AddWeapon(Rifle, damage: 4f, hitChance: 50f, fireDelay: 2f);
        AddWeapon(Cannon, damage: 4f, hitChance: 50f, fireDelay: 2f);
        TechEntry entry = Player.GetTechEntry("Armor");
        Assert.IsFalse(entry.Unlocked, "setup: the tech is not researched yet");
        WithTechGroundWeapons(entry.Tech, () =>
        {
            entry.Tech.GroundWeaponsUnlocked.Add(new() { Name = Rifle, Type = "ALL" });
            entry.Tech.GroundWeaponsUnlocked.Add(new() { Name = Cannon, Type = "NoSuchRace" });

            Player.UnlockTech("Armor", TechUnlockType.Normal);

            Assert.IsTrue(Player.IsGroundWeaponUnlocked(Rifle), "a weapon for every race is unlocked");
            Assert.IsFalse(Player.IsGroundWeaponUnlocked(Cannon), "a weapon for another race is not");
        });
    }

    [TestMethod]
    public void AGroundWeaponForTheEmpiresRaceMakesTheTechsContentRestrictedToIt()
    {
        AddWeapon(Rifle, damage: 4f, hitChance: 50f, fireDelay: 2f);
        TechEntry entry = Player.GetTechEntry("KineticWeapons");
        WithTechGroundWeapons(entry.Tech, () =>
        {
            entry.Tech.GroundWeaponsUnlocked.Clear();
            Assert.IsFalse(entry.ContentRestrictedTo(Player), "setup: nothing in it is for the player's race only");
            entry.Tech.GroundWeaponsUnlocked.Add(new() { Name = Rifle, Type = Player.data.Traits.ShipType });
            Assert.IsTrue(entry.ContentRestrictedTo(Player), "the weapon is for the player's race only");
        });
    }

    [TestMethod]
    public void ATroopForTheEmpiresRaceDoesNotMakeTheTechsContentRestrictedToIt()
    {
        Assert.AreEqual("Terran", Player.data.Traits.ShipType, "setup: a Terran player");
        foreach (string uid in new[] { "Armor", "FighterTheory" })
        {
            TechEntry entry = Player.GetTechEntry(uid);
            Assert.IsTrue(entry.Tech.TroopsUnlocked.Any(t => t.Type == "Terran"), $"setup: {uid} unlocks a vehicle for the Terrans only");
            Assert.IsFalse(entry.ContentRestrictedTo(Player),
                           $"{uid}: no other race can get a race's troop, so it leaves the technology to be leeched, stolen and traded as any other (3338)");
        }
    }

    [TestMethod]
    public void ATroopMakesATechAGroundCombatTechOnlyWhenNothingElseItUnlocksGivesItAType()
    {
        Technology troopsOnly = new() { UID = "TEST_TroopTech" };
        troopsOnly.TroopsUnlocked.Add(new() { Name = "Space Marine", Type = "Terran" });
        troopsOnly.UpdateTechnologyTypesFromUnlocks();
        Assert.IsTrue(troopsOnly.TechnologyTypes.SetEquals(new[] { TechnologyType.GroundCombat }), "a tech of troops alone is a ground combat tech");

        Technology fighters = ResourceManager.Tech("FighterTheory");
        Assert.IsTrue(fighters.TroopsUnlocked.Count > 0, "setup: Fighter Theory unlocks the Terrans' gunship");
        Assert.IsFalse(fighters.TechnologyTypes.Contains(TechnologyType.GroundCombat),
                       "but stays the ship tech its modules make it for the AI's research, for every race (3335)");
        Assert.IsTrue(Player.GetTechEntry("FighterTheory").IsPrimaryShipTech(), "so the AI still looks for it among ship techs");
        Assert.IsTrue(ResourceManager.Tech("Armor").TechnologyTypes.Contains(TechnologyType.GroundCombat),
                      "while Armor, which unlocks only ground things, stays a ground combat tech");
    }

    [TestMethod]
    public void AGroundWeaponDoesNotChangeATechsType()
    {
        AddWeapon(Rifle, damage: 4f, hitChance: 50f, fireDelay: 2f);
        Technology tech = new() { UID = "TEST_GroundTech" };
        tech.GroundWeaponsUnlocked.Add(new() { Name = Rifle });
        tech.UpdateTechnologyTypesFromUnlocks();
        Assert.IsFalse(tech.TechnologyTypes.Contains(TechnologyType.GroundCombat), "a ground weapon leaves AI research as it was");
        Assert.IsTrue(tech.TechnologyTypes.Contains(TechnologyType.General), "a tech that unlocks only ground weapons stays general");

        tech.BonusUnlocked.Add(new() { Name = "TEST_Bonus" });
        Assert.IsFalse(tech.UnlocksBonusOnly(), "a tech with a bonus and a ground weapon unlocks content too");
    }

    [TestMethod]
    public void AFederationGetsItsMembersUnlockedGroundWeapons()
    {
        AddWeapon(Rifle, damage: 4f, hitChance: 50f, fireDelay: 2f);
        Enemy.UnlockEmpireGroundWeapon(Rifle);
        Assert.IsFalse(Player.IsGroundWeaponUnlocked(Rifle), "setup: only the enemy has it");

        Player.AbsorbEmpire(Enemy);

        Assert.IsTrue(Player.IsGroundWeaponUnlocked(Rifle), "the federation has it");
    }

    [TestMethod]
    public void UnlockedGroundWeaponsUnitSlotsArmorAndSpeedAreSaved()
    {
        Assert.AreEqual(5f, new Troop().UnitSpeed, "a troop XML without a speed has the default");
        AddWeapon(Rifle, damage: 4f, hitChance: 50f, fireDelay: 2f);
        Player.UnlockEmpireGroundWeapon(Rifle);

        Troop marked = ResourceManager.CreateTroop("Space Marine", Player);
        marked.Units[0].Weapon = Rifle;
        marked.Units[0].Equipment = "TEST_Plate";
        marked.Units[0].MoreGear[0] = "TEST_Shield";
        marked.Units[1].MoreGear[0] = null;
        string secondWeapon = marked.Units[1].Weapon;
        marked.UnitArmor = 3;
        marked.UnitAPResist = 2;
        marked.UnitSpeed = 7f;
        Assert.IsTrue(marked.TryLandTroop(Homeworld), "setup: the troop lands");

        Troop plain = ResourceManager.CreateTroop("Space Marine", Player);
        plain.UnitArmor = 0;
        plain.UnitSpeed = 0f;
        Assert.IsTrue(plain.TryLandTroop(Homeworld), "setup: the second troop lands");
        UState.StarDate = 1001f;

        SavedGame save = Universe.Save("UnitTest.GroundWeapons", throwOnError: true);
        UniverseScreen loaded = LoadSave(save.SaveFile);

        Assert.IsNotNull(loaded, "setup: the save loads");
        Assert.IsTrue(loaded.UState.Player.IsGroundWeaponUnlocked(Rifle), "the unlocked ground weapon is saved");
        Troop[] troops = loaded.UState.GetPlanet(Homeworld.Id).Troops.GetTroopsOf(loaded.UState.Player).ToArray();
        Troop loadedMarked = troops.First(t => t.UnitSpeed == 7f);
        Troop loadedPlain = troops.First(t => t.UnitSpeed != 7f);
        Assert.AreEqual(Rifle, loadedMarked.Units[0].Weapon, "a unit's weapon is saved");
        Assert.AreEqual(secondWeapon, loadedMarked.Units[1].Weapon, "each unit keeps its own weapon");
        Assert.AreEqual("TEST_Plate", loadedMarked.Units[0].Equipment, "a unit's piece in its first equipment slot is saved");
        Assert.AreEqual("TEST_Shield", loadedMarked.Units[0].MoreGear[0], "and the one in its second");
        Assert.IsNull(loadedMarked.Units[1].MoreGear[0], "an empty equipment slot stays empty");
        AssertEqual(3f, loadedMarked.UnitArmor, "armor is saved");
        AssertEqual(0f, loadedPlain.UnitArmor, "no armor comes back as none");
        AssertEqual(2, loadedMarked.UnitAPResist, "and so is AP resist (3439)");
        AssertEqual(0, loadedPlain.UnitAPResist, "none comes back as none");
        AssertEqual(0f, loadedPlain.UnitSpeed, "a speed of 0 is saved, though the default is 5");
    }

    static Troop SoldierUnlockedBy(Technology tech, string race)
    {
        foreach (Technology.UnlockedTroop unlocked in tech.TroopsUnlocked)
            if (unlocked.Type == race && ResourceManager.GetTroopTemplate(unlocked.Name, out Troop troop))
                return troop;
        return null;
    }

    [TestMethod]
    public void ATechShowsTheGroundWeaponsItUnlocksUnderTheSoldierOfTheirRace()
    {
        Technology colonization = ResourceManager.Tech("Colonization");
        string race = Player.data.Traits.ShipType;
        Troop playersSoldier = SoldierUnlockedBy(colonization, race);
        Assert.IsNotNull(playersSoldier, $"setup: the first tech gives the {race} their soldier");
        Assert.AreNotEqual("Kulrathi", race, "setup: the player is not Kulrathi");
        var before = new Array<Technology.UnlockedGroundWeapon>(colonization.GroundWeaponsUnlocked);
        colonization.GroundWeaponsUnlocked.Add(new() { Name = "Laser Rifle", Type = race });
        colonization.GroundWeaponsUnlocked.Add(new() { Name = "Rail Rifle", Type = "Kulrathi" });
        try
        {
            ShowsTheWeaponsOfThePlayersRace(colonization, playersSoldier);
        }
        finally
        {
            colonization.GroundWeaponsUnlocked = before;
        }
    }

    void ShowsTheWeaponsOfThePlayersRace(Technology colonization, Troop playersSoldier)
    {
        Array<UnlockItem> unlocks = UnlockItem.CreateUnlocksList(colonization, Player);
        UnlockItem[] weapons = unlocks.Filter(u => u.Type == UnlockType.GroundWeapon);
        int forThePlayer = colonization.GroundWeaponsUnlocked.Count(w => Technology.IsTypeUnlockableBy(w.Type, Player));
        Assert.IsTrue(forThePlayer >= 2 && forThePlayer < colonization.GroundWeaponsUnlocked.Count,
                      "setup: the tech unlocks weapons for every race, one for the player's race and one for another's");
        AssertEqual(forThePlayer, weapons.Length, "every ground weapon the player's race gets is shown, and no other race's");
        Troop vehicle = UnlockItem.VehicleOf("ALL", Player);
        foreach (UnlockItem item in weapons)
        {
            if (item.groundWeapon.GroundMount == GroundMount.Vehicle)
                Assert.AreSame(vehicle ?? playersSoldier, item.carrier, $"{item.Title}, a vehicle's weapon, shows the race's vehicle, or its soldier while it has none");
            else
                Assert.AreSame(playersSoldier, item.carrier, $"{item.Title} shows the soldier of the player's race");
            Assert.AreEqual(WeaponTemplate.GroundDisplayName(item.groundWeapon), item.Title, "under the weapon's own name");
        }
        AssertEqual(unlocks.Count, colonization.NumStuffUnlocked(Player), "the research screen's + counts them too");
        Array<UnlockItem> firstFour = UnlockItem.CreateUnlocksList(colonization, Player, maxUnlocks: 4);
        Assert.IsTrue(colonization.BuildingsUnlocked.Count > 0 && firstFour.All(u => u.Type != UnlockType.GroundWeapon),
                      "a tech's four icons on the tree show its buildings before its ground weapons");

        Troop swordsbear = SoldierUnlockedBy(colonization, "Kulrathi");
        Assert.IsNotNull(swordsbear, "setup: the Kulrathi have their own soldier");
        Assert.AreSame(swordsbear, UnlockItem.SoldierOf("Kulrathi", Player), "a weapon only the Kulrathi get shows their soldier");
        Assert.AreSame(playersSoldier, UnlockItem.SoldierOf("ALL", Player), "a weapon every race gets shows the player's soldier");
    }

    [TestMethod]
    public void ATechShowsAVehiclesWeaponUnderTheRacesVehicleOrItsSoldierWithoutOne()
    {
        Technology tech = ResourceManager.TechsList.First(t => t.GroundWeaponsUnlocked.Any(w => w.Name == "Mass Driver"));
        UnlockItem MassDriverFor(Empire e)
            => UnlockItem.CreateUnlocksList(tech, e).First(u => u.Type == UnlockType.GroundWeapon && u.groundWeapon.UID == "Mass Driver");
        Empire opteris = UState.CreateEmpire(ResourceManager.MajorRaces.First(r => r.Traits.ShipType == "Opteris"), isPlayer: false);
        Assert.AreEqual("Spider Tank", MassDriverFor(opteris).carrier?.Name, "soldiers cannot carry it, so the Opteris see it on their Spider Tank (3322)");

        Assert.AreEqual("Terran", Player.data.Traits.ShipType, "setup: a Terran player");
        Assert.AreEqual("Federation Battle Tank", MassDriverFor(Player).carrier?.Name,
                        "the Terrans see it on their Federation Battle Tank, the vehicle of their cheapest technology (3064, 3331)");

        Empire vulfen = UState.CreateEmpire(ResourceManager.MajorRaces.First(r => r.Traits.ShipType == "Vulfen"), isPlayer: false);
        Assert.AreEqual("Vulfar War Wagon", MassDriverFor(vulfen).carrier?.Name, "the Vulfen see it on their War Wagon");
        Technology armor = ResourceManager.TechsList.First(t => t.UID == "Armor");
        Technology fighters = ResourceManager.TechsList.First(t => t.UID == "FighterTheory");
        Technology.UnlockedTroop wagon = armor.TroopsUnlocked.First(u => u.Name == "Vulfar War Wagon");
        Technology.UnlockedTroop howler = fighters.TroopsUnlocked.First(u => u.Name == "Vulfar Howler");
        armor.TroopsUnlocked.Remove(wagon);
        fighters.TroopsUnlocked.Remove(howler);
        try
        {
            Assert.IsNull(UnlockItem.VehicleOf("ALL", vulfen), "setup: with no technology unlocking their vehicles the Vulfen have none");
            Assert.AreSame(UnlockItem.SoldierOf("ALL", vulfen), MassDriverFor(vulfen).carrier, "so a race without one sees the weapon on its soldier");
        }
        finally
        {
            armor.TroopsUnlocked.Add(wagon);
            fighters.TroopsUnlocked.Add(howler);
        }
        Assert.IsFalse(UnlockItem.SoldierOf("ALL", Player).IsVehicle, "and a soldier's weapon still shows a soldier");
    }

    [TestMethod]
    public void ATechShowsAGroundWeaponsPictureKeepingItsShapeAndItsCarrierUntilItHasOne()
    {
        UnlockItem rifle = UnlockItem.CreateUnlocksList(ResourceManager.Tech("Colonization"), Player)
                                     .First(u => u.Type == UnlockType.GroundWeapon && u.groundWeapon.UID == "Basic Rifle");
        SubTexture picture = ResourceManager.TextureOrNull(rifle.groundWeapon.GroundPicture);
        Assert.IsNotNull(picture, "setup: the Basic Rifle has a picture");
        Assert.AreSame(picture, rifle.Icon, "the rifle's own picture, not the soldier who carries it");
        var box = new RectF(100, 200, 64, 64);
        RectF fitted = rifle.FitIcon(box);
        Assert.AreEqual(64f, fitted.W, "as wide as the icon's box");
        Assert.AreEqual(42f, fitted.H, "and as tall as its 3:2 shape allows in whole pixels, not stretched");
        Assert.AreEqual(box.CenterY, fitted.CenterY, 1f, "in the middle of the box");

        Technology tech = ResourceManager.TechsList.First(t => t.GroundWeaponsUnlocked.Any(w => w.Name == "Mass Driver"));
        Assert.IsTrue(ResourceManager.GetGroundWeapon("Mass Driver", out IWeaponTemplate driver), "setup: the Mass Driver");
        var template = (WeaponTemplate)driver;
        string kept = template.GroundPicture;
        try
        {
            template.GroundPicture = null;
            UnlockItem massDriver = UnlockItem.CreateUnlocksList(tech, Player).First(u => u.groundWeapon?.UID == "Mass Driver");
            Assert.AreSame(massDriver.carrier.IconTexture, massDriver.Icon, "a weapon with no picture still shows its carrier");
            Assert.AreEqual(box, massDriver.FitIcon(box), "filling the box as before");
        }
        finally
        {
            template.GroundPicture = kept;
        }
    }

    [TestMethod]
    public void EveryTechsUnlockCountMatchesTheUnlocksTheResearchScreenShows()
    {
        foreach (Technology tech in ResourceManager.TechsList)
            AssertEqual(UnlockItem.CreateUnlocksList(tech, Player).Count, tech.NumStuffUnlocked(Player), tech.UID);
    }

    [TestMethod]
    public void TheResearchScreenGivesAGroundWeaponsOrPiecesDescriptionAndNoStats()
    {
        WeaponTemplate rifle = AddWeapon(Rifle, damage: 1.85f, hitChance: 70f, fireDelay: 0.92f);
        rifle.GroundDescriptionIndex = (int)GameText.GroundWeaponBasicRifleDesc;
        UnlockItem Weapon() => new("TEST", Player, new Technology.UnlockedGroundWeapon { Name = Rifle, Type = "ALL" });
        Assert.AreEqual(Localizer.Token(GameText.GroundWeaponBasicRifleDesc), Weapon().Description, "a weapon's is the text its XML names (3873)");
        rifle.GroundDescriptionIndex = 0;
        Assert.AreEqual("", Weapon().Description, "and nothing shows under the name of one naming none");

        GroundGear vest = new() { UID = Piece, GroundMount = GroundMount.Infantry, DescriptionIndex = (int)GameText.FlakVestDesc };
        ResourceManager.AddGroundGearForTesting(vest);
        UnlockItem Gear() => new("TEST", Player, new Technology.UnlockedGroundGear { Name = Piece, Type = "ALL" });
        Assert.AreEqual(Localizer.Token(GameText.FlakVestDesc), Gear().Description, "a piece's too");
        vest.DescriptionIndex = 0;
        Assert.AreEqual("", Gear().Description, "and nothing for one naming none");
    }
}
