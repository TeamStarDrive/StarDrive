using Ship_Game.AI;
using SynapseGaming.LightingSystem.Core;
using System;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using SDGraphics;
using SDUtils;
using Ship_Game.AI.ExpansionAI;
using Ship_Game.AI.Tasks;
using Ship_Game.Audio;
using Ship_Game.Commands.Goals;
using Ship_Game.Data.Serialization;
using Ship_Game.ExtensionMethods;
using SynapseGaming.LightingSystem.Rendering;
using Vector2 = SDGraphics.Vector2;
using Vector3 = SDGraphics.Vector3;
using Matrix = SDGraphics.Matrix;

namespace Ship_Game.Ships
{
    public partial class Ship
    {
        // > 0 if ship is outside frustum
        float NotVisibleToPlayerTimer;

        // after X seconds of ships being invisible, we remove their scene objects
        const float RemoveInvisibleSceneObjectsAfterTime = 15f;

        public void ShowSceneObjectAt(Vector2 pos, float z)
        {
            if (ShipSO == null)
            {
                Log.Info("Showing SceneObject");
                CreateSceneObject();
            }

            // the creation can fail due to missing Model, so double check again
            if (ShipSO != null)
            {
                ShipSO.World = Matrix.CreateTranslation(new(pos + ShipData.BaseHull.MeshOffset, z));
                ShipSO.Visibility = GlobalStats.ShipVisibility;
            }
        }

        public bool IsVisibleToPlayer => InFrustum && Universe.IsSystemViewOrCloser && InPlayerSensorRange;

        public bool IsVisibleToPlayerInMap => InFrustum && InPlayerSensorRange;

        // NOTE: This is called on the main UI Thread by UniverseScreen
        // check UniverseScreen.QueueShipSceneObject()
        public void CreateSceneObject()
        {
            if (StarDriveGame.Instance == null || ShipSO != null || LandShip is { Done: true })
                return; // allow creating invisible ships in Unit Tests, and a landed ship is out of sight

            //Log.Info($"CreateSO {Id} {Name}");
            if (!ShipData.LoadModel(out SceneObject so, Universe.Screen.ContentManager, findPartLinks: !HullPlatesOff))
                return; // loading Ship SO failed

            // Modules installed before the mesh loaded got a SurfaceLift fallback;
            // snap each to its real hull-Z on first SO creation. Skip on later
            // re-creates (ships re-enter the frustum after the 15s timer pruned
            // their SO — values are already cached).
            if (!HullSurfaceZRefreshed)
            {
                RefreshHullSurfaceZ();
                HullSurfaceZRefreshed = true;
            }

            NotVisibleToPlayerTimer = 0;
            so.World = Matrix.CreateTranslation(new(Position + ShipData.BaseHull.MeshOffset, 0f));
            // a launching or landing ship's model waits for its next update, which gives it its launch or land look
            so.Visibility = IsLaunching || IsLanding ? ObjectVisibility.None : GlobalStats.ShipVisibility;
            so.HullTint = Loyalty.HullTint;
            so.PartShown = PartShown;
            so.InsidesHeat = InsidesHeat;
            ScreenManager.Instance.AddObject(so);
            ShipSO = so; // last, so the sim can only take out a model that is already in the scene
        }

        bool HullSurfaceZRefreshed;

        void RefreshHullSurfaceZ()
        {
            ShipHull hull = ShipData.BaseHull;
            for (int i = 0; i < ModuleSlotList.Length; ++i)
            {
                ShipModule m = ModuleSlotList[i];
                m.HullSurfaceZ = hull.SampleSurfaceZ(m.Pos, m.XSize, m.YSize);
            }
        }

        public void RemoveSceneObject()
        {
            SceneObject so = ShipSO;
            ShipSO = null;
            if (so != null)
            {
                ScreenManager.Instance.RemoveObject(so);
            }
        }

        // the scene object now belongs to a derelict, so removing this ship leaves it in the scene
        public void ReleaseSceneObject()
        {
            ShipSO = null;
        }

        // a recovered ship takes over its derelict's model, already in the scene, before it joins the universe
        void TakeSceneObject(SceneObject so)
        {
            RefreshHullSurfaceZ();
            HullSurfaceZRefreshed = true;
            NotVisibleToPlayerTimer = 0f;
            ShipSO = so; // last, so the model is the ship's only once all else is done
        }

        void UpdateVisibilityToPlayer(FixedSimTime timeStep)
        {
            bool visibleToPlayer = IsVisibleToPlayer;
            if (visibleToPlayer) NotVisibleToPlayerTimer = 0f;
            else                 NotVisibleToPlayerTimer += timeStep.FixedTime;

            SceneObject so = ShipSO; // the UI thread may take it out meanwhile
            if (so != null) // allow null SceneObject to support ship.Update in UnitTests
            {
                // a landed ship is down on its planet, dock or carrier, out of sight until its launch makes a model again
                if (LandShip is { Done: true } || !visibleToPlayer && NotVisibleToPlayerTimer > RemoveInvisibleSceneObjectsAfterTime)
                {
                    RemoveSceneObject();
                }
                else
                {
                    so.Visibility = visibleToPlayer ? GlobalStats.ShipVisibility : ObjectVisibility.None;
                }
            }
        }

        public override void Update(FixedSimTime timeStep)
        {
            if (Active && Health <= 0)
            {
                Die(null, cleanupOnly:true);
            }
            
            UpdateVisibilityToPlayer(timeStep);

            if (!Active)
                return;

            if (ScuttleTimer > -1f || ScuttleTimer < -1f)
            {
                ScuttleTimer -= timeStep.FixedTime;
                if (ScuttleTimer <= 0f)
                {
                    if (Loyalty.HasEnded) // a ship disbanding may leave a derelict, as one destroyed does
                        RollForDerelict(crashes: false);
                    Die(null, cleanupOnly:true);
                }
            }

            ShieldRechargeTimer += timeStep.FixedTime;

            if (TetheredTo != null)
            {
                Position = TetheredTo.Position + TetherOffset;
                VelocityMax = 0;
            }

            if (IsHangarShip && !Mothership.Active) // Hangar ships are scuttled if cannot find a host in die event
                Mothership = null;

            if (!Dying) UpdateAlive(timeStep);
            else        UpdateDying(timeStep);
        }

        void UpdateAlive(FixedSimTime timeStep)
        {
            if (EMPDisabled && timeStep.FixedTime > 0f)
            {
                float third = Radius / 3f;
                for (int i = 0; i < 4; ++i)
                {
                    Vector3 randPos = Loyalty.Random.Vector32D(third);
                    Universe.Screen.Particles.Lightning.AddParticle(Position.ToVec3() + randPos);
                }
            }

            if (!Active)
                return;

            if (timeStep.FixedTime > 0f)
            {
                UpdateShipStatus(timeStep);
                UpdateEnginesAndVelocity(timeStep);
            }
            if (TroopsAreBoardingShip)
                CountBoardingSides();
            bool visibleToPlayer = IsVisibleToPlayer;
            SceneObject moved = null; // the model placed by this update, which a part lost now flies off and a lost part under repair flashes on
            if (IsLaunching)
            {
                LaunchShip.Update(visibleToPlayer, timeStep);
                if (LaunchShip.Done)
                {
                    bool divesToMine = IsMiningShip && LaunchShip.LeavesHangar && AI.State == AIState.Mining;
                    LaunchShip = null;
                    if (divesToMine)
                        InitLaunch(LaunchPlan.Mining, RotationDegrees);
                    else if (IsHangarShip && !Mothership.InCombat && AI.State is not (AIState.AssaultPlanet or AIState.ReturnToHangar)
                        && !IsSupplyShuttle && !IsMiningShip && !IsConstructor)
                        AI.BackToCarrier();
                }
            }
            else if (IsLanding)
            {
                LandShip.Update(visibleToPlayer, timeStep);
                if (LandShip.Done && !LandShip.WaitsForGoal(timeStep))
                {
                    if (LandShip.Trades)
                    {
                        UpdateTradeTouchdown(timeStep);
                    }
                    else if (LandShip.TakesOffIfAbandoned)
                    {
                        TakeOffAfterLanding();
                    }
                    else
                    {
                        Universe.Objects.QueueTouchdown(this);
                    }
                }
            }
            else if (visibleToPlayer)
            {
                SceneObject model = ShipSO; // the UI thread may take it out meanwhile
                if (model != null)
                {
                    model.World = Matrix.CreateTranslation(new Vector3(ShipData.BaseHull.MeshOffset, 0f))
                                * Matrix.CreateRotationY(YRotation)
                                * Matrix.CreateRotationZ(Rotation)
                                * Matrix.CreateTranslation(new Vector3(Position, 0f));

                    model.UpdateAnimation(timeStep.FixedTime);

                    UpdateThrusters(timeStep);
                    moved = model;
                }
                else // auto-create scene objects if possible
                {
                    Universe.Screen?.QueueSceneObjectCreation(this);
                }
            }

            if (Dismantling && timeStep.FixedTime > 0f)
                UpdateDismantling(timeStep, visibleToPlayer);

            uint lostNow = PartsOutdated ? UpdateLostParts(timeRuns: timeStep.FixedTime > 0f) : 0u;

            SceneObject so = ShipSO; // the UI thread may take it out meanwhile
            if (so != null)
            {
                so.EmissiveScale = LightLevel(Universe.Screen?.CurrentSimTime ?? 0f);
                so.HullTint = Loyalty.HullTint;
                so.PartShown = PartShown;
                so.InsidesHeat = InsidesHeat;
            }
            if (lostNow != 0u && moved != null)
                ThrowOffParts(lostNow, moved);
            UpdateRepairFlashes(timeStep.FixedTime, moved);

            SoundEmitter.Position = new Vector3(Position, 0);

            ResetFrameThrustState();
        }

        // a salvage platform taking itself apart, or an orbital scrapped where it stands, shown as a build over its dismantling's turns, after which it is gone
        [StarData] public bool Dismantling { get; private set; }
        [StarData] float DismantleTime;
        [StarData(DefaultValue = SalvageDerelict.DismantleTurns)] int DismantleTurns = SalvageDerelict.DismantleTurns;

        // an orbital leaves its planet's orbitals at once, its place there free
        public void StartDismantling(int turns)
        {
            Dismantling = true;
            DismantleTurns = turns;
            TetheredTo?.RemoveFromOrbitalStations(this);
        }

        // whole again, the parts of its dismantling fading out, an orbital back among its planet's orbitals while the planet is no one's, its empire's or the empire it passes to
        public void StopDismantling(Empire passingTo = null)
        {
            Dismantling = false;
            DismantleTime = 0f;
            Universe.Screen?.ResetConstructionParts(Id);
            if (TetheredTo is { } planet && (planet.Owner == null || planet.Owner == Loyalty || planet.Owner == passingTo || LoyaltyTracker.ChangesTo(planet.Owner))
                && planet.OrbitalStations.AddUniqueRef(this) && (IsShipyard || IsHabitat))
                planet.UpdateShipyards();
        }

        // from the UI: Scrap takes an orbital apart where it stands, or calls that off while its place is free; another ship flies off to be scrapped
        public void ScrapFromButton()
        {
            if (!DismantleOrbital.DismantledInPlace(this) || !Dismantling)
                AI.OrderScrapShip();
            else if (DismantleOrbital.CanCallOff(this))
                Universe.Screen.RunOnSimThread(() => DismantleOrbital.CallOff(this));
            else
                GameAudio.NegativeClick();
        }

        // as a build's percentage, from none to 100 over the dismantling's turns
        public float DismantlePercent => 100f * (DismantleTime / (DismantleTurns * Universe.P.TurnTimer)).Clamped(0f, 1f);

        void UpdateDismantling(FixedSimTime timeStep, bool visibleToPlayer)
        {
            DismantleTime += timeStep.FixedTime;
            if (visibleToPlayer)
                ConstructionShip.AddEffects(this, ShipData.Grid.Radius * 0.5f, DismantlePercent, TetheredTo);
        }

        // once done it vanishes in a flash, and its parts fade out as a finished build's do
        public void FinishDismantling()
        {
            if (IsVisibleToPlayer && Universe.IsShipViewOrCloser)
            {
                Universe.Screen.Particles?.Flash.AddParticle(Position.ToVec3());
                Universe.Screen.ResetConstructionParts(Id);
            }
            QueueTotalRemoval();
        }

        void ExploreCurrentSystem(FixedSimTime timeStep)
        {
            if (System != null && timeStep.FixedTime > 0f && Loyalty?.IsFaction == false
                && !System.IsFullyExploredBy(Loyalty)
                && System.PlanetList != null) // Added easy out for fully explored systems
            {
                if (!System.IsExploredBy(Loyalty) && Position.InRadius(System.Position, ExploreSystemDistance))
                {
                    TryAddResearchableStarNotification();
                    System.SetExploredBy(Loyalty); // Arrived to a system for the first time
                    // Newly-visible system may have planet wells the original route
                    // didn't know about — re-route from here to the original destination.
                    if (GravityWellRouter.LogVerbose)
                        Log.Info($"[GWRouter] {Name}: discovered system {System.Name} mid-route → re-issuing move order");
                    AI.OnSystemNewlyExplored(System);
                }

                for (int i = 0; i < System.PlanetList.Count; i++)
                {
                    Planet p = System.PlanetList[i];
                    if (p.IsExploredBy(Loyalty)) // already explored
                        continue;
                    if (p.Position.OutsideRadius(Position, ExplorePlanetDistance))
                        continue;

                    if (p.EventsOnTiles())
                    {
                        if (Loyalty == Universe.Player)
                        {
                            Universe.Screen.NotificationManager?.AddFoundSomethingInteresting(p);
                        }
                        else if (p.Owner == null)
                        {
                            Loyalty.AI.SendExplorationFleet(p);
                            if (Universe.P.Difficulty > GameDifficulty.Hard 
                                && PlanetRanker.IsGoodValueForUs(p, Loyalty)
                                && Loyalty.KnownEnemyStrengthIn(p.System) == 0)
                            {
                                var task = MilitaryTask.CreateGuardTask(Loyalty, p);
                                Loyalty.AI.AddPendingTask(task);
                            }
                        }
                    }

                    AddExoticFoundNotification(p);
                    p.SetExploredBy(Loyalty);
                    Loyalty.AI.ExpansionAI.AddFoundPlanet(p);
                    System.SetExploredBy(Loyalty); // in case no one was on sensor range from the Star itself
                    System.UpdateFullyExploredBy(Loyalty);
                }
            }
        }

        public void AddExoticFoundNotification(Planet p)
        {
            if (Loyalty.isPlayer)
            {
                if (p.IsResearchable)
                    Universe.Screen.NotificationManager?.AddReseachablePlanet(p);
                else if (p.IsMineable)
                    Universe.Screen.NotificationManager?.AddMineablePlanet(p);
            }
        }
        
        public void TryAddResearchableStarNotification()
        {
            if (System != null && Loyalty.isPlayer && System.IsResearchable && !System.IsExploredBy(Loyalty))
                Universe.Screen.NotificationManager?.AddReseachableStar(System);
        }

        public void UpdateThrusters(FixedSimTime timeStep, float shipScale = 1f, float deltaZ = 0)
        {
            Color thrust0 = Loyalty.ThrustColor0;
            Color thrust1 = Loyalty.ThrustColor1;
            Color thrust2 = Loyalty.EmpireColor;
            float velocity = Velocity.Length();
            float velocityPercent = velocity / VelocityMax;
            bool notPaused = timeStep.FixedTime > 0f;
            bool exhaust = !AI.IsInOrbit && !IsInWarp; // in orbit or in warp a ship shows only its thruster glow

            Vector3 direction3d = Direction3D;
            float[] shown = PartShown;
            byte[] thrusterParts = shown != null ? BaseHull.ThrusterParts : null;

            for (int i = 0; i < ThrusterList.Length; ++i)
            {
                Thruster thruster = ThrusterList[i]; // one that is out still moves, so it relights where its ship is
                thruster.UpdatePosition(Position, YRotation, direction3d, deltaZ);

                bool enginesOn = ThrustThisFrame == Thrust.Forward || ThrustThisFrame == Thrust.Reverse;
                if (enginesOn)
                {
                    if (notPaused && thruster.heat < velocityPercent)
                        thruster.heat = Math.Min(thruster.heat + 3.6f * timeStep.FixedTime, velocityPercent + 0.06f); // warms up by game time, at most 0.06 past the ship's speed

                    if (engineState == MoveState.Warp)
                    {
                        thruster.Update(direction3d, thruster.heat, 0.004f, thrust0, thrust1);
                    }
                    else
                    {
                        if (thruster.heat > 0.6f)
                            thruster.heat = 0.6f;
                        thruster.Update(direction3d, thruster.heat, 0.002f, thrust0, thrust1);
                    }
                }
                else
                {
                    if (notPaused)
                        thruster.heat = 0.01f;
                    thruster.Update(direction3d, 0.1f, 1.0f / 500.0f, thrust0, thrust1);
                }

                if (GlobalStats.EnableEngineTrails && exhaust && velocityPercent > 0.1f && notPaused && ReactorsWork && !ThrusterOut(i, shown, thrusterParts))
                {
                    // tscale is in world units, engine-trail effect width at scale=1 is 32 units
                    float thrustScale = thruster.Scale * shipScale / 32f;
                    float thrustPower = (thruster.heat * (Stats.Thrust / 32f)).Clamped(64, 320) * thrustScale;
                    EngineTrail.Update(Universe.Screen.Particles, thruster.WorldPos, direction3d, 
                                       thrustScale, thrustPower, thrust1, thrust2);
                }
            }
        }

        AudioHandle DeathSfx;

        void UpdateDying(FixedSimTime timeStep)
        {
            DestroyThrusters();

            DieTimer -= timeStep.FixedTime;
            if (DieTimer <= 1.9f && IsVisibleToPlayer && (DeathSfx == null || DeathSfx.IsStopped))
            {
                string cueName;
                if (SurfaceArea < 80) cueName = "sd_explosion_ship_warpdet_small";
                else if (SurfaceArea < 250) cueName = "sd_explosion_ship_warpdet_medium";
                else cueName = "sd_explosion_ship_warpdet_large";

                DeathSfx ??= new();
                DeathSfx.PlaySfxAsync(cueName, SoundEmitter);
            }
            if (DieTimer <= 0.0f)
            {
                ReallyDie = true;
                Die(LastDamagedBy, true);
                return;
            }

            // for a cool death effect, make the ship accelerate out of control; a ship crashing on a planet falls without thrust
            if (PlanetCrash == null)
            {
                SubLightAccelerate(100f);
                UpdateVelocityAndPosition(timeStep);
            }
            else
            {
                UpdateVelocityAndPosition(timeStep.FixedTime, default, isZeroAcc: true);
                PlanetCrash.Update(Universe.Screen.Particles, timeStep);
            }

            bool visible = IsVisibleToPlayer;
            bool visibleAndNotPaused = visible && timeStep.FixedTime > 0f;
            float scale = PlanetCrash?.Scale ?? 1;
            float scaledRadius = Radius * scale;

            uint lostNow = PartsOutdated ? UpdateLostParts(timeRuns: timeStep.FixedTime > 0f) : 0u;

            SceneObject so = ShipSO; // the UI thread may take it out meanwhile
            if (visibleAndNotPaused && so != null)
            {
                so.World = Matrix.CreateTranslation(new Vector3(ShipData.BaseHull.MeshOffset, 0f))
                         * Matrix.CreateScale(scale)
                         * Matrix.CreateRotationY(YRotation)
                         * Matrix.CreateRotationX(XRotation)
                         * Matrix.CreateRotationZ(Rotation)
                         * Matrix.CreateTranslation(new Vector3(Position, 0f));

                so.UpdateAnimation(timeStep.FixedTime);
                so.EmissiveScale = LightLevel(Universe.Screen?.CurrentSimTime ?? 0f);
                so.HullTint = Loyalty.HullTint;
                so.PartShown = PartShown;
                so.InsidesHeat = InsidesHeat;
                if (lostNow != 0u)
                    ThrowOffParts(lostNow, so);
            }

            if (visibleAndNotPaused && !IsMeteor)
            {
                var particles = Universe.Screen.Particles;
                int chance = Universe.Random.Int(0, 100);
                if (chance >= 99) // 1% chance
                {
                    Vector3 pos = (Position + particles.Random.Vector2D(scaledRadius*0.5f)).ToVec3();
                    ExplosionManager.AddExplosion(Universe.Screen, pos, Velocity, scaledRadius*0.5f, 2.5f, ExplosionType.Projectile);
                    particles.Flash.AddParticle(pos);
                }
                if (chance >= 50) // 50% chance
                {
                    Vector3 pos = (Position + particles.Random.Vector2D(scaledRadius*0.5f)).ToVec3();
                    particles.Lightning.AddParticle(pos, Velocity.ToVec3(), 0.5f*scale, Color.White);
                }
            }

            YRotation += DieRotation.X * timeStep.FixedTime;
            XRotation += DieRotation.Y * timeStep.FixedTime;
            Rotation  += DieRotation.Z * timeStep.FixedTime;
            Rotation = Rotation.AsNormalizedRadians(); // [0; +2PI]

            // Spawn some junk when tumbling and the game is not paused
            if (visibleAndNotPaused && !IsMeteor && Loyalty.Random.RollDice(10)) // X % chance
            {
                Vector2 pos = Position.GenerateRandomPointOnCircle(scaledRadius / 20, Loyalty.Random);
                SpaceJunk.SpawnJunk(Universe, 1, pos, Velocity * scale, this,
                                    maxSize: scaledRadius * 0.1f, ignite: true);
            }

            SoundEmitter.Position = new Vector3(Position, 0);

            bool partsLost = PartShown != null;
            for (int i = 0; i < ModuleSlotList.Length; i++)
            {
                ShipModule m = ModuleSlotList[i];
                m.UpdateWhileDying(timeStep, scale, visible && !(partsLost && UnderLostPart(m)));
            }
        }
    }
}