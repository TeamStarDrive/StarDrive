using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Xna.Framework.Content.Pipeline;
using Microsoft.Xna.Framework.Content.Pipeline.Graphics;
using XnaColor = Microsoft.Xna.Framework.Color;
using XnaRectangle = Microsoft.Xna.Framework.Rectangle;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;

namespace XnaStyleFontProcessor;

[ContentProcessor(DisplayName = "XNA-style Sprite Font")]
public class XnaStyleFontProcessor : ContentProcessor<FontDescription, SpriteFontContent>
{
    // pixels each letter's strokes are widened by to the right, up to 1: a copy of the letter one pixel over, that much as bright
    public float Widen { get; set; }

    // each lowercase letter is drawn as its capital, when the font's characters include that capital
    public bool AllCaps { get; set; }

    // GDI+'s grid fitting, which applies the typeface's hinting; without it each letter is drawn unhinted
    public bool GridFit { get; set; } = true;

    public override SpriteFontContent Process(FontDescription input, ContentProcessorContext context)
    {
        using var privateFonts = new PrivateFontCollection();
        FontFamily family = FindFamily(input, privateFonts, out string fontFile);
        FontStyle style = input.Style switch
        {
            FontDescriptionStyle.Bold => FontStyle.Bold,
            FontDescriptionStyle.Italic => FontStyle.Italic,
            _ => FontStyle.Regular,
        };
        if (!family.IsStyleAvailable(style))
            throw new InvalidContentException($"{family.Name} has no {style} style", input.Identity);

        using var font = new Font(family, input.Size, style, GraphicsUnit.Pixel);
        using var format = (StringFormat)StringFormat.GenericTypographic.Clone();
        format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoFontFallback;

        var chars = new SortedSet<char>(input.Characters);
        if (input.DefaultCharacter is char def)
            chars.Add(def);

        using var fallbackFormat = (StringFormat)StringFormat.GenericTypographic.Clone();
        fallbackFormat.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
        var missing = new HashSet<char>(MissingCharacters(font, fontFile, chars));
        if (input.DefaultCharacter is char d && missing.Contains(d))
            throw new InvalidContentException($"{font.Name} has no default character '{d}'", input.Identity);
        if (missing.Count > 0)
            context.Logger.LogMessage("{0} has no glyph for {1} characters, drawn by GDI+'s fallback font", font.Name, missing.Count);

        Func<char, char> drawnAs = c =>
        {
            char upper = char.ToUpperInvariant(c);
            return AllCaps && upper != c && chars.Contains(upper) ? upper : c;
        };
        List<Glyph> glyphs = DrawGlyphs(font, c => missing.Contains(c) ? fallbackFormat : format, chars, Widen, drawnAs, GridFit);
        float lineHeight = family.GetLineSpacing(style) * font.Size / family.GetEmHeight(style);

        var output = new SpriteFontContent(input)
        {
            VerticalLineSpacing = (int)Math.Round(lineHeight),
            HorizontalSpacing = input.Spacing,
            DefaultCharacter = input.DefaultCharacter,
        };
        output.Texture = Pack(glyphs, output);
        return output;
    }

    static FontFamily FindFamily(FontDescription input, PrivateFontCollection privateFonts, out string fontFile)
    {
        string name = input.FontName;
        fontFile = null;
        string ext = Path.GetExtension(name).ToLowerInvariant();
        if (ext is ".ttf" or ".otf" or ".ttc")
        {
            string file = Path.IsPathRooted(name) ? name
                : Path.Combine(Path.GetDirectoryName(input.Identity.SourceFilename) ?? "", name);
            if (!File.Exists(file))
                throw new InvalidContentException($"Font file not found: {file}", input.Identity);
            privateFonts.AddFontFile(file);
            fontFile = file;
            if (privateFonts.Families.Length == 0)
                throw new InvalidContentException($"GDI+ could not load {file}", input.Identity);
            return privateFonts.Families[0];
        }
        try
        {
            return new FontFamily(name);
        }
        catch (ArgumentException e)
        {
            throw new InvalidContentException($"Font '{name}' is not installed", input.Identity, e);
        }
    }

    sealed class Glyph
    {
        public char Character;
        public int Width, Height;
        public byte[] Alpha;
        public int OffsetX, OffsetY;
        public float Advance;
        public XnaRectangle Place;
    }

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern int AddFontResourceEx(string file, uint flags, IntPtr reserved);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern bool RemoveFontResourceEx(string file, uint flags, IntPtr reserved);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern uint GetGlyphIndicesW(IntPtr hdc, string text, int count, ushort[] indices, uint flags);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    const uint FR_PRIVATE = 0x10, GGI_MARK_NONEXISTING_GLYPHS = 1;

    static List<char> MissingCharacters(Font font, string fontFile, SortedSet<char> chars)
    {
        if (fontFile != null && AddFontResourceEx(fontFile, FR_PRIVATE, IntPtr.Zero) == 0)
            throw new InvalidContentException($"GDI could not load {fontFile}");
        var missing = new List<char>();
        using var bmp = new Bitmap(1, 1);
        using var g = Graphics.FromImage(bmp);
        IntPtr hdc = g.GetHdc();
        IntPtr hfont = font.ToHfont();
        IntPtr old = SelectObject(hdc, hfont);
        try
        {
            var text = new string(new List<char>(chars).ToArray());
            var indices = new ushort[text.Length];
            if (GetGlyphIndicesW(hdc, text, text.Length, indices, GGI_MARK_NONEXISTING_GLYPHS) == 0xFFFFFFFF)
                throw new InvalidContentException($"GDI could not read the glyphs of {font.Name}");
            for (int i = 0; i < text.Length; i++)
                if (indices[i] == 0xFFFF)
                    missing.Add(text[i]);
        }
        finally
        {
            SelectObject(hdc, old);
            DeleteObject(hfont);
            g.ReleaseHdc(hdc);
            if (fontFile != null)
                RemoveFontResourceEx(fontFile, FR_PRIVATE, IntPtr.Zero);
        }
        return missing;
    }

    static List<Glyph> DrawGlyphs(Font font, Func<char, StringFormat> formatOf, SortedSet<char> chars, float widen,
                                  Func<char, char> drawnAs, bool gridFit)
    {
        int pad = (int)Math.Ceiling(font.Size / 2) + 2;
        int cellW = (int)Math.Ceiling(font.Size * 3) + pad * 2;
        int cellH = (int)Math.Ceiling(font.Size * 2) + pad * 2;
        var glyphs = new List<Glyph>();
        using var cell = new Bitmap(cellW, cellH, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(cell);
        g.TextRenderingHint = gridFit ? TextRenderingHint.AntiAliasGridFit : TextRenderingHint.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.None;

        foreach (char c in chars)
        {
            char drawn = drawnAs(c);
            string text = drawn.ToString();
            StringFormat format = formatOf(drawn);
            g.Clear(Color.Black);
            g.DrawString(text, font, Brushes.White, pad, pad, format);
            if (widen > 0f)
            {
                using var faint = new SolidBrush(Color.FromArgb((int)Math.Round(255 * Math.Min(widen, 1f)), Color.White));
                g.DrawString(text, font, faint, pad + 1, pad, format);
            }
            byte[] grey = Grey(cell);
            float advance = g.MeasureString(text, font, PointF.Empty, format).Width;

            int x0 = cellW, y0 = cellH, x1 = -1, y1 = -1;
            for (int y = 0; y < cellH; y++)
                for (int x = 0; x < cellW; x++)
                    if (grey[y * cellW + x] != 0)
                    {
                        x0 = Math.Min(x0, x); y0 = Math.Min(y0, y);
                        x1 = Math.Max(x1, x); y1 = Math.Max(y1, y);
                    }
            if (x1 < 0)
            {
                x0 = x1 = pad; y0 = y1 = pad;
            }
            else if (x0 == 0 || y0 == 0 || x1 == cellW - 1 || y1 == cellH - 1)
            {
                throw new InvalidContentException($"{font.Name} '{c}' is bigger than its {cellW}x{cellH} cell");
            }
            var glyph = new Glyph
            {
                Character = c, Width = x1 - x0 + 1, Height = y1 - y0 + 1,
                OffsetX = x0 - pad, OffsetY = y0 - pad, Advance = advance,
            };
            glyph.Alpha = new byte[glyph.Width * glyph.Height];
            for (int y = 0; y < glyph.Height; y++)
                Array.Copy(grey, (y0 + y) * cellW + x0, glyph.Alpha, y * glyph.Width, glyph.Width);
            glyphs.Add(glyph);
        }
        return glyphs;
    }

    static byte[] Grey(Bitmap bmp)
    {
        var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
        BitmapData data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var bgra = new byte[data.Stride * bmp.Height];
            Marshal.Copy(data.Scan0, bgra, 0, bgra.Length);
            var grey = new byte[bmp.Width * bmp.Height];
            for (int y = 0; y < bmp.Height; y++)
                for (int x = 0; x < bmp.Width; x++)
                    grey[y * bmp.Width + x] = bgra[y * data.Stride + x * 4 + 2];
            return grey;
        }
        finally
        {
            bmp.UnlockBits(data);
        }
    }

    static Texture2DContent Pack(List<Glyph> glyphs, SpriteFontContent output)
    {
        long area = 0;
        foreach (Glyph g in glyphs)
            area += (g.Width + 1) * (long)(g.Height + 1);
        int width = 64;
        while ((long)width * width < area * 1.3)
            width *= 2;

        glyphs.Sort((a, b) => b.Height != a.Height ? b.Height.CompareTo(a.Height) : a.Character.CompareTo(b.Character));
        int x = 1, y = 1, rowH = 0;
        foreach (Glyph g in glyphs)
        {
            if (x + g.Width + 1 > width)
            {
                x = 1; y += rowH + 1; rowH = 0;
            }
            g.Place = new XnaRectangle(x, y, g.Width, g.Height);
            x += g.Width + 1;
            rowH = Math.Max(rowH, g.Height);
        }
        int height = 64;
        while (height < y + rowH + 1)
            height *= 2;

        var bitmap = new PixelBitmapContent<XnaColor>(width, height);
        foreach (Glyph g in glyphs)
            for (int gy = 0; gy < g.Height; gy++)
                for (int gx = 0; gx < g.Width; gx++)
                {
                    byte a = g.Alpha[gy * g.Width + gx];
                    if (a != 0)
                        bitmap.SetPixel(g.Place.X + gx, g.Place.Y + gy, new XnaColor(a, a, a, a));
                }

        glyphs.Sort((a, b) => a.Character.CompareTo(b.Character));
        foreach (Glyph g in glyphs)
        {
            output.CharacterMap.Add(g.Character);
            output.Glyphs.Add(g.Place);
            output.Cropping.Add(new XnaRectangle(g.OffsetX, g.OffsetY, g.Width, g.Height));
            output.Kerning.Add(new XnaVector3(0, g.Advance, 0));
        }
        var texture = new Texture2DContent();
        texture.Faces[0].Add(bitmap);
        return texture;
    }
}
