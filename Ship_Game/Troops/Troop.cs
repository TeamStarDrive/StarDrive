using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Ship_Game.Ships;
using System;
using System.IO;
using System.Xml.Serialization;
using SDGraphics;
using SDUtils;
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
        [StarData] public int Level;
        [StarData] public int AttackTimerBase = 10;
        [StarData] public int MoveTimerBase = 10;
        [StarData] public int num_idle_frames;
        [StarData] public int num_attack_frames;
        [StarData] public int idle_x_offset;
        [StarData] public int idle_y_offset;
        [StarData] public int attack_width = 128;
        [StarData] public string attack_path;
        [StarData] public bool facingRight;
        [StarData] public string Description;
        [StarData] public int BoardingStrength;
        [StarData] public int MaxStoredActions = 1;
        [StarData] public float MoveTimer;   // FB - use UpdateMoveTimer or ResetMoveTimer
        [StarData] public float AttackTimer; // FB - use UpdateAttackTimer or ResetAttackTimer
        [StarData] public float MovingTimer = 1f;
        [StarData] public int AvailableMoveActions   = 1; // FB - use UpdateMoveActions 
        [StarData] public int AvailableAttackActions = 1; // FB - use UpdateAttackActions
        [StarData] public string TexturePath;
        [StarData] public bool Idle = true;
        [StarData] public int WhichFrame = 1;
        [StarData] public float Strength; // the living units' total HP: change it only through DamageTroop and HealTroop
        [StarData] public float StrengthMax; 
        [StarData] public int HardAttack; // FB - use NetHardAttack
        [StarData] public int SoftAttack; // FB - use NetSoftAttack
        [StarData] public string Class;
        [StarData] public TargetType TargetType;
        [StarData] public float Cost;
        [StarData] public int Range;
        [StarData] public float Launchtimer = 10f; // FB - use UpdateLaunchTimer or ResetLaunchTimer
        [StarData] public string Type;
        [StarData] public int UnitCount; // units per squad, 5 when the XML leaves it out
        [StarData] public float UnitHP;  // each unit's base HP, Strength split across the units when left out
        [StarData] public float UnitArmor;
        [StarData(DefaultValue = 10f)] public float UnitSpeed = 10f;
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
        [XmlIgnore] public bool CanMove         => AvailableMoveActions > 0;
        [XmlIgnore] public bool CanAttack       => AvailableAttackActions > 0;
        [XmlIgnore] public int ActualHardAttack => (int)(HardAttack + LevelBonus * Level * HardAttack);
        [XmlIgnore] public int ActualSoftAttack => (int)(SoftAttack + LevelBonus * Level * SoftAttack);
        [XmlIgnore] public int ActualRange      => Level < 5 ? Range : Range + 1;  // veterans have bigger range
        [XmlIgnore] public bool IsHealthFull    => Strength.AlmostEqual(ActualStrengthMax, 0.01f);
        [XmlIgnore] public bool IsWounded       => !IsHealthFull;
        [XmlIgnore] public bool CanLaunchWounded => CanMove;

        [XmlIgnore] public SubTexture IconTexture =>  ResourceManager.Texture("TroopIcons/" + Icon + "_icon");

        /// <summary>
        /// A troop can be launched if it is at full health and can move
        /// unless there is no planet owner of the troop belongs to the player and then
        /// it can launch if it can move
        /// </summary>
        [XmlIgnore] public bool CanLaunch =>
                HostPlanet?.Owner == null || Loyalty.isPlayer ? CanMove : CanMove && IsHealthFull;

        public float ActualCost(Empire e) => Cost * (1 + e.DifficultyModifiers.TroopCostMod) * e.Universe.ProductionPace;

        SpriteSystem.TextureAtlas TroopAnim;

        void InitializeAtlas(GameScreen screen)
        {
            string defaultTexture = "Textures/Troops/" + TexturePath;
            string folder = Path.GetDirectoryName(defaultTexture).NormalizedFilePath();
            TroopAnim = screen.TransientContent.LoadTextureAtlas(folder);
        }

        SubTexture GetAnimation(string name)
        {
            return TroopAnim != null && name != null
                && TroopAnim.TryGetTexture(Path.GetFileName(name), out SubTexture t) ? t : null;
        }

        SubTexture GetDefaultTex() => GetAnimation(TexturePath) ?? ResourceManager.RootContent.DefaultTexture();
        SubTexture GetIdleTex(int whichFrame) => GetAnimation($"{idle_path}{whichFrame:00}") ?? GetDefaultTex();
        SubTexture GetAttackTex(int whichFrame) => GetAnimation($"{attack_path}{whichFrame:00}") ?? GetDefaultTex();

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

        public void UpdateAttackActions(int amount)
        {
            AvailableAttackActions = (AvailableAttackActions + amount).Clamped(0, MaxStoredActions);
        }

        public void UpdateMoveActions(int amount)
        {
            AvailableMoveActions = (AvailableMoveActions + amount).Clamped(0, MaxStoredActions);
        }

        public void UpdateMoveTimer(float amount)
        {
            if (!CanMove) MoveTimer += amount;
        }

        public void UpdateAttackTimer(float amount)
        {
            if (!CanAttack) AttackTimer += amount;
        }

        public void UpdateLaunchTimer(float amount)
        {
            Launchtimer += amount;
        }

        public void ResetMoveTimer()
        {
            MoveTimer = Math.Max(MoveTimerBase - (int)(Level * 0.5), 5);
        }

        public void ResetAttackTimer()
        {
            AttackTimer = Math.Max(AttackTimerBase - (int)(Level * 0.5), 5);
        }

        public string StrengthText => $"Strength: {Strength.String(1)}";

        public void Draw(UniverseState us, SpriteBatch batch, Vector2 pos, Vector2 size)
        {
            Draw(us, batch, new Rectangle(pos, size));
        }

        public void SetCombatScreenRect(PlanetGridSquare tile, int width)
        {
            Rectangle rect = tile.ClickRect;
            if (tile.TroopsHere.Count < 2)
            {
                ClickRect = new Rectangle(rect.X + rect.Width / 2 - width / 2,
                                       rect.Y + rect.Height / 2 - width / 2,
                                       width, width);
            }
            else // 2 troops on tile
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

        public void Draw(UniverseState us, SpriteBatch sb, Rectangle drawRect)
        {
            // TransientContent.Unload() (load-from-in-game) disposes the cached atlas;
            // without the IsDisposed check the stale ref serves x_red forever.
            if (TroopAnim == null || TroopAnim.IsDisposed)
                InitializeAtlas(us.Screen);

            if (!animated)
            {
                Draw(sb, GetDefaultTex(), drawRect, flip: !facingRight);
            }
            else
            {
                SubTexture tex = Idle ? GetIdleTex(WhichFrame) : GetAttackTex(WhichFrame);
                DrawTexture(sb, tex, drawRect, flip: !facingRight);
            }
        }

        void DrawTexture(SpriteBatch sb, SubTexture tex, Rectangle drawRect, bool flip)
        {
            int x_offset = idle_x_offset;
            int y_offset = idle_y_offset;
            int width = Idle ? tex.Width : attack_width;

            float scale = drawRect.Width / 128f;
            drawRect.Width = (int)(width * scale);

            if (tex.Height <= 128) //
            {
                var srcRect = new Rectangle(x_offset, y_offset, width-x_offset, tex.Height-y_offset);
                Draw(sb, tex, drawRect, srcRect, flip);
            }
            else // for Kulrathi their Height box is bigger
            {
                var srcRect = new Rectangle(x_offset, 0, width, y_offset+128);
                int offset = (int)(scale * y_offset);
                var r = new Rectangle(drawRect.X, drawRect.Y - offset, drawRect.Width, drawRect.Height + offset);
                Draw(sb, tex, r, srcRect, flip);
            }
        }

        static void Draw(SpriteBatch sb, SubTexture tex, in Rectangle r, in Rectangle srcRect, bool flip)
        {
            if (flip)
                sb.Draw(tex, r, srcRect, Color.White, 0f, Vector2.Zero, SpriteEffects.FlipHorizontally, 1f);
            else
                sb.Draw(tex, r, srcRect, Color.White);
        }

        static void Draw(SpriteBatch sb, SubTexture tex, in Rectangle r, bool flip)
        {
            if (flip)
                sb.Draw(tex, r, Color.White, 0f, Vector2.Zero, SpriteEffects.FlipHorizontally, 1f);
            else
                sb.Draw(tex, r, Color.White);
        }

        public void DrawIcon(SpriteBatch spriteBatch, Rectangle drawRect)
        {
            spriteBatch.Draw(IconTexture, drawRect, Color.White);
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
            DamageUnits(amount);
            if (Strength <= 0f)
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
            damage = DamageUnits(damage);
            combatShip.TroopsChanged();
            if (Strength <= 0f)
                combatShip.RemoveAnyTroop(this); // Die!
        }

        public void HealTroop(float amount)
        {
            float max = UnitMaxHP;
            amount = HealUnits(amount, max, alive: true);
            HealUnits(amount, max, alive: false);
            UpdateStrength();
        }

        public void KillTroop(Planet planet, PlanetGridSquare tile)
        {
            DamageTroop(float.MaxValue, planet, tile, out _);
        }

        public const float LevelBonus = 0.05f; // each level adds 5% to unit HP and weapon damage

        public int SquadSize => UnitCount > 0 ? UnitCount : 5;

        float BaseUnitHP
        {
            get
            {
                if (UnitHP > 0)
                    return UnitHP;
                if (StrengthMax <= 0)
                    StrengthMax = ResourceManager.GetTroopTemplate(Name).Strength;
                return StrengthMax / SquadSize;
            }
        }

        public float UnitMaxHP => UnitMaxHPWith(Loyalty?.data.Traits.GroundCombatModifier ?? 0f);

        float UnitMaxHPWith(float groundCombatModifier)
            => BaseUnitHP * (1 + LevelBonus * Level) * (1 + groundCombatModifier);

        public float ActualStrengthMax => (Units?.Count ?? SquadSize) * UnitMaxHP;

        // the empire's troop strength bonus changed: each living unit moves as much as its max did, never below 1
        public void MoveStrengthWithMax(float groundCombatModifierBefore)
        {
            float max = UnitMaxHP;
            float change = max - UnitMaxHPWith(groundCombatModifierBefore);
            for (int i = 0; i < Units.Count; ++i)
            {
                TroopUnit unit = Units[i];
                if (unit.Alive)
                    unit.HP = (unit.HP + change).Clamped(Math.Min(Math.Min(unit.HP, 1f), max), max);
            }
            UpdateStrength();
        }

        public void FillUnits(TroopDesign design)
        {
            float hp = UnitMaxHP;
            Units = new(SquadSize);
            for (int i = 0; i < SquadSize; ++i)
                Units.Add(new TroopUnit { HP = hp, Weapon = design?.WeaponOfUnit(i) ?? GroundFallbackWeapons.TroopUID(Name) });
            UpdateStrength();
        }

        public IWeaponTemplate UnitWeapon(TroopUnit unit)
        {
            return ResourceManager.GetGroundWeaponOrNull(unit.Weapon)
                ?? ResourceManager.GetGroundWeaponOrNull(GroundFallbackWeapons.TroopUID(Name));
        }

        void UpdateStrength()
        {
            float total = 0f;
            for (int i = 0; i < Units.Count; ++i)
                total += Units[i].HP;
            Strength = total;
        }

        // the weakest living unit takes the damage first, so units die one at a time
        internal float DamageUnits(float damage)
        {
            while (damage > 0f && WeakestLivingUnit() is TroopUnit unit)
            {
                float dealt = Math.Min(unit.HP, damage);
                unit.HP -= dealt;
                damage -= dealt;
                if (unit.HP.LessOrEqual(0f))
                    unit.HP = 0f;
            }
            UpdateStrength();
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
            if (!forceLaunch && !CanLaunch)
                return null;
            // quiet: UniverseObjectManager.UpdateAllShips runs ship updates in parallel, so two
            // ships' ProcessResupply → GetTroopShipForRebase calls can pick the same launchable
            // troop from the same planet. The loser hits TryRemoveTroop after the winner already
            // removed it — benign (caller gets null, retries next tick) but used to spam Sentry.
            if (HostPlanet?.Troops.TryRemoveTroop(tile, this, quiet: true) != true)
                return null;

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
            if (tile.IsTileFree(Loyalty))
            {
                AssignTroopToTile(planet, tile);
                return true;
            }

            PlanetGridSquare randomNearbyFreeTile = planet.Random.ItemFilter(planet.TilesList,
                pgs => pgs.IsTileFree(Loyalty) && tile.InRangeOf(pgs, 1)
            );

            if (randomNearbyFreeTile == null)
                return AssignTroopToRandomFreeTile(planet); // Fallback to assign troop to any available tile if no close tile available

            AssignTroopToTile(planet, randomNearbyFreeTile);
            return true;
        }

        bool AssignTroopToRandomFreeTile(Planet planet, bool resetMove = true)
        {
            PlanetGridSquare[] freeTiles = planet.TilesList.Filter(t => t.IsTileFree(Loyalty));
            if (freeTiles.Length == 0)
                return false;

            PlanetGridSquare tileToLand = PickTileToLand(planet, freeTiles);
            AssignTroopToTile(planet, tileToLand, resetMove);
            // some buildings can injure landing troops
            if (Loyalty != planet.Owner && !Loyalty.data.IsRebelFaction)
                DamageTroop(planet.TotalInvadeInjure, planet, tileToLand,  out bool _);

            tileToLand.CheckAndTriggerEvent(planet, Loyalty);
            planet.SetInGroundCombat(Loyalty, notify: true);
            return true;
        }

        void AssignTroopToTile(Planet planet, PlanetGridSquare tile, bool resetMove = true)
        {
            planet.AddTroop(this, tile);
            RemoveTroopFromHostShip();
            facingRight = tile.X < SolarSystemBody.TileMaxX / 2;
            if (resetMove)
            {
                UpdateMoveActions(-1);
                ResetMoveTimer();
                UpdateAttackActions(-1);
                AttackTimer = 3f; // Land delay
            }

            planet.SetInGroundCombat(Loyalty, notify: true);
        }

        PlanetGridSquare PickTileToLand(Planet planet, PlanetGridSquare[] freeTiles)
        {
            if (!planet.RecentCombat && planet.GetEnemyAssets(Loyalty) == 0)
                return planet.Random.Item(freeTiles); // Non Combat landing

            var bestTiles = new Array<PlanetGridSquare>();
            int bestScore = int.MinValue;
            for (int i = 0; i < freeTiles.Length; ++i)
            {
                PlanetGridSquare tile = freeTiles[i];
                int score = CombatLandingTileScore(tile, planet);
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

        int CombatLandingTileScore(PlanetGridSquare tile, Planet planet)
        {
            int score = 0;
            PlanetGridSquare.Ping ping = new(tile, 1);
            for (int y = ping.Top; y <= ping.Bottom; ++y)
            {
                for (int x = ping.Left; x <= ping.Right; ++x)
                {
                    PlanetGridSquare checkedTile = planet.TilesList[x + y*ping.Width];
                    score += checkedTile.CalculateNearbyTileScore(this, planet.Owner);
                }
            }

            return score;
        }

        public bool AcquireTarget(PlanetGridSquare tile, Planet planet, out PlanetGridSquare targetTile)
        {
            int bestScore = 0;
            targetTile = null;
            PlanetGridSquare.Ping ping = new(tile, ActualRange);
            for (int y = ping.Top; y <= ping.Bottom; ++y)
            {
                for (int x = ping.Left; x <= ping.Right; ++x)
                {
                    PlanetGridSquare checkedTile = planet.TilesList[x + y*ping.Width];
                    int score = checkedTile.CalculateTargetValue(this, planet);
                    if (score > bestScore)
                    {
                        bestScore  = score;
                        targetTile = checkedTile;
                    }
                }
            }

            return bestScore > 0;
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
            RemoveTroopFromHostShip();
            ship.AddTroop(this);

            // new host ship since the troop has landed on a new ship
            // NOTE: it is completely fine if this is an enemy ship
            HostShip = ship; 
        }
    }
}