using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using Ship_Game;
#pragma warning disable CA2213

namespace UnitTests.Planets;

/// <summary>
/// Issue #343: a crashed ship may only be recovered on a planet you own or one nobody owns.
/// Landing troops on a crash site mid-invasion used to pay the invader on the defender's world.
/// </summary>
[TestClass]
public class CrashSiteOwnershipTests : StarDriveTest
{
    readonly Planet P;

    public CrashSiteOwnershipTests()
    {
        CreateUniverseAndPlayerEmpire();
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        P = AddHomeWorldToEmpire(new Vector2(2000), Enemy);
    }

    // The recovery only runs while one of OUR squads is on the planet, so the landing is
    // part of the setup: without it the gate is never reached and every assertion is vacuous.
    PlanetGridSquare ArmedCrashSite(Planet planet, bool landOurTroop = true)
    {
        PlanetGridSquare tile = planet.TilesList.Find(t => t.CanCrashHere && !t.BuildingOnTile);
        Assert.IsNotNull(tile, "test needs a tile a ship can crash on");
        tile.CrashShip(Enemy, "Rocket Scout", "Wyvern", numTroopsSurvived: 0, planet, shipSize: 100);
        Assert.IsTrue(tile.IsCrashSiteActive, "test setup failed to arm the crash site");

        if (landOurTroop)
        {
            planet.AddTroop(ResourceManager.CreateTroop("Wyvern", Player));
            Assert.IsTrue(planet.Troops.WeHaveTroopsHere(Player), "test setup failed to land our troop");
        }
        return tile;
    }

    [TestMethod]
    public void ACrashSiteIsNotRecoveredOnAPlanetSomeoneElseStillOwns()
    {
        PlanetGridSquare tile = ArmedCrashSite(P);
        float moneyBefore = Player.Money;
        int shipsBefore = Player.OwnedShips.Count;

        tile.CheckAndTriggerEvent(P, Player);

        Assert.IsTrue(tile.IsCrashSiteActive, "an invader recovered a site on the defender's world");
        AssertEqual(0.01f, moneyBefore, Player.Money, "the invader was paid for it");
        AssertEqual(shipsBefore, Player.OwnedShips.Count, "the invader was given the wreck");
    }

    [TestMethod]
    public void ACrashSiteIsRecoveredOnceThePlanetIsOurs()
    {
        PlanetGridSquare tile = ArmedCrashSite(P);
        P.SetOwner(Player);

        tile.CheckAndTriggerEvent(P, Player);

        Assert.IsFalse(tile.IsCrashSiteActive, "the conquest resolved, so the site should be claimable");
    }

    [TestMethod]
    public void ACrashSiteOnAnUnownedPlanetIsStillRecovered()
    {
        Planet unowned = AddHomeWorldToEmpire(new Vector2(9000), Enemy);
        unowned.SetOwner(null);
        PlanetGridSquare tile = ArmedCrashSite(unowned);

        tile.CheckAndTriggerEvent(unowned, Player);

        Assert.IsFalse(tile.IsCrashSiteActive, "nobody owns it, so there is nothing to wait for");
    }

    // A site counts as a target only when it can be recovered, so a site on a planet someone else
    // still owns is left alone until the conquest resolves.
    [TestMethod]
    public void ASiteWeCannotClaimIsNotATargetEither()
    {
        PlanetGridSquare tile = ArmedCrashSite(P, landOurTroop: false);

        Assert.IsFalse(P.Troops.IsEventTarget(tile, Player),
            "an unclaimable site is no target");

        P.SetOwner(Player);
        Assert.IsTrue(P.Troops.IsEventTarget(tile, Player),
            "once the planet is ours the site is a target again");
    }

    // Only a crash site waits for ownership. A ruin event is triggerable by any squad on the planet,
    // on anyone's planet, so gating every EventOnTile would strand it out of reach.
    [TestMethod]
    public void ARuinEventOnAnEnemyWorldIsStillATarget()
    {
        PlanetGridSquare tile = P.TilesList.Find(t => t.Habitable && !t.BuildingOnTile);
        Assert.IsNotNull(tile, "test needs an empty habitable tile");
        tile.PlaceBuilding(ResourceManager.CreateBuilding(P, "Ancient Pillar"), P);
        Assert.IsTrue(tile.EventOnTile, "test setup failed to place the event building");
        Assert.IsFalse(tile.IsCrashSiteActive, "an Ancient Pillar is not a crash site");

        Assert.IsTrue(P.Troops.IsEventTarget(tile, Player),
            "an invader can trigger a ruin event, so it must stay a target");
    }
}
