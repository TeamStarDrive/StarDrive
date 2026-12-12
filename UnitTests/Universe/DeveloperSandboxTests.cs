using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.Data;

namespace UnitTests.Universe;

/// <summary>
/// The Dev Sandbox plays the Terrans, found by their race key, so renaming their empire does not break it; a preference
/// that matches no race starts with the first major race instead of failing.
/// </summary>
[TestClass]
public class DeveloperSandboxTests : StarDriveTest
{
    [TestMethod]
    public void TheSandboxPlaysTheTerransEvenWhenTheirEmpireIsRenamed()
    {
        IEmpireData terrans = ResourceManager.MajorRaces.First(d => d.Traits.ShipType == "Terran");
        string name = terrans.Traits.Name;
        terrans.Traits.Name = "TEST_Renamed Empire";
        try
        {
            Assert.IsTrue(DeveloperUniverse.PlayerFilter(terrans, DeveloperSandbox.PlayerRace), "the sandbox's race key still finds them");
            Assert.AreSame(terrans, DeveloperUniverse.PickPlayer(DeveloperSandbox.PlayerRace));
        }
        finally
        {
            terrans.Traits.Name = name;
        }
    }

    [TestMethod]
    public void APreferenceThatMatchesNoRaceStartsWithTheFirstMajorRace()
    {
        Assert.AreSame(ResourceManager.MajorRaces[0], DeveloperUniverse.PickPlayer("TEST_No Such Race"));
    }
}
