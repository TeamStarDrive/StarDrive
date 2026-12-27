using System;
using SDGraphics;
using SDUtils;
using Ship_Game.Data.Serialization;
using Ship_Game.Ships;
using Ship_Game.Universe.SolarBodies;

namespace Ship_Game
{
    [StarDataType]
    public sealed class GroundField
    {
        [StarData] public bool Fighting;
        [StarData] public bool LastActsFirst;
        [StarData] public int Steps;
        [StarData] public Array<GroundShotInFlight> ShotsInFlight;
        [StarData] public Array<GroundBeam> Beams;
        public bool MeetPending = true;
        public float MeetTimer;
        public volatile GroundFightRecord Record;
        public volatile FieldRuin[] Ruins = Array.Empty<FieldRuin>();
        [StarData] public volatile FieldApproach[] Approaches;
        public Vector2? EntrySpot;

        public void AddApproach(FieldApproach approach)
        {
            FieldApproach[] approaches = Approaches;
            int count = approaches?.Length ?? 0;
            var more = new FieldApproach[count + 1];
            if (approaches != null)
                Array.Copy(approaches, more, count);
            more[count] = approach;
            Approaches = more;
        }

        public void RemoveApproach(FieldApproach approach)
        {
            FieldApproach[] approaches = Approaches;
            int index = approaches == null ? -1 : Array.IndexOf(approaches, approach);
            if (index < 0)
                return;
            if (approaches.Length == 1)
            {
                Approaches = null;
                return;
            }
            var fewer = new FieldApproach[approaches.Length - 1];
            Array.Copy(approaches, fewer, index);
            Array.Copy(approaches, index + 1, fewer, index, approaches.Length - index - 1);
            Approaches = fewer;
        }

        public FieldApproach ApproachOf(Ship craft)
        {
            FieldApproach[] approaches = Approaches;
            if (approaches == null)
                return null;
            for (int i = 0; i < approaches.Length; ++i)
                if (approaches[i].Craft == craft)
                    return approaches[i];
            return null;
        }

        public const int RuinPictures = 3;
        readonly object RuinLock = new();
        int RuinsMade;

        public void LeaveRuin(Building b, bool rubble = true)
        {
            if (!Fighting || !b.IsAttackable || !(b.FieldX > 0f))
                return;
            lock (RuinLock)
            {
                FieldRuin[] ruins = Ruins;
                var more = new FieldRuin[ruins.Length + 1];
                Array.Copy(ruins, more, ruins.Length);
                more[ruins.Length] = new FieldRuin(++RuinsMade, b.FieldX, b.FieldY, RuinPicture(b.FieldX, b.FieldY), rubble);
                Ruins = more;
            }
        }

        public void LeaveWreck(FieldApproach crashed)
        {
            lock (RuinLock)
            {
                FieldRuin[] ruins = Ruins;
                var more = new FieldRuin[ruins.Length + 1];
                Array.Copy(ruins, more, ruins.Length);
                Vector2 spot = crashed.FallSpot;
                more[ruins.Length] = new FieldRuin(++RuinsMade, spot.X, spot.Y, 0, rubble: false, crashed.Loyalty, crashed.Shuttle, crashed.Style);
                Ruins = more;
            }
        }

        public void ClearRuins()
        {
            lock (RuinLock)
                Ruins = Array.Empty<FieldRuin>();
        }

        public static int RuinPicture(float x, float y) => (int)((uint)((int)(x * 7f) * 31 + (int)(y * 7f)) % RuinPictures);

        UnitGrid GridOrNull;
        public UnitGrid Grid => GridOrNull ??= new();

        public const int BuildingRows = 5;
        public const float BuildingRowGap = 24f;
        public const float BuildingColumnGap = 20f;
        public const float BuildingScatter = 4f;
        public const float BuildingBackX = GroundFight.FieldWidth - GroundFight.BuildingRadius;
        public const float TileSpotsShare = 0.75f;
        static readonly float[] RowOrder = { 2, 1, 3, 0, 4 };

        public static float RowY(int row) => GroundFight.FieldDepth / 2f + (RowOrder[row] - 2f) * BuildingRowGap;

        public static Vector2 TileSpot(PlanetGridSquare tile)
        {
            float x = GroundFight.StagingWidth + (tile.X + 0.5f) * GroundFight.BattleWidth * TileSpotsShare / SolarSystemBody.TileMaxX;
            float y = (tile.Y + 0.5f) * GroundFight.FieldDepth / SolarSystemBody.TileMaxY;
            return new Vector2(x, y);
        }

        public static float CrashRadius(float surfaceArea) => 5f + MathF.Sqrt(Math.Max(surfaceArea, 0f)) / 2f;

        public static Vector2 CrashSpot(PlanetGridSquare tile)
        {
            Building b = tile.Building;
            return GroundFight.StandsInFight(b) && b.FieldX > 0f ? new Vector2(b.FieldX, b.FieldY) : TileSpot(tile);
        }

        public static void CrashOnSquads(Planet planet, PlanetGridSquare tile, float surfaceArea)
        {
            if (planet.Troops.Field.Fighting)
                CrashAt(planet, CrashSpot(tile), CrashRadius(surfaceArea));
        }

        public static void CrashAt(Planet planet, Vector2 spot, float radius)
        {
            float reach = radius * radius;
            Troop[] troops = planet.Troops.TroopsSafeToRead(out int count);
            bool anyDead = false;
            for (int i = 0; i < count; ++i)
            {
                Troop troop = troops[i];
                if (troop is not { IsDead: false, Units: not null } || troop.IsAirborne)
                    continue;
                Array<TroopUnit> units = troop.Units;
                for (int u = 0; u < units.Count; ++u)
                {
                    TroopUnit unit = units[u];
                    if (!unit.Alive || GroundFight.InStaging(unit))
                        continue;
                    float dx = unit.X - spot.X, dy = unit.Y - spot.Y;
                    if (dx * dx + dy * dy <= reach)
                        troop.DamageUnit(unit, unit.HP);
                }
                anyDead |= troop.IsDead;
            }

            if (!anyDead)
                return;
            for (int i = count - 1; i >= 0; --i)
                if (troops[i] is { IsDead: true } dead)
                    planet.Troops.TryRemoveTroop(dead, quiet: true);
        }

        public static Building BlockBuilding(PlanetGridSquare tile, out bool armed)
        {
            armed = false;
            Building b = tile.Building;
            if (b == null)
                return null;
            if (GroundFight.StandsInFight(b))
            {
                armed = b.GroundSlots > 0;
                return b;
            }
            DynamicCrashSite crash = tile.CrashSite;
            if (crash is not { Active: true, OnCombatBuilding: true })
                return null;
            armed = crash.OnArmedBuilding;
            return b;
        }

        public static void Layout(Planet planet, Array<Building> buildings, Array<Vector2> spots)
        {
            buildings.Clear();
            spots.Clear();
            Array<PlanetGridSquare> tiles = planet.TilesList;
            for (int pass = 0; pass < 2; ++pass)
            {
                for (int i = 0; i < tiles.Count; ++i)
                {
                    PlanetGridSquare tile = tiles[i];
                    Building b = BlockBuilding(tile, out bool armed);
                    if (b == null || armed != (pass == 1))
                        continue;
                    spots.Add(Spot(planet, tile, buildings.Count));
                    buildings.Add(b);
                }
            }
        }

        static Vector2 Spot(Planet planet, PlanetGridSquare tile, int index)
        {
            uint hash = (uint)(planet.Id * 131 + tile.Y * 7 + tile.X + 1) * 2654435761u;
            float scatter = ((hash >> 8) / 16777216f * 2f - 1f) * BuildingScatter;
            float y = Math.Clamp(RowY(index % BuildingRows) + scatter, GroundFight.BuildingRadius,
                                 GroundFight.FieldDepth - GroundFight.BuildingRadius);
            return new Vector2(BuildingBackX - index / BuildingRows * BuildingColumnGap, y);
        }

        public static void PlaceBuildings(Planet planet)
        {
            var buildings = new Array<Building>();
            var spots = new Array<Vector2>();
            Layout(planet, buildings, spots);
            for (int i = 0; i < buildings.Count; ++i)
            {
                buildings[i].FieldX = spots[i].X;
                buildings[i].FieldY = spots[i].Y;
            }
        }

        public static void PlaceLateBuildings(Planet planet)
        {
            Array<PlanetGridSquare> tiles = planet.TilesList;
            for (int i = 0; i < tiles.Count; ++i)
            {
                Building b = BlockBuilding(tiles[i], out _);
                if (b != null && !(b.FieldX > 0f))
                    PlaceLate(planet, tiles[i], b);
            }
        }

        static void PlaceLate(Planet planet, PlanetGridSquare tile, Building late)
        {
            Vector2 spot = Spot(planet, tile, 0);
            for (int index = 0; index <= TroopManager.MaxSquadsASide; ++index)
            {
                spot = Spot(planet, tile, index);
                if (!SpotTaken(planet, spot.X, RowY(index % BuildingRows)))
                    break;
            }
            late.FieldX = spot.X;
            late.FieldY = spot.Y;
            planet.Troops.Field.MeetPending = true;
        }

        static bool SpotTaken(Planet planet, float x, float rowY)
        {
            Array<PlanetGridSquare> tiles = planet.TilesList;
            for (int i = 0; i < tiles.Count; ++i)
            {
                Building b = BlockBuilding(tiles[i], out _);
                if (b != null && b.FieldX > 0f && Math.Abs(b.FieldX - x) < 1f
                    && Math.Abs(b.FieldY - rowY) <= BuildingScatter + 0.01f)
                    return true;
            }
            return false;
        }

        public static float FrontOfBuildings(Planet planet)
        {
            float front = GroundFight.FieldWidth;
            Array<PlanetGridSquare> tiles = planet.TilesList;
            for (int i = 0; i < tiles.Count; ++i)
            {
                Building b = BlockBuilding(tiles[i], out _);
                if (b != null && b.FieldX > 0f)
                    front = Math.Min(front, b.FieldX - GroundFight.BuildingRadius);
            }
            return front;
        }
    }

    public readonly struct FieldRuin
    {
        public readonly int Id;
        public readonly float X;
        public readonly float Y;
        public readonly int Picture;
        public readonly bool Rubble;
        public readonly Empire WreckOf;
        public readonly bool Shuttle;
        public readonly string Style;

        public FieldRuin(int id, float x, float y, int picture, bool rubble, Empire wreckOf = null, bool shuttle = false,
                         string style = null)
        {
            Id = id;
            X = x;
            Y = y;
            Picture = picture;
            Rubble = rubble;
            WreckOf = wreckOf;
            Shuttle = shuttle;
            Style = style;
        }

        public bool Wreck => WreckOf != null;
    }

    public sealed class UnitGrid
    {
        public const float CellSize = 10f;
        public const int Columns = (int)(GroundFight.FieldWidth / CellSize) + 1;
        public const int Rows = (int)(GroundFight.FieldDepth / CellSize) + 1;
        readonly Array<TroopUnit>[] Cells = new Array<TroopUnit>[Columns * Rows];
        readonly ulong[] Loyalties = new ulong[Columns * Rows];
        readonly Array<Empire> Present = new();

        public void Rebuild(Array<Troop> troops)
        {
            for (int i = 0; i < Cells.Length; ++i)
            {
                Cells[i]?.Clear();
                Loyalties[i] = 0UL;
            }
            Present.Clear();

            for (int t = 0; t < troops.Count; ++t)
            {
                Troop troop = troops[t];
                if (troop?.Units == null)
                    continue;
                bool onField = false;
                for (int u = 0; u < troop.Units.Count; ++u)
                {
                    TroopUnit unit = troop.Units[u];
                    unit.Squad = troop;
                    if (unit.Alive && !GroundFight.InStaging(unit))
                    {
                        int cell = CellIndex(unit.X, unit.Y);
                        (Cells[cell] ??= new()).Add(unit);
                        Loyalties[cell] |= Bit(troop.Loyalty);
                        onField = true;
                    }
                }
                if (onField && troop.Loyalty != null)
                    Present.AddUnique(troop.Loyalty);
            }
        }

        public bool AnyAtWarWith(Empire empire)
        {
            for (int i = 0; i < Present.Count; ++i)
                if (GroundFight.AtWar(empire, Present[i]))
                    return true;
            return false;
        }

        static ulong Bit(Empire empire) => empire != null ? 1UL << (empire.Id & 63) : 0UL;

        public ulong AtWarWith(Empire empire)
        {
            ulong mask = 0UL;
            for (int i = 0; i < Present.Count; ++i)
                if (GroundFight.AtWar(empire, Present[i]))
                    mask |= Bit(Present[i]);
            return mask;
        }

        public bool Holds(int column, int row, ulong loyalties) => (Loyalties[column + row * Columns] & loyalties) != 0UL;

        public static int Column(float x) => Math.Clamp((int)(x / CellSize), 0, Columns - 1);
        public static int Row(float y) => Math.Clamp((int)(y / CellSize), 0, Rows - 1);
        static int CellIndex(float x, float y) => Column(x) + Row(y) * Columns;

        public Array<TroopUnit> At(int column, int row) => Cells[column + row * Columns];
    }
}
