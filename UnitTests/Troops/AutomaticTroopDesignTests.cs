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
/// An infantry squad's last team carries the best weapon aimed at buildings first, or none does; which depends on the
/// share of combat buildings and vehicles among what its own ground fights have met of the empires at war with it, the
/// last 30 per enemy, saved and counted once a turn and at load: under 10% none, from 10% one, never more, and one at
/// peace and before it has met anything (3100 A, 3320, 3380); factions are not counted. Vehicles carry the best vehicle weapon on every tank, and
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

    readonly bool AutomaticDesignsWereOn = Empire.AutomaticTroopDesignsOn;

    public AutomaticTroopDesignTests()
    {
        Empire.AutomaticTroopDesignsOn = true;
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
        Empire.AutomaticTroopDesignsOn = AutomaticDesignsWereOn;
        foreach (string uid in new[] { Rifle, ShortRifle, Launcher, Cannon })
            ResourceManager.RemoveGroundWeaponForTesting(uid);
        ResourceManager.RemoveTroopDesignForTesting(Default);
    }

    static void AddWeapon(string uid, GroundMount mount, GroundTarget aim, float damage, float range, float speed = 0f)
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = uid, Name = uid, GroundDamageSoft = damage, GroundDamageHard = damage, HitChance = 100f, FireDelay = 1f, GroundMount = mount,
            GroundTarget = aim, GroundEffectiveRange = range / 2f, GroundMaxRange = range, GroundCost = 5f, GroundSpeed = speed,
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
        AssertEqual(1, Empire.HeavyTeamsFor(atWar: true, 0, 0), "at war with nothing met yet, one as at peace (3380)");
        AssertEqual(0, Empire.HeavyTeamsFor(atWar: true, 9, 100), "under 10%");
        AssertEqual(1, Empire.HeavyTeamsFor(atWar: true, 10, 100), "from 10%");
        AssertEqual(1, Empire.HeavyTeamsFor(atWar: true, 30, 100), "still one from 30%");
        AssertEqual(1, Empire.HeavyTeamsFor(atWar: true, 100, 100), "and one at most, all armor: a squad of three teams keeps two for its main weapon");
    }

    [TestMethod]
    public void AnEmpireCountsOnlyTheCombatBuildingsAndSquadsItHasMetOfTheEmpiresAtWarWithIt()
    {
        Planet theirs = AddHomeWorldToEmpire(new Vector2(400_000), Enemy);
        foreach (Troop t in theirs.Troops.GetTroopsOf(Enemy).ToArray())
            theirs.Troops.TryRemoveTroop(t, quiet: true);
        for (int i = 0; i < 20; ++i)
            theirs.AddTroop(ResourceManager.CreateTroop("Space Marine", Enemy));

        SetWar(Player, Enemy, false);
        Player.UpdateHeavyTeams();
        AssertEqual(1, Player.HeavyTeams, "at peace one heavy team");

        SetWar(Player, Enemy, true);
        Player.UpdateHeavyTeams();
        AssertEqual(1, Player.HeavyTeams, "at war, their twenty infantry squads at home are not counted, as no fight of ours met them: one, as at peace (3380)");

        for (int i = 0; i < 10; ++i)
            Player.NoteGroundForceMet(Enemy, MetGroundForce.Soldiers, 0f, 0f);
        Player.UpdateHeavyTeams();
        AssertEqual(0, Player.HeavyTeams, "ten infantry squads met and nothing armored: none");

        Player.NoteGroundForceMet(Enemy, MetGroundForce.Building, 0f, 0f);
        Player.NoteGroundForceMet(Enemy, MetGroundForce.Vehicles, 1f, 0f);
        Player.UpdateHeavyTeams();
        AssertEqual(1, Player.HeavyTeams, "a combat building and a tank squad met among twelve bring it over a tenth");

        CreateThirdMajorEmpire();
        Empire third = ThirdMajor;
        SetWar(Player, third, false);
        for (int i = 0; i < 30; ++i)
            Player.NoteGroundForceMet(third, MetGroundForce.Soldiers, 0f, 0f);
        Player.UpdateHeavyTeams();
        AssertEqual(1, Player.HeavyTeams, "what it met of an empire it is at peace with does not count");
    }

    [TestMethod]
    public void AFactionIsNeverCountedAsAnEnemyAndCountsNothingItself()
    {
        Planet theirs = AddHomeWorldToEmpire(new Vector2(400_000), Enemy);
        theirs.AddTroop(ResourceManager.CreateTroop("Spider Tank", Enemy));
        Enemy.IsFaction = true;
        SetWar(Player, Enemy, false);
        Assert.IsTrue(Player.IsAtWarWith(Enemy), "setup: a faction counts as at war with everyone without a pact");
        Player.NoteGroundForceMet(Enemy, MetGroundForce.Soldiers, 0f, 0f);
        AssertEqual(0, Player.GroundForcesMetForTesting(Enemy).Length, "a faction's forces are never remembered (3380)");

        Player.UpdateHeavyTeams();
        AssertEqual(1, Player.HeavyTeams, "at peace with every empire, factions aside: one heavy team");

        Enemy.SetHeavyTeamsForTesting(0);
        Enemy.UpdateHeavyTeams();
        AssertEqual(0, Enemy.HeavyTeams, "a faction builds its premade designs and never counts");
    }

    [TestMethod]
    public void TheHeavyTeamCountComesBackFromTheForcesMetAndAQueuedDesignIsSaved()
    {
        SetWar(Player, Enemy, true);
        for (int i = 0; i < 10; ++i)
            Player.NoteGroundForceMet(Enemy, MetGroundForce.Soldiers, 0f, 0f);
        Player.UpdateHeavyTeams();
        AssertEqual(0, Player.HeavyTeams, "setup: ten infantry squads met, no heavy team");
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

        AssertEqual(0, loaded.UState.Player.HeavyTeams,
                    "the forces met are saved and the heavy-team count worked out from them at load, so a squad finished before the next count gets the same loadout (3380)");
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
        Assert.AreSame(best, Player.QueuedTroopDesign("Space Marine", "Spider Tank Basic"), "a design of another body");
        var locked = new TroopDesign { Name = Default, Troop = "Space Marine", Weapons = new[] { "Polaron Rifle" }, IsPlayerDesign = true };
        ResourceManager.AddTroopDesignForTesting(locked);
        Assert.IsFalse(Player.IsGroundWeaponAvailableForDesigns("Polaron Rifle"), "setup: the Polaron Rifle is locked");
        Assert.AreSame(best, Player.QueuedTroopDesign("Space Marine", Default), "a design the empire can no longer build");
        Assert.AreSame(ResourceManager.PremadeTroopDesign("Space Marine"), Player.QueuedTroopDesign("Space Marine", "Space Marine Basic"),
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
    public void AnAutomaticDesignNeverSlowsASoldierOrAnAirborneVehicleBelowHalfItsSpeedThoughAGroundVehicleMayBe()
    {
        const string heavy = "TEST_AutoHeavyRifle", light = "TEST_AutoLightRifle", plate = "TEST_AutoHeavyPlate", tankGun = "TEST_AutoHeavyCannon";
        const string airGun = "TEST_AutoHeavyAirGun";
        Player.SetHeavyTeamsForTesting(0);
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out Troop marine) && marine.UnitSpeed > 0f, "setup: a soldier that moves");
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Spider Tank", out Troop tank) && tank.UnitSpeed > 0f, "setup: a tank that moves");
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Federation Gunship", out Troop gunship) && gunship.IsAirborne && gunship.UnitSpeed > 0f,
                      "setup: an airborne vehicle that moves");
        try
        {
            float least = Empire.LeastSpeedShare;
            AddWeapon(heavy, GroundMount.Infantry, GroundTarget.Units, damage: 1000f, range: 50f, speed: -(1f - least + 0.1f) * marine.UnitSpeed);
            Player.UnlockEmpireGroundWeapon(heavy);
            Assert.AreEqual(Rifle, Player.AutomaticTroopDesign("Space Marine").WeaponOf(0), "a rifle that would slow a soldier below that share of his speed is passed over (3886)");
            Assert.AreEqual(Rifle, Player.ReferenceTroopDesign("Space Marine").WeaponOf(0), "by the reference design the search starts from too");

            AddWeapon(light, GroundMount.Infantry, GroundTarget.Units, damage: 1000f, range: 50f, speed: -(1f - least - 0.1f) * marine.UnitSpeed);
            Player.UnlockEmpireGroundWeapon(light);
            Assert.AreEqual(light, Player.AutomaticTroopDesign("Space Marine").WeaponOf(0), "one leaving him a little above it is carried");

            ResourceManager.AddGroundGearForTesting(new GroundGear
            {
                UID = plate, Group = GroundGear.ArmorGroup, GroundMount = GroundMount.Infantry, Armor = 50, GroundSpeed = -0.2f * marine.UnitSpeed,
            });
            Player.UnlockEmpireGroundGear(plate);
            TroopDesign marines = Player.AutomaticTroopDesign("Space Marine");
            Assert.IsFalse(Enumerable.Range(0, marine.GearSlotCount).Any(s => marines.GearAt(0, s) == plate),
                           "and a heavy plate on top of it, which would take the soldier below it, is left off");
            Assert.IsFalse(ResourceManager.TroopDesignSlowerThan(marines, marine.UnitSpeed * least), "every team keeps that share of its speed");

            AddWeapon(tankGun, GroundMount.GroundVehicle, GroundTarget.Buildings, damage: 1000f, range: 60f, speed: -(1f - least + 0.1f) * tank.UnitSpeed);
            Player.UnlockEmpireGroundWeapon(tankGun);
            Assert.AreEqual(tankGun, Player.AutomaticTroopDesign("Spider Tank").WeaponOf(0), "a ground vehicle may still lose more than half of its speed");

            AddWeapon(airGun, GroundMount.Vehicle, GroundTarget.Units, damage: 5000f, range: 60f, speed: -(1f - least + 0.1f) * gunship.UnitSpeed);
            Player.UnlockEmpireGroundWeapon(airGun);
            Player.UnlockEmpireTroop("Federation Gunship");
            TroopDesign gunships = Player.AutomaticTroopDesign("Federation Gunship");
            Assert.IsTrue(gunships is { IsAutomatic: true }, "setup: the airborne vehicle has an automatic design");
            Assert.IsFalse(Enumerable.Range(0, gunship.WeaponSlotCount).Any(s => gunships.WeaponAt(0, s) == airGun),
                           "an airborne vehicle passes over a gun that would slow it below half of its speed (4058)");
            Assert.IsFalse(ResourceManager.TroopDesignSlowerThan(gunships, gunship.UnitSpeed * least), "every team keeps half of its speed");
        }
        finally
        {
            foreach (string uid in new[] { heavy, light, tankGun, airGun })
                ResourceManager.RemoveGroundWeaponForTesting(uid);
            ResourceManager.RemoveGroundGearForTesting(plate);
        }
    }

    [TestMethod]
    public void AnInfantryDesignCarriesTheBestRiflesAndItsHeavyTeamsTheBestLauncherAVehicleTheBestCannon()
    {
        Player.SetHeavyTeamsForTesting(1);
        TroopDesign marines = Player.ReferenceTroopDesign("Space Marine");
        Assert.IsTrue(marines.IsAutomatic, "the automatic design");
        Assert.AreEqual("Space Marine: best loadout", marines.Name);
        CollectionAssert.AreEqual(Weapons((Rifle, 2), (Launcher, 1)), Teams(marines, 3),
                                  "two teams of the best rifle that reaches 40, not the stronger short one, and a heavy team");
        Assert.IsTrue(Enumerable.Range(0, 3).All(marines.ClosesIn), "every team closes in to its effective range");

        Player.SetHeavyTeamsForTesting(0);
        CollectionAssert.AreEqual(Weapons((Rifle, 3)), Teams(Player.ReferenceTroopDesign("Space Marine"), 3), "none when they field little");

        CollectionAssert.AreEqual(Weapons((Cannon, 3)), Teams(Player.ReferenceTroopDesign("Spider Tank"), 3),
                                  "every tank carries the best vehicle weapon");
        Player.UnlockEmpireTroop("Wyvern");
        Assert.AreSame(ResourceManager.PremadeTroopDesign("Wyvern"), Player.AutomaticTroopDesign("Wyvern"), "a creature keeps its own");
    }

    [TestMethod]
    public void ThePlayersBuildableDefaultComesFirstAndTheAIAlwaysBuildsTheAutomaticDesign()
    {
        var mine = new TroopDesign
        {
            Name = Default, Troop = "Space Marine", Weapons = new[] { "Basic Rifle" }, IsPlayerDesign = true, IsDefault = true,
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
        AssertEqual(8, marines.Units.Count(u => u.Weapon == Rifle), "two teams of four with the best rifle");
        AssertEqual(4, marines.Units.Count(u => u.Weapon == Launcher), "and one with the launcher");

        Enemy.UnlockEmpireTroop("Space Marine");
        Assert.IsTrue(Enemy.AutomaticTroopDesign("Space Marine").IsAutomatic, "setup: the other empire has an automatic design for the body");
        Enemy.IsFaction = true;
        Troop factions = ResourceManager.CreateTroop("Space Marine", Enemy);
        Assert.IsTrue(factions.Units.All(u => u.Weapon == "Basic Rifle"), "a faction's squad carries its premade gear");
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

        Player.SetHeavyTeamsForTesting(0);
        Troop built = Rush();
        AssertEqual(0, built.Units.Count(u => u.Weapon == Launcher), "it comes out with the loadout of when it is finished: no heavy team");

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
