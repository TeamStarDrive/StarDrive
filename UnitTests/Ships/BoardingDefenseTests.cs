using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.GameScreens.LoadGame;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Ships;

/// <summary>
/// A ship's mechanical boarding defense, its internal defenses (3566): a vehicle or airborne squad aboard adds half its
/// strength to their most while aboard, and infantry counts as the ship's troops (3567); what is left of them only falls
/// with their most, so a vehicle leaving or a command module shot out takes its points from it, while a rise leaves it to
/// repair (3569, 3579); they repair up to their most, the vehicles' share included; what is left is kept across a save;
/// and boarders take a ship once no infantry and no defenses are left, its vehicles lost with it.
/// </summary>
[TestClass]
public class BoardingDefenseTests : StarDriveTest
{
    const string Vehicle = "Spider Tank";
    const string Infantry = "Space Marine";
    readonly Ship Ship;

    public BoardingDefenseTests()
    {
        LoadStarterShips("TEST_Heavy Carrier mk1", "Assault Shuttle", "Terran Assault Shuttle");
        CreateUniverseAndPlayerEmpire();
        UnlockAllShipsFor(Player);
        UState.Objects.EnableParallelUpdate = false;
        Ship = SpawnShip("TEST_Heavy Carrier mk1", Player, Vector2.Zero);
        Ship.KillAllTroops();
        Ship.InCombat = true;
        Update(Ship);
        AssertGreaterThan(Ship.MechanicalBoardingDefense, 0f, "setup: a ship with command modules");
        AssertEqual(0.01f, Ship.BoardingDefenseMax, Ship.CurrentMechanicalBoardingDefense, "setup: its defenses are whole");
    }

    static void Update(Ship ship)
        => typeof(Ship).GetMethod("UpdateModulesAndStatus", BindingFlags.Instance | BindingFlags.NonPublic)
                       .Invoke(ship, new object[] { FixedSimTime.One });

    static Troop Squad(string body, Empire owner, Ship aboard)
    {
        Troop squad = ResourceManager.CreateTroop(body, owner);
        squad.LandOnShip(aboard);
        return squad;
    }

    void WearDefenses(float points)
    {
        Assert.IsFalse(Ship.HasOurTroops, "setup: crew-killing hits chip the defenses only with no troops aboard");
        float left = Ship.CurrentMechanicalBoardingDefense - points;
        while (Ship.CurrentMechanicalBoardingDefense > left)
            Ship.CauseTroopDamage(1000f);
    }

    float ShareOf(Troop vehicle) => vehicle.Strength * Ship.VehicleBoardingDefenseShare;

    [TestMethod]
    public void AVehicleAboardAddsHalfItsStrengthToTheDefensesMostAndInfantryCountsAsTroops()
    {
        WearDefenses(5f);
        float left = Ship.CurrentMechanicalBoardingDefense;
        Troop tank = Squad(Vehicle, Player, Ship);
        Troop marines = Squad(Infantry, Player, Ship);
        Update(Ship);

        AssertEqual(0.01f, ShareOf(tank), Ship.VehicleBoardingDefense, "the vehicle adds half its strength to the defenses");
        AssertEqual(0.01f, Ship.MechanicalBoardingDefense + ShareOf(tank), Ship.BoardingDefenseMax, "to their most");
        AssertEqual(0.01f, left, Ship.CurrentMechanicalBoardingDefense, "what is left of them waits for repair to rise");
        AssertEqual(0.01f, marines.Strength, Ship.TroopBoardingDefense, "the infantry counts as the ship's troops, the vehicle not");
    }

    [TestMethod]
    public void AVehicleLeavingTakesItsShareFromWhatIsLeft()
    {
        WearDefenses(5f);
        Troop tank = Squad(Vehicle, Player, Ship);
        Update(Ship);
        float left = Ship.CurrentMechanicalBoardingDefense;
        AssertEqual(0.01f, ShareOf(tank), Ship.VehicleBoardingDefense, "setup: the vehicle's share is counted");
        AssertGreaterThan(left - ShareOf(tank), 0f, "setup: more is left than the vehicle's share");

        Ship.RemoveAnyTroop(tank);
        Update(Ship);

        AssertEqual(0.01f, left - ShareOf(tank), Ship.CurrentMechanicalBoardingDefense, "the vehicle takes its share from what is left");
    }

    [TestMethod]
    public void ACommandModuleShotOutTakesItsPointsFromWhatIsLeft()
    {
        ShipModule cockpit = Ship.Modules.Where(m => m.MechanicalBoardingDefense > 0f).MinBy(m => m.MechanicalBoardingDefense);
        float points = cockpit.MechanicalBoardingDefense;
        float most = Ship.MechanicalBoardingDefense;
        WearDefenses(points / 2f);
        float left = Ship.CurrentMechanicalBoardingDefense;
        AssertGreaterThan(left - points, 0f, "setup: more is left than the module gives");

        cockpit.SetHealth(0f, "Test");
        Update(Ship);

        AssertEqual(0.01f, most - points, Ship.MechanicalBoardingDefense, "the module's points leave the defenses' most");
        AssertEqual(0.01f, left - points, Ship.CurrentMechanicalBoardingDefense, "and what is left of them falls by as much");
        Update(Ship);
        AssertEqual(0.01f, left - points, Ship.CurrentMechanicalBoardingDefense, "once");
    }

    [TestMethod]
    public void ACommandModuleBackLeavesWhatIsLeftToRepair()
    {
        ShipModule bridge = Ship.Modules.Where(m => m.MechanicalBoardingDefense > 0f).MaxBy(m => m.MechanicalBoardingDefense);
        float most = Ship.MechanicalBoardingDefense;
        WearDefenses(Ship.CurrentMechanicalBoardingDefense - 4f);
        AssertLessThan(Ship.CurrentMechanicalBoardingDefense, bridge.MechanicalBoardingDefense, "setup: less is left than the module gives");
        bridge.SetHealth(0f, "Test");
        Update(Ship);
        AssertEqual(0f, Ship.CurrentMechanicalBoardingDefense, "setup: the module shot out takes what was left");

        bridge.SetHealth(bridge.ActualMaxHealth, "Test");
        Update(Ship);

        AssertEqual(0.01f, most, Ship.MechanicalBoardingDefense, "setup: the module's points are back in the most");
        AssertEqual(0f, Ship.CurrentMechanicalBoardingDefense, "what is left does not rise with the module back, in a fight");
    }

    [TestMethod]
    public void TheDefensesRepairUpToTheirMostWithTheVehiclesShare()
    {
        WearDefenses(20f);
        Squad(Vehicle, Player, Ship);
        Ship.InCombat = false;
        for (int i = 0; i < 8; ++i)
            Update(Ship);

        AssertGreaterThan(Ship.VehicleBoardingDefense, 0f, "setup: the vehicle's share is in the defenses");
        AssertEqual(0.01f, Ship.BoardingDefenseMax, Ship.CurrentMechanicalBoardingDefense, "out of combat they repair to their most, the vehicle's share with it");
    }

    [TestMethod]
    public void WhatIsLeftOfTheDefensesIsKeptAcrossASave()
    {
        UState.StarDate = 1042.5f;
        WearDefenses(10f);
        Squad(Vehicle, Player, Ship);
        RunObjectsSim(TestSimStep);
        Ship.InCombat = true;
        Update(Ship);
        float left = Ship.CurrentMechanicalBoardingDefense;
        AssertLessThan(left, Ship.BoardingDefenseMax, "setup: the defenses are worn, their most with the vehicle's share");

        SavedGame save = Universe.Save("UnitTest.BoardingDefense", throwOnError: true);
        UniverseScreen loaded = LoadSave(save.SaveFile);
        Ship back = loaded.UState.Objects.FindShip(Ship.Id);
        back.InCombat = true;
        Update(back);

        AssertEqual(0.01f, left, back.CurrentMechanicalBoardingDefense, "a loaded ship keeps what was left of its defenses");
    }

    [TestMethod]
    public void BoardersTakeAShipWithNoInfantryAndNoDefensesLeftAndItsVehiclesAreLostWithIt()
    {
        WearDefenses(Ship.CurrentMechanicalBoardingDefense);
        Troop tank = Squad(Vehicle, Player, Ship);
        for (int i = 0; i < 4; ++i)
            Squad(Infantry, Enemy, Ship);
        Assert.IsTrue(Ship.TroopsAreBoardingShip, "setup: boarders are aboard");

        RunSimWhile((simTimeout: 60, fatal: true), () => Ship.Loyalty == Player);

        Assert.IsFalse(Ship.GetOurTroops().Contains(tank), "the vehicle aboard is lost with the ship");
        Assert.IsTrue(Ship.GetOurTroops().All(t => t.Loyalty == Enemy), "only the boarders are aboard it now");
    }
}
