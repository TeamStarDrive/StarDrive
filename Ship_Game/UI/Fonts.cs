using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using SDUtils;
using Ship_Game.Data;
using Ship_Game.Graphics;

namespace Ship_Game
{
    public static class Fonts
    {
        public static readonly Color CountColor        = new Color(79, 24, 44);
        public static readonly Color TitleColor        = new Color(59, 18, 6);
        public static readonly Color CaptionColor      = new Color(228, 168, 57);
        public static readonly Color HighlightColor    = new Color(223, 206, 148);
        public static readonly Color DisplayColor      = new Color(68, 32, 19);
        public static readonly Color DescriptionColor  = new Color(0, 0, 0);
        public static readonly Color RestrictionColor  = new Color(0, 0, 0);
        public static readonly Color ModifierColor     = new Color(0, 0, 0);
        public static readonly Color MenuSelectedColor = new Color(248, 218, 127);

        public static Font Arial10       { get; private set; }
        public static Font Arial11Bold   { get; private set; }
        public static Font Arial12       { get; private set; }
        public static Font Arial12Bold   { get; private set; }
        public static Font Arial14Bold   { get; private set; }
        public static Font Arial20Bold   { get; private set; }
        public static Font Arial8Bold    { get; private set; }
        public static Font Consolas18    { get; private set; }
        public static Font Laserian14    { get; private set; }
        public static Font Orbitron12    { get; private set; }
        public static Font Orbitron16    { get; private set; }
        public static Font Orbitron20    { get; private set; }
        public static Font Tahoma10      { get; private set; }
        public static Font Tahoma11      { get; private set; }
        public static Font TahomaBold9   { get; private set; }
        public static Font Verdana12     { get; private set; }
        public static Font Verdana12Bold { get; private set; }
        public static Font Verdana10     { get; private set; }
        public static Font Verdana14Bold { get; private set; }
        public static Font Visitor10     { get; private set; }

        static readonly Map<string, Font> FontsLookup = new Map<string, Font>();

        public static Font GetFont(string name)
        {
            return FontsLookup[name];
        }
        
        static GameContentManager Bakes;
        static float BakedScale = 1f;

        public static void UseScale(float scale)
        {
            if (scale == BakedScale || Bakes == null)
                return;
            BakedScale = scale;
            Bakes.Unload();
            foreach (Font font in FontsLookup.Values)
                font.UseOnly(scale);
        }

        static Font LoadFont(GameContentManager content, string name)
        {
            var font = new Font(content, name, name, bakes: Bakes);
            FontsLookup.Add(name, font);
            return font;
        }

        static Font LoadFont(GameContentManager content, string name, string fontName)
        {
            var font = new Font(content, name, fontName, bakes: Bakes);
            FontsLookup.Add(name, font);
            return font;
        }

        static Font LoadFont(GameContentManager content, string name, string fontName, float? monoSpaceSpacing)
        {
            var font = new Font(content, name, fontName, monoSpaceSpacing, Bakes);
            FontsLookup.Add(name, font);
            return font;
        }

        public static void LoadFonts(GameContentManager c, Language language)
        {
            bool slavic = language == Language.Russian || language == Language.Ukrainian;
            bool notEnglish = language != Language.English;
            GameLoadingScreen.SetStatus("LoadFonts");
            foreach (Font old in FontsLookup.Values)
                old.UseOnly(1f);
            FontsLookup.Clear();
            Bakes?.Unload();
            Bakes ??= new GameContentManager(c, "FontBakes");
            BakedScale = 1f;

            Arial20Bold = LoadFont(c, "Arial20Bold");
            Arial14Bold = LoadFont(c, "Arial14Bold");
            Arial12Bold = LoadFont(c, "Arial12Bold");

            // hack fix for french, Polish and Russian font error.
            Arial10     = LoadFont(c, "Arial10", "Arial10", slavic ? 1f : null);
            Arial11Bold = LoadFont(c, "Arial11Bold", notEnglish ? "Arial10" : "Arial11Bold", slavic ? 1f : null);
            Arial8Bold  = LoadFont(c, "Arial8Bold");
            Arial12     = LoadFont(c, "Arial12");
            Laserian14  = LoadFont(c, "Laserian14");
            Orbitron12  = LoadFont(c, "Orbitron12",  fontName: (slavic ? "Arial12Bold" : "Orbitron12"));
            Orbitron16  = LoadFont(c, "Orbitron16");
            Orbitron20  = LoadFont(c, "Orbitron20");
            Consolas18  = LoadFont(c, "consolas18");
            Tahoma10    = LoadFont(c, "Tahoma10");
            Tahoma11    = LoadFont(c, "Tahoma11",    fontName: (slavic ? "Tahoma10" : "Tahoma11"));
            TahomaBold9 = LoadFont(c, "TahomaBold9", fontName: (notEnglish ? "Tahoma10" : "TahomaBold9"));
            Visitor10   = LoadFont(c, "Visitor10",   fontName: (slavic ? "Arial10" : "Visitor10"), 1f);

            Verdana14Bold = LoadFont(c, "Verdana14Bold");
            Verdana12     = LoadFont(c, "Verdana12");
            Verdana12Bold = LoadFont(c, "Verdana12Bold");
            Verdana10     = LoadFont(c, "Verdana10");

            if (GlobalStats.EnableUIScale)
                UseScale(UI.UIScale.ForScreens);
        }
    }
}