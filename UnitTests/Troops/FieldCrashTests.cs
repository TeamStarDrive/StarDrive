using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using Ship_Game;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;
using static UnitTests.Troops.FieldSetup;

namespace UnitTests.Troops;

/// <summary>
/// A meteor or a crashing ship that comes down on a planet during a ground fight bursts on the field at its tile's spot,
/// or at its combat building's place when it falls on one, across 5 plus half the square root of its surface area, and
/// kills every ground unit inside, of any side, whatever its shield and armor; airborne units and the staging area are
/// out of its reach (3685, 3694, 3713). With no fight it kills no squad (3697).
/// </summary>
[TestClass]
public class FieldCrashTests : StarDriveTest
{
    readonly Planet Target;

    public FieldCrashTests()
    {
        LoadStarterShips("Vulcan Scout", "Meteor A");
        CreateUniverseAndPlayerEmpire();
        CreateAMinorFaction("Unknown");
        Target = AddHomeWorldToEmpire(new Vector2(200_000), Enemy);
    }

    Troop Place(string body, Empire owner, Vector2 at)
    {
        Troop troop = ResourceManager.CreateTroop(body, owner);
        foreach (TroopUnit unit in troop.Units)
            TakeOffPieces(unit);
        Target.AddTroop(troop);
        Assert.IsTrue(Target.Troops.Contains(troop), $"setup: {body} of {owner.Name} is on the planet");
        Deploy(troop, at.X, at.Y);
        return troop;
    }

    void StartFight()
    {
        Place("Space Marine", Player, new Vector2(5f, 5f));
        Place("Space Marine", Enemy, new Vector2(248f, 2f));
        Assert.IsTrue(Target.Troops.Field.Fighting, "setup: a fight on the field, out of the crash's reach");
    }

    bool Untouched(Troop troop) => Target.Troops.Contains(troop) && troop.Units.All(u => u.HP.AlmostEqual(troop.UnitMaxHP, 0.001f));

    [TestMethod]
    public void AMeteorInAFightKillsEveryGroundUnitOfAnySideWithinItsBurstWhateverItsShieldAndArmor()
    {
        DisarmBuildings(Target);
        StartFight();
        PlanetGridSquare tile = EmptyTile(Target);
        Vector2 spot = GroundField.TileSpot(tile);
        Ship meteor = SpawnShip("Meteor A", Faction, Target.Position + new Vector2(20_000f, 0f));
        Assert.IsTrue(meteor.IsMeteor, "setup: a meteor");
        float radius = GroundField.CrashRadius(meteor.SurfaceArea);

        Troop invaders = Place("Space Marine", Player, spot);
        Troop shielded = Place("Space Marine", Enemy, spot + new Vector2(0f, radius - 0.5f));
        foreach (TroopUnit unit in shielded.Units)
            PutPiece(unit, 0, "Heavy Personal Shield");
        Troop tanks = Place("Spider Tank", Enemy, spot);
        Troop flyers = Place("Federation Gunship", Enemy, spot);
        Troop beyond = Place("Space Marine", Enemy, spot + new Vector2(radius + 0.5f, 0f));
        Assert.IsTrue(shielded.ShieldOf(shielded.Units[0]) > 0f, "setup: soldiers with personal shields");
        Assert.IsTrue(tanks.ArmorOf(tanks.Units[0]) > 0, "setup: armored tanks");
        Assert.IsTrue(flyers.IsAirborne, "setup: airborne units");

        Target.CrashOnTile(meteor, tile);

        Assert.IsFalse(Target.Troops.Contains(invaders), "the invaders under it are killed and leave the planet");
        Assert.IsFalse(Target.Troops.Contains(shielded), "the defenders at its edge too, their shields no help");
        Assert.IsFalse(Target.Troops.Contains(tanks), "and the tanks, their armor no help");
        Assert.IsTrue(Untouched(flyers), "airborne units are out of its reach");
        Assert.IsTrue(Untouched(beyond), "and the squad beyond it untouched");
    }

    [TestMethod]
    public void AShipCrashingOnACombatBuildingInAFightBurstsAtThatBuildingsPlaceOnTheField()
    {
        Building b = ArmedBuilding(Target);
        StartFight();
        Assert.IsTrue(b.FieldX > 0f, "setup: the building stands on the field");
        PlanetGridSquare tile = TileOf(Target, b);
        Ship ship = SpawnShip("Vulcan Scout", Player, Target.Position + new Vector2(20_000f, 0f));
        float radius = GroundField.CrashRadius(ship.SurfaceArea);
        var place = new Vector2(b.FieldX, b.FieldY);
        Vector2 tileSpot = GroundField.TileSpot(tile);
        Assert.IsTrue(place.Distance(tileSpot) > radius + 1f, "setup: the tile's own spot is far from the building's place");

        Troop atBuilding = Place("Space Marine", Enemy, place);
        Troop atTileSpot = Place("Space Marine", Enemy, tileSpot);

        Target.CrashOnTile(ship, tile);

        Assert.IsFalse(Target.Troops.Contains(atBuilding), "the squad at the building's place is killed");
        Assert.IsTrue(Untouched(atTileSpot), "the one at the tile's own spot is not");
    }

    [TestMethod]
    public void ACrashDoesNotReachIntoTheStagingArea()
    {
        DisarmBuildings(Target);
        StartFight();
        PlanetGridSquare tile = Target.TilesList.First(t => t.X == 0 && t.NoBuildingOnTile);
        Vector2 spot = GroundField.TileSpot(tile);
        const float bigShip = 2000f;
        Assert.IsTrue(GroundField.CrashRadius(bigShip) > spot.X - GroundFight.StagingWidth + 2f, "setup: a burst wide enough to reach past the staging area's edge");
        Troop staging = Place("Space Marine", Enemy, new Vector2(GroundFight.StagingWidth - 1f, spot.Y));

        GroundField.CrashOnSquads(Target, tile, bigShip);

        Assert.IsTrue(Untouched(staging), "a squad in the staging area is not on the battlefield it falls on");
    }

    [TestMethod]
    public void WithNoFightACrashKillsNoSquad()
    {
        DisarmBuildings(Target);
        PlanetGridSquare tile = EmptyTile(Target);
        Troop garrison = Place("Space Marine", Enemy, GroundField.TileSpot(tile));
        Assert.IsFalse(Target.Troops.Field.Fighting, "setup: no fight");
        Ship meteor = SpawnShip("Meteor A", Faction, Target.Position + new Vector2(20_000f, 0f));

        Target.CrashOnTile(meteor, tile);

        Assert.IsTrue(Untouched(garrison), "with no fight on the field a crash kills no squad, wherever its units last stood");
    }

    [TestMethod]
    public void ACrashsBurstIsFivePlusHalfTheSquareRootOfItsSurfaceArea()
    {
        AssertEqual(0.001f, 5f, GroundField.CrashRadius(0f), "the smallest crash bursts across 5");
        AssertEqual(0.001f, 10f, GroundField.CrashRadius(100f), "a surface area of 100 across 10");
        AssertEqual(0.001f, 15f, GroundField.CrashRadius(400f), "and one of 400 across 15");
    }
}
