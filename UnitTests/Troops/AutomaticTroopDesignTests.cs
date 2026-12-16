using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.GameScreens.LoadGame;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Troops;

/// <summary>
/// An empire's automatic design for a body (3044 B, 3093 C) arms its fireteams with the best weapon the empire can use
/// on that body, by damage per second with its techs, leaving out weapons that reach under 40 while anything else fits.
/// An infantry squad's last 0 to 2 teams carry the best weapon aimed at buildings first; how many depends on the share
/// of combat buildings and vehicles among what the empires at war with it field on their planets and ships, counted
/// once a turn and saved: under 10% none, under 30% one, more two, and one at peace (3100 A); factions are not counted. Vehicles carry the best vehicle weapon on every tank, and
/// creatures their own. The player's default design for a body, while the player can build it, comes before the
/// automatic one; AI empires build the automatic one, or a premade design for the AI (3188, PremadeAITroopDesignTests). Every squad made for an empire gets that design, a
/// faction's its premade one. A colony queues a squad by its design, the automatic one by its body alone, which gets
/// the best loadout when it is finished (3102 A).
/// </summary>
[TestClass]
public class AutomaticTroopDesignTests : StarDriveTest
{
    const string Rifle = "TEST_AutoRifle";
    const string ShortRifle = "TEST_AutoShortRifle";
    const string Launcher = "TEST_AutoLauncher";
    const string Cannon = "TEST_AutoCannon";
    const string Default = "TEST_DefaultMarines";
    const string Carrier = "TEST_Excalibur-Class Supercarrier";
    readonly Planet Homeworld;

    public AutomaticTroopDesignTests()
    {
        LoadStarterShips(Carrier);
        CreateUniverseAndPlayerEmpire();
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
        AddWeapon(Rifle, GroundMount.Infantry, GroundTarget.Units, damage: 100f, range: 50f);
        AddWeapon(ShortRifle, GroundMount.Infantry, GroundTarget.Units, damage: 1000f, range: 20f);
        AddWeapon(Launcher, GroundMount.Infantry, GroundTarget.Buildings, damage: 50f, range: 60f);
        AddWeapon(Cannon, GroundMount.Vehicle, GroundTarget.Buildings, damage: 100f, range: 60f);
        foreach (string uid in new[] { Rifle, ShortRifle, Launcher, Cannon })
        {
            Player.UnlockEmpireGroundWeapon(uid);
            Enemy.UnlockEmpireGroundWeapon(uid);
        }
        Player.UnlockEmpireTroop("Spider Tank");
    }

    [TestCleanup]
    public void RemoveTestContent()
    {
        foreach (string uid in new[] { Rifle, ShortRifle, Launcher, Cannon })
            ResourceManager.RemoveGroundWeaponForTesting(uid);
        ResourceManager.RemoveTroopDesignForTesting(Default);
    }

    static void AddWeapon(string uid, GroundMount mount, GroundTarget aim, float damage, float range)
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = uid, Name = uid, DamageAmount = damage, HitChance = 100f, FireDelay = 1f, GroundMount = mount,
            GroundTarget = aim, GroundEffectiveRange = range / 2f, GroundMaxRange = range, GroundCost = 5f,
        });
    }

    static string[] Teams(TroopDesign design, int figures) => Enumerable.Range(0, figures).Select(design.WeaponOf).ToArray();

    static string[] Weapons(params (string weapon, int teams)[] runs)
        => runs.SelectMany(r => Enumerable.Repeat(r.weapon, r.teams)).ToArray();

    static void SetWar(Empire a, Empire b, bool atWar)
    {
        a.GetRelations(b).AtWar = atWar;
        b.GetRelations(a).AtWar = atWar;
    }

    [TestMethod]
    public void HeavyTeamsGoByTheArmoredShareOfWhatTheEnemiesFieldAndAreOneAtPeace()
    {
        AssertEqual(1, Empire.HeavyTeamsFor(atWar: false, 0, 0), "at peace");
        AssertEqual(0, Empire.HeavyTeamsFor(atWar: true, 0, 0), "an enemy with nothing on the ground");
        AssertEqual(0, Empire.HeavyTeamsFor(atWar: true, 9, 100), "under 10%");
        AssertEqual(1, Empire.HeavyTeamsFor(atWar: true, 10, 100), "from 10%");
        AssertEqual(1, Empire.HeavyTeamsFor(atWar: true, 29, 100), "under 30%");
        AssertEqual(2, Empire.HeavyTeamsFor(atWar: true, 30, 100), "from 30%");
    }

    [TestMethod]
    public void AnEmpireCountsTheCombatBuildingsAndSquadsOfTheEmpiresAtWarWithIt()
    {
        Planet theirs = AddHomeWorldToEmpire(new Vector2(400_000), Enemy);
        int buildings = 0;
        foreach (Building b in theirs.Buildings)
            if (b.IsAttackable)
                ++buildings;
        Assert.IsTrue(buildings > 0, "setup: their homeworld has combat buildings");
        foreach (Troop t in theirs.Troops.GetTroopsOf(Enemy).ToArray())
            theirs.Troops.TryRemoveTroop(theirs.TilesList.First(tile => tile.TroopsHere.ContainsRef(t)), t, quiet: true);

        SetWar(Player, Enemy, false);
        Player.UpdateHeavyTeams();
        AssertEqual(1, Player.HeavyTeams, "at peace one heavy team");

        SetWar(Player, Enemy, true);
        Player.UpdateHeavyTeams();
        AssertEqual(2, Player.HeavyTeams, $"an enemy with only its {buildings} combat buildings is all armor");

        PlanetGridSquare[] free = theirs.TilesList.Where(t => t.NothingOnTile).ToArray();
        Assert.IsTrue(free.Length >= 4 * buildings, "setup: room for four squads per building");
        for (int i = 0; i < 4 * buildings; ++i)
            theirs.AddTroop(ResourceManager.CreateTroop("Space Marine", Enemy), free[i]);
        Player.UpdateHeavyTeams();
        AssertEqual(1, Player.HeavyTeams, "four infantry squads for every building make a fifth of it armor");

        Assert.IsTrue(free.Length >= 5 * buildings, "setup: room for a tank squad per building too");
        for (int i = 4 * buildings; i < 5 * buildings; ++i)
            theirs.AddTroop(ResourceManager.CreateTroop("Spider Tank", Enemy), free[i]);
        Player.UpdateHeavyTeams();
        AssertEqual(2, Player.HeavyTeams, "and a tank squad for every building brings it to a third, as tanks are armor too");

        for (int i = 0; i < 5 * buildings; ++i)
            theirs.Troops.TryRemoveTroop(free[i], free[i].TroopsHere[0], quiet: true);
        Ship carrier = SpawnShip(Carrier, Enemy, new Vector2(400_000));
        UState.Objects.UpdateLists(true);
        Assert.IsTrue(Enemy.OwnedShips.Contains(carrier), "setup: the carrier is theirs");
        foreach (Troop crew in carrier.GetOurTroops().ToArray())
            carrier.RemoveAnyTroop(crew);
        for (int i = 0; i < 4 * buildings; ++i)
            ResourceManager.CreateTroop("Space Marine", Enemy).LandOnShip(carrier);
        Assert.IsTrue(carrier.TroopCount >= 4 * buildings, "setup: the squads are aboard");
        Player.UpdateHeavyTeams();
        AssertEqual(1, Player.HeavyTeams, "squads aboard their ships count as well");
    }

    [TestMethod]
    public void AFactionIsNeverCountedAsAnEnemyAndCountsNothingItself()
    {
        Planet theirs = AddHomeWorldToEmpire(new Vector2(400_000), Enemy);
        theirs.AddTroop(ResourceManager.CreateTroop("Spider Tank", Enemy), theirs.TilesList.First(t => t.NothingOnTile));
        Enemy.IsFaction = true;
        SetWar(Player, Enemy, false);
        Assert.IsTrue(Player.IsAtWarWith(Enemy), "setup: a faction counts as at war with everyone without a pact");

        Player.UpdateHeavyTeams();
        AssertEqual(1, Player.HeavyTeams, "at peace with every empire, factions aside: one heavy team");

        Enemy.SetHeavyTeamsForTesting(0);
        Enemy.UpdateHeavyTeams();
        AssertEqual(0, Enemy.HeavyTeams, "a faction builds its premade designs and never counts");
    }

    [TestMethod]
    public void TheHeavyTeamCountAndAQueuedDesignAreSaved()
    {
        Player.SetHeavyTeamsForTesting(2);
        var mine = new TroopDesign
        {
            Name = Default, Troop = "Space Marine", Weapons = new[] { Launcher }, IsPlayerDesign = true, IsDefault = true,
        };
        ResourceManager.AddTroopDesignForTesting(mine);
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out Troop body), "setup: the Space Marine");
        Homeworld.Construction.ClearQueue();
        Homeworld.Construction.Enqueue(body, QueueItemType.Troop);
        UState.StarDate = 1001f;

        SavedGame save = Universe.Save("UnitTest.AutomaticTroopDesigns", throwOnError: true);
        UniverseScreen loaded = LoadSave(save.SaveFile);

        AssertEqual(2, loaded.UState.Player.HeavyTeams, "the heavy-team count is saved, so a squad finished before the next count gets the same loadout");
        Assert.AreEqual(Default, loaded.UState.GetPlanet(Homeworld.Id).ConstructionQueueSnapshot.Single().TroopDesignName,
                        "and so is the design a queued squad was ordered with");
    }

    [TestMethod]
    public void AQueuedDesignThatIsGoneMadeForAnotherBodyOrCannotBeBuiltGivesWayToTheBestLoadout()
    {
        Player.SetHeavyTeamsForTesting(1);
        TroopDesign best = Player.AutomaticTroopDesign("Space Marine");
        Assert.AreSame(best, Player.QueuedTroopDesign("Space Marine", null), "a best-loadout squad");
        Assert.AreSame(best, Player.QueuedTroopDesign("Space Marine", "TEST_NoSuchDesign"), "a design that was deleted");
        Assert.AreSame(best, Player.QueuedTroopDesign("Space Marine", "Spider Tank"), "a design of another body");
        var locked = new TroopDesign { Name = Default, Troop = "Space Marine", Weapons = new[] { "Polaron Rifle" }, IsPlayerDesign = true };
        ResourceManager.AddTroopDesignForTesting(locked);
        Assert.IsFalse(Player.IsGroundWeaponAvailableForDesigns("Polaron Rifle"), "setup: the Polaron Rifle is locked");
        Assert.AreSame(best, Player.QueuedTroopDesign("Space Marine", Default), "a design the empire can no longer build");
        Assert.AreSame(ResourceManager.PremadeTroopDesign("Space Marine"), Player.QueuedTroopDesign("Space Marine", "Space Marine"),
                       "while a premade design stays itself");
    }

    [TestMethod]
    public void TheAutomaticDesignFollowsNewUnlocks()
    {
        Player.SetHeavyTeamsForTesting(0);
        Assert.AreEqual(Rifle, Player.AutomaticTroopDesign("Space Marine").WeaponOf(0), "setup: the best rifle so far");
        const string better = "TEST_AutoBetterRifle";
        AddWeapon(better, GroundMount.Infantry, GroundTarget.Units, damage: 200f, range: 50f);
        try
        {
            Assert.AreEqual(Rifle, Player.AutomaticTroopDesign("Space Marine").WeaponOf(0), "a stronger rifle counts only once it is unlocked");
            Player.UnlockEmpireGroundWeapon(better);
            Assert.AreEqual(better, Player.AutomaticTroopDesign("Space Marine").WeaponOf(0), "and then at once");
        }
        finally
        {
            ResourceManager.RemoveGroundWeaponForTesting(better);
        }
    }

    [TestMethod]
    public void AnInfantryDesignCarriesTheBestRiflesAndItsHeavyTeamsTheBestLauncherAVehicleTheBestCannon()
    {
        Player.SetHeavyTeamsForTesting(1);
        TroopDesign marines = Player.AutomaticTroopDesign("Space Marine");
        Assert.IsTrue(marines.IsAutomatic, "the automatic design");
        Assert.AreEqual("Space Marine: best loadout", marines.Name);
        CollectionAssert.AreEqual(Weapons((Rifle, 4), (Launcher, 1)), Teams(marines, 5),
                                  "four teams of the best rifle that reaches 40, not the stronger short one, and a heavy team");
        Assert.IsTrue(Enumerable.Range(0, 5).All(marines.ClosesIn), "every team closes in to its effective range");

        Player.SetHeavyTeamsForTesting(2);
        CollectionAssert.AreEqual(Weapons((Rifle, 3), (Launcher, 2)), Teams(Player.AutomaticTroopDesign("Space Marine"), 5),
                                  "two heavy teams when the enemies field much armor");
        Player.SetHeavyTeamsForTesting(0);
        CollectionAssert.AreEqual(Weapons((Rifle, 5)), Teams(Player.AutomaticTroopDesign("Space Marine"), 5), "none when they field little");

        CollectionAssert.AreEqual(Weapons((Cannon, 4)), Teams(Player.AutomaticTroopDesign("Spider Tank"), 4),
                                  "every tank carries the best vehicle weapon");
        Player.UnlockEmpireTroop("Wyvern");
        Assert.AreSame(ResourceManager.PremadeTroopDesign("Wyvern"), Player.AutomaticTroopDesign("Wyvern"), "a creature keeps its own");
    }

    [TestMethod]
    public void ThePlayersBuildableDefaultComesFirstAndTheAIAlwaysBuildsTheAutomaticDesign()
    {
        var mine = new TroopDesign
        {
            Name = Default, Troop = "Space Marine", Weapons = new[] { "Terran Rifle" }, IsPlayerDesign = true, IsDefault = true,
        };
        ResourceManager.AddTroopDesignForTesting(mine);

        Assert.AreSame(mine, Player.TroopDesignFor("Space Marine"), "the player's default for the body");
        Enemy.UnlockEmpireTroop("Space Marine");
        Assert.IsTrue(Enemy.TroopDesignFor("Space Marine").IsAutomatic, "an AI empire builds its automatic design");
        Assert.AreSame(ResourceManager.PremadeTroopDesign("Ancient Assault Drone"), Player.TroopDesignFor("Ancient Assault Drone"),
                       "a body the empire does not have keeps its premade design");

        mine.Weapons = new[] { "TEST_NoSuchWeapon" };
        Assert.IsTrue(Player.TroopDesignFor("Space Marine").IsAutomatic, "a default the player cannot build gives way to the automatic one");
    }

    [TestMethod]
    public void ASquadMadeForAnEmpireGetsItsDesignAndAFactionsItsPremadeOne()
    {
        Player.SetHeavyTeamsForTesting(1);
        Troop marines = ResourceManager.CreateTroop("Space Marine", Player);
        AssertEqual(16, marines.Units.Count(u => u.Weapon == Rifle), "four teams of four with the best rifle");
        AssertEqual(4, marines.Units.Count(u => u.Weapon == Launcher), "and one with the launcher");

        Enemy.UnlockEmpireTroop("Space Marine");
        Assert.IsTrue(Enemy.AutomaticTroopDesign("Space Marine").IsAutomatic, "setup: the other empire has an automatic design for the body");
        Enemy.IsFaction = true;
        Troop factions = ResourceManager.CreateTroop("Space Marine", Enemy);
        Assert.IsTrue(factions.Units.All(u => u.Weapon == "Terran Rifle"), "a faction's squad carries its premade gear");
    }

    [TestMethod]
    public void AQueuedSquadKeepsItsDesignAndABestLoadoutOneGetsTheLoadoutOfWhenItIsFinished()
    {
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out Troop body), "setup: the Space Marine");
        Player.SetHeavyTeamsForTesting(1);
        Homeworld.Construction.ClearQueue();
        Homeworld.Construction.Enqueue(body, QueueItemType.Troop);
        QueueItem queued = Homeworld.ConstructionQueueSnapshot.Single();
        Assert.IsNull(queued.TroopDesignName, "the best loadout is queued by its body alone");
        AssertEqual(0.001f, Player.TroopDesignActualCost(Player.AutomaticTroopDesign("Space Marine")), queued.Cost,
                    "at the price of the loadout when queued");

        Player.SetHeavyTeamsForTesting(2);
        Troop built = Rush();
        AssertEqual(8, built.Units.Count(u => u.Weapon == Launcher), "it comes out with the loadout of when it is finished: two heavy teams");

        var mine = new TroopDesign
        {
            Name = Default, Troop = "Space Marine", Weapons = new[] { Launcher }, IsPlayerDesign = true, IsDefault = true,
        };
        ResourceManager.AddTroopDesignForTesting(mine);
        Homeworld.Construction.Enqueue(body, QueueItemType.Troop);
        Assert.AreEqual(Default, Homeworld.ConstructionQueueSnapshot.Single().TroopDesignName, "the player's default is queued by its name");
        AssertEqual(0.001f, Player.TroopDesignActualCost(mine), Homeworld.ConstructionQueueSnapshot.Single().Cost, "at its price");
        Assert.IsTrue(Rush().Units.All(u => u.Weapon == Launcher), "and comes out as that design");

        Player.UnlockEmpireTroop("Wyvern");
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Wyvern", out Troop wyvern), "setup: the Wyvern");
        Homeworld.Construction.Enqueue(wyvern, QueueItemType.Troop);
        Assert.IsNull(Homeworld.ConstructionQueueSnapshot.Single().TroopDesignName,
                      "a body whose best loadout is its premade one is queued by its body too");
    }

    Troop Rush()
    {
        Troop[] before = Homeworld.Troops.GetTroopsOf(Player).ToArray();
        bool debug = UState.Debug;
        UState.Debug = true;
        try
        {
            Assert.IsTrue(Homeworld.Construction.RushProduction(0, 1000f, rushButton: true), "setup: the squad is rushed");
        }
        finally
        {
            UState.Debug = debug;
        }
        return Homeworld.Troops.GetTroopsOf(Player).Single(t => !before.Contains(t));
    }
}
