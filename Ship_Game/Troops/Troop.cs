using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Ship_Game.Ships;
using System;
using System.IO;
using System.Xml.Serialization;
using SDGraphics;
using SDUtils;
using Ship_Game.Data;
using Ship_Game.Data.Serialization;
using Ship_Game.Gameplay;
using Ship_Game.Universe;
using Vector2 = SDGraphics.Vector2;
using Rectangle = SDGraphics.Rectangle;

namespace Ship_Game
{
    // Initial refactor by Fat Bastard - March 16, 2019. FB: Added Launch and Land Logic - April 27, 2019
    [StarDataType]
    public sealed class Troop
    {
        [StarData] public string Name;
        [StarData] public string RaceType;
        [StarData] public int first_frame = 1;
        [StarData] public bool animated;
        [StarData] public string idle_path;
        [StarData] public string Icon;
        [StarData] public string MovementCue;
        public string sound_attack;
        public float UnitDrawSize = 1f;
        public string[] UnitBodyPictures;
        public string LargeIdlePath;
        public Vector2[] JetPoints;
        public string JetColor;
        [XmlIgnore] public Color? JetTint;
        public float PaintHue = -1f;
        public float PaintHueRange = 20f;
        public bool PaintGray;
        public float PaintMaxBrightness = 1f;
        public bool PaintMask;
        [StarData] public int Level;
        [StarData] public int num_idle_frames;
        [StarData] public int idle_x_offset;
        [StarData] public int idle_y_offset;
        [StarData] public bool facingRight;
        [StarData] public string Description;
        [StarData] public bool LandedThisTurn;
        [StarData] public bool FallingBack;
        [StarData] public string TexturePath;
        [StarData] public int WhichFrame = 1;
        [StarData] public int HardAttack;
        [StarData] public int SoftAttack;
        [StarData] public string Class;
        [StarData] public TargetType TargetType;
        public bool Airborne;
        [StarData] public float Cost;
        [StarData] public string Type;
        [StarData] public int TeamCount;
        [StarData] public int WeaponSlots;
        [StarData] public int GearSlots;
        public string BasicDesign; // the TroopDesigns design the body comes with (4105)
        [StarData] public string Design;
        [StarData] [XmlIgnore] public bool KeepsFormation; // built to a design whose teams keep together (4106)
        [StarData(DefaultValue = TroopDesign.DoctrineResolve)] [XmlIgnore] public int OwnResolve = TroopDesign.DoctrineResolve; // its design's fall back share (4108)
        [StarData] [XmlIgnore] public string RefitTo;
        [StarData] [XmlIgnore] public Ship RefitHome;
        [StarData] public float UnitHP;
        [StarData] public int UnitArmor;
        [StarData] public int UnitAPResist;
        [StarData(DefaultValue = DefaultUnitSpeed)] public float UnitSpeed = DefaultUnitSpeed;
        [StarData] [XmlIgnore] public Array<TroopUnit> Units;
        [StarData] [XmlIgnore] public Array<int> MetByEmpires;

        // The [XmlIgnore] is required because we load some Troop data from XML
        [StarData] [XmlIgnore] public Empire Loyalty;
        
        // Consumption of food per turn (or prod, if cybernetic)
        public const float Consumption = 0.1f;

        [StarData] [XmlIgnore] public Planet HostPlanet { get; private set; }
        [StarData] [XmlIgnore] public Ship HostShip { get; private set; }

        [XmlIgnore] float UpdateTimer;
        [XmlIgnore] internal PlanetGridSquare ShownTile;
        [XmlIgnore] internal bool ShownSecond;
        [XmlIgnore] public string DisplayName   => DisplayNameEmpire(Loyalty);
        // built to a design other than its body's basic design, whose name the squad's title shows (4105)
        [XmlIgnore] public bool HasOwnDesign    => Design.NotEmpty() && Design != ResourceManager.PremadeTroopDesign(Name)?.Name;
        [XmlIgnore] public bool IsHealthFull    => HP.AlmostEqual(MaxHP, 0.01f);
        [XmlIgnore] public bool IsWounded       => !IsHealthFull;
        [XmlIgnore] public bool CanLaunchWounded => !LandedThisTurn && !InGroundFight;

        [XmlIgnore] public bool InGroundFight => HostPlanet != null && HostPlanet.Troops.InFight(this);

        [XmlIgnore] public SubTexture IconTexture =>  ResourceManager.Texture("TroopIcons/" + Icon + "_icon");

        /// <summary>
        /// A troop can be launched if it is at full health and did not land this turn
        /// unless there is no planet owner of the troop belongs to the player and then
        /// it can launch if it did not land this turn
        /// </summary>
        [XmlIgnore] public bool CanLaunch => CanLaunchOutsideFight && !InGroundFight;
        [XmlIgnore] public bool IsVehicle => TargetType == TargetType.Hard;
        [XmlIgnore] public bool CanBoard => !IsVehicle;
        [XmlIgnore] public bool IsCreature => !IsVehicle && !ResourceManager.AnyTechUnlocksTroop(Name);

        [XmlIgnore] bool CanLaunchOutsideFight => HostPlanet?.Owner == null || Loyalty.isPlayer ? !LandedThisTurn : !LandedThisTurn && IsHealthFull;

        public float ActualCost(Empire e) => BaseCost * e.TroopCostModifier;

        public float BaseCost
        {
            get
            {
                if (Units == null)
                    return Cost;
                float items = 0f;
                for (int i = 0; i < Units.Count; ++i)
                {
                    TroopUnit unit = Units[i];
                    for (int s = 0; s < unit.WeaponSlots; ++s)
                        items += ResourceManager.GearCost(unit.WeaponIn(s));
                    for (int p = 0; p < unit.Pieces; ++p)
                        items += ResourceManager.PieceCost(unit.PieceAt(p));
                }
                return ResourceManager.TroopBodyCost(Name) + items;
            }
        }

        SpriteSystem.TextureAtlas TroopAnim;
        SpriteSystem.TextureAtlas FramesFrom;
        SubTexture[] IdleFrames;

        void InitializeAtlas(GameScreen screen)
        {
            TroopAnim = screen.TransientContent.LoadTextureAtlas(FramesFolder);
        }

        [XmlIgnore] string FramesFolder => Path.GetDirectoryName("Textures/Troops/" + TexturePath).NormalizedFilePath();

        [XmlIgnore] public Color? SquadColor => TroopDesign.SquadColorOf(Loyalty, Name, Design);

        [XmlIgnore] TroopPaint FramesPaint;
        [XmlIgnore] TroopPaint PicturesPaint;
        [XmlIgnore] string FramesPaintFolder;

        TroopPaint PaintIn(ref TroopPaint cached, GameContentManager content, string kind)
        {
            if (cached != null && !cached.IsDisposed)
                return cached;
            if (content == null || !ResourceManager.GetTroopTemplate(Name, out Troop body)
                || !PaintRule.Of(body, out PaintRule rule))
                return null;
            cached = content.LoadOrCreate($"TroopPaint/{kind}/{Name}",
                () => new TroopPaint(rule, content.Device, "Textures/Troops/" + body.TexturePath));
            return cached;
        }

        public SubTexture PaintOf(UniverseState us, SubTexture frame)
            => frame == null ? null : PaintIn(ref FramesPaint, us.Screen?.TransientContent, "Frames")
                                          ?.Of(frame, FramesPaintFolder ??= FramesFolder);

        public string LargeFramePath(float share)
        {
            if (LargeIdlePath.IsEmpty() || num_idle_frames <= 0)
                return null;
            int frame = first_frame + ((int)(share * num_idle_frames)).Clamped(0, num_idle_frames - 1);
            return $"Troops/{LargeIdlePath}{frame:00}";
        }

        public string FramePath(SubTexture frame) => (FramesPaintFolder ??= FramesFolder) + "/" + frame.Name;

        public SubTexture IconPaint
            => PaintIn(ref PicturesPaint, ResourceManager.RootContent, "Pictures")?.Of(IconTexture, "Textures/TroopIcons");

        public SubTexture PicturePaint(string texture)
        {
            SubTexture picture = texture.IsEmpty() ? null : ResourceManager.TextureOrNull(texture);
            return picture == null ? null : PicturePaint(picture, PaintFolderOf(texture));
        }

        public SubTexture PicturePaint(SubTexture picture, string folder)
            => picture == null ? null : PaintIn(ref PicturesPaint, ResourceManager.RootContent, "Pictures")?.Of(picture, folder);

        public static string PaintFolderOf(string texture)
        {
            string folder = Path.GetDirectoryName(texture).NormalizedFilePath();
            return folder.IsEmpty() ? "Textures" : "Textures/" + folder;
        }

        SubTexture GetAnimation(string name)
        {
            return TroopAnim != null && name != null
                && TroopAnim.TryGetTexture(Path.GetFileName(name), out SubTexture t) ? t : null;
        }

        SubTexture GetDefaultTex() => GetAnimation(TexturePath) ?? ResourceManager.RootContent.DefaultTexture();
        SubTexture GetIdleTex(int whichFrame) => GetAnimation($"{idle_path}{whichFrame:00}") ?? GetDefaultTex();

        public SubTexture UnitFrame(UniverseState us, float share)
        {
            if (TroopAnim == null || TroopAnim.IsDisposed)
                InitializeAtlas(us.Screen);
            if (!animated)
                return GetDefaultTex();

            if (FramesFrom != TroopAnim)
            {
                FramesFrom = TroopAnim;
                IdleFrames = null;
            }
            SubTexture[] frames = IdleFrames ??= LoadFrames();
            if (frames.Length == 0)
                return GetDefaultTex();
            return frames[((int)(share * frames.Length)).Clamped(0, frames.Length - 1)];
        }

        SubTexture[] LoadFrames()
        {
            var frames = new SubTexture[Math.Max(num_idle_frames, 0)];
            for (int i = 0; i < frames.Length; ++i)
                frames[i] = GetIdleTex(first_frame + i);
            return frames;
        }

        public string DisplayNameEmpire(Empire empire = null)
        {
            empire = Loyalty ?? empire;
            if (empire == null || !empire.data.IsRebelFaction) return Name;
            return empire.data.TroopName.Text;
        }

        public Troop Clone()
        {
            var t = (Troop)MemberwiseClone();
            t.HostPlanet = null;
            t.Loyalty = null;
            t.HostShip = null;
            t.Units = null;
            return t;
        }

        public void ChangeLoyalty(Empire newOwner)
        {
            Empire oldLoyalty = Loyalty;
            Loyalty = newOwner;
            RefitTo = null;
            RefitHome = null;
            HostShip?.TroopsChanged();
            if (HostPlanet != null)
            {
                HostPlanet.Troops.UpdateFactionTroopsPresentHere(oldLoyalty);
                HostPlanet.Troops.UpdateFactionTroopsPresentHere(Loyalty);
            }
        }

        public void Draw(UniverseState us, SpriteBatch batch, Vector2 pos, Vector2 size)
        {
            Draw(us, batch, new Rectangle(pos, size));
        }

        public void Draw(UniverseState us, SpriteBatch sb, Rectangle drawRect) => Draw(us, sb, drawRect, SquadColor);

        internal SubTexture CurrentFrame(UniverseState us)
        {
            // TransientContent.Unload() (load-from-in-game) disposes the cached atlas;
            // without the IsDisposed check the stale ref serves x_red forever.
            if (TroopAnim == null || TroopAnim.IsDisposed)
                InitializeAtlas(us.Screen);
            return animated ? GetIdleTex(WhichFrame) : GetDefaultTex();
        }

        public void Draw(UniverseState us, SpriteBatch sb, Rectangle drawRect, Color? color)
        {
            SubTexture tex = CurrentFrame(us);
            SubTexture paint = color != null ? PaintOf(us, tex) : null;
            if (!animated)
            {
                Draw(sb, tex, drawRect, flip: !facingRight, Color.White);
                if (paint != null)
                    Draw(sb, paint, drawRect, flip: !facingRight, color.Value);
            }
            else
            {
                DrawTexture(sb, tex, drawRect, flip: !facingRight, Color.White);
                if (paint != null)
                    DrawTexture(sb, paint, drawRect, flip: !facingRight, color.Value);
            }
        }

        void DrawTexture(SpriteBatch sb, SubTexture tex, Rectangle drawRect, bool flip, Color color)
        {
            int x_offset = idle_x_offset;
            int y_offset = idle_y_offset;
            int width = tex.Width;

            float scale = drawRect.Width / 128f;
            drawRect.Width = (int)(width * scale);

            if (tex.Height <= 128) //
            {
                var srcRect = new Rectangle(x_offset, y_offset, width-x_offset, tex.Height-y_offset);
                Draw(sb, tex, drawRect, srcRect, flip, color);
            }
            else // for Kulrathi their Height box is bigger
            {
                var srcRect = new Rectangle(x_offset, 0, width, y_offset+128);
                int offset = (int)(scale * y_offset);
                var r = new Rectangle(drawRect.X, drawRect.Y - offset, drawRect.Width, drawRect.Height + offset);
                Draw(sb, tex, r, srcRect, flip, color);
            }
        }

        static void Draw(SpriteBatch sb, SubTexture tex, in Rectangle r, in Rectangle srcRect, bool flip, Color color)
        {
            if (flip)
                sb.Draw(tex, r, srcRect, color, 0f, Vector2.Zero, SpriteEffects.FlipHorizontally, 1f);
            else
                sb.Draw(tex, r, srcRect, color);
        }

        static void Draw(SpriteBatch sb, SubTexture tex, in Rectangle r, bool flip, Color color)
        {
            if (flip)
                sb.Draw(tex, r, color, 0f, Vector2.Zero, SpriteEffects.FlipHorizontally, 1f);
            else
                sb.Draw(tex, r, color);
        }

        public void DrawIcon(SpriteBatch spriteBatch, Rectangle drawRect)
        {
            spriteBatch.Draw(IconTexture, drawRect, Color.White);
            Color? color = SquadColor;
            SubTexture paint = color != null ? IconPaint : null;
            if (paint != null)
                spriteBatch.Draw(paint, drawRect, color.Value);
        }

        public void SetOwner(Empire e)
        {
            Loyalty = e;
        }

        public void SetPlanet(Planet newPlanet)
        {
            HostPlanet = newPlanet;
        }

        public void SetShip(Ship s)
        {
            HostShip = s;
        }

        public void Update(float elapsedTime)
        {
            UpdateTimer -= elapsedTime;
            if (UpdateTimer > 0f)
                return;

            UpdateTimer = 1f / num_idle_frames;
            if (WhichFrame >= first_frame + num_idle_frames - 1)
            {
                WhichFrame = first_frame;
            }
            else
            {
                WhichFrame++;
            }
        }

        // Added by McShooterz, FB: changed it to level up every kill with decreasing chances
        // since troops are dying like flies
        public void LevelUp()
        {
            if (Loyalty.Random.RollDie(10) > Level)
            {
                Level = (Level + 1).Clamped(0,10);
                HostShip?.TroopsChanged();
            }
        }

        /// <summary>
        /// Damages the troop also removes the troop from relevant lists, if it was destroyed.
        /// </summary>
        public void DamageTroop(float amount, Planet planet, out bool dead)
        {
            dead = false;
            DamageUnits(amount * HPPerStrength);
            if (IsDead)
            {
                // quiet: another path (orbital bombing, a fight in the same
                // tick) can pull this troop out of TroopsHere while Combat still holds a direct
                // ref. The troop is genuinely dead — caller marks dead=true and the Combat cleans
                // itself up — but TryRemoveTroop would otherwise spam Sentry on the second remove.
                planet.Troops.TryRemoveTroop(this, quiet: true);
                dead = true;
            }
        }

        // the damage left over once every unit is dead stays in damage
        public void DamageTroop(Ship combatShip, ref float damage)
        {
            damage = DamageUnits(damage * HPPerStrength) / HPPerStrength;
            combatShip.TroopsChanged();
            if (IsDead)
                combatShip.RemoveAnyTroop(this); // Die!
        }

        public void HealTroop(float amount)
        {
            float max = UnitMaxHP;
            float hp = HealUnits(amount * HPPerStrength, max, alive: true);
            HealUnits(hp, max, alive: false);
        }

        public void KillTroop(Planet planet)
        {
            DamageTroop(float.MaxValue, planet, out _);
        }

        public const float LevelBonus = 0.05f; // each level adds 5% to unit HP and weapon damage
        public const float BaseHPPerStrength = 20f;
        public const float BaseReferenceSquadHP = 400f;
        public const float LeastHPScale = 0.1f;
        public static float HPScale => GlobalStats.Defaults.GroundHPScale >= LeastHPScale ? GlobalStats.Defaults.GroundHPScale : LeastHPScale;
        public static float HPPerStrength => BaseHPPerStrength * HPScale;
        public static float ReferenceSquadHP => BaseReferenceSquadHP * HPScale;
        public const float ReferenceSquadDPS = 10f;
        public const float ReferenceSquadStrength = 10f;
        public const float DefaultUnitSpeed = 5f;
        public const float ReferenceSoftShot = 12f;
        public const float ReferenceHardShot = 60f;
        public const float ReferenceCritChance = 0.05f;

        public const int DefaultTeams = 3;
        public const float DefaultSoldierHP = 40f;
        public const float DefaultVehicleHP = 400f;
        public const float DefaultAirborneHP = 240f;
        public const int FireteamSize = 4;
        public int TeamSize => IsVehicle ? 1 : FireteamSize;
        public int SquadSize => (TeamCount > 0 ? TeamCount : DefaultTeams) * TeamSize;
        public int Figures => Math.Max(1, (SquadSize + TeamSize - 1) / TeamSize);
        public int FigureOf(int soldier) => soldier / TeamSize;
        public const int MostWeaponSlots = 6;
        public const int MostGearSlots = 8;
        public const int MostAirborneWeaponSlots = 3;
        public const int MostAirborneGearSlots = 4;
        public const int MostInfantryGearSlots = 4;
        public const int DefaultGearSlots = 2;

        public static void WarnOfHPScale(GamePlayGlobals settings, string file)
        {
            if (!(settings.GroundHPScale >= LeastHPScale))
                Log.Warning($"{file}: {nameof(GamePlayGlobals.GroundHPScale)}={settings.GroundHPScale} is under {LeastHPScale}, so {LeastHPScale} is used");
        }

        [XmlIgnore] public bool IsAirborne
            => IsVehicle && (ResourceManager.GetTroopTemplate(Name, out Troop body) ? body.Airborne : Airborne);
        [XmlIgnore] public GroundMount MountKind
            => !IsVehicle ? GroundMount.Infantry : IsAirborne ? GroundMount.Airborne : GroundMount.GroundVehicle;

        public static bool TryParseRgb(string text, out Color color)
        {
            color = default;
            string[] parts = text?.Split(',');
            if (parts == null || parts.Length != 3)
                return false;
            var rgb = new int[3];
            for (int i = 0; i < 3; ++i)
                if (!int.TryParse(parts[i].Trim(), out rgb[i]) || rgb[i] < 0 || rgb[i] > 255)
                    return false;
            color = new Color(rgb[0], rgb[1], rgb[2]);
            return true;
        }
        public int WeaponSlotLimit => !IsVehicle ? 1 : IsAirborne ? MostAirborneWeaponSlots : MostWeaponSlots;
        public int GearSlotLimit => !IsVehicle ? MostInfantryGearSlots : IsAirborne ? MostAirborneGearSlots : MostGearSlots;
        public int WeaponSlotCount => Math.Clamp(WeaponSlots, 1, WeaponSlotLimit);
        public int GearSlotCount => Math.Clamp(GearSlots > 0 ? GearSlots : DefaultGearSlots, 1, GearSlotLimit);

        public float UnitMaxHP => UnitMaxHPWith(Loyalty?.data.Traits.GroundCombatModifier ?? 0f);

        internal float UnitMaxHPWith(float groundCombatModifier)
            => UnitHP * (1 + LevelBonus * Level) * (1 + groundCombatModifier);

        [XmlIgnore] public float HP
        {
            get
            {
                if (Units == null)
                    return MaxHP;
                float total = 0f;
                for (int i = 0; i < Units.Count; ++i)
                    total += Units[i].HP;
                return total;
            }
        }

        [XmlIgnore] public float MaxHP => TotalUnits * UnitMaxHP;

        [XmlIgnore] public bool IsDead => HP <= 0f;

        public bool BelowFallBackShare(bool defending)
            => Loyalty != null && HP < Loyalty.FallBackShare(this, defending) * MaxHP;

        public bool MayLandOn(Planet planet) => GroundFight.OnOwnersSide(this, planet) || !BelowFallBackShare(defending: false);

        [XmlIgnore] public float Strength
        {
            get
            {
                if (!RatedBy(Loyalty))
                    return FormulaStrength(livingOnly: true);
                float full = FormulaStrength(livingOnly: false);
                return full > 0f ? Loyalty.RatedStrength(this) * FormulaStrength(livingOnly: true) / full : 0f;
            }
        }

        [XmlIgnore] public float ActualStrengthMax => RatedBy(Loyalty) ? Loyalty.RatedStrength(this) : FormulaStrength(livingOnly: false);

        public float StrengthFor(Empire empire) => RatedBy(empire) ? empire.RatedStrength(this) : FormulaStrengthFor(empire);

        // a troop strength as the screens show it, a whole number (4065)
        public static string StrDisplayOf(float strength) => MathF.Round(strength, MidpointRounding.AwayFromZero).String(0);
        [XmlIgnore] public string StrDisplay => StrDisplayOf(Strength);
        public string StrDisplayFor(Empire empire) => StrDisplayOf(StrengthFor(empire));

        public void StrengthsFor(Empire empire, out float vsSoldiers, out float vsVehicles)
        {
            RatedForce rated = RatedBy(empire) ? empire.RateSquad(this) : FormulaStrengthsFor(empire);
            vsSoldiers = rated.VsSoldiers;
            vsVehicles = RatedBy(empire) ? empire.VehicleStrengthOf(rated) : rated.VsVehicles;
        }

        static bool RatedBy(Empire empire) => empire is { IsFaction: false };

        internal float FormulaStrength(bool livingOnly)
        {
            Defenses(livingOnly, out float armor, out float shields, out float heals);
            return StrengthOf((livingOnly ? HP : MaxHP) + heals * ReferenceHealTime, RatedDamagePerSecond(Loyalty, livingOnly), armor, IsVehicle,
                              shields, AverageSpeed(livingOnly));
        }

        internal float FormulaStrengthFor(Empire empire)
        {
            Defenses(livingOnly: false, out float armor, out float shields, out float heals);
            return StrengthOf(TotalUnits * UnitMaxHPWith(empire?.data.Traits.GroundCombatModifier ?? 0f) + heals * ReferenceHealTime,
                              RatedDamagePerSecond(empire, livingOnly: false), armor, IsVehicle, shields, AverageSpeed(livingOnly: false));
        }

        internal RatedForce FormulaStrengthsFor(Empire empire)
        {
            Defenses(livingOnly: false, out float armor, out float shields, out float heals);
            float hp = TotalUnits * UnitMaxHPWith(empire?.data.Traits.GroundCombatModifier ?? 0f) + heals * ReferenceHealTime;
            GroundDamagesPerSecond(empire, livingOnly: false, aimed: true, figure: -1, out float soft, out float hard);
            float speed = AverageSpeed(livingOnly: false);
            float vsVehicles = StrengthOf(hp, hard, armor, IsVehicle, shields, speed);
            return new RatedForce(StrengthOf(hp, soft, armor, IsVehicle, shields, speed), vsVehicles, vsVehicles);
        }

        internal ulong LoadoutKey()
        {
            ulong key = Mix(14695981039346656037UL, Name);
            key = Mix(key, (ulong)Level);
            if (Units == null)
                return Mix(Mix(key, 1UL), ResourceManager.PremadeTroopDesign(Name)?.Name);
            for (int i = 0; i < Units.Count; ++i)
            {
                TroopUnit unit = Units[i];
                key = Mix(key, unit.KeepsRange ? 3UL : 2UL);
                key = Mix(key, unit.HoldsGround ? 5UL : 4UL);
                for (int s = 0; s < unit.WeaponSlots; ++s)
                    key = Mix(key, unit.WeaponIn(s));
                for (int p = 0; p < unit.Pieces; ++p)
                    key = Mix(key, unit.PieceAt(p));
            }
            return Mix(key, KeepsFormation ? 7UL : 6UL);
        }

        internal static ulong Mix(ulong key, string text) => Mix(key, (ulong)(uint)(text?.GetHashCode() ?? 0) + 7UL);

        internal static ulong Mix(ulong key, ulong value) => (key ^ value) * 1099511628211UL;

        public static float ReferenceShot(bool vehicle) => vehicle ? ReferenceHardShot : ReferenceSoftShot;

        public static float ReferenceShotThroughArmor(float armor, bool vehicle)
        {
            float shot = ReferenceShot(vehicle);
            return Math.Max(shot - armor, 0f) * (1f - ReferenceCritChance) + shot * ReferenceCritChance;
        }

        public static float Evasion(float speed)
            => speed > 0f ? GroundFight.ReferenceHitChance / Math.Max(GroundFight.ReferenceHitChance - speed, GroundFight.LeastHitChance) : 1f;

        public static float StrengthOf(float hp, float damagePerSecond, float armor, bool vehicle, float shields = 0f, float speed = 0f)
        {
            if (hp <= 0f || damagePerSecond <= 0f)
                return 0f;
            float effectiveHP = (hp * ReferenceShot(vehicle) / ReferenceShotThroughArmor(armor, vehicle) + shields) * Evasion(speed);
            float strength = ReferenceSquadStrength
                           * (float)Math.Sqrt(effectiveHP * damagePerSecond / (ReferenceSquadHP * ReferenceSquadDPS));
            return float.IsFinite(strength) ? strength : 0f;
        }

        // the empire's troop strength bonus changed: each living unit moves as much as its max did, never below 1 strength
        public void MoveStrengthWithMax(float groundCombatModifierBefore)
        {
            float max = UnitMaxHP;
            float change = max - UnitMaxHPWith(groundCombatModifierBefore);
            for (int i = 0; i < Units.Count; ++i)
            {
                TroopUnit unit = Units[i];
                if (unit.Alive)
                    unit.HP = (unit.HP + change).Clamped(Math.Min(Math.Min(unit.HP, HPPerStrength), max), max);
            }
        }

        public void FillUnits(TroopDesign design)
        {
            float hp = UnitMaxHP;
            KeepsFormation = design?.KeepFormation == true;
            OwnResolve = design?.Resolve ?? TroopDesign.DoctrineResolve;
            Units = new(SquadSize);
            for (int i = 0; i < SquadSize; ++i)
            {
                int figure = FigureOf(i);
                var unit = new TroopUnit { HP = hp, Weapon = design?.WeaponOf(figure),
                                           Equipment = design?.GearOf(figure), KeepsRange = design?.ClosesIn(figure) == false,
                                           HoldsGround = design?.BacksAway(figure) == false, Figure = figure };
                unit.SetMoreSlots(WeaponSlotCount, GearSlotCount);
                for (int s = 1; s < WeaponSlotCount; ++s)
                    unit.MoreWeapons[s - 1] = design?.WeaponAt(figure, s);
                for (int s = 1; s < GearSlotCount; ++s)
                    unit.MoreGear[s - 1] = design?.GearAt(figure, s);
                Units.Add(unit);
            }
        }

        public bool Wears(TroopDesign design) => design != null && design.Name == Design && WearsLoadoutOf(design);

        public bool WearsLoadoutOf(TroopDesign design)
        {
            if (design == null || Units == null || design.Troop != Name
                || KeepsFormation != design.KeepFormation || OwnResolve != design.Resolve)
                return false;
            for (int i = 0; i < Units.Count; ++i)
            {
                TroopUnit unit = Units[i];
                if (unit.KeepsRange == design.ClosesIn(unit.Figure) || unit.HoldsGround == design.BacksAway(unit.Figure)
                    || unit.WeaponSlots != WeaponSlotCount || unit.Pieces != GearSlotCount)
                    return false;
                for (int s = 0; s < unit.WeaponSlots; ++s)
                    if (!SameItem(unit.WeaponIn(s), design.WeaponAt(unit.Figure, s)))
                        return false;
                for (int s = 0; s < GearSlotCount; ++s)
                    if (!SameItem(unit.PieceAt(s), design.GearAt(unit.Figure, s)))
                        return false;
            }
            return true;
        }

        static bool SameItem(string a, string b) => a.IsEmpty() ? b.IsEmpty() : a == b;

        public IWeaponTemplate UnitWeapon(TroopUnit unit)
        {
            return ResourceManager.GetGroundWeaponOrNull(unit.Weapon);
        }

        public IWeaponTemplate UnitWeapon(TroopUnit unit, int slot) => ResourceManager.GetGroundWeaponOrNull(unit.WeaponIn(slot));

        public static GroundGear PieceOf(TroopUnit unit, int index)
            => ResourceManager.GetGroundGear(unit.PieceAt(index), out GroundGear piece) ? piece : null;

        public int ArmorOf(TroopUnit unit)
        {
            int armor = UnitArmor;
            if (unit == null)
                return armor;
            for (int p = 0; p < unit.Pieces; ++p)
                if (PieceOf(unit, p) is { } piece)
                    armor += piece.Armor;
            return armor;
        }

        public int ResistOf(TroopUnit unit)
        {
            int resist = UnitAPResist;
            if (unit == null)
                return resist;
            for (int p = 0; p < unit.Pieces; ++p)
                if (PieceOf(unit, p) is { } piece)
                    resist += piece.APResist;
            return resist;
        }

        public float SpeedOf(TroopUnit unit)
        {
            float speed = UnitSpeed;
            if (unit != null)
            {
                bool airborne = IsAirborne;
                for (int p = 0; p < unit.Pieces; ++p)
                    if (PieceOf(unit, p) is { } piece)
                        speed += piece.SpeedOn(airborne);
                for (int s = 0; s < unit.WeaponSlots; ++s)
                    if (UnitWeapon(unit, s) is { } weapon)
                        speed += WeaponTemplate.GroundSpeedOn(weapon, airborne);
            }
            return Math.Max(speed, 0f);
        }

        public static bool IsStabilized(TroopUnit unit)
        {
            for (int p = 0; p < unit.Pieces; ++p)
                if (PieceOf(unit, p) is { Stabilized: true })
                    return true;
            return false;
        }

        public struct AimStats
        {
            public bool Stabilized;
            public float HitChanceBonus;

            public void Add(GroundGear piece)
            {
                Stabilized |= piece.Stabilized;
                HitChanceBonus += piece.HitChanceBonus;
            }
        }

        public static AimStats AimOfPieces(TroopUnit unit)
        {
            var aim = new AimStats();
            if (unit == null)
                return aim;
            for (int p = 0; p < unit.Pieces; ++p)
                if (PieceOf(unit, p) is { } piece)
                    aim.Add(piece);
            return aim;
        }

        public struct ShieldStats
        {
            public float Max;
            public float Rate;
            public float CombatRate;
            public float Delay;

            public void Add(GroundGear piece)
            {
                Max += piece.ShieldPowerMax;
                Rate += piece.ShieldRechargeRate;
                CombatRate += piece.ShieldRechargeCombatRate;
                Delay = Math.Max(Delay, piece.ShieldRechargeDelay);
            }
        }

        public static ShieldStats ShieldOfPieces(TroopUnit unit)
        {
            var shield = new ShieldStats();
            if (unit == null)
                return shield;
            for (int p = 0; p < unit.Pieces; ++p)
                if (PieceOf(unit, p) is { } piece)
                    shield.Add(piece);
            return shield;
        }

        public float ShieldMaxOf(TroopUnit unit) => ShieldOfPieces(unit).Max;

        public const float ReferenceHealTime = 20f;

        public static float HealRateOf(TroopUnit unit)
        {
            float rate = 0f;
            if (unit == null)
                return rate;
            for (int p = 0; p < unit.Pieces; ++p)
                if (PieceOf(unit, p) is { } piece)
                    rate += piece.HealPerSecond;
            return rate;
        }

        public float SquadHealRate(bool livingOnly)
        {
            if (Units == null)
                return 0f;
            float rate = 0f;
            for (int i = 0; i < Units.Count; ++i)
            {
                if (!livingOnly || Units[i].Alive)
                    rate += HealRateOf(Units[i]);
            }
            return rate;
        }

        public void HealInFight(float dt)
        {
            if (Units == null)
                return;
            float max = UnitMaxHP;
            bool wounded = false;
            for (int i = 0; i < Units.Count && !wounded; ++i)
                wounded = Units[i].Alive && Units[i].HP < max;
            if (!wounded)
                return;
            float heal = SquadHealRate(livingOnly: true) * dt;
            if (heal <= 0f)
                return;
            while (heal > 0f)
            {
                TroopUnit worst = null;
                for (int i = 0; i < Units.Count; ++i)
                {
                    TroopUnit unit = Units[i];
                    if (unit.Alive && unit.HP < max && (worst == null || unit.HP < worst.HP))
                        worst = unit;
                }
                if (worst == null)
                    return;
                float given = Math.Min(heal, max - worst.HP);
                worst.HP += given;
                heal -= given;
            }
        }

        double ShieldClock => Loyalty?.Universe?.SimSeconds ?? 0.0;

        static float ShieldLeft(TroopUnit unit, in ShieldStats shield, double now)
        {
            if (shield.Max <= 0f)
                return 0f;
            if (unit.ShieldSpent <= 0f)
                return shield.Max;
            float since = (float)Math.Max(now - unit.ShieldHitAt, 0.0);
            float regained = shield.CombatRate * Math.Min(since, shield.Delay) + shield.Rate * Math.Max(since - shield.Delay, 0f);
            return (shield.Max - unit.ShieldSpent + regained).Clamped(0f, shield.Max);
        }

        public float ShieldOf(TroopUnit unit) => ShieldLeft(unit, ShieldOfPieces(unit), ShieldClock);

        public bool ShieldLeftOf(TroopUnit unit, out float left, out float max)
        {
            ShieldStats shield = ShieldOfPieces(unit);
            max = shield.Max;
            left = ShieldLeft(unit, shield, ShieldClock);
            return max > 0f;
        }

        public float SoakWithShield(TroopUnit unit, float damage)
        {
            ShieldStats shield = ShieldOfPieces(unit);
            if (shield.Max <= 0f || damage <= 0f)
                return damage;
            double now = ShieldClock;
            float left = ShieldLeft(unit, shield, now);
            float soaked = Math.Min(left, damage);
            unit.ShieldSpent = shield.Max - (left - soaked);
            unit.ShieldHitAt = now;
            return damage - soaked;
        }

        void Defenses(bool livingOnly, out float averageArmor, out float shields, out float heals)
        {
            averageArmor = UnitArmor;
            shields = 0f;
            heals = 0f;
            if (Units == null)
                return;
            float armor = 0f;
            int counted = 0;
            for (int i = 0; i < Units.Count; ++i)
            {
                TroopUnit unit = Units[i];
                if (livingOnly && !unit.Alive)
                    continue;
                armor += UnitArmor;
                for (int p = 0; p < unit.Pieces; ++p)
                {
                    if (PieceOf(unit, p) is not { } piece)
                        continue;
                    armor += piece.Armor;
                    shields += piece.ShieldPowerMax;
                    heals += piece.HealPerSecond;
                }
                ++counted;
            }
            if (counted > 0)
                averageArmor = armor / counted;
        }

        public void SettleShields()
        {
            if (Units == null)
                return;
            double now = ShieldClock;
            for (int i = 0; i < Units.Count; ++i)
            {
                TroopUnit unit = Units[i];
                unit.ShieldHitAgo = 0f;
                if (unit.ShieldSpent <= 0f)
                    continue;
                ShieldStats shield = ShieldOfPieces(unit);
                if (ShieldLeft(unit, shield, now) >= shield.Max)
                    unit.ShieldSpent = 0f;
                else
                    unit.ShieldHitAgo = (float)(now - unit.ShieldHitAt);
            }
        }

        public float TotalShields(bool livingOnly)
        {
            if (Units == null)
                return 0f;
            float shields = 0f;
            for (int i = 0; i < Units.Count; ++i)
            {
                if (!livingOnly || Units[i].Alive)
                    shields += ShieldMaxOf(Units[i]);
            }
            return shields;
        }

        public float AverageArmor(bool livingOnly)
        {
            if (Units == null)
                return UnitArmor;
            float armor = 0f;
            int counted = 0;
            for (int i = 0; i < Units.Count; ++i)
            {
                if (livingOnly && !Units[i].Alive)
                    continue;
                armor += ArmorOf(Units[i]);
                ++counted;
            }
            return counted > 0 ? armor / counted : UnitArmor;
        }

        public float AverageResist(bool livingOnly)
        {
            if (Units == null)
                return UnitAPResist;
            float resist = 0f;
            int counted = 0;
            for (int i = 0; i < Units.Count; ++i)
            {
                if (livingOnly && !Units[i].Alive)
                    continue;
                resist += ResistOf(Units[i]);
                ++counted;
            }
            return counted > 0 ? resist / counted : UnitAPResist;
        }

        [XmlIgnore] public float SlowestSpeed
        {
            get
            {
                if (Units == null || Units.Count == 0)
                    return UnitSpeed;
                float slowest = float.MaxValue;
                for (int i = 0; i < Units.Count; ++i)
                    slowest = Math.Min(slowest, SpeedOf(Units[i]));
                return slowest;
            }
        }

        [XmlIgnore] public float FastestSpeed
        {
            get
            {
                if (Units == null || Units.Count == 0)
                    return UnitSpeed;
                float fastest = 0f;
                for (int i = 0; i < Units.Count; ++i)
                    fastest = Math.Max(fastest, SpeedOf(Units[i]));
                return fastest;
            }
        }

        public float LevelDamageMultiplier => 1f + LevelBonus * Level;

        public int LivingUnits
        {
            get
            {
                int living = 0;
                if (Units != null)
                    for (int i = 0; i < Units.Count; ++i)
                        if (Units[i].Alive) ++living;
                return living;
            }
        }

        public int TotalUnits => Units?.Count ?? SquadSize;

        TroopDesign TemplateDesign => Units == null ? ResourceManager.PremadeTroopDesign(Name) : null;

        string UnitWeaponName(TroopDesign premade, int unitIndex, int slot)
        {
            if (Units != null)
                return slot < Units[unitIndex].WeaponSlots ? Units[unitIndex].WeaponIn(slot) : null;
            return premade?.WeaponAt(FigureOf(unitIndex), slot);
        }

        int UnitWeaponSlots(int unitIndex) => Units != null ? Units[unitIndex].WeaponSlots : WeaponSlotCount;

        bool UnitFights(int unitIndex) => Units == null || Units[unitIndex].Alive;

        public float GroundDamagePerSecond(Empire empire, bool hard)
        {
            GroundDamagesPerSecond(empire, livingOnly: true, aimed: false, figure: -1, out float soft, out float hardDps);
            return hard ? hardDps : soft;
        }

        public void TeamDamagePerSecond(Empire empire, int figure, out float soft, out float hard)
            => GroundDamagesPerSecond(empire, livingOnly: true, aimed: false, figure, out soft, out hard);

        public string GroundDamagePerSecondText(Empire empire, int decimals)
        {
            GroundDamagesPerSecond(empire, livingOnly: true, aimed: false, figure: -1, out float soft, out float hard);
            return WeaponTemplate.SoftHardText(soft, hard, decimals);
        }

        float RatedDamagePerSecond(Empire empire, bool livingOnly)
        {
            GroundDamagesPerSecond(empire, livingOnly, aimed: true, figure: -1, out float soft, out float hard);
            return (soft + hard) / 2f;
        }

        void GroundDamagesPerSecond(Empire empire, bool livingOnly, bool aimed, int figure, out float soft, out float hard)
        {
            soft = 0f;
            hard = 0f;
            bool airborne = aimed && IsAirborne;
            TroopDesign premade = TemplateDesign;
            for (int i = 0; i < TotalUnits; ++i)
            {
                if ((livingOnly && !UnitFights(i)) || (figure >= 0 && FigureOf(i) != figure))
                    continue;
                TroopUnit unit = Units?[i];
                AimStats aim = AimOfPieces(unit);
                float speed = !aimed ? 0f : unit != null ? SpeedOf(unit) : TemplateSpeedOf(premade, i);
                IWeaponTemplate lead = aimed ? ResourceManager.GetGroundWeaponOrNull(UnitWeaponName(premade, i, 0)) : null;
                for (int s = 0; s < UnitWeaponSlots(i); ++s)
                {
                    if (!ResourceManager.GetGroundWeapon(UnitWeaponName(premade, i, s), out IWeaponTemplate w))
                        continue;
                    float softHit = GroundFight.HitChanceFactor(w, aim.HitChanceBonus, aimed ? GroundFight.ReferenceSoldierSpeed : 0f);
                    float hardHit = GroundFight.HitChanceFactor(w, aim.HitChanceBonus, aimed ? GroundFight.ReferenceVehicleSpeed : 0f);
                    float softDps = WeaponTemplate.GroundDamagePerSecond(w, empire?.data, hard: false) * softHit;
                    float hardDps = WeaponTemplate.GroundDamagePerSecond(w, empire?.data, hard: true) * hardHit;
                    if (aimed)
                    {
                        float aimFactor = GroundFight.AimFactor(w, lead, unit is { KeepsRange: true }, speed, Level, aim.Stabilized);
                        softDps *= aimFactor * GroundFight.SoldierHitShare(w);
                        hardDps *= aimFactor * GroundFight.VehicleHitShare(w, airborne, airShare: 0f);
                    }
                    soft += softDps;
                    hard += hardDps;
                }
            }
            soft *= LevelDamageMultiplier;
            hard *= LevelDamageMultiplier;
        }

        float AverageSpeed(bool livingOnly)
        {
            TroopDesign premade = TemplateDesign;
            float total = 0f;
            int counted = 0;
            for (int i = 0; i < TotalUnits; ++i)
            {
                if (livingOnly && !UnitFights(i))
                    continue;
                TroopUnit unit = Units?[i];
                total += unit != null ? SpeedOf(unit) : TemplateSpeedOf(premade, i);
                ++counted;
            }
            return counted > 0 ? total / counted : 0f;
        }

        float TemplateSpeedOf(TroopDesign premade, int unitIndex)
        {
            float speed = UnitSpeed;
            for (int s = 0; s < UnitWeaponSlots(unitIndex); ++s)
                if (ResourceManager.GetGroundWeapon(UnitWeaponName(premade, unitIndex, s), out IWeaponTemplate w))
                    speed += WeaponTemplate.GroundSpeedOn(w, IsAirborne);
            return Math.Max(speed, 0f);
        }

        sealed record WeaponNamesCache(object[] From, Language Language, string Names);

        WeaponNamesCache NamesCache;

        object WeaponNameSource(TroopDesign premade, int unitIndex, int slot)
        {
            string weapon = UnitWeaponName(premade, unitIndex, slot);
            if (weapon.IsEmpty())
                return null;
            return ResourceManager.GetGroundWeapon(weapon, out IWeaponTemplate w) ? w : weapon;
        }

        object SlotNameSource(TroopDesign premade, int index)
        {
            int unit = index / MostWeaponSlots;
            int slot = index % MostWeaponSlots;
            return slot < UnitWeaponSlots(unit) ? WeaponNameSource(premade, unit, slot) : null;
        }

        public string WeaponNames()
        {
            TroopDesign premade = TemplateDesign;
            int units = TotalUnits;
            int count = units * MostWeaponSlots;
            WeaponNamesCache cache = NamesCache;
            if (cache != null && cache.From.Length == count && cache.Language == GlobalStats.Language)
            {
                bool same = true;
                for (int i = 0; same && i < count; ++i)
                    same = cache.From[i] == SlotNameSource(premade, i);
                if (same)
                    return cache.Names;
            }

            var from = new object[count];
            var names = new Array<string>();
            for (int i = 0; i < count; ++i)
            {
                object source = SlotNameSource(premade, i);
                from[i] = source;
                if (source is IWeaponTemplate w)
                    names.AddUnique(WeaponTemplate.GroundDisplayName(w));
                else if (source is string weapon)
                    names.AddUnique(weapon);
            }
            string joined = string.Join(", ", names);
            NamesCache = new(from, GlobalStats.Language, joined);
            return joined;
        }

        internal bool DamageUnit(TroopUnit unit, float damage)
        {
            unit.HP -= damage;
            if (unit.HP.LessOrEqual(0f))
                unit.HP = 0f;
            return !unit.Alive;
        }

        // the weakest living unit takes the damage first, so units die one at a time
        internal float DamageUnits(float damage)
        {
            while (damage > 0f && WeakestLivingUnit() is TroopUnit unit)
            {
                damage = SoakWithShield(unit, damage);
                float dealt = Math.Min(unit.HP, damage);
                unit.HP -= dealt;
                damage -= dealt;
                if (unit.HP.LessOrEqual(0f))
                    unit.HP = 0f;
            }
            return damage;
        }

        TroopUnit WeakestLivingUnit()
        {
            TroopUnit weakest = null;
            for (int i = 0; i < Units.Count; ++i)
            {
                TroopUnit unit = Units[i];
                if (unit.Alive && (weakest == null || unit.HP < weakest.HP))
                    weakest = unit;
            }
            return weakest;
        }

        // healing tops up the wounded units first, then brings dead units back one at a time
        float HealUnits(float amount, float max, bool alive)
        {
            for (int i = 0; i < Units.Count && amount > 0f; ++i)
            {
                TroopUnit unit = Units[i];
                if (unit.Alive != alive)
                    continue;
                float before = unit.HP;
                unit.HP = Math.Min(before + amount, max);
                amount -= Math.Max(unit.HP - before, 0f);
            }
            return amount;
        }

        // @param forceLaunch if true, then even wounded troops will be launched
        public Ship Launch(bool forceLaunch = false)
        {
            return HostPlanet != null ? LaunchToSpace(forceLaunch) : null;
        }

        // Launch a troop which was created in a planet but there was no room for it.
        public Ship Launch(Planet planet)
        {
            return CreateShipForTroop(planet);
        }

        // tries to launch troop to space, returns null on failure
        // @param forceLaunch if true, always tries to launch, even if troops are wounded
        Ship LaunchToSpace(bool forceLaunch = false)
        {
            if (!forceLaunch && !CanLaunchOutsideFight)
                return null;
            if (HostPlanet?.Troops.TryRemoveTroopToLaunch(this) != true)
                return null;

            LandedThisTurn = false;
            Ship troopShip = CreateShipForTroop(HostPlanet);
            HostPlanet = null;
            return troopShip;
        }

        internal void LaunchFallenBack()
        {
            Planet planet = HostPlanet;
            if (planet == null || !planet.Troops.TryRemoveTroop(this, quiet: true))
                return;

            LandedThisTurn = false;
            Ship troopShip = CreateShipForTroop(planet);
            HostPlanet = null;
            if (troopShip != null)
                FlyToHeal(troopShip, IsVehicle);
        }

        static void FlyToHeal(Ship troopShip, bool vehicle)
        {
            Empire owner = troopShip.Loyalty;
            Vector2 at = troopShip.Position;
            float range = troopShip.SensorRange;
            if (vehicle ? owner.FindShipAt(at, range, out Ship berth, HasFreeTroopBayAndRoom)
                        : owner.FindShipAt(at, range, out berth, HasSickbayWithRoom))
                troopShip.AI.OrderRebaseToShip(berth);
            else if (!owner.isPlayer)
                troopShip.AI.OrderRebaseToNearest();
        }

        static bool HasSickbayWithRoom(Ship ship) => ship.HealPerTurn >= 1f && HasRoomToHeal(ship);

        static bool HasFreeTroopBayAndRoom(Ship ship) => ship.Carrier.HasTroopBays && HasRoomToHeal(ship) && ship.HasFreeTroopBay;

        static bool HasRoomToHeal(Ship ship)
            => ship.Active && !ship.IsLanding && !ship.TroopsAreBoardingShip
               && ship.Carrier.NumTroopsInShipAndInSpace + ship.NumTroopsRebasingHere < ship.TroopCapacity;

        Ship CreateShipForTroop(Planet planet)
        {
            if (Loyalty.data.DefaultTroopShip.IsEmpty())
                Log.Error($"{Loyalty.Name} has no DefaultTroopShip !");
            
            Vector2 createAt = planet.Position + planet.Random.Vector2D(planet.Radius * 0.75f);
            return Ship.CreateTroopShipAtPoint(planet.Universe, Loyalty.data.DefaultTroopShip, Loyalty, createAt, this, LaunchPlan.Planet);
        }

        public bool TryLandTroop(Planet planet)
        {
            planet ??= HostPlanet;
            return planet.RoomForSquads(Loyalty) > 0 && MayLandOn(planet) && LandOn(planet);
        }

        // FB - For newly recruited troops (so they will be able to launch immediately)
        public bool PlaceNewTroop(Planet planet)
        {
            return planet.RoomForSquads(Loyalty) > 0 && LandOn(planet, resetMove: false);
        }

        public bool TrySpawnOn(Planet planet)
        {
            return planet.RoomForSquads(Loyalty) > 0 && LandOn(planet);
        }

        bool LandOn(Planet planet, bool resetMove = true)
        {
            planet.AddTroop(this);
            RemoveTroopFromHostShip();
            facingRight = !GroundFight.OnOwnersSide(this, planet);
            if (resetMove)
                LandedThisTurn = true;

            planet.SetInGroundCombat(Loyalty, notify: true);
            return true;
        }

        void RemoveTroopFromHostShip()
        {
            if (HostShip == null)
                return;

            HostShip.RemoveAnyTroop(this);

            // Remove the ship if it was the default single troop. They are designed to vanish once landing the troop.
            // Assault Shuttles are designed to try to get back to their hangars
            // but not when a boarder of another empire leaves it
            if (HostShip.Loyalty == Loyalty && (HostShip.IsDefaultTroopShip || HostShip.IsDefaultAssaultShuttle && !HostShip.IsHangarShip))
            {
                HostShip.QueueTotalRemoval();
                HostShip = null;
            }
        }

        public void LandOnShip(Ship ship)
        {
            RefitHome = null;
            RemoveTroopFromHostShip();
            ship.AddTroop(this);

            // new host ship since the troop has landed on a new ship
            // NOTE: it is completely fine if this is an enemy ship
            HostShip = ship; 
        }
    }
}