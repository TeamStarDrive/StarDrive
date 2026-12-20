using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;

namespace UnitTests.UI;

/// <summary>
/// While the combat screen shows a planet's ground fight, unpaused, distant blasts sound now and then: three kinds,
/// near, muffled and far, each at random between its own least and most time since the last of its kind, never two
/// within 2 s of each other, and the first 2 s or more after the fight starts (3384).
/// </summary>
[TestClass]
public class BattleRumbleTests
{
    const double Step = 0.05;

    static Array<(double At, int Kind)> Run(BattleRumble rumble, double from, double to, bool fighting = true)
    {
        var played = new Array<(double At, int Kind)>();
        for (double t = from; t < to; t += Step)
        {
            string cue = rumble.Update(fighting, t);
            if (cue != null)
                played.Add((t, Array.IndexOf(BattleRumble.Cues, cue)));
        }
        return played;
    }

    [TestMethod]
    public void NoBlastSoundsWithoutAFight()
    {
        Assert.AreEqual(0, Run(new BattleRumble(new Random(1)), 0.0, 600.0, fighting: false).Count);
    }

    [TestMethod]
    public void EachKindSoundsAtRandomWithinItsOwnGapsAndNoTwoWithin2Seconds()
    {
        const double length = 1800.0;
        for (int seed = 1; seed <= 5; ++seed)
        {
            Array<(double At, int Kind)> played = Run(new BattleRumble(new Random(seed)), 100.0, 100.0 + length);
            Assert.IsTrue(played[0].At >= 100.0 + BattleRumble.FirstDelay, "the first blast comes 2 s or more after the fight starts");
            for (int i = 1; i < played.Count; ++i)
                Assert.IsTrue(played[i].At - played[i - 1].At >= BattleRumble.AnyGap - 1e-9, $"never two blasts within 2 s, at {played[i].At}");

            for (int kind = 0; kind < BattleRumble.Cues.Length; ++kind)
            {
                double least = BattleRumble.LeastGaps[kind], most = BattleRumble.MostGaps[kind];
                double last = double.NaN, shortest = double.MaxValue, longest = 0.0;
                int count = 0;
                for (int i = 0; i < played.Count; ++i)
                {
                    if (played[i].Kind != kind)
                        continue;
                    if (!double.IsNaN(last))
                    {
                        shortest = Math.Min(shortest, played[i].At - last);
                        longest = Math.Max(longest, played[i].At - last);
                    }
                    last = played[i].At;
                    ++count;
                }
                string name = BattleRumble.Cues[kind];
                Assert.IsTrue(count >= length / most - 1.0, $"{name} sounds all through the fight: {count} times");
                Assert.IsTrue(shortest >= least - 1e-9, $"{name} never sooner than {least} s after the last of its kind: {shortest}");
                Assert.IsTrue(longest <= most + 2.0 * BattleRumble.AnyGap + Step,
                              $"{name} never later than {most} s, but for waiting on the other kinds: {longest}");
                Assert.IsTrue(longest - shortest > (most - least) * 0.5, $"{name} at random between them: {shortest} to {longest}");
            }
        }
    }

    [TestMethod]
    public void TheBlastsStopWithTheFightAndStartOverWithTheNext()
    {
        var rumble = new BattleRumble(new Random(3));
        Assert.IsTrue(Run(rumble, 0.0, 60.0).Count > 0, "setup: a fight's blasts");
        Assert.AreEqual(0, Run(rumble, 60.0, 120.0, fighting: false).Count, "none once it is over");
        Array<(double At, int Kind)> next = Run(rumble, 120.0, 180.0);
        Assert.IsTrue(next.Count > 0, "the next fight has its own");
        Assert.IsTrue(next[0].At >= 120.0 + BattleRumble.FirstDelay, "the first 2 s or more after it starts");
    }
}
