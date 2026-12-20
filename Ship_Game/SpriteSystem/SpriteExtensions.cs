using System;
using System.Diagnostics;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using SDGraphics;
using Ship_Game.Graphics;
using XnaVector2 = Microsoft.Xna.Framework.Vector2;
using XnaRect = Microsoft.Xna.Framework.Rectangle;
using XnaMatrix = Microsoft.Xna.Framework.Matrix;
#pragma warning disable CA1065

namespace Ship_Game
{
    // MonoGame removed XNA 3.1's SpriteBlendMode enum (replaced by BlendState).
    // Kept here so existing call sites (batch.SafeBegin(SpriteBlendMode.Additive)) compile;
    // SafeBegin maps each value to a MonoGame BlendState internally.
    public enum SpriteBlendMode
    {
        None,
        AlphaBlend,
        Additive,
        // XNA classic AlphaBlend formula (src*srcA + dst*(1-srcA)). Use for
        // non-premultiplied source textures where you want the gradient
        // preserved AND no over-brightness on overlap. MonoGame's default
        // AlphaBlend assumes premul source.
        NonPremultiplied,
    }

    public static class SpriteExtensions
    {
        // Phase 2: XNA 3.1's internal SpriteBatch.InternalDraw took a Vector4 destination
        // (X, Y, W, H) for sub-pixel-precise quad drawing. MonoGame doesn't expose that
        // method, but its public Draw(Texture2D, Vector2 position, ..., Vector2 scale, ...)
        // overload gives the same sub-pixel precision: position carries the float top-left
        // and scale converts source dimensions into the desired destination size.
        // The legacy `scaleDst` flag is unused by every call site in this codebase
        // (always false); the parameter is preserved only to minimize source churn.
        static void InternalDraw(SpriteBatch batch, Texture2D tex, in RectF dstRect, bool scaleDst, XnaRect? srcRect,
                                 Color color, float rotation, XnaVector2 origin, SpriteEffects effects, float depth)
        {
            // Trap: C# target-typed `new()` on Nullable<Rectangle> produces
            // HasValue=true wrapping a (0,0,0,0) Rectangle, NOT a HasValue=false
            // null. A zeroed srcRect makes MonoGame sample a 0×0 source region
            // (texture renders invisible) and the ??-fallback below returns 0
            // (divide-by-zero in the scale math). Normalize to null so callers
            // that meant "use whole texture" actually get it.
            if (srcRect is { Width: 0, Height: 0 })
                srcRect = null;

            XnaVector2 position = new(dstRect.X, dstRect.Y);
            int srcW = srcRect?.Width  ?? tex.Width;
            int srcH = srcRect?.Height ?? tex.Height;
            XnaVector2 scale = new(dstRect.W / srcW, dstRect.H / srcH);
            batch.Draw(tex, position, srcRect, color, rotation, origin, scale, effects, depth);
        }

        [Conditional("DEBUG")] static void CheckTextureDisposed(Texture2D texture)
        {
            if (texture.IsDisposed)
                throw new ObjectDisposedException($"Texture2D '{texture.Name}'");
        }
        [Conditional("DEBUG")] static void CheckSubTextureDisposed(SubTexture texture)
        {
            if (texture.Texture.IsDisposed)
                throw new ObjectDisposedException($"SubTexture '{texture.Name}' in Texture2D '{texture.Texture.Name}'");
        }

        public static void Draw(this SpriteBatch batch, SubTexture texture, float x, float y)
        {
            CheckSubTextureDisposed(texture);
            batch.Draw(texture.Texture, new Vector2(x, y), texture.Rect, Color.White);
        }

        public static void Draw(this SpriteBatch batch, SubTexture texture, in Rectangle destRect)
        {
            CheckSubTextureDisposed(texture);
            batch.Draw(texture.Texture, destRect, texture.Rect, Color.White);
        }

        public static void Draw(this SpriteBatch batch, SubTexture texture, 
                                Vector2 position, Color color)
        {
            CheckSubTextureDisposed(texture);
            batch.Draw(texture.Texture, position, texture.Rect, color);
        }

        public static void Draw(this SpriteBatch batch, SubTexture texture, 
                                Vector2d position, Color color)
        {
            CheckSubTextureDisposed(texture);
            Vector2 pos = position.ToVec2f();
            batch.Draw(texture.Texture, pos, texture.Rect, color);
        }
        
        ////// RectF overloads - precise sub-pixel drawing which gives less flickering //////

        public static void Draw(this SpriteBatch batch, SubTexture tex, in RectF destRect, Color color)
        {
            CheckSubTextureDisposed(tex);
            InternalDraw(batch, tex.Texture, destRect, false, tex.Rect, color, 0f, 
                         Vector2.Zero, SpriteEffects.None, 1f);
        }

        public static void Draw(this SpriteBatch batch, SubTexture tex, in RectF destRect, Color color,
                                float rotation, Vector2 origin)
        {
            CheckSubTextureDisposed(tex);
            InternalDraw(batch, tex.Texture, destRect, false, tex.Rect, color,
                         rotation, origin, SpriteEffects.None, 1f);
        }

        public static void Draw(this SpriteBatch batch, SubTexture tex, in RectF destRect, Color color,
                                float rotation, Vector2 origin, SpriteEffects effects, float layerDepth)
        {
            CheckSubTextureDisposed(tex);
            InternalDraw(batch, tex.Texture, destRect, false, tex.Rect, color,
                         rotation, origin, effects, layerDepth);
        }

        public static void Draw(this SpriteBatch batch, SubTexture tex, in RectF rect,
                                float rotation, float scale, float z)
        {
            CheckSubTextureDisposed(tex);
            RectF r = rect.ScaledBy(scale);
            InternalDraw(batch, tex.Texture, r, false, tex.Rect, Color.White,
                         rotation, tex.CenterF, SpriteEffects.None, z);
        }

        public static void Draw(this SpriteBatch batch, SubTexture texture,
                                Vector2 position, Vector2 size)
        {
            var r = new RectF(position, size);
            Draw(batch, texture, r, Color.White);
        }

        public static void Draw(this SpriteBatch batch, Texture2D texture,
                                in RectF r)
        {
            CheckTextureDisposed(texture);
            InternalDraw(batch, texture, r, false, null, Color.White,
                         0f, Vector2.Zero, SpriteEffects.None, 0f);
        }

        public static void Draw(this SpriteBatch batch, Texture2D texture,
                                in RectF r, Color color)
        {
            CheckTextureDisposed(texture);
            InternalDraw(batch, texture, r, false, null, color,
                         0f, Vector2.Zero, SpriteEffects.None, 0f);
        }

        public static void Draw(this SpriteBatch batch, Texture2D texture,
                                in RectF r, Color color, float angle)
        {
            CheckTextureDisposed(texture);
            InternalDraw(batch, texture, r, false, null, color,
                         angle, Vector2.Zero, SpriteEffects.None, 0f);
        }

        public static void Draw(this SpriteBatch batch, Texture2D texture,
                                Vector2 position, Vector2 size)
        {
            var r = new RectF(position, size);
            Draw(batch, texture, r);
        }

        public static void Draw(this SpriteBatch batch, Texture2D texture,
                                Vector2 position, Vector2 size, Color color, float angle)
        {
            var r = new RectF(position, size);
            Draw(batch, texture, r, color, angle);
        }

        public static void Draw(this SpriteBatch batch, SubTexture texture,
                                Vector2 position, Vector2 size, Color color)
        {
            CheckSubTextureDisposed(texture);
            var r = new RectF(position, size);
            InternalDraw(batch, texture.Texture, r, false, texture.Rect, color,
                         0f, Vector2.Zero, SpriteEffects.None, 0f);
        }

        ////// Integer Rectangle overloads - only useful for static UI pieces //////

        public static void Draw(this SpriteBatch batch, SubTexture texture, 
                                in Rectangle destRect, Color color)
        {
            CheckSubTextureDisposed(texture);
            batch.Draw(texture.Texture, destRect, texture.Rect, color);
        }

        public static void Draw(
            this SpriteBatch batch, SubTexture texture, in Rectangle destRect,
            Color color, float rotation, Vector2 origin, SpriteEffects effects, float layerDepth)
        {
            CheckSubTextureDisposed(texture);
            batch.Draw(texture.Texture, destRect, texture.Rect, color,
                       rotation, origin, effects, layerDepth);
        }

        public static void Draw(
            this SpriteBatch batch, SubTexture texture, Vector2 position, Color color,
            float rotation, Vector2 origin, float scale, SpriteEffects effects, float layerDepth)
        {
            CheckSubTextureDisposed(texture);
            batch.Draw(texture.Texture, position, texture.Rect, color, 
                       rotation, origin, scale, effects, layerDepth);
        }

        public static void Draw(this SpriteBatch batch, SubTexture texture, in Rectangle rect, 
                                float rotation)
        {
            CheckSubTextureDisposed(texture);
            batch.Draw(texture.Texture, rect, texture.Rect, Color.White, 
                       rotation, texture.CenterF, SpriteEffects.None, 1f);
        }

        public static void Draw(this SpriteBatch batch, SubTexture texture, in Rectangle rect, 
                                float rotation, float scale, float z)
        {
            CheckSubTextureDisposed(texture);
            Rectangle r = rect.ScaledBy(scale);
            batch.Draw(texture.Texture, r, texture.Rect, Color.White, 
                       rotation, texture.CenterF, SpriteEffects.None, z);
        }

        static Rectangle AdjustedToSubTexture(SubTexture texture, Rectangle srcRect)
        {
            Rectangle subRect = texture.Rect;
            return new Rectangle(
                subRect.X + srcRect.X,
                subRect.Y + srcRect.Y,
                srcRect.Width,
                srcRect.Height
            );
        }

        public static void Draw(this SpriteBatch batch, SubTexture texture, Rectangle destRect,
                                Rectangle srcRect, Color color)
        {
            CheckSubTextureDisposed(texture);
            Rectangle adjustedSrcRect = AdjustedToSubTexture(texture, srcRect);
            InternalDraw(batch, texture.Texture, new RectF(destRect), false, adjustedSrcRect, color, 0f,
                         Vector2.Zero, SpriteEffects.None, 1f);
        }

        public static void Draw(
            this SpriteBatch batch, SubTexture texture, Rectangle destRect, Rectangle srcRect,
            Color color, float rotation, Vector2 origin, SpriteEffects effects, float layerDepth)
        {
            CheckSubTextureDisposed(texture);
            Rectangle adjustedSrcRect = AdjustedToSubTexture(texture, srcRect);
            batch.Draw(texture.Texture, destRect, adjustedSrcRect,
                       color, rotation, origin, effects, layerDepth);
        }

        // every Font draw: picks the atlas for the UI Scale (Font.AtlasFor)
        static void DrawFontString(SpriteBatch batch, Font font, string text, Vector2 pos, Color color)
        {
            if (UI.UIScale.IsGap(font, text))
            {
                color = UI.UIScale.GapColor;
                Vector2 size = font.MeasureString(text);
                batch.DrawRectangle(new RectF(pos.X - 1, pos.Y - 1, size.X + 2, size.Y + 2), UI.UIScale.GapColor);
            }
            UI.UIScale.ReportText(font, text, pos);

            SpriteFont atlas = font.AtlasFor(UI.UIScale.Current, out float scale, out float offsetY);
            pos.Y += offsetY;
            if (scale == 1f)
                batch.DrawString(atlas, text, pos, color);
            else
                batch.DrawString(atlas, text, pos, color,
                                 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        public static void DrawString(this SpriteBatch batch, Font font,
                                      in LocalizedText text, Vector2 position, Color color)
        {
            DrawFontString(batch, font, text.Text, position, color);
        }

        public static void DrawString(this SpriteBatch batch, Font font,
                                      string text, float x, float y)
        {
            DrawFontString(batch, font, text, new Vector2(x, y), Color.White);
        }

        public static void DrawString(this SpriteBatch batch, Font font,
                                      string text, float x, float y, Color color)
        {
            DrawFontString(batch, font, text, new Vector2(x, y), color);
        }

        public static void DrawString(this SpriteBatch batch, Font font,
                                      string text, Vector2 pos, Color color,
                                      float rotation, Vector2 origin, float scale = 1f)
        {
            if (UI.UIScale.IsGap(font, text))
                color = UI.UIScale.GapColor;
            UI.UIScale.ReportText(font, text, pos - origin * scale, scale);
            // origin is in the font's measure: converted to atlas pixels, and moved up by offsetY
            SpriteFont atlas = font.AtlasFor(UI.UIScale.Current, out float drawScale, out float offsetY);
            origin.Y -= offsetY;
            batch.DrawString(atlas, text, pos, color,
                             rotation, origin / drawScale, scale * drawScale, SpriteEffects.None, 1f);
        }

        // Special Multi-Colored line draw
        // batch.DrawLine(Fonts.Arial12, X, Y, ("A: ", Color.White), ("100", Color.Red));
        public static void DrawLine(this SpriteBatch batch, Font font, float x, float y,
                                    params (string Text, Color Color)[] textSequence)
        {
            for (int i = 0; i < textSequence.Length; ++i)
            {
                DrawFontString(batch, font, textSequence[i].Text, new Vector2(x, y), textSequence[i].Color);
                x += font.TextWidth(textSequence[i].Text);
            }
        }

        public static float GetHeightFromWidthAspect(this Texture2D tex, float wantedWidth)
            => SubTexture.GetHeightFromWidthAspect(tex.Width, tex.Height, wantedWidth);

        public static float GetWidthFromHeightAspect(this Texture2D tex, float wantedHeight)
            => SubTexture.GetWidthFromHeightAspect(tex.Width, tex.Height, wantedHeight);

        // every SafeBegin: begins `batch` at the current UI Scale, after `transform` if any
        static bool SafeBeginUI(SpriteBatch batch, SpriteSortMode sortMode = SpriteSortMode.Deferred,
                                BlendState blend = null, RasterizerState rasterizer = null, XnaMatrix? transform = null)
        {
            XnaMatrix? uiScale = UI.UIScale.Transform;
            XnaMatrix? t = transform is XnaMatrix tr ? (uiScale is XnaMatrix s ? tr * s : tr) : uiScale;
            try
            {
                batch.Begin(sortMode, blend, samplerState: null, depthStencilState: null, rasterizer, transformMatrix: t);
                return true;
            }
            catch
            {
                if (batch.SafeEnd())
                {
                    batch.Begin(sortMode, blend, samplerState: null, depthStencilState: null, rasterizer, transformMatrix: t);
                    return true;
                }
                return false;
            }
        }

        public static bool SafeBegin(this SpriteBatch batch) => SafeBeginUI(batch);

        // MonoGame removed SpriteBlendMode and SaveStateMode; mapped to BlendState below.
        // The saveState parameter is preserved for source-compat but ignored — MonoGame's
        // SpriteBatch implicitly saves/restores GraphicsDevice render state per Begin/End.
        static BlendState ToBlendState(SpriteBlendMode mode) => mode switch
        {
            SpriteBlendMode.Additive         => BlendState.Additive,
            SpriteBlendMode.AlphaBlend       => BlendState.AlphaBlend,
            SpriteBlendMode.None             => BlendState.Opaque,
            SpriteBlendMode.NonPremultiplied => BlendState.NonPremultiplied,
            _                                => BlendState.AlphaBlend,
        };

        static SpriteSortMode ToSortMode(bool sortImmediate) => sortImmediate ? SpriteSortMode.Immediate : SpriteSortMode.Deferred;

        public static bool SafeBegin(this SpriteBatch batch, SpriteBlendMode blendMode)
            => SafeBeginUI(batch, blend: ToBlendState(blendMode));

        /// <param name="batch"></param>
        /// <param name="blendMode">Sprite blending mode</param>
        /// <param name="sortImmediate">Sorts the sprites immediately. The default is false ("Deferred")</param>
        /// <param name="saveState">Ignored under MonoGame; SpriteBatch handles state save/restore implicitly.</param>
        public static bool SafeBegin(this SpriteBatch batch, SpriteBlendMode blendMode, bool sortImmediate, bool saveState = false)
            => SafeBeginUI(batch, ToSortMode(sortImmediate), ToBlendState(blendMode));

        // Overload that lets the caller pin a custom RasterizerState (e.g. one with
        // ScissorTestEnable=true). Needed for scroll-list scissor clipping under
        // MonoGame: device.RasterizerState set externally before Begin is fine,
        // but the safest path is to bind it to the SpriteBatch directly so End
        // doesn't lose it after subsequent Begin calls.
        public static bool SafeBegin(this SpriteBatch batch, SpriteBlendMode blendMode, RasterizerState rasterizer)
            => SafeBeginUI(batch, blend: ToBlendState(blendMode), rasterizer: rasterizer);

        public static bool SafeBegin(this SpriteBatch batch, SpriteBlendMode blendMode, bool sortImmediate, bool saveState, in XnaMatrix transform)
            => SafeBeginUI(batch, ToSortMode(sortImmediate), ToBlendState(blendMode), transform: transform);

        public static bool SafeEnd(this SpriteBatch batch)
        {
            try
            {
                batch.End();
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
