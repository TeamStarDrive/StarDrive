using Microsoft.Xna.Framework.Graphics;
using Ship_Game.Data;
using Ship_Game.UI;
using System;
using System.IO;
using System.Text;
using Vector2 = SDGraphics.Vector2;
using SDUtils;
using System.Collections.Generic;
using XnaRectangle = Microsoft.Xna.Framework.Rectangle;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;

namespace Ship_Game.Graphics
{
    public class Font
    {
        public string Name { get; private set; }

        public readonly SpriteFont XnaFont;

        public readonly float DrawScale;

        public readonly float PixelScale;

        public readonly int LineSpacing;
        public readonly float SpaceWidth; // width of a single whitespace " " character in fractions of a pixel

        public readonly float CapCenter;

        readonly float AtlasOffsetY;
        public int NumCharacters => XnaFont.Characters.Count;

        readonly Font BaseFont;
        readonly Font[] ScaledFonts;
        readonly string FontPath;
        readonly GameContentManager Content;

        static int Step(float scale) => (int)MathF.Round(scale * 4f);
        static string BakeSuffix(int step) => step switch { 5 => "_1p25x", 6 => "_1p5x", _ => step % 4 == 0 ? $"_{step / 4}x" : null };

        public override string ToString() => $"{Name} LineHeight={LineSpacing} Scale={PixelScale}";

        public Font(GameContentManager content, string name, string fontPath, float? monoSpaceSpacing = null, GameContentManager bakes = null)
        {
            Name = name;
            XnaFont = LoadAtlas(content, fontPath, monoSpaceSpacing);
            BaseFont = this;
            DrawScale = 1f;
            PixelScale = 1f;

            LineSpacing = XnaFont.LineSpacing;
            SpaceWidth = XnaFont.MeasureString(" ").X;
            CapCenter = MeasureCapCenter(XnaFont);

            Content = bakes ?? content;
            FontPath = fontPath;
            ScaledFonts = new Font[Step(UIScale.Max) + 1];
            for (int step = 0; step <= Step(1f); ++step)
                ScaledFonts[step] = this;
        }

        Font AtStep(int step)
        {
            Font font = ScaledFonts[step];
            if (font == null || step > Step(1f) && font.XnaFont.Texture.IsDisposed)
                ScaledFonts[step] = font = LoadStep(step);
            return font;
        }

        internal void UseOnly(float scale)
        {
            for (int step = Step(1f) + 1; step < ScaledFonts.Length; ++step)
                ScaledFonts[step] = null;
            if (scale > 1f)
                Scaled(scale);
        }

        Font LoadStep(int step)
        {
            float scale = step / 4f;
            if (BakeSuffix(step) is string suffix && HiResAtlasExists(Content, FontPath, FontPath + suffix))
            {
                try
                {
                    return new Font(this, WithAdvancesOf(XnaFont, LoadAtlas(Content, FontPath + suffix, null), scale), scale, scale);
                }
                catch (Exception e)
                {
                    Log.Warning($"Font {FontPath + suffix} failed to load: {e.Message}");
                }
            }
            Font below = AtStep(step - 1);
            return new Font(this, below.XnaFont, below.PixelScale / below.DrawScale, scale);
        }

        static float MeasureCapCenter(SpriteFont atlas)
        {
            if (!atlas.GetGlyphs().TryGetValue('H', out SpriteFont.Glyph h) || h.BoundsInTexture.Height <= 0)
                return atlas.LineSpacing / 2f;
            return h.Cropping.Y + h.BoundsInTexture.Height / 2f;
        }

        Font(Font baseFont, SpriteFont atlas, float atlasScale, float pixelScale)
        {
            Name = baseFont.Name;
            XnaFont = atlas;
            BaseFont = baseFont;
            PixelScale = pixelScale;
            DrawScale = pixelScale / atlasScale;

            LineSpacing = (int)MathF.Round(baseFont.LineSpacing * pixelScale);
            SpaceWidth = XnaFont.MeasureString(" ").X * DrawScale;
            CapCenter = baseFont.CapCenter * pixelScale;
            AtlasOffsetY = MathF.Round(CapCenter - MeasureCapCenter(atlas) * DrawScale);
        }

        static SpriteFont LoadAtlas(GameContentManager content, string fontPath, float? monoSpaceSpacing)
        {
            var atlas = content.Load<SpriteFont>("Fonts/" + fontPath);
            atlas.DefaultCharacter = '?';
            return monoSpaceSpacing != null ? WithSpacing(atlas, monoSpaceSpacing.Value) : atlas;
        }

        static SpriteFont WithSpacing(SpriteFont atlas, float spacing)
        {
            Dictionary<char, SpriteFont.Glyph> glyphs = atlas.GetGlyphs();
            var bounds = new List<XnaRectangle>(glyphs.Count);
            var cropping = new List<XnaRectangle>(glyphs.Count);
            var chars = new List<char>(glyphs.Count);
            var kerning = new List<XnaVector3>(glyphs.Count);
            foreach ((char c, SpriteFont.Glyph g) in glyphs)
            {
                bounds.Add(g.BoundsInTexture);
                cropping.Add(g.Cropping);
                chars.Add(c);
                kerning.Add(new XnaVector3(g.LeftSideBearing, g.Width, g.RightSideBearing));
            }
            return new SpriteFont(atlas.Texture, bounds, cropping, chars, atlas.LineSpacing, spacing, kerning, atlas.DefaultCharacter);
        }

        static SpriteFont WithAdvancesOf(SpriteFont baseFont, SpriteFont atlas, float scale)
        {
            Dictionary<char, SpriteFont.Glyph> baseGlyphs = baseFont.GetGlyphs();
            Dictionary<char, SpriteFont.Glyph> glyphs = atlas.GetGlyphs();
            var bounds = new List<XnaRectangle>(glyphs.Count);
            var cropping = new List<XnaRectangle>(glyphs.Count);
            var chars = new List<char>(glyphs.Count);
            var kerning = new List<XnaVector3>(glyphs.Count);
            foreach ((char c, SpriteFont.Glyph g) in glyphs)
            {
                XnaRectangle crop = g.Cropping;
                var k = new XnaVector3(g.LeftSideBearing, g.Width, g.RightSideBearing);
                if (baseGlyphs.TryGetValue(c, out SpriteFont.Glyph b))
                {
                    float room = (b.LeftSideBearing + b.Width + b.RightSideBearing) * scale;
                    float inkLeft = g.LeftSideBearing + crop.X + (room - (g.LeftSideBearing + g.Width + g.RightSideBearing)) / 2f;
                    float left = b.LeftSideBearing * scale;
                    crop.X = (int)MathF.Round(inkLeft - left);
                    left = inkLeft - crop.X;
                    float right = b.RightSideBearing * scale;
                    k = new XnaVector3(left, room - left - right, right);
                }
                bounds.Add(g.BoundsInTexture);
                cropping.Add(crop);
                chars.Add(c);
                kerning.Add(k);
            }
            return new SpriteFont(atlas.Texture, bounds, cropping, chars, (int)MathF.Round(baseFont.LineSpacing * scale),
                                  baseFont.Spacing * scale, kerning, atlas.DefaultCharacter);
        }

        static bool HiResAtlasExists(GameContentManager content, string fontPath, string hiResPath)
        {
            string font = $"Fonts/{fontPath}.xnb";
            string hiRes = $"Fonts/{hiResPath}.xnb";
            if (GlobalStats.HasMod)
            {
                bool modFont = File.Exists(GlobalStats.ModPath + font);
                bool modHiRes = File.Exists(GlobalStats.ModPath + hiRes);
                if (modFont || modHiRes)
                    return modFont && modHiRes;
            }
            return File.Exists(Path.Combine(content.RootDirectory, hiRes));
        }

        public Font Scaled(float scale)
        {
            return BaseFont.AtStep(Math.Clamp(Step(scale), Step(1f), Step(UIScale.Max)));
        }

        public SpriteFont AtlasFor(float contextScale, out float drawScale, out float offsetY)
        {
            if (contextScale <= 1f)
            {
                drawScale = DrawScale;
                offsetY = AtlasOffsetY;
                return XnaFont;
            }
            Font final = Scaled(PixelScale * contextScale);
            drawScale = final.DrawScale / contextScale;
            offsetY = final.AtlasOffsetY / contextScale;
            return final.XnaFont;
        }

        public float TextTop(float centerY) => UIScale.Snap(centerY - CapCenter);

        public Vector2 MeasureString(string text)
        {
            try
            {
                return new Vector2(XnaFont.MeasureString(text)) * DrawScale;
            }
            catch
            {
                Log.Error($"Font {Name} MeasureString='{text}' failed");
                return new Vector2(SpaceWidth*text.Length, LineSpacing);
            }
        }

        public Vector2 MeasureString(StringBuilder text)
        {
            try
            {
                return new Vector2(XnaFont.MeasureString(text)) * DrawScale;
            }
            catch
            {
                Log.Error($"Font {Name} MeasureString='{text}' failed");
                return new Vector2(SpaceWidth*text.Length, LineSpacing);
            }
        }
        
        public Vector2 MeasureString(in LocalizedText text)
        {
            return MeasureString(text.Text);
        }

        public Vector2 MeasureLines(Array<string> lines)
        {
            var size = new Vector2();
            foreach (string line in lines)
            {
                size.X = Math.Max(size.X, MeasureString(line).X);
                size.Y += LineSpacing + 2;
            }
            return size;
        }

        public int TextWidth(string text)
        {
            return (int)MeasureString(text).X;
        }

        public int TextWidth(in LocalizedText text)
        {
            return (int)MeasureString(text.Text).X;
        }

        public string FitText(string text, float width)
        {
            if (string.IsNullOrEmpty(text) || TextWidth(text) <= width)
                return text;
            for (int n = text.Length - 1; n > 0; --n)
            {
                string cut = text.Substring(0, n) + "...";
                if (TextWidth(cut) <= width)
                    return cut;
            }
            return "...";
        }
        
        public int TextHeight(string text)
        {
            return (int)MeasureString(text).Y;
        }
        
        public int TextHeight(in LocalizedText text)
        {
            return (int)MeasureString(text.Text).Y;
        }

        public string ParseText(in LocalizedText text, float maxLineWidth)
        {
            return ParseText(text.Text, maxLineWidth);
        }

        static readonly char[] NewLineString = { '\n' };
        static readonly char[] TabString = { ' ', ' ', ' ', ' ' }; // 4 spaces

        static StringView NextTextToken(ref StringView view)
        {
            int start = view.Start;
            int current = start;
            int eos = start + view.Length;
            char[] chars = view.Chars;

            while (current < eos)
            {
                switch (chars[current]) // is delimiter?
                {
                    case ' ':
                        if (start == current)
                        {
                            view.Skip(1);
                            ++start;
                            break;
                        }
                        goto get_word;
                    case '\n':
                        if (start == current)
                        {
                            view.Skip(1);
                            return new(NewLineString);
                        }
                        goto get_word;
                    case '\t':
                        if (start == current)
                        {
                            view.Skip(1);
                            return new(TabString);
                        }
                        goto get_word;
                    case '\\':
                        // TODO: THIS IS LEGACY DEPRECATED "\\n" string support!
                        //       CAN BE REMOVED WHEN ALL LOC IS CONVERTED TO YAML
                        if ((current+1) < eos && 'n' == chars[current+1])
                        {
                            if (start != current)
                                goto get_word;
                            view.Skip(2);
                            return new(NewLineString);
                        }
                        break;
                }
                ++current;
            }

            get_word:
            int length = current - start;
            view.Skip(length);
            return new(chars, start, length);
        }

        static Array<StringView> TokenizeText(string text, out int approxLen)
        {
            var textView = new StringView(text.ToCharArray());
            var words = new Array<StringView>();
            int len = 0;
            while (textView.Length > 0)
            {
                StringView word = NextTextToken(ref textView);
                if (word.Length > 0)
                {
                    len += word.Length + 1;
                    words.Add(word);
                }
            }
            approxLen = len;
            return words;
        }

        public string ParseText(string text, float maxLineWidth)
        {
            Array<StringView> words = TokenizeText(text, out int approxLen);
            var result = new StringBuilder(approxLen);
            var tmp = new StringBuilder(32);

            float lineLength = 0f;
            for (int i = 0; i < words.Count; ++i)
            {
                StringView word = words[i];
                if (word.Length == 1 && word.Char0 == '\n')
                {
                    result.Append('\n');
                    lineLength = 0f;
                    continue;
                }

                tmp.Clear();
                tmp.Append(word.Chars, word.Start, word.Length);

                float wordLength = MeasureString(tmp).X;
                float newLength = lineLength + wordLength;

                // not the first char in line? Word is not WS and prev word is not WS?
                bool prependSpace = false;
                if (lineLength > 0f && (word.Char0 != ' ' && result[result.Length-1] != ' '))
                {
                    prependSpace = true;
                    newLength += SpaceWidth;
                }

                // wrap this word to next line, but only if this wasn't the first word
                if (lineLength > 0f && newLength > maxLineWidth)
                {
                    result.Append('\n');
                    lineLength = wordLength;
                    result.Append(word.Chars, word.Start, word.Length);
                }
                else // append text, and prepend space if needed
                {
                    if (prependSpace)
                        result.Append(' ');
                    lineLength = newLength;
                    result.Append(word.Chars, word.Start, word.Length);
                }
            }
            return result.ToString();
        }

        public string[] ParseTextToLines(string text, float maxLineWidth)
        {
            string parsed = ParseText(text, maxLineWidth);
            string[] lines = parsed.Split('\n');
            return lines;
        }
    }
}
