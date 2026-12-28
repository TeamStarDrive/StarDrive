using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Ship_Game.AI;
using Ship_Game.Audio;
using Ship_Game.Empires.Components;
using Ship_Game.Fleets;
using Ship_Game.Gameplay;
using Ship_Game.Ships.Components;
using SynapseGaming.LightingSystem.Rendering;
using System;
using System.Collections.Generic;
using System.Threading;
using SDGraphics;
using SDUtils;
using Ship_Game.Data.Serialization;
using Ship_Game.ExtensionMethods;
using Rectangle = SDGraphics.Rectangle;

namespace Ship_Game.Ships
{
    [StarDataType]
    public partial class Ship : PhysicsObject, IDisposable
    {
        [StarData] public string VanityName = ""; // user modifiable ship name. Usually same as Ship.Name

        public float SensorRange = 20000f;
        public float MaxBank = 0.5236f;

        public Vector2 ProjectedPosition;
        public Thruster[] ThrusterList = Empty<Thruster>.Array;

        public Array<Weapon> Weapons = new();
        [StarData] float JumpTimer = 3f;
        public AudioEmitter SoundEmitter = new(maxDistance: GameAudio.ShipSfxDistance);
        [StarData] public float ScuttleTimer = -1f;
        
        [StarData] public Fleet Fleet;
        // Ship's rotated offset from fleet center
        [StarData] public Vector2 FleetOffset;

        // Unrotated fleet offset from [0,0]
        [StarData] public Vector2 RelativeFleetOffset;

        // TRUE while this ship is a freshly-joined reinforcement that hasn't yet
        // reached its fleet formation slot. While set, the ship is excluded from the
        // fleet's "majority assembled" speed/warp throttling, so a wave of new ships
        // joining mid-transit can't drag the established fleet down - they catch up at
        // full speed on their own. Transient: Fleet.Update clears it once in formation.
        public bool CatchingUpToFleet;

        public Array<ShipModule> BombBays = new();
        [StarData] public CarrierBays Carrier;
        [StarData] public ConstructionShip Construction;
        [StarData] public ShipResupply Supply;
        public bool ShipStatusChanged;
        public bool IsMeteor { get; private set; }

        [StarData] Planet TetheredTo;
        [StarData] public Vector2 TetherOffset;
        public float EMPDamage { get; private set; }
        [StarData] public float YRotation;
        public float MechanicalBoardingDefense;
        [StarData] public float CurrentMechanicalBoardingDefense { get; private set; }
        public float TroopBoardingDefense { get; private set; }
        public float VehicleBoardingDefense { get; private set; }
        float BoardingDefenseMaxSeen;
        public float ECMValue;
        [StarData] public IShipDesign ShipData;
        [StarData] public int Kills;
        [StarData] public float Experience;
        public bool EnginesKnockedOut;
        public float InhibitionRadius;
        public bool IsPlatform;
        public bool IsGuardian; // All Remnant ships are guardians
        SceneObject ShipSO;
        public bool ManualHangarOverride;
        [StarData] public Ship Mothership;
        [StarData] public string Name;   // name of the original design of the ship, eg "Subspace Projector". Look at VanityName
        public float PackDamageModifier { get; private set; }

        // Current owner of this ship.
        // This is accessed a lot, so we keep it as a public field
        [StarData] public Empire Loyalty;
        public LoyaltyChanges LoyaltyTracker { get; private set; }
        public void LoyaltyChangeFromBoarding(Empire empire, bool addNotification = true) => LoyaltyTracker.SetBoardingLoyalty(empire, addNotification);
        public void LoyaltyChangeByGift(Empire empire, bool addNotification = true) => LoyaltyTracker.SetLoyaltyForAbsorbedShip(empire, addNotification);
        public void LoyaltyChangeAtSpawn(Empire empire) => LoyaltyTracker.SetLoyaltyForNewShip(empire);

        [StarData] public float Ordinance { get; private set; } // FB: use ChanceOrdnance function to control Ordnance
        public float OrdnanceMin { get; private set; } // FB: minimum ordnance required to fire any of the ship's weapons
        public float OrdinanceMax;
        [StarData] public ShipAI AI { get; private set; }

        public float ShieldPercent;
        public float ArmorMax;
        public float ShieldMax;

        // Total sum of all active shield module's current power
        public float ShieldPower { get; private set; }

        // the hull's I slots that hold a module, or its IO slots when no I slot holds one
        public int NumInternalSlots => Grid.NumInternalSlots;

        // active internal modules SLOTS that have health > 0
        public int ActiveInternalModuleSlots;

        [StarData] public float PowerCurrent;
        public float PowerFlowMax;
        public float PowerStoreMax;
        public float PowerDraw;
        // no reactor works, or something emptied its store: its beams stop and cannot start, and its lights go out
        public bool OutOfPower { get; private set; }
        // the least power any of its working energy weapons needs to fire, 0 without any
        public float CheapestEnergyShot { get; private set; }
        public bool ReactorsWork => PowerFlowMax > 0f;
        public Power NetPower;
        readonly AudioHandle JumpSfx = new();

        [StarData] public int Level;
        int MaxHealthRevision;
        public float HealthMax { get; private set; }
        public int TroopCapacity;
        public float OrdAddedPerSecond;
        public float ShieldRechargeTimer;
        [StarData] public bool InCombat;
        public float XRotation;
        public float BonusEMPProtection;
        public bool InPlayerSensorRange => KnownByEmpires.KnownByPlayer(Universe);
        public KnownByEmpire KnownByEmpires;
        public KnownByEmpire PlayerProjectorHasSeenEmpires;
        public bool EMPDisabled;
        public float TractorDamage { get; private set; }
        private bool BeingTractored;
        float UpdateTimer;

        float HighAlertTimer;
        public bool OnHighAlert => HighAlertTimer > 0f;
        public bool OnLowAlert => HighAlertTimer <= 0f;
        public const float HighAlertSeconds = 10;
        public void SetHighAlertStatus() => HighAlertTimer = HighAlertSeconds;
        public float GetHighAlertTimer() => HighAlertTimer;

        public float ExplorePlanetDistance => (SensorRange * 0.1f).LowerBound(500) * Loyalty.data.Traits.ExploreDistanceMultiplier;
        public float ExploreSystemDistance => SensorRange * Loyalty.data.Traits.ExploreDistanceMultiplier;

        public float InternalSlotsHealthPercent; // number_Alive_Internal_slots / number_Internal_slots
        Vector3 DieRotation;
        [StarData] private float DieTimer;
        [StarData] public float BaseStrength;
        [StarData] public bool Dying;

        /// TRUE if this ship has been completely destroyed, or is displaying its Dying animation
        public bool IsDeadOrDying => !Active || Dying;

        /// TRUE if this ship is Active and not displaying its Dying animation
        public bool IsAlive => Active && !Dying;

        [StarData] public PlanetCrash PlanetCrash;
        [StarData] public LaunchShip LaunchShip;
        [StarData] public LandShip LandShip;
        private bool ReallyDie;
        private bool HasExploded;
        // rolled a derelict death: no main explosion and no death blast
        bool RolledDerelict;
        // the derelict drifts, by its hull's roll or as salvage ops are off
        bool RolledDrifting;
        // the Derelict* flags of a rolled derelict death that leaves one: a derelict takes the hull when the ship is removed, once
        int LeavesDerelict;
        const int DerelictLeaves = 1, DerelictSalvageable = 2, DerelictSeen = 4;
        // debug: its death is a derelict one of this kind, with no roll
        enum DebugDerelictKind { None, Drifting, Salvageable }
        DebugDerelictKind DebugDerelict;
        public float TotalDps { get; private set; }

        public bool HasCommand;
        public int SecondsAlive { get; private set; } // FB - for scrap loop warnings

        public ReaderWriterLockSlim SupplyLock = new ReaderWriterLockSlim();
        public int TrackingPower;
        public int TargetingAccuracy;
        public float ResearchPerTurn;
        public float TotalRefining;

        public float BoardingDefenseTotal => CurrentMechanicalBoardingDefense + TroopBoardingDefense;
        public float BoardingDefenseMax => MechanicalBoardingDefense + VehicleBoardingDefense;

        public float FTLModifier { get; private set; } = 1f;
        [StarData] public Planet HomePlanet { get; private set; }

        public Weapon FastestWeapon => Weapons.FindMax(w => w.ProjectileSpeed);

        public bool IsLaunching => LaunchShip != null;
        public bool IsLanding => LandShip != null;
        public bool IsLaunchingOrLanding => LaunchShip != null || LandShip != null;
        public bool IsMiningShip            => Loyalty.data.DefaultMiningShip == Name || Empire.DefaultMiningShipName == Name;
        public bool IsDefaultAssaultShuttle => Loyalty.data.DefaultAssaultShuttle == Name || Empire.DefaultBoardingShuttleName == Name;
        public bool IsDefaultTroopShip      => !IsDefaultAssaultShuttle && (Loyalty.data.DefaultTroopShip == Name || DesignRole == RoleName.troop);
        public bool IsDefaultTroopTransport => IsDefaultTroopShip || IsDefaultAssaultShuttle;
        public bool IsSingleTroopShip       => ShipData.IsSingleTroopShip;
        public bool IsTroopShip             => ShipData.IsTroopShip;
        public bool IsBomber                => ShipData.IsBomber;
        public bool IsSubspaceProjector     => ShipData.IsSubspaceProjector;
        public bool IsDysonSwarmController  => ShipData.IsDysonSwarmController;
        public bool IsResearchStation       => ShipData.IsResearchStation;
        public bool IsMiningStation         => ShipData.IsMiningStation;
        public bool IsSalvageStation        => ShipData.IsSalvageStation;
        public bool IsSalvagePlatform       => ShipData.IsSalvagePlatform;
        public bool IsSalvageShip           => ShipData.IsSalvageShip;
        // a salvage ship takes no orders while its mission holds it; an idle or captured one is a ship like any other
        public bool WorksForSalvage         => IsSalvageShip && Commands.Goals.SalvageMission.OfShip(this) != null;

        public bool HasBombs                => BombBays.Count > 0;
        public bool IsEmpireSupport         => DesignRoleType == RoleType.EmpireSupport;
        public bool Resupplying             => AI.State == AIState.Resupply || AI.State == AIState.ResupplyEscort;
                
        /// <summary>
        /// Ship is expected to exchange fire with enemy ships directly not through hangar ships and other such things.
        /// </summary>
        public bool IsAWarShip => DesignRoleType == RoleType.Warship;
        public bool IsOrbital  => DesignRoleType == RoleType.Orbital;
        public bool IsInAFleet => Fleet != null;

        /// <summary>
        /// This ship is a carrier which launches fighters/corvettes/frigates
        /// </summary>
        public bool IsPrimaryCarrier   => DesignRole == RoleName.carrier;
        public bool IsSecondaryCarrier => !IsPrimaryCarrier && Carrier.HasFighterBays;

        [StarData] public Array<Rectangle> AreaOfOperation = new();
        
        /// <summary>
        /// Removes ship from any pools and fleets and doesn't put them back into Empire Force Pools
        /// </summary>
        /// <param name="clearOrders">Clear Ship AI orders?</param>
        public void RemoveFromPoolAndFleet(bool clearOrders)
        {
            if (clearOrders)
                AI?.ClearOrders();
            ClearFleet(returnToManagedPools: false, clearOrders: clearOrders);
        }

        /// <summary>
        /// Removes this ship from its assigned Fleet (if any)
        /// </summary>
        /// <param name="returnToManagedPools">if true, return the ship to empire's AI pool for reassignment</param>
        /// <param name="clearOrders">if true, AI orders are cleared upon successful removal</param>
        public void ClearFleet(bool returnToManagedPools, bool clearOrders)
        {
            Fleet?.RemoveShip(this, clearOrders: clearOrders);
        }

        public bool IsConstructor => ShipData.IsConstructor;
        public bool IsConstructing => ShipData.IsConstructor && Construction != null;

        /// <summary>
        /// Where this is true the force pool add will reject these ships.
        /// </summary>
        public bool ShouldNotBeAddedToForcePools()
        {
            return !Active || IsInAFleet || IsHangarShip || IsHomeDefense
                || ShipData.IsCarrierOnly || IsEmpireSupport || IsOrbital
                || DoingRefit || DoingScrap || DoingScuttle || ShipData.IsColonyShip
                || IsFreighter || IsSupplyShuttle || Resupplying;
        }

        /// <summary>
        /// Ship is not directly a combat ship. It is used to support a fleet or fleet goals
        /// </summary>
        public bool IsFleetSupportShip()
        {
            return DesignRoleType == RoleType.WarSupport ||
                   DesignRoleType == RoleType.Troop ||
                       DesignRole == RoleName.carrier;
        }

        // support ships, carriers and bombers hold back from a player's attack they make with warships
        public bool HoldsBackFromAttacks => DesignRoleType == RoleType.WarSupport;

        public bool IsGoodScout() => ShipData.Role != RoleName.supply 
                                     && Fleet == null
                                     && IsScoutForExploring;

        // a scout by role, or for the player a ship of the design its exploration automation builds, unless a carrier or a planet launched it
        bool IsScoutForExploring => !IsHangarShip && !IsHomeDefense
                                    && (DesignRole == RoleName.scout || Loyalty.isPlayer && Name == Loyalty.data.CurrentAutoScout);

        public bool IsIdleScout()
        {
            if (ShipData.Role == RoleName.supply)
                return false; // FB - this is a workaround, since supply shuttle register as scouts design role.

            return Fleet == null
                   && AI.State != AIState.Flee
                   && AI.State != AIState.Scrap
                   && AI.State != AIState.Explore
                   && !AI.HasPriorityOrder
                   && IsScoutForExploring;
        }

        public void SetCombatStance(CombatState stance)
        {
            AI.CombatState = stance;
            ShipStatusChanged = true;
            // the fleet slot keeps the stance for the ship that next takes it
            if (AI.FleetNode is { } slot && slot.Ship == this)
                slot.KeepStance(stance);
        }

        public bool CanTakeFleetMoveOrders()
        {
            return Active
                && ShipEngines.EngineStatus == EngineStatus.Active
                && CanTakeFleetOrders
                && MaxFTLSpeed >= 10_000f; // can it even warp properly?
        }

        public bool CanTakeFleetOrders
        {
            get
            {
                switch (AI.State)
                {
                    case AIState.Resupply:
                    case AIState.Refit:
                    case AIState.Scrap:
                    case AIState.Scuttle:
                        return false;
                    default:
                        if (EMPDisabled)
                            return false;
                        return true;
                }
            }
        }

        public bool CanBeAddedToFleets() => CanBeAddedToFleets(ShipData, Loyalty) && !WorksForSalvage; // nor does a salvage ship at work

        /// <summary>
        /// Stations and platforms, subspace projectors, supply and builder shuttles, mining ships, constructors and drones never join a fleet
        /// </summary>
        public static bool CanBeAddedToFleets(IShipDesign design, Empire owner)
        {
            return !design.IsPlatformOrStation
                   && !design.IsSubspaceProjector
                   && !design.IsSupplyShuttle
                   && design.Name != owner.data.DefaultMiningShip && design.Name != Empire.DefaultMiningShipName
                   && !design.IsConstructor
                   && design.Role != RoleName.drone;
        }

        public bool InsideAreaOfOperation(Vector2 pos)
        {
            if (AreaOfOperation.IsEmpty)
                return true;

            foreach (Rectangle ao in AreaOfOperation)
                if (ao.HitTest(pos))
                    return true;

            return false;
        }

        public bool IsBeingTargeted(out Ship targetingShip)
        {
            targetingShip = null;
            for (int i = 0; i < AI.PotentialTargets.Length; i++)
            {
                Ship potentialShip = AI.PotentialTargets[i];
                if (potentialShip.AI.Target == this)
                {
                    targetingShip = potentialShip;
                    return true;
                }
            }

            return false;
        }

        public void PiratePostChangeLoyalty()
        {
            if (Loyalty.WeArePirates)
            {
                if (IsSubspaceProjector || IsResearchStation || IsMiningStation)
                {
                    // a ship taken back under a protection contract is handed back to its owner, not scuttled
                    if (Loyalty.AI.HasGoal(g => g is { Type: GoalType.PirateProtection } && g.TargetShip == this))
                        return;

                    ScuttleTimer = 20;
                    DisengageExcessTroops(TroopCount); // the troops leave before she blows
                }
                else
                    AI.OrderPirateFleeHome();
            }
        }

        public void UpdateHomePlanet(Planet planet)
        {
            HomePlanet = planet;
        }

        public bool PlayerShipCanTakeFleetOrders(bool forAttack = false)
        {
            if (!Active)
                return false;

            if (Loyalty.isPlayer)
            {
                if (IsSalvagePlatform || WorksForSalvage || (!forAttack && (IsPlatformOrStation || IsSubspaceProjector)))
                    return false;

                if (!CanTakeFleetOrders)
                {
                    ResupplyReason resupplyReason = Supply.Resupply();
                    // Resupply reason is not severe enough for the player ship to ignore fleet commands.
                    return resupplyReason == ResupplyReason.LowOrdnanceNonCombat
                        || resupplyReason == ResupplyReason.NotNeeded;
                }
            }

            return true; // AI ship or a player ship which can take fleet orders
        }
        
        public float EmpTolerance  => SurfaceArea + BonusEMPProtection;
        public float HealthPercent => HealthMax > 0f ? Health / HealthMax : 0f;

        public float EmpRecoveryPerSecond => OnHighAlert && !Loyalty.WeAreRemnants
            ? 60 + BonusEMPProtection * 0.06f
            : 1200 + BonusEMPProtection * 3;

        public void DebugDamage(float percent)
        {
            percent = percent.Clamped(0f, 1f);
            foreach (ShipModule module in ModuleSlotList)
                module.DebugDamage(percent);
        }

        // debug: destroys the ship as a drifting or a salvageable derelict, and does nothing to a ship that cannot become that kind
        public void DebugDieAsDerelict(bool salvageable)
        {
            if (!Active || Dying || !CanBecomeDerelict)
                return;
            if (salvageable && (!StopsWhereSalvageable || Universe.Derelicts.NumSalvageable >= Derelicts.SalvageableCap(Universe)))
                return;
            DebugDerelict = salvageable ? DebugDerelictKind.Salvageable : DebugDerelictKind.Drifting;
            try
            {
                DebugDamage(1f);
            }
            finally
            {
                DebugDerelict = DebugDerelictKind.None;
            }
        }

        public void DebugBlowBiggestExplodingModule()  => DebugBlowExplodingModule(true);
        public void DebugBlowSmallestExplodingModule() => DebugBlowExplodingModule(false);

        void DebugBlowExplodingModule(bool biggest)
        {
            var exploders = ModuleSlotList.Filter(m => m.Explodes && m.Active);
            if (exploders.Length > 0)
            {
                if (biggest)
                    exploders.FindMax(m => m.ExplosionDamage).DebugDamage(1);
                else
                    exploders.FindMin(m => m.ExplosionDamage).DebugDamage(1);
            }
        }

        // debug: every module alive under a random hull part still on dies as if shot, so the part comes off; nothing on a ship with no part but its core or with hull plates off
        public void DebugBlowOffRandomPart()
        {
            if (!Active || Dying || HullPlatesOff || !Grid.GetParts(out int[] area))
                return;
            int[] low = LostPartLow?.Length == area.Length ? LostPartLow : null;
            Span<int> alive = stackalloc int[area.Length];
            for (int i = 0; i < ModuleSlotList.Length; ++i)
            {
                ShipModule m = ModuleSlotList[i];
                if (m.Active)
                    alive[Grid.PartOf(m.Pos)] += m.Area;
            }
            Span<int> on = stackalloc int[area.Length];
            int numOn = 0;
            for (int part = 1; part < area.Length; ++part)
                if (alive[part] > 0 && (low == null || low[part] < 0))
                    on[numOn++] = part;
            if (numOn == 0)
                return;
            int blown = on[Universe.Random.InRange(numOn)];
            SetLastDamagedBy(this); // just hit, as by a shot, so no repair brings a module back before the part is counted
            for (int i = 0; i < ModuleSlotList.Length && Active && !Dying; ++i)
            {
                ShipModule m = ModuleSlotList[i];
                if (m.Active && Grid.PartOf(m.Pos) == blown)
                    m.Die(this, false); // past its armor's resist and its shield
            }
        }

        public void DamageByRecoveredFromCrash(float modifier)
        {
            foreach (ShipModule module in ModuleSlotList)
                module.DamageByRecoveredFromCrash(modifier);

            Carrier.ResetAllHangarTimers();
            KillAllTroops();
        }

        public RoleName DesignRole => ShipData.Role;
        public RoleType DesignRoleType => ShipDesign.ShipRoleToRoleType(DesignRole);

        public Color GetStatusColor()
        {
            Color color = Color.Black;
            if (HealthPercent < 0.75f) color = Color.Yellow;
            if (InternalSlotsHealthPercent < 0.75f) color = Color.Red;
            return color;
        }

        public TacticalIcon TacticalIcon() => ShipData.GetTacticalIcon();

        float GetYBankAmount(FixedSimTime timeStep)
        {
            float yBank = RotationRadsPerSecond * timeStep.FixedTime;
            switch (ShipData.Role)
            {
                default:
                    return yBank;
                case RoleName.drone:
                case RoleName.scout:
                case RoleName.fighter:
                    return yBank * 2f;
            }
        }

        public bool IsPlatformOrStation => ShipData.IsPlatformOrStation;
        public bool IsShipyard => ShipData.IsShipyard;
        public bool IsHabitat => ShipData.IsHabitat;
        public bool IsStation => ShipData.IsStation;

        public void CauseEmpDamage(float empDamage) // FB - also used for recover EMP
        {
            EMPDamage = (EMPDamage + empDamage).Clamped(0, 10000f.LowerBound(EmpTolerance*10));
            EMPDisabled = EMPDamage > EmpTolerance;
        }

        public void CausePowerDamage(float powerDamage) => PowerCurrent = (PowerCurrent - powerDamage).Clamped(0, PowerStoreMax);
        public void AddPower(float powerAcquired)       => PowerCurrent = (PowerCurrent + powerAcquired).Clamped(0, PowerStoreMax);

        public void CauseTroopDamage(float troopDamageChance)
        {
            if (HasOurTroops)
            {
                if (Loyalty.Random.RollDice(troopDamageChance) && GetOurFirstTroop(out Troop first))
                {
                    float damage = 1;
                    first.DamageTroop(this, ref damage);
                }
            }
            else if (CurrentMechanicalBoardingDefense > 0f)
            {
                if (Loyalty.Random.RollDice(troopDamageChance*0.1f))
                    CurrentMechanicalBoardingDefense -= 1f;
            }
        }

        /// <summary>
        /// Not scaled by the beam time step modifier, unlike the per-tick beam effects.
        /// </summary>
        public void CauseRepulsionDamage(Beam beam)
        {
            if (IsTethered || EnginesKnockedOut)
                return;
            if (beam.Owner == null || beam.Weapon == null)
                return;
            Vector2 repulsion = (Position - beam.Owner.Position) * beam.Weapon.RepulsionDamage;
            ApplyForce(repulsion);
        }

        public void CauseTractorDamage(float tractorDamage, bool hittingShields)
        {
            if (IsTethered)
                return;

            BeingTractored = true;
            ShipStatusChanged = true;
            TractorDamage += hittingShields ? tractorDamage/5 : tractorDamage;
            if (TractorDamage > Mass)
            {
                AllStop();
                HyperspaceReturn();
                EnginesKnockedOut = true;
            }
        }

        public bool IsImmuneToStarRadiation => IsGuardian || IsTethered || IsConstructor || IsSupplyShuttle;

        public void CauseRadiationDamage(float damage, GameObject source)
        {
            if (IsInWarp)
                damage *= 0.5f; // some protection while in warp

            var damagedShields = new HashSet<ShipModule>();

            for (int i = 0; i < ModuleSlotList.Length; ++i)
            {
                ShipModule module = ModuleSlotList[i];
                if (!module.IsExternal) // only apply radiation to outer modules
                    continue;

                if (IsCoveredByShield(module, out ShipModule shield))
                {
                    // only damage shields once, depending on their radius and their energy resistance
                    if (!damagedShields.Contains(shield))
                    {
                        float damageAbsorb = 1 - shield.ShieldEnergyResist;
                        shield.Damage(source, damage * damageAbsorb * shield.ShieldHitRadius);
                        damagedShields.Add(shield);
                    }
                }
                else
                {
                    // again, damage also depends on module radius and their energy resistance
                    float damageAbsorb = 1 - module.EnergyResist;
                    module.Damage(source, damage * damageAbsorb * module.Radius);
                    if (InFrustum && Universe.IsShipViewOrCloser)
                    {
                        // visualize radiation hits on external modules
                        Vector3 center = module.Center3D;
                        for (int j = 0; j < 50; j++)
                            Universe.Screen.Particles.Sparks.AddParticle(center);
                    }
                }
            }
        }
        public bool IsOrbiting(Planet p) => AI.IsOrbiting(p);

        // the system where the player ordered an attack on this colony ship settling a system of the player's
        [StarData] public SolarSystem PlayerOrderedAttackIn;

        public bool IsColonyShipSettlingSystemOf(Empire empire, Relationship empireToUs)
            => IsColonyShipSettling(System, empire, empireToUs);

        bool IsColonyShipSettling(SolarSystem system, Empire empire, Relationship empireToUs)
        {
            return ShipData.IsColonyShip && system != null
                && !empireToUs.Treaty_NAPact && !empireToUs.Treaty_Peace && !empireToUs.Treaty_Alliance
                && system.HasPlanetsOwnedBy(empire) && !system.HasPlanetsOwnedBy(Loyalty);
        }

        public override bool IsAttackable(Empire attacker, Relationship attackerToUs)
        {
            if (IsResearchStation && !attacker.WeAreRemnants && !attackerToUs.AtWar || IsLaunchingOrLanding)
                return false; 

            if (attackerToUs.CanAttack == false && !attackerToUs.Treaty_Alliance)
            {
                SolarSystem system = System;
                if (system != null && system.HasPlanetsOwnedBy(Loyalty))
                    return false;

                if (attacker.isPlayer && PlayerOrderedAttackIn != null && PlayerOrderedAttackIn == system
                    && IsColonyShipSettling(system, attacker, attackerToUs))
                    return true;

                if (attackerToUs.AttackForBorderViolation(attacker.data.DiplomaticPersonality, Loyalty, attacker, IsFreighter)
                 && IsInBordersOf(attacker))
                {
                    return true;
                }

                if (system != null)
                {
                    if (attackerToUs.WarnedSystemsList.Contains(system) && !IsFreighter
                        && !attackerToUs.Treaty_NAPact && !attackerToUs.Treaty_Peace)
                        return true;

                    if (DesignRole == RoleName.troop && !attackerToUs.Treaty_NAPact && !attackerToUs.Treaty_Peace
                        && attacker.GetOwnedSystems().ContainsRef(system))
                        return true;
                }

                if (attackerToUs.AttackForTransgressions(attacker.data.DiplomaticPersonality))
                    return true;

                // a ship targeting one of ours, under a non-aggression pact or peace only once its empire has hit that ship
                if (AI.Target is { } victim && victim.Loyalty == attacker
                    && (!attackerToUs.Treaty_NAPact && !attackerToUs.Treaty_Peace || victim.LastDamagedBy?.GetLoyalty() == Loyalty))
                    return true;
            }

            if (attackerToUs.Treaty_Trade && IsFreighter && AI.State == AIState.SystemTrader)
                return false;

            return attackerToUs.CanAttack;
        }

        // Level 5 crews can use advanced targeting which even predicts acceleration
        public bool CanUseAdvancedTargeting => Level >= 5;

        public override Vector2 JammingError()
        {
            if (CombatDisabled)
                return Vector2.Zero;

            Vector2 error = default;
            if (ECMValue > 0)
                error += Loyalty.Random.Vector2D(ECMValue * 80f);

            return error;
        }

        public override float DodgeMultiplier()
        {
            return 1 + Loyalty.data.Traits.DodgeMod;
        }

        public bool IsHangarShip   => Mothership != null;
        public bool IsHomeDefense  => HomePlanet != null;
        public bool CanBeRefitted  => CanBeScrapped && !Dismantling; // one coming apart also pays no upkeep
        public bool CanBeScrapped  => !IsHangarShip && !IsHomeDefense && LandShip is not { Trades: false } && !IsSalvagePlatform && !WorksForSalvage && !DeliversRefund;
        public bool DeliversRefund => IsSupplyShuttle && AI != null && AI.OrderQueue.TryPeekFirst(out ShipAI.ShipGoal order) && order.Plan == ShipAI.Plan.DeliverRefund; // a builder carrying a refund takes no orders
        public bool CombatDisabled => EMPDisabled || Dying || !Active || !HasCommand;
        public bool CanExplore     => ShipDesign.IsMilitaryOrScoutShipRole(ShipData.Role) && !IsHangarShip && AI.State != AIState.Colonize && ShipData.ShipCategory != ShipCategory.Civilian;

        public bool SupplyShipCanSupply => Carrier.HasSupplyBays && !Dismantling
            && OrdnanceStatusWithIncoming(OrdAddedPerSecond * 60) > Status.Critical
            && OrdnanceStatus != Status.NotApplicable;

        public Status OrdnanceStatus => OrdnanceStatusWithIncoming(0);

        public Status OrdnanceStatusWithIncoming(float incomingAmount)
        {
            if (IsInWarp
                || AI.State == AIState.Scrap
                || AI.State == AIState.Resupply
                || AI.State == AIState.Refit 
                || !CanBeRefitted
                || IsSupplyShuttle
                || ShipData.HullRole < RoleName.fighter && ShipData.HullRole != RoleName.station
                || OrdinanceMax < 1
                || IsTethered && ShipData.HullRole == RoleName.platform)
            {
                return Status.NotApplicable;
            }

            float amount = Ordinance;
            if (incomingAmount > 0)
                amount = (amount + incomingAmount).Clamped(0, OrdinanceMax);
            return ToShipStatus(amount, OrdinanceMax);
        }
        public int BombsGoodFor60Secs
        {
            get
            {
                int bombBays = BombBays.Count;
                switch (Bomb60SecStatus())
                {
                    case Status.Critical:      return bombBays / 10;
                    case Status.Poor:          return bombBays / 5;
                    case Status.Average:
                    case Status.Good:          return bombBays / 2;
                    case Status.Excellent:
                    case Status.Maximum:       return bombBays;
                    case Status.NotApplicable: return 0;
                }
                return 0;
            }

        }

        public Status Bomb60SecStatus()
        {
            if (BombBays.Count <= 0) return Status.NotApplicable;
            if (OrdnanceStatus < Status.Poor) return Status.Critical;
            // we need a standard formula for calculating the below.
            // one is the alpha strike. the other is the continued firing. The below only gets the sustained.
            // so the effect is that it might not have enough ordnance to fire the alpha strike. But it will do.
            float bombSeconds = Ordinance / BombBays.Sum(b =>
            {
                var bomb = b.InstalledWeapon;
                return bomb.OrdinanceRequiredToFire / bomb.FireDelay;
            });
            bombSeconds = bombSeconds.Clamped(0, 60); //can we bomb for a full minute?
            return ToShipStatus(bombSeconds, 60);
        }

        public bool DoingExplore
        {
            get => AI.State == AIState.Explore;
            set => AI.OrderExplore();
        }

        public bool DoingResupply
        {
            get => AI.State == AIState.Resupply;
            set => Supply.ResupplyFromButton();
        }

        public bool DoingScrap
        {
            get => AI.State == AIState.Scrap || Dismantling;
            set => ScrapFromButton();
        }

        public bool DoingRefit
        {
            get => AI.State == AIState.Refit;
            set
            {
                if (!Dismantling)
                    Universe.Screen.ScreenManager.AddScreen(new RefitToWindow(Universe.Screen, this));
            }
        }

        public bool DoingScuttle => AI.State == AIState.Scuttle;

        public bool IsInhibitedByUnfriendlyGravityWell
        {
            get
            {
                // friendly projectors disable gravity wells
                if (Loyalty.WeAreRemnants)
                    return false;

                Planet planet = System?.IdentifyGravityWell(this);
                return planet != null;
            }
        }

        // Calculates estimated trip time by turns
        public float GetAstrogateTimeTo(Planet destination)
        {
            float distance    = Position.Distance(destination.Position);
            float distanceSTL = destination.GravityWellForEmpire(Loyalty);
            Planet planet     = System?.IdentifyGravityWell(this); // Get the gravity well owner if the ship is in one

            if (planet != null && !IsInFriendlyProjectorRange)
                distanceSTL += planet.GravityWellRadius;

            return GetAstrogateTime(distance, distanceSTL, destination.Position);
        }

        public float GetAstrogateTimeBetween(Planet origin, Ship targetStation)
        {
            float distance = origin.Position.Distance(targetStation.Position);
            float distanceSTL = origin.GravityWellForEmpire(Loyalty);
            if (targetStation.IsTethered)
                distanceSTL += targetStation.GetTether().GravityWellForEmpire(Loyalty);

            return GetAstrogateTime(distance, distanceSTL, targetStation.Position);
        }

        public float GetAstrogateTimeBetween(Planet origin, Planet destination)
        {
            float distance    = origin.Position.Distance(destination.Position);
            float distanceSTL = destination.GravityWellForEmpire(Loyalty) + origin.GravityWellForEmpire(Loyalty);

            return GetAstrogateTime(distance, distanceSTL, destination.Position);
        }

        private float GetAstrogateTime(float distance, float distanceSTL, Vector2 targetPos)
        {
            float angleDiff = Position.AngleToTarget(targetPos) - RotationDegrees;
            if (angleDiff > 180)
                angleDiff = 360 - Position.AngleToTarget(targetPos) + RotationDegrees;

            float rotationTime = angleDiff / RotationRadsPerSecond.ToDegrees().LowerBound(1);
            float distanceFTL  = Math.Max(distance - distanceSTL, 0);
            float travelSTL    = distanceSTL / MaxSTLSpeed.LowerBound(1);
            float travelFTL    = distanceFTL / MaxFTLSpeed.LowerBound(1);

            return (travelFTL + travelSTL + rotationTime + Stats.FTLSpoolTime) / Universe.P.TurnTimer;
        }

        public void TetherToPlanet(Planet p)
        {
            TetheredTo = p;
            TetherOffset = Position - p.Position;
            p.OrbitalStations.Add(this);
            if (IsShipyard || IsHabitat)
                p.UpdateShipyards();
        }

        public Planet GetTether()
        {
            return TetheredTo;
        }

        public Ship Clone()
        {
            return (Ship)MemberwiseClone();
        }

        public float GetCost(Empire empire = null)
        {
            return Stats.GetCost(empire ?? Loyalty);
        }

        public float GetScrapCost()
        {
            return GetCost(Loyalty) / 2f;
        }

        public ShipHull BaseHull => ShipData.BaseHull;

        public void Explore()
        {
            AI.ChangeAIState(AIState.Explore);
            AI.SetPriorityOrder(true);
        }

        public bool InRadius(Vector2 worldPos, float radius)
            => Position.InRadius(worldPos, Radius + radius);

        public bool CheckRangeToTarget(Weapon w, GameObject target)
        {
            if (target == null || !target.Active || target.Health <= 0)
                return false;

            if (engineState == MoveState.Warp)
                return false;

            var targetModule = target as ShipModule;
            Ship targetShip = target as Ship ?? targetModule?.GetParent();
            if (targetShip != null)
            {
                if (targetShip.Dying || !targetShip.Active ||
                    targetShip.Externals.NumModules <= 0)
                    return false;
            }

            float attackRunRange = 50f;
            if (!w.IsBeam && DesiredCombatRange < 2000)
            {
                attackRunRange = STLSpeedLimit;
                if (attackRunRange < 50f)
                    attackRunRange = 50f;
            }

            float range = attackRunRange + w.ActualRange;
            return target.Position.InRadius(w.Module.Position, range);
        }

        // Added by McShooterz
        public bool IsTargetInFireArcRange(Weapon w, GameObject target)
        {
            if (!CheckRangeToTarget(w, target))
                return false;

            if (target is Ship targetShip)
            {
                if (w.TractorDamage > 0 && targetShip.IsTethered)
                    return false;

                if (w.RepulsionDamage > 0 && (targetShip.IsTethered  || targetShip.EnginesKnockedOut))
                    return false;

                if (!AI.IsTargetValid(targetShip))
                    return false;
            }

            ShipModule m = w.Module;
            return RadMath.IsTargetInsideArc(m.Position, target.Position,
                                             Rotation + m.TurretAngleRads, m.FieldOfFire);
        }

        // This is used by Beam weapons and by Testing
        public bool IsInsideFiringArc(Weapon w, Vector2 pickedPos)
        {
            ShipModule m = w.Module;
            return RadMath.IsTargetInsideArc(m.Position, pickedPos,
                                             Rotation + m.TurretAngleRads, m.FieldOfFire);
        }

        public SceneObject GetSO()
        {
            return ShipSO;
        }

        public bool HasSO => ShipSO != null;

        public void ReturnHome()
        {
            AI.OrderReturnHome();
        }

        public float GetMaintCost() => GetMaintCost(Loyalty);

        public float GetMaintCost(Empire empire)
        {
            return ShipMaintenance.GetMaintenanceCost(this, empire, TroopCount);
        }

        public void DoEscort(Ship escortTarget)
        {
            AI.ClearOrders(AIState.Escort);
            AI.EscortTarget = escortTarget;
        }

        public void OrderToOrbit(Planet orbit, bool clearOrders, MoveOrder order = MoveOrder.Regular)
        {
            AI.OrderToOrbit(orbit, clearOrders, order);
        }

        public void DoExplore()
        {
            AI.OrderExplore();
        }

        public void OrderColonization(Planet p, Goal g)
        {
            AI.OrderColonization(p, g);
        }

        // This is used during Saving for ShipSaveData
        public ModuleSaveData[] GetModuleSaveData()
        {
            // probably inactive ship, but we have to serialize these
            // in order to support refit goals
            if (ModuleSlotList.Length == 0)
                return null;

            var slots = new ModuleSaveData[ModuleSlotList.Length];
            for (int i = 0; i < ModuleSlotList.Length; ++i)
            {
                slots[i] = new ModuleSaveData(ModuleSlotList[i]);
            }
            return slots;
        }

        // if enemy ships get within guard mode range, ships will enter combat
        public const float GuardModeRange = 5000;
        public const float HoldPositionRange = 1000; // enter combat at this range
        public const float UnarmedRange = 10000; // also used as evade range

        public float WeaponsMaxRange { get; private set; }
        public float WeaponsMinRange { get; private set; }
        public float WeaponsAvgRange { get; private set; }
        public float DesiredCombatRange { get; private set; }
        public float InterceptSpeed { get; private set; }

        // @return Filtered list of purely offensive weapons
        public Weapon[] OffensiveWeapons => Weapons.Filter(w => w.DamageAmount > 0.1f && !w.TruePD);

        // whether one of its weapons, point defense included, is still in working order
        public bool HasWorkingWeapon
        {
            get
            {
                for (int i = 0; i < Weapons.Count; ++i)
                    if (Weapons[i].Module?.Active == true)
                        return true;
                return false;
            }
        }

        /// <summary>
        /// Get Active weapons, preferring Offensive weapons at first.
        /// If there's no Offensive weapons, it returns all Active weapons.
        /// </summary>
        public Array<Weapon> ActiveWeapons
        {
            get
            {
                var weapons = new Array<Weapon>();
                // prefer offensive weapons:
                for (int i = 0; i < Weapons.Count; ++i) // using raw loops for perf
                {
                    Weapon w = Weapons[i];
                    if (w.Module?.Active == true && w.DamageAmount > 0.1f && !w.TruePD && Ordinance >= w.OrdnancePerShot)
                    {
                        weapons.Add(w);
                    }
                }

                // maybe we are equipped with Phalanx PD's only?
                // just us any active weapon then
                if (weapons.Count == 0)
                {
                    for (int i = 0; i < Weapons.Count; ++i) // using raw loops for perf
                    {
                        Weapon w = Weapons[i];
                        if (w.Module?.Active == true)
                            weapons.Add(w);
                    }
                }
                return weapons;
            }
        }

        // refreshes each weapon's ActualRange from its owner's range bonuses
        public void UpdateWeaponsActualRange()
        {
            for (int i = 0; i < Weapons.Count; ++i)
                Weapons[i].UpdateActualRange();
        }

        /// <summary>
        /// Gets the weapons ranges.
        /// </summary>
        /// <param name="weapons">The weapons.</param>
        /// <returns></returns>
        float[] GetWeaponsRanges(Array<Weapon> weapons)
        {
            var ranges = new float[weapons.Count];

            for (int i = 0; i < weapons.Count; ++i) // using raw loops for perf
                ranges[i] = weapons[i].ActualRange;

            return ranges;
        }


        /**
         * Updates the [min, max, avg, desired] weapon ranges based on "real" damage dealing
         * weapons installed, Not utility/repair/truePD
         */

        /// <summary>
        ///   <para>
        /// Updates the weapon ranges.
        /// Updates the [min, max, avg, desired] weapon ranges based on "real" damage dealing
        /// weapons installed, Not utility/repair/truePD.</para>
        ///   <para>Carriers will the use the carrier hangar range for max range.
        /// for min range carriers will use the max range of normal weapons.
        /// </para>
        /// </summary>
        void UpdateWeaponRanges()
        {
            Array<Weapon> weapons = ActiveWeapons;
            float[] ranges = GetWeaponsRanges(weapons);

            // Carriers will use the carrier range for max range.
            // for min range carriers will use the max range of normal weapons.
            if (Carrier.IsPrimaryCarrierRoleForLaunchRange)
            {
                WeaponsMinRange = Math.Max(ranges.Min(), Carrier.HangarRange);
                WeaponsMaxRange = Math.Max(Carrier.HangarRange, ranges.Max());
                float sumRanges = ranges.Sum() + Carrier.HangarRange;
                WeaponsAvgRange = (int)Math.Min(sumRanges / (ranges.Length + 1), ranges.Max());
            }
            else
            {
                WeaponsMinRange = ranges.Min();
                WeaponsMaxRange = ranges.Max();
                WeaponsAvgRange = (int)ranges.Avg();
            }

            DesiredCombatRange = CalcDesiredDesiredCombatRange(ranges, AI?.CombatState ?? CombatState.AttackRuns);
            InterceptSpeed     = CalcInterceptSpeed(weapons);
        }

        // This is used for previewing range during CombatState change
        // Not performance critical.
        float GetDesiredCombatRangeForState(CombatState state)
        {
            float[] ranges = GetWeaponsRanges(ActiveWeapons);
            return CalcDesiredDesiredCombatRange(ranges, state);
        }

        // NOTE: Make sure to validate TestShipRanges.ShipRanges and TestShipRanges.ShipRangesWithModifiers
        float CalcDesiredDesiredCombatRange(float[] ranges, CombatState state)
        {
            if (ranges.Length == 0)
                return UnarmedRange;

            // for game balancing, so ships won't kite way too far
            // and still have chance to hit while moving
            switch (state)
            {
                case CombatState.GuardMode:    return WeaponsMaxRange * 0.9f;
                case CombatState.Evade:        return UnarmedRange;
                case CombatState.HoldPosition: return WeaponsMaxRange;
                case CombatState.ShortRange:   return WeaponsMinRange * 0.9f;
                case CombatState.Artillery:    return WeaponsMaxRange * 0.9f;
                case CombatState.AssaultShip:
                case CombatState.AttackRuns:
                default:                       return WeaponsAvgRange * 0.9f;
            }
        }

        // This calculates our Ship's interception speed
        //   If we have weapons, then let the weapons do the talking
        //   If no weapons, give max ship speed instead
        float CalcInterceptSpeed(Array<Weapon> weapons)
        {
            // if no offensive weapons, default to ship speed
            if (weapons.Count == 0)
                return MaxSTLSpeed;

            // @note beam weapon speeds need special treatment, since they are currently instantaneous
            float[] speeds = weapons.Select(w => w.IsBeam ? w.ActualRange * 1.5f : w.ProjectileSpeed);
            return speeds.Avg();
        }

        public void SetActiveInternalSlotCount(int activeInternalSlots)
        {
            ActiveInternalModuleSlots = activeInternalSlots;
            // a design with no module on an I or IO slot has no internal slots to lose
            InternalSlotsHealthPercent = NumInternalSlots > 0 ? (float)activeInternalSlots / NumInternalSlots : 1f;
        }

        // TODO: This needs a performance refactor
        public void UpdateShipStatus(FixedSimTime timeStep)
        {
            if (timeStep.FixedTime > 0f && VelocityMax <= 0f
                && !ShipData.IsShipyard && ShipData.Role <= RoleName.station)
            {
                // rotate Platform and SSP by the step's time, in radians a second:
                // the randomized rotation part is based on Id, because
                // calling RandomMath.Float is super expensive here
                float addedRotation = (0.18f + (Id % 10) * 0.006f) * timeStep.FixedTime;
                Rotation += addedRotation;
            }

            if (timeStep.FixedTime > 0 && (EMPDamage > 0 || EMPDisabled))
                CauseEmpDamage(-EmpRecoveryPerSecond * timeStep.FixedTime);

            if (timeStep.FixedTime > 0f && HostileTroops.Count > 0)
                UpdateBoardingFight(timeStep.FixedTime);

            Rotation = Rotation.AsNormalizedRadians();

            if (!EMPDisabled && HasCommand)
            {
                for (int i = 0; i < Weapons.Count; i++)
                    Weapons[i].Update(timeStep);

                for (int i = 0; i < BombBays.Count; i++)
                    BombBays[i].InstalledWeapon.Update(timeStep);
            }

            AI.CombatAI.SetCombatTactics(AI.CombatState);

            // NOTE: need to constantly update HighAlertTimer, using the 1 second update block doesn't work well
            if (HighAlertTimer > 0f)
                HighAlertTimer -= timeStep.FixedTime;

            UpdateStatusOncePerSecond(timeStep);
            UpdatePower(timeStep);
            ShieldPercent = ShieldMax > 0f ? (100f * ShieldPower) / ShieldMax : 0;
            ShipEngines.Update(this);
        }

        void UpdatePower(FixedSimTime timeStep)
        {
            // read before the refill below hides it: beams, shots or draw emptied the store, or left too little for a shot
            bool emptied = PowerCurrent <= 0f;
            bool tooLowToShoot = PowerCurrent < CheapestEnergyShot.UpperBound(PowerStoreMax);
            PowerCurrent -= PowerDraw * timeStep.FixedTime;
            if (PowerCurrent < PowerStoreMax)
                PowerCurrent += PowerFlowMax * timeStep.FixedTime;

            if (PowerCurrent <= 0.0f)
            {
                PowerCurrent = 0.0f;
                HyperspaceReturn();
            }

            PowerCurrent = Math.Min(PowerCurrent, PowerStoreMax);
            // without a working reactor a ship is out of power whatever is stored; a ship that stores nothing never runs empty
            OutOfPower = !ReactorsWork || emptied && PowerStoreMax > 0f;
            if (InFrustum)
                UpdateLights(timeStep, hasPower: !OutOfPower && !tooLowToShoot);
        }

        void UpdateCheapestEnergyShot()
        {
            float cheapest = float.MaxValue;
            for (int i = 0; i < Weapons.Count; ++i)
            {
                Weapon w = Weapons[i];
                float cost = w.PowerPerShot;
                if (cost > 0f && cost < cheapest && w.Module is { Active: true, Powered: true })
                    cheapest = cost;
            }
            CheapestEnergyShot = cheapest < float.MaxValue ? cheapest : 0f;
        }

        void UpdateStatusOncePerSecond(FixedSimTime timeStep)
        {
            UpdateTimer -= timeStep.FixedTime;
            if (UpdateTimer <= 0f)
            {
                UpdateTimer += 1f;
                Loyalty.data.Traits.ApplyTraitToShip(this);
                AI.ResetStateFlee();
                UpdateTractor();
                UpdateModulesAndStatus(FixedSimTime.One);
                ExploreCurrentSystem(timeStep);
                ScrambleFightersIfInCombat();
                RecallHangarShipIfTooFarFromCarrier();
                UpdateSystem();
                UpdateRebaseTarget();
                AI.UpdateFightBackOnFleetMove();
                SecondsAlive += 1;
                if (Loyalty.WeAreRemnants)
                    RemnantGuardianBombard();

                if (Carrier.HasHangars)
                    Carrier.HandleHangarShipsByPlayerLaunchButton();
            }
        }

        void RemnantGuardianBombard()
        {
            if (Fleet == null && HasBombs && AI.State is AIState.Orbit && System != null && Loyalty.Random.RollDice(2))
            {
                Planet planet = System.PlanetList.Find(p => p.Owner != null && p.Owner != Loyalty);
                if (planet != null)
                    AI.OrderBombardPlanet(planet, true);
            }
        }

        void UpdateRebaseTarget()
        {
            AI.UpdateRebase();
        }

        void UpdateSystem()
        {
            if (System?.Position.OutsideRadius(Position, System.Radius) == true)
                SetSystem(null);
            if (PlayerOrderedAttackIn != null && PlayerOrderedAttackIn != System)
                PlayerOrderedAttackIn = null;
        }   

        void RecallHangarShipIfTooFarFromCarrier()
        {
            if (IsHangarShip && !InCombat && !IsMiningShip && !IsConstructor && Position.OutsideRadius(Mothership.Position, Mothership.SensorRange))
            {
                if (!BaseCanWarp && !IsLanding && Position.OutsideRadius(Mothership.Position, LeftBehindDistance))
                    Universe.Screen.RunOnSimThread(LeaveCarrier);
                else
                    AI.BackToCarrier();
            }
        }

        const float LeftBehindDistance = 100_000f;

        // a carrier this far away frees the bay of a ship that cannot warp after it: a troop ship or assault shuttle lands its troops on a safe colony of ours in its system with room, a ship with no troops is scrapped with no refund where a ship that cannot warp is scrapped, and any other is scuttled
        void LeaveCarrier()
        {
            if (!Active || Mothership == null)
                return;

            Mothership.OnLaunchedShipDie(this);
            Mothership = null;
            // only a troop ship or an assault shuttle lands its troops on a colony
            Planet colony = !HasOurTroops ? Loyalty.SublightScrapPlanet(this)
                          : !IsDefaultTroopTransport ? null
                          : System?.PlanetList.FindClosestTo(this, p => p.Owner == Loyalty && p.Safe && p.RoomForSquadsWithRebaseOnTheWay(Loyalty) > 0);
            if (colony == null)
                AI.OrderScuttleShip();
            else if (HasOurTroops)
                AI.OrderRebase(colony, clearOrders: true);
            else
                Loyalty.AI.AddScrapShipGoal(this, immediateScuttle: false, refund: false);
        }

        void UpdateTractor()
        {
            if (TractorDamage > 0 && !BeingTractored)
            {
                TractorDamage = 0;
                ShipStatusChanged = true;
            }

            BeingTractored = false;
        }
        void ScrambleFightersIfInCombat()
        {
            if (Ordinance > 0 && Carrier.HasFighterBays && AI.Target != null && InCombat && !IsSpoolingOrInWarp)
            {
                float distanceToTarget = AI.Target.Position.Distance(Position);
                if (Carrier.IsInHangarLaunchRange(distanceToTarget))
                    Carrier.ScrambleFighters();
            }
        }

        public void UpdateSensors(FixedSimTime timeStep)
        {
            UpdateInfluenceStatus();

            // update our knowledge of the surrounding universe
            KnownByEmpires.Update(timeStep, Loyalty);
            if (Loyalty.isPlayer && IsSubspaceProjector)
                PlayerProjectorHasSeenEmpires.Update(timeStep, Loyalty);

            // scan universe and make decisions for combat
            AI.ScanForTargets(timeStep);
        }

        public void UpdateModulePositions(FixedSimTime timeStep, bool forceUpdate = false)
        {
            bool visible = IsVisibleToPlayer;
            if (Active && (AI.BadGuysNear || AI.BadPlanetsNear || visible || forceUpdate))
            {
                var a = new ShipModule.UpdateEveryFrameArgs
                {
                    TimeStep = timeStep,
                    ParentX = Position.X,
                    ParentY = Position.Y,
                    ParentRotation = Rotation,
                    ParentScale = PlanetCrash?.Scale ?? 1f,
                    Cos = RadMath.Cos(Rotation),
                    Sin = RadMath.Sin(Rotation),
                    BankSin = RadMath.Sin(YRotation),
                    BankCos = RadMath.Cos(YRotation)
                };

                if (Active)
                {
                    bool enableVisualizeDamage = PlanetCrash == null;
                    bool visibleForVisuals = visible && Universe.IsPlanetViewOrCloser && !IsInWarp;
                    bool partsLost = PartShown != null;
                    for (int i = 0; i < ModuleSlotList.Length; ++i)
                    {
                        ShipModule m = ModuleSlotList[i];
                        m.UpdateEveryFrame(a);
                        if (enableVisualizeDamage && m.CanVisualizeDamage)
                            m.UpdateDamageVisualization(timeStep, a.ParentScale, visibleForVisuals && !(partsLost && UnderLostPart(m)));
                    }

                    // Mining visuals are per-ship, not per-module — UpdateMiningVisuals
                    // iterates every bay internally, so calling it inside the module loop
                    // made it O(modules × bays).
                    if (visibleForVisuals && IsMiningStation)
                        Carrier.MiningBays.UpdateMiningVisuals(timeStep);
                }
                else
                {
                    for (int i = 0; i < ModuleSlotList.Length; ++i)
                    {
                        ModuleSlotList[i].UpdateEveryFrame(a);
                    }
                }
            }
        }

        void UpdateModulesAndStatus(FixedSimTime timeSinceLastUpdate)
        {
            for (int i = 0; i < ModuleSlotList.Length; ++i)
                ModuleSlotList[i].Update(timeSinceLastUpdate);

            if (ShouldRecalculatePower) // must be before ShipStatusChange
                RecalculatePower();
            
            if (OrdAddedPerSecond > 0f && !Dismantling)
                ChangeOrdnance(OrdAddedPerSecond); // Add ordnance

            if (OrdnanceChanged)
            {
                OrdnanceChanged = false;
                ShipStatusChanged = true;
            }

            if (GetDesignStrength() != BaseStrength) // the empire's bonuses or the ships it can build changed
                ShipStatusChanged = true;

            if (ShipStatusChanged)
                ShipStatusChange();

            PowerDraw = engineState == MoveState.Warp ? NetPower.NetWarpPowerDraw : NetPower.NetSubLightPowerDraw;

            if (InCombat
                || ShieldPower < ShieldMax
                || engineState == MoveState.Warp
                || Dismantling)
            {
                ShieldPower = 0.0f;
                foreach (ShipModule shield in GetShields())
                {
                    ShieldPower = (ShieldPower + shield.ShieldPower).Clamped(0, ShieldMax);
                }
            }

            // Update max health if needed
            int latestRevision = EmpireHullBonuses.GetBonusRevisionId(Loyalty);
            if (MaxHealthRevision != latestRevision)
            {
                MaxHealthRevision = latestRevision;
                HealthMax = RecalculateMaxHealth();
            }

            // return home if it is a defense ship
            if (!InCombat && IsHomeDefense && !IsLaunching && !HomePlanet.SpaceCombatNearPlanet && AI.State != AIState.ReturnHome)
                ReturnHome();

            // Ship Repair, none while it comes apart
            if (HealthPercent < 1 && !Dismantling)
                Repair(timeSinceLastUpdate);

            if (CurrentMechanicalBoardingDefense < BoardingDefenseMax)
                RepairMechanicalBoardingDefense();

            if (!Dismantling)
                UpdateResupply();
            UpdateTroops(timeSinceLastUpdate);

            if (TimeSinceLastDamage > 10f)
                LastDamagedBy = null; // we need to clear this to avoid memory leaks

            if (!AI.BadGuysNear)
                Universe.Shields?.RemoveShieldLights(this);
        }

        public void UpdateResupply()
        {
            if (Health < 1f)
                return;
            
            Carrier.SupplyShuttles.ProcessSupplyShuttles(AI.GetSensorRadius());
            ResupplyReason resupplyReason = Supply.Resupply();
            if (resupplyReason != ResupplyReason.NotNeeded)
            {
                if (Mothership?.Active == true)
                {
                    AI.OrderReturnToHangar(); // dealing with hangar ships needing resupply
                    return;
                }

                if (DesignRole == RoleName.drone)
                { 
                    AI.OrderScuttleShip(); // drones just scuttle if they have no mothership to resupply
                    return;
                }
            }

            AI.ProcessResupply(resupplyReason);
        }

        public bool IsSuitableForPlanetaryRearm()
        {
            if (InCombat
                || !Active
                || OrdnancePercent >= 1
                || IsHangarShip
                || IsPlatformOrStation && TetheredTo?.Owner == Loyalty
                || AI.OrbitTarget?.Owner == Loyalty
                || AI.OrbitTarget?.Owner?.IsAlliedWith(Loyalty) == true
                || AI.State is AIState.Resupply or AIState.Scrap or AIState.Refit 
                || IsHomeDefense 
                || IsSupplyShuttle)
            {
                return false;
            }

            return true;
        }

        public bool IsTroopShipAndRebasingOrAssaulting(Planet p)
        {
            return (DesignRole == RoleName.troop || DesignRole == RoleName.troopShip)
                   && AI.OrderQueue.Any(g => (g.Plan == ShipAI.Plan.Rebase || g.Plan == ShipAI.Plan.LandTroop) && g.TargetPlanet == p);
        }

        public bool IsSupplyShuttle => ShipData.IsSupplyShuttle;

        public int RefitCost(Ship newShip)
        {
            return RefitCost(newShip.ShipData);
        }

        public int RefitCost(IShipDesign newShip)
        {
            if (Loyalty.IsFaction)
                return 0;

            float oldShipCost = GetCost(Loyalty);

            // FB: Refit works normally only for ship of the same hull. But freighters can be replaced to other hulls by the auto trade.
            // So replacement cost is higher, the old ship cost is halved, just like scrapping it.
            if (ShipData.Hull != newShip.Hull)
                oldShipCost /= 2;

            float newShipCost = newShip.GetCost(Loyalty);
            int cost          = Math.Max((int)(newShipCost - oldShipCost), 0);
            return cost + (int)(newShipCost * 0.1f); // 10% of new ship cost as refit overhead (already paced via GetCost)
        }

        public bool IsTethered => TetheredTo != null;

        private float CurrentStrength = -1.0f;

        /// <summary>
        /// Gets the current strength of the ship, which is dynamic (active modules)
        /// </summary>
        /// <returns></returns>
        public float GetStrength()
        {
            return CurrentStrength;
        }

        //Added by McShooterz: Refactored by CG
        public void AddKill(Ship killed)
        {
            ++Kills;
            if (Loyalty == null)
                return;

            float exp   = killed.ExperienceShipIsWorth();
            exp        += exp * Loyalty.data.ExperienceMod;
            Experience += exp;
            ConvertExperienceToLevel();

            if (killed.Loyalty?.WeArePirates ?? false)
                killed.Loyalty.Pirates.KillBaseReward(Loyalty, killed);
        }

        public float ExperienceShipIsWorth()
        {
            ShipRole.Race killedExpSettings = ShipRole.GetExpSettings(this);
            float exp = killedExpSettings.ExpPerLevel * (1 + Level);
            return exp;
        }

        private void ConvertExperienceToLevel()
        {
            ShipRole.Race ownerExpSettings = ShipRole.GetExpSettings(this);
            while (true)
            {
                if (Experience <= 0) return;
                float experienceThreshold = ownerExpSettings.ExpPerLevel * (1 + Level);
                if (experienceThreshold <= 0) return;
                if (Experience < experienceThreshold) return;
                AddToShipLevel(1);
                Experience -= experienceThreshold;
            }
        }

        public void AddToShipLevel(int amountToAdd) => Level = (Level + amountToAdd).Clamped(0,10);

        public void UpdateEmpiresOnKill(Ship killedShip)
        {
            Loyalty.WeKilledTheirShip(killedShip.Loyalty, killedShip);
            killedShip.Loyalty.TheyKilledOurShip(Loyalty, killedShip);
        }

        void NotifyPlayerIfDiedExploring()
        {
            if (Loyalty.isPlayer && AI.IsExploring)
            {
                Universe.Screen.NotificationManager.AddExplorerDestroyedNotification(this);
            }
        }

        // Base chance to evade and exploding ship
        // FB: Ships will be lucky to not get caught in the explosion, based on their level as well.
        // Point-blank (closest module inside the exploding ship's hull radius) drops evade to a quarter of normal.
        // Stacked on the exploding ship (IsStackedOnExplosion) halves it.
        public float ExplosionEvadeBaseChance(bool pointBlank, bool stacked)
        {
            float explosionEvadeBaseChance = 0;
            switch (ShipData.HullRole)
            {
                default:
                case RoleName.drone:     
                case RoleName.scout:      explosionEvadeBaseChance = 90; break;
                case RoleName.fighter:    explosionEvadeBaseChance = 75; break;
                case RoleName.corvette:   explosionEvadeBaseChance = 65; break;
                case RoleName.frigate:    explosionEvadeBaseChance = 50; break;
                case RoleName.cruiser:    explosionEvadeBaseChance = 25; break;
                case RoleName.battleship: explosionEvadeBaseChance = 10; break;
                case RoleName.capital: 
                case RoleName.station:    explosionEvadeBaseChance = 0; break;
            }

            explosionEvadeBaseChance += Level;
            if (stacked)
                explosionEvadeBaseChance *= 0.5f;

            if (pointBlank)
                switch (ShipData.HullRole)
                {
                    case RoleName.drone:
                    case RoleName.scout:   
                    case RoleName.fighter: return explosionEvadeBaseChance;
                    default:               return explosionEvadeBaseChance * 0.25f;

                }

            return explosionEvadeBaseChance;
        }

        // a station, frigate or bigger exploding within a tenth of this cruiser-or-bigger's radius from its center
        public bool IsStackedOnExplosion(RoleName explodingHullRole, Vector2 explosionCenter)
        {
            return explodingHullRole is RoleName.station or (>= RoleName.frigate and <= RoleName.capital)
                && ShipData.HullRole is >= RoleName.cruiser and <= RoleName.capital
                && Position.InRadius(explosionCenter, Radius * 0.1f);
        }

        /// <summary>
        /// Upper bound on this ship's death blast, as a multiple of its hull radius.
        /// </summary>
        public float ExplosionDamageCap() => Radius * ExplosionDamageCapPerRadius(ShipData.HullRole);

        public static float ExplosionDamageCapPerRadius(RoleName hullRole)
        {
            switch (hullRole)
            {
                default:
                case RoleName.drone:
                case RoleName.scout:
                case RoleName.fighter:    return 15;
                case RoleName.corvette:   return 25;
                case RoleName.frigate:    return 40;
                case RoleName.cruiser:    return 60;
                case RoleName.battleship: return 80;
                case RoleName.capital:
                case RoleName.station:    return 100;
            }
        }

        // the ShipExplode effect itself has a bit of empty space
        // so the effect needs to be doubled in size, or in some case more
        public static float ExplosionEffectScale(RoleName hullRole)
        {
            switch (hullRole)
            {
                case RoleName.scout:      return 2;
                case RoleName.fighter:    return 2;
                case RoleName.corvette:   return 2;
                case RoleName.frigate:    return 2;
                case RoleName.battleship: return 3;
                case RoleName.capital:    return 3;
                case RoleName.cruiser:    return 3;
                case RoleName.station:    return 4;
                default:                  return 3;
            }
        }

        public static string DieSoundEffect(int surfaceArea)
        {
            if      (surfaceArea < 80)  return "sd_explosion_ship_det_small";
            else if (surfaceArea < 250) return "sd_explosion_ship_det_medium";
            else                        return "sd_explosion_ship_det_large";
        }

        void AddExplosionEffect(bool addWarpExplode)
        {
            var position = new Vector3(Position.X, Position.Y, -100f);

            float boost = GlobalStats.Defaults.ShipExplosionVisualIncreaser;
            float diameter = 2f * Radius * (ShipData.EventOnDeath?.NotEmpty() == true ? 3 : 1);
            float explosionSize = PlanetCrash != null ? diameter * 0.05f : diameter * boost;

            explosionSize *= ExplosionEffectScale(ShipData.HullRole);

            ExplosionManager.AddExplosion(Universe.Screen, position, Velocity, explosionSize, 12f, ExplosionType.Ship);

            if (PlanetCrash == null && addWarpExplode)
            {
                ExplosionManager.AddExplosion(Universe.Screen, position, Velocity, explosionSize * 1.75f, 12f, ExplosionType.Warp);
            }
        }

        float GetExplosionDamage()
        {
            float damage = 0;
            for (int i = 0; i < ModuleSlotList.Length; i++)
            {
                ShipModule m = ModuleSlotList[i];
                damage += m.GetExplosionDamageOnShipExplode();
            }

            damage += PowerCurrent + Ordinance + Health*0.05f;
            return damage.Clamped(Radius * 10, ExplosionDamageCap());
        }

        public void InstantKill()
        {
            Die(this, false);
            Die(this, true);
        }

        // cleanupOnly: for tumbling ships that are already dead
        public override void Die(GameObject source, bool cleanupOnly)
        {
            if (!Active)
                return; // already dead

            var pSource = source as Projectile;
            // Mostly for supply ships to remove incoming supply
            AI.ChangeAIState(AIState.AwaitingOrders);
            ReallyDie = cleanupOnly || WillShipDieNow(pSource);
            if (Dying && !ReallyDie)
                return; // planet crash or tumble

            bool visible = IsVisibleToPlayer;
            int derelict = RolledDerelict ? DerelictAtDeath(visible) : 0;
            // set before Active goes false, or a removal running on another thread could miss it
            LeavesDerelict = derelict;

            QueueTotalRemoval(); // sets Active=false, remove thether and from orbital stations
            OnShipDie(pSource);
            Mothership?.OnLaunchedShipDie(this);
            
            Loyalty.AI.ExpansionAI.RemoveExplorationTargetFromList(AI.ExplorationTarget);
            Carrier.ScuttleHangarShips();
            NotifyPlayerIfDiedExploring();
            Loyalty.TryAutoRequisitionShip(Fleet, this);
            if (derelict == 0)
                CreateExplosionEffects(visible: visible, cleanupOnly: cleanupOnly, blast: !RolledDerelict);
        }

        // with salvage ops on, a hull that can lie salvageable would stop in a system clear of the star's radiation
        bool StopsWhereSalvageable => Universe.P.SalvageOps && Derelict.CanLieSalvageable(ShipData.HullRole)
                                      && Derelict.SalvageSystemAt(Universe, Derelict.StopPoint(this)) != null;

        // salvageable when its hull's roll did not make it drift and it stops where it can be; else a drifting one, seen or not
        int DerelictAtDeath(bool seen)
        {
            int flags = DerelictLeaves | (seen ? DerelictSeen : 0);
            if (!RolledDrifting && StopsWhereSalvageable)
                flags |= DerelictSalvageable;
            return flags;
        }

        // before the removal, on the thread removing the ship (sim, save or UI); a failure is logged and leaves no derelict
        public void LeaveDerelict()
        {
            int derelict = Interlocked.Exchange(ref LeavesDerelict, 0);
            if (derelict == 0)
                return;
            bool seen = (derelict & DerelictSeen) != 0;
            try
            {
                Empire killer = LastDamagedBy?.GetLoyalty(); // the killing hit's source, which the removal has not cleared yet
                if (!Universe.Derelicts.TryAdd(this, salvageable: (derelict & DerelictSalvageable) != 0, seen: seen, killer))
                    CreateExplosionEffects(visible: seen, cleanupOnly: false, blast: false);
            }
            catch (Exception e)
            {
                Log.Error(e, $"LeaveDerelict failed: {Name}");
            }
        }

        // corvette and bigger military ships, and untethered stations that are not research, mining, salvage, Dyson swarm or portal stations, nor pirate bases
        public bool CanBecomeDerelict
        {
            get
            {
                if (IsMeteor || IsLaunchingOrLanding)
                    return false;
                if (ShipData.IsStation)
                    return TetheredTo == null && !IsResearchStation && !IsMiningStation && !IsSalvageStation && !IsDysonSwarmController
                        && !(Loyalty.WeAreRemnants && Name == Loyalty.data.RemnantPortal) && !IsPirateBase;
                return ShipData.HullRole is >= RoleName.corvette and <= RoleName.capital
                    && DesignRoleType is RoleType.Warship or RoleType.WarSupport or RoleType.Troop;
            }
        }

        // one of a pirate faction's base designs, whoever holds it now
        bool IsPirateBase
        {
            get
            {
                var empires = Universe.Empires;
                for (int i = 0; i < empires.Count; ++i)
                    if (empires[i].WeArePirates && empires[i].Pirates.IsBase(this))
                        return true;
                return false;
            }
        }

        // a ship that crashes on a planet does not roll for a derelict; the hull's roll is made only with salvage ops on, as with them off every derelict drifts
        bool RollForDerelict(bool crashes)
        {
            if (CanBecomeDerelict && (DebugDerelict != DebugDerelictKind.None || !crashes && Loyalty.Random.RollDice(Universe.Derelicts.Chance(Universe))))
            {
                RolledDrifting = DebugDerelict == DebugDerelictKind.Drifting
                    || DebugDerelict == DebugDerelictKind.None && (!Universe.P.SalvageOps || Universe.Derelicts.RollsDrifting(ShipData.HullRole, Loyalty.Random));
                RolledDerelict = true;
            }
            return RolledDerelict;
        }

        bool WillShipDieNow(Projectile proj)
        {
            if (Dying) // already dying, no need to calc explosion chances again
                return false;

            // will ship instantly explode?
            bool instantKill = IsMeteor || proj is { Explodes: true } && proj.DamageAmount > (SurfaceArea/2f).LowerBound(200);
            // 35% the ship will not explode immediately, but will start tumbling out of control
            bool tumbles = !instantKill && Loyalty.Random.RollDice(35);
            Planet crashPlanet = null;
            bool crashes = tumbles && PlanetCrash.GetPlanetToCrashOn(this, out crashPlanet);

            if (RollForDerelict(crashes))
                return true;

            if (instantKill)
                return true;

            if (tumbles)
            {
                // we mark the ship as dying and the main update loop will set reallyDie
                if (crashes)
                {
                    Dying = true;
                    PlanetCrash = new(crashPlanet, this);
                }

                if (InFrustum)
                {
                    Dying = true;
                    DieTimer = Loyalty.Random.Int(4, 8);
                }

                // the ship is entering tumbling death mode
                if (Dying)
                {
                    GameAudio.PlaySfxAsync("sd_ship_alarm", SoundEmitter); // critical alarm sound

                    DieRotation.X = Loyalty.Random.Float(-1f, 1f) * 50f / SurfaceArea;
                    DieRotation.Y = Loyalty.Random.Float(-1f, 1f) * 50f / SurfaceArea;
                    DieRotation.Z = Loyalty.Random.Float(-1f, 1f) * 50f / SurfaceArea;
                    return false; // ship will really die later
                }
            }

            return true;
        }

        void CreateExplosionEffects(bool visible, bool cleanupOnly, bool blast)
        {
            if (!cleanupOnly && visible)
                GameAudio.PlaySfxAsync(DieSoundEffect(SurfaceArea), SoundEmitter);

            if (!HasExploded)
            {
                HasExploded = true;
                if (visible)
                    AddExplosionEffect(addWarpExplode: cleanupOnly);

                if (PlanetCrash == null)
                {
                    if (blast)
                    {
                        float explosionDamage = GetExplosionDamage();
                        Universe.Spatial.ShipExplode(this, explosionDamage, Position, Radius + explosionDamage * 0.01f);
                    }
                    if (visible)
                    {
                        // Added by RedFox - spawn flaming spacejunk when a ship dies
                        int howMuchJunk = (int)(Radius * 0.05f);
                        Vector2 pos = Position.GenerateRandomPointOnCircle(Radius / 2, Loyalty.Random);
                        SpaceJunk.SpawnJunk(Universe, howMuchJunk, pos, Velocity, this,
                                            maxSize: Radius * 0.1f, ignite: false);
                    }
                }
            }
        }

        void CreateEventOnDeath()
        {
            if (ShipData.EventOnDeath != null)
            {
                var evt = ResourceManager.EventsDict[ShipData.EventOnDeath];
                Universe.Screen.ScreenManager.AddScreen(
                    new EventPopup(Universe.Screen, Universe.Player, evt, evt.PotentialOutcomes[0], true));
            }
        }

        void DamageRelationsOnDeath(Projectile pSource)
        {
            if (pSource?.Owner != null && !pSource.Owner.Loyalty.IsAlliedWith(Loyalty))
            {
                float amount = 1f;
                if (ResourceManager.ShipRoles.ContainsKey(ShipData.Role))
                    amount = ResourceManager.ShipRoles[ShipData.Role].DamageRelations;

                Loyalty.DamageRelationship(pSource.Owner.Loyalty, "Destroyed Ship", amount, null);
            }
        }

        public void SetReallyDie()
        {
            ReallyDie = true;
        }

        public void SetDieTimer(float value)
        {
            DieTimer = value;
        }

        public void RemoveTether()
        {
            TetheredTo = null;
        }

        /// <summary>
        /// Sets ship as Inactive and marks it for removal from UniverseObjectManager
        /// during next Objects.Update()
        /// </summary>
        public void QueueTotalRemoval()
        {
            Active = false;
            TetheredTo?.RemoveFromOrbitalStations(this);
            AI.ClearOrdersAndWayPoints(); // This calls immediate Dispose() on Orders that require cleanup
        }

        public void RemoveFromUniverseUnsafe()
        {
            AI?.Reset();

            var carrier = Mothership?.Carrier;
            if (IsHangarShip && carrier?.AllActiveHangars != null)
            {
                foreach (ShipModule shipModule in carrier.AllActiveHangars)
                    if (shipModule.TryGetHangarShip(out Ship ship) && ship == this)
                        shipModule.SetHangarShip(null);
            }
            
            Carrier?.Dispose();
            Construction?.Dispose();

            var slots = ModuleSlotList;
            ModuleSlotList = Empty<ShipModule>.Array;
            for (int i = 0; i < slots.Length; ++i)
                slots[i]?.Dispose();
            
            DestroyThrusters();

            BombBays.Clear();
            OurTroops.Clear();
            HostileTroops.Clear();
            PlanetCrash = null;

            ((IEmpireShipLists)Loyalty).RemoveShipAtEndOfTurn(this);
            RemoveFromPoolAndFleet(clearOrders: false/*already cleared*/);
            RemoveTether();
            RemoveSceneObject();
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        ~Ship() { Dispose(false); }

        protected virtual void Dispose(bool disposing)
        {
            // the finalizer thread must not walk other objects: they may be finalized already, and the removal edits shared lists
            if (!disposing)
                return;

            if (ModuleSlotList != null && ModuleSlotList.Length != 0)
            {
                RemoveFromUniverseUnsafe();
            }

            // It's extremely important we manually clear these
            // The .NET GC is not able to handler all the cyclic references
            Mem.Dispose(ref SupplyLock);
            AI?.Dispose();
            AI = null;

            Weapons = null;
            SoundEmitter = null;
            BombBays = null;
            TetheredTo = null;
            Fleet = null;
            ShipData = null;
            Mothership = null;
            JumpSfx.Dispose();
            KnownByEmpires = null;
            PlayerProjectorHasSeenEmpires = null;
            PlanetCrash = null;
            HomePlanet = null;
            RemoveSceneObject();

            Stats?.Dispose();
            Cargo = null;
            ModuleSlotList = Empty<ShipModule>.Array;
            ShipEngines = null;
            TradeRoutes = null;
            OurTroops = null;
            HostileTroops = null;
            LoyaltyTracker = default;
            LastDamagedBy = null;
        }

        public void UpdateShields()
        {
            // NOTE: this can happen with serialized dead ships which we need to keep around in serialized Goals
            if (Modules.Length == 0)
                return;

            float shieldPower = 0.0f;
            foreach (ShipModule shield in GetShields())
                shieldPower += shield.ShieldPower;

            ShieldPower = shieldPower.UpperBound(ShieldMax);
        }

        public void ChargeShields(float chargePerShield)
        {
            if (ShieldPower >= ShieldMax)
                return;

            foreach (ShipModule shield in GetShields())
                shield.ChargeShield(chargePerShield);

            UpdateShields();
        }

        public enum MoveState
        {
            Sublight,
            Warp
        }

        float RecalculateMaxHealth()
        {
            #if DEBUG
                bool maxHealthDebug = VanityName == "MerCraft";
                if (maxHealthDebug) Log.Info($"Health was {Health} / {HealthMax}   ({Loyalty.data.Traits.ModHpModifier})");
            #endif

            float healthMax = 0;
            for (int i = 0; i < ModuleSlotList.Length; ++i)
                healthMax += ModuleSlotList[i].ActualMaxHealth;

            #if DEBUG
                if (maxHealthDebug) Log.Info($"Health is  {Health} / {HealthMax}");
            #endif
            return healthMax;
        }

        // For Unit Tests
        public ShipModule TestGetModule(string uid)
        {
            foreach (ShipModule module in ModuleSlotList)
            {
                if (module.UID == uid)
                    return module;
            }
            return null;
        }

        // set when a module dies or comes back, or the ship changes owner
        int StrengthOutdatedFlag = 1;
        public bool StrengthOutdated { get => StrengthOutdatedFlag != 0; set => StrengthOutdatedFlag = value ? 1 : 0; }

        // the strength of this ship's design as its owner builds it; a deleted design has no slots left, so the ship keeps its own
        protected virtual float GetDesignStrength()
        {
            if (IsMeteor)
                return 0f;
            return ShipData.Deleted || ShipData.NumDesignSlots == 0 ? BaseStrength : ShipData.GetStrength(Loyalty);
        }

        void UpdateStrength()
        {
            if (IsMeteor)
            {
                BaseStrength = CurrentStrength = 0f;
                return;
            }

            bool outdated = Interlocked.Exchange(ref StrengthOutdatedFlag, 0) != 0; // before the modules are read, so a module dying meanwhile is not missed

            TotalDps = 0;
            bool allWorking = true;
            for (int i = 0; i < ModuleSlotList.Length; i++)
            {
                ShipModule m = ModuleSlotList[i];
                if (!m.Active)
                    allWorking = false;
                else if (m.InstalledWeapon != null)
                    TotalDps += m.InstalledWeapon.DamagePerSecond;
            }

            float designStrength = GetDesignStrength();
            if (allWorking)
                CurrentStrength = designStrength;
            else if (outdated || designStrength != BaseStrength)
                CurrentStrength = ShipStrength.OfModules(ShipData, ModuleSlotList, Loyalty, workingOnly: true);

            BaseStrength = designStrength;
        }

        // UI statistics, show average repair per second

        public void ApplyModuleHealthTechBonus(float bonus)
        {
            HealthMax = RecalculateMaxHealth();
            for (int i = 0; i < ModuleSlotList.Length; i++)
            {
                ShipModule module = ModuleSlotList[i];
                module.Repair(module.Health + module.Health * bonus, techBonus: true);
            }
        }

        public void UpdatePackDamageModifier()
        {
            float modifier = -0.15f + 0.01f * AI.FriendliesNearby.Length;
            PackDamageModifier = modifier.Clamped(-0.15f, 0.3f);
        }

        // prefers VanityName, otherwise uses Name
        public string ShipName => VanityName.NotEmpty() ? VanityName : Name;

        public override string ToString() =>
            $"Ship:{Id} {ShipData?.Role.ToString() ?? "disposed"} '{ShipName}' {Loyalty.data.ArchetypeName} {(Active?"Active":"DEAD")} Pos:{{{Position.X.String(2)},{Position.Y.String(2)}}} {System} State:{AI?.State} Health:{(HealthPercent*100f).String()}%";

        // TODO: this is duplicated
        public bool ShipIsGoodForGoals()
        {
            if (!Active)
                return false;
            float minRange = GlobalStats.Defaults.MinAcceptableShipWarpRange;
            bool warpTimeGood = IsWarpRangeGood(minRange);
            return warpTimeGood;
        }

        public Status ToShipStatus(float valueToCheck, float maxValue)
        {
            if (maxValue <= 0) return Status.NotApplicable;
            if (valueToCheck > maxValue)
            {
                //Log.Info("MaxValue of check as greater than value to check");
                return Status.NotApplicable;
            }

            float ratio = 0.5f + ShipStatusCount * valueToCheck / maxValue;
            ratio = ratio.Clamped(1, ShipStatusCount);
            return (Status)(int)ratio;
        }

        // if the shipstatus enum is added to then "6" will need to be changed.
        // it should count all but "NotApplicable"
        const int ShipStatusCount = 6;
    }

    public enum Status
    {
        Critical = 1,
        Poor,
        Average,
        Good,
        Excellent,
        Maximum,
        NotApplicable
    }
}

