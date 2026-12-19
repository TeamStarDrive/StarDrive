using System;
using SDGraphics;
using SDUtils;
using Ship_Game.Data.Serialization;

namespace Ship_Game
{
    [StarDataType]
    public sealed class GroundField
    {
        [StarData] public bool Fighting;
        [StarData] public bool LastActsFirst;
        [StarData] public Array<GroundShotInFlight> ShotsInFlight;
        [StarData] public Array<GroundBeam> Beams;

        UnitGrid GridOrNull;
        public UnitGrid Grid => GridOrNull ??= new();

        public const int BuildingRows = 5;
        public const float BuildingRowGap = 24f;
        public const float BuildingColumnGap = 20f;
        public const float BuildingScatter = 4f;
        public const float BuildingBackX = GroundFight.FieldWidth - GroundFight.BuildingRadius;
        static readonly float[] RowOrder = { 2, 1, 3, 0, 4 };

        public static float RowY(int row) => GroundFight.FieldDepth / 2f + (RowOrder[row] - 2f) * BuildingRowGap;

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
                    Building b = tile.Building;
                    if (!GroundFight.StandsInFight(b) || (b.GroundSlots > 0) != (pass == 1))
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
                Building b = tiles[i].Building;
                if (GroundFight.StandsInFight(b) && !(b.FieldX > 0f))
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
        }

        static bool SpotTaken(Planet planet, float x, float rowY)
        {
            ReadOnlySpan<Building> buildings = planet.Buildings;
            for (int i = 0; i < buildings.Length; ++i)
            {
                Building b = buildings[i];
                if (GroundFight.StandsInFight(b) && b.FieldX > 0f && Math.Abs(b.FieldX - x) < 1f
                    && Math.Abs(b.FieldY - rowY) <= BuildingScatter + 0.01f)
                    return true;
            }
            return false;
        }

        public static float FrontOfBuildings(Planet planet)
        {
            float front = GroundFight.FieldWidth;
            ReadOnlySpan<Building> buildings = planet.Buildings;
            for (int i = 0; i < buildings.Length; ++i)
            {
                Building b = buildings[i];
                if (GroundFight.StandsInFight(b) && b.FieldX > 0f)
                    front = Math.Min(front, b.FieldX - GroundFight.BuildingRadius);
            }
            return front;
        }
    }

    public sealed class UnitGrid
    {
        public const float CellSize = 10f;
        public const int Columns = (int)(GroundFight.FieldWidth / CellSize) + 1;
        public const int Rows = (int)(GroundFight.FieldDepth / CellSize) + 1;
        readonly Array<TroopUnit>[] Cells = new Array<TroopUnit>[Columns * Rows];

        public void Rebuild(Array<Troop> troops)
        {
            for (int i = 0; i < Cells.Length; ++i)
                Cells[i]?.Clear();

            for (int t = 0; t < troops.Count; ++t)
            {
                Troop troop = troops[t];
                if (troop?.Units == null)
                    continue;
                for (int u = 0; u < troop.Units.Count; ++u)
                {
                    TroopUnit unit = troop.Units[u];
                    unit.Squad = troop;
                    if (unit.Alive && !GroundFight.InStaging(unit))
                        (Cells[CellIndex(unit.X, unit.Y)] ??= new()).Add(unit);
                }
            }
        }

        public static int Column(float x) => Math.Clamp((int)(x / CellSize), 0, Columns - 1);
        public static int Row(float y) => Math.Clamp((int)(y / CellSize), 0, Rows - 1);
        static int CellIndex(float x, float y) => Column(x) + Row(y) * Columns;

        public Array<TroopUnit> At(int column, int row) => Cells[column + row * Columns];
    }
}
