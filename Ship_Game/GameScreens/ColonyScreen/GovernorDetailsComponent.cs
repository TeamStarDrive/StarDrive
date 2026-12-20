using System;
using System.Linq;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using SDGraphics;
using SDUtils;
using Ship_Game.AI;
using Ship_Game.AI.Budget;
using Ship_Game.Audio;
using Ship_Game.Ships;
using Ship_Game.SpriteSystem;
using Vector2 = SDGraphics.Vector2;
using Rectangle = SDGraphics.Rectangle;
using System.Collections.Generic;

namespace Ship_Game
{
    public class GovernorDetailsComponent : UIElementContainer
    {
        public const int MinHeight = 210; // fits the defense tab's garrison controls above its troop buttons
        private readonly GameScreen Screen;
        private readonly UniverseScreen Universe;
        private readonly SubTexture PortraitShine = ResourceManager.Texture("Portraits/portrait_shine");
        private Planet Planet;
        Empire Player => Planet.Universe.Player;
        private DrawableSprite PortraitSprite;
        private UIPanel Portrait;
        UIPanel BluePrintsIcon;
        private UILabel WorldType, WorldDescription;
        DropOptions<Planet.ColonyType> ColonyTypeList;
        private UICheckBox GovOrbitals, AutoTroops, GovNoScrap, Quarantine, ManualOrbitals, GovGround, SpecializedTradeHub, Prioritized;
        private UICheckBox OverrideCiv, OverrideGrd, OverrideSpc;
        private FloatSlider Garrison;
        private FloatSlider ManualPlatforms;
        private FloatSlider ManualShipyards;
        private FloatSlider ManualStations;
        private Submenu Tabs;

        UIButton BuildCapital; // Visible when the original capital is lost and there is an option to build it on a sustitude planet
        UIButton LaunchAllTroops;
        UIButton LaunchSingleTroop;
        UIButton CallTroops;
        UIButton ApplyGarrisonToAll;
        UIButton ApplyDefenseToAll;
        float PlatformsRowY, ShipyardsRowY; // orbital rows while the governor manages orbitals
        UIButton BuildPlatform;
        UIButton BuildStation;
        UIButton BuildShipyard;
        UIButton EditBlueprints, ClearBlueprints, CreateBlueprints, LoadBlueprints;
        private float ButtonUpdateTimer;   // updates buttons once per second
        UILabel PlatformsText;
        UILabel StationsText;
        UILabel ShipyardsText;
        UILabel NoGovernor;
        UILabel ColonyRank;
        UILabel BudgetSum;
        UILabel BudgetPercent;
        UILabel NoGovernorCivExpense;
        UILabel NoGovernorGrdExpense;
        UILabel NoGovernorSpcExpense;
        UILabel BudgetLimitReached;


        private readonly Graphics.Font Font14 = Fonts.Arial14Bold;
        private readonly Graphics.Font Font12 = Fonts.Arial12Bold;
        private readonly Graphics.Font Font10 = Fonts.Arial10;
        private readonly Graphics.Font Font8  = Fonts.Arial8Bold;
        private Graphics.Font Font;
        private Graphics.Font FontBig;
        private bool OverrideCivBudget, OverrideGrdBudget, OverrideSpcBudget;
        private bool BudgetLimitWarningVisible;

        Rectangle CivBudgetRect;
        Rectangle GrdBudgetRect;
        Rectangle SpcBudgetRect;
        Rectangle CivBudgetIconRect;
        Rectangle GrdBudgetIconRect;
        Rectangle SpcBudgetIconRect;
        ProgressBar CivBudgetBar;
        ProgressBar GrdBudgetBar;
        ProgressBar SpcBudgetBar;
        UITextEntry ManualCivBudget;
        UITextEntry ManualGrdBudget;
        UITextEntry ManualSpcBudget;

        UILabel ColonyBlueprints, BlueprintsCompletionLbl, BlueprintsAchiveable, BlueprintsName,
            BlueprintsExclusive, BlueprintsLink, BlueprintsGovChange, Blueprintsoverview, BlueprintsEnableGov;
        ProgressBar BlueprintsCompletion;


        bool GovernorOn      => Planet.GovernorOn;
        bool GovernorOff     => Planet.GovernorOff;
        bool GovernorTabView => Tabs.SelectedIndex == 0;
        bool DefenseTabView  => Tabs.SelectedIndex == 1;
        bool BudgetTabView   => Tabs.SelectedIndex == 2;
        bool BlueprintsTabView => Tabs.SelectedIndex == 3;

        public int CurrentTabIndex => Tabs.SelectedIndex;

        public GovernorDetailsComponent(GameScreen screen, UniverseScreen universe,  Planet p, in RectF rect, int selectedIndex = 0) : base(rect)
        {
            Screen = screen;
            Universe = universe;
            SetPlanetDetails(p, rect, selectedIndex);
        }

        public void SetPlanetDetails(Planet p, in RectF rect, int selectedIndex = 0)
        {
            Log.Assert(p != null, "GovernorDetailsComponent Planet cannot be null");
            if (Planet == p || p == null)
                return;

            Planet = p;
            RemoveAll(); // delete all components

            Font    = Font12;
            FontBig = Font14;
            if      (Screen.Width < 1600) { Font = Font8; FontBig = Font10; }
            else if (Screen.Width < 1920) { Font = Font10; FontBig = Font12; }

            // NOTE: Using RootContent here to avoid lag from resource unloading and reloading
            PortraitSprite = DrawableSprite.SubTex(ResourceManager.RootContent, $"Portraits/{Planet.Owner.data.PortraitName}");

            Portrait         = Add(new UIPanel(PortraitSprite));
            BluePrintsIcon   = Add(new UIPanel(ResourceManager.Texture("NewUI/blueprints")));
            WorldType        = Add(new UILabel(Planet.WorldType, FontBig));
            WorldDescription = Add(new UILabel(Font12));
            ColonyBlueprints = Add(new UILabel(GameText.ColonyBlueprintsTitle, FontBig, Color.Wheat));
            BlueprintsName   = Add(new UILabel("", FontBig, Color.Gold));
            BlueprintsCompletionLbl = Add(new UILabel(GameText.Completion, Font, Color.Wheat));
            BlueprintsAchiveable    = Add(new UILabel(GameText.Achievable, Font, Color.Gray));
            BlueprintsGovChange     = Add(new UILabel(GameText.GovernorChangedTo, Font, Color.Gray));
            BlueprintsExclusive     = Add(new UILabel("", Font, Color.LightGreen));
            BlueprintsLink          = Add(new UILabel("", Font, Color.Wheat));
            Blueprintsoverview    = Add(new UILabel("", Font, Color.Wheat));
            BlueprintsEnableGov     = Add(new UILabel("", Font, Color.Gold));

            GovOrbitals    = Add(new UICheckBox(() => Planet.GovOrbitals, Font, title:GameText.GovernorManagesOrbitals, tooltip:GameText.TheGovernorWillBuildStations));
            AutoTroops     = Add(new UICheckBox(() => Planet.AutoBuildTroops, Font, title:GameText.GovernorBuildsMilitia, tooltip:GameText.TheGovernorWillCreateA));
            GovNoScrap     = Add(new UICheckBox(() => Planet.DontScrapBuildings, Font, title:GameText.GovernorWillNotScrapBuildings, tooltip:GameText.NormallyGovernorsOperateWithinA));
            Quarantine     = Add(new UICheckBox(() => Planet.Quarantine, Font, title: GameText.QuarantinePlanet, tooltip: GameText.PreventGoodsTransportationInAnd));
            ManualOrbitals = Add(new UICheckBox(() => Planet.ManualOrbitals, Font, title: GameText.ManualOrbitalLimit, tooltip: GameText.OverrideGovernorDecisionsRegardingOrbital));
            GovGround      = Add(new UICheckBox(() => Planet.GovGroundDefense, Font, title: GameText.GovernorManagesGroundDefense, tooltip: GameText.TheGovernorWillManageGround));
            OverrideCiv    = Add(new UICheckBox(() => OverrideCivBudget, Font, title: GameText.Override, tooltip: GameText.OverrideThisBudgetAndSet));
            OverrideGrd    = Add(new UICheckBox(() => OverrideGrdBudget, Font, title: GameText.Override, tooltip: GameText.OverrideThisBudgetAndSet));
            OverrideSpc    = Add(new UICheckBox(() => OverrideSpcBudget, Font, title: GameText.Override, tooltip: GameText.OverrideThisBudgetAndSet));
            Prioritized    = Add(new UICheckBox(() => Planet.PrioritizedPort, Font, title: GameText.PrioritizedPort, tooltip: GameText.PrioritizedPortTip));

            SpecializedTradeHub = Add(new UICheckBox(() => p.SpecializedTradeHub, Font, title: GameText.SpecializedTradeHub, tooltip: GameText.SpecializedTradeHubTip));
            SpecializedTradeHub.OnChange = cb => { Planet.SetSpecializedTradeHub(cb.Checked); };
            SpecializedTradeHub.TextColor = Quarantine.TextColor = Prioritized.TextColor = Color.Gray;
            Quarantine.CheckedTextColor = Color.Red;
            AutoTroops.CheckedTextColor = Color.Red;
            Prioritized.CheckedTextColor = Color.Purple;

            Garrison        = Slider(200, 200, 160, 40, GameText.GarrisonSize, 0, 25,Planet.GarrisonSize);
            ManualPlatforms = Slider(200, 200, 120, 40, "", 0, 15, Planet.WantedPlatforms);
            ManualShipyards = Slider(200, 200, 120, 40, "", 0, 3, Planet.WantedShipyards);
            ManualStations  = Slider(200, 200, 120, 40, "", 0, 9, Planet.WantedStations);

            Garrison.Tip        = GameText.GarrisonSizeEnsuresANumber;
            ManualPlatforms.Tip = GameText.ManuallyAdjustTheNumberOf;
            ManualShipyards.Tip = GameText.ManuallyAdjustTheNumberOf2;
            ManualStations.Tip  = GameText.ManuallyAdjustTheNumberOf3;

            // Dropdowns will go on top of everything else
            ColonyTypeList = Add(new DropOptions<Planet.ColonyType>(100, 18));
            ColonyTypeList.AddOption(option:"--", Planet.ColonyType.Colony);
            ColonyTypeList.AddOption(option:GameText.Core, Planet.ColonyType.Core);
            ColonyTypeList.AddOption(option:GameText.Industrial, Planet.ColonyType.Industrial);
            ColonyTypeList.AddOption(option:GameText.Agricultural, Planet.ColonyType.Agricultural);
            ColonyTypeList.AddOption(option:GameText.Research, Planet.ColonyType.Research);
            ColonyTypeList.AddOption(option:GameText.Military, Planet.ColonyType.Military);
            ColonyTypeList.AddOption(option:GameText.TradeHub, Planet.ColonyType.TradeHub);
            ColonyTypeList.ActiveValue = Planet.CType;
            ColonyTypeList.OnValueChange = OnColonyTypeChanged;

            CreateBlueprints = Button(ButtonStyle.Medium, GameText.BlueprintsSnapshot, OnCreateBlueprintsClicked);
            EditBlueprints   = Button(ButtonStyle.Small, GameText.Edit, OnEditblueprintsClicked);
            ClearBlueprints  = Button(ButtonStyle.Small, GameText.Clear, OnClearBlueprintsClicked);
            LoadBlueprints   = Button(ButtonStyle.Small, GameText.Load, OnLoadBlueprintsClicked);
            CreateBlueprints.Tooltip = GameText.BlueprintsSnapshotTip;
            EditBlueprints.Tooltip   = GameText.EditBluprintsTip;
            ClearBlueprints.Tooltip  = GameText.ClearBluprintsTip;
            LoadBlueprints.Tooltip   = GameText.UploadBluprintsTip;

            ButtonUpdateTimer    = 1;
            BuildCapital         = Button(ButtonStyle.BigDip, GameText.ButtonBuildCapitalName, OnBuildCapitalClicked);
            BuildCapital.Tooltip = GameText.ButtonBuildCapitalTip;

            LaunchAllTroops   = Button(ButtonStyle.Default, GameText.LaunchAllTroops, OnLaunchTroopsClicked);
            LaunchSingleTroop = Button(ButtonStyle.Default, GameText.LaunchOneTroop, OnLaunchSingleTroopClicked);
            CallTroops        = Button(ButtonStyle.Default, GameText.CallTroops, OnSendTroopsClicked);

            LaunchAllTroops.Tooltip   = GameText.LaunchToSpaceAllTroops;
            LaunchSingleTroop.Tooltip = GameText.LaunchASingleRandomTroop;
            CallTroops.Tooltip        = GameText.RebaseASingleTroopFrom;

            ApplyGarrisonToAll         = Button(ButtonStyle.Military, GameText.ApplyToAllColonies, OnApplyGarrisonToAllClicked);
            ApplyGarrisonToAll.Tooltip = GameText.ApplyGarrisonToAllColoniesTip;
            ApplyDefenseToAll          = Button(ButtonStyle.Military, GameText.ApplyToAllColonies, OnApplyDefenseToAllClicked);
            ApplyDefenseToAll.Tooltip  = GameText.ApplyDefenseToAllColoniesTip;

            BuildShipyard = Button(ButtonStyle.Medium, GameText.BuildShipyard, OnBuildShipyardClick);
            BuildStation  = Button(ButtonStyle.Medium, GameText.BuildStation, OnBuildStationClick);
            BuildPlatform = Button(ButtonStyle.Medium, GameText.BuildPlatform, OnBuildPlatformClick);

            BuildShipyard.Tooltip = GameText.BuildAShipyardOrbitingThis;
            BuildStation.Tooltip  = GameText.BuildAStationTheStrongest;
            BuildPlatform.Tooltip = GameText.BuildAPlatformTheStrongest;

            PlatformsText      = Add(new UILabel(" "));
            ShipyardsText      = Add(new UILabel(" "));
            StationsText       = Add(new UILabel(" "));
            NoGovernor         = Add(new UILabel(GameText.NoGovernor, Font, Color.Gray));
            ColonyRank         = Add(new UILabel(" ", Font, Color.LightGreen));
            BudgetLimitReached = Add(new UILabel(GameText.BudgetLimitReached, FontBig, Color.Red));

            CivBudgetRect     = new Rectangle((int)X + 57, (int)Y + 40, (int)(Width*0.33f), 20);
            GrdBudgetRect     = new Rectangle((int)X + 57, (int)Y + 70, (int)(Width*0.33f), 20);
            SpcBudgetRect     = new Rectangle((int)X + 57, (int)Y + 100, (int)(Width*0.33f), 20);
            CivBudgetIconRect = new Rectangle((int)X + 5, (int)Y + 38, 47, 23);
            GrdBudgetIconRect = new Rectangle((int)X + 5, (int)Y + 68, 47, 23);
            SpcBudgetIconRect = new Rectangle((int)X + 5, (int)Y + 96, 47, 23);

            CivBudgetBar = new ProgressBar(CivBudgetRect);
            GrdBudgetBar = new ProgressBar(GrdBudgetRect);
            SpcBudgetBar = new ProgressBar(SpcBudgetRect);

            Rectangle completionRect = new((int)X + 100, (int)Y + 70, (int)(Width * 0.5f), 30);
            BlueprintsCompletion = new ProgressBar(completionRect, 0, 0)
            { DrawPercentage = true, color = "green" };

            CivBudgetBar.Fraction10Values = true;
            GrdBudgetBar.Fraction10Values = true;
            SpcBudgetBar.Fraction10Values = true;
            CivBudgetBar.color = "green";
            SpcBudgetBar.color = "blue";

            ManualCivBudget = Add(new UITextEntry(Planet.ManualCivilianBudget.String(2)));
            ManualGrdBudget = Add(new UITextEntry(Planet.ManualGrdDefBudget.String(2)));
            ManualSpcBudget = Add(new UITextEntry(Planet.ManualSpcDefBudget.String(2)));
            ManualCivBudget.Color = Color.MediumSeaGreen;
            ManualSpcBudget.Color = Color.SteelBlue;

            ManualCivBudget.AutoCaptureOnHover = true;
            ManualGrdBudget.AutoCaptureOnHover = true;
            ManualSpcBudget.AutoCaptureOnHover = true;
            ManualCivBudget.Font          = ManualGrdBudget.Font          = ManualSpcBudget.Font          = Font;
            ManualCivBudget.MaxCharacters = ManualGrdBudget.MaxCharacters = ManualSpcBudget.MaxCharacters = 6;
            ManualCivBudget.AllowPeriod   = ManualGrdBudget.AllowPeriod   = ManualSpcBudget.AllowPeriod   = true;

            BudgetSum     = Add(new UILabel(" ", FontBig, Color.White));
            BudgetPercent = Add(new UILabel(" ", FontBig, Color.White));

            NoGovernorCivExpense = Add(new UILabel(" ", FontBig, Color.MediumSeaGreen));
            NoGovernorGrdExpense = Add(new UILabel(" ", FontBig, Color.DarkOrange));
            NoGovernorSpcExpense = Add(new UILabel(" ", FontBig, Color.SteelBlue));

            Tabs = Add(new Submenu(rect, new LocalizedText[]
            {
                GameText.Governor, GameText.Defense2, GameText.Budget, "Blueprints"
            }));

            if (selectedIndex < Tabs.NumTabs)
                Tabs.SelectedIndex = selectedIndex;

            base.PerformLayout();
        }

        Color BlueprintsColor => Planet.HasBlueprints ? BlueprintsScreen.GetBlueprintsIconColor(Planet.Blueprints.ColonyType) : Color.White;

        public override void PerformLayout()
        {
            float aspect  = PortraitSprite.Size.X / PortraitSprite.Size.Y;
            float height  = (float)Math.Round(Height * 0.6f);
            Portrait.Size = new Vector2((float)Math.Round(aspect*height), height);
            Portrait.Pos  = new Vector2(X + 10, Y + 30);
            BluePrintsIcon.Size = new Vector2(40, 40);
            BluePrintsIcon.Pos  = Portrait.Pos;
            BluePrintsIcon.Color = BlueprintsName.Color = BlueprintsColor;

            WorldType.Pos           = new Vector2(Portrait.Right + 10, Portrait.Y);
            ColonyTypeList.Pos      = new Vector2(WorldType.X, Portrait.Y + 21);
            WorldDescription.Pos    = new Vector2(WorldType.X, Portrait.Y + 40);
            WorldDescription.Text   = GetParsedDescription();
            ColonyBlueprints.Pos    = new Vector2(X + 10, Y + 40);
            ColonyBlueprints.Text   = ColonyBlueprints.Text.Text + ":";
            BlueprintsName.Pos      = new Vector2(X + 15 + FontBig.MeasureString(ColonyBlueprints.Text).X, Y + 40);
            BlueprintsGovChange.Pos = new Vector2(X + 10, Y + 100);
            BlueprintsExclusive.Pos = new Vector2(X + 10, Y + 130);
            BlueprintsLink.Pos      = new Vector2(X + 10, Y + 160);
            Blueprintsoverview.Pos  = ColonyBlueprints.Pos;
            Blueprintsoverview.Text = GetParsedBlueprintsOverview();
            BlueprintsEnableGov.Text = Font.ParseText(Localizer.Token(GameText.BluePrintsEnableGovernorToLoad), BlueprintsTextWidth);
            int enableGovLines = BlueprintsEnableGov.Text.Text.Split('\n').Length;
            // its last line where its one line was, ending above the buttons
            BlueprintsEnableGov.Pos  = new Vector2(X + 10, Bottom - 60 - (enableGovLines - 1) * Font.LineSpacing);

            CreateBlueprints.Pos   = new Vector2(X+ 10,  Y+ Height - 30);
            EditBlueprints.Pos     = new Vector2(X + Width - 240, CreateBlueprints.Y);
            ClearBlueprints.Pos    = new Vector2(X + Width - 160, CreateBlueprints.Y);
            LoadBlueprints.Pos     = new Vector2(X + Width - 80, CreateBlueprints.Y); 

            BlueprintsAchiveable.Pos        = new Vector2(X+110 + Width*0.5f, Y + 70);
            BlueprintsAchiveable.Tooltip    = GameText.AchievableTip;
            BlueprintsCompletionLbl.Pos     = new Vector2(X + 10, Y + 70);
            BlueprintsCompletionLbl.Tooltip = GameText.CompletionTip;

            BudgetLimitReached.Pos = new Vector2(ColonyTypeList.Right + 10, ColonyTypeList.Pos.Y);

            SpecializedTradeHub.Pos = new Vector2(Portrait.X, Bottom - 20);
            GovNoScrap.Pos          = new Vector2(TopRight.X - 250, SpecializedTradeHub.Pos.Y);
            BuildCapital.Pos        = new Vector2(ColonyTypeList.Right + 50, SpecializedTradeHub.Pos.Y - 35);
            Quarantine.Pos          = new Vector2(Portrait.X, SpecializedTradeHub.Pos.Y - 35);
            Prioritized.Pos         = new Vector2(Portrait.X, SpecializedTradeHub.Pos.Y - 17);

            AutoTroops.Pos        = new Vector2(TopLeft.X + 10, Y + 30);
            Garrison.Pos          = new Vector2(TopLeft.X + 20, Y + 50);
            ApplyGarrisonToAll.Pos = new Vector2(TopLeft.X + 10, Y + 95);
            CallTroops.Pos        = new Vector2(TopLeft.X + 10, Bottom - 30);
            LaunchSingleTroop.Pos = new Vector2(TopLeft.X + 10, Bottom - 58);
            LaunchAllTroops.Pos   = new Vector2(TopLeft.X + 10, Bottom - 86);
            ColonyRank.Pos        = new Vector2(TopLeft.X + 200, Y + 30);
            NoGovernor.Pos        = ColonyRank.Pos;
            GovGround.Pos         = new Vector2(TopLeft.X + 200, Y + 50);
            GovOrbitals.Pos       = new Vector2(TopLeft.X + 200, Y + 70);
            ApplyDefenseToAll.Pos = new Vector2(TopLeft.X + 200, Y + 95);
            BuildPlatform.Pos     = new Vector2(TopLeft.X + 200, Bottom - 86);
            BuildShipyard.Pos     = new Vector2(TopLeft.X + 200, Bottom - 58);
            BuildStation.Pos      = new Vector2(TopLeft.X + 200, Bottom - 30);
            ManualOrbitals.Pos    = new Vector2(TopLeft.X + 200, Math.Max(BuildPlatform.Y - 15, ApplyDefenseToAll.Bottom + 2));
            PlatformsRowY         = Math.Max(BuildPlatform.Y, ManualOrbitals.Bottom + 2);
            ShipyardsRowY         = (PlatformsRowY + BuildStation.Y) / 2;
            Vector2 manualOffset  = new Vector2(125, -15);
            ManualPlatforms.Pos   = new Vector2(BuildPlatform.X, PlatformsRowY) + manualOffset;
            ManualShipyards.Pos   = new Vector2(BuildShipyard.X, ShipyardsRowY) + manualOffset;
            ManualStations.Pos    = BuildStation.Pos + manualOffset;

            BudgetSum.Pos         = new Vector2(TopLeft.X + 8, Y + 130);
            BudgetPercent.Pos     = new Vector2(TopLeft.X + CivBudgetRect.Width + 15, Y + 130);
            OverrideCiv.Pos       = new Vector2(CivBudgetRect.X + CivBudgetRect.Width + 10, CivBudgetRect.Y + 2);
            OverrideGrd.Pos       = new Vector2(GrdBudgetRect.X + GrdBudgetRect.Width + 10, GrdBudgetRect.Y + 2);
            OverrideSpc.Pos       = new Vector2(SpcBudgetRect.X + SpcBudgetRect.Width + 10, SpcBudgetRect.Y + 2);
            ManualCivBudget.Pos   = new Vector2(OverrideCiv.X + OverrideCiv.Width + 20, OverrideCiv.Y);
            ManualGrdBudget.Pos   = new Vector2(OverrideGrd.X + OverrideGrd.Width + 20, OverrideGrd.Y);
            ManualSpcBudget.Pos   = new Vector2(OverrideSpc.X + OverrideSpc.Width + 20, OverrideSpc.Y);

            NoGovernorCivExpense.Pos = new Vector2(TopLeft.X + 60, Y + 40);
            NoGovernorGrdExpense.Pos = new Vector2(TopLeft.X + 60, Y + 70);
            NoGovernorSpcExpense.Pos = new Vector2(TopLeft.X + 60, Y + 100);

            OverrideCivBudget = Planet.ManualCivilianBudget.Greater(0);
            OverrideGrdBudget = Planet.ManualGrdDefBudget.Greater(0);
            OverrideSpcBudget = Planet.ManualSpcDefBudget.Greater(0);

            GovOrbitals.OnChange = cb =>
            {
                if (cb.Checked)
                {
                    UpdateOrbitalTextPos();
                    UpdateGovOrbitalStats();
                }
            };

            OverrideCiv.OnChange = cb =>
            {
                Planet.SetManualCivBudget(cb.Checked ? Planet.Budget.CivilianAlloc : 0);
            };

            OverrideGrd.OnChange = cb =>
            {
                Planet.SetManualGroundDefBudget(cb.Checked ? Planet.Budget.GrdDefAlloc : 0);
            };

            OverrideSpc.OnChange = cb =>
            {
                Planet.SetManualSpaceDefBudget(cb.Checked ? Planet.Budget.SpcDefAlloc : 0);
            };

            Prioritized.OnChange = cb =>
            {
                Universe.RunOnSimThread(() =>
                {
                    Planet.SetPrioritizedPort(cb.Checked);
                });
            };

            UpdateButtons();
            UpdateGovOrbitalStats();
            UpdateBudgets();
            UpdateBlueprintsStats();
            UpdateBlueprintsChanged();
            base.PerformLayout(); // update all the sub-elements, like checkbox rects
        }

        string GetParsedDescription()
        {
            float maxWidth = Right - 10 - WorldType.X;
            return Font.ParseText(Planet.ColonyTypeInfoText, maxWidth);
        }

        // the width text in the blueprints tab wraps to, 10 in from each side of the panel
        float BlueprintsTextWidth => Width - 20;

        string GetParsedBlueprintsOverview()
        {
            return Font.ParseText(Localizer.Token(GameText.BluePrintsOverView), BlueprintsTextWidth);
        }

        /// <summary>The blueprints tab's wrapped texts, for tests</summary>
        public UILabel[] BlueprintsWrappedTexts => new[] { Blueprintsoverview, BlueprintsEnableGov };

        void OnColonyTypeChanged(Planet.ColonyType type)
        {
            Planet.CType = type;
            WorldType.Text = Planet.WorldType;
            WorldDescription.Text = GetParsedDescription();
            if (type is Planet.ColonyType.Colony or Planet.ColonyType.TradeHub)
            {
                Planet.RemoveBlueprints();
                Planet.SetSpecializedTradeHub(false);
            }
        }

        public void OnBlueprintsChanged(BlueprintsTemplate template)
        {
            Planet.DontScrapBuildings = false;
            Planet.SetSpecializedTradeHub(false);
            Planet.AddBlueprints(template, Player);
            ColonyTypeList.ActiveValue = Planet.CType;
            OnColonyTypeChanged(Planet.CType);
            BlueprintsName.Text = template.Name;
            UpdateBlueprintsChanged();
        }

        void UpdateBlueprintsChanged()
        {
            BlueprintsName.Color = BluePrintsIcon.Color = BlueprintsColor;
            BlueprintsName.Text = Planet.HasBlueprints ? Planet.Blueprints.Name : "";
            BlueprintsGovChange.Text = Planet.HasBlueprints && Planet.Blueprints.ColonyType != Planet.ColonyType.Colony
                ? BlueprintsGovChange.Text = $"{Localizer.Token(GameText.GovernorChangedTo)} {Planet.Blueprints.ColonyType}"
                : BlueprintsGovChange.Text = "";


            BlueprintsExclusive.Text = Planet.HasBlueprints && Planet.Blueprints.Exclusive ? GameText.ExclusiveBlueprints : "";
            BlueprintsLink.Text = Planet.HasBlueprints ? $"{Localizer.Token(GameText.LinkedBlueprints)} {Planet.Blueprints.LinkedBlueprintsName}" : "";
        }

        public override void Update(float fixedDeltaTime)
        {
            if (Planet.Owner != null)
            {
                WorldDescription.Visible   = GovernorTabView && Planet.OwnerIsPlayer;
                ColonyTypeList.Visible     = GovernorTabView && Planet.OwnerIsPlayer;
                Portrait.Visible           = GovernorTabView;
                BluePrintsIcon.Visible     = Portrait.Visible && Planet.HasBlueprints;
                WorldType.Visible          = GovernorTabView;
                Quarantine.Visible         = GovernorTabView && Planet.OwnerIsPlayer;
                Prioritized.Visible        = Quarantine.Visible && Planet.HasSpacePort;
                BudgetLimitReached.Visible = ColonyTypeList.Visible && GovernorOn && Planet.CType != Planet.ColonyType.TradeHub && !Planet.SpecializedTradeHub && BudgetLimitWarningVisible;
                BudgetLimitReached.Color   = Screen.CurrentFlashColorRed;
                BuildCapital.Visible = true;
                BuildCapital.Visible       = GovernorTabView 
                                             && Planet.OwnerIsPlayer 
                                             && !Planet.Owner.GetPlanets().Any(p => p.IsHomeworld);
                SpecializedTradeHub.Visible = Quarantine.Visible && GovernorOn && Planet.CType != Planet.ColonyType.TradeHub && !Planet.HasBlueprints;
                SpecializedTradeHub.CheckedTextColor = Portrait.Border;

                // Not for trade hubs, which do not build structures anyway
                GovNoScrap.Visible = GovernorTabView 
                    && Planet.CType != Planet.ColonyType.TradeHub 
                    && GovernorOn 
                    && Planet.OwnerIsPlayer 
                    && !Planet.SpecializedTradeHub
                    && !Planet.HasBlueprints;

                int numTroopsCanLaunch    = DefenseTabView ? Planet.NumTroopsCanLaunchFor(Planet.Universe.Player) : 0;
                Planet.GarrisonSize       = (int)Math.Round(Garrison.AbsoluteValue);
                if (Planet.GarrisonSize == 0 && Planet.AutoBuildTroops)
                {
                    Planet planet = Planet;
                    Universe.RunOnSimThread(() => planet.AutoBuildTroops = false);
                }

                CallTroops.Visible        = DefenseTabView && Planet.OwnerIsPlayer;
                LaunchSingleTroop.Visible = CallTroops.Visible && numTroopsCanLaunch > 0;
                LaunchAllTroops.Visible   = CallTroops.Visible && numTroopsCanLaunch > 1;
                Garrison.Visible          = DefenseTabView && Planet.OwnerIsPlayer;
                AutoTroops.Visible        = Garrison.Visible;
                ApplyGarrisonToAll.Visible = Garrison.Visible && Player.NumPlanets > 1;
                GovOrbitals.Visible       = Garrison.Visible && GovernorOn;
                GovGround.Visible         = GovOrbitals.Visible;
                ApplyDefenseToAll.Visible = GovOrbitals.Visible && Player.NumPlanets > 1;
                BuildPlatform.Visible     = DefenseTabView && Planet.OwnerIsPlayer && (!Planet.GovOrbitals || GovernorOff);
                BuildShipyard.Visible     = BuildPlatform.Visible;
                BuildStation.Visible      = BuildPlatform.Visible;
                PlatformsText.Visible     = DefenseTabView;
                ShipyardsText.Visible     = DefenseTabView;
                StationsText.Visible      = DefenseTabView;
                NoGovernor.Visible        = DefenseTabView && GovernorOff;
                ManualOrbitals.Visible    = DefenseTabView && Planet.GovOrbitals && GovernorOn;
                ColonyRank.Visible        = DefenseTabView && GovernorOn;
                ManualPlatforms.Visible   = DefenseTabView && Planet.ManualOrbitals && Planet.GovOrbitals && GovernorOn;
                ManualShipyards.Visible   = ManualPlatforms.Visible;
                ManualStations.Visible    = ManualPlatforms.Visible;
                GovOrbitals.TextColor     = Planet.GovOrbitals        ? Color.White : Color.Gray;
                GovGround.TextColor       = Planet.GovGroundDefense   ? Color.White : Color.Gray;
                ManualOrbitals.TextColor  = Planet.ManualOrbitals     ? Color.White : Color.Gray;
                AutoTroops.Locked         = Planet.GarrisonSize == 0;
                GovNoScrap.TextColor      = Planet.DontScrapBuildings ? Color.White : Color.Gray;
                OverrideCiv.TextColor     = OverrideCivBudget ? Color.White : Color.Gray;
                OverrideGrd.TextColor     = OverrideGrdBudget ? Color.White : Color.Gray;
                OverrideSpc.TextColor     = OverrideSpcBudget ? Color.White : Color.Gray;

                if (ManualOrbitals.Visible && Planet.ManualOrbitals)
                {
                    Planet.SetWantedPlatforms((byte)ManualPlatforms.AbsoluteValue);
                    Planet.SetWantedShipyards((byte)ManualShipyards.AbsoluteValue);
                    Planet.SetWantedStations((byte)ManualStations.AbsoluteValue);
                }
                else
                {
                    ManualPlatforms.AbsoluteValue = Planet.WantedPlatforms;
                    ManualShipyards.AbsoluteValue = Planet.WantedShipyards;
                    ManualStations.AbsoluteValue  = Planet.WantedStations;
                }

                BudgetSum.Visible       = BudgetTabView;
                BudgetPercent.Visible   = BudgetTabView && GovernorOn;
                OverrideCiv.Visible     = BudgetTabView && GovernorOn && Planet.OwnerIsPlayer && Planet.CType is not Planet.ColonyType.TradeHub && !Planet.SpecializedTradeHub;
                OverrideGrd.Visible     = OverrideCiv.Visible;
                OverrideSpc.Visible     = OverrideCiv.Visible;
                ManualCivBudget.Visible = OverrideCiv.Visible && OverrideCiv.Checked;
                ManualGrdBudget.Visible = OverrideGrd.Visible && OverrideGrd.Checked;
                ManualSpcBudget.Visible = OverrideSpc.Visible && OverrideSpc.Checked;

                NoGovernorCivExpense.Visible = BudgetTabView && !OverrideCiv.Visible;
                NoGovernorGrdExpense.Visible = NoGovernorCivExpense.Visible;
                NoGovernorSpcExpense.Visible = NoGovernorCivExpense.Visible;

                CreateBlueprints.Visible = BlueprintsTabView && Planet.OwnerIsPlayer;
                LoadBlueprints.Visible   = CreateBlueprints.Visible && GovernorOn && Planet.CType != Planet.ColonyType.TradeHub;
                EditBlueprints.Visible   = CreateBlueprints.Visible && Planet.HasBlueprints;
                ClearBlueprints.Visible  = EditBlueprints.Visible;
                BlueprintsName.Visible   = EditBlueprints.Visible;
                ColonyBlueprints.Visible = LoadBlueprints.Visible && Planet.HasBlueprints;
                BlueprintsCompletionLbl.Visible = EditBlueprints.Visible;
                BlueprintsAchiveable.Visible    = EditBlueprints.Visible && !Planet.Blueprints.SkipUnresearched
                                                  && Planet.Blueprints.PercentAchievable < 100;
                BlueprintsGovChange.Visible = EditBlueprints.Visible && BlueprintsGovChange.Text != "";
                BlueprintsExclusive.Visible = EditBlueprints.Visible && Planet.Blueprints.Exclusive;
                BlueprintsLink.Visible      = EditBlueprints.Visible && Planet.Blueprints.LinkedBlueprintsName != "";
                Blueprintsoverview.Visible  = CreateBlueprints.Visible && !Planet.HasBlueprints;
                BlueprintsEnableGov.Visible = Blueprintsoverview.Visible && GovernorOff;
            }

            UpdateButtonTimer(fixedDeltaTime);
            base.Update(fixedDeltaTime);
        }

        void UpdateButtonTimer(float elapsedTime)
        {
            ButtonUpdateTimer -= elapsedTime;
            if (ButtonUpdateTimer > 0f)
                return;

            ButtonUpdateTimer = 0.5f;
            UpdateButtons();
            UpdateGovOrbitalStats();
            UpdateBudgets();
            UpdateBlueprintsStats();
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            base.Draw(batch, elapsed);
            switch (Tabs.SelectedIndex)
            {
                case 0: DrawGovernorTab(batch);   break;
                case 1: DrawTroopsTab(batch);     break;
                case 2: DrawBudgetsTab(batch);    break;
                case 3: DrawBlueprintsTab(batch); break;
            }
        }

        void DrawGovernorTab(SpriteBatch batch)
        {
            // Governor portrait overlay stuff
            Portrait.Color = Planet.CType == Planet.ColonyType.Colony ? new Color(64, 64, 64) : Color.White;
            Color borderColor;
            switch (Planet.CType)
            {
                default:                             borderColor = Color.White; break;
                case Planet.ColonyType.TradeHub:     borderColor = Color.Yellow; break;
                case Planet.ColonyType.Colony:       borderColor = new Color(64, 64, 64); break;
                case Planet.ColonyType.Industrial:   borderColor = Color.Orange; break;
                case Planet.ColonyType.Agricultural: borderColor = Color.Green; break;
                case Planet.ColonyType.Research:     borderColor = Color.CornflowerBlue; break;
                case Planet.ColonyType.Military:     borderColor = Color.Red; break;
            }

            Portrait.Border = borderColor;
            batch.Draw(PortraitShine, Portrait.Rect);
        }

        void UpdateOrbitalTextPos()
        {
            if ((Planet.GovOrbitals || !Planet.OwnerIsPlayer) && GovernorOn)
            {
                PlatformsText.Pos = new Vector2(BuildPlatform.X, PlatformsRowY + 3);
                ShipyardsText.Pos = new Vector2(BuildShipyard.X, ShipyardsRowY + 3);
                StationsText.Pos  = new Vector2(BuildStation.X, BuildStation.Y + 3);
            }
            else
            {
                PlatformsText.Pos = new Vector2(BuildPlatform.X + BuildPlatform.Width + 20, BuildPlatform.Y + 3);
                ShipyardsText.Pos = new Vector2(BuildShipyard.X + BuildShipyard.Width + 20, BuildShipyard.Y + 3);
                StationsText.Pos  = new Vector2(BuildStation.X + BuildStation.Width + 20, BuildStation.Y + 3);
            }
        }

        void DrawTroopsTab(SpriteBatch batch)
        {
            var lineColor = new Color(118, 102, 67, 255);
            Vector2 top   = new Vector2(X + 190, Y + 30);
            Vector2 bot   = new Vector2(X + 190, Bottom - 5);

            UpdateOrbitalTextPos();
            batch.DrawLine(top, bot, lineColor);
        }

        void DrawBudgetsTab(SpriteBatch batch)
        {
            if (GovernorOn && Planet.CType is not Planet.ColonyType.TradeHub && !Planet.SpecializedTradeHub)
            {
                CivBudgetBar.Draw(batch);
                GrdBudgetBar.Draw(batch);
                SpcBudgetBar.Draw(batch);
            }

            batch.Draw(ResourceManager.Texture("NewUI/BudgetCiv"), CivBudgetIconRect);
            batch.Draw(ResourceManager.Texture("NewUI/BudgetGround"), GrdBudgetIconRect);
            batch.Draw(ResourceManager.Texture("NewUI/BudgetSpace"), SpcBudgetIconRect);
        }

        void DrawBlueprintsTab(SpriteBatch batch)
        {
            if (Planet.HasBlueprints) 
                BlueprintsCompletion.Draw(batch);
        }

        void OnSendTroopsClicked(UIButton b)
        {
            if (Planet.Universe.Player.GetTroopShipForRebase(out Ship troopShip, Planet.Position, Planet.Name))
            {
                GameAudio.EchoAffirmative();
                troopShip.AI.OrderRebase(Planet, true);
                UpdateButtons();
            }
            else
            {
                GameAudio.NegativeClick();
            }
        }

        void OnBuildCapitalClicked(UIButton b)
        {
            Planet.BuildCapitalHere();
        }

        void OnLoadBlueprintsClicked(UIButton b)
        {
            Screen.ScreenManager.AddScreen(new LoadBlueprintsToColonyScreen(Screen, this, Planet.Name));
        }

        void OnClearBlueprintsClicked(UIButton b)
        {
            Planet.RemoveBlueprints();
            BlueprintsName.Text = "";
        }

        void OnCreateBlueprintsClicked(UIButton b)
        {
            HashSet<string> potentialBuildings = Planet.TilesList.FilterSelect(t => t.BuildingOnTile 
                && t.Building.IsSuitableForBlueprints 
                && Player.IsBuildingUnlocked(t.Building.Name), t => t.Building.Name).ToHashSet();

            if (potentialBuildings.Count > 0)
            {
                BlueprintsTemplate template = new BlueprintsTemplate($"Snapshot of {Planet.Name}", false, "", potentialBuildings, Planet.CType);
                Screen.ScreenManager.AddScreen(new BlueprintsScreen(Universe, Player, template));
            }
        }

        void OnEditblueprintsClicked(UIButton b)
        {
            if (Planet.HasBlueprints && ResourceManager.TryGetBlueprints(Planet.Blueprints.Name, out BlueprintsTemplate template))
                Screen.ScreenManager.AddScreen(new BlueprintsScreen(Universe, Player, template, this));
        }

        void OnLaunchTroopsClicked(UIButton b)
        {
            bool play = false;
            foreach (PlanetGridSquare pgs in Planet.TilesList)
            {
                if (pgs.TroopsAreOnTile && pgs.LockOnOurTroop(us:Player, out Troop troop) && troop.CanLaunch)
                {
                    play = true;
                    troop.Launch(pgs);
                }
            }

            if (play)
            {
                GameAudio.TroopTakeOff();
                UpdateButtons();
            }
            else
                GameAudio.NegativeClick();
        }

        void OnLaunchSingleTroopClicked(UIButton b)
        {
            foreach (Troop troop in Planet.Troops.GetLaunchableTroops(Planet.Universe.Player))
            {
                if (troop.Launch() != null)
                {
                    GameAudio.TroopTakeOff();
                    UpdateButtons();
                    return;
                }
            }

            GameAudio.NegativeClick();
        }

        void OnApplyGarrisonToAllClicked(UIButton b)
        {
            int garrisonSize = Planet.GarrisonSize;
            bool autoBuild   = Planet.AutoBuildTroops;
            ConfirmApplyToAll(SettingLine(GameText.GarrisonSize, garrisonSize.ToString()),
                              SettingLine(GameText.GovernorBuildsMilitia, autoBuild),
                              p => { p.GarrisonSize = garrisonSize; p.AutoBuildTroops = autoBuild; });
        }

        void OnApplyDefenseToAllClicked(UIButton b)
        {
            bool govGround   = Planet.GovGroundDefense;
            bool govOrbitals = Planet.GovOrbitals;
            ConfirmApplyToAll(SettingLine(GameText.GovernorManagesGroundDefense, govGround),
                              SettingLine(GameText.GovernorManagesOrbitals, govOrbitals),
                              p => { p.GovGroundDefense = govGround; p.GovOrbitals = govOrbitals; });
        }

        static string SettingLine(GameText setting, bool on)
            => SettingLine(setting, Localizer.Token(on ? GameText.SettingOn : GameText.SettingOff));

        static string SettingLine(GameText setting, string value) => $"{Localizer.Token(setting)}: {value}";

        void ConfirmApplyToAll(string setting1, string setting2, Action<Planet> apply)
        {
            Empire player  = Player;
            string message = string.Format(Localizer.Token(GameText.ApplyToAllColoniesConfirm), player.NumPlanets, setting1, setting2);
            var messageBox = new MessageBoxScreen(Universe, message, width: 370);
            messageBox.Accepted = () => Universe.RunOnSimThread(() =>
            {
                var planets = player.GetPlanets();
                for (int i = 0; i < planets.Count; i++)
                    apply(planets[i]);
            });
            Screen.ScreenManager.AddScreen(messageBox);
        }

        void UpdateButtons()
        {
            if (Planet.Owner != Planet.Universe.Player)
                return;
            var ships = Planet.Owner.OwnedShips;

            // todo: double loop count. 
            int troopsLanding = ships
                .Filter(s => s != null && s.TroopCount > 0 && s.AI.State != AIState.Resupply && s.AI.State != AIState.Orbit)
                .Count(troopAI => troopAI.AI.OrderQueue.Any(goal => goal.TargetPlanet != null && goal.TargetPlanet == Planet));

            if (troopsLanding > 0)
            {
                CallTroops.Text = $"{Localizer.Token(GameText.IncomingTroops)} {troopsLanding}"; // "Incoming Troops
                CallTroops.Style = ButtonStyle.Military;
            }
            else
            {
                CallTroops.Text = GameText.CallTroops; // "Call Troops"
                CallTroops.Style = ButtonStyle.Default;
            }

            UpdateButtonText(LaunchAllTroops, Planet.Troops.NumTroopsCanMoveFor(Planet.Owner), Localizer.Token(GameText.LaunchAllTroops));
        }

        void UpdateGovOrbitalStats()
        {
            if (Planet.Owner != Planet.Universe.Player
                && !Planet.Universe.Player.data.MoleList.Any(m => m.PlanetId == Planet.Id))
            {
                return;
            }

            int rank             = Planet.GetColonyRank();
            int currentPlatforms = Planet.NumPlatforms + Planet.OrbitalsBeingBuilt(RoleName.platform);
            int currentStations  = Planet.NumStations + Planet.OrbitalsBeingBuilt(RoleName.station);
            int currentShipyards = Planet.NumShipyards + Planet.ShipyardsBeingBuilt();
            ColonyRank.Text      = $"{Localizer.Token(GameText.GovernorColonyRank)} {rank}/15";

            if ((Planet.GovOrbitals || !Planet.OwnerIsPlayer) && GovernorOn)
            {
                PlatformsText.Text  = $"{Localizer.Token(GameText.Platforms)} {currentPlatforms}/{Planet.WantedPlatforms}";
                ShipyardsText.Text  = $"{Localizer.Token(GameText.Shipyards2)} {currentShipyards}/{Planet.WantedShipyards}";
                StationsText.Text   = $"{Localizer.Token(GameText.Stations)} {currentStations}/{Planet.WantedStations}";
                PlatformsText.Color = GetColor(currentPlatforms, Planet.WantedPlatforms);
                ShipyardsText.Color = GetColor(currentShipyards, Planet.WantedShipyards);
                StationsText.Color  = GetColor(currentStations, Planet.WantedStations);
            }
            else
            {
                PlatformsText.Text  = $"{currentPlatforms}";
                ShipyardsText.Text  = $"{currentShipyards}";
                StationsText.Text   = $"{currentStations}";
                PlatformsText.Color = ShipyardsText.Color = StationsText.Color = Color.White;
            }

            // local method
            Color GetColor(int num, int maxNum)
            {
                if (num == 0)      return Color.Gray;
                if (num < maxNum)  return Color.Yellow;
                if (num == maxNum) return Color.Green;

                return Color.OrangeRed;
            }
        }

        void UpdateCivBudget(PlanetBudget budget)
        {
            if (ManualCivBudget.HandlingInput)
                return;

            if (BudgetTabView && OverrideCivBudget && ManualCivBudget.Visible
                && float.TryParse(ManualCivBudget.Text, out float value)
                && value > 0 && value < 250)
            {
                Planet.SetManualCivBudget(value);
            }
            else
            {
                ManualCivBudget.Text = budget.CivilianAlloc.String(2);
            }
        }

        void UpdateGrdBudget(PlanetBudget budget)
        {
            if (ManualGrdBudget.HandlingInput)
                return;

            if (BudgetTabView && OverrideGrdBudget && ManualGrdBudget.Visible
                && float.TryParse(ManualGrdBudget.Text, out float value)
                && value > 0 && value < 250)
            {
                Planet.SetManualGroundDefBudget(value);
            }
            else
            {
                ManualGrdBudget.Text = budget.GrdDefAlloc.String(2);
            }
        }

        void UpdateSpcBudget(PlanetBudget budget)
        {
            if (ManualSpcBudget.HandlingInput)
                return;

            if (BudgetTabView && OverrideSpcBudget && ManualSpcBudget.Visible
                && float.TryParse(ManualSpcBudget.Text, out float value)
                && value > 0 && value < 250)
            {
                Planet.SetManualSpaceDefBudget(value);
            }
            else
            {
                ManualSpcBudget.Text = budget.SpcDefAlloc.String(2);
            }
        }

        void UpdateBlueprintsStats()
        {
            if (!Planet.HasBlueprints || !Planet.OwnerIsPlayer)
                return;

            BlueprintsCompletion.Progress = Planet.Blueprints.PercentCompleted;
            BlueprintsAchiveable.Text = $"({Planet.Blueprints.PercentAchievable.String()}% {Localizer.Token(GameText.Achievable)})";
            if (Planet.HasBlueprints && Planet.Blueprints.Name != BlueprintsName.Text)
                UpdateBlueprintsChanged();
        }

        void UpdateBudgets()
        {
            var budget = Planet.Budget;

            UpdateCivBudget(budget);
            UpdateGrdBudget(budget);
            UpdateSpcBudget(budget);
            budget.UpdateManualUI();

            CivBudgetBar.Max      = budget.CivilianAlloc;
            CivBudgetBar.Progress = Planet.CivilianBuildingsMaintenance;
            GrdBudgetBar.Max      = budget.GrdDefAlloc;
            GrdBudgetBar.Progress = Planet.GroundDefMaintenance;
            SpcBudgetBar.Max      = budget.SpcDefAlloc;
            SpcBudgetBar.Progress = Planet.SpaceDefMaintenance;

            BudgetLimitWarningVisible = CivBudgetBar.Progress >= CivBudgetBar.Max && Planet.GetBuildingsCanBuild().Any(b => !b.IsMilitary);
            float spent = Planet.CivilianBuildingsMaintenance + Planet.GroundDefMaintenance + Planet.SpaceDefMaintenance;
            if (GovernorOn)
            {
                float percentSpent  = spent / budget.TotalAlloc.LowerBound(0.01f) * 100;
                BudgetSum.Text      = $"{Localizer.Token(GameText.Total3)} {spent.String(1)}" +
                                      $" {Localizer.Token(GameText.Of)} {budget.TotalAlloc.String(1)} BC/T";
                BudgetPercent.Text  = $" ({percentSpent.String(1)}%)";
                BudgetPercent.Color = GetColor();
            }
            else
            {
                NoGovernorCivExpense.Text = $"{Planet.CivilianBuildingsMaintenance.String(2)} BC/T";
                NoGovernorGrdExpense.Text = $"{Planet.GroundDefMaintenance.String(2)} BC/T";
                NoGovernorSpcExpense.Text = $"{Planet.SpaceDefMaintenance.String(2)} BC/T";
                BudgetSum.Text            = $"{Localizer.Token(GameText.Total3)} {spent.String(2)} BC/T";
                BudgetPercent.Text        = "";
            }

            // Local Method
            Color GetColor()
            {
                if (GovernorOff)
                    return Color.White;

                if (spent.AlmostZero()) return Color.Gray;
                if (spent < 25)         return Color.Green;
                if (spent < 50)         return Color.GreenYellow;
                if (spent < 75)         return Color.Yellow;
                if (spent < 100)        return Color.Orange;

                return Color.OrangeRed;
            }
        }

        void UpdateButtonText(UIButton button, int value, string defaultText)
        {
            button.Text = value > 0 ? $"{defaultText} ({value})" : defaultText;
        }

        void OnBuildPlatformClick(UIButton b)
        {
            if (BuildOrbital(Planet.Owner.BestPlatformWeCanBuild))
                GameAudio.AffirmativeClick();
            else
                GameAudio.NegativeClick();
        }

        void OnBuildStationClick(UIButton b)
        {
            if (BuildOrbital(Planet.Owner.BestStationWeCanBuild))
                GameAudio.AffirmativeClick();
            else
                GameAudio.NegativeClick();
        }

        void OnBuildShipyardClick(UIButton b)
        {
            IShipDesign shipyard = ResourceManager.Ships.GetDesign(Planet.Owner.data.DefaultShipyard);

            if (Planet.Owner.CanBuildShipyards && BuildOrbital(shipyard))
                GameAudio.AffirmativeClick();
            else
                GameAudio.NegativeClick();
        }

        bool BuildOrbital(IShipDesign orbital)
        {
            if (orbital == null || Planet.IsOutOfOrbitalsLimit(orbital))
                return false;

            Planet.AddOrbital(orbital);
            return true;
        }

        public override bool HandleInput(InputState input)
        {
            if (GovOrbitals.HitTest(input.CursorPosition))
                UpdateGovOrbitalStats();

            if (ColonyRank.Visible && ColonyRank.HitTest(input.CursorPosition))
                ToolTip.CreateTooltip(GameText.TheRankOfTheColony);

            if (BudgetTabView)
            {
                if      (CivBudgetIconRect.HitTest(input.CursorPosition)) ToolTip.CreateTooltip(GovernorOn ? GameText.CivilianBuildingsExpenditurebudgetInByc : GameText.CivilianBuildingsExpenditureInByc);
                else if (GrdBudgetIconRect.HitTest(input.CursorPosition)) ToolTip.CreateTooltip(GovernorOn ? GameText.GroundDefenseBuildingsExpenditurebudgetIn : GameText.GroundDefenseBuildingsExpenditureIn);
                else if (SpcBudgetIconRect.HitTest(input.CursorPosition)) ToolTip.CreateTooltip(GovernorOn ? GameText.OrbitalsExpenditurebudgetInByc : GameText.OrbitalsExpenditureInByc);
            }

            return base.HandleInput(input);
        }
    }
}
