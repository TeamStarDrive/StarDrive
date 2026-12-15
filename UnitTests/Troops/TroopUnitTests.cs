using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Data;
using Ship_Game.GameScreens.LoadGame;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Troops;

/// <summary>
/// A troop is a squad of soldiers: its troop type's soldier count, 20 when the XML leaves it out, each with the HP of
/// one of its troop's units when the XML gives no unit HP: 10 for each point of the XML Strength split across its
/// UnitCount, so a squad has more HP than its Strength says when it has more soldiers than units. HP is the living soldiers'
/// total; damage and healing given in strength points come as 10 HP each. Damage goes to the weakest living soldier
/// first, so soldiers fall one at a time; healing tops up the wounded, then brings fallen soldiers back one at a time.
/// Each level adds 5% to every soldier's max HP. Soldiers and their HP are saved.
/// </summary>
[TestClass]
public class TroopUnitTests : StarDriveTest
{
    const string Carrier = "TEST_Excalibur-Class Supercarrier";
    readonly Planet Homeworld;

    public TroopUnitTests()
    {
        LoadStarterShips(Carrier);
        CreateUniverseAndPlayerEmpire();
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
    }

    const int InfantryUnits = 20;

    static float[] HPs(Troop troop) => troop.Units.Select(u => u.HP).ToArray();

    static float[] Squad(float full, params float[] hurt)
        => hurt.Concat(Enumerable.Repeat(full, InfantryUnits - hurt.Length)).ToArray();

    static void AssertHPs(Troop troop, float[] expected, string what)
    {
        float[] actual = HPs(troop).OrderBy(hp => hp).ToArray();
        float[] wanted = expected.OrderBy(hp => hp).ToArray();
        AssertEqual(wanted.Length, actual.Length, $"{what}: unit count");
        for (int i = 0; i < wanted.Length; ++i)
            AssertEqual(0.001f, wanted[i], actual[i], $"{what}: unit HPs {string.Join(", ", actual)}");
        AssertEqual(0.001f, wanted.Sum(), troop.HP, $"{what}: HP is the units' total");
    }

    Troop Marine()
    {
        Troop troop = ResourceManager.CreateTroop("Space Marine", Player);
        Assert.IsTrue(troop.TryLandTroop(Homeworld), "setup: the troop lands");
        return troop;
    }

    PlanetGridSquare TileOf(Troop troop) => Homeworld.TilesList.Find(t => t.TroopsHere.ContainsRef(troop));

    [TestMethod]
    public void ANewSquadHasItsTypesSoldierCountEachWithTheHPOfOneOfItsUnits()
    {
        Troop marine = ResourceManager.CreateTroop("Space Marine", Player);
        AssertHPs(marine, Squad(10f), "Space Marine, no soldier or unit count in its XML: 20 soldiers of 10 HP, as one of its 10 units");
        Assert.IsTrue(marine.IsHealthFull, "a new squad is at full health");

        Troop wyvern = ResourceManager.CreateTroop("Wyvern", Player);
        AssertHPs(wyvern, new[] { 50f, 50f, 50f, 50f, 50f, 50f, 50f, 50f }, "Wyvern, 8 soldiers of 50 HP, its Strength of 15 split across 3 units");
        AssertEqual(0.001f, 400f, wyvern.MaxHP, "so the squad has 8 / 3 times the HP its Strength says");
    }

    [TestMethod]
    public void DamageFellsSoldiersOneAtATime()
    {
        Troop marine = Marine();

        marine.DamageTroop(2.5f, Homeworld, TileOf(marine), out bool dead);

        Assert.IsFalse(dead, "the squad lives on");
        AssertHPs(marine, Squad(10f, 0f, 0f, 5f), "after 2.5 damage");
        Assert.AreEqual(18, marine.Units.Count(u => u.Alive), "two soldiers fell");

        marine.DamageTroop(0.5f, Homeworld, TileOf(marine), out _);
        AssertHPs(marine, Squad(10f, 0f, 0f, 0f), "the wounded soldier takes the next hit");
    }

    [TestMethod]
    public void TheSquadDiesWithItsLastSoldier()
    {
        Troop marine = Marine();
        PlanetGridSquare tile = TileOf(marine);

        marine.DamageTroop(19.5f, Homeworld, tile, out bool dead);
        Assert.IsFalse(dead, "setup: one soldier is left");

        marine.DamageTroop(0.5f, Homeworld, tile, out dead);
        Assert.IsTrue(dead, "the squad dies with its last soldier");
        Assert.IsFalse(Homeworld.Troops.Contains(marine), "a dead squad leaves the planet");
    }

    [TestMethod]
    public void BoardingDamageBeyondTheSquadsHPIsLeftOver()
    {
        Ship ship = SpawnShip(Carrier, Player, Vector2.Zero);
        Troop marine = ResourceManager.CreateTroop("Space Marine", Player);
        marine.LandOnShip(ship);

        float damage = 22f;
        marine.DamageTroop(ship, ref damage);

        AssertEqual(0.001f, 2f, damage, "the damage beyond the squad's HP is left over");
        Assert.IsFalse(ship.GetOurTroops().Contains(marine), "the squad is gone from the ship");
    }

    [TestMethod]
    public void HealingTopsUpTheWoundedBeforeBringingFallenSoldiersBack()
    {
        Troop marine = Marine();
        marine.DamageTroop(2.5f, Homeworld, TileOf(marine), out _);
        AssertHPs(marine, Squad(10f, 0f, 0f, 5f), "setup: two fell, one wounded");

        marine.HealTroop(0.5f);
        AssertHPs(marine, Squad(10f, 0f, 0f), "the wounded soldier heals first");

        marine.HealTroop(1.5f);
        AssertHPs(marine, Squad(10f, 5f), "then a fallen soldier comes back, then the next");

        marine.HealTroop(100f);
        AssertHPs(marine, Squad(10f), "healing stops at full");
        Assert.IsTrue(marine.IsHealthFull, "the squad is full again");
    }

    [TestMethod]
    public void EachLevelAddsFivePercentToEverySoldiersMaxHP()
    {
        Troop marine = ResourceManager.CreateTroop("Space Marine", Player);
        marine.Level = 4;

        AssertEqual(0.001f, 12f, marine.UnitMaxHP, "level 4: +20%");
        AssertEqual(0.001f, 240f, marine.MaxHP, "twenty soldiers of 12");
        Assert.IsTrue(marine.IsWounded, "a level gained raises the max, not the HP");
    }

    [TestMethod]
    public void ANewTroopOfAnEmpireWithAMinimumLevelStartsFullAtThatLevel()
    {
        Player.data.MinimumTroopLevel = 2;

        Troop marine = ResourceManager.CreateTroop("Space Marine", Player);

        AssertEqual(2, marine.Level, "setup: the troop starts at the empire's minimum level");
        AssertHPs(marine, Squad(11f), "every soldier full at level 2");
        Assert.IsTrue(marine.IsHealthFull, "the new troop is at full health");
    }

    [TestMethod]
    public void SoldiersAndTheirHPAreSaved()
    {
        Troop marine = Marine();
        marine.DamageTroop(2.5f, Homeworld, TileOf(marine), out _);
        UState.StarDate = 1001f; // the loader needs a stardate past 1000

        SavedGame save = Universe.Save("UnitTest.TroopUnits", throwOnError: true);
        UniverseScreen loaded = LoadSave(save.SaveFile);

        Assert.IsNotNull(loaded, "setup: the save loads");
        Planet planet = loaded.UState.GetPlanet(Homeworld.Id);
        Troop[] wounded = planet.Troops.GetTroopsOf(loaded.UState.Player).Where(t => t.IsWounded).ToArray();
        Assert.AreEqual(1, wounded.Length, "setup: the wounded marine is on the loaded planet");
        AssertHPs(wounded[0], Squad(10f, 0f, 0f, 5f), "after the load");
    }
}
