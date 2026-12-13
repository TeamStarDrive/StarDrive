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
/// artifacts' bonus; dead units stay dead, and a lost bonus never takes a unit below 1 strength point of HP.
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
        float damage = wound / Troop.HPPerStrength;
        troop.DamageTroop(ship, ref damage);
        AssertEqual(0.001f, wound, troop.MaxHP - troop.HP, "setup: the troop is wounded");
    }

    static void WoundOnPlanet(Troop troop, Planet planet, float wound)
    {
        PlanetGridSquare tile = planet.TilesList.Find(t => t.TroopsHere.ContainsRef(troop));
        troop.DamageTroop(wound / Troop.HPPerStrength, planet, tile, out _);
        AssertEqual(0.001f, wound, troop.MaxHP - troop.HP, "setup: the troop is wounded");
    }

    static void AssertFull(Troop troop, string where)
        => AssertEqual(0.001f, troop.MaxHP, troop.HP, $"a full troop {where} stays full");

    [TestMethod]
    public void AnArtifactsBonusKeepsEveryFullTroopOfTheEmpireFull()
    {
        Troop onPlanet = OnPlanet(Player, Homeworld);
        Troop aboard = Aboard(Player, OurShip);
        Troop boarding = Aboard(Player, TheirShip);
        float maxBefore = onPlanet.MaxHP;

        Player.AddArtifact(new Artifact { GroundCombatMod = 0.5f });

        Assert.IsTrue(onPlanet.MaxHP > maxBefore, "setup: the artifact raises the troops' max");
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
        Wound(aboard, OurShip, 20f);

        Player.AddArtifact(new Artifact { GroundCombatMod = 0.5f });

        AssertEqual(0.001f, 20f, aboard.MaxHP - aboard.HP, "the wound is as deep as before");
    }

    [TestMethod]
    public void ALostBonusLowersStrengthWithTheMaxButNeverBelowOne()
    {
        var artifact = new Artifact { GroundCombatMod = 0.5f };
        Player.AddArtifact(artifact);
        Troop full = OnPlanet(Player, Homeworld);
        Troop weak = Aboard(Player, OurShip);
        Wound(weak, OurShip, weak.HP - 20f);
        float maxBefore = full.MaxHP;

        Player.RemoveArtifact(artifact);

        Assert.IsTrue(maxBefore - full.MaxHP > 10f, "setup: the max drops by more than the weak troop has left above 1 strength point");
        AssertFull(full, "on a planet");
        AssertEqual(0.001f, Troop.HPPerStrength, weak.HP, "a weak troop is left at 1 strength point of HP");
    }

    [TestMethod]
    public void TheSuperSoldiersTechnologyKeepsFullTroopsFull()
    {
        Troop onPlanet = OnPlanet(Player, Homeworld);
        Troop aboard = Aboard(Player, OurShip);
        float maxBefore = onPlanet.MaxHP;

        Player.GetTechEntry("Genetic Manipulation").UnlockBonus(Player);

        Assert.IsTrue(onPlanet.MaxHP > maxBefore, "setup: the technology raises the troops' max");
        AssertFull(onPlanet, "on a planet");
        AssertFull(aboard, "aboard our ship");
    }

    [TestMethod]
    public void AnAssimilatedTraitKeepsFullTroopsFull()
    {
        Player.data.SelectedTraitSet = "";
        Enemy.data.SelectedTraitSet = "Savage";
        Troop aboard = Aboard(Player, OurShip);
        float maxBefore = aboard.MaxHP;

        TraitAssimilation.Assimilate(Player, Enemy);

        Assert.IsTrue(aboard.MaxHP > maxBefore, "setup: Savage raises the troops' max");
        AssertFull(aboard, "aboard our ship");
    }

    [TestMethod]
    public void ABadlyWoundedSquadsLastUnitKeepsItsWoundWhenSpiritualRaisesItsArtifactsBonus()
    {
        Player.AddArtifact(new Artifact { GroundCombatMod = 0.5f });
        Troop aboard = Aboard(Player, OurShip);
        Wound(aboard, OurShip, aboard.HP - 20f);
        float unitMaxBefore = aboard.UnitMaxHP;
        AssertEqual(1, aboard.Units.Count(u => u.Alive), "setup: one unit is left alive");
        Assert.IsTrue(unitMaxBefore - aboard.UnitHP > 10f, "setup: the artifact's bonus on a unit is more than the last unit has left above 1 strength point");

        Player.SetSpiritual(Player.data.Traits.Spiritual + 0.5f);

        Assert.IsTrue(aboard.UnitMaxHP > unitMaxBefore, "setup: Spiritual raises the artifact's bonus");
        AssertEqual(0.001f, 20f + aboard.UnitMaxHP - unitMaxBefore, aboard.HP, "the last unit moves as much as its max, so its wound is as deep as before");
        AssertEqual(1, aboard.Units.Count(u => u.Alive), "the dead units stay dead");
    }

    [TestMethod]
    public void AnotherEmpiresTroopsDoNotChange()
    {
        Enemy.data.Traits.GroundCombatModifier = 0.5f;
        Troop onPlanet = OnPlanet(Enemy, TheirHomeworld);
        Troop boardingOurs = Aboard(Enemy, OurShip);
        Troop aboardTheirs = Aboard(Enemy, TheirShip);
        WoundOnPlanet(onPlanet, TheirHomeworld, 20f);
        Wound(boardingOurs, OurShip, 20f);
        Wound(aboardTheirs, TheirShip, 20f);

        Player.AddArtifact(new Artifact { GroundCombatMod = 0.5f });

        AssertEqual(0.001f, 20f, onPlanet.MaxHP - onPlanet.HP, "on their planet");
        AssertEqual(0.001f, 20f, boardingOurs.MaxHP - boardingOurs.HP, "boarding our ship");
        AssertEqual(0.001f, 20f, aboardTheirs.MaxHP - aboardTheirs.HP, "aboard their ship");
    }
}
