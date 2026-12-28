using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Ship_Game.AI;
using Ship_Game.Audio;
using Ship_Game.Commands.Goals;
using Ship_Game.Debug;
using Ship_Game.Gameplay;
using System;
using System.Diagnostics.Contracts;
using SDGraphics;
using SDUtils;
using Ship_Game.Data.Serialization;
using Ship_Game.Universe;
using Vector2 = SDGraphics.Vector2;
using Vector3 = SDGraphics.Vector3;
using Point = SDGraphics.Point;
using Ship_Game.Utils;

namespace Ship_Game.Ships
{
    public sealed class ShipModule : GameObject
    {
        //private static int TotalModules = 0;
        //public int ID = ++TotalModules;
        public ShipModuleFlyweight Flyweight; //This is where all the other member variables went. Having this as a member object
                                              //allows me to instance the variables inside it, so they are not duplicated. This
                                              //can offer much better memory usage since ShipModules are so numerous.     -Gretman

        // @note This is always Normalized to [0; +2PI] by FacingDegrees setter
        public float TurretAngleRads;

        // Turret angle in degrees
        public int TurretAngle
        {
            get => (int)TurretAngleRads.ToDegrees();
            set => TurretAngleRads = ((float)value).ToRadians();
        }

        // This is the Rotation of the Installed Module: Normal, Left, Right, Rear
        public ModuleOrientation ModuleRot;

        public bool Powered;
        public bool IsExternal;
        public int XSize = 1;
        public int YSize = 1;

        // Gets the size of this Module, correctly oriented
        // Required by ModuleGrid
        public Point GetSize() => new(XSize, YSize);
        
        // Size of this module in World Coordinates
        public Vector2 WorldSize => new(XSize * 16, YSize * 16);

        // Slot top-left Grid Position in the Ship design
        [StarData] public Point Pos;

        // Center of the module in World Coordinates, relative to ship center
        public Vector2 LocalCenter;

        float ZPos;
        public Vector3 Center3D => new(Position, ZPos);

        // Sampled from the hull's mesh-surface map at InstallModule time and
        // refreshed once after the mesh actually loads (Ship.RefreshHullSurfaceZ).
        // Includes ShipHull.SurfaceLift so the runtime formula stays a single sub.
        public float HullSurfaceZ;

        public int Area => XSize * YSize;

        public bool CanVisualizeDamage;
        public float ShieldPower { get; private set; }
        public short OrdinanceCapacity;
        bool OnFire; // is this module on fire?
        const float OnFireThreshold = 0.15f;
        ShipModuleDamageVisualization DamageVisualizer;
        public EmpireHullBonuses Bonuses = EmpireHullBonuses.Default;
        Ship Parent;
        Empire Player => Parent.Universe.Player;
        public string WeaponType;
        public ushort NameIndex;
        public ushort DescriptionIndex;
        public LocalizedText NameText => new LocalizedText(NameIndex);
        public LocalizedText DescriptionText => new LocalizedText(DescriptionIndex);
        public Restrictions Restrictions;
        public Shield Shield { get; private set; }
        public string HangarShipUID;
        [StarData] public Ship HangarShip { get; private set; }
        [StarData] public float HangarTimer;
        public bool IsWeapon;
        public Weapon InstalledWeapon;
        public DynamicHangarOptions DynamicHangar { get; private set; }

        public ShipModuleType ModuleType;
        public string IconTexturePath;

        /// Field of fire arc, now in Radians.
        /// Conversion to Radians is done during loading
        /// Game files still use Degrees
        public float FieldOfFire;
        public int TargetValue;
        public float TransporterTimer;
        public const int MaxPriority = 6;

        float TemplateMaxHealth; // this is the health design spec of the module
        float WeaponRotation;
        public float WeaponECM = 0;

        //This wall of text is the 'get' functions for all of the variables that got moved to the 'Flyweight' object.
        //This will allow us to still use the normal "Module.IsCommandModule" even though 'IsCommandModule' actually
        //lives in "Module.Flyweight.IsCommandModule" now.    -Gretman
        public string UID => Flyweight.UID;
        public string DeployBuildingOnColonize   => Flyweight.DeployBuildingOnColonize;
        public string ResourceStored             => Flyweight.ResourceStored;
        public bool IsCommandModule              => Flyweight.IsCommandModule;
        public bool IsRepairModule               => Flyweight.IsRepairModule;
        public string[] PermittedHangarRoles     => Flyweight.PermittedHangarRoles;
        public short MaximumHangarShipSize       => Flyweight.MaximumHangarShipSize;
        public bool DroneModule                  => Flyweight.DroneModule;
        public bool FighterModule                => Flyweight.FighterModule;
        public bool CorvetteModule               => Flyweight.CorvetteModule;
        public bool FrigateModule                => Flyweight.FrigateModule;
        public bool DestroyerModule              => Flyweight.DestroyerModule;
        public bool CruiserModule                => Flyweight.CruiserModule;
        public bool BattleshipModule             => Flyweight.BattleshipModule;
        public bool CapitalModule                => Flyweight.CapitalModule;
        public bool FreighterModule              => Flyweight.FreighterModule;
        public bool PlatformModule               => Flyweight.PlatformModule;
        public bool StationModule                => Flyweight.StationModule;
        public bool HabitatModule                => Flyweight.HabitatModule;
        public string ModuleCategory             => Flyweight.ModuleCategory;
        public float SensorRange                 => Flyweight.SensorRange;
        public float MechanicalBoardingDefense   => Flyweight.MechanicalBoardingDefense;
        public float EMPProtection               => Flyweight.EMPProtection;
        public int PowerRadius                   => Flyweight.PowerRadius;
        public int TechLevel                     => Flyweight.TechLevel;
        public float OrdnanceAddedPerSecond      => Flyweight.OrdnanceAddedPerSecond;
        public string BombType                   => Flyweight.BombType;
        public float BonusRepairRate             => Flyweight.BonusRepairRate;
        public float CargoCapacity               => Flyweight.CargoCapacity;
        public float ShieldRadius                => Flyweight.ShieldRadius;
        public float ShieldPowerMax              => Flyweight.ShieldPowerMax;
        public float ShieldRechargeRate          => Flyweight.ShieldRechargeRate;
        public float ShieldRechargeCombatRate    => Flyweight.ShieldRechargeCombatRate;
        public float ShieldRechargeDelay         => Flyweight.ShieldRechargeDelay;
        public float ShieldDeflection            => Flyweight.ShieldDeflection;
        public float ShieldKineticResist         => Flyweight.ShieldKineticResist.UpperBound(1f);
        public float ShieldEnergyResist          => Flyweight.ShieldEnergyResist.UpperBound(1f);
        public float ShieldExplosiveResist       => Flyweight.ShieldExplosiveResist.UpperBound(1f);
        public float ShieldPlasmaResist          => Flyweight.ShieldPlasmaResist.UpperBound(1f);
        public float ShieldBeamResist            => Flyweight.ShieldBeamResist.UpperBound(1f);
        public float NumberOfColonists           => Flyweight.NumberOfColonists; // In Millions!
        public float NumberOfEquipment           => Flyweight.NumberOfEquipment;
        public float NumberOfFood                => Flyweight.NumberOfFood;
        public bool IsSupplyBay                  => Flyweight.IsSupplyBay;
        public bool IsTroopBay                   => Flyweight.IsTroopBay;
        public float HangarTimerConstant         => Flyweight.HangarTimerConstant;
        public float Thrust                      => Flyweight.Thrust;
        public float WarpThrust                  => Flyweight.WarpThrust;
        public float TurnThrust                  => Flyweight.TurnThrust;
        public float PowerFlowMax                => Flyweight.PowerFlowMax;
        public float PowerDraw                   => Flyweight.PowerDraw;
        public float PowerDrawAtWarp             => Flyweight.PowerDrawAtWarp;
        public float PowerStoreMax               => Flyweight.PowerStoreMax;
        public float HealPerTurn                 => Flyweight.HealPerTurn;
        public int TroopCapacity                 => Flyweight.TroopCapacity;
        public int TroopsSupplied                => Flyweight.TroopsSupplied;
        public float Cost                        => Flyweight.Cost;
        public float InhibitionRadius            => Flyweight.InhibitionRadius;
        public float FTLSpoolTime                => Flyweight.FTLSpoolTime;
        public float ECM                         => Flyweight.ECM;
        public float SensorBonus                 => Flyweight.SensorBonus;
        public float TransporterTimerConstant    => Flyweight.TransporterTimerConstant;
        public float TransporterRange            => Flyweight.TransporterRange;
        public float TransporterPower            => Flyweight.TransporterPower;
        public float TransporterOrdnance         => Flyweight.TransporterOrdnance;
        public int TransporterTroopLanding       => Flyweight.TransporterTroopLanding;
        public int TransporterTroopAssault       => Flyweight.TransporterTroopAssault;
        public float KineticResist               => Flyweight.KineticResist.UpperBound(1f);
        public float EnergyResist                => Flyweight.EnergyResist.UpperBound(1f);
        public float PlasmaResist                => Flyweight.PlasmaResist.UpperBound(1f);
        public float BeamResist                  => Flyweight.BeamResist.UpperBound(1f);
        public float ExplosiveResist             => Flyweight.ExplosiveResist.UpperBound(1f);
        public float Deflection                  => Flyweight.Deflection;
        public int APResist                      => Flyweight.APResist.LowerBound(0); // a negative value only marks the module as armor
        public bool AlwaysPowered                => Flyweight.IndirectPower;
        public int TargetTracking                => Flyweight.TargetTracking;
        public int TargetingAccuracy             => Flyweight.TargetAccuracy;
        public int ExplosionDamage               => Flyweight.ExplosionDamage;
        public int ExplosionRadius               => Flyweight.ExplosionRadius;
        public float RepairDifficulty            => Flyweight.RepairDifficulty;
        public string ShieldBubbleColor          => Flyweight.ShieldBubbleColor;
        public float Regenerate                  => Flyweight.Regenerate; // Self regenerating modules
        public bool DisableRotation              => Flyweight.DisableRotation;
        public float AmplifyShields              => Flyweight.AmplifyShields;
        public float ResearchPerTurn             => Flyweight.ResearchPerTurn;
        public float Refining                    => Flyweight.Refining;
        public float MaxPopIncrease              => Flyweight.MaxPopIncrease;
        public float PlusFlatFoodAmount          => Flyweight.PlusFlatFoodAmount;
        public float Income                      => Flyweight.Income;
        public float PlusFlatResearchAmount      => Flyweight.PlusFlatResearchAmount;
        public bool IsHabitatModule => MaxPopIncrease > 0 || PlusFlatFoodAmount > 0 || Income > 0 || PlusFlatResearchAmount > 0;
        // a habitat hull takes what a platform takes, and habitat modules even when platforms may not
        public bool FitsHabitatHull => HabitatModule && (PlatformModule || IsHabitatModule);
        public bool Salvage                      => Flyweight.Salvage;
        public float PercentLimitOnShips         => Flyweight.PercentLimitOnShips;

        public const int MinModulesOnShip = 6;
        public int SlotLimitOnShip(int surfaceArea)
        {
            if (PercentLimitOnShips <= 0f)
                return int.MaxValue;
            return Math.Max(MinModulesOnShip * XSize * YSize, (int)(surfaceArea * PercentLimitOnShips / 100f));
        }

        /// <summary>
        /// This is an override of default weapon accuracy. <see cref="Weapon.BaseTargetError(float)"/>
        /// it is uniform to all weapons. 50% accuracy creates the same base error for all weapons. 
        /// an accuracy percent of 1 removes all target error.
        /// the default of -1 means ignore this value
        /// the percentage is based on the parent module being an 8x8 module
        /// (8x8 * 16 to the power of 1-accuracy percent. 
        /// 100% = 0 slots
        /// 75% = ~half slot
        /// 50% = 2 slots
        /// 25% = 11 slots
        /// 0%  = 64 slots
        /// </summary>
        public float AccuracyPercent      => Flyweight?.AccuracyPercent ?? -1;
        public float WeaponInaccuracyBase => Flyweight?.WeaponInaccuracyBase ?? 1;

        public bool Explodes => ExplosionDamage > 0;

        public bool IsMiningBay => Refining > 0;
        public bool IsSalvageBay => Salvage;

        // used in module selection category
        public bool IsPowerArmor => Is(ShipModuleType.Armor) && !IsBulkhead && (PowerDraw > 0 || PowerFlowMax > 0);

        // used in module selection category
        public bool IsRegenArmor => Is(ShipModuleType.Armor) && !IsBulkhead && Regenerate > 0;

        // used in module selection category
        public bool IsBulkhead => Is(ShipModuleType.Armor) && 
                                  (Restrictions == Restrictions.I 
                                   || Restrictions == Restrictions.IE 
                                   || Restrictions == Restrictions.xI);


        public bool IsWeaponOrBomb => ModuleType == ShipModuleType.Spacebomb
                                   || ModuleType == ShipModuleType.Turret
                                   || ModuleType == ShipModuleType.MainGun
                                   || ModuleType == ShipModuleType.MissileLauncher
                                   || ModuleType == ShipModuleType.Drone
                                   || ModuleType == ShipModuleType.Bomb;

        public float ActualCost(UniverseState us) => Cost * us.ProductionPace;

        // the actual hit radius is a bit bigger for some legacy reason
        public float ShieldHitRadius => Flyweight.ShieldRadius + 10f;
        public bool ShieldsAreActive => Active && ShieldPower > 1f;

        public float WeaponRotationSpeed
        {
            get => WeaponRotation.AlmostZero() ? (InstalledWeapon?.IsTurret ?? false) ? 2 : 1 : WeaponRotation;
            set => WeaponRotation = value;
        }

        public SubTexture ModuleTexture => ResourceManager.Texture(IconTexturePath);

        public float ActualPowerStoreMax   => Is(ShipModuleType.FuelCell) ? PowerStoreMax * Bonuses.FuelCellMod : PowerStoreMax;
        public float ActualPowerFlowMax    => PowerFlowMax * Bonuses.PowerFlowMod;
        public float ActualBonusRepairRate => BonusRepairRate * Bonuses.RepairRateMod;
        public float ActualShieldPowerMax { get; private set; }
        public float ActualMaxHealth       => TemplateMaxHealth * Bonuses.HealthMod;

        // FB: This method was created to deal with modules which have secondary functionality. Use this whenever you want to check
        // module types for calculations. Dont use it when you are looking for main functionality as defined in the xml (for instance - ship design screen)
        public bool Is(ShipModuleType type)
        {
            switch (type)
            {
                case ShipModuleType.PowerPlant: return PowerFlowMax >= 1f;
                case ShipModuleType.Shield:     return ShieldPowerMax >= 1f;
                case ShipModuleType.Armor:      return ModuleType == type || Flyweight.APResist != 0;
                case ShipModuleType.Ordnance:   return ModuleType == type && OrdinanceCapacity > 0;
                case ShipModuleType.Hangar:     return ModuleType == type || IsMiningBay || IsSalvageBay;
                default:                        return ModuleType == type;
            }
        }

        public bool IsFighterHangar => !IsMiningBay && !IsSalvageBay && !IsTroopBay && !IsSupplyBay && ModuleType != ShipModuleType.Transporter;

        /// <summary> Actually health ratio [0.0 ... 1.0] </summary>
        public float HealthPercent => Health / ActualMaxHealth;

        // Used to configure how good of a target this module is
        public int ModuleTargetingValue => TargetValue + (Health < ActualMaxHealth ? 1 : 0); // prioritize already damaged modules

        public void InitShieldPower(float shieldAmplify)
        {
            UpdateShieldPowerMax(shieldAmplify);
            ShieldPower = ActualShieldPowerMax;
        }

        // @note This should only be used in Testing
        // @todo Is there a way to limit visibility to unit tests only?
        public void SetHealth(float newHealth, object source, bool fromSave = false)
        {
            float maxHealth = ActualMaxHealth;
            newHealth = newHealth.Clamped(0f, maxHealth);
            if ((maxHealth - newHealth) < 2f)
                newHealth = maxHealth; // FB - round almost healed modules

            float healthChange = newHealth - Health;
            Health = newHealth;
            OnFire = (newHealth / maxHealth) < OnFireThreshold;
            Parent.OnHealthChange(healthChange, source);

            if (!fromSave) // do not trigger Die() or Resurrect() during savegame loading
            {
                if (Active && Health < 1f)
                    Die(Parent.LastDamagedBy, false);
                else if (!Active && Health > 1f)
                    ResurrectModule();
            }
        }

        public void UpdateShieldPowerMax(float shieldAmplify)
        {
            // only amplify dedicated shields
            float actualAmplify = ModuleType == ShipModuleType.Shield ? shieldAmplify : 0;
            ActualShieldPowerMax = ShieldPowerMax*Bonuses.ShieldMod + actualAmplify;
        }

        public bool IsAmplified => ActualShieldPowerMax-0.1f > ShieldPowerMax * Bonuses.ShieldMod;

        [Pure] public Ship GetParent() => Parent;
        [Pure] public RandomBase Random => Parent.Loyalty.Random;

        [Pure] public bool TryGetHangarShip(out Ship ship)
        {
            ship = HangarShip;
            return ship != null;
        }

        public bool IsHangarShipActive => TryGetHangarShip(out Ship ship) && ship.Active;

        public bool ActiveAssultShipHasTroops => TryGetHangarShip(out Ship ship) && ship.Active && ship.TroopCount > 0;
        public bool TryGetHangarShipActive(out Ship ship) => TryGetHangarShip(out ship) && ship.Active;

        [StarDataConstructor]
        ShipModule(int id) : base(id, GameObjectType.ShipModule)
        {
            DisableSpatialCollision = true;
            Flyweight = ShipModuleFlyweight.Empty;
        }

        ShipModule(UniverseState us, ShipModule_XMLTemplate template) : base(0, GameObjectType.ShipModule)
        {
            DisableSpatialCollision = true;
            Flyweight = new ShipModuleFlyweight(template);
            XSize                 = template.XSize;
            YSize                 = template.YSize;
            Mass                  = template.Mass;
            Powered               = template.Powered;
            FieldOfFire           = template.FieldOfFire.ToRadians(); // @note Convert to radians for higher PERF
            NameIndex             = template.NameIndex;
            DescriptionIndex      = template.DescriptionIndex;
            Restrictions          = template.Restrictions;
            ShieldPower           = template.ShieldPower;
            HangarShipUID         = template.HangarShipUID;
            HangarTimer           = template.HangarTimer;
            ModuleType            = template.ModuleType;
            WeaponType            = template.WeaponType;
            IsWeapon              = WeaponType.NotEmpty();
            OrdinanceCapacity     = template.OrdinanceCapacity;
            IconTexturePath       = template.IconTexturePath;
            TargetValue           = template.TargetValue;
            TemplateMaxHealth     = template.HealthMax;

            Radius = (XSize > YSize ? XSize : YSize) * CollisionRadiusMultiplier;

            CanVisualizeDamage = ShipModuleDamageVisualization.CanVisualize(this);

            // initialize `isWeapon` and other InstalledWeapon attributes for module template
            InstallModule(us, null, null, Point.Zero);

            // @todo This might need to be updated with latest ModuleType logic?
            TargetValue += Is(ShipModuleType.Armor)             ? -1 : 0;
            TargetValue += Is(ShipModuleType.Bomb)              ? 1 : 0;
            TargetValue += Is(ShipModuleType.Command)           ? 1 : 0;
            TargetValue += Is(ShipModuleType.Countermeasure)    ? 1 : 0;
            TargetValue += Is(ShipModuleType.Drone)             ? 1 : 0;
            TargetValue += Is(ShipModuleType.Engine)            ? 2 : 0;
            TargetValue += Is(ShipModuleType.FuelCell)          ? 1 : 0;
            TargetValue += Is(ShipModuleType.Hangar)            ? 1 : 0;
            TargetValue += Is(ShipModuleType.MainGun)           ? 1 : 0;
            TargetValue += Is(ShipModuleType.MissileLauncher)   ? 1 : 0;
            TargetValue += Is(ShipModuleType.Ordnance)          ? 1 : 0;
            TargetValue += Is(ShipModuleType.PowerPlant)        ? 1 : 0;
            TargetValue += Is(ShipModuleType.Sensors)           ? 1 : 0;
            TargetValue += Is(ShipModuleType.Shield)            ? 1 : 0;
            TargetValue += Is(ShipModuleType.Spacebomb)         ? 1 : 0;
            TargetValue += Is(ShipModuleType.Special)           ? 1 : 0;
            TargetValue += Is(ShipModuleType.Turret)            ? 1 : 0;
            TargetValue += Explodes                             ? 2 : 0;
            TargetValue += IsWeapon                             ? 1 : 0;
        }

        public float ActualRotationDegrees 
        {
            get
            {
                float parentRotation = Parent.RotationDegrees;
                switch (ModuleRot)
                {
                    default:
                    case ModuleOrientation.Normal: return parentRotation;
                    case ModuleOrientation.Left: return parentRotation - 90;
                    case ModuleOrientation.Right: return parentRotation + 90;
                    case ModuleOrientation.Rear: return parentRotation + 180;
                }
            }
        }

        public static ShipModule CreateTemplate(UniverseState us, ShipModule_XMLTemplate template)
        {
            return new ShipModule(us, template);
        }

        // Called by Create() and ShipDesignScreen.CreateDesignModule
        // LOYALTY can be null
        public static ShipModule CreateNoParent(UniverseState us, ShipModule template, Empire loyalty)
        {
            var bonuses = EmpireHullBonuses.Get(loyalty);
            var module = new ShipModule(us?.CreateId() ?? -1) // null during template creation
            {
                Active = true,
                Flyweight         = template.Flyweight,
                Bonuses           = bonuses,
                DescriptionIndex  = template.DescriptionIndex,
                FieldOfFire       = template.FieldOfFire,
                HangarShipUID     = template.HangarShipUID,
                HangarTimer       = template.HangarTimer,
                TemplateMaxHealth = template.TemplateMaxHealth,
                ModuleType        = template.ModuleType,
                IsWeapon          = template.IsWeapon,
                WeaponType        = template.WeaponType,
                Mass              = template.Mass,
                NameIndex         = template.NameIndex,
                OrdinanceCapacity = template.OrdinanceCapacity,
                ShieldPower       = template.ShieldPowerMax, // This one is strange -Gretman
                XSize             = template.XSize,
                YSize             = template.YSize,
                IconTexturePath   = template.IconTexturePath,
                Restrictions      = template.Restrictions,
                TargetValue       = template.TargetValue,
                Radius            = template.Radius,
                CanVisualizeDamage = template.CanVisualizeDamage,
            };

            module.Health = module.ActualMaxHealth; // this depends on Empire-Hull-Bonuses
            module.UpdateShieldPowerMax(0); // also depends on bonuses
            return module;
        }

        // this is used during Ship creation
        public static ShipModule Create(UniverseState us, DesignSlot slot, Ship parent, bool isTemplate)
        {
            ShipModule template = ResourceManager.GetModuleTemplate(slot.ModuleUID);
            ShipModule m = CreateNoParent(us, template, parent.Loyalty);

            if (m.ModuleType == ShipModuleType.Hangar && !m.IsTroopBay && !m.IsMiningBay || TroopModuleChoice.Takes(m))
                m.HangarShipUID = slot.HangarShipUID;

            m.SetModuleSizeRotAngle(slot.Size, slot.ModuleRot, slot.TurretAngle);
            m.InstallModule(us, parent, parent.BaseHull, slot.Pos);

            // don't initialize Shield instance for ShipTemplates
            if (!isTemplate && m.ShieldPowerMax > 0f)
                m.Shield = new Shield(m, m.Rotation, m.Position);

            return m;
        }

        // this is used during Ship loading from save
        public static ShipModule Create(UniverseState us, ModuleSaveData slot, Ship parent)
        {
            ShipModule m = Create(us, slot as DesignSlot, parent, isTemplate:false);

            m.Active = slot.Health > 0.01f;
            m.ShieldPower = slot.ShieldPower;
            m.SetHealth(slot.Health, "init", fromSave: true);
            m.HangarShip = slot.HangarShip;
            return m;
        }

        public static ShipModule CreateDesignModule(UniverseState us, string uid, ModuleOrientation moduleRot, 
                                                    int turretAngle, string hangarShipUID, ShipHull hull)
        {
            ShipModule template = ResourceManager.GetModuleTemplate(uid);
            ShipModule m = CreateNoParent(us, template, us.Player);

            // Don't set HangarShipUID if this isn't actually a Hangar (because Shipyard sets default to DynamicLaunch)
            // Also, supply bays get the default supply shuttle
            if (m.IsSupplyBay)
                m.HangarShipUID = us.Player.GetSupplyShuttleName();
            else if (m.IsMiningBay)
                m.HangarShipUID = us.Player.GetMiningShipName();
            else if (m.IsSalvageBay)
                m.HangarShipUID = SalvageDerelict.ConstructorName(us.Player);
            else if (m.ModuleType == ShipModuleType.Hangar)
                m.HangarShipUID = m.IsTroopBay ? us.Player.GetAssaultShuttleName() : hangarShipUID;
            else if (TroopModuleChoice.Takes(m))
                m.HangarShipUID = TroopModuleChoice.Normalized(hangarShipUID);

            m.SetModuleRotation(m.XSize, m.YSize, moduleRot, turretAngle);
            m.InstallModule(us, null, hull, Point.Zero);
            return m;
        }

        public void InstallModule(UniverseState us, Ship parent, ShipHull hull, Point gridPos)
        {
            Parent = parent;
            Pos = gridPos;

            if (hull != null) // for module templates this will be null
            {
                LocalCenter = new Vector2((gridPos.X - hull.GridCenter.X)*16f + XSize * 8f,
                                          (gridPos.Y - hull.GridCenter.Y)*16f + YSize * 8f);

                // world position of this module, will be overwritten during Ship's Module update
                Position = LocalCenter;
                if (parent != null)
                    Position += parent.Position;

                // Returns SurfaceLift until the mesh loads; Ship.RefreshHullSurfaceZ
                // overwrites with the real sample once the surface map exists.
                HullSurfaceZ = hull.SampleSurfaceZ(gridPos, XSize, YSize);
            }

            if (IsWeaponOrBomb)
            {
                bool bomb = ModuleType == ShipModuleType.Bomb;
                string type = bomb ? BombType : WeaponType;
                if (InstalledWeapon == null || InstalledWeapon.UID != type)
                {
                    UninstallWeapon();
                    InstalledWeapon = ResourceManager.CreateWeapon(us, type, Parent, this);
                }

                if (bomb)
                {
                    parent?.OnBombInstalled(this);
                }
                else
                {
                    IsWeapon = true;
                    parent?.OnWeaponInstalled(this, InstalledWeapon);
                }
            }

            if (ModuleType == ShipModuleType.Hangar)
            {
                InitHangar();
            }
        }

        // Used in Shipyard when a module gets uninstalled from the design
        public void UninstallModule()
        {
            UninstallWeapon();

            // some of this state needs to be cleared to avoid bugs
            Parent = null;
            IsExternal = false;
            Powered = false;
        }

        void UninstallWeapon()
        {
            if (InstalledWeapon != null)
            {
                if (IsWeapon)
                    Parent?.Weapons.Remove(InstalledWeapon);
                else
                    Parent?.BombBays.Remove(this);
                InstalledWeapon = null;
            }
        }

        void InitHangar()
        {
            // No need to init supply and troop bays, they have default ships.
            if (Parent == null || IsSupplyBay || IsTroopBay)
                return;

            SetHangarLaunch(Parent.Loyalty);
        }

        // how this hangar launches on a ship of the empire
        public void SetHangarLaunch(Empire loyalty)
        {
            DynamicHangar = ShipBuilder.GetDynamicHangarOptions(HangarShipUID);
            if (DynamicHangar == DynamicHangarOptions.Static)
            {
                if (!loyalty.isPlayer)
                {
                    // AI will always get dynamic launch. Override static launch
                    DynamicHangar = DynamicHangarOptions.DynamicLaunch;
                }
                else if (!loyalty.CanBuildShip(HangarShipUID))
                {
                    // If Player has deleted a Fighter Ship Design, this design would not have a
                    // valid fighter so we check if we can build it, otherwise we set DynamicLaunch
                    if (Parent != null)
                        Log.Warning($"InitHangar: Ship={Parent} CanBuildShip('{HangarShipUID}') == False, reverting to DynamicLaunch");
                    DynamicHangar = DynamicHangarOptions.DynamicLaunch;
                    HangarShipUID = DynamicHangarOptions.DynamicLaunch.ToString();
                }
            }
        }

        public void SetDynamicHangarFromShip()
        {
            DynamicHangar = ShipBuilder.GetDynamicHangarOptions(HangarShipUID);
        }

        public RoleName[] HangarRoles
        {
            get
            {
                var tempRoles = new Array<RoleName>();
                foreach (var roleName in PermittedHangarRoles)
                {
                    tempRoles.Add((RoleName)Enum.Parse(typeof(RoleName), roleName));
                }
                return tempRoles.ToArray();
            }
        }

        public string GetHangarShipName(Empire player)
        {
            if (ShipBuilder.IsDynamicHangar(HangarShipUID))
                return CarrierBays.GetDynamicShipName(this, player);
            return HangarShipUID;
        }

        public float BayOrdnanceUsagePerSecond(Empire player)
        {
            float ordnancePerSecond = 0;
            if (ModuleType == ShipModuleType.Hangar && HangarTimerConstant > 0)
            {
                string hangarShipName = GetHangarShipName(player);
                if (ResourceManager.GetShipTemplate(hangarShipName, out Ship template))
                    ordnancePerSecond = (template.ShipOrdLaunchCost) / HangarTimerConstant;
            }
            return ordnancePerSecond;
        }

        public bool IsObsolete(Empire player)
        {
            return player.ObsoletePlayerShipModules.Contains(UID);
        }

        public struct UpdateEveryFrameArgs
        {
            public FixedSimTime TimeStep;
            public float ParentX;
            public float ParentY;
            public float ParentRotation;
            public float ParentScale;
            public float Cos;
            public float Sin;
            public float BankSin;
            public float BankCos;
        }

        // Refactored by RedFox - @note This method is called very heavily, so many parts have been inlined by hand
        public void UpdateEveryFrame(in UpdateEveryFrameArgs a)
        {
            Vector2 offset = LocalCenter;
            float cx = a.ParentX + offset.X * a.Cos - offset.Y * a.Sin;
            float cy = a.ParentY + offset.X * a.Sin + offset.Y * a.Cos;
            Position.X = cx;
            Position.Y = cy;
            ZPos = HullSurfaceZ * a.BankCos - a.BankSin * offset.X;
            Rotation = a.ParentRotation; // assume parent rotation is already normalized
        }

        // radius padding for collision detection
        const float CollisionRadiusMultiplier = 11.5f;

        // Collision test with this ShipModule. Returns TRUE if point is inside this module
        // The collision bounds are APPROXIMATED by using radius checks. This means corners
        // are not accurately checked.
        // HitTest uses the World scene POSITION. Not module XML location
        public bool HitTestNoShields(Vector2 worldPos, float radius)
        {
            float r2 = radius + Radius;
            float dx = Position.X - worldPos.X;
            float dy = Position.Y - worldPos.Y;
            if ((dx*dx + dy*dy) > (r2*r2))
                return false; // definitely out of radius for SQUARE and non-square modules

            // we are a Square module? since we're already inside radius, collision happened
            if (XSize == YSize)
                return true;

            Capsule capsule = GetModuleCollisionCapsule();
            return capsule.HitTest(worldPos, radius);
        }

        // Gets the collision capsule in World coordinates
        public Capsule GetModuleCollisionCapsule()
        {
            float shorter = XSize <  YSize ? XSize : YSize; // wonder if .NET can optimize this? wanna bet no? :P
            float longer  = XSize >= YSize ? XSize : YSize;

            // if high module, use forward vector, if wide module, use right vector
            Vector2 longerDir = Rotation.RadiansToDirection();
            if (XSize > YSize) longerDir = longerDir.LeftVector();

            // now for more expensive and accurate capsule-line collision testing
            // since we can have 4x1 modules etc, we construct a capsule
            float smallerOffset = (shorter / longer) * longer * 8.0f;
            float longerOffset = longer * 8.0f - smallerOffset;

            return new Capsule(
                Position - longerDir * longerOffset,
                Position + longerDir * longerOffset,
                shorter * CollisionRadiusMultiplier
            );
        }

        [Pure] public bool HitTestShield(Vector2 worldPos, float radius)
        {
            float dx = Position.X - worldPos.X;
            float dy = Position.Y - worldPos.Y;
            float r2 = radius + ShieldHitRadius;
            return (dx*dx + dy*dy) <= (r2*r2);
        }

        // hit tests against grid position
        [Pure] public bool HitTestShield(Point gridPos, float radius)
        {
            float dx = (Pos.X*16f + XSize*8f) - (gridPos.X*16f + 8f);
            float dy = (Pos.Y*16f + YSize*8f) - (gridPos.Y*16f + 8f);
            float r2 = radius + ShieldHitRadius;
            return (dx*dx + dy*dy) <= (r2*r2);
        }

        // a ray that penetrated the shields ends on the module, not on its bubble
        public bool RayHitTest(Vector2 startPos, Vector2 endPos, float rayRadius, bool ignoreShields, out float distanceFromStart)
        {
            if (ShieldsAreActive && !ignoreShields)
            {
                return Position.RayCircleIntersect(rayRadius + ShieldHitRadius, startPos, endPos, out distanceFromStart);
            }

            distanceFromStart = Position.FindClosestPointOnLine(startPos, endPos).Distance(startPos);
            return distanceFromStart > 0f;
        }

        /// <summary>Distance at which a ship's death blast delivers half of its damage</summary>
        public const float ExplosionHalfDamageDistance = 150f;

        /// <summary>Closest distance a blast is measured from, so the falloff cannot spike</summary>
        public const float ExplosionMinDistance = 10f;

        /// <summary>
        /// Fraction of a ship's death blast that reaches a hull at the given distance.
        /// Its maximum, just under full damage, applies at any distance up to
        /// <see cref="ExplosionMinDistance"/>; half at <see cref="ExplosionHalfDamageDistance"/>.
        /// </summary>
        public static float ExplosionFalloff(float distance)
        {
            float d = distance.LowerBound(ExplosionMinDistance);
            return ExplosionHalfDamageDistance / (ExplosionHalfDamageDistance + d);
        }

        public static float DamageFalloff(Vector2 explosionCenter, Vector2 affectedPoint, float damageRadius, float moduleRadius)
        {
            float explodeDist = Math.Max(0f, explosionCenter.Distance(affectedPoint) - moduleRadius);
            float relativeDist = explodeDist / damageRadius;
            float falloff = (1f - relativeDist).Clamped(0f, 1f);
            return falloff * falloff; // (1-x)^2 where x=[0:1]
        }

        public void DebugDamageCircle()
        {
            if (Parent.Universe.DebugMode == DebugModes.Targeting)
                Parent.Universe.DebugWin?.DrawGameObject(DebugModes.Targeting,
                    this, Color.Goldenrod, lifeTime: 0.25f);
        }

        public float GetExplosionDamageOnShipExplode()
        {
            if (!Active)
                return 0f;

            float resist = ExplosiveResist > 0f && ExplosiveResist < 1f ? Health / (1f - ExplosiveResist) : 0f;
            float dmg = Explodes ? ExplosionDamage : 0f;
            return dmg - resist; // Allow negative damage (damage reducer)
        }

        public void DamageShield(float damageAmount, Projectile proj, out float remainder)
        {
            remainder = 0;
            if (damageAmount < 0.01f)
                return;
            
            remainder   = (damageAmount - ShieldPower).LowerBound(0);
            ShieldPower = (ShieldPower - damageAmount).LowerBound(0);

            if (proj != null && Parent.IsVisibleToPlayer)
                Shield.HitShield(Parent.Universe.Screen, this, proj);

            Parent.UpdateShields();
        }

        // return TRUE if all damage was absorbed (damageInOut is less or equal to 0)
        public bool DamageExplosive(GameObject source, ref float damageInOut, bool moduleExplosion = false)
        {
            if (damageInOut <= 0f)
                return true;
            //Empire.Universe?.DebugWin?.DrawCircle(DebugModes.SpatialManager, Center, Radius, 1.5f);
            Damage(source, damageInOut, out damageInOut, moduleExplosion: moduleExplosion);
            return damageInOut <= 0f;
        }

        void EvtDamageInflicted(GameObject source, float amount)
        {
            if      (source is Ship s)       source = s;
            else if (source is Projectile p) source = p.Owner ?? p.Module?.Parent;
            source?.OnDamageInflicted(this, amount);
        }

        // a module exploding inside the hull, or a shot that penetrated the shields, hits a shield module's health, never its shield
        bool HitsShields(GameObject source, bool moduleExplosion)
            => ShieldsAreActive && !moduleExplosion && source is not Projectile { IgnoresShields: true };

        public void Damage(GameObject source, float damageAmount, out float damageRemainder, float beamModifier = 1f,
                           bool moduleExplosion = false)
        {
            float damageModifier = 1f;
            float weaponEffect = 1f;
            if (source != null)
            {
                IDamageModifier mod = source.DamageMod;
                bool hitsShields = HitsShields(source, moduleExplosion);
                damageModifier = hitsShields ? mod.GetShieldDamageMod(this) : mod.GetArmorDamageMod(this);
                // a module's blast meets deflection with its raw damage, whatever weapon set it off
                if (!moduleExplosion)
                    weaponEffect = hitsShields ? mod.GetShieldEffect(this) : mod.GetArmorEffect(this);
            }

            float modifiedDamage = damageAmount * damageModifier;
            if (!TryDamageModule(source, modifiedDamage, damageAmount * weaponEffect, out float grossRemainder, beamModifier, moduleExplosion))
            {
                damageRemainder = 0f;
                if (source != null)
                {
                    EvtDamageInflicted(source, 0f);
                }
                if (!moduleExplosion)
                    Deflect(source); // FB: the projectile was deflected
                return; 
            }

            DebugDamageCircle();

            float absorbedDamage;
            if (damageModifier <= 0f) // full resistance: nothing gets past this module
            {
                absorbedDamage = damageAmount;
            }
            else
            {
                absorbedDamage = modifiedDamage - grossRemainder.LowerBound(0);
                if (damageModifier < 1) // below 1, resistance. above 1, vulnerability.
                    absorbedDamage /= damageModifier; // module absorbed more damage because of good resistance
            }

            if (source != null)
                EvtDamageInflicted(source, absorbedDamage);

            damageRemainder = (int)(damageAmount - absorbedDamage);
        }

        void Deflect(GameObject source)
        {
            if (!Parent.InFrustum || !Parent.Universe.IsShipViewOrCloser)
                return;

            if (source is Projectile proj && !proj.Explodes && proj.Duration >= 0)
            {
                proj.Deflect(Parent.Loyalty, Center3D);
            }
        }

        public void DebugDamage(float percent)
        {
            float health = Health * percent + ShieldPower;
            float damage = health.Clamped(0, Health + ShieldPower);
            Ship source = GetParent();
            Damage(source, damage);
        }

        public void DamageByRecoveredFromCrash(float modifier)
        {
            float percent;
            switch (Restrictions)
            {
                case Restrictions.E:
                case Restrictions.OE:
                case Restrictions.O:
                case Restrictions.xO: percent = 1; break;
                default:              percent = 0.95f; break; // contains I
            }
            
            Ship source = GetParent();
            if (Is(ShipModuleType.Engine))
                percent = source.Loyalty.Random.RollDice(20) ? 0.75f : 1;

            if (Is(ShipModuleType.Command)
                || Is(ShipModuleType.PowerPlant)
                || Is(ShipModuleType.Command)
                || Explodes)
            {
                percent = 0.95f;
            }

            if (ActualShieldPowerMax > 0)
                Damage(source, ActualShieldPowerMax); // Kill shield power first

            Damage(source, Health * percent * modifier);
        }

        public override void Damage(GameObject source, float damageAmount, float beamModifier = 1f)
        {
            Damage(source, damageAmount, out float _, beamModifier);
        }

        // Note - this assumes that projectile effect of ignore shield was taken into account.
        // deflection meets the damage with the weapon's bonus or penalty against armor or shields, before the module's resistances
        bool TryDamageModule(GameObject source, float modifiedDamage, float deflectionDamage, out float remainder,
                             float beamModifier, bool moduleExplosion)
        {
            remainder = modifiedDamage;
            if (source != null)
                Parent.SetLastDamagedBy(source);

            Parent.ShieldRechargeTimer = 0f;

            var beam = source as Beam;
            var proj = source as Projectile;

            bool damagingShields = HitsShields(source, moduleExplosion);
            if (beam == null) // only for projectiles
            {
                if (!damagingShields && !moduleExplosion && proj?.PowerDamage > 0)
                    CausePowerDamage(proj);

                float damageThreshold = damagingShields ? ShieldDeflection : Deflection;
                if (proj?.EmpDamage > damageThreshold && !damagingShields && !moduleExplosion)
                    CauseEmpDamage(proj); // EMP damage can be applied if not hitting shields

                if (deflectionDamage < damageThreshold && proj?.WeaponType != "Plasma")
                {
                    // Shield-deflected shots still flash the bubble — without this the
                    // shield silently absorbs sub-threshold hits with no visual feedback.
                    if (damagingShields && proj != null && Parent.IsVisibleToPlayer)
                        Shield.HitShield(Parent.Universe.Screen, this, proj, withMoreEffects: false);
                    return false; // no damage could be done, the projectile was deflected.
                }
            }

            if (damagingShields)
            {
                DamageShield(modifiedDamage, proj, out remainder);
                CauseSpecialBeamDamageToShield(beam, beamModifier);
                //Log.Info($"{Parent.Name} shields '{UID}' dmg {modifiedDamage} shld {ShieldPower} by {proj?.WeaponType}");
            }
            else
            {
                CauseSpecialBeamDamageNoShield(beam, beamModifier, moduleExplosion);
                float healthBefore = Health;
                float exoticDamageReduction = 2 - Parent.Loyalty.GetStaticExoticBonusMuliplier(ExoticBonusType.DamageReduction);
                modifiedDamage *= exoticDamageReduction;
                SetHealth(Health - modifiedDamage, source);
                remainder = modifiedDamage - healthBefore;

                //Log.Info($"{Parent.Name} module '{UID}' dmg {modifiedDamage}  hp  {Health} by {proj?.WeaponType}");
            }

            if (Parent.IsVisibleToPlayer)
            {
                if      (beam != null)            beam.CreateBeamHitParticles(ZPos, damagingShields);
                else if (proj?.Explodes == false) proj.CreateHitParticles(Center3D, damagingShields);

                if (!damagingShields)
                    CreateHitDebris(proj);
            }

            return true;
        }

        void CreateHitDebris(Projectile proj)
        {
            if (proj != null && (proj.Weapon.Tag_Kinetic || proj.Weapon.Explodes))
            {
                var random = Random;
                if (random.RollDice(20)) // X % out of 100 that we spawn debris
                {
                    Vector2 velocity = Parent.Velocity + random.Vector2D(Parent.Velocity.Length()) * (1 + random.RollDie(200) / 100);
                    SpawnDebris(velocity, 1, ignite: false);
                }
            }
        }

        void CauseEmpDamage(Projectile proj)
        {
            if (proj.EmpDamage > 0f)
            {
                Parent.CauseEmpDamage(proj.EmpDamage);
                if (proj.Explodes)
                    proj.EmpDamage = 0f;
            }
        }

        void CausePowerDamage(Projectile proj)
        {
            Parent.CausePowerDamage(proj.PowerDamage);
            if (proj.Explodes)
                proj.PowerDamage = 0f;
        }

        void CauseSpecialBeamDamageToShield(Beam beam, float beamModifier)
        {
            if (beam != null)
            {
                CauseSiphonDamage(beam, beamModifier);
                BeamTractorDamage(beam, beamModifier, hittingShields: true);
            }
        }

        void CauseSpecialBeamDamageNoShield(Beam beam, float beamModifier, bool moduleExplosion)
        {
            if (beam != null)
            {
                if (!moduleExplosion)
                    BeamPowerDamage(beam, beamModifier);
                BeamTroopDamage(beam, beamModifier);
                BeamTractorDamage(beam, beamModifier, hittingShields: false);
                BeamRepulsionDamage(beam);
            }
        }

        void BeamPowerDamage(Beam beam, float beamModifier)
        {
            if (beam.Weapon.PowerDamage > 0)
                Parent.CausePowerDamage(beam.Weapon.PowerDamage * beamModifier);
        }

        void BeamTroopDamage(Beam beam, float beamModifier)
        {
            if (beam.Weapon.TroopDamageChance > 0f)
                Parent.CauseTroopDamage(beam.Weapon.TroopDamageChance * beamModifier);
        }

        void BeamTractorDamage(Beam beam, float beamModifier, bool hittingShields)
        {
            if (beam.Weapon.TractorDamage > 0f)
                Parent.CauseTractorDamage(beam.Weapon.TractorDamage * beamModifier, hittingShields);
        }

        void BeamRepulsionDamage(Beam beam)
        {
            if (beam.Weapon.RepulsionDamage > 0)
                Parent.CauseRepulsionDamage(beam);
        }

        void CauseSiphonDamage(Beam beam, float beamModifier)
        {
            if (beam.Weapon.SiphonDamage > 0f)
            {
                float damage = beam.Weapon.SiphonDamage * beamModifier;
                float drained = damage.UpperBound(ShieldPower).LowerBound(0);
                ShieldPower -= drained;
                beam.Owner?.AddPower(drained);
                Parent.UpdateShields();
            }
        }

        public override void Die(GameObject source, bool cleanupOnly)
        {
            ShieldPower = 0f;
            ShieldPower = 0f;
            Shield?.RemoveLight(Parent.Universe.Screen);

            if (Active && Parent.IsVisibleToPlayer)
            {
                var center = new Vector3(Position.X, Position.Y, -100f);
                bool parentAlive = !Parent.Dying;

                var p = Parent.Universe.Screen.Particles;
                if (p != null) // can be null in unit tests
                {
                    for (int i = 0; i < 30; ++i)
                    {
                        Vector3 pos = parentAlive ? center : new Vector3(Parent.Position, Random.Float(-25f, 25f));
                        p.Explosion.AddParticle(pos);
                    }
                }

                SpawnDebris(Parent.Velocity, 0, ignite: true);
            }

            Active = false;
            if (Health > 0f) // potential recursive re-entrance
                SetHealth(0f, source ?? (object)"Die");
            Parent.OnModuleDeath(this);

            if (!cleanupOnly && source != null)
            {
                if (Parent.Active && Parent.IsVisibleToPlayer)
                    GameAudio.PlaySfxAsync("sd_explosion_ship_det_small", Parent.SoundEmitter);

                if (Explodes)
                {
                    // ShipModule has died and will now explode internally
                    Parent.DamageModuleExplosion(source, this);
                }
            }
        }

        // a module under a hull part just lost goes with it, quietly: dead with no blast, debris or sound, as its part's own blast shows it
        internal void DieWithItsPart()
        {
            if (!Active)
                return;
            ShieldPower = 0f;
            Shield?.RemoveLight(Parent.Universe.Screen);
            Active = false;
            SetHealth(0f, "Part lost");
            Parent.OnModuleDeath(this);
        }

        // a recovered ship's module back at this share of its health, dead at none, quietly: no blast, debris or sound, and its shield empty; one alive keeps at least 1 health, below which a module dies
        internal void SetRecoveredHealth(float share)
        {
            float maxHealth = ActualMaxHealth;
            float health = share > 0f ? (maxHealth * share).LowerBound(1f).UpperBound(maxHealth) : 0f;
            Parent.OnHealthChange(health - Health, "Recovered");
            Health = health;
            Active = health > 0f;
            OnFire = health < maxHealth * OnFireThreshold;
            ShieldPower = 0f;
        }

        void ResurrectModule()
        {
            Active = true;
            Parent.OnModuleResurrect(this);
        }

        void SpawnDebris(Vector2 velocity, int count, bool ignite)
        {
            float size = Radius.LowerBound(16);
            if (count == 0)
                count = Random.Int(0, (int)(Area * 0.5f + 1f));
            else
                size *= 0.1f;

            if (count != 0)
            {
                SpaceJunk.SpawnJunk(Parent.Universe, count, Position, velocity, this,
                                    maxSize: size, ignite:ignite);
            }
        }

        //added by gremlin boarding parties
        public bool LaunchBoardingParty(Troop troop, out Ship ship)
        {
            ship = null;
            if (!IsTroopBay || !Powered || Parent.Dismantling)
                return false;

            if (HangarShip != null) // this bay's ship is already out
            {
                if (HangarShip.AI.State == AIState.ReturnToHangar
                    || HangarShip.AI.State == AIState.AssaultPlanet
                    || HangarShip.AI.EscortTarget != null
                    || HangarShip.AI.OrbitTarget != null)
                {
                    return false;
                }
                HangarShip.DoEscort(Parent);
                ship = HangarShip;
                return true;
            }

            if (HangarTimer <= 0f && HangarShip == null) // launch the troopship
            {
                string assaultShuttle = Parent.Loyalty.GetAssaultShuttleName();
                ship = Ship.CreateTroopShipAtPoint(Parent.Universe, assaultShuttle, Parent.Loyalty,
                    Position, troop, LaunchPlan.Hangar, rotationDeg: ActualRotationDegrees);
                if (ship == null)
                    return false;

                Parent.OnShipLaunched(ship, this);
                HangarShip.DoEscort(Parent);
                troop.LandOnShip(HangarShip); // Transfer our troop onto the shuttle we just spawned
                return true;
            }

            return false;
        }

        public void ScrambleFighter()
        {
            if (IsTroopBay || IsSupplyBay || !Powered)
                return;

            var fighter = HangarShip;
            var carrier = Parent;
            if (fighter != null && fighter.Active)
            {
                if (fighter.IsLanding
                    || fighter.AI.HasPriorityTarget
                    || fighter.AI.IgnoreCombat
                    || fighter.AI.Target != null
                    || (fighter.Position.InRadius(carrier.Position, Parent.SensorRange) && fighter.AI.State != AIState.ReturnToHangar))
                {
                    return;
                }

                if (fighter.AI.State != AIState.ReturnToHangar
                    || fighter.Supply.Resupply() is not ResupplyReason.NotNeeded and not ResupplyReason.LowOrdnanceNonCombat)
                {
                    fighter.DoEscort(Parent);
                }
                return;
            }

            if (HangarTimer <= 0f && (fighter == null || !fighter.Active))
            {
                Ship hangarShip = Ship.CreateShipFromHangar(Parent.Universe, this, carrier.Loyalty, carrier.Position + LocalCenter, carrier);
                if (hangarShip != null)
                {
                    carrier.OnShipLaunched(hangarShip, this);
                    hangarShip.DoEscort(carrier);
                }
                else
                {
                    HangarTimer = 1; // try again in 1 secondd
                }
            }
        }

        public void ResetHangarTimer()
        {
            if (HangarTimerConstant > 0f)
                HangarTimer = HangarTimerConstant;
        }

        public void SetHangarShip(Ship ship)
        {
            HangarShip = ship;
        }

        public void ResetHangarShipWithReturnToHangar(Ship newShipToLink)
        {
            SetHangarShip(newShipToLink);
            newShipToLink.Mothership = Parent;
            newShipToLink.AI.OrderReturnToHangar();
        }

        public override void Update(FixedSimTime timeStep)
        {
            if (Active && Health < 1f)
            {
                Die(Parent.LastDamagedBy, false);
            }
            else if (!Active && Health > 1f)
            {
                ResurrectModule();
            }

            if (Active && Is(ShipModuleType.Hangar))
                HangarTimer -= timeStep.FixedTime;

            // Shield Recharge / Discharge, down while its ship comes apart
            if (Is(ShipModuleType.Shield))
            {
                float shieldMax = ActualShieldPowerMax;
                ShieldPower = Parent.Dismantling ? 0f : RechargeShields(ShieldPower, shieldMax, timeStep); // use regular recharge
            }

            if (TransporterTimer > 0)
                TransporterTimer -= timeStep.FixedTime;
        }

        float RechargeShields(float shieldPower, float shieldMax, FixedSimTime timeStep)
        {
            if (!Active || !Powered)
                return shieldPower;
            if (shieldPower >= ActualShieldPowerMax)
                return ActualShieldPowerMax;

            float rechargeRate = timeStep.FixedTime * (Parent.ShieldRechargeTimer > ShieldRechargeDelay 
                                                        ? ShieldRechargeRate 
                                                        : ShieldRechargeCombatRate);

            Parent.Loyalty.AddExoticConsumption(ExoticBonusType.ShieldRecharge, rechargeRate);
            float rechargeExoticBonus = Parent.Loyalty.GetDynamicExoticBonusMuliplier(ExoticBonusType.ShieldRecharge);
            return (shieldPower + rechargeRate*rechargeExoticBonus).Clamped(0, shieldMax);
        }

        // a charge from outside the ship reaches only a shield that would recharge by itself
        public void ChargeShield(float charge)
        {
            if (Active && Powered && Is(ShipModuleType.Shield) && ShieldPower < ActualShieldPowerMax)
                ShieldPower = (ShieldPower + charge).UpperBound(ActualShieldPowerMax);
        }

        public float GetActualMass(Empire loyalty, float ordnancePercent, bool useMassModifier = true)
        {
            float mass = Mass;
            if (Is(ShipModuleType.Armor))
                mass *= loyalty.data.ArmourMassModifier;

            if (Is(ShipModuleType.Ordnance))
                mass = (mass * ordnancePercent).LowerBound(mass * 0.1f);

            // regular positive mass modules
            float positiveMass = mass * (useMassModifier ? loyalty.data.MassModifier : 1);
            if (mass >= 0f)
                return positiveMass;

            // only allow negative mass modules (mass reduction devices)
            // if we're powered, otherwise return their absolute mass
            return Powered ? mass: Math.Abs(positiveMass);
        }

        // @note This is called every frame for every module for every ship in the universe
        public void UpdateDamageVisualization(FixedSimTime timeStep, float scale, bool visible)
        {
            if (visible && OnFire)
            {
                var p = Parent.Universe.Screen.Particles;
                if (p != null)
                {
                    var vis = DamageVisualizer;
                    if (vis == null)
                    {
                        DamageVisualizer = vis = new ShipModuleDamageVisualization(this, p);
                    }
                    vis.Update(timeStep, Center3D, scale, Active);
                }
            }
            else // destroy immediately when out of vision range or if module is no longer OnFire
            {
                DamageVisualizer = null;
            }
        }

        public void UpdateWhileDying(FixedSimTime timeStep, float scale, bool visible)
        {
            if (CanVisualizeDamage)
            {
                if (visible)
                {
                    UpdateDamageVisualization(timeStep, scale, visible: true);
                }
                else
                {
                    DamageVisualizer = null;
                }
            }
        }

        // a repair, not a health tech's bonus, under a lost hull part flashes on it
        public float Repair(float repairAmount, bool techBonus = false)
        {
            if (Health >= ActualMaxHealth || repairAmount <= 0)
                return repairAmount;

            float neededRepair = ActualMaxHealth - Health;
            float maxRepairAmount = ActualMaxHealth.UpperBound(ActualMaxHealth * (1 / (1 + RepairDifficulty)));
            float actualRepair = maxRepairAmount.UpperBound(repairAmount).UpperBound(neededRepair);

            float repairLeft = (repairAmount - actualRepair).Clamped(0, repairAmount);
            SetHealth(Health + actualRepair, "Repair");
            if (!techBonus)
                Parent.MarkPartRepaired(this);
            VisualizeRepair();

            var u = Parent.Universe;
            if (u != null && u.Debug && u.IsSystemViewOrCloser && u.Screen.ShowShipNames)
            {
                var blinkingColor = GameBase.Base.FrameId % 2 == 0 ? Color.GreenYellow : Color.LightGreen;
                u.DebugWin?.DrawCircle(u.DebugWin.Mode, Position, Radius+2, blinkingColor, 1f);
            }

            return repairLeft;
        }

        public float GetRepairPriority(float criticalModulePercent)
        {
            float maxHealth = ActualMaxHealth;
            float healthPercent = Health / maxHealth;
            if (healthPercent.AlmostEqual(1.0f))
                return 0;

            // < critical modules get priority 1.0, non-critical modules are repaired linearly
            float damagePriority = healthPercent < criticalModulePercent ? 1f : 1f - healthPercent;

            // best modules get priority 1.0
            float moduleImportance = 1.0f - ((float)ModulePriority / MaxPriority);

            // conduits don't need to be fully repaired
            // prefer regular engines instead of maneuver thrusters
            if (ModuleType == ShipModuleType.PowerConduit ||
                (ModuleType == ShipModuleType.Engine && Thrust == 0f && WarpThrust == 0f))
            {
                moduleImportance *= 0.75f;
            }

            // adding 1 so modules which are fully healthy (0 priority) will never be the same as
            // very low priority modules
            return 1 + damagePriority * moduleImportance;
        }

        // none regenerates under a hull part lost until repairs make the part whole again
        public void RegenerateSelf()
        {
            if (Regenerate > 0 && HealthPercent < 0.99f && !Parent.UnderLostPart(this))
            {
                bool unpowered = !Powered && PowerDraw > 0f;
                if (!Active)
                {
                    // a destroyed module comes back only while power reaches its slot, at 20% plus its tech level a second
                    if (!unpowered && Random.RollDice(20 + TechLevel))
                        SetHealth(Health + Regenerate, "Regenerate");
                }
                else
                {
                    // If the module is not powered and needs power, the regeneration is 10%
                    float regeneration = unpowered ? Regenerate * 0.1f : Regenerate;
                    SetHealth(Health + regeneration, "Regenerate");
                }
            }
        }

        public void VisualizeRepair()
        {
            if (Parent.IsVisibleToPlayer)
            {
                var p = Parent.Universe.Screen.Particles;
                if (p != null) // null in unit tests
                {
                    Vector3 repairEffectOrigin = Position.ToVec3(ZPos - 50f); // -Z is up towards the camera
                    for (int i = 0; i < 2; i++)
                        p.BlueSparks.AddParticle(repairEffectOrigin);
                }
            }
        }

        // Used for picking best repair candidate based on main  module type (disregard secondary module functions)
        public int ModulePriority
        {
            get
            {
                switch (ModuleType)
                {
                    case ShipModuleType.Command:      return 0;
                    case ShipModuleType.PowerConduit: return 1;
                    case ShipModuleType.PowerPlant:   return 2;
                    case ShipModuleType.Engine:       return 3;
                    case ShipModuleType.Shield:       return 4;
                    default:                          return 5;
                    case ShipModuleType.Armor:        return 6;
                }
            }
        }

        public Color GetHealthStatusColor()
        {
            float healthPercent = HealthPercent;

            if (Parent.Universe.Debug && IsExternal)
            {
                if (healthPercent >= 0.5f) return Color.Blue;
                if (healthPercent >  0.0f) return Color.DarkSlateBlue;
                return Color.DarkSlateGray;
            }

            if (healthPercent >= 0.90f) return Color.Green;
            if (healthPercent >= 0.65f) return Color.GreenYellow;
            if (healthPercent >= 0.45f) return Color.Yellow;
            if (healthPercent >= 0.15f) return Color.OrangeRed;
            if (healthPercent >  0.00f) return Color.Red;
            return Color.Black;
        }

        // @todo Find a way to get rid of this duplication ?
        public Color GetHealthStatusColorWhite()
        {
            float healthPercent = HealthPercent;

            if (healthPercent >= 0.90f) return Color.White;
            if (healthPercent >= 0.65f) return Color.GreenYellow;
            if (healthPercent >= 0.45f) return Color.Yellow;
            if (healthPercent >= 0.15f) return Color.OrangeRed;
            if (healthPercent >  0.00f) return Color.Red;
            return Color.Black;
        }

        public float CalculateModuleOffenseDefense(int slotCount)
        {
            return CalculateModuleOffense() + CalculateModuleDefense(slotCount);
        }

        public float CalculateModuleDefense(int slotCount) => CalculateModuleDefense(slotCount, Bonuses, ActualShieldPowerMax);

        public float CalculateModuleDefense(int slotCount, EmpireHullBonuses bonuses, float shieldsMax)
        {
            if (slotCount <= 0)
                return 0f;

            float def = 0f;

            def += TemplateMaxHealth * bonuses.HealthMod * 0.005f; // Div 200

            // FB: Added Shield related calcs
            if (shieldsMax > 0)
            {
                float shieldDef      = shieldsMax * 0.02f; // div 50
                float shieldCoverage = ((ShieldRadius + 8f) * (ShieldRadius + 8f) * 3.14159f) / 256f / slotCount;

                shieldDef *= shieldCoverage < 1 ? shieldCoverage : 1f;
                shieldDef *= 1 + ShieldKineticResist * 0.2f;
                shieldDef *= 1 + ShieldEnergyResist * 0.2f;
                shieldDef *= 1 + ShieldBeamResist * 0.2f;
                shieldDef *= 1 + ShieldExplosiveResist * 0.2f;
                shieldDef *= 1 + ShieldPlasmaResist * 0.2f;

                shieldDef *= ShieldRechargeRate > 0 ? ShieldRechargeRate / (shieldsMax * 0.01f) : 1f;
                shieldDef *= ShieldRechargeDelay > 0 ? 1f / ShieldRechargeDelay : 1f;
                shieldDef *= ShieldRechargeCombatRate > 0 ? 1 + ShieldRechargeCombatRate / (shieldsMax * 0.04f) : 1f;

                shieldDef *= 1 + ShieldDeflection / 50f; // FB: Shield Threshold is much more effective than Damage threshold as it apples to the shield bubble.
                def       += shieldDef;
            }

            // FB: All resists are divided by 5 since there are 5 weapon types
            def *= 1 + BeamResist * 0.2f;
            def *= 1 + KineticResist * 0.2f;
            def *= 1 + EnergyResist * 0.2f;
            def *= 1 + PlasmaResist * 0.2f;
            def *= 1 + ExplosiveResist * 0.2f;

            def *= 1 + Deflection * 0.01f;
            def *= ModuleType == ShipModuleType.Armor ? 1 + APResist * 0.5f : 1f;

            def += ECM;
            def *= 1 + EMPProtection / Area * 0.002f; // per slot, div 500

            // Engines
            def += (TurnThrust + WarpThrust + Thrust) / 15000f;

            def += PowerFlowMax * bonuses.PowerFlowMod * 0.02f; // div 50
            def += PowerStoreMax * 0.002f; // div 500
            def += TroopCapacity * 50;
            def += BonusRepairRate * bonuses.RepairRateMod * 0.5f;
            def += AmplifyShields * 0.05f; // div 20
            def += Regenerate * 0.1f; // div 10

            return def;
        }

        public float CalculateModuleOffense() => CalculateModuleOffense(Parent?.Loyalty);

        // hangarOwner picks the ships a dynamic hangar launches, without one the hangar is valued by its size
        public float CalculateModuleOffense(Empire hangarOwner)
        {
            float off = InstalledWeapon?.CalculateOffense(this) ?? 0f;

            off += IsTroopBay ? 50 : 0;
            if (ModuleType != ShipModuleType.Hangar || HangarShipUID.IsEmpty()
                                                    || HangarShipUID == "NotApplicable"
                                                    || IsSupplyBay
                                                    || IsTroopBay)
                return off;

            if (DynamicHangar != DynamicHangarOptions.Static)
            {
                string shipName = hangarOwner != null && hangarOwner.Id != -1 ? hangarOwner.GetDynamicHangarShip(this) : null;
                if (shipName.NotEmpty() && ResourceManager.GetShipTemplate(shipName, out Ship hShip))
                {
                    off += hShip.GetStrength();
                }
                else
                {
                    off += MaximumHangarShipSize * 100 * PermittedHangarRoles.Length / HangarTimerConstant.LowerBound(1);
                }
            }
            else
            {
                if (ResourceManager.GetShipTemplate(HangarShipUID, out Ship hShip))
                    off += hShip.GetStrength();
                else
                    off += 100f;
            }

            return off * 0.5f;
        }

        public static int DefaultFacingFor(ModuleOrientation orientation)
        {
            switch (orientation)
            {
                default:
                case ModuleOrientation.Normal: return 0;
                case ModuleOrientation.Left:   return 270;
                case ModuleOrientation.Right:  return 90;
                case ModuleOrientation.Rear:   return 180;
            }
        }

        // NEW: `orientedSize` comes from DesignSlot data and is already correct
        //      `ModuleOrientation` is only for visual rotation of the module texture
        //      `turretAngle` is now only the turret's default arc direction
        void SetModuleSizeRotAngle(Point orientedSize, ModuleOrientation moduleRot, int turretAngle)
        {
            XSize = orientedSize.X;
            YSize = orientedSize.Y;
            TurretAngle = turretAngle;
            ModuleRot = moduleRot;
        }

        public void SetModuleRotation(int w, int h, ModuleOrientation moduleRot, int turretAngle)
        {
            TurretAngle = turretAngle;
            ModuleRot = moduleRot;
            switch (moduleRot)
            {
                case ModuleOrientation.Normal:
                case ModuleOrientation.Rear:
                    XSize = w;
                    YSize = h;
                    break;
                case ModuleOrientation.Left:
                case ModuleOrientation.Right:
                    XSize = h; // if the module is facing left or right, then length is now height
                    YSize = w;
                    break;
            }
        }

        // Assuming this is a TEMPLATE, returns the oriented size
        public Point GetOrientedSize(ModuleOrientation orientation)
        {
            if (orientation == ModuleOrientation.Left || orientation == ModuleOrientation.Right)
                return new Point(YSize, XSize);
            return new Point(XSize, YSize);
        }

        public Point GetOrientedSize(string slotOrientation)
        {
            if (Enum.TryParse(slotOrientation, out ModuleOrientation orientation))
                return GetOrientedSize(orientation);
            return new Point(XSize, YSize);
        }

        // For specific cases were non squared icons requires a different texture when oriented,
        // for example 1x2 light thrusters
        public bool GetOrientedModuleTexture(ref SubTexture tex, ModuleOrientation orientation)
        {
            if (DisableRotation)
                return false;

            SubTexture t;
            switch (orientation)
            {
                default: return false;
                case ModuleOrientation.Left:
                case ModuleOrientation.Right: t = ResourceManager.OrientedModuleTexture(IconTexturePath, rear: false); break; // mirrored on the ship's right half
                case ModuleOrientation.Rear:  t = ResourceManager.OrientedModuleTexture(IconTexturePath, rear: true);  break;
            }

            if (t != null)
            {
                tex = t;
                return true;
            }
            return false;
        }

        // the art as the shipyard draws it: turned art if any, else the base art turned or flipped, mirrored on the right half
        public SubTexture GetDrawnTexture(bool rightHalf, out float turn, out SpriteEffects effects)
        {
            SubTexture tex = ModuleTexture;
            bool oriented = GetOrientedModuleTexture(ref tex, ModuleRot);
            turn = 0f;
            effects = SpriteEffects.None;
            switch (ModuleRot)
            {
                case ModuleOrientation.Left when !oriented:  turn = -RadMath.HalfPI; break;
                case ModuleOrientation.Right when !oriented: turn = RadMath.HalfPI; break;
                case ModuleOrientation.Rear when !oriented:  effects = SpriteEffects.FlipVertically; break;
                case ModuleOrientation.Normal:
                    if (rightHalf && ModuleType != ShipModuleType.PowerConduit)
                        effects = SpriteEffects.FlipHorizontally;
                    break;
                case ModuleOrientation.Left:
                case ModuleOrientation.Right:
                    if (rightHalf)
                        effects = SpriteEffects.FlipHorizontally;
                    break;
            }
            return tex;
        }

        public override Vector2 JammingError()
        {
            return Parent?.JammingError() ?? Vector2.Zero;
        }

        public bool FighterOut
        {
            get
            {
                if (IsTroopBay || IsSupplyBay)
                    return false;

                return HangarShip?.Active == true;
            }
        }

        public override string ToString()
        {
            return $"{UID}  {Id}  {XSize}x{YSize} {Restrictions} grid={Pos.X},{Pos.Y} local={LocalCenter.X};{LocalCenter.Y} hp={Health} world={Position} ship={Parent?.Name}";
        }

        public void Dispose()
        {
            // nulling the parent will cause a big can of worms -_-,
            // we get a lot of null ref exceptions
            //Parent = null;
            //Flyweight = null;
            //Bonuses = null;

            DamageVisualizer = null;
            Shield = null;
            HangarShip = null;
            Mem.Dispose(ref InstalledWeapon);
            SetSystem(null);
        }
    }
}