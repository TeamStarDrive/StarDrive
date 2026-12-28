using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Troops;

/// <summary>
/// An empire rates a squad by its reference fights against a reference enemy of its own tech for each kind of squad,
/// its soldiers, ground vehicles and airborne vehicles, built by its reference picks: against each, the reference
/// squad's formula strength times the fight's ratio (3768, 3769). At war the armor and shields of the enemies it has met
/// stand in for its own reference's (3768). Its automatic design is the loadout that rates strongest (3771), and a
/// combat building is rated the same way (3772). A faction's squads and the buildings of a colony with no owner keep the
/// formula.
/// </summary>
[TestClass]
public class GroundRatingTests : StarDriveTest
{
    const string Marine = "Space Marine";
    const string Rapid = "TEST_RateRapid";
    const string Heavy = "TEST_RateHeavy";
    const string Piercer = "TEST_RatePiercer";

    readonly bool AutomaticDesignsWereOn = Empire.AutomaticTroopDesignsOn;

    public GroundRatingTests()
    {
        Empire.AutomaticTroopDesignsOn = true;
        CreateUniverseAndPlayerEmpire();
        Player.UnlockEmpireTroop(Marine);
        Player.SetHeavyTeamsForTesting(0);
    }

    [TestCleanup]
    public void RemoveTestWeapons()
    {
        Empire.AutomaticTroopDesignsOn = AutomaticDesignsWereOn;
        ResourceManager.RemoveGroundWeaponForTesting(Rapid);
        ResourceManager.RemoveGroundWeaponForTesting(Heavy);
        ResourceManager.RemoveGroundWeaponForTesting(Piercer);
    }

    static void AddWeapon(string uid, float damage, float delay, int piercing = 0)
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = uid, Name = uid, GroundDamageSoft = damage, GroundDamageHard = damage, HitChance = 50f, FireDelay = delay, GroundCost = 2f,
            GroundEffectiveRange = 60f, GroundMaxRange = 60f, GroundMount = GroundMount.Infantry, GroundTarget = GroundTarget.Units,
            Hits = GroundMount.Infantry, GroundArmorPiercing = piercing,
        });
    }

    Troop SquadOf(TroopDesign design)
    {
        Troop squad = ResourceManager.GetTroopTemplate(Marine).Clone();
        squad.FillUnits(design);
        squad.Level = Player.data.MinimumTroopLevel;
        return squad;
    }

    static TroopDesign Carrying(string weapon) => TroopDesign.Parse("x", $"Version=5\nName=TEST_Rated\nTroop={Marine}\nWeapons={weapon}\n");

    [TestMethod]
    public void TheReferenceSoldiersRateTheirOwnStrengthAgainstTheirOwnKindAndAnUnarmedSquadNothing()
    {
        Troop reference = Player.ReferenceSquadForTesting(GroundMount.Infantry);
        AssertEqual(0.001f, reference.FormulaStrengthFor(Player), Player.RateSquad(reference).VsSoldiers,
                    "an even fight against themselves: their own formula strength (3769, 3775)");
        Troop unarmed = SquadOf(TroopDesign.Parse("x", $"Version=5\nName=TEST_Rated\nTroop={Marine}\nWeapons=-\n"));
        unarmed.SetOwner(Player);
        Assert.AreEqual(default, Player.RateSquad(unarmed), "an unarmed squad rates nothing against any kind");
        unarmed.StrengthsFor(Player, out float vsSoldiers, out float vsVehicles);
        Assert.IsTrue(unarmed.ActualStrengthMax == 0f && vsSoldiers == 0f && vsVehicles == 0f, "nor shows any strength, in the Doctrine too");
    }

    [TestMethod]
    public void TheReferenceEnemyIsTheAutomaticDesignFoundAgainstTheReferencePicks()
    {
        AddWeapon(Rapid, damage: 15f, delay: 0.25f);
        AddWeapon(Heavy, damage: 40f, delay: 1f);
        Player.UnlockEmpireGroundWeapon(Rapid);
        Player.UnlockEmpireGroundWeapon(Heavy);
        Player.NoteGroundForceMet(Enemy, MetGroundForce.Soldiers, armor: 13f, resist: 0f);
        Player.UpdateHeavyTeams();
        AssertEqual(Rapid, Player.ReferenceTroopDesign(Marine).WeaponOf(0), "setup: the reference picks take the faster gun, blind to the armor met");
        AssertEqual(Heavy, Player.ReferenceSquadForTesting(GroundMount.Infantry).Units[0].Weapon,
                    "the reference soldiers carry the gun that gets through it, the automatic design's found against the picks (3775)");
    }

    [TestMethod]
    public void AtWarTheArmorOfTheEnemiesMetStandsInForTheReferencesOwn()
    {
        AddWeapon(Rapid, damage: 10f, delay: 0.25f);
        Player.UnlockEmpireGroundWeapon(Rapid);
        Troop squad = SquadOf(Carrying(Rapid));
        float before = Player.RateSquad(squad).VsSoldiers;
        Player.NoteGroundForceMet(Enemy, MetGroundForce.Soldiers, armor: 0f, resist: 0f, shield: 500f);
        Player.UpdateHeavyTeams();
        Assert.IsTrue(Player.RateSquad(squad).VsSoldiers < before, "against soldiers with the shields met it rates lower (3768)");
        AddWeapon(Piercer, damage: 10f, delay: 0.25f, piercing: 20);
        Player.UnlockEmpireGroundWeapon(Piercer);
        Troop piercing = SquadOf(Carrying(Piercer));
        Assert.IsTrue(Player.RateSquad(squad).VsSoldiers > Player.RateSquad(piercing).VsSoldiers * 0.8f,
                      "setup: against the shields met, its weapon rates about as one that pierces armor");
        for (int i = 0; i < Empire.GroundForcesRemembered; ++i)
            Player.NoteGroundForceMet(Enemy, MetGroundForce.Soldiers, armor: 9f, resist: 0f);
        Player.UpdateHeavyTeams();
        Assert.IsTrue(Player.RateSquad(squad).VsSoldiers < Player.RateSquad(piercing).VsSoldiers * 0.8f,
                      "against soldiers with the armor of 9 met, 1 of each 10 getting through, it rates far below one whose shots pierce it");
    }

    [TestMethod]
    public void TheAutomaticDesignCarriesWhatRatesStrongest()
    {
        AddWeapon(Rapid, damage: 15f, delay: 0.25f);
        AddWeapon(Heavy, damage: 40f, delay: 1f);
        Player.UnlockEmpireGroundWeapon(Rapid);
        Player.UnlockEmpireGroundWeapon(Heavy);
        AssertEqual(Rapid, Player.AutomaticTroopDesign(Marine).WeaponOf(0), "against unarmored soldiers, the faster gun (3771)");
        Player.NoteGroundForceMet(Enemy, MetGroundForce.Soldiers, armor: 13f, resist: 0f);
        Player.UpdateHeavyTeams();
        AssertEqual(Heavy, Player.AutomaticTroopDesign(Marine).WeaponOf(0), "against the armor met, the heavier one that gets through it");
    }

    [TestMethod]
    public void AFactionsSquadsKeepTheFormula()
    {
        CreateAMinorFaction("Corsairs");
        Assert.IsTrue(ResourceManager.TryCreateTroop(ResourceManager.PremadeTroopDesign(Marine), Faction, out Troop squad), "setup: a faction's squad");
        AssertEqual(0.001f, squad.FormulaStrength(livingOnly: true), squad.Strength, "a faction has no tech to build a reference from");
        Assert.IsTrue(ResourceManager.TryCreateTroop(ResourceManager.PremadeTroopDesign(Marine), Player, out Troop ours), "setup: an empire's squad");
        Assert.AreNotEqual(ours.FormulaStrength(livingOnly: true), ours.Strength, "while an empire's rates by its reference fights");
    }

    [TestMethod]
    public void ACombatBuildingIsRatedByItsReferenceFights()
    {
        Planet home = AddHomeWorldToEmpire(new Vector2(200_000), Player);
        Building b = FieldSetup.ArmedBuilding(home);
        float formula = b.FormulaGroundStrength(Player, home.Level, fullHealth: true);
        float rated = Player.StrengthOf(Player.RateBuilding(b, home.Level));
        Assert.AreNotEqual(formula, rated, "setup: its fights rate it other than the formula");
        AssertEqual(0.001f, rated, b.GroundStrength(home), "a building at full HP has the strength its reference fights give it (3772)");

        Assert.IsTrue(home.Level >= 3, "setup: a planet level that speeds its buildings' fire more at full health");
        float fullHP = b.GroundHP;
        b.GroundHP = fullHP / 2f;
        Assert.AreNotEqual(Building.FullHealthFireDelayFactor(home.Level), b.GroundFireDelayFactor(home.Level), "setup: wounded, it fires slower");
        AssertEqual(0.0001f, Building.FullHealthFireDelayFactor(home.Level), ReferenceFight.SideOf(b, Player, home.Level).Teams[0].DelayFactor,
                    "rated firing at its full health's pace, whatever HP the first of its kind rated has left");
        float soft = b.GroundDamagePerSecond(Player, hard: false, home.Level, rated: true, fullHealth: true);
        float hard = b.GroundDamagePerSecond(Player, hard: true, home.Level, rated: true, fullHealth: true);
        float hpShare = Troop.StrengthOf(fullHP / 2f, (soft + hard) / 2f, b.ActualGroundArmor, vehicle: true)
                      / Troop.StrengthOf(fullHP, (soft + hard) / 2f, b.ActualGroundArmor, vehicle: true);
        Assert.IsTrue(b.GroundStrength(home) < rated * hpShare * 0.99f, "a wounded building's slower fire lowers its strength below its HP's share");
    }
}
