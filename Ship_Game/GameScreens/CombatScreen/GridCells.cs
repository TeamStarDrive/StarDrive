using Color = Microsoft.Xna.Framework.Color;

namespace Ship_Game
{
    public sealed class GridCells
    {
        public const int Columns = 7;
        public const int Rows = 5;

        public readonly int Width;
        public readonly int Height;
        readonly short[] Spans;
        readonly sbyte[] RowOf;
        readonly int[] RowTop = new int[Rows];
        readonly int[] RowBottom = new int[Rows];

        GridCells(int width, int height)
        {
            Width = width;
            Height = height;
            Spans = new short[height * Columns * 2];
            RowOf = new sbyte[height];
        }

        public int RowAt(int y) => RowOf[y];
        public int Top(int row) => RowTop[row];
        public int Bottom(int row) => RowBottom[row];

        public void Span(int y, int column, out int start, out int end)
        {
            int at = (y * Columns + column) * 2;
            start = Spans[at];
            end = Spans[at + 1];
        }

        public static GridCells Find(Color[] pixels, int width, int height, byte lineAlpha)
        {
            var cells = new GridCells(width, height);
            int row = -1;
            bool onLine = true;
            for (int y = 0; y < height; ++y)
            {
                if (!cells.FindSpans(pixels, y, lineAlpha))
                {
                    cells.RowOf[y] = -1;
                    onLine = true;
                    continue;
                }

                if (onLine)
                {
                    if (++row == Rows)
                        return null;
                    cells.RowTop[row] = y;
                    onLine = false;
                }
                cells.RowOf[y] = (sbyte)row;
                cells.RowBottom[row] = y + 1;
            }
            return row == Rows - 1 ? cells : null;
        }

        bool FindSpans(Color[] pixels, int y, byte lineAlpha)
        {
            int first = y * Width;
            int at = y * Columns * 2;
            int lines = 0;
            int start = 0;
            bool inLine = false;
            for (int x = 0; x < Width; ++x)
            {
                bool line = pixels[first + x].A >= lineAlpha;
                if (line && !inLine)
                {
                    if (lines > Columns)
                        return false;
                    if (lines > 0)
                    {
                        Spans[at + (lines - 1) * 2] = (short)start;
                        Spans[at + (lines - 1) * 2 + 1] = (short)x;
                    }
                    ++lines;
                }
                else if (!line && inLine)
                {
                    start = x;
                }
                inLine = line;
            }
            return lines == Columns + 1;
        }
    }
}
