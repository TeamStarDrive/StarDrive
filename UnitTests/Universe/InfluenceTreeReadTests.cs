using System;
using System.Diagnostics;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using Ship_Game;
using Ship_Game.Ships;
using Ship_Game.Universe;

namespace UnitTests.Universe;

[TestClass]
public class InfluenceTreeReadTests : StarDriveTest
{
    public InfluenceTreeReadTests()
    {
        CreateUniverseAndPlayerEmpire();
    }

    [TestMethod]
    public void ReadingWhileAProjectorIsRemovedAndAddedNeverThrows()
    {
        var tree = new InfluenceTree(4_000_000f, 1_000_000f);
        Ship[] projectors = { SpawnShip("Vulcan Scout", Player, Vector2.Zero), SpawnShip("Vulcan Scout", Player, Vector2.Zero),
                              SpawnShip("Vulcan Scout", Player, Vector2.Zero) };
        foreach (Ship projector in projectors)
            tree.Insert(Player, projector);
        var lone = SpawnShip("Vulcan Scout", Player, new Vector2(1_500_000f, 1_500_000f));
        tree.Insert(Player, lone);

        Vector2 beyondTheThree = new(Player.GetProjectorRadius() * 1.2f, 0f);
        Vector2 beyondTheLone = lone.Position + new Vector2(Player.GetProjectorRadius() * 1.2f, 0f);
        Assert.IsFalse(tree.IsInInfluenceOf(Player, beyondTheThree), "setup: a read there checks every projector of the cell");

        Exception failure = null;
        bool stop = false;
        var reader = new Thread(() =>
        {
            try
            {
                while (!Volatile.Read(ref stop))
                {
                    tree.GetInfluenceStatus(Player, beyondTheThree);
                    tree.IsInInfluenceOf(Player, beyondTheLone);
                }
            }
            catch (Exception e)
            {
                failure = e;
            }
        });
        reader.Start();
        var timer = Stopwatch.StartNew();
        while (timer.Elapsed.TotalSeconds < 1.0 && Volatile.Read(ref failure) == null)
        {
            tree.Remove(Player, projectors[0]);
            tree.Insert(Player, projectors[0]);
            tree.Remove(Player, lone);
            tree.Insert(Player, lone);
        }
        Volatile.Write(ref stop, true);
        reader.Join();
        Assert.IsNull(failure, $"a read during a removal threw: {failure}");
    }
}
