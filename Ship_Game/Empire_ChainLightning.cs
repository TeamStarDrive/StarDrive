using System.Threading;

namespace Ship_Game;

// Chain lightning: the per-turn budget of chain jumps for this empire's weapons (Globals MaxChainHitsPerTurn)
public sealed partial class Empire
{
    // chain jumps this empire's weapons have struck since its turn began; not saved, a load starts a fresh turn
    int ChainHitsThisTurn;

    // Takes one chain jump from this turn's budget, false once it is used up. Thread-safe: beams update in parallel.
    public bool TryUseChainHit()
    {
        int cap = GlobalStats.Defaults.MaxChainHitsPerTurn;
        if (cap <= 0)
            return true; // no cap
        if (Volatile.Read(ref ChainHitsThisTurn) >= cap)
            return false;
        return Interlocked.Increment(ref ChainHitsThisTurn) <= cap;
    }

    // a new turn: the budget is full again
    public void ResetChainHits() => Volatile.Write(ref ChainHitsThisTurn, 0);
}
