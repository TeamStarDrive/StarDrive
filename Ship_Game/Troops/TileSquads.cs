using System;
using SDUtils;
using Ship_Game.Utils;

namespace Ship_Game
{
    public sealed class TileSquads
    {
        readonly Planet P;
        Troop[] First = Empty<Troop>.Array;
        Troop[] Second = Empty<Troop>.Array;
        readonly Array<Troop> Waiting = new();
        readonly Func<int, bool> FirstFree;
        readonly Func<int, bool> SecondFree;
        static readonly ThreadSafeRandom Random = new();

        public TileSquads(Planet p)
        {
            P = p;
            FirstFree = i => First[i] == null && Open(i);
            SecondFree = i => Second[i] == null && Open(i);
        }

        public bool Shown { get; private set; }

        public void Update()
        {
            Array<PlanetGridSquare> tiles = P.TilesList;
            if (First.Length != tiles.Count)
            {
                First = new Troop[tiles.Count];
                Second = new Troop[tiles.Count];
            }
            Array.Clear(First, 0, First.Length);
            Array.Clear(Second, 0, Second.Length);
            Shown = !P.Troops.Field.Fighting;

            Waiting.Clear();
            Troop[] troops = P.Troops.TroopsSafeToRead(out int count);
            for (int i = 0; i < count; ++i)
            {
                Troop troop = troops[i];
                if (troop != null && !troop.IsDead && !Keep(troop))
                    Waiting.AddUniqueRef(troop);
            }
            for (int i = 0; i < Waiting.Count; ++i)
                if (GroundFight.OnOwnersSide(Waiting[i], P))
                    Place(Waiting[i]);
            for (int i = 0; i < Waiting.Count; ++i)
                if (!GroundFight.OnOwnersSide(Waiting[i], P))
                    Place(Waiting[i]);
            Waiting.Clear();
        }

        public int On(int tile, out Troop a, out Troop b)
        {
            a = b = null;
            if (!Shown || tile >= First.Length)
                return 0;
            a = First[tile];
            b = Second[tile];
            if (a == null)
            {
                a = b;
                b = null;
            }
            return a == null ? 0 : b == null ? 1 : 2;
        }

        internal PlanetGridSquare TileOf(Troop troop)
        {
            for (int i = 0; i < First.Length; ++i)
                if (Holds(i, troop))
                    return P.TilesList[i];
            return null;
        }

        int IndexOf(PlanetGridSquare tile)
        {
            if (tile == null)
                return -1;
            Array<PlanetGridSquare> tiles = P.TilesList;
            for (int i = 0; i < tiles.Count && i < First.Length; ++i)
                if (tiles[i] == tile)
                    return i;
            return -1;
        }

        bool Open(int i) => !GroundFight.StandsInFight(P.TilesList[i].Building);

        bool Holds(int i, Troop troop) => i >= 0 && (First[i] == troop || Second[i] == troop);

        bool Keep(Troop troop)
        {
            int i = IndexOf(troop.ShownTile);
            if (i < 0)
                return false;
            if (Holds(i, troop))
                return true;
            bool second = !GroundFight.OnOwnersSide(troop, P);
            if (second != troop.ShownSecond || !(second ? SecondFree : FirstFree)(i))
                return false;
            (second ? Second : First)[i] = troop;
            return true;
        }

        void Place(Troop troop)
        {
            int own = IndexOf(troop.ShownTile);
            bool second = !GroundFight.OnOwnersSide(troop, P);
            Func<int, bool> free = second ? SecondFree : FirstFree;
            int i = own >= 0 && free(own) ? own : PickFree(free);
            if (i >= 0)
                Put(troop, i, second);
            else
                troop.ShownTile = null;
        }

        int PickFree(Func<int, bool> free)
        {
            int count = 0;
            for (int i = 0; i < First.Length; ++i)
                if (free(i))
                    ++count;
            if (count == 0)
                return -1;
            int pick = Random.InRange(count);
            for (int i = 0; i < First.Length; ++i)
                if (free(i) && pick-- == 0)
                    return i;
            return -1;
        }

        void Put(Troop troop, int i, bool second)
        {
            (second ? Second : First)[i] = troop;
            troop.ShownTile = P.TilesList[i];
            troop.ShownSecond = second;
        }
    }
}
