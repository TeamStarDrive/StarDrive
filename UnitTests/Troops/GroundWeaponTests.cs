using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Data;
using Ship_Game.Gameplay;
using Ship_Game.GameScreens.LoadGame;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Troops;

/// <summary>
/// Ground weapons load from the GroundWeapons folder in the weapon XML format, all with the Ground tag. Every troop type
/// and every combat building that attacks gets a fallback weapon built from its old numbers, so the expected damage
/// per attack stays as today. A tech unlocks ground weapons through its GroundWeaponsUnlocked list; a federation
/// gets its members' unlocked ground weapons. A combat building has its XML's slot count, or one slot when it attacks
/// and its XML sets none, and fires its owner's strongest unlocked ground weapon in each: the most damage per second
/// after hit chance, with the empire's weapon techs. Without one, it fires its fallback.
/// </summary>
[TestClass]
public class GroundWeaponTests : StarDriveTest
{
    const string Carrier = "TEST_Excalibur-Class Supercarrier";
    const string Rifle = "TEST_GroundRifle";
    const string Cannon = "TEST_GroundCannon";
    readonly Planet Homeworld;

    public GroundWeaponTests()
    {
        LoadStarterShips(Carrier);
        CreateUniverseAndPlayerEmpire();
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
    }

    [TestCleanup]
    public void RemoveTestWeapons()
    {
        ResourceManager.RemoveGroundWeaponForTesting(Rifle);
        ResourceManager.RemoveGroundWeaponForTesting(Cannon);
    }

    static WeaponTemplate AddWeapon(string uid, float damage, float hitChance, float fireDelay, bool kinetic = false)
    {
        WeaponTemplate w = new()
        {
            UID = uid, Name = uid, DamageAmount = damage, HitChance = hitChance, FireDelay = fireDelay, Tag_Kinetic = kinetic
        };
        ResourceManager.AddGroundWeaponForTesting(w);
        return w;
    }

    static IWeaponTemplate Fallback(string uid)
    {
        Assert.IsTrue(ResourceManager.GetGroundWeapon(uid, out IWeaponTemplate w), $"the fallback weapon {uid} exists");
        return w;
    }

    static void AssertWeapon(IWeaponTemplate w, float damage, float fireDelay, float hitChance, float range, string what)
    {
        AssertEqual(0.001f, damage, w.DamageAmount, $"{what}: damage");
        AssertEqual(0.001f, fireDelay, w.FireDelay, $"{what}: fire delay");
        AssertEqual(0.001f, hitChance, w.HitChance, $"{what}: hit chance");
        AssertEqual(0.001f, range, w.BaseRange, $"{what}: range");
        AssertEqual(0.001f, GroundFallbackWeapons.CritChance, w.CritChance, $"{what}: critical chance");
        Assert.IsTrue(w.Tag_Ground, $"{what}: has the Ground tag");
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
    public void EveryTroopTypeHasAFallbackWeaponFromItsOldNumbers()
    {
        foreach (string troopType in ResourceManager.TroopTypes)
            Assert.IsTrue(Fallback(GroundFallbackWeapons.TroopUID(troopType)).Tag_Ground, $"{troopType}: its fallback is a ground weapon");

        AssertWeapon(Fallback(GroundFallbackWeapons.TroopUID("Space Marine")), 2f, 10f, 32.5f, 40f,
                     "Space Marine: Strength 10 over 5 units, Soft 40, Hard 25, range 1, attack every 10 s");
        AssertWeapon(Fallback(GroundFallbackWeapons.TroopUID("Kulrathi Grenadier")), 2.4f, 10f, 37.5f, 80f,
                     "Kulrathi Grenadier: Strength 12 over 5 units, Soft 40, Hard 35, range 2");
        AssertWeapon(Fallback(GroundFallbackWeapons.TroopUID("Spider Tank")), 5f, 8f, 37.5f, 40f,
                     "Spider Tank: Strength 15 over 3 units, Soft 15, Hard 60, attack every 8 s");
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
    public void ABuildingsFallbackKeepsItsDamagePerAttack()
    {
        Building bunker = ResourceManager.GetBuildingTemplate("Bunker");
        AssertWeapon(GroundFallbackWeapons.ForBuilding(bunker, 1), 8f, 2f, 5f, 40f,
                     "Bunker, one slot: Strength 40 as 5 shots of 8 every 2 s, Soft 5, Hard 5");
        AssertEqual(4f, GroundFallbackWeapons.ForBuilding(bunker, 2).FireDelay,
                    "with two slots, each slot's fallback fires half as often");

        IWeaponTemplate loaded = Fallback(GroundFallbackWeapons.BuildingUID("Bunker"));
        AssertEqual(0.001f, GroundFallbackWeapons.ForBuilding(bunker, bunker.GroundSlots).FireDelay, loaded.FireDelay,
                    "the loaded fallback is built for the Bunker's slot count");
        AssertEqual(0.001f, 8f, loaded.DamageAmount, "the loaded fallback's damage");
    }

    [TestMethod]
    public void ABuildingThatNeverAttacksHasNoSlotsAndNoFallback()
    {
        Building shield = ResourceManager.GetBuildingTemplate("Planetary Shield");
        Assert.IsTrue(shield.CombatStrength > 0, "setup: the shield can be attacked");
        AssertEqual(0, shield.SoftAttack + shield.HardAttack, "setup: the shield has no attack values");
        AssertEqual(0, shield.GroundSlots, "Planetary Shield");
        Assert.IsFalse(ResourceManager.GetGroundWeapon(GroundFallbackWeapons.BuildingUID(shield.Name), out _),
                       "no fallback weapon for a building with no slots");
        Assert.IsNull(shield.GroundWeapon(0, Player), "it fires nothing");

        Building mine = ResourceManager.GetBuildingTemplate("Nano Mine");
        AssertEqual(0, mine.GroundSlots, "a building that cannot be attacked has no slots");
    }

    [TestMethod]
    public void ABuildingFiresItsOwnersStrongestUnlockedWeaponOrItsFallback()
    {
        Building bunker = ResourceManager.CreateBuilding(Homeworld, ResourceManager.GetBuildingTemplate("Bunker"));
        IWeaponTemplate fallback = Fallback(GroundFallbackWeapons.BuildingUID("Bunker"));
        Assert.AreSame(fallback, bunker.GroundWeapon(0, null), "no owner: the fallback");

        AddWeapon(Rifle, damage: 4000f, hitChance: 50f, fireDelay: 2f);
        Player.UnlockEmpireGroundWeapon(Rifle);
        for (int slot = 0; slot < bunker.GroundSlots; ++slot)
            Assert.AreEqual(Rifle, bunker.GroundWeapon(slot, Player).UID, $"slot {slot}: the owner's strongest unlocked weapon");
        Assert.IsNull(bunker.GroundWeapon(bunker.GroundSlots, Player), "past the last slot there is none");
    }

    [TestMethod]
    public void TheStrongestWeaponHasTheMostDamagePerSecondAfterHitChanceWithTheEmpiresTechs()
    {
        AddWeapon(Rifle, damage: 6000f, hitChance: 50f, fireDelay: 2f);
        AddWeapon(Cannon, damage: 10000f, hitChance: 50f, fireDelay: 5f, kinetic: true);
        Player.UnlockEmpireGroundWeapon(Rifle);
        Player.UnlockEmpireGroundWeapon(Cannon);
        Assert.AreEqual(Rifle, Player.StrongestGroundWeapon().UID, "the rifle's 1500 per second beats the cannon's 1000");

        Player.data.WeaponTags[WeaponTag.Kinetic].Damage = 1f;
        Assert.AreEqual(Cannon, Player.StrongestGroundWeapon().UID, "a +100% kinetic damage tech gives the cannon 2000 per second");
    }

    [TestMethod]
    public void BetweenEquallyStrongWeaponsTheFirstByNameIsPicked()
    {
        AddWeapon(Rifle, damage: 6000f, hitChance: 50f, fireDelay: 2f);
        AddWeapon(Cannon, damage: 6000f, hitChance: 50f, fireDelay: 2f);
        Player.UnlockEmpireGroundWeapon(Rifle);
        Player.UnlockEmpireGroundWeapon(Cannon);
        Assert.AreEqual(Cannon, Player.StrongestGroundWeapon().UID, "the pick does not depend on the unlock order");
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
        AssertEqual(0.001f, 1.5f, WeaponTemplate.GroundDamagePerSecondWithTechs(rifle, Player.data), "before the tech");
        Player.data.WeaponTags[WeaponTag.Ground].Damage = 0.5f;
        AssertEqual(0.001f, 2.25f, WeaponTemplate.GroundDamagePerSecondWithTechs(rifle, Player.data), "after a +50% ground damage tech");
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
        TechEntry entry = Player.GetTechEntry("Armor");
        WithTechGroundWeapons(entry.Tech, () =>
        {
            entry.Tech.GroundWeaponsUnlocked.Clear();
            Assert.IsFalse(entry.ContentRestrictedTo(Player), "setup: nothing in it is for the player's race only");
            entry.Tech.GroundWeaponsUnlocked.Add(new() { Name = Rifle, Type = Player.data.Traits.ShipType });
            Assert.IsTrue(entry.ContentRestrictedTo(Player), "the weapon is for the player's race only");
        });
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
    public void UnlockedGroundWeaponsAndUnitWeaponsArmorAndSpeedAreSaved()
    {
        Assert.AreEqual(10f, new Troop().UnitSpeed, "a troop XML without a speed has the default");
        AddWeapon(Rifle, damage: 4f, hitChance: 50f, fireDelay: 2f);
        Player.UnlockEmpireGroundWeapon(Rifle);

        Troop marked = ResourceManager.CreateTroop("Space Marine", Player);
        marked.Units[0].Weapon = Rifle;
        string secondWeapon = marked.Units[1].Weapon;
        marked.UnitArmor = 3f;
        marked.UnitSpeed = 7f;
        Assert.IsTrue(marked.TryLandTroop(Homeworld), "setup: the troop lands");

        Troop plain = ResourceManager.CreateTroop("Space Marine", Player);
        plain.UnitArmor = 0f;
        plain.UnitSpeed = 10f;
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
        AssertEqual(3f, loadedMarked.UnitArmor, "armor is saved");
        AssertEqual(0f, loadedPlain.UnitArmor, "no armor comes back as none");
        AssertEqual(10f, loadedPlain.UnitSpeed, "the default speed comes back");
    }
}
