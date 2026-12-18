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
        [StarData] public int num_attack_frames;
        [StarData] public int idle_x_offset;
        [StarData] public int idle_y_offset;
        [StarData] public int attack_width = 128;
        [StarData] public string attack_path;
        [StarData] public bool facingRight;
        [StarData] public string Description;
        [StarData] public int BoardingStrength;
        [StarData] public float MovingTimer = 1f;
        [StarData] public bool MovedThisTurn;
        [StarData] public bool LandedThisTurn;
        [StarData] public string TexturePath;
        [StarData] public bool Idle = true;
        [StarData] public int WhichFrame = 1;
        [XmlElement(ElementName = "Strength")] public float BaseStrength;
        [StarData] public int HardAttack;
        [StarData] public int SoftAttack;
        [StarData] public string Class;
        [StarData] public TargetType TargetType;
        public bool Airborne;
        [StarData] public float Cost;
        [StarData] public string Type;
        [StarData] public int UnitCount;
        [StarData] public int Soldiers;
        [StarData] public int WeaponSlots;
        [StarData] public int GearSlots;
        [StarData] public string Design;
        [StarData] [XmlIgnore] public string RefitTo;
        [StarData] [XmlIgnore] public Ship RefitHome;
        [StarData] public float UnitHP;
        [StarData] public float UnitArmor;
        [StarData(DefaultValue = DefaultUnitSpeed)] public float UnitSpeed = DefaultUnitSpeed;
        [StarData] [XmlIgnore] public Array<TroopUnit> Units;

        // The [XmlIgnore] is required because we load some Troop data from XML
        [StarData] [XmlIgnore] public Empire Loyalty;
        
        // Consumption of food per turn (or prod, if cybernetic)
        public const float Consumption = 0.1f;

        [StarData] [XmlIgnore] public Planet HostPlanet { get; private set; }
        [StarData] [XmlIgnore] public Ship HostShip { get; private set; }

        [XmlIgnore] public Rectangle FromRect { get; private set; }
        [XmlIgnore] public Rectangle ClickRect { get; private set; }
        [XmlIgnore] public bool Hovered;

        [XmlIgnore] float UpdateTimer;
        [XmlIgnore] public string DisplayName   => DisplayNameEmpire(Loyalty);
        [XmlIgnore] public bool CanMove         => !MovedThisTurn && !LandedThisTurn;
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
        [XmlIgnore] public bool IsCreature => ResourceManager.PremadeTroopDesign(Name)?.IsCreature == true;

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
                return ResourceManager.TroopBodyCost(Name) + items * SoldierShare;
            }
        }

        SpriteSystem.TextureAtlas TroopAnim;
        SpriteSystem.TextureAtlas FramesFrom;
        SubTexture[] IdleFrames;
        SubTexture[] AttackFrames;

        void InitializeAtlas(GameScreen screen)
        {
            TroopAnim = screen.TransientContent.LoadTextureAtlas(FramesFolder);
        }

        [XmlIgnore] string FramesFolder => Path.GetDirectoryName("Textures/Troops/" + TexturePath).NormalizedFilePath();

        [XmlIgnore] public Color? SquadColor => TroopDesign.TeamColor(Loyalty, Name, Design, 0);

        public Color? UnitColor(TroopUnit unit) => TroopDesign.TeamColor(Loyalty, Name, Design, unit?.Figure ?? 0);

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

        public SubTexture IconPaint
            => PaintIn(ref PicturesPaint, ResourceManager.RootContent, "Pictures")?.Of(IconTexture, "Textures/TroopIcons");

        public SubTexture PicturePaint(string texture)
        {
            SubTexture picture = texture.IsEmpty() ? null : ResourceManager.TextureOrNull(texture);
            if (picture == null)
                return null;
            string folder = Path.GetDirectoryName(texture).NormalizedFilePath();
            return PaintIn(ref PicturesPaint, ResourceManager.RootContent, "Pictures")
                ?.Of(picture, folder.IsEmpty() ? "Textures" : "Textures/" + folder);
        }

        SubTexture GetAnimation(string name)
        {
            return TroopAnim != null && name != null
                && TroopAnim.TryGetTexture(Path.GetFileName(name), out SubTexture t) ? t : null;
        }

        SubTexture GetDefaultTex() => GetAnimation(TexturePath) ?? ResourceManager.RootContent.DefaultTexture();
        SubTexture GetIdleTex(int whichFrame) => GetAnimation($"{idle_path}{whichFrame:00}") ?? GetDefaultTex();
        SubTexture GetAttackTex(int whichFrame) => GetAnimation($"{attack_path}{whichFrame:00}") ?? GetDefaultTex();

        public SubTexture UnitFrame(UniverseState us, bool attacking, float share)
        {
            if (TroopAnim == null || TroopAnim.IsDisposed)
                InitializeAtlas(us.Screen);
            if (!animated)
                return GetDefaultTex();

            if (FramesFrom != TroopAnim)
            {
                FramesFrom = TroopAnim;
                IdleFrames = AttackFrames = null;
            }
            SubTexture[] frames = attacking ? (AttackFrames ??= LoadFrames(attacking: true))
                                            : (IdleFrames ??= LoadFrames(attacking: false));
            if (frames.Length == 0)
                return GetDefaultTex();
            return frames[((int)(share * frames.Length)).Clamped(0, frames.Length - 1)];
        }

        SubTexture[] LoadFrames(bool attacking)
        {
            var frames = new SubTexture[Math.Max(attacking ? num_attack_frames : num_idle_frames, 0)];
            for (int i = 0; i < frames.Length; ++i)
                frames[i] = attacking ? GetAttackTex(first_frame + i) : GetIdleTex(first_frame + i);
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

        public void DoAttack()
        {
            Idle       = false;
            WhichFrame = first_frame;
        }

        public string StrengthText => $"Strength: {Strength.String(1)}";

        public void Draw(UniverseState us, SpriteBatch batch, Vector2 pos, Vector2 size)
        {
            Draw(us, batch, new Rectangle(pos, size));
        }

        public void SetCombatScreenRect(PlanetGridSquare tile, int width)
        {
            Rectangle rect = tile.ClickRect;
            if (tile.TroopsHere.Count < 2 && !tile.CombatBuildingOnTile)
            {
                ClickRect = new Rectangle(rect.X + rect.Width / 2 - width / 2,
                                       rect.Y + rect.Height / 2 - width / 2,
                                       width, width);
            }
            else
            {
                if (tile.TroopsHere[0] == this)
                {
                    ClickRect = new Rectangle(rect.X + rect.Width / 2 + width / 10,
                                               rect.Y + (int)(rect.Height / 1.33) - width / 2,
                                               (int)(width * 0.8), (int)(width * 0.8));
                }
                else
                {
                    ClickRect = new Rectangle(rect.X + rect.Width / 2 - (int)(width / 1.2f),
                                              rect.Y + rect.Height / 3 - width / 2,
                                               (int)(width * 0.8), (int)(width * 0.8));
                }
            }
        }

        public void SetColonyScreenRect(PlanetGridSquare tile)
        {
            Rectangle rect = tile.ClickRect;
            if (tile.TroopsHere.Count < 2)
            {
                ClickRect = new Rectangle(rect.X + rect.Width - 48, rect.Y, 48, 48);
            }
            else // 2 troops on tile
            {
                if (tile.TroopsHere[0] == this)
                    ClickRect = new Rectangle(rect.X + rect.Width - 48, rect.Y + 36, 48, 48);
                else
                    ClickRect = new Rectangle(rect.X, rect.Y, 48, 48);
            }
        }

        public void FaceEnemy(PlanetGridSquare targetTile, PlanetGridSquare ourTile)
        {
            if (targetTile != ourTile)
                facingRight = targetTile.X >= ourTile.X;
            else // troops are on the same tile
                facingRight = ClickRect.X < ourTile.ClickRect.X + ClickRect.Width / 2;
        }

        public void Draw(UniverseState us, SpriteBatch sb, Rectangle drawRect) => Draw(us, sb, drawRect, SquadColor);

        public void Draw(UniverseState us, SpriteBatch sb, Rectangle drawRect, Color? color)
        {
            // TransientContent.Unload() (load-from-in-game) disposes the cached atlas;
            // without the IsDisposed check the stale ref serves x_red forever.
            if (TroopAnim == null || TroopAnim.IsDisposed)
                InitializeAtlas(us.Screen);

            SubTexture tex = !animated ? GetDefaultTex() : Idle ? GetIdleTex(WhichFrame) : GetAttackTex(WhichFrame);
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
            int width = Idle ? tex.Width : attack_width;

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

        public void SetFromRect(Rectangle from)
        {
            FromRect = from;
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

            if (!Idle)
            {
                UpdateTimer = 0.75f / num_attack_frames;
                if (WhichFrame >= num_attack_frames)
                {
                    WhichFrame = first_frame;
                    Idle = true;
                }
                else
                {
                    WhichFrame++;
                }
            }
            else
            {
                UpdateTimer = 1f / num_idle_frames;
                if (WhichFrame >= num_idle_frames)
                {
                    WhichFrame = first_frame;
                }
                else
                {
                    WhichFrame++;
                }
            }

            //Log.Write(ConsoleColor.Blue, $"Frame={WhichFrame} first={first_frame} idle={num_idle_frames} attack={num_attack_frames}");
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
        public void DamageTroop(float amount, Planet planet, PlanetGridSquare tile, out bool dead)
        {
            dead = false;
            DamageUnits(amount * HPPerStrength);
            if (IsDead)
            {
                // quiet: another path (orbital bombing, allied troop sweep, prior combat in same
                // tick) can pull this troop out of TroopsHere while Combat still holds a direct
                // ref. The troop is genuinely dead — caller marks dead=true and the Combat cleans
                // itself up — but TryRemoveTroop would otherwise spam Sentry on the second remove.
                planet.Troops.TryRemoveTroop(tile, this, quiet: true);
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

        public void KillTroop(Planet planet, PlanetGridSquare tile)
        {
            DamageTroop(float.MaxValue, planet, tile, out _);
        }

        public const float LevelBonus = 0.05f; // each level adds 5% to unit HP and weapon damage
        public const float HPPerStrength = 10f;
        public const float ReferenceSquadHP = 100f;
        public const float ReferenceSquadDPS = 4f;
        public const float ReferenceSquadStrength = 10f;
        public const float DefaultUnitSpeed = 5f;
        public const float ReferenceShotDamage = 2f;
        public const float LeastShotShareThroughArmor = 0.1f;

        public const int DefaultSquadSize = 20;
        public const int DefaultFireUnits = 10;
        public const int DefaultVehicleSquadSize = 4;
        public const int DefaultVehicleFireUnits = 3;
        public int SquadSize => Soldiers > 0 ? Soldiers : IsVehicle ? DefaultVehicleSquadSize : DefaultSquadSize;
        public int FireUnits => UnitCount > 0 ? UnitCount : IsVehicle ? DefaultVehicleFireUnits : DefaultFireUnits;
        public float SoldierShare => (float)FireUnits / TotalUnits;
        public const int FireteamSize = 4;
        public int TeamSize => IsVehicle ? 1 : FireteamSize;
        public int Figures => Math.Max(1, (SquadSize + TeamSize - 1) / TeamSize);
        public int FigureOf(int soldier) => soldier / TeamSize;
        public const int MostWeaponSlots = 6;
        public const int MostGearSlots = 4;
        public const int MostAirborneWeaponSlots = 3;
        public const int MostAirborneGearSlots = 2;
        [XmlIgnore] public bool IsAirborne
            => IsVehicle && (ResourceManager.GetTroopTemplate(Name, out Troop body) ? body.Airborne : Airborne);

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
        public int WeaponSlotCount => IsVehicle ? Math.Clamp(WeaponSlots, 1, IsAirborne ? MostAirborneWeaponSlots : MostWeaponSlots) : 1;
        public int GearSlotCount => IsVehicle ? Math.Clamp(GearSlots, 1, IsAirborne ? MostAirborneGearSlots : MostGearSlots) : 1;

        public float UnitMaxHP => UnitMaxHPWith(Loyalty?.data.Traits.GroundCombatModifier ?? 0f);

        float UnitMaxHPWith(float groundCombatModifier)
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

        [XmlIgnore] public float Strength
        {
            get
            {
                Defenses(livingOnly: true, out float armor, out float shields, out float heals);
                return StrengthOf(HP + heals * ReferenceHealTime, GroundDamagePerSecond(Loyalty, livingOnly: true, aimed: true), armor, shields);
            }
        }

        [XmlIgnore] public float ActualStrengthMax
        {
            get
            {
                Defenses(livingOnly: false, out float armor, out float shields, out float heals);
                return StrengthOf(MaxHP + heals * ReferenceHealTime, GroundDamagePerSecond(Loyalty, livingOnly: false, aimed: true), armor, shields);
            }
        }

        public float StrengthFor(Empire empire)
        {
            Defenses(livingOnly: false, out float armor, out float shields, out float heals);
            return StrengthOf(TotalUnits * UnitMaxHPWith(empire.data.Traits.GroundCombatModifier) + heals * ReferenceHealTime,
                              GroundDamagePerSecond(empire, livingOnly: false, aimed: true), armor, shields);
        }

        public static float StrengthOf(float hp, float damagePerSecond, float armor, float shields = 0f)
        {
            if (hp <= 0f || damagePerSecond <= 0f)
                return 0f;
            float throughArmor = Math.Max(ReferenceShotDamage - armor, ReferenceShotDamage * LeastShotShareThroughArmor);
            float effectiveHP = hp * ReferenceShotDamage / throughArmor + shields;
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
            Units = new(SquadSize);
            for (int i = 0; i < SquadSize; ++i)
            {
                int figure = FigureOf(i);
                var unit = new TroopUnit { HP = hp, Weapon = design?.WeaponOf(figure), Armor = design?.ArmorOf(figure),
                                           Equipment = design?.GearOf(figure), KeepsRange = design?.ClosesIn(figure) == false,
                                           Figure = figure };
                unit.SetMoreSlots(WeaponSlotCount, GearSlotCount);
                for (int s = 1; s < WeaponSlotCount; ++s)
                    unit.MoreWeapons[s - 1] = design?.WeaponAt(figure, s);
                for (int s = 1; s < GearSlotCount; ++s)
                    unit.MoreGear[s - 1] = design?.GearAt(figure, s);
                Units.Add(unit);
            }
        }

        public bool Wears(TroopDesign design)
        {
            if (design == null || Units == null || design.Troop != Name || design.Name != Design)
                return false;
            for (int i = 0; i < Units.Count; ++i)
            {
                TroopUnit unit = Units[i];
                if (!SameItem(unit.Armor, design.ArmorOf(unit.Figure)) || unit.KeepsRange == design.ClosesIn(unit.Figure)
                    || unit.WeaponSlots != WeaponSlotCount || unit.Pieces != GearSlotCount + 1)
                    return false;
                for (int s = 0; s < unit.WeaponSlots; ++s)
                    if (!SameItem(unit.WeaponIn(s), design.WeaponAt(unit.Figure, s)))
                        return false;
                for (int s = 0; s < GearSlotCount; ++s)
                    if (!SameItem(unit.PieceAt(s + 1), design.GearAt(unit.Figure, s)))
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

        public float ArmorOf(TroopUnit unit)
        {
            float armor = UnitArmor;
            if (unit == null)
                return armor;
            for (int p = 0; p < unit.Pieces; ++p)
                if (PieceOf(unit, p) is { } piece)
                    armor += piece.Armor;
            return armor;
        }

        public float SpeedOf(TroopUnit unit)
        {
            float speed = UnitSpeed;
            if (unit != null)
            {
                for (int p = 0; p < unit.Pieces; ++p)
                    if (PieceOf(unit, p) is { } piece)
                        speed += piece.GroundSpeed;
                for (int s = 0; s < unit.WeaponSlots; ++s)
                    if (UnitWeapon(unit, s) is { } weapon)
                        speed += weapon.GroundSpeed;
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

        public float GroundDamagePerSecond(Empire empire) => GroundDamagePerSecond(empire, livingOnly: true);

        public float TeamDamagePerSecond(Empire empire, int figure) => GroundDamagePerSecond(empire, livingOnly: true, figure: figure);

        float GroundDamagePerSecond(Empire empire, bool livingOnly, bool aimed = false, int figure = -1)
        {
            float dps = 0f;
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
                    float weaponDps = (empire != null ? WeaponTemplate.GroundDamagePerSecondWithTechs(w, empire.data)
                                                      : WeaponTemplate.GroundDamagePerSecond(w))
                                    * TileFight.HitChanceFactor(w, aim.HitChanceBonus);
                    if (aimed)
                        weaponDps *= TileFight.AimFactor(w, lead, unit is { KeepsRange: true }, speed, Level, aim.Stabilized);
                    dps += weaponDps;
                }
            }
            return dps * SoldierShare * LevelDamageMultiplier;
        }

        float TemplateSpeedOf(TroopDesign premade, int unitIndex)
        {
            float speed = UnitSpeed;
            for (int s = 0; s < UnitWeaponSlots(unitIndex); ++s)
                if (ResourceManager.GetGroundWeapon(UnitWeaponName(premade, unitIndex, s), out IWeaponTemplate w))
                    speed += w.GroundSpeed;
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

        // Launch a troop which it's tile location is unknown
        // @param forceLaunch if true, then even wounded troops will be launched
        public Ship Launch(bool forceLaunch = false)
        {
            if (HostPlanet == null)
                return null;

            foreach (PlanetGridSquare tile in HostPlanet.TilesList)
            {
                if (tile.TroopsHere.ContainsRef(this))
                    return LaunchToSpace(tile, forceLaunch);
            }
            // Tile not found
            return null;
        }

        // Launch a troop from a specific tile
        public Ship Launch(PlanetGridSquare tile, bool forceLaunch = false)
        {
            return HostPlanet != null ? LaunchToSpace(tile, forceLaunch) : null;
        }

        // Launch a troop which was created in a planet but there was no room for it.
        public Ship Launch(Planet planet)
        {
            return CreateShipForTroop(planet);
        }

        // tries to launch troop to space, returns null on failure
        // @param forceLaunch if true, always tries to launch, even if troops are wounded
        Ship LaunchToSpace(PlanetGridSquare tile, bool forceLaunch = false)
        {
            if (!forceLaunch && !CanLaunchOutsideFight)
                return null;
            if (HostPlanet?.Troops.TryRemoveTroopToLaunch(tile, this) != true)
                return null;

            MovedThisTurn = false;
            LandedThisTurn = false;
            Ship troopShip = CreateShipForTroop(HostPlanet);
            HostPlanet = null;
            return troopShip;
        }

        Ship CreateShipForTroop(Planet planet)
        {
            if (Loyalty.data.DefaultTroopShip.IsEmpty())
                Log.Error($"{Loyalty.Name} has no DefaultTroopShip !");
            
            Vector2 createAt = planet.Position + planet.Random.Vector2D(planet.Radius * 0.75f);
            return Ship.CreateTroopShipAtPoint(planet.Universe, Loyalty.data.DefaultTroopShip, Loyalty, createAt, this, LaunchPlan.Planet);
        }

        // FB - this is the main logic for land troops
        // if tile != null, it will assign troops to nearest available tile
        public bool TryLandTroop(Planet planet, PlanetGridSquare tile = null)
        {
            planet ??= HostPlanet;
            if (planet.GetFreeTiles(Loyalty) == 0)
                return false;

            return tile != null ? AssignTroopToNearestAvailableTile(tile, planet)
                                : AssignTroopToRandomFreeTile(planet);
        }

        // FB - For newly recruited troops (so they will be able to launch or move immediately)
        public bool PlaceNewTroop(Planet planet)
        {
            return planet.GetFreeTiles(Loyalty) > 0 && AssignTroopToRandomFreeTile(planet, resetMove: false);
        }

        bool AssignTroopToNearestAvailableTile(PlanetGridSquare tile, Planet planet)
        {
            if (tile.CanLandOn(Loyalty))
            {
                AssignTroopToTile(planet, tile);
                return true;
            }

            PlanetGridSquare randomNearbyFreeTile = planet.Random.ItemFilter(planet.TilesList,
                pgs => pgs.CanLandOn(Loyalty) && tile.InRangeOf(pgs, 1)
            );

            if (randomNearbyFreeTile == null)
                return AssignTroopToRandomFreeTile(planet); // Fallback to assign troop to any available tile if no close tile available

            AssignTroopToTile(planet, randomNearbyFreeTile);
            return true;
        }

        bool AssignTroopToRandomFreeTile(Planet planet, bool resetMove = true)
        {
            PlanetGridSquare[] freeTiles = planet.TilesList.Filter(t => t.CanLandOn(Loyalty));
            if (freeTiles.Length == 0)
                return false;

            PlanetGridSquare tileToLand = PickTileToLand(planet, freeTiles);
            // some buildings can injure landing troops
            if (Loyalty != planet.Owner && !Loyalty.data.IsRebelFaction && planet.TotalInvadeInjure > 0)
                DamageUnits(planet.TotalInvadeInjure * HPPerStrength);

            if (!IsDead)
            {
                AssignTroopToTile(planet, tileToLand, resetMove);
                tileToLand.CheckAndTriggerEvent(planet, Loyalty);
            }
            else
            {
                RemoveTroopFromHostShip();
            }

            planet.SetInGroundCombat(Loyalty, notify: true);
            return true;
        }

        void AssignTroopToTile(Planet planet, PlanetGridSquare tile, bool resetMove = true)
        {
            planet.AddTroop(this, tile);
            RemoveTroopFromHostShip();
            facingRight = tile.X < SolarSystemBody.TileMaxX / 2;
            if (resetMove)
                LandedThisTurn = true;

            planet.SetInGroundCombat(Loyalty, notify: true);
        }

        PlanetGridSquare PickTileToLand(Planet planet, PlanetGridSquare[] freeTiles)
        {
            if (!planet.RecentCombat && planet.GetEnemyAssets(Loyalty) == 0)
                return planet.Random.Item(freeTiles); // Non Combat landing

            var bestTiles = new Array<PlanetGridSquare>();
            int bestScore = int.MinValue;
            float strength = Strength;
            for (int i = 0; i < freeTiles.Length; ++i)
            {
                PlanetGridSquare tile = freeTiles[i];
                int score = CombatLandingTileScore(tile, planet, strength);
                if (score > bestScore) // this is the new best tile
                {
                    bestTiles.Clear();
                    bestScore = score;
                    bestTiles.Add(tile);
                }
                else if (score == bestScore)
                {
                    bestTiles.Add(tile); // add to possible list of tiles
                }
            }

            return bestTiles.Count > 0 ? planet.Random.Item(bestTiles) : planet.Random.Item(freeTiles);
        }

        public const int LandingTakesTileScore = 100;

        internal int CombatLandingTileScore(PlanetGridSquare tile, Planet planet, float strength)
        {
            int score = planet.Troops.LandingTakes(tile, Loyalty) ? LandingTakesTileScore : 0;
            PlanetGridSquare.Ping ping = new(tile, 1);
            for (int y = ping.Top; y <= ping.Bottom; ++y)
            {
                for (int x = ping.Left; x <= ping.Right; ++x)
                {
                    PlanetGridSquare checkedTile = planet.TilesList[x + y*ping.Width];
                    score += checkedTile.CalculateNearbyTileScore(this, strength, planet.Owner);
                }
            }

            return score;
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