using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using SDGraphics;
using Vector2 = SDGraphics.Vector2;
using Rectangle = SDGraphics.Rectangle;
using Ship_Game.GameScreens.MainMenu;

namespace Ship_Game
{
    public sealed class ModEntry : UIElementContainer
    {
        public GamePlayGlobals Settings;
        public ModInformation Mod => Settings.Mod;
        public bool IsSupported { get; }
        public SubTexture PortraitTex;

        // Make sure this mode can be loaded regarding data format. If this is spinned up,
        // the mod will not be loaded and the modde will have to check the changes.
        public const int FormatVersion = 1; 

        public ModEntry(GamePlayGlobals settings)
        {
            Settings = settings;
            IsSupported = CheckSupport(Mod.SupportedBlackBoxVersions);
        }

        public SubTexture LoadPortrait(GameScreen screen)
        {
            if (PortraitTex == null || PortraitTex.Texture.IsDisposed)
                PortraitTex = screen.ContentManager.LoadModTexture(Mod.Path, Mod.IconPath);
            return PortraitTex;
        }

        public void LoadContent(GameScreen screen)
        {
            RemoveAll();
            Size = screen.Size;
            LoadPortrait(screen);
        }

        static readonly Color GrayedTitle = new(150, 150, 150);
        static readonly Color GrayedPortrait = new(90, 90, 90);
        string UnsupportedText;

        /// <summary>
        /// The newest release line named in a mod's SupportedBlackBoxVersions, as "Jupiter 1.60",
        /// or null if it names none
        /// </summary>
        public static string NewestSupportedLine(string supportedBbVers)
        {
            if (supportedBbVers.IsEmpty())
                return null;

            string newest = null;
            System.Version newestLine = null;
            foreach (string token in supportedBbVers.Split(','))
            {
                if (AutoUpdateChecker.TryParseLineToken(token.Trim(), out string name, out System.Version line)
                    && (newestLine == null || line > newestLine))
                {
                    newest = name;
                    newestLine = line;
                }
            }
            return newest;
        }

        /// <summary>This build's release line, as "Saturn 1.70"</summary>
        public static string InstalledLine
        {
            get
            {
                string[] parts = GlobalStats.Version.Split(' ', System.StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length > 1 && AutoUpdateChecker.TryParseLineToken(parts[1], out string name, out _))
                    return name;
                return AutoUpdateChecker.BuildMajorUpgradeDisplayLabel(parts.Length > 0 ? parts[0] : "", null);
            }
        }

        string GetUnsupportedText()
        {
            string madeFor = NewestSupportedLine(Mod.SupportedBlackBoxVersions);
            return madeFor != null
                ? string.Format(Localizer.Token(GameText.ModMadeForOtherLine), madeFor, InstalledLine)
                : string.Format(Localizer.Token(GameText.ModMadeForOtherVersion), InstalledLine);
        }

        public void DrawListElement(SpriteBatch batch, Rectangle clickRect)
        {
            var portrait = new Rectangle(clickRect.X + 6, clickRect.Y, 128, 128);
            var titlePos = new Vector2(portrait.X + 140, portrait.Y);
            bool supported = IsSupported;

            float titleWidth = Fonts.Arial20Bold.TextWidth(Mod.Name);
            batch.DrawString(Fonts.Arial20Bold, Mod.Name, titlePos, supported ? Color.Gold : GrayedTitle);
            batch.DrawString(Fonts.Arial12Bold, Mod.Path, new(titlePos.X + titleWidth + 8, titlePos.Y+4), Color.Gray);
            titlePos.Y += Fonts.Arial20Bold.LineSpacing + 2;
            if (!supported)
            {
                UnsupportedText ??= GetUnsupportedText();
                batch.DrawString(Fonts.Arial12Bold, UnsupportedText, titlePos, Color.Orange);
                titlePos.Y += Fonts.Arial12Bold.LineSpacing + 1;
            }

            string author = "Author: " + Mod.Author;
            batch.DrawString(Fonts.Arial12Bold, author, titlePos, supported ? Color.Gold : Color.Gray);
            titlePos.Y   += Fonts.Arial12Bold.LineSpacing + 1;
            string url = "URL: " + Settings.URL;
            batch.DrawString(Fonts.Arial12Bold, url, titlePos, supported ? Color.SteelBlue : Color.Gray);
            titlePos.Y += Fonts.Arial12Bold.LineSpacing + 1;

            string description = Mod.Description;
            if (Mod.Version.NotEmpty())
                description = description + "\n----\nVersion - " + Mod.Version;

            batch.DrawString(Fonts.Arial12Bold, Fonts.Arial12Bold.ParseText(description, 450f), titlePos, supported ? Color.White : Color.Gray);
            batch.Draw(PortraitTex, portrait, supported ? Color.White : GrayedPortrait);
            batch.DrawRectangle(portrait, supported ? Color.White : Color.Gray);
        }

        static public bool CheckSupport(string supportedBbVers)
        {
            if (supportedBbVers.IsEmpty())
                return false;

            foreach (string version in supportedBbVers.Split(',')) 
            {
                if (GlobalStats.Version.Contains(version))
                    return true;
            }

            return false;
        }

        public override bool HandleInput(InputState input)
        {
            return false;
        }
    }
}