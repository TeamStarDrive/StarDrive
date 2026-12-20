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

        readonly ScrollList<CombatScreenOrbitListItem> OrbitSL;
        readonly SubmenuScrollList<CombatScreenOrbitListItem> OrbitPanel;
        readonly OrbitalAssetsUIElement AssetsPanel;
        readonly UIButton InOrbit;
        readonly Vector2[] ButtonHomes;
        readonly Vector2 OrbitHome;
        bool FieldLayout;
        bool OrbitDropped;
        bool WasFighting;
        PlanetGridSquare HoveredSquare;
        readonly Rectangle SelectedItemRect;
        Rectangle HoveredItemRect;
        Rectangle AssetsRect;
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
        float OrbitalAssetsTimer; // X seconds per Orbital Assets update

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
        const string BombardDefaultText = "Bombard";
        const string InOrbitText = "In Orbit";
        public const float BarLeft = 10f;
        public const float BarTop = 62f;
        public const float BarGap = 6f;
        public const float FieldTop = 92f;
        static readonly Color BarColor = new(22, 30, 44, 210);
        static readonly Color BarEdge = new(80, 110, 150);

        public CombatScreen(GameScreen parent, Planet p) : base(parent, p)
        {
            GridRect            = new Rectangle(ScreenWidth / 2 - 639, ScreenHeight - 490, 1278, 437);
            Rectangle titleRect = new Rectangle(ScreenWidth / 2 - 250, 44, 500, 80);
            TitlePos            = new Vector2(titleRect.X + titleRect.Width / 2 - Fonts.Arial20Bold.MeasureString(p.Name).X / 2f, titleRect.Y + titleRect.Height / 2 - Fonts.Laserian14.LineSpacing / 2);
            AssetsRect          = new Rectangle(10, 48, 225, 200);
            SelectedItemRect    = new Rectangle(10, 250, 225, 380);
            HoveredItemRect     = new Rectangle(10, 250, 225, 380);
            AssetsPanel = Add(new OrbitalAssetsUIElement(AssetsRect, ScreenManager, p.Universe.Screen, p));
            TInfo = Add(new TroopInfoUIElement(SelectedItemRect, ScreenManager, p.Universe.Screen));
            HInfo = Add(new TroopInfoUIElement(HoveredItemRect, ScreenManager, p.Universe.Screen));
            TInfo.Visible = HInfo.Visible = false;
            
            int assetsX = AssetsRect.X + 20;

            LandAll   = Button(ButtonStyle.DanButtonBlue, assetsX, AssetsRect.Y + 80, "Land All", OnLandAllClicked);
            LaunchAll = Button(ButtonStyle.DanButtonBlue, assetsX, AssetsRect.Y + 110, "Launch All", OnLaunchAllClicked);
            Bombard   = Button(ButtonStyle.DanButtonBlue, assetsX, AssetsRect.Y + 140, BombardDefaultText, OnBombardClicked);
            LandAll.Tooltip   = GameText.LandAllTroopsListedIn;
            LaunchAll.Tooltip = GameText.LaunchToSpaceAllTroops;
            Bombard.Tooltip   = GameText.OrdersAllBombequippedShipsIn;
            InOrbit   = Button(ButtonStyle.DanButtonBlue, assetsX, AssetsRect.Y, InOrbitText, OnInOrbitClicked);
            InOrbit.Visible = false;
            InOrbit.Tooltip = GameText.OpensAPanelDisplayingAny;
            LandAll.TextAlign = LaunchAll.TextAlign = Bombard.TextAlign = InOrbit.TextAlign = ButtonTextAlign.Left;
            ButtonHomes = new[] { LandAll.Pos, LaunchAll.Pos, Bombard.Pos };

            if (IsPlayerBombing())
                Bombard.Style = ButtonStyle.DanButtonRed;

            RectF orbitalAssetRect = new(assetsX + 220, AssetsRect.Y, 200, AssetsRect.Height * 2);
            OrbitPanel = Add(new SubmenuScrollList<CombatScreenOrbitListItem>(orbitalAssetRect, InOrbitText, style:ListStyle.Blue));
            OrbitHome = OrbitPanel.Pos;
            OrbitSL = OrbitPanel.List;
            OrbitSL.OnDoubleClick = OnTroopItemDoubleClick;

            ZoomedTile = new ZoomedTileView(p, new RectF(BarLeft, FieldTop, ScreenWidth - 2f * BarLeft, ScreenHeight - FieldTop - BarLeft));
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
        internal Vector2 FieldTitlePos => new(TitlePos.X, FieldTop + BarGap);
        internal RectF BarRect => new(BarLeft - 4f, BarTop - 4f, InOrbit.Right - BarLeft + 8f, InOrbit.Height + 8f);

        void ArrangeFor(bool field)
        {
            if (field == FieldLayout)
                return;
            FieldLayout = field;
            AssetsPanel.Visible = !field;
            InOrbit.Visible = field;
            UIButton[] buttons = { LandAll, LaunchAll, Bombard };
            float x = BarLeft;
            for (int i = 0; i < buttons.Length; ++i)
            {
                buttons[i].Pos = field ? new Vector2(x, BarTop) : ButtonHomes[i];
                x += buttons[i].Width + BarGap;
            }
            InOrbit.Pos = new Vector2(x, BarTop);
            OrbitPanel.Pos = field ? new Vector2(x, BarTop + InOrbit.Height + BarGap) : OrbitHome;
            OrbitPanel.PerformLayout();
            OrbitSL.PerformLayout();
            OrbitPanel.Visible = !field || OrbitDropped;
            if (field)
                TInfo.Visible = HInfo.Visible = false;
        }

        void OnInOrbitClicked(UIButton b)
        {
            OrbitDropped = !OrbitDropped;
            OrbitPanel.Visible = OrbitDropped;
        }

        public void PlayBombImpact(PlanetGridSquare tile)
        {
            GameAudio.PlaySfxAsync("Explo1");
            if (!ZoomShown)
                AddExplosion(tile.ClickRect, 4);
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
            if (fireCue.NotEmpty() && !beamKill)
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

            if (FieldLayout)
            {
                RectF bar = BarRect;
                batch.FillRectangle(bar, BarColor);
                batch.DrawRectangle(bar, BarEdge);
                batch.DrawString(Fonts.Arial20Bold, P.Name, FieldTitlePos, OwnerColor);
                base.Draw(batch, elapsed);
                return;
            }

            batch.DrawString(Fonts.Arial20Bold, P.Name, TitlePos, OwnerColor);
            LaunchAll.Draw(batch, elapsed);
            LandAll.Draw(batch, elapsed);
            base.Draw(batch, elapsed);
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
            batch.Draw(layer, new Microsoft.Xna.Framework.Vector2(0f, drop), Color.White * alpha);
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
                (pgs.Building == null || pgs.Building.CombatStrength <= 0 || ActiveTile == null ||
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

        void DrawSquads(SpriteBatch batch, PlanetGridSquare pgs, int count, Troop a, Troop b)
        {
            for (int which = 0; which < count; ++which)
            {
                Troop troop = which == 0 ? a : b;
                Rectangle rect = SquadRect(pgs, count, which);
                troop.Draw(P.Universe, batch, rect);
                var strengthRect = new Rectangle(rect.X + rect.Width + 2, rect.Y + 5, Fonts.Arial12.LineSpacing + 8, Fonts.Arial12.LineSpacing + 4);
                DrawTroopData(batch, strengthRect, troop, troop.Strength.String(1), Color.White);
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
                if (!pgs.CombatBuildingOnTile)
                {
                    var bRect = new Rectangle(pgs.ClickRect.X + pgs.ClickRect.Width / 2 - 32, pgs.ClickRect.Y + pgs.ClickRect.Height / 2 - 32, 64, 64);
                    var strengthRect = new Rectangle(bRect.X + bRect.Width + 2, bRect.Y + 5, Fonts.Arial12.LineSpacing + 8, Fonts.Arial12.LineSpacing + 4);
                    batch.FillRectangle(strengthRect, new Color(0, 0, 0, 200));
                    batch.DrawRectangle(strengthRect, P.Owner?.EmpireColor ?? Color.Gray);
                    var cursor = new Vector2((strengthRect.X + strengthRect.Width / 2) - Fonts.Arial12.MeasureString(pgs.Building.Strength.ToString()).X / 2f,
                                             (1 + strengthRect.Y + strengthRect.Height / 2 - Fonts.Arial12.LineSpacing / 2));
                    batch.DrawString(Fonts.Arial12, pgs.Building.Strength.ToString(), cursor, Color.White);
                }
                else
                {
                    var strengthRect = new Rectangle(pgs.ClickRect.X + pgs.ClickRect.Width + 2, pgs.ClickRect.Y + 5, Fonts.Arial12.LineSpacing + 8, Fonts.Arial12.LineSpacing + 4);
                    batch.FillRectangle(strengthRect, new Color(0, 0, 0, 200));
                    batch.DrawRectangle(strengthRect, P.Owner?.EmpireColor ?? Color.LightGray);
                    var cursor = new Vector2((strengthRect.X + strengthRect.Width / 2) - Fonts.Arial12.MeasureString(pgs.Building.CombatStrength.ToString()).X / 2f,
                                             (1 + strengthRect.Y + strengthRect.Height / 2 - Fonts.Arial12.LineSpacing / 2));
                    batch.DrawString(Fonts.Arial12, pgs.Building.CombatStrength.ToString(), cursor, Color.White);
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
            for (int i = OrbitSL.AllEntries.Count-1; i >= 0; i--)
            {
                CombatScreenOrbitListItem item = OrbitSL.AllEntries[i];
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
            OrbitSL.Reset();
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

        bool IsPlayerBombing()
        {
            if (!TryGetNumBombersCanBomb(out Ship[] bomberList))
                return false;

            return bomberList.Any(s => s.AI.State == AI.AIState.Bombard && s.AI.OrderQueue.Any(o => o.TargetPlanet == P));
        }

        void OnBombardClicked(UIButton b)
        {
            if (!TryGetNumBombersCanBomb(out Ship[] bomberList))
                return;

            var bombingNowList = bomberList.Filter(s => s.AI.State == AI.AIState.Bombard && s.AI.OrderQueue.Any(o => o.TargetPlanet == P));
            if (bombingNowList.Length > 0) // need to cancel bombing
            {
                Bombard.Style = ButtonStyle.DanButtonBlue;
                foreach (Ship bomber in bombingNowList)
                    bomber.OrderToOrbit(P, clearOrders:!Input.IsShiftKeyDown, AI.MoveOrder.Aggressive);
            }
            else
            {
                // Cancel bombardment 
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

        void OnTroopItemDoubleClick(CombatScreenOrbitListItem item)
        {
            if (P.WeCanLandTroopsViaSpacePort(item.Troop.Loyalty))
                TryLandTroop(item);
            else
                TryLandTroopViaShip(item);
        }

        void TryLandTroopViaShip(CombatScreenOrbitListItem item)
        {
            Ship ship = item.Troop.HostShip;
            if (ship != null && ship.Carrier.TryScrambleSingleAssaultShuttle(item.Troop, out Ship shuttle))
                shuttle.AI.OrderLandAllTroops(P, clearOrders: true, Input.CursorPosition);
        }

        bool TryLandTroop(CombatScreenOrbitListItem item)
        {
            Troop troop = item.Troop;
            if (Player.InvasionBlockedNotEnoughWarmup(P.Owner) || P.RoomForSquads(troop.Loyalty) == 0)
            {
                GameAudio.NegativeClick();
                return false;
            }

            OrbitSL.Remove(item);
            OrbitalAssetsTimer = 0;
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


        public override bool HandleInput(InputState input)
        {
            ArrangeFor(FieldShown);
            if (ZoomShown && ZoomedTile.HandleKeys(input))
            {
                ArrangeFor(FieldShown);
                return true;
            }

            bool inputCaptured = base.HandleInput(input);

            if (P.Universe.Debug && (input.SpawnRemnant || input.SpawnPlayerTroop))
            {
                Empire spawnFor = input.SpawnRemnant ? Universe.Remnants : Player;
                if (Universe.Remnants == null)
                    Log.Warning("Remnant faction missing!");
                else
                {
                    if (!ResourceManager.TryCreateTroop("Wyvern", spawnFor, out Troop troop))
                        return false;

                    Planet planet = P;
                    Universe.Screen.RunOnSimThread(() => troop.TryLandTroop(planet));
                }
            }

            HoveredSquare = null;
            if (FieldLayout)
            {
                if (!inputCaptured && ZoomedTile.Rect.HitTest(input.CursorPosition))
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
            else if (hoveredTroop != null && Input.RightMouseClick && hoveredTroop.Loyalty == Player)
            {
                if (TryLaunch(hoveredTroop))
                    GameAudio.TroopTakeOff();
                else
                    GameAudio.NegativeClick();
                capturedInput = true;
            }
            return capturedInput;
        }

        public override void Update(float elapsedTime)
        {
            if (ResetNextFrame)
            {
                OrbitalAssetsTimer = 2;
                ResetNextFrame     = false;
            }

            Clock += elapsedTime;
            Squads.Update();
            bool fighting = P.Troops.Field.Fighting;
            UpdateSwitch(fighting);
            WasFighting = fighting;
            ArrangeFor(FieldShown);
            PlayRumble(fighting && !P.Universe.Paused);

            OrbitSL.Visible = OrbitSL.NumEntries > 0;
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
            OrbitalAssetsTimer -= elapsedTime;
            if (OrbitalAssetsTimer > 0f)
                return;

            OrbitalAssetsTimer = 1;

            Array<Troop> orbitingTroops = GetOrbitingTroops(Player);

            OrbitSL.RemoveFirstIf(item => !orbitingTroops.ContainsRef(item.Troop));
            Troop[] toAdd = orbitingTroops.Filter(troop => !OrbitSL.Any(item => item.Troop == troop));

            foreach (Troop troop in toAdd)
                OrbitSL.AddItem(new CombatScreenOrbitListItem(P.Universe, troop));

            UpdateLaunchAllButton(P.Troops.NumTroopsCanLaunchFor(P.Universe.Player));
            UpdateLandAllButton(OrbitSL.NumEntries);
            InOrbit.Text = $"{InOrbitText} ({OrbitSL.NumEntries})";
            UpdateBombersButton();
        }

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
                            troops.AddRange(ship.GetOurTroops(landingLimit));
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

        void UpdateLandAllButton(int numTroops)
        {
            if (numTroops > 0)
            {
                LandAll.Enabled = true;
                LandAll.Text    = $"Land All ({Math.Min(OrbitSL.NumEntries, P.RoomForSquads(Player))})";
            }
            else
            {
                LandAll.Enabled = false;
                LandAll.Text     = "Land All";
            }

        }

        void UpdateLaunchAllButton(int numTroopsCanLaunch)
        {
            if (numTroopsCanLaunch > 0)
            {
                LaunchAll.Enabled = true;
                LaunchAll.Text    = $"Launch All ({numTroopsCanLaunch})";
            }
            else
            {
                LaunchAll.Enabled = false;
                LaunchAll.Text    = "Launch All";
            }
        }

        void UpdateBombersButton()
        {
            if (P.Owner == null || P.Owner == Player)
            {
                Bombard.Enabled = false;
                return;
            }

            if (TryGetNumBombersCanBomb(out Ship[] bomberList))
            {
                Bombard.Enabled = true;
                Bombard.Text = $"{BombardDefaultText} ({bomberList.Length})";
            }
            else
            {
                Bombard.Enabled = false;
                Bombard.Text    = BombardDefaultText;
            }
        }

        public bool TryLaunch(Troop troop)
        {
            if (troop == null || troop.Loyalty != Player || !troop.CanLaunch || !P.Troops.Contains(troop))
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