using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDUtils;
using Ship_Game;
using Vector2 = SDGraphics.Vector2;
using static UnitTests.Troops.FieldSetup;

namespace UnitTests.UI;

/// <summary>
/// The soldiers in the field view. Each living soldier is drawn where the fight put him, back to front, at his troop
/// type's draw size; at peace a squad stands scattered where a fight would start it, the owner's side in front of the
/// combat buildings and the others past the staging area. A unit faces its target, or the enemy's side without one. It
/// plays its troop's attack frames for a moment each time it fires, which the fight counts unit by unit, and its idle
/// frames otherwise. A health bar in its empire's color shows how hurt it is.
/// </summary>
[TestClass]
public class ZoomedTileUnitsTests : StarDriveTest
{
    readonly Planet Homeworld;
    readonly CombatScreen Screen;
    ZoomedTileView View => Screen.ZoomedTile;

    public ZoomedTileUnitsTests()
    {
        LoadStarterShips("TEST_Spearhead mk1-a");
        CreateUniverseAndPlayerEmpire();
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000f), Player);
        GlobalStats.TakingInput = false;
        Screen = new CombatScreen(Universe, Homeworld);
    }

    Troop Place(string troopType, Empire owner)
    {
        Troop troop = ResourceManager.CreateTroop(troopType, owner);
        Homeworld.AddTroop(troop);
        Assert.IsTrue(Homeworld.Troops.Contains(troop), $"setup: {troopType} of {owner.Name} is on the planet");
        return troop;
    }

    [TestMethod]
    public void EachLivingUnitIsDrawnWhereTheFightPutItBackToFrontWithTheStandingBuildings()
    {
        AddUnarmedCombatBuildings(Homeworld, 4);
        Troop invaders = Place("Space Marine", Enemy);
        Troop defenders = Place("Space Marine", Player);
        Assert.IsTrue(Homeworld.Troops.Field.Fighting, "setup: the fight started");
        float[] ys = { 80f, 10f, 66f, 116f, 42f, 24f, 94f, 54f, 104f, 4f };
        for (int u = 0; u < invaders.Units.Count; ++u)
        {
            float lift = u < ys.Length ? 0f : 0.5f;
            invaders.Units[u].X = 60f + u;
            invaders.Units[u].Y = ys[u % ys.Length] + lift;
            defenders.Units[u].X = 140f - u;
            defenders.Units[u].Y = ys[ys.Length - 1 - u % ys.Length] + 1f + lift;
        }
        TroopUnit dead = defenders.Units[2];
        dead.HP = 0f;

        View.CollectFigures(fighting: true);
        Assert.AreEqual(39, View.Figures.Count, "every living soldier of both squads, and not the dead one");
        for (int i = 0; i < View.Figures.Count; ++i)
        {
            ZoomedTileView.Figure figure = View.Figures[i];
            Assert.AreNotSame(dead, figure.Unit, "the dead unit is left out");
            Assert.AreEqual(figure.Unit.X, figure.X, "at the unit's own place across the field");
            Assert.AreEqual(figure.Unit.Y, figure.Y, "and in depth");
            Assert.AreSame(figure.Unit.X < 100f ? invaders : defenders, figure.Troop, "with its own squad");
            if (i > 0)
                Assert.IsTrue(View.Figures[i - 1].Y <= figure.Y, "drawn back to front");
        }

        int standing = 0;
        foreach (Building b in Homeworld.Buildings)
            if (GroundFight.StandsInFight(b))
                ++standing;
        Assert.IsTrue(standing > 1, "setup: combat buildings stand");
        AssertEqual(standing, View.Standing.Count, "every standing combat building is drawn");
        for (int i = 1; i < View.Standing.Count; ++i)
            Assert.IsTrue(View.Standing[i - 1].Y <= View.Standing[i].Y, "back to front");
    }

    [TestMethod]
    public void AtPeaceASquadStandsScatteredWhereAFightWouldStartIt()
    {
        Place("Space Marine", Player);
        Assert.IsFalse(Homeworld.Troops.Field.Fighting, "setup: no fight");
        View.CollectFigures(fighting: false);
        AssertEqual(20, View.Figures.Count);
        foreach (Building b in Homeworld.Buildings)
            Assert.AreEqual(0f, b.FieldX, "the view leaves the buildings' spots to the fight, on the sim thread");
        GroundField.PlaceBuildings(Homeworld);
        float front = GroundField.FrontOfBuildings(Homeworld);
        Assert.IsTrue(front < GroundFight.FieldWidth, "setup: the planet's combat buildings have their spots");
        Vector2 garrison = GroundFight.GarrisonSpot(front, 0, 1);
        Assert.IsTrue(View.Figures.All(f => new Vector2(f.X, f.Y).Distance(garrison) <= GroundFight.StartSpread + 0.001f),
                      "the owner's squad stands in front of the combat buildings, where its fight starts");
        Assert.IsTrue(View.Figures.All(f => f.X < front - GroundFight.BuildingClearance + 0.001f), "clear of them");
        AssertEqual(20, View.Figures.Select(f => (f.X, f.Y)).Distinct().ToArray().Length, "each at his own spot");

        SetWar(Player, Enemy, false);
        Troop guests = Place("Space Marine", Enemy);
        View.CollectFigures(fighting: false);
        Vector2 invaders = GroundFight.InvaderSpot(0, 1);
        Assert.IsTrue(View.Figures.Where(f => f.Troop == guests).All(f => new Vector2(f.X, f.Y).Distance(invaders) <= GroundFight.StartSpread + 0.001f),
                      "another empire's squad stands past the staging area, where invaders start");
    }

    [TestMethod]
    public void InAFullFieldAKilledUnitStillFalls()
    {
        DisarmBuildings(Homeworld);
        for (int i = 0; i < TroopManager.MaxSquadsASide; ++i)
        {
            Place("Space Marine", Player);
            Place("Space Marine", Enemy);
        }
        Troop invaders = Homeworld.Troops.FieldTroops.First(t => t.Loyalty == Enemy);
        View.StepFigures(10.0);
        Assert.IsTrue(View.Figures.Count > 1024, $"setup: {View.Figures.Count} units on the field");
        View.StepFigures(10.02);
        invaders.Units[3].HP = 0f;
        View.StepFigures(10.04);
        AssertEqual(1, View.Falls.Count, "the view still tracks every unit, so the killed one falls");
    }

    [TestMethod]
    public void AUnitFacesItsTargetAndWithoutOneTheEnemysSide()
    {
        Troop invaders = Place("Space Marine", Enemy);
        Troop defenders = Place("Space Marine", Player);
        TroopUnit invader = invaders.Units[0];
        TroopUnit defender = defenders.Units[0];

        invader.ClearTarget();
        defender.ClearTarget();
        Assert.IsTrue(View.FacesRight(invaders, invader, 80f, fighting: true), "an invader with no target faces the defenders' side");
        Assert.IsFalse(View.FacesRight(defenders, defender, 80f, fighting: true), "a defender with no target faces the invaders' side");

        defender.Target = invader;
        invader.X = 130f;
        Assert.IsTrue(View.FacesRight(defenders, defender, 80f, fighting: true), "a unit faces its target, here to its right");
        invader.X = 80.2f;
        Assert.IsFalse(View.FacesRight(defenders, defender, 80f, fighting: true), "a target almost straight ahead leaves it facing its enemy's side");

        GroundField.PlaceBuildings(Homeworld);
        Building b = ArmedBuilding(Homeworld);
        invader.Target = null;
        invader.TargetBuilding = b;
        Assert.IsFalse(View.FacesRight(invaders, invader, b.FieldX + 10f, fighting: true), "a soldier past the building faces back at it when he targets it");
        Assert.IsTrue(View.FacesRight(invaders, invader, b.FieldX - 40f, fighting: true), "and one short of it faces forward to it");

        Assert.IsFalse(View.FacesRight(defenders, defender, 60f, fighting: false), "at peace the owner's side faces the staging area");
        Assert.IsTrue(View.FacesRight(invaders, invader, 200f, fighting: false), "and the others face the owner's side");
    }

    [TestMethod]
    public void TheFightCountsEachShotAUnitFires()
    {
        DisarmBuildings(Homeworld);
        Troop invaders = Place("Space Marine", Enemy);
        Troop defenders = Place("Space Marine", Player);
        int landed = 0;
        UState.EvtOnGroundShot += shot => { if (shot.ShooterTroop == invaders) ++landed; };

        for (int frame = 0; frame < 3600 && !invaders.IsDead && !defenders.IsDead
                            && invaders.Units.Count(u => u.ShotsFired > 0) < 3; ++frame)
            GroundFight.Update(Homeworld, 1f / 60f);
        Assert.IsTrue(Homeworld.Troops.Contains(invaders), "setup: the invaders are still there to be named as shooters");

        int inFlight = Homeworld.Troops.Field.ShotsInFlight?.Count(s => s.ShooterTroop == invaders) ?? 0;
        int counted = invaders.Units.Sum(u => u.ShotsFired);
        Assert.IsTrue(counted > 0, "setup: the invaders fired");
        Assert.AreEqual(landed + inFlight, counted, "each shot is counted once, on the unit that fired it");
        Assert.IsTrue(invaders.Units.Count(u => u.ShotsFired > 0) > 1, "each unit keeps its own count");
    }

    [TestMethod]
    public void AUnitPlaysItsAttackFramesForAMomentEachTimeItFires()
    {
        const double attack = ZoomedTileView.AttackTime;
        Troop troop = Place("Space Marine", Player);
        TroopUnit firing = troop.Units[0];
        TroopUnit quiet = troop.Units[1];
        firing.ShotsFired = 3;

        Assert.IsFalse(View.PlaysAttack(firing, 10.0, out _), "shots fired before the view saw the unit play nothing");
        Assert.IsFalse(View.PlaysAttack(quiet, 10.0, out _));

        ++firing.ShotsFired;
        Assert.IsTrue(View.PlaysAttack(firing, 10.25, out float share), "a new shot starts the attack frames");
        Assert.AreEqual(0f, share, 0.0001f, "from the first one");
        Assert.IsFalse(View.PlaysAttack(quiet, 10.25, out _), "only on the unit that fired");
        Assert.IsTrue(View.PlaysAttack(firing, 10.25 + attack / 2.0, out share));
        Assert.AreEqual(0.5f, share, 0.0001f, "half way through after half the attack time");

        ++firing.ShotsFired;
        Assert.IsTrue(View.PlaysAttack(firing, 10.25 + attack * 0.75, out share), "a shot while they play");
        Assert.AreEqual(0.75f, share, 0.0001f, "does not start them over");
        Assert.IsFalse(View.PlaysAttack(firing, 10.25 + attack, out _), "then the unit is idle again");

        ++firing.ShotsFired;
        Assert.IsTrue(View.PlaysAttack(firing, 11.25, out share), "the next shot plays them again");
        Assert.AreEqual(0f, share, 0.0001f);

        ++firing.ShotsFired;
        Assert.IsFalse(View.PlaysAttack(firing, 30.0, out _), "a shot fired while the view was not drawing the unit plays nothing when it is back");
        Assert.IsFalse(View.PlaysAttack(firing, 30.25, out _));
    }

    [TestMethod]
    public void AUnitsFramesRunFromItsTroopsFirstFrameThroughItsIdleAndAttackFrames()
    {
        Troop marine = Place("Space Marine", Player);
        Assert.AreEqual("marine_idle0000", marine.UnitFrame(UState, attacking: false, 0f).Name);
        Assert.AreEqual("marine_idle0003", marine.UnitFrame(UState, attacking: false, 0.99f).Name, "4 idle frames from frame 0");
        Assert.AreEqual("marine_attack0005", marine.UnitFrame(UState, attacking: true, 0.5f).Name, "10 attack frames");

        Troop tank = ResourceManager.CreateTroop("Spider Tank", Player);
        Assert.AreEqual("tank_idle02", tank.UnitFrame(UState, attacking: false, 0.99f).Name, "2 idle frames from frame 1");
        Assert.AreEqual("tank_attack05", tank.UnitFrame(UState, attacking: true, 0.5f).Name, "9 attack frames from frame 1");

        Universe.TransientContent.Unload();
        SubTexture frame = marine.UnitFrame(UState, attacking: true, 0.5f);
        Assert.AreEqual("marine_attack0005", frame.Name, "after a load from the game unloads the troop art");
        Assert.IsFalse(frame.Texture.IsDisposed, "the frames come from the art loaded again");
    }

    [TestMethod]
    public void TheDrone_TheAntlionAndTheWyvernAreDrawnLargerFromTheirTroopXml()
    {
        foreach (string large in new[] { "Ancient Assault Drone", "Antlion", "Wyvern" })
        {
            Troop troop = ResourceManager.CreateTroop(large, Player);
            troop.UnitDrawSize = 1f;
            Assert.AreEqual(1.5f, ZoomedTileView.DrawSizeOf(troop), $"{large}: its template's draw size, even on a troop loaded from a save");
        }
        Assert.AreEqual(1f, ZoomedTileView.DrawSizeOf(ResourceManager.CreateTroop("Space Marine", Player)), "1 when the XML leaves it out");
    }

    [TestMethod]
    public void AUnitsHealthBarShowsItsShareOfItsFullHealth()
    {
        Troop troop = ResourceManager.CreateTroop("Space Marine", Player);
        TroopUnit unit = troop.Units[0];
        unit.HP = troop.UnitMaxHP / 2f;
        Assert.AreEqual(0.5f, ZoomedTileView.HealthShare(troop, unit), 0.0001f);
        unit.HP = troop.UnitMaxHP * 2f;
        Assert.AreEqual(1f, ZoomedTileView.HealthShare(troop, unit), 0.0001f, "never past full");
    }
}
