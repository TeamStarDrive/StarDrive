using System;
using System.Diagnostics;
using System.Globalization;
using Microsoft.Xna.Framework.Graphics;
using NAudio.CoreAudioApi;
using SDGraphics;
using SDUtils;
using Ship_Game.Audio;
using Ship_Game.GameScreens.MainMenu;
using Ship_Game.UI;
using SynapseGaming.LightingSystem.Core;
using Vector2 = SDGraphics.Vector2;
using Rectangle = SDGraphics.Rectangle;

namespace Ship_Game
{
    public class GraphicsSettings
    {
        public WindowMode Mode;
        public int Width, Height;
        public int AntiAlias;
        public int MaxAnisotropy;
        public int TextureSampling;
        public int TextureQuality;
        public int ShadowDetail; // 0=High, 1=Medium, 2=Low, 3=Off (DetailPreference enum)
        public int EffectDetail;
        public bool RenderBloom;
        public bool VSync;
        public bool EnableUIScale;
        public float UIScale;
        public int WidthBeforeUIScale, HeightBeforeUIScale;
        (int Width, int Height) SizeWithUIScale, SizeAfterUIScale;

        public static GraphicsSettings FromGlobalStats()
        {
            var settings = new GraphicsSettings();
            settings.LoadGlobalStats();
            return settings;
        }

        public GraphicsSettings GetClone() => (GraphicsSettings)MemberwiseClone();

        public void LoadGlobalStats()
        {
            Mode            = GlobalStats.WindowMode;
            Width           = GlobalStats.XRES;
            Height          = GlobalStats.YRES;
            AntiAlias       = GlobalStats.AntiAlias;
            MaxAnisotropy   = GlobalStats.MaxAnisotropy;
            TextureSampling = GlobalStats.TextureSampling;
            TextureQuality  = GlobalStats.TextureQuality;
            ShadowDetail    = GlobalStats.ShadowDetail;
            EffectDetail    = GlobalStats.EffectDetail;
            RenderBloom     = GlobalStats.RenderBloom;
            VSync           = GlobalStats.VSync;
            EnableUIScale       = GlobalStats.EnableUIScale;
            UIScale             = GlobalStats.UIScale;
            WidthBeforeUIScale  = GlobalStats.XRESBeforeUIScale;
            HeightBeforeUIScale = GlobalStats.YRESBeforeUIScale;
        }

        void SetGlobalStats()
        {
            GlobalStats.WindowMode      = Mode;
            GlobalStats.XRES            = Width;
            GlobalStats.YRES            = Height;
            GlobalStats.AntiAlias       = AntiAlias;
            GlobalStats.MaxAnisotropy   = MaxAnisotropy;
            GlobalStats.TextureSampling = TextureSampling;
            GlobalStats.TextureQuality  = TextureQuality;
            GlobalStats.EffectDetail    = EffectDetail;
            GlobalStats.RenderBloom     = RenderBloom;
            GlobalStats.VSync           = VSync;
            GlobalStats.EnableUIScale     = EnableUIScale;
            GlobalStats.UIScale           = UIScale;
            GlobalStats.XRESBeforeUIScale = WidthBeforeUIScale;
            GlobalStats.YRESBeforeUIScale = HeightBeforeUIScale;
            GlobalStats.SetShadowDetail(ShadowDetail);
        }

        public void ApplyChanges()
        {
            // @note This MAY trigger StarDriveGame.UnloadContent() and LoadContent() !!!
            //       Only if graphics device reset fails and a new device must be created
            SetGlobalStats();
            bool deviceChanged = GameBase.Base.ApplyGraphics(this);
            
            // if device changed, then all game screens were already reloaded
            if (deviceChanged)
                return; // nothing to do here!

            // reload all screens, this is specific to StarDriveGame
            // NOTE: The game content should already be unloaded because of Device.Dispose()
            ScreenManager.Instance.LoadContent(deviceWasReset:true);
        }

        public bool Equals(GraphicsSettings other)
        {
            if (this == other) return true;
            return Mode            == other.Mode 
                && Width           == other.Width 
                && Height          == other.Height 
                && AntiAlias       == other.AntiAlias 
                && MaxAnisotropy   == other.MaxAnisotropy 
                && TextureSampling == other.TextureSampling 
                && TextureQuality  == other.TextureQuality 
                && ShadowDetail    == other.ShadowDetail 
                && EffectDetail    == other.EffectDetail 
                && RenderBloom     == other.RenderBloom 
                && VSync           == other.VSync
                && EnableUIScale   == other.EnableUIScale
                && (UIScale        == other.UIScale || !EnableUIScale);
        }

        public void SetUIScaleEnabled(bool enabled, int displayWidth, int displayHeight, float windowsScaling)
        {
            EnableUIScale = enabled;
            if (enabled)
            {
                UIScale = UI.UIScale.StartFor(windowsScaling);
                (WidthBeforeUIScale, HeightBeforeUIScale) = (Width, Height);
                bool goBack = (Width, Height) == SizeAfterUIScale && UI.UIScale.Fit(UI.UIScale.Max, SizeWithUIScale.Width, SizeWithUIScale.Height) > 1f;
                (Width, Height) = goBack ? SizeWithUIScale
                    : GameBase.EnlargedByWindows(Width, Height, displayWidth, displayHeight, windowsScaling);
                int height = GameBase.HeightInWindow(Mode, Height);
                if (UI.UIScale.Fit(UIScale, Width, height) <= 1f && UI.UIScale.OffersShrink(Width, height))
                    UIScale = UI.UIScale.Shrink;
                return;
            }

            SizeWithUIScale = (Width, Height);
            if (WidthBeforeUIScale > 0 && HeightBeforeUIScale > 0
                && (Width, Height) == GameBase.EnlargedByWindows(WidthBeforeUIScale, HeightBeforeUIScale, displayWidth, displayHeight, windowsScaling))
            {
                (Width, Height) = (WidthBeforeUIScale, HeightBeforeUIScale);
            }
            (int maxW, int maxH) = GameBase.BiggestResolution(false, displayWidth, displayHeight, windowsScaling);
            if (Width > maxW || Height > maxH)
                (Width, Height) = (maxW, maxH);
            SizeAfterUIScale = (Width, Height);
        }
    }

    public sealed class OptionsScreen : PopupWindow
    {
        readonly bool Fade = true;
        DropOptions<(int Width, int Height)> ResolutionDropDown;
        DropOptions<MMDevice> SoundDevices;
        DropOptions<Language> CurrentLanguage;
        DropOptions<float> UIScaleDropDown;
        UICheckBox EnableUIScale;
        UILabel UIScaleWarning;
        UILabel ResolutionHelp;
        Rectangle LeftArea;
        Rectangle RightArea;

        GraphicsSettings Original; // default starting options and those we have applied with success
        GraphicsSettings New;

        FloatSlider MusicVolumeSlider;
        FloatSlider EffectsVolumeSlider;
        FloatSlider EffectsInfluenceNodeAlpha;
        AudioHandle EffectSound = new();

        FloatSlider IconSize;
        FloatSlider AutoSaveFreq;

        FloatSlider SimulationFps;
        FloatSlider MaxDynamicLightSources;

        const int RowHeight = 24;

        public OptionsScreen(MainMenuScreen mainMenu) : base(mainMenu, 720, 640 + RowHeight)
        {
            IsPopup           = true;
            TransitionOnTime  = 0.25f;
            TransitionOffTime = 0.25f;
            TitleText         = Localizer.Token(GameText.Options);
            MiddleText        = Localizer.Token(GameText.ChangeAudioVideoAndGameplay);
            Original = CurrentSettings();
            New = Original.GetClone();
        }

        public OptionsScreen(UniverseScreen universe) : base(universe, 720, 640 + RowHeight)
        {
            Fade              = false;
            IsPopup           = true;
            TransitionOnTime  = 0f;
            TransitionOffTime = 0f;
            Original = CurrentSettings();
            New = Original.GetClone();
        }

        string AntiAliasString()
        {
            if (New.AntiAlias == 0)
                return "No AA";
            return New.AntiAlias + "x MSAA";
        }

        string TextureFilterString()
        {
            if (New.MaxAnisotropy == 0)
                return new[]{"Bilinear", "Trilinear"}[New.TextureSampling];
            return "Anisotropic x" + New.MaxAnisotropy;
        }

        static string QualityString(int parameter)
        {
            return (uint)parameter <= 3 ? new[]{ "High", "Normal", "Low", "Ultra-Low" }[parameter] : "None";
        }

        static string ShadowQualStr(int parameter)
        {
            return ((DetailPreference)parameter).ToString();
        }

        void AntiAliasing_OnClick(UILabel label)
        {
            New.AntiAlias = New.AntiAlias == 0 ? 2 : New.AntiAlias * 2;
            if (New.AntiAlias > 8)
                New.AntiAlias = 0;
        }

        void TextureQuality_OnClick(UILabel label)
        {
            New.TextureQuality = New.TextureQuality == 3 ? 0 : New.TextureQuality + 1;
        }

        void TextureFiltering_OnClick(UILabel label)
        {
            New.TextureSampling += 1;
            if (New.TextureSampling >= 2)
            {
                New.MaxAnisotropy  += 1;
                New.TextureSampling = 2;
            }
            if (New.MaxAnisotropy > 4)
            {
                New.MaxAnisotropy   = 0;
                New.TextureSampling = 0;
            }
        }

        void ShadowQuality_OnClick(UILabel label)
        {
            // 0=High, 1=Medium, 2=Low, 3=Off
            New.ShadowDetail = New.ShadowDetail >= 3 ? 0 : New.ShadowDetail + 1;
        }

        void Fullscreen_OnClick(UILabel label)
        {
            ++New.Mode;
            if (New.Mode > WindowMode.Borderless)
                New.Mode = WindowMode.Fullscreen;
            CreateUIScaleDropOptions();
        }

        void EffectsQuality_OnClick(UILabel label)
        {
            New.EffectDetail = New.EffectDetail == 3 ? 0 : New.EffectDetail + 1;
        }

        void Add(UIList graphics, LocalizedText title, Func<UILabel, string> getText, Action<UILabel> onClick, float splitOffset = 0)
        {
            graphics.AddSplit(new UILabel($"{title.Text}:"), new UILabel(getText, onClick))
                .Split = graphics.Width*0.4f + splitOffset;
        }

        void Add(UIList graphics, LocalizedText title, UIElementV2 second, float splitOffset = 0)
        {
            graphics.AddSplit(new UILabel($"{title.Text}:"), second)
                .Split = graphics.Width*0.4f + splitOffset;
        }

        void InitScreen()
        {
            LeftArea  = new Rectangle(Rect.X + 24,         Rect.Y + 150, 348, 375 + RowHeight);
            RightArea = new Rectangle(LeftArea.Right + 10, LeftArea.Y,   252, 375 + RowHeight);
            int lowerY = LeftArea.Y + 180 + RowHeight;

            UIList graphics = AddList(LeftArea.PosVec(), LeftArea.Size());
            graphics.Padding = new Vector2(2f, 4f);
            ResolutionDropDown = new DropOptions<(int Width, int Height)>(126, 18);
            UIScaleDropDown = new DropOptions<float>(126, 18);

            // graphics rows get +30px between the setting name and its option
            Add(graphics, GameText.Resolution, ResolutionDropDown, 30);
            EnableUIScale = new UICheckBox(0, 0, () => New.EnableUIScale, OnEnableUIScaleChange, Fonts.Arial12Bold, GameText.EnableUIScale, GameText.EnableUIScaleTip);
            graphics.AddSplit(EnableUIScale, UIScaleDropDown).Split = graphics.Width*0.4f + 30;
            Add(graphics, GameText.ScreenMode,   l => New.Mode.ToString(),               Fullscreen_OnClick, 30);
            Add(graphics, GameText.AntiAliasing, l => AntiAliasString(),                 AntiAliasing_OnClick, 30);
            Add(graphics, GameText.TextureQuality, l => QualityString(New.TextureQuality), TextureQuality_OnClick, 30);
            Add(graphics, GameText.TextureFiltering, l => TextureFilterString(),             TextureFiltering_OnClick, 30);
            Add(graphics, GameText.ShadowQuality, l => ShadowQualStr(New.ShadowDetail),   ShadowQuality_OnClick, 30);
            Add(graphics, GameText.EffectsQuality, l => QualityString(New.EffectDetail),   EffectsQuality_OnClick, 30);
            graphics.AddCheckbox(() => New.RenderBloom, GameText.Bloom, GameText.DisablingBloomEffectWillIncrease);

            graphics.ReverseZOrder(); // @todo This is a hacky workaround to zorder limitations
            graphics.ZOrder = 10;

            UIList botLeft = AddList(new Vector2(LeftArea.X, lowerY), LeftArea.Size());
            botLeft.Padding = new Vector2(2f, 8f);
            botLeft.LayoutStyle = ListLayoutStyle.Clip;
            SoundDevices = new DropOptions<MMDevice>(216, 18);
            botLeft.AddSplit(new UILabel(GameText.SoundDevice), SoundDevices);
            MusicVolumeSlider   = botLeft.Add(new FloatSlider(SliderStyle.Percent, 288f, 50f, GameText.MusicVolume, 0f, 1f, GlobalStats.MusicVolume));
            EffectsVolumeSlider = botLeft.Add(new FloatSlider(SliderStyle.Percent, 288f, 50f, GameText.EffectsVolume, 0f, 1f, GlobalStats.EffectsVolume));
            EffectsInfluenceNodeAlpha = botLeft.Add(new FloatSlider(SliderStyle.Percent, 288f, 50f, GameText.GameOptionsInfluenceAlpha, 0f, 1f, GlobalStats.InfluenceNodeAlpha));
            EffectsInfluenceNodeAlpha.Tip = GameText.GameOptionsInfluenceAlphaTip;
            CurrentLanguage = new DropOptions<Language>(126, 18);
            Add(botLeft, GameText.Language, CurrentLanguage, 30);
            botLeft.ReverseZOrder(); // @todo This is a hacky workaround to zorder limitations
            
            UIList botRight = AddList(new Vector2(RightArea.X, lowerY), RightArea.Size());
            botRight.Padding = new Vector2(2f, 8f);
            botRight.LayoutStyle = ListLayoutStyle.Clip;
            MaxDynamicLightSources = botRight.Add(new FloatSlider(SliderStyle.Decimal, 288f, 50f, GameText.MaxDynamicLightSources, 0, 1000, GlobalStats.MaxDynamicLightSources));
            IconSize      = botRight.Add(new FloatSlider(SliderStyle.Decimal, 288f, 50f, GameText.IconSizes, 1,  30, GlobalStats.IconSize));
            AutoSaveFreq  = botRight.Add(new FloatSlider(SliderStyle.Decimal, 288f, 50f, GameText.AutosaveFrequency, 60, 540, GlobalStats.AutoSaveFreq));
            SimulationFps = botRight.Add(new FloatSlider(SliderStyle.Decimal, 288f, 50f, GameText.SimulationFps, 10, 120, GlobalStats.SimulationFramesPerSecond));
            
            MusicVolumeSlider.OnChange = (s) => GlobalStats.MusicVolume = s.AbsoluteValue;
            EffectsVolumeSlider.OnChange = (s) => SetEffectsVolume(s.AbsoluteValue);
            EffectsInfluenceNodeAlpha.OnChange = (s) => GlobalStats.InfluenceNodeAlpha = s.AbsoluteValue;
            MaxDynamicLightSources.OnChange = (s) => GlobalStats.MaxDynamicLightSources = (int)s.AbsoluteValue;
            IconSize.OnChange = (s) => GlobalStats.IconSize = (int)s.AbsoluteValue;
            AutoSaveFreq.OnChange = (s) => GlobalStats.AutoSaveFreq = (int)s.AbsoluteValue;
            SimulationFps.OnChange = (s) => GlobalStats.SimulationFramesPerSecond = (int)s.AbsoluteValue;

            MaxDynamicLightSources.Tip = GameText.TT_MaxDynamicLightSources;
            AutoSaveFreq.Tip = GameText.TheDelayBetweenAutoSaves;
            SimulationFps.Tip = GameText.ChangesTheSimulationFrequencyLower;

            UIList right = AddList(RightArea.PosVec(), RightArea.Size());
            right.Padding = new Vector2(2f, 4f);
            right.AddCheckbox(() => GlobalStats.PauseOnNotification,          title: GameText.PauseOnNotifications, tooltip: GameText.PausesGameOnNotificationsClearing);
            right.AddCheckbox(() => GlobalStats.NotifyEnemyInSystemAfterLoad, title: GameText.AlertEnemyPresenceAfterLoad, tooltip: GameText.AddNotificationsRegardingEnemiesIn);
            right.AddCheckbox(() => GlobalStats.AltArcControl,                title: GameText.KeyboardFireArcLocking, tooltip: GameText.WhenActiveArcsInThe);
            right.AddCheckbox(() => GlobalStats.ZoomTracking,                 title: GameText.ToggleZoomTracking, tooltip: GameText.ZoomWillCenterOnSelected);
            right.AddCheckbox(() => GlobalStats.AutoErrorReport,              title: GameText.AutomaticErrorReport, tooltip: GameText.SendAutomaticErrorReportsTo);
            right.AddCheckbox(() => GlobalStats.DisableAsteroids,             title: GameText.DisableAsteroids, tooltip: GameText.ThisWillPreventAsteroidsFrom);
            right.AddCheckbox(() => GlobalStats.EnableEngineTrails,           title: GameText.EngineTrails, tooltip: GameText.TT_EngineTrails);
            right.AddCheckbox(() => GlobalStats.DisableScreenPanning,         title: GameText.DisableScreenPanningOption, tooltip: GameText.DisableScreenPanningOptionTip);
            right.AddCheckbox(() => GlobalStats.RouteAroundGravityWells,      title: GameText.Pathfinder, tooltip: GameText.PathfinderTip);

            var apply = Add(new UIButton(ButtonStyle.Default, new Vector2(RightArea.Right - 206, RightArea.Bottom + 60), GameText.ApplySettings));
            apply.OnClick = button => RunOnNextFrame(ApplyOptions);
            UIScaleWarning = Add(new UILabel("(!)", Fonts.Arial12Bold, Microsoft.Xna.Framework.Color.Yellow));
            ResolutionHelp = Add(new UILabel("(?)", Fonts.Arial12Bold, Microsoft.Xna.Framework.Color.LightGreen));
            ResolutionHelp.Visible = GlobalStats.WindowsScaling > 1f;
            ResolutionHelp.Tooltip = ResolutionHelpText();

            RefreshZOrder();
            PerformLayout();
            CreateResolutionDropOptions();
            CreateUIScaleDropOptions();
            CreateSoundDevicesDropOptions();
            CreateLanguageDropOptions();
        }

        public override void PerformLayout()
        {
            base.PerformLayout();
            if (UIScaleWarning != null)
                UIScaleWarning.Pos = new Vector2(UIScaleDropDown.Right + 6, UIScaleDropDown.Y + 1);
            if (ResolutionHelp != null)
                ResolutionHelp.Pos = new Vector2(ResolutionDropDown.Right + 6, ResolutionDropDown.Y + 1);
        }

        static string ResolutionHelpText()
        {
            (int displayW, int displayH) = DisplaySize;
            (int maxW, int maxH) = GameBase.BiggestResolution(false, displayW, displayH, GlobalStats.WindowsScaling);
            int percent = (int)MathF.Round(GlobalStats.WindowsScaling * 100f);
            return string.Format(Localizer.Token(GameText.ResolutionWindowsScalingTip), percent, maxW, maxH, displayW, displayH);
        }

        static GraphicsSettings CurrentSettings()
        {
            var settings = GraphicsSettings.FromGlobalStats();
            (settings.Width, settings.Height) = GameBase.Resolution;
            int displayH = DisplaySize.Height;
            if (settings.Height < displayH && settings.Height == GameBase.HeightInWindow(settings.Mode, displayH))
                settings.Height = displayH;
            return settings;
        }

        static (int Width, int Height) DisplaySize => GameBase.Base.DisplaySize;

        void OnEnableUIScaleChange(bool enabled)
        {
            (int displayW, int displayH) = DisplaySize;
            New.SetUIScaleEnabled(enabled, displayW, displayH, GlobalStats.WindowsScaling);
            CreateResolutionDropOptions();
            CreateUIScaleDropOptions();
        }

        void OnResolutionChange((int Width, int Height) size)
        {
            (New.Width, New.Height) = size;
            CreateUIScaleDropOptions();
        }

        void CreateResolutionDropOptions()
        {
            var sizes = new Array<(int Width, int Height)>();
            (int displayW, int displayH) = DisplaySize;
            (int maxW, int maxH) = GameBase.BiggestResolution(New.EnableUIScale, displayW, displayH, GlobalStats.WindowsScaling);
            foreach ((int width, int height) in GameBase.Base.DisplayModes())
            {
                if (width >= 1280 && width <= maxW && height <= maxH)
                    sizes.AddUnique((width, height));
            }
            sizes.AddUnique((maxW, maxH));
            sizes.AddUnique((New.Width, New.Height));
            sizes.Sort((a, b) => a.CompareTo(b));

            ResolutionDropDown.Clear();
            ResolutionDropDown.Open = false;
            ResolutionDropDown.Reset();
            foreach ((int width, int height) in sizes)
                ResolutionDropDown.AddOption($"{width} x {height}", (width, height));
            ResolutionDropDown.ActiveValue = (New.Width, New.Height);
            ResolutionDropDown.OnValueChange = OnResolutionChange;
        }

        void CreateUIScaleDropOptions()
        {
            (int w, int h) = (New.Width, GameBase.HeightInWindow(New.Mode, New.Height));
            float biggest = UIScale.Fit(UIScale.Max, w, h);
            bool shrinks = UIScale.OffersShrink(w, h);
            bool scaled = New.EnableUIScale && (biggest > 1f || shrinks);
            UIScaleDropDown.Clear();
            UIScaleDropDown.Open = false;
            UIScaleDropDown.Reset();
            UIScaleDropDown.Locked = !scaled;
            if (scaled && shrinks)
                UIScaleDropDown.AddOption($"{UIScale.Shrink.ToString(CultureInfo.InvariantCulture)}x", UIScale.Shrink);
            foreach (float scale in UIScale.Scales)
                if (scaled ? scale <= biggest : scale == 1f)
                    UIScaleDropDown.AddOption($"{scale.ToString(CultureInfo.InvariantCulture)}x", scale);
            UIScaleDropDown.ActiveValue = scaled ? UIScale.Picked(true, New.UIScale, w, h) : 1f;
            UIScaleDropDown.OnValueChange = OnUIScaleDropDownChange;
            RefreshUIScaleWarning();
        }

        void OnUIScaleDropDownChange(float scale)
        {
            New.UIScale = scale;
            RefreshUIScaleWarning();
        }

        void RefreshUIScaleWarning()
        {
            (int w, int h) = (New.Width, GameBase.HeightInWindow(New.Mode, New.Height));
            float scale = UIScale.Picked(New.EnableUIScale, New.UIScale, w, h);
            (int layoutW, int layoutH) = (UIScale.LayoutSize(w, scale), UIScale.LayoutSize(h, scale));
            UIScaleWarning.Visible = scale != 1f && (layoutW < UIScale.SupportedLayoutWidth || layoutH < UIScale.SupportedLayoutHeight);
            UIScaleWarning.Tooltip = string.Format(Localizer.Token(GameText.UIScaleBelowSupportedTip), scale.ToString(CultureInfo.InvariantCulture),
                                                   layoutW, layoutH, UIScale.SupportedLayoutWidth, UIScale.SupportedLayoutHeight);
        }

        void CreateSoundDevicesDropOptions()
        {
            MMDevice defaultDevice = GameAudio.Devices?.DefaultDevice;
            Array<MMDevice> devices = GameAudio.Devices?.Devices;

            SoundDevices.Clear();

            if (devices is {Count: > 0})
            {
                SoundDevices.AddOption("Default", null/*because it might change*/);
                foreach (MMDevice device in devices)
                {
                    string isDefault = (device.ID == defaultDevice?.ID) ? "* " : "";
                    SoundDevices.AddOption($"{isDefault}{device.FriendlyName}", device);
                    if (!GameAudio.Devices.UserPrefersDefaultDevice && device.ID == GameAudio.Devices.CurrentDevice.ID)
                        SoundDevices.ActiveIndex = devices.IndexOf(device) + 1;
                }
                SoundDevices.OnValueChange = OnAudioDeviceDropDownChange;
            }
            else
            {
                SoundDevices.AddOption("Not Available", null);
                SoundDevices.OnValueChange = null;
            }
        }

        void CreateLanguageDropOptions()
        {
            foreach (Language language in (Language[]) Enum.GetValues(typeof(Language)))
            {
                CurrentLanguage.AddOption(language.ToString(), language);
            }
            CurrentLanguage.ActiveValue = GlobalStats.Language;
            CurrentLanguage.OnValueChange = OnLanguageDropDownChange;
        }

        void OnAudioDeviceDropDownChange(MMDevice newDevice)
        {
            newDevice ??= GameAudio.Devices.DefaultDevice;

            GameAudio.Devices.SetUserPreference(newDevice);
            GameAudio.Reload(newDevice);

            GameAudio.SmallServo();
            GameAudio.TacticalPause();
        }

        void OnLanguageDropDownChange(Language newLanguage)
        {
            if (GlobalStats.Language != newLanguage)
            {
                GlobalStats.Language = newLanguage;
                ResourceManager.LoadLanguage(newLanguage);
                ToolTip.Clear();
                Fonts.LoadFonts(ResourceManager.RootContent, newLanguage);
                LoadContent(); // reload the options screen to update the text
            }
        }

        public override void LoadContent()
        {
            base.LoadContent();
            InitScreen();
        }

        void ApplyOptions()
        {
            try
            {
                GameAudio.ConfigureAudioSettings(GlobalStats.MusicVolume, GlobalStats.EffectsVolume);
                New.ApplyChanges();

                if (Original.Equals(New))
                {
                    AcceptChanges(); // auto-accept
                }
                else
                {
                    ScreenManager.AddScreen(new MessageBoxScreen(this, Localizer.Token(GameText.KeepChangesRevertingIn), 10f)
                    {
                        Accepted = () => RunOnNextFrame(AcceptChanges),
                        Cancelled = () => RunOnNextFrame(CancelChanges)
                    });
                }
            }
            catch (Exception e)
            {
                Log.Error(e, "ApplyOptions failed");
                RunOnNextFrame(CancelChanges);
            }
        }

        void AcceptChanges()
        {
            Original = New.GetClone(); // accepted!
            GlobalStats.SaveSettings();

            EffectsVolumeSlider.RelativeValue       = GlobalStats.EffectsVolume;
            MusicVolumeSlider.RelativeValue         = GlobalStats.MusicVolume;
            EffectsInfluenceNodeAlpha.RelativeValue = GlobalStats.InfluenceNodeAlpha;
        }

        void CancelChanges()
        {
            New = Original.GetClone(); // back to default!
            New.ApplyChanges();
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            if (Fade) ScreenManager.FadeBackBufferToBlack(TransitionAlpha * 2 / 3);
            base.Draw(batch, elapsed);
        }

        public override void ExitScreen()
        {
            GlobalStats.SaveSettings();
            base.ExitScreen();
        }

        public override bool HandleInput(InputState input)
        {
            if (base.HandleInput(input))
            {
                GameAudio.ConfigureAudioSettings(GlobalStats.MusicVolume, GlobalStats.EffectsVolume);
                return true;
            }
            return false;
        }

        public void SetEffectsVolume(float volume)
        {
            if (GlobalStats.EffectsVolume != volume)
                EffectSound.PlaySfxAsync("sd_weapon_bigcannon_01", emitter: null, replayTimeout: 0.5f);

            GlobalStats.EffectsVolume = volume;
        }
    }
}
