using Ship_Game.AI;
using Ship_Game.Ships;
using System;
using System.Collections.Generic;
using System.Xml.Serialization;
using SDGraphics;
using SDUtils;
using Ship_Game.Audio;
using Ship_Game.ExtensionMethods;
using Vector2 = SDGraphics.Vector2;
using Ship_Game.Utils;
using Ship_Game.Universe;
using Ship_Game.Universe.SolarBodies;

namespace Ship_Game.Gameplay
{
    // WeaponState
    // Holds required state of a Weapon used in ShipModules or planetary Buildings
    public class Weapon : WeaponTemplateWrapper, IDisposable, IDamageModifier
    {
        public Ship Owner { get; set; }
        public UniverseState Universe { get; private set; }
        AudioHandle ToggleCue = new();
        // Separate because Weapons attached to Planetary Buildings, don't have a ShipModule Center
        public Vector2 PlanetOrigin;
        public ShipModule Module;
        public float CooldownTimer;
        int CombinedShots = 1;
        public GameObject FireTarget { get; private set; }
        float TargetChangeTimer;
        bool TargetChangeReady => TargetChangeTimer <= 0.0001f; // a float leftover of whole steps counts as run out

        // ships a beam found nothing in reach on, which its picks pass over until the timer runs out
        Ship[] OutOfReach;
        float OutOfReachTimer;
        // each fire attempt takes one sim step off it, as off TargetChangeTimer; attempts come every second step, so about 1 s of game time
        public const float OutOfReachRecheckTimer = 0.5f;

        // these are set during install to ShipModule
        public bool IsTurret;
        public bool IsMainGun;

        // Currently pending salvos to be fired
        public int SalvosToFire { get; private set; }
        float SalvoDirection;
        float SalvoFireTimer; // while SalvosToFire > 0, use this timer to count when to fire next shot
        GameObject SalvoTarget;

        public RandomBase Random => Owner?.Loyalty.Random ?? Universe?.Random;

        // the range its range checks use: with its ship's empire's range bonuses, or its base range on a planet
        public float ActualRange { get; private set; }

        public Weapon(UniverseState us, IWeaponTemplate t, Ship owner, ShipModule m) : base(t)
        {
            Universe = us;
            Owner = owner;
            Module = m;
            if (m != null)
            {
                IsTurret  = m.ModuleType == ShipModuleType.Turret;
                IsMainGun = m.ModuleType == ShipModuleType.MainGun;
            }
            UpdateActualRange();
        }

        // sets ActualRange from its ship's empire's range bonuses, or to its base range with no ship
        public void UpdateActualRange()
        {
            ActualRange = Owner?.Loyalty != null ? GetActualRange(Owner.Loyalty) : BaseRange;
        }

        public void PlayToggleAndFireSfx(Audio.AudioEmitter emitter = null)
        {
            if (ToggleCue.IsPlaying)
                return;

            Audio.AudioEmitter soundEmitter = emitter ?? Owner?.SoundEmitter;
            GameAudio.PlaySfxAsync(FireCueName, soundEmitter);
            ToggleCue.PlaySfxAsync(ToggleSoundName, soundEmitter);
        }

        public void FireDrone(Vector2 direction)
        {
            if (CanFireWeaponCooldown())
            {
                PrepareToFire();
                Projectile.Create(this, Owner, Module.Position, direction, null, playSound: true);
            }
        }

        Vector2 ApplyFireImprecisionAngle(Vector2 direction)
        {
            if (FireImprecisionAngle <= 0)
                return direction;
            float spread = Random.Float(-FireImprecisionAngle, FireImprecisionAngle) * 0.5f;
            return (direction.ToDegrees() + spread).AngleToDirection();
        }

        struct FireSource
        {
            public readonly Vector2 Origin;
            public readonly Vector2 Direction;
            public FireSource(Vector2 origin, Vector2 direction)
            {
                Origin    = origin;
                Direction = direction;
            }
        }

        IEnumerable<FireSource> EnumFireSources(Vector2 origin, Vector2 direction)
        {
            if (ProjectileCount == 1) // most common case
            {
                yield return new FireSource(origin, ApplyFireImprecisionAngle(direction));
            }
            else if (FireDispersionArc != 0)
            {
                // the fan is centered on the aim, its outer shots half a step inside the arc
                float degreesBetweenShots = FireDispersionArc / (float)ProjectileCount;
                float angleToTarget = direction.ToDegrees() - (FireDispersionArc - degreesBetweenShots) * 0.5f;
                for (int i = 0; i < ProjectileCount; ++i)
                {
                    Vector2 dir = angleToTarget.AngleToDirection();
                    angleToTarget += degreesBetweenShots;
                    yield return new FireSource(origin, ApplyFireImprecisionAngle(dir));
                }
            }
            else
            {
                for (int i = 0; i < ProjectileCount; ++i)
                {
                    yield return new FireSource(origin, ApplyFireImprecisionAngle(direction));
                }
            }
        }

        public IEnumerable<Vector2> SalvoDirections(Vector2 direction)
        {
            foreach (FireSource fireSource in EnumFireSources(Vector2.Zero, direction))
                yield return fireSource.Direction;
        }

        void SpawnSalvo(Vector2 direction, GameObject target, Vector2 origin, bool playSound)
        {
            foreach (FireSource fireSource in EnumFireSources(origin, direction))
            {
                Projectile.Create(this, Owner, fireSource.Origin, fireSource.Direction, target, playSound);
                playSound = false; // only play sound once per fire cone
            }
        }

        /// <summary>
        /// Cost of one shot. Every projectile in the shot is paid for, so a cannon that
        /// spawns several per trigger pull costs that many times its listed price.
        /// </summary>
        public float PowerPerShot => WeaponTemplate.PowerPerShot(this);

        /// <inheritdoc cref="PowerPerShot"/>
        public float OrdnancePerShot => WeaponTemplate.OrdnancePerShot(this);

        bool CanFireWeapon()
        {
            return Module.Active && Module.Powered && !Owner.Dismantling
                && Owner.engineState  != Ship.MoveState.Warp
                && Owner.PowerCurrent >= PowerPerShot
                && Owner.Ordinance    >= OrdnancePerShot
                && !(IsBeam && (Owner.OutOfPower || Owner.PowerCurrent <= 0f)); // beams cost nothing to start but would go out at once
        }

        bool CanFireWeaponCooldown()
        {
            return CooldownTimer <= 0f && CanFireWeapon();
        }

        void PrepareToFire()
        {
            // cooldown should start after all salvos have finished, so
            // increase the cooldown by SalvoTimer
            CombinedShots = ShotsOwed();
            CooldownTimer += NetFireDelay * CombinedShots;

            Owner.ChangeOrdnance(-OrdnancePerShot * CombinedShots);
            Owner.PowerCurrent -= PowerPerShot * CombinedShots;
        }

        // shots that fell due since the last fire attempt, fired together as one projectile
        int ShotsOwed()
        {
            if (IsBeam || SalvoCount > 1 || CooldownTimer >= 0f || !DealsOnlyPlainDamage)
                return 1;

            int owed = 1 + (int)(-CooldownTimer / NetFireDelay);
            if (OrdnancePerShot > 0f)
                owed = Math.Min(owed, (int)(Owner.Ordinance / OrdnancePerShot));
            if (PowerPerShot > 0f)
                owed = Math.Min(owed, (int)(Owner.PowerCurrent / PowerPerShot));
            return Math.Max(owed, 1);
        }

        bool DealsOnlyPlainDamage => !Tag_PD && !TruePD && !IsMirv && !IsRepairDrone
                                     && EMPDamage <= 0f && PowerDamage <= 0f && TroopDamageChance <= 0f
                                     && SiphonDamage <= 0f && TractorDamage <= 0f && RepulsionDamage <= 0f;

        bool PrepareToFireSalvo()
        {
            float timeBetweenShots = SalvoDuration / SalvoCount;
            if (SalvoFireTimer < timeBetweenShots)
                return false; // not ready to fire salvo 

            if (!CanFireWeapon())
            {
                // reset salvo and weapon, forgetting any partial salvo that may remain.
                CooldownTimer = NetFireDelay;
                SalvosToFire = 0;
                SalvoFireTimer = 0f;
                return false;
            }

            SalvoFireTimer -= timeBetweenShots;
            --SalvosToFire;

            Owner.ChangeOrdnance(-OrdnancePerShot);
            Owner.PowerCurrent -= PowerPerShot;
            return true;
        }

        void ContinueSalvo()
        {
            if (SalvoTarget != null && !Owner.CheckRangeToTarget(this, SalvoTarget))
                return;

            int salvoIndex = SalvoCount - SalvosToFire;
            if (!PrepareToFireSalvo())
                return;

            if (SalvoTarget != null) // check for new direction
            {
                // update direction only if we have a new valid pip
                if (PrepareFirePos(SalvoTarget, SalvoTarget.Position, out Vector2 firePos))
                    SalvoDirection = (firePos - Module.Position).ToRadians() - Owner.Rotation;
            }

            bool playSound = salvoIndex % SalvoSoundInterval == 0;
            SpawnSalvo((SalvoDirection + Owner.Rotation).RadiansToDirection(), SalvoTarget, Origin, playSound);
        }

        bool PrepareFirePos(GameObject target, Vector2 targetPos, out Vector2 firePos)
        {
            if (target != null)
            {
                if (ProjectedImpactPoint(target, out Vector2 pip) && Owner.IsInsideFiringArc(this, pip))
                {
                    firePos = pip;
                    return true;
                }
            }

            // if no target OR pip was not in arc, check if targetPos itself is in arc
            if (Owner.IsInsideFiringArc(this, targetPos))
            {
                firePos = targetPos;
                return true;
            }
            firePos = targetPos;
            return false;
        }

        bool FireAtTarget(Vector2 targetPos, GameObject target = null)
        {
            if (!PrepareFirePos(target, targetPos, out Vector2 firePos))
                return false;

            PrepareToFire();
            Vector2 direction = Origin.DirectionToTarget(firePos);
            SpawnSalvo(direction, target, Origin, playSound: true);

            if (SalvoCount > 1)  // queue the rest of the salvo to follow later
            {
                SalvosToFire   = SalvoCount - 1;
                SalvoDirection = direction.ToRadians() - Owner.Rotation; // keep direction relative to source
                SalvoFireTimer = 0f;
                SalvoTarget    = target;
            }
            return true;
        }

        public void ClearFireTarget()
        {
            FireTarget  = null;
            SalvoTarget = null;
        }

        // a treaty signed with them ends the aim on what is theirs, and a salvo fired at it
        public void DropTargetOf(Empire them)
        {
            if (FireTarget?.GetLoyalty() == them)
                FireTarget = null;
            if (SalvoTarget?.GetLoyalty() == them)
            {
                SalvoTarget = null;
                SalvosToFire = 0;
            }
        }

        // > 66% accurate or >= Level 5 crews can use advanced
        // targeting which even predicts acceleration
        public bool CanUseAdvancedTargeting
        {
            get
            {
                ShipModule m = Module;
                Ship o = Owner;
                return (m != null && m.AccuracyPercent > 0.66f) ||
                       (o != null && o.CanUseAdvancedTargeting);
            }
        }

        public static float AimLevel(int crewLevel, Empire loyalty, int fireControl)
        {
            float level = crewLevel + (loyalty?.data.Traits.Militaristic ?? 0);
            return level * level + fireControl;
        }

        public float BaseTargetError(float level)
        {
            if (Module == null || Tag_Bomb)
                return 0;

            // base error is based on module size or accuracyPercent.
            float baseError;
            if (Module.AccuracyPercent >= 0 || !TruePD)
                baseError = Module.WeaponInaccuracyBase;
            else
                baseError = 0;

            // Skip all accuracy if weapon is 100% accurate
            if (baseError.AlmostZero())
                return 0;

            if (level < 0)
                level = AimLevel(Owner?.Level ?? 0, Owner?.Loyalty, Owner?.TargetingAccuracy ?? 0);

            level += 5;

            // reduce the error by level
            float adjust = (baseError / level -16f).LowerBound(0);
            
            // reduce or increase error based on weapon and trait characteristics.
            // this could be pre-calculated in the flyweight
            if (Tag_Kinetic) adjust *= (1f - (Owner?.Loyalty?.data.OrdnanceEffectivenessBonus ?? 0));
            if (IsTurret) adjust    *= 0.5f;
            if (Tag_PD) adjust      *= 0.5f;
            if (TruePD) adjust      *= 0.5f;
            return adjust * (1f - (Owner?.Loyalty?.data.Traits.TargetingModifier ?? 0));
        }

        // @note This is used for debugging
        [XmlIgnore]
        public Vector2 DebugLastImpactPredict { get; private set; }

        public Vector2 GetTargetError(RandomBase random, GameObject target, int level = -1)
        {
            // base error from crew level/targeting bonuses
            float adjust = BaseTargetError(level);
            Vector2 error = random.Vector2D(adjust);
            if (target != null)
            {
                error += target.JammingError(); // if target has ECM, they can scramble their position
                error *= target.DodgeMultiplier();
            }
            return error;
        }

        // Applies correction to weapon target based on distance to target
        public Vector2 AdjustedImpactPoint(Vector2 source, Vector2 target, Vector2 error)
        {
            // once we get too close the angle error becomes too big, so move the target pos further
            float distance = source.Distance(target);
            const float minDistance = 500f;
            if (distance < minDistance)
            {
                // move pip forward a bit
                target += (minDistance - distance)*source.DirectionToTarget(target);
            }
            
            // total error magnitude should adjust as target is faster or slower than light speed. 
            float errorMagnitude = (float)Math.Pow((distance + minDistance) / Ship.TargetErrorFocalPoint, 0.25f);

            // total error magnitude should get smaller as the target gets slower. 
            if (FireTarget?.Type == GameObjectType.ShipModule)
            {
                Ship parent = ((ShipModule)FireTarget).GetParent();
                if (parent != null) // the parent can be null
                {
                    float speed = parent.CurrentVelocity;
                    errorMagnitude *= speed < 150 ? speed / 150 : 1;
                }
            }
            
            Vector2 adjusted = target + error*errorMagnitude;
            DebugLastImpactPredict = adjusted;
            return adjusted;
        }

        public Vector2 Origin => Module?.Position ?? PlanetOrigin;
        public Vector2 OwnerVelocity => Owner?.LaunchVelocity ?? Module?.GetParent()?.LaunchVelocity ?? Vector2.Zero;

        Vector2 Predict(Vector2 origin, GameObject target, bool advancedTargeting, bool aim)
        {
            var predictor = new ImpactPredictor(origin, OwnerVelocity, ProjectileSpeed, target);
            Vector2 pip = aim && !Tag_Guided ? predictor.PredictAim(advancedTargeting)
                                             : predictor.Predict(advancedTargeting);

            float distance = origin.Distance(pip);
            float maxPredictionRange = BaseRange*2;
            if (distance > maxPredictionRange)
            {
                Vector2 predictionVector = target.Position.DirectionToTarget(pip);
                pip = target.Position + predictionVector*maxPredictionRange;
            }

            return pip;
        }

        public Vector2 ProjectedImpactPointNoError(GameObject target)
        {
            return Predict(Origin, target, advancedTargeting: true, aim: false);
        }

        public Vector2 AimPointNoError(GameObject target)
        {
            return Predict(Origin, target, advancedTargeting: true, aim: true);
        }

        bool ProjectedImpactPoint(GameObject target, out Vector2 pip)
        {
            Vector2 origin = Origin;
            pip = Predict(origin, target, CanUseAdvancedTargeting, aim: true);
            if (pip == Vector2.Zero)
                return false;

            Vector2 error = GetTargetError(Random, target);
            pip = AdjustedImpactPoint(origin, pip, error);
            return true;
        }
        
        // @note This is the main firing and targeting method
        // Prioritizes mainTarget
        // But if mainTarget is not viable, will pick a new Target using ships/projectiles lists
        // @return TRUE if target was fired at
        public bool UpdateAndFireAtTarget(Ship mainTarget,
            Projectile[] enemyProjectiles, Ship[] enemyShips, float stepTime)
        {
            TargetChangeTimer -= stepTime; // one sim step's game time a fire attempt
            OutOfReachTimer -= stepTime;
            if (!CanFireWeaponCooldown())
                return false; // we can't fire, so don't bother checking targets

            Vector2 muzzle = IsBeam && !IsPureTractor ? BeamMuzzle : default;
            if (ShouldPickNewTarget())
            {
                ResetTargetChangeTimer();
                ClearFireTarget();

                if (!PickProjectileTarget(enemyProjectiles))
                {
                    PickShipTarget(mainTarget, enemyShips, muzzle);
                }
            }
            else if (TargetChangeReady && !IsRepairDrone && FireTarget is not Projectile && PickProjectileTarget(enemyProjectiles))
            {
                ResetTargetChangeTimer(); // point defense leaves a ship for a projectile in reach
            }

            if (FireTarget != null)
            {
                if (IsBeam)
                {
                    if (FireTarget is ShipModule aimed && !IsPureTractor && !BeamReaches(aimed, muzzle))
                    {
                        ClearFireTarget();
                        return false;
                    }
                    return FireBeam(Module.Position, FireTarget.Position, FireTarget);
                }
                else
                    return FireAtTarget(FireTarget.Position, FireTarget);
            }
            return false; // no target to fire at
        }

        void ResetTargetChangeTimer()
        {
            TargetChangeTimer = 0.1f * Math.Max(Module.XSize, Module.YSize);
            // cumulative bonuses for turrets, PD and true PD weapons
            if (IsTurret) TargetChangeTimer *= 0.5f;
            if (Tag_PD)   TargetChangeTimer *= 0.5f;
            if (TruePD)   TargetChangeTimer *= 0.25f;
        }

        bool IsTargetAliveAndInRange(GameObject target)
        {
            return target != null && target.Active && target.Health > 0.0f &&
                   (!(target is Ship ship) || !ship.Dying)
                   && Owner.IsTargetInFireArcRange(this, target);
        }

        // @return TRUE if firing logic should pick a new firing target
        bool ShouldPickNewTarget()
        {
            // Reasons for this weapon not to choose a new target
            return TargetChangeReady // ready to change targets
                && !IsRepairDrone // TODO: is this correct?
                && (IsPureTractor // a tractor picks again at every shot
                    || !IsTargetAliveAndInRange(FireTarget)
                    || (ChainLightning && !CanChainStrikeTarget(FireTarget)));
        }

        bool CanChainStrikeTarget(GameObject target)
            => (target as Ship ?? (target as ShipModule)?.GetParent()) is { } ship && CanChainStrike(ship, Owner.Loyalty);

        // a beam that only pulls, never damages
        bool IsPureTractor => TractorDamage > 0f && DamageAmount < 1f;

        // a ship already held still or at warp, which no tractor can pull
        static bool PastPulling(Ship ship) => ship.IsInWarp || ship.TractorDamage >= ship.Mass;

        // a ship this tractor can reach that is not already held still
        bool CanPull(Ship ship) => ship != null && !PastPulling(ship) && TargetValid(ship) && IsTargetAliveAndInRange(ship);

        // the ship's priority target if the tractor can pull it, else the fastest ship it can pull, looking past ships held or at warp
        Ship ShipToPull(Ship mainTarget, Ship[] potentialTargets)
        {
            bool canPullMain = CanPull(mainTarget);
            if (canPullMain && Owner.AI.HasPriorityTarget)
                return mainTarget;

            Ship fastest = canPullMain ? mainTarget : null;
            int maxTracking = 1 + Owner.TrackingPower + Owner.Level;
            for (int i = 0, tracked = 0; i < potentialTargets.Length && tracked < maxTracking; ++i)
            {
                Ship ship = potentialTargets[i];
                if (ship == null || PastPulling(ship))
                    continue;
                ++tracked;
                if ((fastest == null || ship.CurrentVelocity > fastest.CurrentVelocity) && CanPull(ship))
                    fastest = ship;
            }
            return fastest;
        }

        public bool TargetValid(GameObject fireTarget)
        {
            if (fireTarget.Type == GameObjectType.ShipModule)
                return ShipTargetValid(((ShipModule)fireTarget).GetParent());
            if (fireTarget.Type == GameObjectType.Ship)
                return ShipTargetValid((Ship)fireTarget);
            return true;
        }

        bool PickProjectileTarget(Projectile[] enemyProjectiles)
        {
            if (Tag_PD && enemyProjectiles.Length != 0)
            {
                int maxTracking = 1 + Owner.TrackingPower + Owner.Level;
                for (int i = 0; i < maxTracking && i < enemyProjectiles.Length; i++)
                {
                    Projectile proj = enemyProjectiles[i];
                    if (proj.Active && proj.Health > 0f
                        && proj.Weapon.Tag_Intercept // projectile can be intercepted?
                        && Owner.IsTargetInFireArcRange(this, proj))
                    {
                        FireTarget = proj;
                        return true;
                    }
                }
            }
            return false;
        }

        void PickShipTarget(Ship mainTarget, Ship[] potentialTargets, Vector2 muzzle)
        {
            if (TruePD) // true PD weapons can't target ships
                return;

            if (IsPureTractor)
            {
                FireTarget = ShipToPull(mainTarget, potentialTargets)?.GetRandomInternalModule(this);
                return;
            }

            // prefer our main target:
            if (IsTargetAliveAndInRange(mainTarget) && TargetValid(mainTarget)
                && (!ChainLightning || CanChainStrikeTarget(mainTarget)) && PickModule(mainTarget, muzzle, out ShipModule aim))
            {
                FireTarget = aim;
                return;
            }

            // otherwise track a new target, one target per level, not counting the main target
            int maxTracking = 1 + Owner.TrackingPower + Owner.Level;
            for (int i = 0, tracked = 0; i < potentialTargets.Length && tracked < maxTracking; ++i)
            {
                Ship potentialTarget = potentialTargets[i];
                if (potentialTarget == mainTarget)
                    continue;
                ++tracked;
                if (TargetValid(potentialTarget) && IsTargetAliveAndInRange(potentialTarget)
                    && (!ChainLightning || CanChainStrikeTarget(potentialTarget))
                    && PickModule(potentialTarget, muzzle, out aim))
                {
                    FireTarget = aim;
                    return;
                }
            }
        }

        // a random module of the ship to aim at; a beam from `muzzle` picks among the modules it reaches
        bool PickModule(Ship ship, Vector2 muzzle, out ShipModule module)
        {
            if (!IsBeam)
            {
                module = ship.GetRandomInternalModule(this);
                return true;
            }
            if (IsOutOfReach(ship))
            {
                module = null;
                return false;
            }
            float hullReach = ActualRange + ship.Radius;
            bool mayReach = muzzle.InRadius(ship.Position, hullReach) || muzzle.InRadius(ship.Position, hullReach + ship.RaisedShieldsHitRadius());
            module = mayReach ? ship.GetRandomInternalModuleInReach(Owner.Position, muzzle, ActualRange, Owner.Level) : null;
            if (module == null)
                AddOutOfReach(ship);
            return module != null;
        }

        bool IsOutOfReach(Ship ship)
        {
            if (OutOfReach == null)
                return false;
            if (OutOfReachTimer <= 0f)
            {
                Array.Clear(OutOfReach, 0, OutOfReach.Length);
                return false;
            }
            return OutOfReach.ContainsRef(ship);
        }

        // remembers up to four ships, each added one restarting the timer
        void AddOutOfReach(Ship ship)
        {
            OutOfReach ??= new Ship[4];
            if (OutOfReachTimer <= 0f)
                Array.Clear(OutOfReach, 0, OutOfReach.Length);
            int free = Array.IndexOf(OutOfReach, null);
            if (free >= 0)
            {
                OutOfReach[free] = ship;
                OutOfReachTimer = OutOfReachRecheckTimer;
            }
        }

        // where a beam from this weapon starts
        public Vector2 BeamMuzzle => Beam.MuzzleOrigin(Owner, Module);

        // a beam reaches the module, or the bubble of its raised shield
        bool BeamReaches(ShipModule module, Vector2 muzzle)
            => muzzle.InRadius(module.Position, ActualRange + (module.ShieldsAreActive ? module.ShieldHitRadius : 0f));

        public Vector2 ProjectedBeamPoint(Vector2 source, Vector2 destination, GameObject target = null)
        {
            if (DamageAmount < 1)
                return destination;

            if (target != null && !Owner.Loyalty.IsEmpireAttackable(target.GetLoyalty()))
                return destination;

            Vector2 error = GetTargetError(Random, target);
            Vector2 beamDestination = AdjustedImpactPoint(source, destination, error);
            return beamDestination;
        }

        bool FireBeam(Vector2 source, Vector2 destination, GameObject target = null)
        {
            // chain lightning locks on a ship it may strike; it never fires at a point or at missiles
            if (ChainLightning && !CanChainStrikeTarget(target))
                return false;

            destination = ProjectedBeamPoint(source, destination, target);
            if (!Owner.IsInsideFiringArc(this, destination))
                return false;

            PrepareToFire();

            // NOTE: beam is automatically added to this.Owner.Universe
            if (ChainLightning)
                _ = new ChainBeam(Owner.Universe.CreateId(), this, source, destination, target);
            else
                _ = new Beam(Owner.Universe.CreateId(), this, source, destination, target);
            return true;
        }

        public DroneBeam FireDroneBeam(DroneAI droneAI)
        {
            return new DroneBeam(Owner.Universe.CreateId(), droneAI);
        }

        public bool ManualFireTowardsPos(Vector2 targetPos)
        {
            if (CanFireWeaponCooldown())
            {
                if (IsBeam)
                {
                    return FireBeam(Module.Position, targetPos);
                }
                return FireAtTarget(targetPos);
            }
            return false;
        }

        public void FireFromPlanet(Planet planet, Ship targetShip)
        {
            PlanetOrigin = planet.Position.GenerateRandomPointInsideCircle(planet.Radius * 0.66f, planet.Random);
            GameObject target = targetShip.GetRandomInternalModule(this) ?? (GameObject)targetShip;

            if (IsBeam)
            {
                FireBeam(PlanetOrigin, target.Position, target);
                return;
            }

            if (ProjectedImpactPoint(target, out Vector2 pip))
            {
                Vector2 direction = (pip - Origin).Normalized();
                foreach (FireSource fireSource in EnumFireSources(PlanetOrigin, direction))
                    Projectile.Create(this, planet, planet.Owner, fireSource.Direction, target);
            }
        }

        public void FireDysonSwarmSat(Planet planet)
        {
            PlanetOrigin = planet.Position.GenerateRandomPointInsideCircle(planet.Radius * 0.66f, planet.Random);
            var pos = planet.System.Position.GenerateRandomPointInsideCircle(10000, planet.Random);
            Vector2 direction = (pos - Origin).Normalized();
            foreach (FireSource fireSource in EnumFireSources(PlanetOrigin, direction))
                Projectile.Create(this, planet, planet.Owner, fireSource.Direction, planet.System, IsSwarmSat: true);
        }

        public void ApplyDamageModifiers(Projectile projectile)
        {
            if (Owner == null)
            {
                // a planet's gun takes its owner's weapon techs and shield piercing
                if (projectile.Planet != null && projectile.Loyalty != null)
                    ApplyEmpireModifiers(projectile, projectile.Loyalty);
                return;
            }

            projectile.DamageAmount *= CombinedShots;
            if (Owner.Loyalty.HavePackMentality)
                projectile.DamageAmount += projectile.DamageAmount * Owner.PackDamageModifier;

            ApplyEmpireModifiers(projectile, Owner.Loyalty);
        }

        void ApplyEmpireModifiers(Projectile projectile, Empire empire)
        {
            for (int i = 0; i < ActiveWeaponTags.Length; ++i)
            {
                AddModifiers(ActiveWeaponTags[i], projectile, empire);
            }

            projectile.IgnoresShields = empire.Random.RollDice(WeaponTemplate.ActualShieldPenChance(this, empire.data));
        }

        void AddModifiers(WeaponTag tag, Projectile p, Empire empire)
        {
            WeaponTagModifier weaponTag = empire.data.WeaponTags[tag];

            p.RotationRadsPerSecond += weaponTag.Turn * RotationRadsPerSecond;
            p.DamageAmount          += weaponTag.Damage * p.DamageAmount;
            p.Range                 += weaponTag.Range * BaseRange;
            p.Speed                 += weaponTag.Speed * ProjectileSpeed;
            p.Health                += weaponTag.HitPoints * HitPoints;
            p.DamageRadius          += weaponTag.ExplosionRadius * ExplosionRadius;
        }

        public void ResetToggleSound()
        {
            if (ToggleCue?.IsPlaying == true)
                ToggleCue.Stop();
        }

        public void Update(FixedSimTime timeStep)
        {
            // time past the cooldown carries over, up to one fire attempt
            float maxCarry = timeStep.FixedTime * ShipAI.StepsBetweenFireAttempts;
            if (CooldownTimer > -maxCarry && WeaponType != "Drone")
                CooldownTimer = Math.Max(CooldownTimer - timeStep.FixedTime, -maxCarry);

            if (SalvosToFire > 0)
            {
                SalvoFireTimer += timeStep.FixedTime;
                ContinueSalvo();
            }
            else
            {
                SalvoTarget = null;
            }
        }

        public float GetShieldEffect(ShipModule module) => EffectVsShields;
        public float GetArmorEffect(ShipModule module) => module.Is(ShipModuleType.Armor) ? EffectVsArmor : 1f;

        public float GetShieldDamageMod(ShipModule module)
        {
            float damageModifier = GetShieldEffect(module);
            if (Explodes) // Exploding projectiles supercede any other resistances 
            {
                damageModifier *= 1f - module.ShieldExplosiveResist;
            }
            else
            {
                if (Tag_Plasma)  damageModifier *= 1f - module.ShieldPlasmaResist;
                if (Tag_Kinetic) damageModifier *= 1f - module.ShieldKineticResist;
                if (Tag_Beam)    damageModifier *= 1f - module.ShieldBeamResist;
                if (Tag_Energy)  damageModifier *= 1f - module.ShieldEnergyResist;
            }
            
            return damageModifier;
        }

        public float GetArmorDamageMod(ShipModule module)
        {
            float damageModifier = GetArmorEffect(module);

            if (Explodes) // Exploding projectiles supercede any other resistances        
            {
                damageModifier *= 1f - module.ExplosiveResist;
            }
            else 
            {
                if (Tag_Plasma)  damageModifier *= 1f - module.PlasmaResist;
                if (Tag_Kinetic) damageModifier *= 1f - module.KineticResist;
                if (Tag_Beam)    damageModifier *= 1f - module.BeamResist;
                if (Tag_Energy)  damageModifier *= 1f - module.EnergyResist;
            }

            return damageModifier;
        }

        public bool ShipTargetValid(Ship ship)
        {
            if (ship.TroopsAreBoardingShip)
                return false;

            switch (ship.ShipData.HullRole)
            {
                case RoleName.fighter    when ExcludesFighters:
                case RoleName.scout      when ExcludesFighters:
                case RoleName.drone      when ExcludesFighters:
                case RoleName.corvette   when ExcludesCorvettes:
                case RoleName.gunboat    when ExcludesCorvettes:
                case RoleName.frigate    when ExcludesCapitals:
                case RoleName.destroyer  when ExcludesCapitals:
                case RoleName.cruiser    when ExcludesCapitals:
                case RoleName.battleship when ExcludesCapitals:
                case RoleName.capital    when ExcludesCapitals:
                case RoleName.platform   when ExcludesStations:
                case RoleName.station    when ExcludesStations: return false;
                default: return true;
            }
        }

        // Whether a missile of this weapon fired by `attacker` may retarget `ship`
        public bool CanStrikeShip(Ship ship, Empire attacker)
            => IsThereToStrike(ship) && attacker.IsEmpireAttackable(ship.Loyalty);

        // Whether a chain lightning bolt or jump may strike `ship`: the per-ship rules apply, as in target scans
        public bool CanChainStrike(Ship ship, Empire attacker)
            => IsThereToStrike(ship) && attacker.IsEmpireAttackable(ship.Loyalty, ship);

        bool IsThereToStrike(Ship ship)
            => ship.Active && !ship.Dying && !ship.IsInWarp && !ship.IsLaunchingOrLanding && ShipTargetValid(ship);

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        ~Weapon() { Dispose(false); }

        protected virtual void Dispose(bool disposing)
        {
            Mem.Dispose(ref ToggleCue);
            Owner = null;
            Module = null;
            FireTarget = null;
            SalvoTarget = null;
            OutOfReach = null;
        }

        public override string ToString() => $"Weapon Type={WeaponType} UID={UID} Name={Name}";
    }
}
