using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Ship_Game.Audio;
using Ship_Game.Ships;
using System;
using System.Linq;
using SDGraphics;
using SDUtils;
using Ship_Game.SpriteSystem;
using Ship_Game.Data;
using Ship_Game.Data.Texture;
using Vector2 = SDGraphics.Vector2;
using Rectangle = SDGraphics.Rectangle;
using Ship_Game.Universe;
using Ship_Game.UI;
using Ship_Game.Spatial;

namespace Ship_Game
{
    // TODO: GroundCombatScreen
    public sealed class CombatScreen : PlanetScreen
    {
        readonly Vector2 TitlePos;
        readonly Rectangle GridPos;

        readonly ScrollList<CombatAssetListItem> AssetList;
        readonly SubmenuScrollList<CombatAssetListItem> AssetPanel;
        readonly Array<CombatSquadListItem> SurfaceItems = new();
        readonly Array<CombatSquadListItem> SpaceItems = new();
        readonly Array<CombatBomberListItem> BomberItems = new();
        readonly UIButton FoldButton;
        readonly UIButton UnfoldButton;
        readonly float PanelHeight;
        bool Folded;
        bool FieldLayout;
        bool TabChosen;
        bool WasFighting;
        PlanetGridSquare HoveredSquare;
        readonly Rectangle SelectedItemRect;
        Rectangle HoveredItemRect;
        readonly TroopInfoUIElement TInfo;
        readonly TroopInfoUIElement HInfo;
        readonly UIButton LandAll;
        readonly UIButton LaunchAll;
        readonly UIButton Bombard;
        readonly Rectangle GridRect;
        readonly Array<PointSet> CenterPoints = new();
        readonly Array<PointSet> PointsList   = new();
        bool ResetNextFrame;
        public PlanetGridSquare ActiveTile;
        public readonly ZoomedTileView ZoomedTile;
        readonly TileSquads Squads;
        readonly Predicate<AI.ShipAI.ShipGoal> TargetsThisPlanet;
        float AssetsTimer;
        float LandAllLeastChance = -1f;
        float LandAllMostChance = -1f;

        readonly Array<PlanetGridSquare> ReversedList = new();
        readonly Array<SmallExplosion> Explosions = new();
        double ShotSoundAt = double.NegativeInfinity;
        double Clock;
        public const float ShotSoundInterval = 0.25f;
        public const float SwitchTime = 0.9f;
        public const float FieldRise = 0.1f;
        public const float FieldCloseDelay = 2f;
        double SwitchStart = double.NaN;
        bool SwitchOpensField;
        RenderTarget2D GridLayer;
        RenderTarget2D FieldLayer;
        bool LayersFresh;
        double FightEndedAt = double.NaN;
        readonly BattleRumble Rumble = new(new Random());
        internal int RumblesPlayed;
        internal int FireCuesPlayed;

        readonly float[] DistancesByRow = { 437f, 379f, 311f, 229f, 128f, 0f };
        readonly float[] WidthByRow     = { 110f, 120f, 132f, 144f, 162f, 183f };
        readonly float[] StartXByRow    =  { 254f, 222f, 181f, 133f, 74f, 0f };
        public const int SurfaceTab = 0;
        public const int SpaceTab = 1;
        public const int BombersTab = 2;
        public const float PanelLeft = 10f;
        public const float PanelTop = 48f;
        public const float PanelWidth = 470f;
        public const int RowHeight = 48;
        public const float TabsAndBorders = 34f;
        public const float FoldedHeight = 34f;
        public const float ButtonStrip = 40f;
        public const float FieldLeft = 10f;
        public const float FieldTop = 92f;

        public CombatScreen(GameScreen parent, Planet p) : base(parent, p)
        {
            TargetsThisPlanet   = g => g.TargetPlanet == P;
            GridRect            = new Rectangle(ScreenWidth / 2 - 639, ScreenHeight - 490, 1278, 437);
            Rectangle titleRect = new Rectangle(ScreenWidth / 2 - 250, 44, 500, 80);
            TitlePos            = new Vector2(titleRect.X + titleRect.Width / 2 - Fonts.Arial20Bold.MeasureString(p.Name).X / 2f, titleRect.Y + titleRect.Height / 2 - Fonts.Laserian14.LineSpacing / 2);
            PanelHeight         = PanelHeightFor(RowsFor(ScreenHeight));
            var panelRect       = new RectF(PanelLeft, PanelTop, PanelWidth, PanelHeight);
            SelectedItemRect    = new Rectangle((int)PanelLeft, (int)panelRect.Bottom + 10, 225, 380);
            HoveredItemRect     = SelectedItemRect;
            TInfo = Add(new TroopInfoUIElement(SelectedItemRect, ScreenManager, p.Universe.Screen));
            HInfo = Add(new TroopInfoUIElement(HoveredItemRect, ScreenManager, p.Universe.Screen));
            TInfo.Visible = HInfo.Visible = false;

            AssetPanel = Add(new SubmenuScrollList<CombatAssetListItem>(panelRect,
                new LocalizedText[] { GameText.SquadsOnSurface, GameText.SquadsInSpace, GameText.SquadsTabBombers }, RowHeight));
            AssetPanel.SetBackground(Colors.TransparentBlackFill);
            AssetList = AssetPanel.List;
            AssetList.EnableItemEvents = false;
            AssetList.ClientAreaSource = new ListArea(AssetPanel);

            LaunchAll = Button(ButtonStyle.DanButton, 0f, 0f, GameText.LaunchAll, OnLaunchAllClicked);
            LandAll   = Button(ButtonStyle.DanButton, 0f, 0f, GameText.LandAll, OnLandAllClicked);
            Bombard   = Button(ButtonStyle.DanButton, 0f, 0f, GameText.BombardAll, OnBombardClicked);
            LandAll.Tooltip   = GameText.LandAllTroopsListedIn;
            LaunchAll.Tooltip = GameText.LaunchToSpaceAllTroops;
            Bombard.Tooltip   = GameText.OrdersAllBombequippedShipsIn;
            LandAll.TextAlign = LaunchAll.TextAlign = Bombard.TextAlign = ButtonTextAlign.Left;
            if (IsPlayerBombing())
                Bombard.Style = ButtonStyle.DanButtonRed;

            FoldButton = Arrow("NewUI/icon_queue_arrow_up", GameText.FoldAssetsTip, () => Fold(true));
            UnfoldButton = Arrow("NewUI/icon_queue_arrow_down", GameText.UnfoldAssetsTip, () => Fold(false));

            AssetPanel.OnTabChange = _ => OnTabChanged();
            ApplyFold();

            ZoomedTile = new ZoomedTileView(p, new RectF(FieldLeft, FieldTop, ScreenWidth - 2f * FieldLeft, ScreenHeight - FieldTop - FieldLeft));
            Squads = new TileSquads(p);

            var colonyGrid = new Rectangle(ScreenWidth / 2 - ScreenWidth * 2 / 3 / 2, 130, ScreenWidth * 2 / 3, ScreenWidth * 2 / 3 * 5 / 7);
            GridPos = new Rectangle(colonyGrid.X + 20, colonyGrid.Y + 20, colonyGrid.Width - 40, colonyGrid.Height - 40);
            int xSize = GridPos.Width / 7;
            int ySize = GridPos.Height / 5;
            foreach (PlanetGridSquare pgs in p.TilesList)
            {
                pgs.ClickRect = new Rectangle(GridPos.X + pgs.X * xSize, GridPos.Y + pgs.Y * ySize, xSize, ySize);
            }
            for (int row = 0; row < 6; row++)
            {
                for (int i = 0; i < 7; i++)
                {
                    var ps = new PointSet
                    {
                        point = new Vector2(GridRect.X + i * WidthByRow[row] + WidthByRow[row] / 2f + StartXByRow[row], GridRect.Y + GridRect.Height - DistancesByRow[row]),
                        row = row,
                        column = i
                    };
                    PointsList.Add(ps);
                }
            }

            foreach (PointSet ps in PointsList)
            {
                foreach (PointSet toCheck in PointsList)
                {
                    if (ps.column == toCheck.column && ps.row == toCheck.row - 1)
                    {
                        float distance = ps.point.Distance(toCheck.point);
                        Vector2 vtt = toCheck.point - ps.point;
                        vtt = vtt.Normalized();
                        Vector2 cPoint = ps.point + ((vtt * distance) / 2f);
                        var cp = new PointSet
                        {
                            point = cPoint,
                            row = ps.row,
                            column = ps.column
                        };
                        CenterPoints.Add(cp);
                    }
                }
            }

            foreach (PlanetGridSquare pgs in p.TilesList)
            {
                foreach (PointSet ps in CenterPoints)
                {
                    if (pgs.X == ps.column && pgs.Y == ps.row)
                        pgs.ClickRect = new Rectangle((int) ps.point.X - 32, (int) ps.point.Y - 32, 64, 64);
                }
            }

            foreach (PlanetGridSquare pgs in p.TilesList)
                ReversedList.Add(pgs);
            WasFighting = p.Troops.Field.Fighting;
            if (WasFighting)
                ZoomedTile.Open();
        }

        internal bool ShowsField => FieldLayout;

        sealed class ListArea : IClientArea
        {
            readonly Submenu Panel;
            public ListArea(Submenu panel) { Panel = panel; }
            public RectF ClientArea => new(Panel.ClientArea.X, Panel.ClientArea.Y, Panel.ClientArea.W, Panel.ClientArea.H - ButtonStrip);
        }

        internal static int RowsFor(int screenHeight) => screenHeight > 1200 ? 7 : 5;

        static float PanelHeightFor(int rows)
            => TabsAndBorders + ScrollListBase.PaddingTop + ScrollListBase.PaddingBot + rows * (RowHeight + 4f) + 4f + ButtonStrip;

        UIButton Arrow(string texture, GameText tip, Action click)
        {
            var style = new UIButton.StyleTextures(texture, texture + "_hover1", texture + "_hover2");
            UIButton arrow = Add(new UIButton(style, new Vector2(18f, 16f), LocalizedText.None));
            arrow.OnClick += _ => click();
            arrow.Tooltip = tip;
            arrow.Pos = new Vector2(PanelLeft + PanelWidth - 26f, PanelTop + 4f);
            return arrow;
        }

        bool ShowsFolded => Folded && FieldLayout;

        void Fold(bool fold)
        {
            Folded = fold;
            ApplyFold();
        }

        void ApplyFold()
        {
            AssetPanel.Size = new Vector2(PanelWidth, ShowsFolded ? FoldedHeight : PanelHeight);
            AssetPanel.PerformLayout();
            AssetList.PerformLayout();
            AssetList.Visible = !ShowsFolded && AssetList.NumEntries > 0;
            FoldButton.Visible = FieldLayout && !Folded;
            UnfoldButton.Visible = FieldLayout && Folded;
            PlaceTabButtons();
        }

        void OnTabChanged()
        {
            ShowTab();
            if (ShowsFolded)
                Fold(false);
        }

        void ArrangeFor(bool field)
        {
            if (field == FieldLayout)
                return;
            FieldLayout = field;
            if (field)
                TInfo.Visible = HInfo.Visible = false;
            ApplyFold();
        }

        void PlaceTabButtons()
        {
            RectF area = AssetPanel.ClientArea;
            UIButton[] buttons = { LaunchAll, LandAll, Bombard };
            for (int i = 0; i < buttons.Length; ++i)
            {
                UIButton button = buttons[i];
                button.Pos = new Vector2(area.CenterX - button.Width / 2f, area.Bottom - ButtonStrip / 2f - button.Height / 2f);
                button.Visible = i == AssetPanel.SelectedIndex && !ShowsFolded;
            }
        }

        public void PlayBombImpact(PlanetGridSquare tile)
        {
            GameAudio.PlaySfxAsync("Explo1");
            if (!ZoomShown)
                AddExplosion(tile.ClickRect, 4);
        }

        public void PlayFieldBurst(Vector2 spot, float radius, bool sound)
        {
            if (ZoomShown)
                ZoomedTile.Shots.Burst(spot, radius, Clock, sound);
        }

        public void PlayGroundShot(in GroundShot shot)
        {
            Troop shooter = shot.ShooterTroop;
            bool beamKill = shot.Weapon.IsBeam && shot.Killed;

            if (ZoomShown)
            {
                ZoomedTile.OnShotLanded(shot, Clock);
                return;
            }

            string fireCue = shot.Weapon.FireCueName;
            if (fireCue.IsEmpty() && shooter != null && ResourceManager.GetTroopTemplate(shooter.Name, out Troop template))
                fireCue = template.sound_attack;
            if (fireCue.NotEmpty() && !beamKill && !shot.Silent)
            {
                ++FireCuesPlayed;
                GameAudio.PlaySfxAsync(fireCue);
            }
            if (shot.Weapon.IsBeam && !shot.Killed)
                return;
            if (shot.Hit && ShotSoundAllowed())
                GameAudio.PlaySfxAsync("sd_troop_attack_hit");
        }

        internal int GridExplosions => Explosions.Count;
        internal bool ShotSounded => ShotSoundAt > double.NegativeInfinity;

        bool ShotSoundAllowed()
        {
            if (Clock - ShotSoundAt < ShotSoundInterval)
                return false;
            ShotSoundAt = Clock;
            return true;
        }

        Color OwnerColor => P.Owner?.EmpireColor ?? Color.Gray;

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            if (TransientContent == null) // disposed
                return;

            bool blend = Switching && LayersFresh;
            LayersFresh = false;
            if (blend)
                DrawSwitch(batch);
            else if (FieldLayout)
                DrawField(batch, elapsed);
            else
                DrawGridSurface(batch);

            batch.DrawString(Fonts.Arial20Bold, P.Name, TitlePos, OwnerColor);
            base.Draw(batch, elapsed);
            if (FieldLayout)
                return;

            batch.SafeEnd();

            batch.SafeBegin(SpriteBlendMode.Additive);

            for (int i = 0; i < Explosions.Count; ++i)
            {
                SmallExplosion exp = Explosions[i];
                exp.Draw(batch);
            }
            batch.SafeEnd();
            batch.SafeBegin();
        }

        void DrawField(SpriteBatch batch, DrawTimes elapsed)
        {
            ZoomedTile.Draw(batch, elapsed, Clock);
        }

        void DrawGridSurface(SpriteBatch batch)
        {
            batch.Draw(ResourceManager.Texture($"PlanetTiles/{P.PlanetTileId}_tilt"), GridRect, Color.White);
            batch.Draw(ResourceManager.Texture("Ground_UI/grid"), GridRect, Color.White);
            foreach (PlanetGridSquare pgs in ReversedList)
            {
                if (pgs.BuildingOnTile)
                {
                    var bRect = new Rectangle(pgs.ClickRect.X + pgs.ClickRect.Width / 2 - 32, pgs.ClickRect.Y + pgs.ClickRect.Height / 2 - 32, 64, 64);
                    var icon = TransientContent.LoadTextureOrDefault($"Textures/Buildings/icon_{pgs.Building.Icon}_64x64");
                    batch.Draw(icon, bRect, Color.White);
                }
            }
            for (int i = 0; i < P.TilesList.Count; ++i)
            {
                PlanetGridSquare pgs = P.TilesList[i];
                DrawTileIcons(pgs, i);
                DrawCombatInfo(pgs);
            }
        }

        bool ZoomShown => ZoomedTile.IsOpen;

        internal bool Switching => !double.IsNaN(SwitchStart);

        static float Ease(float t) => t * t * (3f - 2f * t);

        internal float SwitchShare
        {
            get
            {
                if (!Switching)
                    return ZoomedTile.IsOpen ? 1f : 0f;
                float t = ((float)((Clock - SwitchStart) / SwitchTime)).Clamped(0f, 1f);
                return Ease(SwitchOpensField ? t : 1f - t);
            }
        }

        internal bool FieldShown => Switching ? SwitchShare >= 0.5f : ZoomedTile.IsOpen;
        internal float GridSwitchAlpha => 1f - SwitchShare;
        internal float FieldSwitchAlpha => SwitchShare;
        internal float FieldSwitchDrop => FieldRise * ZoomedTile.Rect.H * (1f - FieldSwitchAlpha);

        RectF SurfaceArea => new(0f, FieldTop, ScreenWidth, ScreenHeight - FieldTop);

        internal void DrawSwitchLayers(SpriteBatch batch, DrawTimes elapsed, RenderTarget2D grid, RenderTarget2D field)
        {
            if (!Switching || TransientContent == null)
                return;
            GraphicsDevice device = batch.GraphicsDevice;
            GridLayer = grid;
            FieldLayer = field;
            LayersFresh = false;
            RenderTargetBinding[] previous = device.GetRenderTargets();
            try
            {
                device.SetRenderTarget(grid);
                device.Clear(Color.Transparent);
                batch.SafeBegin();
                DrawGridSurface(batch);
                batch.SafeEnd();

                device.SetRenderTarget(field);
                device.Clear(Color.Transparent);
                batch.SafeBegin();
                DrawField(batch, elapsed);
                batch.SafeEnd();
                LayersFresh = true;
            }
            finally
            {
                if (!LayersFresh)
                {
                    batch.SafeEnd();
                    Graphics.RenderStates.DisableScissorTest(device);
                }
                device.SetRenderTargets(previous);
            }
        }

        void DrawSwitch(SpriteBatch batch)
        {
            RectF area = SurfaceArea;
            batch.SafeEnd();
            Graphics.RenderStates.EnableScissorTest(batch.GraphicsDevice, new Rectangle((int)area.X, (int)area.Y, (int)area.W, (int)area.H));
            DrawLayer(batch, GridLayer, 0f, GridSwitchAlpha);
            DrawLayer(batch, FieldLayer, MathF.Round(FieldSwitchDrop), FieldSwitchAlpha);
            Graphics.RenderStates.DisableScissorTest(batch.GraphicsDevice);
            batch.SafeBegin();
        }

        static void DrawLayer(SpriteBatch batch, RenderTarget2D layer, float drop, float alpha)
        {
            if (!(alpha > 0f))
                return;
            batch.SafeBegin(SpriteBlendMode.AlphaBlend, Graphics.RenderStates.ScissorEnabled);
            batch.Draw(layer, new Microsoft.Xna.Framework.Vector2(0f, drop), null, Color.White * alpha, 0f,
                       Microsoft.Xna.Framework.Vector2.Zero, 1f / UI.UIScale.Current, SpriteEffects.None, 0f);
            batch.SafeEnd();
        }

        void StartSwitch(bool opensField)
        {
            SwitchStart = Clock;
            SwitchOpensField = opensField;
            if (opensField)
                ZoomedTile.Open();
        }

        void StepSwitch()
        {
            if (!Switching || Clock - SwitchStart < SwitchTime)
                return;
            SwitchStart = double.NaN;
            if (!SwitchOpensField)
                ZoomedTile.Close();
        }

        void OnFightStarted()
        {
            FightEndedAt = double.NaN;
            if (Switching && !SwitchOpensField)
            {
                SwitchStart = 2.0 * Clock - SwitchStart - SwitchTime;
                SwitchOpensField = true;
            }
            else if (!ZoomedTile.IsOpen)
                StartSwitch(opensField: true);
        }

        void UpdateSwitch(bool fighting)
        {
            if (Switching && !ZoomedTile.IsOpen)
                SwitchStart = double.NaN;
            if (fighting && !WasFighting)
                OnFightStarted();
            else if (!fighting && WasFighting && ZoomedTile.IsOpen)
                FightEndedAt = Clock;
            if (!fighting && !double.IsNaN(FightEndedAt) && Clock - FightEndedAt >= FieldCloseDelay)
            {
                FightEndedAt = double.NaN;
                if (ZoomedTile.IsOpen && !Switching)
                    StartSwitch(opensField: false);
            }
            StepSwitch();
        }

        void PlayRumble(bool fighting)
        {
            string cue = Rumble.Update(fighting, Clock);
            if (cue == null)
                return;
            ++RumblesPlayed;
            GameAudio.PlaySfxAsync(cue);
        }

        void DrawCombatInfo(PlanetGridSquare pgs)
        {
            if ((ActiveTile == null || ActiveTile != pgs) &&
                (pgs.Building == null || !pgs.Building.IsAttackable || ActiveTile == null ||
                 ActiveTile != pgs))
                return;

            var activeSel = new Rectangle(pgs.ClickRect.X - 5, pgs.ClickRect.Y - 5, pgs.ClickRect.Width + 10, pgs.ClickRect.Height + 10);
            ScreenManager.SpriteBatch.Draw(ResourceManager.Texture("Ground_UI/GC_Square Selection"), activeSel, Color.White);
        }

        static Rectangle SquadRect(PlanetGridSquare pgs, int count, int which)
        {
            int width = (pgs.Y * 15 + 64).UpperBound(128);
            Rectangle rect = pgs.ClickRect;
            if (count < 2)
                return new Rectangle(rect.X + rect.Width / 2 - width / 2, rect.Y + rect.Height / 2 - width / 2, width, width);
            int size = (int)(width * 0.8f);
            if (which == 0)
                return new Rectangle(rect.X + rect.Width / 2 + width / 10, rect.Y + (int)(rect.Height / 1.33f) - width / 2, size, size);
            return new Rectangle(rect.X + rect.Width / 2 - (int)(width / 1.2f), rect.Y + rect.Height / 3 - width / 2, size, size);
        }

        internal Troop SquadAt(Vector2 cursor, out PlanetGridSquare tile)
        {
            tile = null;
            for (int i = P.TilesList.Count - 1; i >= 0; --i)
            {
                PlanetGridSquare pgs = P.TilesList[i];
                int count = Squads.On(i, out Troop a, out Troop b);
                for (int which = count - 1; which >= 0; --which)
                {
                    if (SquadRect(pgs, count, which).HitTest(cursor))
                    {
                        tile = pgs;
                        return which == 0 ? a : b;
                    }
                }
            }
            return null;
        }

        readonly SquadStrengthLabels StrengthLabels = new();

        void DrawSquads(SpriteBatch batch, PlanetGridSquare pgs, int count, Troop a, Troop b)
        {
            for (int which = 0; which < count; ++which)
            {
                Troop troop = which == 0 ? a : b;
                Rectangle rect = SquadRect(pgs, count, which);
                troop.Draw(P.Universe, batch, rect);
                var strengthRect = new Rectangle(rect.X + rect.Width + 2, rect.Y + 5, Fonts.Arial12.LineSpacing + 8, Fonts.Arial12.LineSpacing + 4);
                DrawTroopData(batch, strengthRect, troop, StrengthLabels.Of(troop), Color.White);
                if (troop.Level > 0)
                {
                    var levelRect = new Rectangle(rect.X + rect.Width + 2, rect.Y + 52, Fonts.Arial12.LineSpacing + 8, Fonts.Arial12.LineSpacing + 4);
                    DrawTroopData(batch, levelRect, troop, troop.Level.ToString(), Color.Gold);
                }
            }
        }

        static void DrawTroopData(SpriteBatch batch, Rectangle rect, Troop troop, string data, Color color)
        {
            Graphics.Font font = Fonts.Arial12;
            batch.FillRectangle(rect, new Color(0, 0, 0, 200));
            batch.DrawRectangle(rect, troop.Loyalty.EmpireColor);
            var cursor = new Vector2((rect.X + rect.Width / 2) - font.MeasureString(data).X / 2f,
                                     (1 + rect.Y + rect.Height / 2 - font.LineSpacing / 2));
            batch.DrawString(font, data, cursor, color);
        }

        void DrawTileIcons(PlanetGridSquare pgs, int tile)
        {
            SpriteBatch batch = ScreenManager.SpriteBatch;
            int squads = Squads.On(tile, out Troop a, out Troop b);
            if (squads > 0)
                DrawSquads(batch, pgs, squads, a, b);

            if (pgs.BuildingOnTile && (squads == 0 || pgs.CombatBuildingOnTile))
            {
                string hp = MathF.Ceiling(pgs.Building.GroundHP).String(0);
                int boxWidth = Math.Max(Fonts.Arial12.LineSpacing + 8, (int)Fonts.Arial12.MeasureString(hp).X + 8);
                if (!pgs.CombatBuildingOnTile)
                {
                    var bRect = new Rectangle(pgs.ClickRect.X + pgs.ClickRect.Width / 2 - 32, pgs.ClickRect.Y + pgs.ClickRect.Height / 2 - 32, 64, 64);
                    var strengthRect = new Rectangle(bRect.X + bRect.Width + 2, bRect.Y + 5, boxWidth, Fonts.Arial12.LineSpacing + 4);
                    batch.FillRectangle(strengthRect, new Color(0, 0, 0, 200));
                    batch.DrawRectangle(strengthRect, P.Owner?.EmpireColor ?? Color.Gray);
                    var cursor = new Vector2((strengthRect.X + strengthRect.Width / 2) - Fonts.Arial12.MeasureString(hp).X / 2f,
                                             (1 + strengthRect.Y + strengthRect.Height / 2 - Fonts.Arial12.LineSpacing / 2));
                    batch.DrawString(Fonts.Arial12, hp, cursor, Color.White);
                }
                else
                {
                    var strengthRect = new Rectangle(pgs.ClickRect.X + pgs.ClickRect.Width + 2, pgs.ClickRect.Y + 5, boxWidth, Fonts.Arial12.LineSpacing + 4);
                    batch.FillRectangle(strengthRect, new Color(0, 0, 0, 200));
                    batch.DrawRectangle(strengthRect, P.Owner?.EmpireColor ?? Color.LightGray);
                    var cursor = new Vector2((strengthRect.X + strengthRect.Width / 2) - Fonts.Arial12.MeasureString(hp).X / 2f,
                                             (1 + strengthRect.Y + strengthRect.Height / 2 - Fonts.Arial12.LineSpacing / 2));
                    batch.DrawString(Fonts.Arial12, hp, cursor, Color.White);
                }
            }
        }

        void OnLandAllClicked(UIButton b)
        {
            if (Player.InvasionBlockedNotEnoughWarmup(P.Owner))
            {
                GameAudio.NegativeClick();
                return;
            }
            bool instantLand = P.WeCanLandTroopsViaSpacePort(Player);
            int room = P.RoomForSquads(Player);
            for (int i = SpaceItems.Count - 1; i >= 0; i--)
            {
                CombatSquadListItem item = SpaceItems[i];
                if (!item.Troop.MayLandOn(P))
                    continue;
                SpaceItems.RemoveAt(i);
                if (instantLand)
                {
                    if (room > 0 && TryLandTroop(item))
                        --room;
                    continue;
                }

                Ship troopShip = item.Troop.HostShip;
                if (troopShip != null
                    && troopShip.AI.State != AI.AIState.Rebase
                    && troopShip.AI.State != AI.AIState.RebaseToShip
                    && troopShip.AI.State != AI.AIState.AssaultPlanet)
                {
                    troopShip.AI.OrderLandAllTroops(P, clearOrders: true, Input.CursorPosition);
                }
            }
            ShowTab();
        }

        void OnLaunchAllClicked(UIButton b)
        {
            bool play = false;
            foreach (Troop troop in P.Troops.GetLaunchableTroops(Player))
            {
                P.QueueLaunch(troop);
                play = true;
            }

            if (!play)
                GameAudio.NegativeClick();
            else
            {
                GameAudio.TroopTakeOff();
                ResetNextFrame = true;
            }
        }

        internal bool IsBombing(Ship ship)
        {
            return ship.AI.State == AI.AIState.Bombard && ship.AI.OrderQueue.Any(TargetsThisPlanet);
        }

        bool IsPlayerBombing()
        {
            if (!TryGetNumBombersCanBomb(out Ship[] bomberList))
                return false;
            for (int i = 0; i < bomberList.Length; ++i)
                if (IsBombing(bomberList[i]))
                    return true;
            return false;
        }

        internal void ToggleBombing(CombatBomberListItem item)
        {
            Ship bomber = item.Bomber;
            if (IsBombing(bomber))
                bomber.OrderToOrbit(P, clearOrders: true, AI.MoveOrder.Aggressive);
            else
                bomber.AI.OrderBombardPlanet(P, clearOrders: true);
            Bombard.Style = IsPlayerBombing() ? ButtonStyle.DanButtonRed : ButtonStyle.DanButton;
        }

        void OnBombardClicked(UIButton b)
        {
            if (!TryGetNumBombersCanBomb(out Ship[] bomberList))
                return;

            var bombingNowList = bomberList.Filter(IsBombing);
            if (bombingNowList.Length > 0) // need to cancel bombing
            {
                Bombard.Style = ButtonStyle.DanButton;
                foreach (Ship bomber in bombingNowList)
                    bomber.OrderToOrbit(P, clearOrders:!Input.IsShiftKeyDown, AI.MoveOrder.Aggressive);
            }
            else
            {
                Bombard.Style = ButtonStyle.DanButtonRed;
                foreach (Ship bomber in bomberList)
                {
                    bomber.AI.OrderBombardPlanet(P, clearOrders:true);
                }
            }
        }

        bool TryGetNumBombersCanBomb(out Ship[] bombersList)
        {
            bombersList = P.System.ShipList.Filter(s => s != null
                                                         && s.Loyalty == Player
                                                         && s.BombBays.Count > 0
                                                         && s.Position.InRadius(P.Position, P.Radius + 15000f));

            return bombersList?.Length > 0;
        }

        internal bool LandingBarred => !Player.TroopsMayLandOn(P);

        internal bool SquadCanLand(Troop troop)
            => troop.HostShip is { Active: true } && !LandingBarred && !Player.InvasionBlockedNotEnoughWarmup(P.Owner)
               && P.RoomForSquads(troop.Loyalty) > 0 && troop.MayLandOn(P);

        internal bool SquadCanLaunch(Troop troop)
            => troop.Loyalty == Player && troop.CanLaunch && P.Troops.Contains(troop);

        internal void LandSquad(CombatSquadListItem item)
        {
            if (P.WeCanLandTroopsViaSpacePort(item.Troop.Loyalty))
                TryLandTroop(item);
            else
                TryLandTroopViaShip(item);
        }

        internal void LaunchSquad(CombatSquadListItem item)
        {
            if (!TryLaunch(item.Troop))
            {
                GameAudio.NegativeClick();
                return;
            }
            GameAudio.TroopTakeOff();
            SurfaceItems.Remove(item);
            ShowTab();
            ResetNextFrame = true;
        }

        void TryLandTroopViaShip(CombatSquadListItem item)
        {
            Ship ship = item.Troop.HostShip;
            if (ship == null || !SquadCanLand(item.Troop))
            {
                GameAudio.NegativeClick();
                return;
            }
            bool sent;
            if (ship.ShipData.Role == RoleName.troop || !ship.Carrier.HasActiveTroopBays)
                sent = ship.AI.OrderLandAllTroops(P, clearOrders: true, Input.CursorPosition);
            else
                sent = ship.Carrier.TryScrambleSingleAssaultShuttle(item.Troop, out Ship shuttle)
                    && shuttle.AI.OrderLandAllTroops(P, clearOrders: true, Input.CursorPosition);
            if (!sent)
            {
                GameAudio.NegativeClick();
                return;
            }
            SpaceItems.Remove(item);
            ShowTab();
        }

        bool TryLandTroop(CombatSquadListItem item)
        {
            Troop troop = item.Troop;
            if (Player.InvasionBlockedNotEnoughWarmup(P.Owner) || P.RoomForSquads(troop.Loyalty) == 0)
            {
                GameAudio.NegativeClick();
                return false;
            }

            SpaceItems.Remove(item);
            ShowTab();
            AssetsTimer = 0;
            Planet planet = P;
            Universe.Screen.RunOnSimThread(() =>
            {
                bool landed = troop.HostShip is { Active: true } && troop.HostPlanet == null && !troop.IsDead
                           && troop.TryLandTroop(planet);
                if (landed)
                    GameAudio.TroopLand();
                else
                    GameAudio.NegativeClick();
            });
            return true;
        }


        static void ShowTipWhileGrayedOut(UIButton button, InputState input)
        {
            if (!button.Enabled && button.Visible && button.HitTest(input.CursorPosition))
                ToolTip.CreateTooltip(button.Tooltip);
        }

        public override bool HandleInput(InputState input)
        {
            ArrangeFor(FieldShown);
            if (ZoomShown && ZoomedTile.HandleKeys(input))
            {
                ArrangeFor(FieldShown);
                return true;
            }

            if (!FieldLayout && input.RightMouseClick && !AssetPanel.Rect.HitTest(input.CursorPosition)
                && SquadAt(input.CursorPosition, out _) is { } clicked && clicked.Loyalty == Player)
            {
                if (TryLaunch(clicked))
                    GameAudio.TroopTakeOff();
                else
                    GameAudio.NegativeClick();
                return true;
            }

            bool inputCaptured = base.HandleInput(input);
            ShowTipWhileGrayedOut(LaunchAll, input);
            ShowTipWhileGrayedOut(LandAll, input);
            ShowTipWhileGrayedOut(Bombard, input);

            if (P.Universe.Debug && (input.SpawnRemnant || input.SpawnPlayerTroop))
            {
                if (Universe.Remnants == null)
                    Log.Warning("Remnant faction missing!");
                else
                {
                    Planet planet = P;
                    bool enemy = input.SpawnRemnant;
                    Universe.Screen.RunOnSimThread(() =>
                    {
                        Empire race = null;
                        Troop troop = enemy ? DebugEnemyTroop(Universe, out race) : ResourceManager.CreateTroop("Wyvern", Player);
                        if (troop != null && (!enemy || !DebugSendDownInShuttle(troop, planet, race)))
                            troop.TryLandTroop(planet);
                    });
                }
            }

            HoveredSquare = null;
            if (FieldLayout)
            {
                if (!inputCaptured && ZoomedTile.Rect.HitTest(input.CursorPosition) && !AssetPanel.Rect.HitTest(input.CursorPosition))
                    inputCaptured = ZoomedTile.HandleInput(input);
                ArrangeFor(FieldShown);
                return inputCaptured;
            }

            Troop hoveredTroop = SquadAt(input.CursorPosition, out HoveredSquare);
            if (hoveredTroop == null)
            {
                foreach (PlanetGridSquare pgs in P.TilesList)
                {
                    if (pgs.ClickRect.HitTest(input.CursorPosition) && pgs.Building != null)
                        HoveredSquare = pgs;
                }
            }

            inputCaptured |= HandleInputPlanetGridSquares(hoveredTroop);
            
            if (ActiveTile != null && !inputCaptured && Input.LeftMouseClick && !SelectedItemRect.HitTest(input.CursorPosition))
                ActiveTile = null;
            
            TInfo.SetTile(ActiveTile);
            HInfo.SetTileUnderCursor(HoveredSquare, hoveredTroop);
            HInfo.ShowBuilding(HoveredSquare != null && hoveredTroop == null);
            if (HInfo.Visible)
                TInfo.Visible = false;
            else
                TInfo.Visible = ActiveTile != null;


            return inputCaptured;
        }

        const float DebugShuttleDistance = 500f;

        internal static Troop DebugEnemyTroop(UniverseState universe, out Empire race)
        {
            var designs = new Array<TroopDesign>();
            var fielders = new Array<Empire>();
            Empire[] races = universe.MajorEmpires;
            for (int i = 0; i < races.Length; ++i)
            {
                string[] bodies = races[i].GetTroopsWeCanBuild();
                for (int b = 0; b < bodies.Length; ++b)
                {
                    if (races[i].TroopDesignFor(bodies[b]) is { } design && !designs.ContainsRef(design))
                    {
                        designs.Add(design);
                        fielders.Add(races[i]);
                    }
                }
            }
            race = null;
            if (designs.IsEmpty)
                return ResourceManager.CreateTroop("Wyvern", universe.Remnants);
            int picked = universe.Random.InRange(designs.Count);
            race = fielders[picked];
            return ResourceManager.TryCreateTroop(designs[picked], universe.Remnants, out Troop troop) ? troop : null;
        }

        static bool DebugSendDownInShuttle(Troop troop, Planet planet, Empire race)
        {
            Empire empire = troop.Loyalty;
            // on a random side of the planet (4055)
            Vector2 from = planet.Position.PointFromRadians(planet.Universe.Random.Float(0f, RadMath.TwoPI), planet.Radius + DebugShuttleDistance);
            Ship shuttle = Ship.CreateShipAtPoint(planet.Universe, (race ?? empire).GetAssaultShuttleName(), empire, from);
            if (shuttle == null)
                return false;
            troop.LandOnShip(shuttle);
            shuttle.AI.OrderLandAllTroops(planet, clearOrders: true);
            return true;
        }

        // TODO: this needs a majro refactor
        bool HandleInputPlanetGridSquares(Troop hoveredTroop)
        {
            bool capturedInput = false;
            foreach (PlanetGridSquare pgs in P.TilesList)
            {
                if (!pgs.ClickRect.HitTest(Input.CursorPosition))
                    pgs.Highlighted = false;
                else
                {
                    if (!pgs.Highlighted)
                        GameAudio.ButtonMouseOver();

                    pgs.Highlighted = true;
                }

                if (pgs.BuildingOnTile && pgs.ClickRect.HitTest(Input.CursorPosition) && Input.LeftMouseClick)
                {
                    ActiveTile = pgs;
                    TInfo.SetTile(pgs);
                    TInfo.ShowBuilding(true);
                    capturedInput = true;
                }
            }

            if (hoveredTroop != null && Input.LeftMouseClick)
            {
                ActiveTile = HoveredSquare;
                TInfo.SetTile(HoveredSquare, hoveredTroop);
                TInfo.ShowBuilding(false);
                capturedInput = true;
            }
            return capturedInput;
        }

        public override void Update(float elapsedTime)
        {
            StrengthLabels.Update(elapsedTime);
            if (ResetNextFrame)
            {
                AssetsTimer = 2;
                ResetNextFrame     = false;
            }

            Clock += elapsedTime;
            Squads.Update();
            bool fighting = P.Troops.Field.Fighting;
            UpdateSwitch(fighting);
            WasFighting = fighting;
            ArrangeFor(FieldShown);
            PlayRumble(fighting && !P.Universe.Paused);

            if (ZoomShown)
                ZoomedTile.Shots.MakeRocketPictures();
            AssetList.Visible = AssetList.NumEntries > 0 && !ShowsFolded;
            UpdateOrbitalAssets(elapsedTime);
            if (DidHandleInput)
                ZoomedTile.MoveView(Input, elapsedTime);

            Troop[] onPlanet = P.Troops.TroopsSafeToRead(out int onPlanetCount);
            for (int i = 0; i < onPlanetCount; ++i)
                onPlanet[i]?.Update(elapsedTime);

            for (int i = Explosions.Count - 1; i >= 0; --i)
            {
                SmallExplosion exp = Explosions[i];
                if (exp.Update(elapsedTime))
                    Explosions.Remove(exp);
            }

            base.Update(elapsedTime);
        }

        void UpdateOrbitalAssets(float elapsedTime)
        {
            AssetsTimer -= elapsedTime;
            if (AssetsTimer > 0f)
                return;

            AssetsTimer = 1;

            bool changed = Refresh(SpaceItems, GetOrbitingTroops(Player), t => new CombatSquadListItem(this, t, inSpace: true));
            changed |= Refresh(SurfaceItems, SquadsOnSurface(Player), t => new CombatSquadListItem(this, t, inSpace: false));
            changed |= Refresh(BomberItems, AvailableBombers(), s => new CombatBomberListItem(this, s));
            if (!TabChosen)
            {
                TabChosen = true;
                AssetPanel.SelectedIndex = SpaceItems.Count > 0 ? SpaceTab : SurfaceTab;
            }
            UpdateTabTitles();
            if (changed)
                ShowTab();

            UpdateLaunchAllButton(P.Troops.NumTroopsCanLaunchFor(P.Universe.Player));
            UpdateLandAllButton(NumSquadsInOrbitThatMayLand());
            UpdateLandAllTip();
            UpdateBombersButton();
        }

        void UpdateLandAllTip()
        {
            if (LandingBarred)
            {
                LandAll.Tooltip = GameText.TroopsLandOnlyWhereAtWar;
                LandAllLeastChance = LandAllMostChance = -1f;
                return;
            }
            float least = 0f, most = 0f;
            bool any = false;
            for (int i = 0; i < SpaceItems.Count; ++i)
            {
                Troop troop = SpaceItems[i].Troop;
                if (!troop.MayLandOn(P))
                    continue;
                float chance = AirDefense.LandingChance(P, troop);
                least = any ? Math.Min(least, chance) : chance;
                most = any ? Math.Max(most, chance) : chance;
                any = true;
            }
            if (least == LandAllLeastChance && most == LandAllMostChance)
                return;
            LandAllLeastChance = least;
            LandAllMostChance = most;
            string range = least.String(0) == most.String(0) ? most.String(0) : $"{least.String(0)}-{most.String(0)}";
            LandAll.Tooltip = most > 0f ? TipWithInterceptChance(GameText.LandAllTroopsListedIn, range) : GameText.LandAllTroopsListedIn;
        }

        internal static LocalizedText TipWithInterceptChance(GameText tip, string percent)
            => new(new LocalizedText(tip).Id, $"{Localizer.Token(tip)}\n\n{Localizer.Token(GameText.InterceptChance)}: {percent}%",
                   LocalizationMethod.RawText);

        static bool Refresh<TItem, TAsset>(Array<TItem> items, Array<TAsset> assets, Func<TAsset, TItem> make)
            where TItem : CombatAssetListItem where TAsset : class
        {
            bool changed = false;
            for (int i = items.Count - 1; i >= 0; --i)
            {
                if (!assets.ContainsRef((TAsset)items[i].Asset))
                {
                    items.RemoveAt(i);
                    changed = true;
                }
            }
            for (int i = 0; i < assets.Count; ++i)
            {
                if (!Lists(items, assets[i]))
                {
                    items.Add(make(assets[i]));
                    changed = true;
                }
            }
            return changed;
        }

        static bool Lists<TItem>(Array<TItem> items, object asset) where TItem : CombatAssetListItem
        {
            for (int i = 0; i < items.Count; ++i)
                if (items[i].Asset == asset)
                    return true;
            return false;
        }

        Array<Ship> AvailableBombers()
        {
            if (P.Owner == null || P.Owner == Player || !TryGetNumBombersCanBomb(out Ship[] ships))
                return new Array<Ship>();
            return new Array<Ship>(ships);
        }

        Array<Troop> SquadsOnSurface(Empire owner)
        {
            var squads = new Array<Troop>();
            Troop[] here = P.Troops.TroopsSafeToRead(out int count);
            for (int i = 0; i < count; ++i)
            {
                Troop troop = here[i];
                if (troop != null && troop.Loyalty == owner)
                    squads.Add(troop);
            }
            return squads;
        }

        void UpdateTabTitles()
        {
            string[] titles =
            {
                $"{Localizer.Token(GameText.SquadsOnSurface)} ({SurfaceItems.Count})",
                $"{Localizer.Token(GameText.SquadsInSpace)} ({SpaceItems.Count})",
                $"{Localizer.Token(GameText.SquadsTabBombers)} ({BomberItems.Count})",
            };
            bool changed = false;
            for (int i = 0; i < titles.Length; ++i)
            {
                if (AssetPanel.Tabs[i].Title != titles[i])
                {
                    AssetPanel.Tabs[i].Title = titles[i];
                    changed = true;
                }
            }
            if (!changed)
                return;
            AssetPanel.PerformLayout();
            AssetList.PerformLayout();
            PlaceTabButtons();
        }

        void ShowTab()
        {
            int tab = AssetPanel.SelectedIndex;
            if (tab == BombersTab)
                AssetList.SetItems(BomberItems);
            else
                AssetList.SetItems(tab == SpaceTab ? SpaceItems : SurfaceItems);
            UpdateTabTitles();
            PlaceTabButtons();
        }

        internal Submenu AssetPanelForTesting => AssetPanel;
        internal ScrollList<CombatAssetListItem> AssetListForTesting => AssetList;
        internal Array<CombatSquadListItem> SpaceItemsForTesting => SpaceItems;
        internal Array<CombatSquadListItem> SurfaceItemsForTesting => SurfaceItems;
        internal Array<CombatBomberListItem> BomberItemsForTesting => BomberItems;
        internal UIButton FoldButtonForTesting => FoldButton;
        internal UIButton UnfoldButtonForTesting => UnfoldButton;
        internal UIButton TabButtonForTesting(int tab) => tab == SurfaceTab ? LaunchAll : tab == SpaceTab ? LandAll : Bombard;

        Array<Troop> GetOrbitingTroops(Empire owner)
        {
            // get our friendly ships
            SpatialObjectBase[] orbitingShips = P.Universe.Spatial.FindNearby(GameObjectType.Ship,
                                                P.Position, P.Radius+1500f, maxResults:128, onlyLoyalty:owner);

            // get a list of all the troops on those ships
            var troops = new Array<Troop>();
            foreach (SpatialObjectBase go in orbitingShips)
            {
                var ship = (Ship)go;
                if (ship.ShipData.Role != RoleName.troop)
                {
                    if (ship.HasOurTroops && (ship.Carrier.HasActiveTroopBays || ship.Carrier.HasTransporters || P.HasSpacePort && P.Owner == ship.Loyalty))  // fbedard
                    {
                        int landingLimit = LandingLimit(ship);
                        if (landingLimit > 0)
                            AddSquadsThatMayLandFirst(troops, ship, landingLimit);
                    }
                }
                else if (ship.AI.State != AI.AIState.Rebase
                         && ship.AI.State != AI.AIState.RebaseToShip
                         && ship.AI.State != AI.AIState.AssaultPlanet)
                {
                    // this the default 1 troop ship or assault shuttle
                    if (ship.GetOurFirstTroop(out Troop first))
                        troops.Add(first);
                }
            }
            return troops;
        }


        void AddSquadsThatMayLandFirst(Array<Troop> troops, Ship ship, int limit)
        {
            Troop[] aboard = ship.OurTroopsSafeToRead(out int count);
            int added = 0;
            for (int pass = 0; pass < 2 && added < limit; ++pass)
            {
                for (int i = 0; i < count && added < limit; ++i)
                {
                    if (aboard[i] is { } troop && troop.MayLandOn(P) == (pass == 0) && !troops.ContainsRef(troop))
                    {
                        troops.Add(troop);
                        ++added;
                    }
                }
            }
        }

        int LandingLimit(Ship ship)
        {
            int landingLimit;
            if (P.WeCanLandTroopsViaSpacePort(ship.Loyalty))
            {
                // fbedard: Allows to unload all troops if there is a space port
                landingLimit = ship.TroopCount;
            }
            else
            {
                landingLimit  = ship.Carrier.AllActiveTroopBays.Count(bay => bay.HangarTimer <= 0);
                landingLimit += ship.Carrier.AllTransporters.Where(module => module.TransporterTimer <= 1).Sum(m => m.TransporterTroopLanding);
            }
            return landingLimit;
        }

        int NumSquadsInOrbitThatMayLand()
        {
            int count = 0;
            for (int i = 0; i < SpaceItems.Count; ++i)
                if (SpaceItems[i].Troop.MayLandOn(P))
                    ++count;
            return count;
        }

        void UpdateLandAllButton(int numTroops)
        {
            if (numTroops > 0 && !LandingBarred)
            {
                LandAll.Enabled = true;
                LandAll.Text    = $"{Localizer.Token(GameText.LandAll)} ({Math.Min(numTroops, P.RoomForSquads(Player))})";
            }
            else
            {
                LandAll.Enabled = false;
                LandAll.Text     = GameText.LandAll;
            }

        }

        void UpdateLaunchAllButton(int numTroopsCanLaunch)
        {
            if (numTroopsCanLaunch > 0)
            {
                LaunchAll.Enabled = true;
                LaunchAll.Text    = $"{Localizer.Token(GameText.LaunchAll)} ({numTroopsCanLaunch})";
            }
            else
            {
                LaunchAll.Enabled = false;
                LaunchAll.Text    = GameText.LaunchAll;
            }
        }

        void UpdateBombersButton()
        {
            Bombard.Enabled = BomberItems.Count > 0;
            Bombard.Text = BomberItems.Count > 0
                ? $"{Localizer.Token(GameText.BombardAll)} ({BomberItems.Count})"
                : Localizer.Token(GameText.BombardAll);
        }

        public bool TryLaunch(Troop troop)
        {
            if (troop == null || !SquadCanLaunch(troop))
                return false;

            P.QueueLaunch(troop);
            ActiveTile = null;
            return true;
        }

        public void AddExplosion(Rectangle grid, int size)
        {
            if (IsDisposed) return;
            var exp = new SmallExplosion(TransientContent, grid, size);
            Explosions.Add(exp);
        }

        struct PointSet
        {
            public Vector2 point;
            public int row;
            public int column;
        }

        // small explosion in planetary combat screen
        public class SmallExplosion
        {
            float Time;
            int Frame;
            const float Duration = 2.25f;
            readonly TextureAtlas Animation;
            readonly Rectangle Grid;

            public SmallExplosion(GameContentManager content, Rectangle grid, int size)
            {
                Grid = grid;
                string anim = size <= 3 ? "Textures/sd_explosion_12a_bb" : "Textures/sd_explosion_14a_bb";
                Animation = content.LoadTextureAtlas(anim);
            }

            public bool Update(float elapsedTime)
            {
                Time += elapsedTime;
                if (Time > Duration)
                    return true;

                int frame = (int)(Time / Duration * Animation.Count) ;
                Frame = frame.Clamped(0, Animation.Count-1);
                return false;
            }

            public void Draw(SpriteBatch batch)
            {
                batch.Draw(Animation[Frame], Grid, Color.White);
            }
        }
    }
}