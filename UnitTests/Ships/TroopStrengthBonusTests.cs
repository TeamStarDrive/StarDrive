using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Data;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Ships;

/// <summary>
/// A troop strength bonus an empire gains or loses, from an artifact, a technology or an assimilated trait, moves the
/// HP of each living unit of its troops as much as it moves the unit's max, on a planet, aboard its ships or boarding
/// another's. A full troop stays full and a wounded unit keeps its wound, also when turning Spiritual changes its
/// artifacts' bonus; dead units stay dead, and a lost bonus never takes a unit below 1.
/// Another empire's troops do not change.
/// </summary>
[TestClass]
public class TroopStrengthBonusTests : StarDriveTest
{
    const string Carrier = "TEST_Excalibur-Class Supercarrier";
    readonly Planet Homeworld;
    readonly Planet TheirHomeworld;
    readonly Ship OurShip;
    readonly Ship TheirShip;

    public TroopStrengthBonusTests()
    {
        LoadStarterShips(Carrier);
        CreateUniverseAndPlayerEmpire();
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
        TheirHomeworld = AddHomeWorldToEmpire(new Vector2(400_000), Enemy);
        OurShip = SpawnShip(Carrier, Player, Vector2.Zero);
        TheirShip = SpawnShip(Carrier, Enemy, new Vector2(5000, 0));
        UState.Objects.UpdateLists(true);
    }

    static Troop OnPlanet(Empire owner, Planet planet)
    {
        Troop troop = ResourceManager.CreateTroop("Wyvern", owner);
        Assert.IsTrue(troop.TryLandTroop(planet), "setup: the troop lands");
        return troop;
    }

    static Troop Aboard(Empire owner, Ship ship)
    {
        Troop troop = ResourceManager.CreateTroop("Wyvern", owner);
        troop.LandOnShip(ship);
        return troop;
    }

    static void Wound(Troop troop, Ship ship, float wound)
    {
        float damage = wound;
        troop.DamageTroop(ship, ref damage);
        AssertEqual(0.001f, wound, troop.ActualStrengthMax - troop.Strength, "setup: the troop is wounded");
    }

    static void WoundOnPlanet(Troop troop, Planet planet, float wound)
    {
        PlanetGridSquare tile = planet.TilesList.Find(t => t.TroopsHere.ContainsRef(troop));
        troop.DamageTroop(wound, planet, tile, out _);
        AssertEqual(0.001f, wound, troop.ActualStrengthMax - troop.Strength, "setup: the troop is wounded");
    }

    static void AssertFull(Troop troop, string where)
        => AssertEqual(0.001f, troop.ActualStrengthMax, troop.Strength, $"a full troop {where} stays full");

    [TestMethod]
    public void AnArtifactsBonusKeepsEveryFullTroopOfTheEmpireFull()
    {
        Troop onPlanet = OnPlanet(Player, Homeworld);
        Troop aboard = Aboard(Player, OurShip);
        Troop boarding = Aboard(Player, TheirShip);
        float maxBefore = onPlanet.ActualStrengthMax;

        Player.AddArtifact(new Artifact { GroundCombatMod = 0.5f });

        Assert.IsTrue(onPlanet.ActualStrengthMax > maxBefore, "setup: the artifact raises the troops' max");
        AssertFull(onPlanet, "on a planet");
        AssertFull(aboard, "aboard our ship");
        AssertFull(boarding, "boarding an enemy ship");
    }

    [TestMethod]
    public void TroopsAboardAShipBuiltThisTurnKeepUp()
    {
        Ship newShip = SpawnShip(Carrier, Player, new Vector2(10_000, 0));
        Assert.IsFalse(UState.Ships.ContainsRef(newShip), "setup: the new ship is not listed yet");
        Troop aboard = Aboard(Player, newShip);

        Player.AddArtifact(new Artifact { GroundCombatMod = 0.5f });

        AssertFull(aboard, "aboard a ship built this turn");
    }

    [TestMethod]
    public void AWoundedTroopKeepsItsWound()
    {
        Troop aboard = Aboard(Player, OurShip);
        Wound(aboard, OurShip, 2f);

        Player.AddArtifact(new Artifact { GroundCombatMod = 0.5f });

        AssertEqual(0.001f, 2f, aboard.ActualStrengthMax - aboard.Strength, "the wound is as deep as before");
    }

    [TestMethod]
    public void ALostBonusLowersStrengthWithTheMaxButNeverBelowOne()
    {
        var artifact = new Artifact { GroundCombatMod = 0.5f };
        Player.AddArtifact(artifact);
        Troop full = OnPlanet(Player, Homeworld);
        Troop weak = Aboard(Player, OurShip);
        Wound(weak, OurShip, weak.Strength - 2f);
        float maxBefore = full.ActualStrengthMax;

        Player.RemoveArtifact(artifact);

        Assert.IsTrue(maxBefore - full.ActualStrengthMax > 1f, "setup: the max drops by more than the weak troop has left above 1");
        AssertFull(full, "on a planet");
        AssertEqual(0.001f, 1f, weak.Strength, "a weak troop is left at 1");
    }

    [TestMethod]
    public void TheSuperSoldiersTechnologyKeepsFullTroopsFull()
    {
        Troop onPlanet = OnPlanet(Player, Homeworld);
        Troop aboard = Aboard(Player, OurShip);
        float maxBefore = onPlanet.ActualStrengthMax;

        Player.GetTechEntry("Genetic Manipulation").UnlockBonus(Player);

        Assert.IsTrue(onPlanet.ActualStrengthMax > maxBefore, "setup: the technology raises the troops' max");
        AssertFull(onPlanet, "on a planet");
        AssertFull(aboard, "aboard our ship");
    }

    [TestMethod]
    public void AnAssimilatedTraitKeepsFullTroopsFull()
    {
        Player.data.SelectedTraitSet = "";
        Enemy.data.SelectedTraitSet = "Savage";
        Troop aboard = Aboard(Player, OurShip);
        float maxBefore = aboard.ActualStrengthMax;

        TraitAssimilation.Assimilate(Player, Enemy);

        Assert.IsTrue(aboard.ActualStrengthMax > maxBefore, "setup: Savage raises the troops' max");
        AssertFull(aboard, "aboard our ship");
    }

    [TestMethod]
    public void ABadlyWoundedSquadsLastUnitKeepsItsWoundWhenSpiritualRaisesItsArtifactsBonus()
    {
        Player.AddArtifact(new Artifact { GroundCombatMod = 0.5f });
        Troop aboard = Aboard(Player, OurShip);
        Wound(aboard, OurShip, aboard.Strength - 2f);
        float unitMaxBefore = aboard.UnitMaxHP;
        AssertEqual(1, aboard.Units.Count(u => u.Alive), "setup: one unit is left alive");
        Assert.IsTrue(unitMaxBefore - aboard.StrengthMax / aboard.SquadSize > 1f, "setup: the artifact's bonus on a unit is more than the last unit has left above 1");

        Player.SetSpiritual(Player.data.Traits.Spiritual + 0.5f);

        Assert.IsTrue(aboard.UnitMaxHP > unitMaxBefore, "setup: Spiritual raises the artifact's bonus");
        AssertEqual(0.001f, 2f + aboard.UnitMaxHP - unitMaxBefore, aboard.Strength, "the last unit moves as much as its max, so its wound is as deep as before");
        AssertEqual(1, aboard.Units.Count(u => u.Alive), "the dead units stay dead");
    }

    [TestMethod]
    public void AnotherEmpiresTroopsDoNotChange()
    {
        Enemy.data.Traits.GroundCombatModifier = 0.5f;
        Troop onPlanet = OnPlanet(Enemy, TheirHomeworld);
        Troop boardingOurs = Aboard(Enemy, OurShip);
        Troop aboardTheirs = Aboard(Enemy, TheirShip);
        WoundOnPlanet(onPlanet, TheirHomeworld, 2f);
        Wound(boardingOurs, OurShip, 2f);
        Wound(aboardTheirs, TheirShip, 2f);

        Player.AddArtifact(new Artifact { GroundCombatMod = 0.5f });

        AssertEqual(0.001f, 2f, onPlanet.ActualStrengthMax - onPlanet.Strength, "on their planet");
        AssertEqual(0.001f, 2f, boardingOurs.ActualStrengthMax - boardingOurs.Strength, "boarding our ship");
        AssertEqual(0.001f, 2f, aboardTheirs.ActualStrengthMax - aboardTheirs.Strength, "aboard their ship");
    }
}
