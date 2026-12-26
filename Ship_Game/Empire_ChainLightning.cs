using System;

namespace Ship_Game;

// chain lightning jump budget, Globals MaxChainHitsPerSecond; pulses fire on the sim thread only
public sealed partial class Empire
{
    // not saved: a load starts with a full budget
    float ChainHitsSpent;
    double ChainHitsRefilledAt;

    public bool HasChainHit(double simSeconds)
    {
        int perSecond = GlobalStats.Defaults.MaxChainHitsPerSecond;
        if (perSecond <= 0)
            return true;
        if (simSeconds < ChainHitsRefilledAt) // the clock restarts on load
            ChainHitsRefilledAt = simSeconds;
        ChainHitsSpent = Math.Max(0f, ChainHitsSpent - perSecond * (float)(simSeconds - ChainHitsRefilledAt));
        ChainHitsRefilledAt = simSeconds;
        return ChainHitsSpent + 1f <= perSecond;
    }

    // call after HasChainHit allowed it
    public void UseChainHit() => ChainHitsSpent += 1f;
}
