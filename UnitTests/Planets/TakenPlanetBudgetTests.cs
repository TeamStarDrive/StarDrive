using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Planets;

/// <summary>
/// A planet that comes to a new owner from another empire, by surrender, invasion or a gift, starts at its new owner's
/// whole budget for it, where its budget started at 0 and rose a tenth of the way each turn; a surrendered empire's
/// planets have theirs on the turn they come over (#611, 3952). A new colony's budget still rises from 0.
/// </summary>
[TestClass]
public class TakenPlanetBudgetTests : StarDriveTest
{
    readonly Planet EnemyHome;

    public TakenPlanetBudgetTests()
    {
        CreateUniverseAndPlayerEmpire();
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        AddHomeWorldToEmpire(new Vector2(2000), Player);
        EnemyHome = AddHomeWorldToEmpire(new Vector2(300_000), Enemy);
        Player.AddMoney(5000);
        for (int i = 0; i < 30; ++i)
            PlanThePlayersBudget();
        AssertGreaterThan(Player.AI.ColonyBudget, 0f, "setup: the player has a colony budget");
    }

    void PlanThePlayersBudget()
    {
        Player.UpdateMaxColonyValues();
        Player.AI.RunEconomicPlanner();
    }

    [TestMethod]
    public void ASurrenderedEmpiresPlanetHasItsWholeBudgetOnTheTurnItComesOver()
    {
        Player.AbsorbEmpire(Enemy);
        Assert.AreNotEqual(Planet.ColonyType.Colony, EnemyHome.CType, "setup: the planet keeps its governor");
        float civilian = EnemyHome.Budget.CivilianAlloc;
        AssertGreaterThan(civilian, 0f, "its civilian budget is there on the turn it comes over");

        EnemyHome.DoGoverning();

        AssertEqual(0.01f, civilian, EnemyHome.Budget.CivilianAlloc, "and it is the whole of it, which the next turn keeps");
    }

    [TestMethod]
    public void AnInvadedPlanetStartsAtItsWholeBudget()
    {
        EnemyHome.ChangeOwnerByInvasion(Player, EnemyHome.Level);
        EnemyHome.CType = Planet.ColonyType.Core;
        PlanThePlayersBudget();
        EnemyHome.DoGoverning();
        float civilian = EnemyHome.Budget.CivilianAlloc;
        AssertGreaterThan(civilian, 0f, "setup: the governor works out the planet's budget");

        EnemyHome.DoGoverning();

        AssertEqual(0.01f, civilian, EnemyHome.Budget.CivilianAlloc, "its first budget is the whole of it, where it rose a tenth of the way each turn");
    }
}
