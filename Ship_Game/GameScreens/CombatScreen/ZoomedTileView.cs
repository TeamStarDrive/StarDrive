using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework.Graphics;
using SDGraphics;
using SDUtils;
using Ship_Game.Audio;
using Ship_Game.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Vector2 = SDGraphics.Vector2;
using XnaRect = Microsoft.Xna.Framework.Rectangle;
using XnaVector2 = Microsoft.Xna.Framework.Vector2;

namespace Ship_Game
{
    public sealed class ZoomedTileView
    {
        public const float SideRoom = 6f;
        public const float HeadRoom = 16f;
        public const float FootRoom = 4f;
        public const float FarWidth = 0.8f;
        public const float FieldDepthOnScreen = 0.875f;
        public const float Width = TileFight.FieldWidth + 2f * SideRoom;
        public const float Depth = TileFight.FieldDepth * FieldDepthOnScreen + HeadRoom + FootRoom;
        public const float SurroundingsShade = 0.6f;
        public const float PadSize = 1.25f;
        public const float PadSquash = 0.56f;
        public const float BuildingSize = 2f * TileFight.BuildingRadius / PadSize;
        public const float IconLift = 0.12f;
        public const int MiniCellWidth = 24;
        public const int MiniCellHeight = 19;
        public const float FrameSize = 6.75f;
        public const float FramePixels = 128f;
        public const float FrameMiddle = 64f;
        public const float FootShare = 0.8f;
        public const float AttackTime = 0.75f;
        public const float IdleCycle = 1f;
        public const float FaceTolerance = 0.5f;
        public const float BarWidth = FrameSize / 3f;
        const float GoldenShare = 0.618034f;
        const float GoldenAngle = 2.3999632f;
        const float BarHeight = 3f;
        const float BarGap = 3f;
        const float BarBackAlpha = 0.6f;
        const float ShieldBarHeight = 2f;
        static readonly Color ShieldBarColor = new(120, 190, 255);
        public const float ShieldFlashTime = 0.4f;
        public const float LeastShieldBubbleAlpha = 0.2f;
        public const float RestingShieldBubbleAlpha = 0.5f;
        public const float SmallestShieldBubble = 0.85f;
        public const float ShieldBubbleSize = 0.75f;
        const string ShieldBubblePicture = "GroundCombat/shield_bubble";
        public const float HealMarkTime = 1f;
        public const float HealMarkGap = 0.35f;
        public const float HealMarkSize = 0.2f;
        public const float HealMarkSpread = 0.35f;
        public const float HealMarkFrom = 0.45f;
        public const float HealMarkRise = 0.4f;
        const float LeastHealMarkWidth = 1.5f;
        static readonly Color HealMarkColor = new(90, 230, 110);
        public const float FallTipTime = 0.2f;
        public const float AirLift = 0.6f;
        public const float AirBob = 0.06f;
        public const float AirBobCycle = 2.4f;
        const float AirShadowAlpha = 0.85f;
        const float AirShadowWidth = 0.85f;
        const float AirShadowDepth = 0.38f;
        const float AirShadowShrink = 0.6f;
        public const float AirBarTop = 0.3f;
        public const float JetLength = 0.32f;
        const float JetWidth = 0.1f;
        const float LoneJetWidth = 0.14f;
        const float JetCoreWidth = 0.45f;
        const float JetCoreLength = 0.55f;
        const float JetCoreAlpha = 0.85f;
        public const float JetFlickerShare = 0.18f;
        const string JetPicture = "GroundCombat/jet";
        public static readonly Vector2[] DefaultJetPoints = { new(48f, 87f), new(80f, 87f) };
        public static readonly Color DefaultJetColor = new(255, 150, 60);
        public const float CrashTime = 0.6f;
        public const float CrashTilt = 35f;
        public const float CrashSlide = 2f;
        public const float CrashTrailRate = 30f;
        const float SpeedSmoothing = 0.25f;
        const float LeastCrashSpeed = 0.5f;
        const float CrashLate = 0.25f;
        public const float FallFadeTime = 1.2f;
        const int MaxLooks = 256;
        const int SquadOrder = 1 << 16;
        const int Margin = 10;
        const int OutlineWidth = 2;
        const int PadRim = 2;
        const string PlanetPictures = "PlanetTiles/";
        const string PadDisc = "UI/node1";
        const string ShadowDisc = "UI/node";

        static readonly Color Backdrop = new(8, 8, 12);
        static readonly Color Border = new(150, 150, 150);
        static readonly Color PadColor = new(28, 30, 34);
        static readonly Color MiniLine = new(0, 0, 0, 150);

        internal struct Figure
        {
            public float X;
            public float Y;
            public Troop Troop;
            public TroopUnit Unit;
            public int Order;
        }

        sealed class BackToFront : IComparer<Figure>
        {
            public static readonly BackToFront Instance = new();
            public int Compare(Figure a, Figure b)
            {
                int byDepth = a.Y.CompareTo(b.Y);
                return byDepth != 0 ? byDepth : a.Order.CompareTo(b.Order);
            }
        }

        sealed class UnitLook
        {
            public int Shots;
            public double Seen;
            public double AttackStart = double.NegativeInfinity;
            public Troop Troop;
            public float X;
            public float Y;
            public bool Right;
            public int Frame;
            public double TrackedAt;
            public float HP;
            public double HealMarkAt = double.NegativeInfinity;
            public float VX;
            public float VY;
        }

        internal struct HealMark
        {
            public TroopUnit Unit;
            public float Side;
            public double Start;
        }

        internal struct Fall
        {
            public Troop Troop;
            public TroopUnit Unit;
            public string Picture;
            public bool Crash;
            public bool Landed;
            public float VX;
            public float VY;
            public float TrailOwed;
            public double TrailAt;
            public float X;
            public float Y;
            public bool Right;
            public double Start;
            public double FadeFrom;
        }

        readonly Planet P;
        public readonly RectF Rect;
        public readonly float Scale;
        public readonly RectF Field;
        public readonly RectF MiniGrid;
        readonly UIButton CloseButton;
        internal readonly Array<Figure> Figures = new();
        internal int BuildingAt;
        readonly Dictionary<TroopUnit, UnitLook> Looks = new();
        internal readonly Array<Fall> Falls = new();
        readonly Random BodyPicks = new();
        internal readonly Array<HealMark> HealMarks = new();
        int HealMarksMade;
        public readonly ZoomedTileShots Shots;
        PlanetGridSquare FiguresTile;
        int DrawFrame;
        public PlanetGridSquare Tile { get; private set; }
        public Planet Planet => P;
        public bool IsOpen => Tile != null;

        public ZoomedTileView(Planet p, in RectF room)
        {
            P = p;
            Rect = Fit(room, out Scale);
            Field = new RectF(Rect.X + SideRoom * Scale, Rect.Y + HeadRoom * Scale,
                              TileFight.FieldWidth * Scale, TileFight.FieldDepth * FieldDepthOnScreen * Scale);
            MiniGrid = new RectF(Rect.X + Margin, Rect.Y + Margin,
                                 GridCells.Columns * MiniCellWidth, GridCells.Rows * MiniCellHeight);
            CloseButton = new UIButton(ButtonStyle.Close, Vector2.Zero, "");
            CloseButton.Pos = new Vector2(Rect.Right - CloseButton.Width - Margin, Rect.Y + Margin);
            CloseButton.OnClick = _ => Close();
            Shots = new ZoomedTileShots(this);
        }

        public static RectF Fit(in RectF room, out float scale)
        {
            scale = Math.Max(Math.Min(room.W / Width, room.H / Depth), 0f);
            float width = Width * scale;
            float height = Depth * scale;
            return new RectF(room.X + (room.W - width) / 2f, room.Bottom - height, width, height);
        }

        public static float DepthScale(float y) => FarWidth + (1f - FarWidth) * y / TileFight.FieldDepth;

        public float ScaleAt(float y) => Scale * DepthScale(y);

        public Vector2 FieldToScreen(float x, float y)
        {
            return new Vector2(Field.CenterX + (x - TileFight.MiddleX) * ScaleAt(y), Field.Y + y * FieldDepthOnScreen * Scale);
        }

        float FieldYAt(float screenY) => (screenY - Field.Y) / (FieldDepthOnScreen * Scale);

        public static float PicturePerUnit(float pictureWidth) => pictureWidth / GridCells.Columns / TileFight.FieldWidth;

        public static Vector2 PictureOf(PlanetGridSquare tile, float pictureWidth, float pictureHeight, float x, float y)
        {
            float unit = PicturePerUnit(pictureWidth);
            float middleY = (tile.Y + 0.5f) * pictureHeight / GridCells.Rows;
            return new Vector2(tile.X * pictureWidth / GridCells.Columns + x * unit, middleY + (y - TileFight.MiddleY) * unit);
        }

        public RectF MiniCell(int x, int y)
        {
            return new RectF(MiniGrid.X + x * MiniCellWidth, MiniGrid.Y + y * MiniCellHeight, MiniCellWidth, MiniCellHeight);
        }

        public PlanetGridSquare MiniTileAt(Vector2 cursor)
        {
            if (!MiniGrid.HitTest(cursor))
                return null;
            int x = (int)((cursor.X - MiniGrid.X) / MiniCellWidth);
            int y = (int)((cursor.Y - MiniGrid.Y) / MiniCellHeight);
            return P.GetTileByCoordinates(x, y);
        }

        public void Open(PlanetGridSquare tile)
        {
            Tile = tile;
        }

        public void Close()
        {
            Tile = null;
        }

        public bool HandleKeys(InputState input)
        {
            if (!IsOpen)
                return false;

            if (input.Escaped || input.RightMouseClick)
            {
                GameAudio.EchoAffirmative();
                Close();
                return true;
            }

            int dx = input.Left ? -1 : input.Right ? 1 : 0;
            int dy = input.Up ? -1 : input.Down ? 1 : 0;
            if (dx == 0 && dy == 0)
                return false;

            PlanetGridSquare next = P.GetTileByCoordinates(Tile.X + dx, Tile.Y + dy);
            if (next != null)
                Tile = next;
            return true;
        }

        public bool HandleInput(InputState input)
        {
            if (CloseButton.HandleInput(input))
                return true;
            if (IsOpen && MiniGrid.HitTest(input.CursorPosition))
                ToolTip.CreateTooltip(GameText.ZoomedTileGridTip);
            if (!IsOpen || !input.LeftMouseClick)
                return false;

            PlanetGridSquare tile = MiniTileAt(input.CursorPosition);
            if (tile != null)
                Tile = tile;
            return true;
        }

        public void Draw(SpriteBatch batch, DrawTimes elapsed, double clock)
        {
            PlanetGridSquare tile = Tile;
            if (tile == null)
                return;

            SubTexture picture = ResourceManager.Texture(PlanetPictures + P.PlanetTileId);
            Rectangle clip = new Rectangle((int)Rect.X, (int)Rect.Y, (int)MathF.Ceiling(Rect.W), (int)MathF.Ceiling(Rect.H));
            batch.SafeEnd();
            RenderStates.EnableScissorTest(batch.GraphicsDevice, clip);
            batch.SafeBegin(SpriteBlendMode.AlphaBlend, RenderStates.ScissorEnabled);
            batch.FillRectangle(Rect, Backdrop);
            DrawGround(batch, picture, tile);
            Shots.EnsureParticles();
            Shots.Update(tile, clock);
            DrawFigures(batch, tile, clock);
            batch.SafeEnd();
            Shots.DrawParticles(batch.GraphicsDevice);
            batch.SafeBegin(SpriteBlendMode.Additive, RenderStates.ScissorEnabled);
            Shots.DrawProjectiles(batch, clock);
            batch.SafeEnd();
            RenderStates.DisableScissorTest(batch.GraphicsDevice);
            batch.SafeBegin();

            Empire holder = tile.Holder ?? P.Owner;
            DrawFieldOutline(batch, holder?.EmpireColor ?? Color.Gray);
            batch.DrawRectangle(Rect, Border);
            DrawMiniGrid(batch, picture, tile, (float)(clock % CombatScreen.FightTintPeriod));
            CloseButton.Draw(batch, elapsed);
        }

        public static float DrawSizeOf(Troop troop)
        {
            return ResourceManager.GetTroopTemplate(troop.Name, out Troop template) ? template.UnitDrawSize : 1f;
        }

        public float UnitSizeAt(Troop troop, float y) => DrawSizeOf(troop) * ScaleAt(y);

        public static float HealthShare(Troop troop, TroopUnit unit)
        {
            float max = troop.UnitMaxHP;
            return max > 0f ? (unit.HP / max).Clamped(0f, 1f) : 1f;
        }

        public static float IdleShare(double clock, int order)
        {
            return (float)((clock / IdleCycle + order * GoldenShare) % 1.0);
        }

        public static Vector2 QuietSpot(int order, Vector2 center)
        {
            float share = order * GoldenShare % 1f;
            float distance = MathF.Sqrt(share) * TileFight.StartSpread;
            float angle = order * GoldenAngle;
            return new Vector2(center.X + MathF.Cos(angle) * distance, center.Y + MathF.Sin(angle) * distance);
        }

        public bool PlaysAttack(TroopUnit unit, double clock, out float share)
        {
            int shots = unit.ShotsFired;
            share = 0f;
            if (!Looks.TryGetValue(unit, out UnitLook look))
            {
                Looks[unit] = new UnitLook { Shots = shots, Seen = clock };
                return false;
            }

            bool seenLately = clock - look.Seen <= AttackTime;
            look.Seen = clock;
            double sinceAttack = clock - look.AttackStart;
            if (look.Shots != shots)
            {
                look.Shots = shots;
                if (seenLately && sinceAttack >= AttackTime)
                {
                    look.AttackStart = clock;
                    sinceAttack = 0.0;
                }
            }

            if (sinceAttack >= AttackTime)
                return false;
            share = (float)(sinceAttack / AttackTime);
            return true;
        }

        public void OnShotLanded(in GroundShot shot, double clock)
        {
            if (shot.Tile == Tile)
                Shots.OnShotLanded(shot, clock);
        }

        public bool FacesRight(Troop troop, TroopUnit unit, float x, bool fighting)
        {
            if (!fighting)
                return x <= TileFight.MiddleX;

            TroopUnit target = unit.Target;
            float dx = unit.TargetsBuilding ? TileFight.BuildingX - x : target != null ? target.X - x : 0f;
            if (Math.Abs(dx) >= FaceTolerance)
                return dx > 0f;
            return !TileFight.OnOwnersSide(troop, P);
        }

        void DrawFigures(SpriteBatch batch, PlanetGridSquare tile, double clock)
        {
            bool fighting = StepFigures(tile, clock);
            DrawFalls(batch, clock);
            Building building = tile.Building;
            bool drawBuilding = building != null && building.IsAttackable;
            bool anyAirborne = false;
            for (int i = 0; i < Figures.Count; ++i)
            {
                if (!Figures[i].Troop.IsAirborne)
                    continue;
                anyAirborne = true;
                DrawAirShadow(batch, Figures[i], clock);
            }
            bool anyCrash = false;
            for (int i = 0; i < Falls.Count; ++i)
            {
                if (!Falls[i].Crash || Falls[i].Landed)
                    continue;
                anyCrash = true;
                DrawCrashShadow(batch, Falls[i], clock);
            }
            for (int i = 0; i <= Figures.Count; ++i)
            {
                if (drawBuilding && i == BuildingAt)
                    DrawBuilding(batch, building);
                if (i < Figures.Count && !Figures[i].Troop.IsAirborne)
                    DrawUnit(batch, Figures[i], fighting, clock);
            }
            if (anyCrash)
                for (int i = 0; i < Falls.Count; ++i)
                    if (Falls[i].Crash && !Falls[i].Landed)
                        DrawCrashUnit(batch, Falls[i], clock);
            if (!anyAirborne)
                return;

            batch.SafeEnd();
            batch.SafeBegin(SpriteBlendMode.Additive, RenderStates.ScissorEnabled);
            for (int i = 0; i < Figures.Count; ++i)
                if (Figures[i].Troop.IsAirborne)
                    DrawJets(batch, Figures[i], fighting, clock);
            batch.SafeEnd();
            batch.SafeBegin(SpriteBlendMode.AlphaBlend, RenderStates.ScissorEnabled);
            for (int i = 0; i < Figures.Count; ++i)
                if (Figures[i].Troop.IsAirborne)
                    DrawUnit(batch, Figures[i], fighting, clock);
        }

        public static float AirLiftShare(double clock, int order)
            => AirLift + AirBob * MathF.Sin((float)(clock / AirBobCycle * 2.0 * Math.PI) + order * GoldenAngle);

        public static float AirLiftOf(Troop troop, float y) => AirLift * FrameSize * DrawSizeOf(troop) * DepthScale(y) / FieldDepthOnScreen;

        internal float LiftOf(TroopUnit unit)
            => unit != null && Looks.TryGetValue(unit, out UnitLook look) && look.Troop?.IsAirborne == true ? AirLiftOf(look.Troop, unit.Y) : 0f;

        public static float JetFlicker(double clock, int order, int jet)
        {
            float t = (float)clock;
            return 1f + JetFlickerShare * MathF.Sin(t * 31f + order * 1.3f + jet * 2.1f) * MathF.Sin(t * 17f + jet * 0.7f);
        }

        public static Vector2 JetRoot(Vector2 feet, Vector2 point, float framePixels, float zoom, bool right)
            => new(feet.X + (right ? 1f : -1f) * (point.X - FrameMiddle) * zoom, feet.Y + (point.Y - framePixels * FootShare) * zoom);

        public static void JetsOf(Troop troop, out Vector2[] points, out Color color)
        {
            bool found = ResourceManager.GetTroopTemplate(troop.Name, out Troop template);
            points = found && template.JetPoints?.Length > 0 ? template.JetPoints : DefaultJetPoints;
            color = found && template.JetTint is Color tint ? tint : DefaultJetColor;
        }

        public static float BarTop(bool airborne, Vector2 feet, float frameHeight)
            => airborne ? feet.Y - (FootShare - AirBarTop) * frameHeight - BarGap - BarHeight - ShieldBarHeight - 1f : feet.Y + BarGap;

        Vector2 FeetOf(in Figure figure, double clock)
        {
            Vector2 feet = FieldToScreen(figure.X, figure.Y);
            if (!figure.Troop.IsAirborne)
                return feet;
            float frameHeight = FrameSize * UnitSizeAt(figure.Troop, figure.Y);
            return new Vector2(feet.X, feet.Y - frameHeight * AirLiftShare(clock, figure.Order));
        }

        void DrawAirShadow(SpriteBatch batch, in Figure figure, double clock)
        {
            float frameHeight = FrameSize * UnitSizeAt(figure.Troop, figure.Y);
            Vector2 ground = FieldToScreen(figure.X, figure.Y);
            float width = frameHeight * AirShadowWidth * (1f - AirShadowShrink * (AirLiftShare(clock, figure.Order) - AirLift));
            float height = width * AirShadowDepth;
            batch.Draw(ResourceManager.Texture(ShadowDisc), new RectF(ground.X - width / 2f, ground.Y - height / 2f, width, height),
                       Color.Black.Alpha(AirShadowAlpha));
        }

        void DrawJets(SpriteBatch batch, in Figure figure, bool fighting, double clock)
        {
            SubTexture jet = ResourceManager.TextureOrNull(JetPicture);
            if (jet == null)
                return;
            Troop troop = figure.Troop;
            SubTexture frame = troop.UnitFrame(P.Universe, attacking: false, 0f);
            float size = UnitSizeAt(troop, figure.Y);
            float zoom = FrameSize * size / FramePixels;
            float frameHeight = FrameSize * size;
            bool right = FacesRight(troop, figure.Unit, figure.X, fighting);
            Vector2 feet = FeetOf(figure, clock);
            JetsOf(troop, out Vector2[] points, out Color color);
            float width = (points.Length == 1 ? LoneJetWidth : JetWidth) * frameHeight;
            float core = width * JetCoreWidth;
            for (int j = 0; j < points.Length; ++j)
            {
                Vector2 root = JetRoot(feet, points[j], frame.Height, zoom, right);
                float length = JetLength * frameHeight * JetFlicker(clock, figure.Order, j);
                batch.Draw(jet, new RectF(root.X - width / 2f, root.Y, width, length), color);
                batch.Draw(jet, new RectF(root.X - core / 2f, root.Y, core, length * JetCoreLength), Color.White.Alpha(JetCoreAlpha));
            }
        }

        internal bool StepFigures(PlanetGridSquare tile, double clock)
        {
            if (Looks.Count > MaxLooks)
                Looks.Clear();
            bool switched = FiguresTile != tile;
            if (switched)
            {
                Falls.Clear();
                HealMarks.Clear();
                FiguresTile = tile;
            }

            ++DrawFrame;
            bool fighting = tile.Fighting;
            CollectFigures(tile, fighting);
            if (!switched)
                DetectFalls(clock);
            UpdateFalls(clock, fighting);
            TrackFigures(clock, fighting);
            for (int i = HealMarks.Count - 1; i >= 0; --i)
                if (clock - HealMarks[i].Start >= HealMarkTime)
                    HealMarks.RemoveAt(i);
            return fighting;
        }

        void TrackFigures(double clock, bool fighting)
        {
            for (int i = 0; i < Figures.Count; ++i)
            {
                Figure figure = Figures[i];
                TroopUnit unit = figure.Unit;
                float hp = unit.HP;
                if (!Looks.TryGetValue(unit, out UnitLook look))
                {
                    look = new UnitLook { Shots = unit.ShotsFired, Seen = clock, HP = hp };
                    Looks[unit] = look;
                }
                bool seenLately = look.Frame == DrawFrame - 1 && clock - look.TrackedAt <= AttackTime;
                if (fighting && seenLately && hp > look.HP && clock - look.HealMarkAt >= HealMarkGap)
                {
                    look.HealMarkAt = clock;
                    float side = ((HealMarksMade++ & 1023) * GoldenShare % 1f - 0.5f) * HealMarkSpread;
                    HealMarks.Add(new HealMark { Unit = unit, Side = side, Start = clock });
                }
                look.HP = hp;
                look.Troop = figure.Troop;
                float since = (float)(clock - look.TrackedAt);
                if (seenLately && since > 0f)
                {
                    float share = Math.Min(since / SpeedSmoothing, 1f);
                    look.VX += ((figure.X - look.X) / since - look.VX) * share;
                    look.VY += ((figure.Y - look.Y) / since - look.VY) * share;
                    float most = Math.Max(figure.Troop.SpeedOf(unit), 0f) * P.Universe.GameSpeed;
                    float speedSq = look.VX * look.VX + look.VY * look.VY;
                    if (speedSq > most * most)
                    {
                        float cut = most / MathF.Sqrt(speedSq);
                        look.VX *= cut;
                        look.VY *= cut;
                    }
                }
                else if (!seenLately)
                {
                    look.VX = 0f;
                    look.VY = 0f;
                }
                look.X = figure.X;
                look.Y = figure.Y;
                look.Right = FacesRight(figure.Troop, unit, figure.X, fighting);
                look.Frame = DrawFrame;
                look.TrackedAt = clock;
            }
        }

        internal void CollectFigures(PlanetGridSquare tile, bool fighting)
        {
            Figures.Clear();
            Troop[] troops = tile.TroopsSafeToRead(out int count);
            for (int s = 0; s < count; ++s)
            {
                Troop troop = troops[s];
                Array<TroopUnit> units = troop?.Units;
                if (units == null)
                    continue;

                TroopUnit[] items = units.GetInternalArrayItems();
                int n = Math.Min(units.Count, items.Length);
                Vector2 center = fighting ? Vector2.Zero : TileFight.StartSpot(troop, tile, P);
                for (int u = 0; u < n; ++u)
                {
                    TroopUnit unit = items[u];
                    if (unit == null || !unit.Alive)
                        continue;
                    int order = s * SquadOrder + u;
                    Vector2 at = fighting ? new Vector2(unit.X, unit.Y) : QuietSpot(order, center);
                    Figures.Add(new Figure { X = at.X, Y = at.Y, Troop = troop, Unit = unit, Order = order });
                }
            }
            Figures.Sort(BackToFront.Instance);

            BuildingAt = Figures.Count;
            for (int i = 0; i < Figures.Count; ++i)
            {
                if (Figures[i].Y > TileFight.MiddleY)
                {
                    BuildingAt = i;
                    break;
                }
            }
        }

        void DrawUnit(SpriteBatch batch, in Figure figure, bool fighting, double clock)
        {
            Troop troop = figure.Troop;
            TroopUnit unit = figure.Unit;
            bool attacking = PlaysAttack(unit, clock, out float share);
            if (!attacking)
                share = IdleShare(clock, figure.Order);
            SubTexture frame = troop.UnitFrame(P.Universe, attacking, share);

            float size = UnitSizeAt(troop, figure.Y);
            float zoom = FrameSize * size / FramePixels;
            bool right = FacesRight(troop, unit, figure.X, fighting);
            Vector2 feet = FeetOf(figure, clock);

            float anchorX = right ? FrameMiddle : frame.Width - FrameMiddle;
            var at = new XnaVector2(feet.X - anchorX * zoom, feet.Y - frame.Height * FootShare * zoom);
            Color? color = troop.UnitColor(unit);
            DrawPainted(batch, frame, color != null ? troop.PaintOf(P.Universe, frame) : null, color, at, 1f, 0f,
                        XnaVector2.Zero, zoom, right ? SpriteEffects.None : SpriteEffects.FlipHorizontally);

            bool shielded = troop.ShieldLeftOf(unit, out float shieldLeft, out float shieldMax);
            float shieldShare = shielded ? (shieldLeft / shieldMax).Clamped(0f, 1f) : 0f;
            if (shielded)
            {
                double sinceHit = Shots.ShieldHits.TryGetValue(unit, out double hitAt) ? clock - hitAt : -1.0;
                float alpha = ShieldBubbleAlpha(shieldShare, sinceHit);
                SubTexture bubble = alpha > 0f ? ResourceManager.TextureOrNull(ShieldBubblePicture) : null;
                if (bubble != null)
                    batch.Draw(bubble, ShieldBubbleRect(feet, frame.Height * zoom, shieldShare),
                               (troop.Loyalty?.EmpireColor ?? Color.White).Alpha(alpha));
            }
            DrawHealMarks(batch, unit, feet, frame.Height * zoom, clock);

            float barWidth = BarWidth * size;
            var bar = new RectF(feet.X - barWidth / 2f, BarTop(troop.IsAirborne, feet, frame.Height * zoom), barWidth, BarHeight);
            batch.FillRectangle(bar.Bevel(1), Color.Black.Alpha(BarBackAlpha));
            batch.FillRectangle(new RectF(bar.X, bar.Y, barWidth * HealthShare(troop, unit), BarHeight),
                                troop.Loyalty?.EmpireColor ?? Color.Gray);
            if (shielded)
            {
                var shieldBar = new RectF(bar.X, bar.Bottom + 1f, barWidth, ShieldBarHeight);
                batch.FillRectangle(shieldBar.Bevel(1), Color.Black.Alpha(BarBackAlpha));
                batch.FillRectangle(new RectF(shieldBar.X, shieldBar.Y, barWidth * shieldShare, ShieldBarHeight), ShieldBarColor);
            }
        }

        public static RectF ShieldBubbleRect(Vector2 feet, float frameHeight, float shieldShare)
        {
            float diameter = ShieldBubbleSize * frameHeight * ShieldBubbleScale(shieldShare);
            float centerY = feet.Y - frameHeight * FootShare * 0.5f;
            return new RectF(feet.X - diameter / 2f, centerY - diameter / 2f, diameter, diameter);
        }

        public static float ShieldBubbleAlpha(float shieldShare, double sinceHit)
        {
            float resting = RestingShieldBubbleAlpha * shieldShare.Clamped(0f, 1f);
            if (!(sinceHit >= 0.0) || sinceHit >= ShieldFlashTime)
                return resting;
            float fade = 1f - (float)(sinceHit / ShieldFlashTime);
            return Math.Max(resting, Math.Max(shieldShare, LeastShieldBubbleAlpha) * fade);
        }

        public static float ShieldBubbleScale(float shieldShare)
            => SmallestShieldBubble + (1f - SmallestShieldBubble) * shieldShare.Clamped(0f, 1f);

        void DrawHealMarks(SpriteBatch batch, TroopUnit unit, Vector2 feet, float frameHeight, double clock)
        {
            float size = HealMarkSize * frameHeight;
            float width = Math.Max(size / 3f, LeastHealMarkWidth);
            float arm = Math.Max((size - width) / 2f, 0f);
            for (int pass = 0; pass < 2; ++pass)
            {
                for (int i = 0; i < HealMarks.Count; ++i)
                {
                    HealMark mark = HealMarks[i];
                    double since = clock - mark.Start;
                    float alpha = mark.Unit == unit ? HealMarkAlpha(since) : 0f;
                    if (alpha <= 0f)
                        continue;
                    Vector2 c = HealMarkCenter(feet, frameHeight, mark.Side, since);
                    var across = new RectF(c.X - size / 2f, c.Y - width / 2f, size, width);
                    var up = new RectF(c.X - width / 2f, c.Y - size / 2f, width, arm);
                    var down = new RectF(c.X - width / 2f, c.Y + width / 2f, width, arm);
                    Color color = pass == 0 ? Color.Black.Alpha(BarBackAlpha * alpha) : HealMarkColor.Alpha(alpha);
                    float rim = pass == 0 ? 1f : 0f;
                    batch.FillRectangle(new RectF(across.X - rim, across.Y - rim, across.W + 2f * rim, across.H + 2f * rim), color);
                    batch.FillRectangle(new RectF(up.X - rim, up.Y - rim, up.W + 2f * rim, up.H), color);
                    batch.FillRectangle(new RectF(down.X - rim, down.Y + rim, down.W + 2f * rim, down.H), color);
                }
            }
        }

        public static float HealMarkAlpha(double since)
        {
            if (!(since >= 0.0) || since >= HealMarkTime)
                return 0f;
            return 1f - (float)(since / HealMarkTime);
        }

        public static Vector2 HealMarkCenter(Vector2 feet, float frameHeight, float side, double since)
        {
            float rise = (float)(since / HealMarkTime).Clamped(0.0, 1.0);
            return new Vector2(feet.X + side * frameHeight, feet.Y - frameHeight * (HealMarkFrom + HealMarkRise * rise));
        }

        internal void DetectFalls(double clock)
        {
            foreach (KeyValuePair<TroopUnit, UnitLook> pair in Looks)
            {
                UnitLook look = pair.Value;
                if (look.Frame != DrawFrame - 1 || look.Troop == null || pair.Key.Alive || clock - look.TrackedAt > AttackTime)
                    continue;
                bool crash = look.Troop.IsAirborne;
                Falls.Add(new Fall { Troop = look.Troop, Unit = pair.Key, Picture = PickBodyPicture(look.Troop, BodyPicks),
                                     X = look.X, Y = look.Y, Right = look.Right, Start = clock, Crash = crash,
                                     VX = crash ? look.VX : 0f, VY = crash ? look.VY : 0f, TrailAt = clock });
                if (look.Troop.IsVehicle && !crash)
                {
                    float size = DrawSizeOf(look.Troop);
                    Shots.AddWreckFire(new Vector2(look.X, look.Y - ZoomedTileShots.WreckLift * size), clock, size);
                }
                look.Frame = int.MinValue;
            }
        }

        public static float FallTip(double sinceFall) => (float)Math.Min(sinceFall / FallTipTime, 1.0);

        public static float FallAlpha(double sinceFightEnd) => (float)(1.0 - sinceFightEnd / FallFadeTime).Clamped(0.0, 1.0);

        public static string PickBodyPicture(Troop troop, Random random)
        {
            string[] pictures = ResourceManager.GetTroopTemplate(troop.Name, out Troop template) ? template.UnitBodyPictures : null;
            if (pictures == null)
                return null;
            int shown = 0;
            for (int i = 0; i < pictures.Length; ++i)
                if (Shows(pictures[i]))
                    ++shown;
            if (shown == 0)
                return null;
            int pick = random.Next(shown);
            for (int i = 0; i < pictures.Length; ++i)
                if (Shows(pictures[i]) && pick-- == 0)
                    return pictures[i];
            return null;

            static bool Shows(string picture) => picture.NotEmpty() && ResourceManager.TextureOrNull(picture) != null;
        }

        internal static string BodyPictureShown(in Fall fall, double clock)
            => (fall.Crash ? fall.Landed : fall.Troop.IsVehicle || FallTip(clock - fall.Start) >= 1f) ? fall.Picture : null;

        public static float CrashShare(double sinceFall) => (float)Math.Min(sinceFall / CrashTime, 1.0);

        public static float CrashLiftShare(double sinceFall)
        {
            float s = CrashShare(sinceFall);
            return AirLift * (1f - s * s);
        }

        public static float CrashTiltOf(double sinceFall, bool right) => (right ? 1f : -1f) * CrashTilt * CrashShare(sinceFall) * MathF.PI / 180f;

        internal static Vector2 CrashSpot(in Fall fall, double sinceFall)
        {
            float t = (float)Math.Min(Math.Max(sinceFall, 0.0), CrashTime);
            bool moving = fall.VX * fall.VX + fall.VY * fall.VY >= LeastCrashSpeed * LeastCrashSpeed;
            float x = moving ? fall.X + fall.VX * t : fall.X + (fall.Right ? 1f : -1f) * CrashSlide * t / CrashTime;
            float y = moving ? fall.Y + fall.VY * t : fall.Y;
            return new Vector2(x.Clamped(0f, TileFight.FieldWidth), y.Clamped(0f, TileFight.FieldDepth));
        }

        void UpdateFalls(double clock, bool fighting)
        {
            for (int i = Falls.Count - 1; i >= 0; --i)
            {
                Fall fall = Falls[i];
                if (fall.Crash && !fall.Landed)
                {
                    UpdateCrash(ref fall, clock);
                    Falls[i] = fall;
                }
                if (!fighting && fall.FadeFrom <= 0.0)
                {
                    fall.FadeFrom = FadeStartOf(fall, clock);
                    Falls[i] = fall;
                }
                if (fall.FadeFrom > 0.0 && FallAlpha(clock - fall.FadeFrom) <= 0f)
                    Falls.RemoveAt(i);
            }
        }

        void UpdateCrash(ref Fall fall, double clock)
        {
            double since = clock - fall.Start;
            Vector2 at = CrashSpot(fall, since);
            float size = DrawSizeOf(fall.Troop);
            float dt = (float)Math.Clamp(clock - fall.TrailAt, 0.0, ZoomedTileParticles.LongestGap);
            fall.TrailAt = clock;
            if (since >= CrashTime)
            {
                fall.Landed = true;
                fall.X = at.X;
                fall.Y = at.Y;
                var spot = new Vector2(at.X, at.Y - ZoomedTileShots.WreckLift * size);
                bool late = since > CrashTime + CrashLate;
                if (!late)
                    Shots.CrashBlast(spot, size, clock);
                Shots.AddWreckFire(spot, late ? fall.Start + CrashTime : clock, size);
                return;
            }
            fall.TrailOwed += CrashTrailRate * dt;
            int puffs = (int)fall.TrailOwed;
            fall.TrailOwed -= puffs;
            if (puffs > 0)
            {
                float lift = AirLiftOf(fall.Troop, at.Y) * CrashLiftShare(since) / AirLift;
                Shots.CrashTrail(new Vector2(at.X, at.Y - lift - ZoomedTileShots.ShotHeight * size), puffs, size);
            }
        }

        internal static double FadeStartOf(in Fall fall, double clock)
            => fall.Troop.IsVehicle ? Math.Max(clock, fall.Start + (fall.Crash ? CrashTime : 0.0) + ZoomedTileShots.WreckBurnTime) : clock;

        static float FallAlphaAt(in Fall fall, double clock) => FallAlpha(fall.FadeFrom > 0.0 ? clock - fall.FadeFrom : 0.0);

        void DrawCrashShadow(SpriteBatch batch, in Fall fall, double clock)
        {
            double since = clock - fall.Start;
            Vector2 at = CrashSpot(fall, since);
            float frameHeight = FrameSize * UnitSizeAt(fall.Troop, at.Y);
            float share = CrashLiftShare(since);
            Vector2 ground = FieldToScreen(at.X, at.Y);
            float shadowWidth = frameHeight * AirShadowWidth * (1f - AirShadowShrink * (share - AirLift));
            float shadowHeight = shadowWidth * AirShadowDepth;
            batch.Draw(ResourceManager.Texture(ShadowDisc),
                       new RectF(ground.X - shadowWidth / 2f, ground.Y - shadowHeight / 2f, shadowWidth, shadowHeight),
                       Color.Black.Alpha(AirShadowAlpha * FallAlphaAt(fall, clock)));
        }

        void DrawCrashUnit(SpriteBatch batch, in Fall fall, double clock)
        {
            double since = fall.Landed ? CrashTime : clock - fall.Start;
            Vector2 at = fall.Landed ? new Vector2(fall.X, fall.Y) : CrashSpot(fall, since);
            float size = UnitSizeAt(fall.Troop, at.Y);
            float zoom = FrameSize * size / FramePixels;
            float lift = FrameSize * size * CrashLiftShare(since);
            Vector2 ground = FieldToScreen(at.X, at.Y);
            float alpha = FallAlphaAt(fall, clock);
            SubTexture frame = fall.Troop.UnitFrame(P.Universe, attacking: false, 0f);
            float anchorX = fall.Right ? FrameMiddle : frame.Width - FrameMiddle;
            Color? color = fall.Troop.UnitColor(fall.Unit);
            DrawPainted(batch, frame, color != null ? fall.Troop.PaintOf(P.Universe, frame) : null, color,
                        new XnaVector2(ground.X, ground.Y - lift), alpha, CrashTiltOf(since, fall.Right),
                        new XnaVector2(anchorX, frame.Height * FootShare), zoom,
                        fall.Right ? SpriteEffects.None : SpriteEffects.FlipHorizontally);
        }

        void DrawFalls(SpriteBatch batch, double clock)
        {
            for (int i = 0; i < Falls.Count; ++i)
            {
                Fall fall = Falls[i];
                float alpha = FallAlpha(fall.FadeFrom > 0.0 ? clock - fall.FadeFrom : 0.0);
                if (fall.Crash && !fall.Landed)
                    continue;

                float tip = FallTip(clock - fall.Start);
                float zoom = FrameSize * UnitSizeAt(fall.Troop, fall.Y) / FramePixels;
                SpriteEffects flip = fall.Right ? SpriteEffects.None : SpriteEffects.FlipHorizontally;
                Vector2 feet = FieldToScreen(fall.X, fall.Y);
                Color? color = fall.Troop.UnitColor(fall.Unit);
                string shown = BodyPictureShown(fall, clock);
                SubTexture body = shown != null ? ResourceManager.TextureOrNull(shown) : null;
                if (body != null)
                {
                    SubTexture bodyPaint = color != null ? fall.Troop.PicturePaint(shown) : null;
                    DrawPainted(batch, body, bodyPaint, color, new XnaVector2(feet.X, feet.Y), alpha, 0f,
                                new XnaVector2(body.Width / 2f, body.Height), zoom, flip);
                    continue;
                }
                if (fall.Crash)
                {
                    DrawCrashUnit(batch, fall, clock);
                    continue;
                }

                SubTexture frame = fall.Troop.UnitFrame(P.Universe, attacking: false, 0f);
                float anchorX = fall.Right ? FrameMiddle : frame.Width - FrameMiddle;
                float rotation = (fall.Right ? -1f : 1f) * tip * MathF.PI / 2f;
                DrawPainted(batch, frame, color != null ? fall.Troop.PaintOf(P.Universe, frame) : null, color,
                            new XnaVector2(feet.X, feet.Y), alpha, rotation, new XnaVector2(anchorX, frame.Height * FootShare),
                            zoom, flip);
            }
        }

        static void DrawPainted(SpriteBatch batch, SubTexture picture, SubTexture paint, Color? paintColor, XnaVector2 at,
                                float alpha, float rotation, XnaVector2 origin, float zoom, SpriteEffects flip)
        {
            Rectangle sub = picture.Rect;
            batch.Draw(picture.Texture, at, new XnaRect(sub.X, sub.Y, sub.Width, sub.Height), Color.White.Alpha(alpha),
                       rotation, origin, zoom, flip, 0f);
            if (paint == null || paintColor is not Color color)
                return;
            sub = paint.Rect;
            batch.Draw(paint.Texture, at, new XnaRect(sub.X, sub.Y, sub.Width, sub.Height), color.Alpha(alpha),
                       rotation, origin, zoom, flip, 0f);
        }

        void DrawGround(SpriteBatch batch, SubTexture picture, PlanetGridSquare tile)
        {
            float unit = PicturePerUnit(picture.Width);
            Vector2 origin = PictureOf(tile, picture.Width, picture.Height, 0f, 0f);
            float originX = origin.X;
            float originY = origin.Y;
            int firstRow = Math.Max((int)MathF.Floor(originY + FieldYAt(Rect.Y) * unit), 0);
            int endRow = Math.Min((int)MathF.Ceiling(originY + FieldYAt(Rect.Bottom) * unit), picture.Height);
            Rectangle sub = picture.Rect;
            Color shade = Color.Black.Alpha(SurroundingsShade);
            for (int row = firstRow; row < endRow; ++row)
            {
                float y0 = (row - originY) / unit;
                float y1 = (row + 1 - originY) / unit;
                float top = FieldToScreen(0f, y0).Y;
                float bottom = FieldToScreen(0f, y1).Y;
                float across = ScaleAt((y0 + y1) / 2f);
                float leftX = TileFight.MiddleX + (Rect.X - Field.CenterX) / across;
                float rightX = TileFight.MiddleX + (Rect.Right - Field.CenterX) / across;
                int firstColumn = Math.Max((int)MathF.Floor(originX + leftX * unit), 0);
                int endColumn = Math.Min((int)MathF.Ceiling(originX + rightX * unit), picture.Width);
                if (endColumn > firstColumn)
                {
                    float x = Field.CenterX + ((firstColumn - originX) / unit - TileFight.MiddleX) * across;
                    var stretch = new XnaVector2(across / unit, bottom - top);
                    batch.Draw(picture.Texture, new XnaVector2(x, top), new XnaRect(sub.X + firstColumn, sub.Y + row, endColumn - firstColumn, 1),
                               Color.White, 0f, XnaVector2.Zero, stretch, SpriteEffects.None, 0f);
                }

                float bandTop = Math.Max(top, Field.Y);
                float bandBottom = Math.Min(bottom, Field.Bottom);
                if (bandBottom > bandTop)
                {
                    float fieldLeft = Field.CenterX - TileFight.MiddleX * across;
                    float fieldRight = Field.CenterX + TileFight.MiddleX * across;
                    batch.FillRectangle(new RectF(Rect.X, bandTop, fieldLeft - Rect.X, bandBottom - bandTop), shade);
                    batch.FillRectangle(new RectF(fieldRight, bandTop, Rect.Right - fieldRight, bandBottom - bandTop), shade);
                }
            }

            batch.FillRectangle(new RectF(Rect.X, Rect.Y, Rect.W, Field.Y - Rect.Y), shade);
            batch.FillRectangle(new RectF(Rect.X, Field.Bottom, Rect.W, Rect.Bottom - Field.Bottom), shade);
        }

        void DrawFieldOutline(SpriteBatch batch, Color color)
        {
            Vector2 backLeft = FieldToScreen(0f, 0f);
            Vector2 backRight = FieldToScreen(TileFight.FieldWidth, 0f);
            Vector2 frontRight = FieldToScreen(TileFight.FieldWidth, TileFight.FieldDepth);
            Vector2 frontLeft = FieldToScreen(0f, TileFight.FieldDepth);
            batch.DrawLine(backLeft, backRight, color, OutlineWidth);
            batch.DrawLine(backRight, frontRight, color, OutlineWidth);
            batch.DrawLine(frontRight, frontLeft, color, OutlineWidth);
            batch.DrawLine(frontLeft, backLeft, color, OutlineWidth);
        }

        void DrawBuilding(SpriteBatch batch, Building building)
        {
            Vector2 center = FieldToScreen(TileFight.BuildingX, TileFight.BuildingY);
            float size = BuildingSize * ScaleAt(TileFight.BuildingY);
            string larger = ResourceManager.GetBuildingTemplate(building.BID).ZoomedPicture;
            SubTexture picture = larger.NotEmpty() ? ResourceManager.TextureOrNull(larger) : null;
            float pad = size * PadSize;
            float shadow = pad * 1.3f;
            batch.Draw(ResourceManager.Texture(ShadowDisc),
                       new RectF(center.X - shadow / 2f + size * 0.1f, center.Y - shadow * PadSquash / 2f + size * 0.1f, shadow, shadow * PadSquash),
                       Color.Black.Alpha(0.55f));

            if (picture != null)
            {
                float height = pad * picture.Height / picture.Width;
                batch.Draw(picture, new RectF(center.X - pad / 2f, center.Y - height / 2f, pad, height), Color.White);
                return;
            }

            SubTexture disc = ResourceManager.Texture(PadDisc);
            float rim = pad + 2f * PadRim;
            float rimHeight = pad * PadSquash + 2f * PadRim;
            batch.Draw(disc, new RectF(center.X - rim / 2f, center.Y - rimHeight / 2f, rim, rimHeight), P.Owner?.EmpireColor ?? Color.Gray);
            batch.Draw(disc, new RectF(center.X - pad / 2f, center.Y - pad * PadSquash / 2f, pad, pad * PadSquash), PadColor);
            batch.Draw(building.IconTex64, new RectF(center.X - size / 2f, center.Y - size * (0.5f + IconLift), size, size), Color.White);
        }

        void DrawMiniGrid(SpriteBatch batch, SubTexture picture, PlanetGridSquare open, float pulsePhase)
        {
            batch.FillRectangle(MiniGrid.Bevel(2), Color.Black);
            batch.Draw(picture, MiniGrid, Color.White);
            bool battle = P.Troops.GroundBattle;
            for (int i = 0; i < P.TilesList.Count; ++i)
            {
                PlanetGridSquare tile = P.TilesList[i];
                RectF cell = MiniCell(tile.X, tile.Y);
                if (battle)
                {
                    Color fill = CombatScreen.TileTint(P, tile, pulsePhase, out Color frame);
                    if (fill.A > 0)
                        batch.FillRectangle(cell, fill);
                    if (frame.A > 0)
                        batch.DrawRectangle(cell.Bevel(-1), frame, OutlineWidth);
                }
                batch.DrawRectangle(cell, MiniLine);
            }
            batch.DrawRectangle(MiniCell(open.X, open.Y).Bevel(1), Color.White, OutlineWidth);
            batch.DrawRectangle(MiniGrid.Bevel(2), Border);
        }
    }
}
