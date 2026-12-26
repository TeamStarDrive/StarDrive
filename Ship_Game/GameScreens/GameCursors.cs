using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using SDGraphics;
using Ship_Game.Data.Texture;
using Ship_Game.UI;
#pragma warning disable CA1060

namespace Ship_Game.GameScreens
{
    public class GameCursor
    {
        public Cursor OSCursor;
        public Texture2D SoftwareCursor;
        public Vector2 HotSpot;

        public void Dispose()
        {
            if (OSCursor != null)
            {
                GameCursors.DestroyIcon(OSCursor.Handle);
                OSCursor.Dispose();
                OSCursor = null;
            }
            SoftwareCursor?.Dispose();
            SoftwareCursor = null;
        }
    }

    public static class GameCursors
    {
        // fallback OS cursor
        public static GameCursor DefaultOSCursor;
        
        // The Standard game Cursors
        public static GameCursor Regular;
        public static GameCursor RegularNav; // WayPoints

        // Miniature cursor for Cinematic Universe View
        public static GameCursor Cinematic;

        // Aggressive Stance Cursor
        public static GameCursor Aggressive;
        public static GameCursor AggressiveNav;

        // StandGround Stance Cursor
        public static GameCursor StandGround;
        public static GameCursor StandGroundNav;

        // Full Speed Fleet Move Cursor
        public static GameCursor FullSpeed;
        public static GameCursor FullSpeedNav;

        static GameCursor CurrentCursor;
        static Cursor CurrentOSCursor;
        static Form TargetForm;

        static float LoadedScale = 1f;
        static float LoadedOSScale = 1f;
        static float OSScale => UIScale.ForScreens * MathF.Max(1f, GameBase.ScreenStretch);

        public static void Initialize(GameBase game, bool software)
        {
            LoadedScale = UIScale.ForScreens;
            LoadedOSScale = OSScale;
            GameCursor defaultCursor = LoadCursor(game, software:false, "Cursors/Regular.png");
            if (defaultCursor == null)
                throw new NullReferenceException("GameCursors.Initialize: Default OS Cursor cannot be null! [Cursors/Cursor.png]");
            DefaultOSCursor = defaultCursor;

            Regular    = LoadCursorOrDefault(game, software, "Cursors/Regular.png");
            RegularNav = LoadCursorOrDefault(game, software, "Cursors/RegularNav.png");
            Cinematic  = LoadCursorOrDefault(game, software, "Cursors/Cinematic.png", 0.5f, 0.5f);

            Aggressive    = LoadCursorOrDefault(game, software, "Cursors/Aggressive.png");
            AggressiveNav = LoadCursorOrDefault(game, software, "Cursors/AggressiveNav.png");

            StandGround    = LoadCursorOrDefault(game, software, "Cursors/StandGround.png");
            StandGroundNav = LoadCursorOrDefault(game, software, "Cursors/StandGroundNav.png");

            FullSpeed    = LoadCursorOrDefault(game, software, "Cursors/FullSpeed.png");
            FullSpeedNav = LoadCursorOrDefault(game, software, "Cursors/FullSpeedNav.png");

            TargetForm = game.Form;
            CurrentCursor = Regular;
            game.IsMouseVisible = !software;
        }

        public static void SetCurrentCursor(GameCursor cursor)
        {
            CurrentCursor = cursor;
        }

        public static void Draw(GameBase game, SpriteBatch batch, Vector2 cursorScreenPos, bool software)
        {
            if (DefaultOSCursor == null)
                return; // unit tests don't load cursors

            float scale = UIScale.ForScreens;
            if (LoadedScale != scale || LoadedOSScale != OSScale)
                Reload(game, software);

            // attempt to draw software cursor, if that fails, draw OS cursor instead
            if (software && CurrentCursor.SoftwareCursor?.IsDisposed == false)
            {
                game.IsMouseVisible = false;
                batch.SafeBegin();
                batch.Draw(CurrentCursor.SoftwareCursor, cursorScreenPos, null, Color.White, 0f,
                           CurrentCursor.HotSpot, LoadedScale / MathF.Min(1f, GameBase.ScreenStretch), SpriteEffects.None, 1f);
                batch.SafeEnd();
            }
            else
            {
                game.IsMouseVisible = true;
                var osCursor = CurrentCursor.OSCursor ?? DefaultOSCursor.OSCursor;
                if (CurrentOSCursor != osCursor)
                {
                    CurrentOSCursor = osCursor;
                    TargetForm.Cursor = osCursor;
                }
            }
        }

        static void Reload(GameBase game, bool software)
        {
            GameCursor[] old = { DefaultOSCursor, Regular, RegularNav, Cinematic, Aggressive, AggressiveNav, StandGround, StandGroundNav, FullSpeed, FullSpeedNav };
            Initialize(game, software);
            TargetForm.Cursor = CurrentOSCursor = DefaultOSCursor.OSCursor;
            foreach (GameCursor cursor in old)
                cursor?.Dispose();
        }

        static GameCursor LoadCursorOrDefault(GameBase game, bool software, string fileName, float hotSpotX=0f, float hotSpotY=0f)
            => LoadCursor(game, software, fileName, hotSpotX, hotSpotY) ?? DefaultOSCursor;

        static GameCursor LoadCursor(GameBase game, bool software, string fileName, float hotSpotX=0f, float hotSpotY=0f)
        {
            FileInfo file = ResourceManager.GetModOrVanillaFile(fileName);
            if (file == null)
            {
                Log.Error($"GameCursors.LoadCursor failed: {fileName} not found!");
                return null;
            }

            var wrappedCursor = new GameCursor();
            if (software)
            {
                try
                {
                    // Direct PNG load with premultiplyAlpha:true — software cursors are
                    // drawn via SpriteBatch.AlphaBlend (premul math), so the cursor PNG
                    // must be premul to avoid bright-and-transparent edges saturating to white.
                    Texture2D texture = ImageUtils.LoadPng(game.GraphicsDevice, file.FullName, premultiplyAlpha:true);
                    texture.Name = file.FullName;
                    wrappedCursor.SoftwareCursor = texture;
                    wrappedCursor.HotSpot = new Vector2(hotSpotX*texture.Width, hotSpotY*texture.Height);
                }
                catch (Exception e)
                {
                    Log.Warning($"GameCursors: {file.FullName} would not load: {e.Message}");
                    return null;
                }
            }
            else
            {
                Bitmap bitmap;
                try
                {
                    // useIcm: to use color correction for this Bitmap
                    bitmap = new Bitmap(file.FullName, useIcm: true);
                }
                catch
                {
                    try
                    {
                        bitmap = new Bitmap(file.FullName, useIcm: false);
                    }
                    catch (Exception e)
                    {
                        Log.Warning($"GameCursors: {file.FullName} would not load: {e.Message}");
                        return null; // uhhh, is the file corrupted?
                    }
                }
                if (LoadedOSScale > 1f)
                {
                    var scaled = new Bitmap((int)MathF.Round(bitmap.Width * LoadedOSScale), (int)MathF.Round(bitmap.Height * LoadedOSScale));
                    using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(scaled))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.DrawImage(bitmap, 0, 0, scaled.Width, scaled.Height);
                    }
                    bitmap.Dispose();
                    bitmap = scaled;
                }
                using (bitmap)
                {
                    int hotX = (int)(bitmap.Width * hotSpotX);
                    int hotY = (int)(bitmap.Height * hotSpotY);
                    wrappedCursor.OSCursor = CreateCursorNoResize(bitmap, hotX, hotY);
                    wrappedCursor.HotSpot = new Vector2(hotX, hotY);
                }
            }
            return wrappedCursor;
        }

        public struct IconInfo
        {
            public bool fIcon;
            public int xHotspot;
            public int yHotspot;
            public IntPtr hbmMask;
            public IntPtr hbmColor;
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool GetIconInfo(IntPtr hIcon, ref IconInfo pIconInfo);

        [DllImport("user32.dll")]
        static extern IntPtr CreateIconIndirect(ref IconInfo icon);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DestroyIcon(IntPtr icon);

        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool DeleteObject(IntPtr gdiObject);

        /// <summary>
        /// Create a cursor from a bitmap without resizing and with the specified hot spot
        /// </summary>
        public static Cursor CreateCursorNoResize(Bitmap bmp, int xHotSpot, int yHotSpot)
        {
            IntPtr icon = bmp.GetHicon();
            IconInfo tmp = new IconInfo();
            GetIconInfo(icon, ref tmp);
            DestroyIcon(icon);
            tmp.xHotspot = xHotSpot;
            tmp.yHotspot = yHotSpot;
            tmp.fIcon = false; // FALSE: cursor, TRUE: icon
            IntPtr cursor = CreateIconIndirect(ref tmp);
            DeleteObject(tmp.hbmMask);
            DeleteObject(tmp.hbmColor);
            return new Cursor(cursor);
        }
    }
}
