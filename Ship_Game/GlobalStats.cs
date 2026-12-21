using System;
using System.Configuration;
using System.Globalization;
using System.IO;
using System.Reflection;
using SDGraphics;
using SDUtils;
using Ship_Game.Ships;
using SynapseGaming.LightingSystem.Core;

namespace Ship_Game;

public enum Language
{
    English,
    Russian,
    Spanish,
    Ukrainian,
    German,
    Portuguese, // Brazilian Portuguese (PTB column in GameText.yaml)
    Polish,     // POL column in GameText.yaml
}

public enum WindowMode
{
    Fullscreen,
    Windowed,
    Borderless
}

/// <summary>
/// This contains immutable global settings and also contains
/// global options which can be changed from game OptionsScreen
///
/// It should NOT contain any Universe related configurable parameters,
/// @see UniverseParams for Universe persistent state
/// </summary>
public static class GlobalStats
{
    // Configuration file version
    // If this is different from the baseline exe configuration
    // Then a refresh of the config file will be required
    public static int ConfigVersion;

    // 1.Major.Patch commit
    public static string Version = ""; // "1.30.13000 develop/f83ab4a"
    public static string ExtendedVersion = ""; // "Jupiter : 1.60.12345 develop/f83ab4a"
    public static string ExtendedVersionNoHash = ""; // "Jupiter : 1.60.12345"
        
    // Global GamePlay options for BB+ and for Mods which are loaded from Globals.yaml
    public static GamePlayGlobals Defaults;
    public static GamePlayGlobals VanillaDefaults;

    // Active Mod information
    public static ModEntry ActiveMod;
    public static bool HasMod => ActiveMod != null;
    public static string ModFile => ModPath.NotEmpty() ? $"{ModPath}Globals.yaml" : ""; // "Mods/Combined Arms/Globals.yaml"
    public static string ModOrVanillaName => HasMod ? ModName : "Vanilla";
    public static string ModVersion => ActiveMod?.Mod.Version ?? "";

    /// <returns>TRUE if `modName` is compatible with the current ModName</returns>
    public static bool IsValidForCurrentMod(string modName) => modName.IsEmpty() || modName == ModName;

    /// <returns>TRUE if `modName` is compatible with the current Mod setting for UseVanillaShips</returns>
    public static bool IsShipValidForCurrentMod(string modName)
    {
        if (HasMod && !Defaults.Mod.UseVanillaShips) // this mod declares that it's incompatible with vanilla ships
            return modName == ModName; // strict equality is then required

        // this mod declares that it's COMPATIBLE with vanilla ships, so it will be able to load both of them
        return IsValidForCurrentMod(modName);
    }

    // "Combined Arms" or "" if there's no active mod, this name can have special characters
    // WARNING: this is no longer guaranteed to be same as ModPath !! Use this sparingly
    public static string ModName = "";

    // "Mods/Combined Arms/" or "Mods/ExampleMod/", this needs to be a sanitized path
    public static string ModPath = "";


    /// <summary>
    /// only enabled for SDUnitTests, to disable certain features
    /// and some resource loading which is not needed for tests
    /// </summary>
    public static bool IsUnitTest;

    // TODO: get rid of this global state variable
    public static bool TakingInput = false;
        
    // statistics for # of times player has launched the game
    public static int TimesPlayed;


    ////////////////////////////////////////////////////////////////
    //////// PERF Settings which help to increase performance
        
    // PERF global option to limit dynamic lights in scenes, thus increasing performance
    public static int MaxDynamicLightSources = 100;

    // PERF global option to Disable asteroids for increased performance
    public static bool DisableAsteroids;

    // Set TRUE by the Media Foundation probe at startup if VideoPlayer can't be
    // constructed (e.g. Win10/11 N/KN editions without the codec stack). When
    // true, ScreenMediaPlayer construction is skipped and GameLoadingScreen
    // jumps straight to MainMenu without splash/loading videos.
    public static bool VideoDisabled;

    // PERF this is a graphics performance toggle, disabling engine trails makes everything much faster
    public static bool EnableEngineTrails = true;

    // When TRUE, GravityWellRouter pre-computes a detour chain around hostile/unknown
    // planetary gravity wells at move-order time, so ships skirt them instead of
    // dropping out of warp. Toggle from main Options screen.
    public static bool RouteAroundGravityWells = true;
        
    // PERF
    // global option for controlling physics simulation interval, bigger is slower but more precise
    public static int SimulationFramesPerSecond = 60;


    ////////////////////////////////////////////////////////////////
    //////// USER_EXPERIENCE Settings that modify user experience
    //////// via inputs or visuals, not related to graphics or perf
        
    // USER_EXPERIENCE
    // automatic error reporting via Sentry.io
    public static bool AutoErrorReport = true;
        
    // USER_EXPERIENCE
    // global option, if enabled, scrolling will always zoom into selected objects
    // Otherwise you can use Shift+Scroll to zoom to selected objects
    public static bool ZoomTracking;
        
    // USER_EXPERIENCE
    // global option how fast the camera pans across the universe when using WASD keys
    public static float CameraPanSpeed = 2;

    // USER_EXPERIENCE
    // global option for keyboard hotkey based arc movement
    public static bool AltArcControl; // "Keyboard Fire Arc Locking"
        
    // USER_EXPERIENCE
    // global option for notifying when planet construction queue is empty
    public static bool NotifyEmptyPlanetQueue;

    // USER_EXPERIENCE
    // global option for pausing on notifications, default should be OFF
    public static bool PauseOnNotification;

    // USER_EXPERIENCE
    // global option for disabling universe screen pan, default should be OFF
    public static bool DisableScreenPanning;

    // USER_EXPERIENCE
    // global option for Icon size
    public static int IconSize = 1;

    // USER_EXPERIENCE
    // 1, 1.5, 2 or 3; 0 until the player picks one (see UI.UIScale.Setting)
    public static float UIScale;
    // set once the saved resolution has been through MoveResolutionSavedBeforeDpiAware, so a chosen size stays
    public static bool ResolutionIsDpiAware;

    // DEVELOPER
    // Ctrl+Shift+F12: draws text the UI Scale misses in magenta (UI.UIScale.IsGap)
    public static bool UIScaleDebug;

    // USER_EXPERIENCE
    // autosave frequency in seconds
    public static int AutoSaveFreq = 300;

    // USER_EXPERIENCE
    // this is a global user setting, changed in game settings screen
    public static bool NotifyEnemyInSystemAfterLoad = true;

    // USER_EXPERIENCE
    // global option for Ships will try to keep their distance from nearby friends to prevent stacking
    public static bool EnableShipFlocking = true;
        

    ////////////////////////////////////////////////////////////////
    //////// DEV Constants for experimental features

    // DEV CONSTANT ONLY
    // If true, use software cursors (rendered by the game engine)
    // otherwise use OS Cursor (rendered by the OS ontop of current window)
    public const bool UseSoftwareCursor = true;
        
    // DEV CONSTANT ONLY
    // graphics options to turn of background nebula rendering
    // used for testing too
    public static bool DrawNebulas = true;
    public static bool DrawStarfield = true;
        
    // DEV CONSTANT ONLY
    // If TRUE, then all ShipDesign's DesignSlot[] arrays will be lazy-loaded on demand
    // this is done to greatly reduce memory usage
    // TODO: This is still experimental, since Ship Templates also need to be lazily instantiated
    public const bool LazyLoadShipDesignSlots = false;


    ////////////////////////////////////////////////////////////////
    //////// DEV Command Line Options

    // DEV CLI OPTION
    // If TRUE, the game will attempt to convert any old XML Hull Designs
    // into new .hull designs. This should only be enabled on demand because it's slow.
    public static bool GenerateNewHullFiles = false;
        
    // DEV CLI OPTION
    // If TRUE, the game will attempt to convert any old XML SHIP Designs
    // into new .design files. This should only be enabled on demand because it's slow.
    public static bool GenerateNewShipDesignFiles = false;
        
    // DEV CLI OPTION
    // If enabled, this will fix all .design file's Role and Category fields
    // modifying all ship designs
    public static bool FixDesignRoleAndCategory = false;
                
    // DEV CLI OPTION
    // export all XNB and PNG textures into StarDrive/ExportedTextures
    public static bool ExportTextures;

    // DEV CLI OPTION
    // export all XNB meshes into StarDrive/ExportedMeshes into "obj" or "fbx"
    public static string ExportMeshes;

    // DEV CLI OPTION
    // process all localization files
    public static int RunLocalizer;

    // DEV CLI OPTION
    // merge only Missing.<LANG>.yaml translations into GameText.yaml, without
    // regenerating the GameText.cs enum or rewriting C# token references `--merge-translations`
    public static bool MergeMissingTranslations;

    // DEV CLI OPTION
    // debug log all resource loading paths `--resource-debug`
    public static bool DebugResourceLoading;

    // DEV CLI OPTION
    // debug log all Asset load events `--asset-debug`
    public static bool DebugAssetLoading;

    // DEV CLI OPTION
    // Continue into the game after running Localizer or other Tools
    public static bool ContinueToGame;


    ////////////////////////////////////////////////////////////////
    //////// DEV AppConfig Options

    // DEV APP CONFIG OPTION
    // Dev Option for AUTOPERF.
    // Backing field holds ONLY the value read from / written to the user config.
    // AUTO/AUTOFAST soak builds force the *effective* value on via the getter below, but
    // must never persist that forced value: SaveSettings writes the backing field, not the
    // getter, so an Auto run can't leak RestrictAIPlayerInteraction=true into the shared
    // user config and poison subsequent normal Debug/Release play.
    static bool RestrictAIPlayerInteractionSetting;
    public static bool RestrictAIPlayerInteraction
    {
#if AUTO || AUTOFAST
        get => true; // soak builds always lock the player out; runtime-only, never persisted
#else
        get => RestrictAIPlayerInteractionSetting;
#endif
        set => RestrictAIPlayerInteractionSetting = value;
    }

    // When TRUE, UniverseScreen.UpdateGame auto-ramps UState.GameSpeed up to whatever
    // the simulation can sustain, until the player lowers it, and again once the player raises it
    // above 5x — used by AUTOFAST soak runs.
    // The 'Auto' build config locks player input the same way but leaves this OFF so the
    // game runs at the rate the player selected. Set from the AUTOFAST #if block at startup.
    public static bool AutoRampGameSpeed;

    // DEV APP CONFIG OPTION
    // Debug log options
    public static bool VerboseLogging;
        
    // DEV APP CONFIG OPTION
    // Concurrency and Parallelism options
    // Unlimited Parallelism: <= 0
    // Single Threaded: == 1
    // Limited Parallelism: > 1
    public static int MaxParallelism = -1;


    ////////////////////////////////
    //////// GRAPHICS OPTIONS
    public static int XRES = 1920;
    public static int YRES = 1080;
    public static WindowMode WindowMode = WindowMode.Fullscreen;
    public static int AntiAlias = 2;
    public static bool RenderBloom = true;
    public static bool RenderShieldDistortion = true;
    public static bool RenderShadows = true;
    public static bool VSync = true;
    // Render quality & detail options
    public static int TextureQuality;      // 0=High, 1=Medium, 2=Low, 3=Off (DetailPreference enum)
    public static int TextureSampling = 2; // 0=Bilinear, 1=Trilinear, 2=Anisotropic
    public static int MaxAnisotropy = 2;   // # of samples, only applies with TextureSampling = 2
    public static int ShadowDetail = 3;    // 0=High, 1=Medium, 2=Low, 3=Off (DetailPreference enum)
    public static int EffectDetail;        // 0=High, 1=Medium, 2=Low, 3=Off (DetailPreference enum)
    public static ObjectVisibility ShipVisibility = ObjectVisibility.Rendered;
    public static ObjectVisibility AsteroidVisibility = ObjectVisibility.Rendered;

        
    ////////////////////////////////
    // Music, Sound & Language settings
    public static float MusicVolume   = 0.7f;
    public static float EffectsVolume = 1f;
    public static float InfluenceNodeAlpha = 1f;
    public static string SoundDevice  = "Default"; // Use windows default device if not explicitly specified

    // Language options
    public static Language Language = Language.English;
    public static bool IsEnglish => Language == Language.English;
    public static bool IsRussian => Language == Language.Russian;

    public static void SetShadowDetail(int shadowDetail)
    {
        // 0=High, 1=Medium, 2=Low, 3=Off (DetailPreference enum)
        ShadowDetail = shadowDetail.Clamped(0, 3);

        ShipVisibility = ObjectVisibility.Rendered;
        if (ShadowDetail <= 1) ShipVisibility = ObjectVisibility.RenderedAndCastShadows;

        if (AsteroidVisibility != ObjectVisibility.None)
        {
            AsteroidVisibility = ObjectVisibility.Rendered;
            if (ShadowDetail <= 0) AsteroidVisibility = ObjectVisibility.RenderedAndCastShadows;
        }
    }

    public static float GetShadowQuality(int shadowDetail)
    {
        switch (shadowDetail) // 1.0f highest, 0.0f lowest
        {
            case 0: return 1.00f; // 0: High
            case 1: return 0.66f; // 1: Medium
            case 2: return 0.33f; // 2: Low
            default:
            case 3: return 0.00f; // 3: Off
        }
    }

    public static void LoadConfig()
    {
        Version = (Assembly.GetEntryAssembly()?
                .GetCustomAttributes(typeof(AssemblyInformationalVersionAttribute), false)
            as AssemblyInformationalVersionAttribute[])?[0].InformationalVersion ?? "";

        ExtendedVersion = $"Jupiter : {Version}";
        ExtendedVersionNoHash = $"Jupiter : {Version.Split(' ')[0]}";
            
        var config = OpenUserConfiguration();
        GetSetting(config, "ConfigVersion", ref ConfigVersion);
        GetSetting(config, "RestrictAIPlayerInteraction", ref RestrictAIPlayerInteractionSetting);
        GetSetting(config, "XRES", ref XRES);
        GetSetting(config, "YRES", ref YRES);
        GetSetting(config, "ResolutionIsDpiAware", ref ResolutionIsDpiAware);
        if (!ResolutionIsDpiAware)
            MoveResolutionSavedBeforeDpiAware();
        ResolutionIsDpiAware = true; // saved with the next settings
        GetSetting(config, "MaxParallelism", ref MaxParallelism);
        GetSetting(config, "WindowMode", ref WindowMode);
        GetSetting(config, "AutoSaveFreq", ref AutoSaveFreq);
        GetSetting(config, "AntiAliasSamples", ref AntiAlias);
        GetSetting(config, "PostProcessBloom", ref RenderBloom);
        GetSetting(config, "PostProcessShieldDistortion", ref RenderShieldDistortion);
        GetSetting(config, "RenderShadows", ref RenderShadows);
        GetSetting(config, "VSync", ref VSync);
        GetSetting(config, "TextureQuality", ref TextureQuality);
        GetSetting(config, "TextureSampling", ref TextureSampling);
        GetSetting(config, "MaxAnisotropy", ref MaxAnisotropy);
        GetSetting(config, "ShadowDetail", ref ShadowDetail);
        GetSetting(config, "EffectDetail", ref EffectDetail);
        GetSetting(config, "AutoErrorReport", ref AutoErrorReport);
        GetSetting(config, "ActiveMod", ref ModPath);

        GetSetting(config, "NotifyEmptyPlanetQueue", ref NotifyEmptyPlanetQueue);
        GetSetting(config, "PauseOnNotification", ref PauseOnNotification);
        GetSetting(config, "IconSize", ref IconSize);
        IconSize = Math.Max(1, IconSize); // BUGFIX: must be at least 1
        // written with InvariantCulture (WriteSetting), so 1.5 is not read as 15 where ',' is the decimal point
        GetSetting(config, "UIScale", ref UIScale, (string s, out float v) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v));
        GetSetting(config, "ZoomTracking", ref ZoomTracking);
        GetSetting(config, "CameraPanSpeed", ref CameraPanSpeed);
        GetSetting(config, "AltArcControl", ref AltArcControl);
        GetSetting(config, "DisableAsteroids", ref DisableAsteroids);
        GetSetting(config, "EnableEngineTrails", ref EnableEngineTrails);
        GetSetting(config, "RouteAroundGravityWells", ref RouteAroundGravityWells);
        GetSetting(config, "DisableScreenPanning", ref DisableScreenPanning);
        GetSetting(config, "MaxDynamicLightSources", ref MaxDynamicLightSources);
        GetSetting(config, "SimulationFramesPerSecond", ref SimulationFramesPerSecond);
        GetSetting(config, "NotifyEnemyInSystemAfterLoad", ref NotifyEnemyInSystemAfterLoad);

        if (TryGetSetting(config, "MusicVolume", out int musicVol)) MusicVolume = musicVol / 100f;
        if (TryGetSetting(config, "EffectsVolume", out int fxVol)) EffectsVolume = fxVol / 100f;
        if (TryGetSetting(config, "InfluenceNodeAlpha", out int nodeAlpha)) InfluenceNodeAlpha = nodeAlpha / 100f;
        GetSetting(config, "SoundDevice", ref SoundDevice);
        GetSetting(config, "Language", ref Language);
        GetSetting(config, "VerboseLogging", ref VerboseLogging);
        GetSetting(config, "TimesPlayed", ref TimesPlayed);

        #if DEBUG
            VerboseLogging = true;
        #endif
        #if AUTOFAST
            // Player lockout is forced on via the RestrictAIPlayerInteraction getter (not
            // persisted). AUTOFAST also ramps the sim speed.
            AutoRampGameSpeed = true;
        #endif
        // NOTE: AUTO is the same player lockout as AUTOFAST without sim-speed ramping; it is
        // handled entirely by the RestrictAIPlayerInteraction getter, so nothing to force here.

        Log.Write(ConsoleColor.DarkYellow, "Loaded App Settings");

        // update TimesPlayed stats
        WriteSetting(config, "TimesPlayed", ++TimesPlayed);
        config.Save();

        LoadModInfo(ModPath);
    }

    public static void ClearActiveMod() => LoadModInfo("");

    public static void LoadModInfo(string modPath)
    {
        SetActiveModNoSave(null); // reset

        // always initialize vanilla defaults, it's used as a backup
        if (VanillaDefaults == null)
        {
            var defaultSettings = new FileInfo("Content/Globals.yaml");
            VanillaDefaults = GamePlayGlobals.Deserialize(defaultSettings);
            Derelicts.WarnOfCapMultipliers(VanillaDefaults, "Content/Globals.yaml");
        }

        if (modPath.NotEmpty())
        {
            var modInfo = new FileInfo(Path.Combine(modPath, "Globals.yaml"));
            if (modInfo.Exists)
            {
                GamePlayGlobals settings = GamePlayGlobals.Deserialize(modInfo);
                Derelicts.WarnOfCapMultipliers(settings, Path.Combine(modPath, "Globals.yaml"));
                var me = new ModEntry(settings);
                SetActiveModNoSave(me);
            }
            else
            {
                Log.Warning($"LoadModInfo failed because mod file not found: {modInfo.FullName}");
            }
        }
        else // load vanilla
        {
            Defaults = VanillaDefaults;
        }
        SaveActiveMod();
    }

    public static void SetActiveModNoSave(ModEntry me)
    {
        if (me != null)
        {
            ModName = me.Mod.Name;
            ModPath = me.Mod.Path;
            ActiveMod = me;
            Defaults = me.Settings;

            if (!Directory.Exists(ModPath))
                Log.Error($"SetActiveMod ModPath does not exist: {ModPath}");
        }
        else
        {
            ModName = "";
            ModPath = "";
            ActiveMod = null;
            Defaults = VanillaDefaults;
        }
    }

    // First launch only (no user.config in %APPDATA%/StarDrive yet): the primary monitor's full resolution,
    // at least 800x600. The UI Scale keeps menus readable on big screens.
    public static (int Width, int Height) FirstLaunchResolution(int screenWidth, int screenHeight)
        => (Math.Max(screenWidth, 800), Math.Max(screenHeight, 600));

    static void AutoDetectScreenResolution(Configuration exeCfg)
    {
        try
        {
            var bounds = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
            (int w, int h) = FirstLaunchResolution(bounds.Width, bounds.Height);
            var settings = exeCfg.AppSettings.Settings;
            if (settings["XRES"] != null) settings["XRES"].Value = w.ToString();
            if (settings["YRES"] != null) settings["YRES"].Value = h.ToString();
        }
        catch
        {
            // fall back to shipped XRES/YRES defaults from app.config
        }
    }

    // A resolution saved before the game was DPI-aware (Program.Main) may be the full screen as display scaling
    // shrank it, e.g. 2752x1152 for 3440x1440 at 125%: that exact size becomes the real screen size.
    static void MoveResolutionSavedBeforeDpiAware()
    {
        try
        {
            float dpi;
            using (var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero))
                dpi = g.DpiX;
            if (dpi <= 96f)
                return;
            var screen = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
            float scaling = dpi / 96f;
            // Windows rounds the virtual size either way
            bool IsVirtual(int saved, int real) => Math.Abs(saved - real / scaling) <= 1f;
            if (IsVirtual(XRES, screen.Width) && IsVirtual(YRES, screen.Height))
            {
                // no Log here: LoadConfig runs before Log.Initialize
                XRES = screen.Width;
                YRES = screen.Height;
            }
        }
        catch
        {
            // keep the saved resolution
        }
    }

    static Configuration OpenUserConfiguration()
    {
        string configFile = Dir.StarDriveAppData + "/StarDrive.user.config";
        Configuration exeCfg = ConfigurationManager.OpenExeConfiguration(ConfigurationUserLevel.None);

        // if the AppData config file doesn't exist, create one based on current defaults
        if (!File.Exists(configFile))
        {
            AutoDetectScreenResolution(exeCfg);
            exeCfg.SaveAs(configFile, ConfigurationSaveMode.Full);
        }

        Configuration roamingCfg = ConfigurationManager.OpenMappedExeConfiguration(new()
        {
            ExeConfigFilename = configFile,
        }, ConfigurationUserLevel.None);

        // check if base version has changed, which will require us to overwrite the settings
        int baseVersion = 1;
        GetSetting(exeCfg, "ConfigVersion", ref baseVersion);
        GetSetting(roamingCfg, "ConfigVersion", ref ConfigVersion);
        if (baseVersion != ConfigVersion)
        {
            // upgrade by adding any missing values
            var exeSettings = exeCfg.AppSettings.Settings;
            var roamingSettings = roamingCfg.AppSettings.Settings;
            foreach (string setting in exeSettings.AllKeys)
                if (roamingSettings[setting] == null)
                    roamingSettings.Add(setting, exeSettings[setting].Value);

            // overwrite the version
            roamingSettings["ConfigVersion"].Value = exeSettings["ConfigVersion"].Value;

            // force the exe config to save itself,
            // this should synchronize any changed fields
            roamingCfg.Save(ConfigurationSaveMode.Full);

            // force all Configurations to reload their appSettings
            ConfigurationManager.RefreshSection("appSettings");

            GetSetting(roamingCfg, "ConfigVersion", ref ConfigVersion);
            if (baseVersion != ConfigVersion)
                Log.Error("AppConfig upgrade failed");
        }
        return roamingCfg;
    }

    public static void SaveSettings()
    {
        XRES = StarDriveGame.Instance.Graphics.PreferredBackBufferWidth;
        YRES = StarDriveGame.Instance.Graphics.PreferredBackBufferHeight;

        Configuration config = OpenUserConfiguration();

        WriteSetting(config, "ConfigVersion", ConfigVersion);
        WriteSetting(config, "RestrictAIPlayerInteraction", RestrictAIPlayerInteractionSetting);
        WriteSetting(config, "XRES", XRES);
        WriteSetting(config, "YRES", YRES);
        WriteSetting(config, "MaxParallelism", MaxParallelism);
        WriteSetting(config, "WindowMode", WindowMode);
        WriteSetting(config, "AutoSaveFreq", AutoSaveFreq);
        WriteSetting(config, "AntiAliasSamples", AntiAlias);
        WriteSetting(config, "PostProcessBloom", RenderBloom);
        WriteSetting(config, "PostProcessShieldDistortion", RenderShieldDistortion);
        WriteSetting(config, "RenderShadows", RenderShadows);
        WriteSetting(config, "VSync", VSync);
        WriteSetting(config, "TextureQuality", TextureQuality);
        WriteSetting(config, "TextureSampling", TextureSampling);
        WriteSetting(config, "MaxAnisotropy", MaxAnisotropy);
        WriteSetting(config, "ShadowDetail", ShadowDetail);
        WriteSetting(config, "EffectDetail", EffectDetail);
        WriteSetting(config, "AutoErrorReport", AutoErrorReport);
        WriteSetting(config, "ActiveMod", ModPath);

        WriteSetting(config, "NotifyEmptyPlanetQueue", NotifyEmptyPlanetQueue);
        WriteSetting(config, "PauseOnNotification", PauseOnNotification);
        WriteSetting(config, "IconSize", IconSize);
        WriteSetting(config, "UIScale", UIScale);
        WriteSetting(config, "ResolutionIsDpiAware", ResolutionIsDpiAware);
        WriteSetting(config, "ZoomTracking", ZoomTracking);
        WriteSetting(config, "CameraPanSpeed", CameraPanSpeed);
        WriteSetting(config, "AltArcControl", AltArcControl);
        WriteSetting(config, "DisableAsteroids", DisableAsteroids);
        WriteSetting(config, "EnableEngineTrails", EnableEngineTrails);
        WriteSetting(config, "RouteAroundGravityWells", RouteAroundGravityWells);
        WriteSetting(config, "DisableScreenPanning", DisableScreenPanning);
        WriteSetting(config, "MaxDynamicLightSources", MaxDynamicLightSources);
        WriteSetting(config, "SimulationFramesPerSecond", SimulationFramesPerSecond);
        WriteSetting(config, "NotifyEnemyInSystemAfterLoad", NotifyEnemyInSystemAfterLoad);

        WriteSetting(config, "MusicVolume", (int)(MusicVolume * 100));
        WriteSetting(config, "EffectsVolume", (int)(EffectsVolume * 100));
        WriteSetting(config, "InfluenceNodeAlpha", (int)(InfluenceNodeAlpha * 100));
        WriteSetting(config, "SoundDevice", SoundDevice);
        WriteSetting(config, "Language", Language);
        WriteSetting(config, "VerboseLogging", VerboseLogging);

        config.Save();
    }

    public static void SaveActiveMod()
    {
        var config = OpenUserConfiguration();
        WriteSetting(config, "ActiveMod", ModPath);
        config.Save();
    }


    delegate bool ParseMethod<T>(string s, out T value);

    // Only assigns the ref parameter is parsing succeeds. This avoid overwriting default values
    static void GetSetting<T>(Configuration config, string name, ref T maybeOut, ParseMethod<T> parser)
    {
        string setting = GetSetting(config, name);
        if (parser(setting, out T parsed))
        {
            maybeOut = parsed;
        }
    }

    static void GetSetting(Configuration config, string name, ref float maybeOut) => GetSetting(config, name, ref maybeOut, float.TryParse);
    static void GetSetting(Configuration config, string name, ref int maybeOut) => GetSetting(config, name, ref maybeOut, int.TryParse);
    static void GetSetting(Configuration config, string name, ref bool maybeOut) => GetSetting(config, name, ref maybeOut, bool.TryParse);
    static void GetSetting(Configuration config, string name, ref string maybeOut)
    {
        GetSetting(config, name, ref maybeOut, 
            (string s, out string parsed) => (parsed = !string.IsNullOrEmpty(s) ? s : null) != null);
    }
    static void GetSetting<T>(Configuration config, string name, ref T maybeOut) where T : struct
    {
        GetSetting(config, name, ref maybeOut, Enum.TryParse<T>);
    }

    static bool TryGetSetting(Configuration config, string name, out int value)
    {
        return int.TryParse(GetSetting(config, name), out value);
    }

    static string GetSetting(Configuration config, string name)
    {
        var element = config.AppSettings.Settings[name];
        return element?.Value;
    }


    static void WriteSetting(Configuration config, string name, float v)
    {
        WriteSetting(config, name, v.ToString(CultureInfo.InvariantCulture));
    }
    static void WriteSetting<T>(Configuration config, string name, T v) where T : struct
    {
        WriteSetting(config, name, v.ToString());
    }
    static void WriteSetting(Configuration config, string name, string value)
    {
        var setting = config.AppSettings.Settings[name];
        if (setting != null) setting.Value = value;
        else config.AppSettings.Settings.Add(name, value);
    }
}