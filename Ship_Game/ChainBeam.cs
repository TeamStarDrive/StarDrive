using System;
using System.Buffers;
using Ship_Game.Data.Serialization;
using Ship_Game.Gameplay;
using Ship_Game.Ships;
using Ship_Game.Spatial;
using Ship_Game.Universe;
using SDGraphics;
using SDUtils;
using Vector2 = SDGraphics.Vector2;

namespace Ship_Game
{
    /// <summary>
    /// CHAIN LIGHTNING: the bolt of a weapon with ChainLightning set. It locks on its first target and holds
    /// for the shot. It does no damage by touching things like a normal beam; instead:
    ///   - the bolt's tip first crawls from the weapon to the target over ChainGrowTime: nothing is hit before
    ///     it arrives. Then it pulses ChainPulses times, ChainPulseInterval apart;
    ///   - every pulse strikes the first target for the weapon's full damage and sends ChainsPerPulse chains
    ///     out from it, each jumping up to ChainJumps times to the nearest enemy ship not yet hit in this pulse
    ///     within ChainJumpRange. The targets are picked once, at the pulse. Each jump crawls to its target
    ///     in ChainJumpGrowTime, one after another along the chain, and strikes when it ARRIVES. Each jump
    ///     strikes for the same damage, unless the weapon sets ChainFalloff (each jump loses that %);
    ///   - a shot lasts ChainGrowTime + pulses x interval + jumps x ChainJumpGrowTime (WeaponTemplate).
    /// Every hit goes through the normal module damage rules (shields, armour, resistances).
    ///
    /// Performance: targets are picked once per pulse, never per frame. Pulses and arriving jumps fall due in
    /// the parallel projectile update but strike later on the sim thread (UniverseObjectManager.FireChainPulses),
    /// so the damage never races other threads. Nothing is allocated per pulse: the nearby search uses a
    /// per-thread buffer, and the hit list, the arcs kept for drawing and the jumps still on their way live in
    /// pooled arrays. The jumps of one pulse are capped per weapon (WeaponTemplate.MaxChainHopsPerPulse) and per
    /// empire per second (Globals MaxChainHitsPerSecond); the first target is always hit.
    /// </summary>
    [StarDataType]
    public sealed class ChainBeam : Beam
    {
        [StarData] int PulsesLeftVal;  // pulses still to fire this shot
        [StarData] float PulseTimer;   // seconds to the next pulse; the first waits for the tip to arrive
        [StarData] double FireTimeVal; // when the shot was fired (UniverseState.SimSeconds): the tip crawls from then
        int PulsesDue;                 // pulses fallen due this step, fired by FireDuePulses
        bool Queued;                   // queued this step for FireDuePulses

        public int PulsesLeft => PulsesLeftVal;
        public double FireTime => FireTimeVal;

        // when the latest pulse fired (UniverseState.SimSeconds), so its jumps can grow out from that moment
        public double LastPulseTime { get; private set; }

        // the pulse whose impact strike particles were last spawned; render thread only (ChainLightningRenderer)
        public double ImpactShownFor = -1;

        // the arcs of the latest pulse, kept for drawing until the next one: pooled, never resized
        public struct ChainArc
        {
            public Ship From;         // the ship the jump left from
            public Ship To;           // the ship it strikes
            public float Power;       // its share of full damage, for the bolt's thickness
            public double StartTime;  // when it starts to crawl from From (it arrives ChainJumpGrowTime later)
            public bool Sparked;      // its arrival sparks were spawned; render thread only
        }

        ChainArc[] ArcsBuffer;
        public int NumArcs { get; private set; }
        // read once into locals: the render thread draws these while the sim thread may end the bolt
        public ReadOnlySpan<ChainArc> Arcs
        {
            get
            {
                ChainArc[] arcs = ArcsBuffer;
                return arcs == null ? default : arcs.AsSpan(0, Math.Min(NumArcs, arcs.Length));
            }
        }

        // the render thread notes an arc's arrival sparks were spawned, so they are spawned once
        public void MarkArcSparked(int index)
        {
            ChainArc[] arcs = ArcsBuffer;
            if (arcs != null && (uint)index < (uint)Math.Min(NumArcs, arcs.Length))
                arcs[index].Sparked = true;
        }

        // a jump on its way: it strikes `To` for `Damage` at `HitTime`
        struct PendingHit
        {
            public Ship From, To;
            public float Damage;
            public double HitTime;
        }

        // jumps still on their way, from this pulse and the ones before it: pooled
        const int MaxPendingHits = 64;
        PendingHit[] Pending;
        int NumPending;
        double NextHitTime = double.MaxValue;
        public int JumpsOnTheirWay => NumPending;

        // ships already hit in the pulse being fired; pulses fire on the sim thread only, so one buffer serves all
        static readonly Ship[] PulseHits = new Ship[WeaponTemplate.MaxChainHopsPerPulse + 1];

        // the nearest ships one jump looks at; the nearest of these not yet hit is struck
        const int MaxJumpCandidates = 32;

        [StarDataConstructor] ChainBeam() {}

        public ChainBeam(int id, Weapon weapon, Vector2 source, Vector2 destination, GameObject target)
            : base(id, weapon, source, destination, target)
        {
            PulsesLeftVal = weapon.ChainPulses;
            PulseTimer = weapon.ChainGrowTime; // the first pulse waits for the tip to reach the target
            FireTimeVal = Universe.SimSeconds;
            DisableSpatialCollision = true;    // damage comes from pulses, not from the bolt touching things
            Infinite = true; // it ends when its pulses and jumps are done, not when its duration runs out
        }

        [StarDataDeserialized]
        public override void OnDeserialized(UniverseState us)
        {
            base.OnDeserialized(us);
            DisableSpatialCollision = true;
            Infinite = true;
            if (Weapon is { ChainLightning: false })
                PulsesLeftVal = 0; // the weapon is no longer chain lightning: the shot fires no more pulses
            // the clock restarts on load: the tip has come as far as it had, all the way once a pulse has fired
            if (Weapon != null)
            {
                float crawled = PulsesLeftVal < Weapon.ChainPulses ? Weapon.ChainGrowTime : Weapon.ChainGrowTime - PulseTimer;
                FireTimeVal = us.SimSeconds - Math.Max(0f, crawled);
            }
            LastPulseTime = double.MinValue; // no impact flare from a pulse before the save
        }

        // the ship it is locked on, while it may still strike it within the weapon's reach
        Ship LockedTarget()
        {
            Ship target = TargetShip;
            if (target == null || !Weapon.CanChainStrike(target, Loyalty))
                return null;
            return Source.InRadius(target.Position, Range + target.Radius) ? target : null;
        }

        public override void Update(FixedSimTime timeStep)
        {
            base.Update(timeStep); // power, emitter, warp and duration, as for any beam
            if (!Active)
                return;

            Ship target = LockedTarget();
            if (target == null) // the target is gone, out of reach or no longer an enemy: no more pulses
            {
                PulsesLeftVal = 0;
            }
            else // the bolt holds on its target, not at the end of its range
            {
                SetActualHitDestination((Target ?? target).Position);
                UpdatePosition();
                UpdateBeamMesh();
            }

            if (PulsesLeftVal == 0 && NumPending == 0) // every pulse fired and every jump arrived
            {
                Die(null, false);
                Duration = 0f;
                return;
            }

            if (timeStep.FixedTime <= 0f)
                return; // paused: no pulses

            PulseTimer -= timeStep.FixedTime;
            int due = 0;
            while (PulsesLeftVal - due > 0 && PulseTimer <= 0f)
            {
                ++due;
                PulseTimer += Weapon.ChainPulseInterval;
            }
            PulsesDue = due;

            // fired on the sim thread after collisions: due pulses, and jumps arriving now
            bool hitsDue = NumPending > 0 && Universe.SimSeconds >= NextHitTime;
            if ((due > 0 || hitsDue) && !Queued)
            {
                Queued = true;
                Universe.Objects.QueueChainPulse(this);
            }
        }

        // Called on the sim thread by UniverseObjectManager.FireChainPulses
        public void FireDuePulses()
        {
            Queued = false;
            double now = Universe.SimSeconds;
            StrikeArrivedJumps(now);
            for (; PulsesDue > 0; --PulsesDue)
            {
                Ship target = Active ? LockedTarget() : null;
                if (target == null)
                    break;
                Pulse(target, (Target ?? target).Position, now);
                --PulsesLeftVal;
            }
            PulsesDue = 0;
            StrikeArrivedJumps(now); // jumps that take no time strike at once
        }

        // One pulse: the first target takes full damage (the bolt is already on it), then each chain picks its
        // jumps, to the nearest enemy not yet hit in this pulse; each jump strikes when it arrives
        void Pulse(Ship target, Vector2 aimPos, double now)
        {
            NumArcs = 0;
            LastPulseTime = now;
            Strike(target, Source, aimPos, DamageAmount);

            int chains = Weapon.ChainsPerPulse, jumps = Weapon.ChainJumps;
            if (chains <= 0 || jumps <= 0 || Weapon.ChainJumpRange <= 0f)
                return;

            ArcsBuffer ??= ArrayPool<ChainArc>.Shared.Rent(WeaponTemplate.MaxChainHopsPerPulse);
            float keep = 1f - Weapon.ChainFalloff * 0.01f; // damage kept each jump
            float jumpTime = Weapon.ChainJumpGrowTime;
            int numHit = 0;
            PulseHits[numHit++] = target;

            for (int c = 0; c < chains; ++c)
            {
                Ship from = target;
                float damage = DamageAmount;
                for (int j = 0; j < jumps; ++j)
                {
                    damage *= keep;
                    if (damage <= 0f || NumArcs >= ArcsBuffer.Length || numHit >= PulseHits.Length)
                        break;
                    if (!Loyalty.HasChainHit(now))
                    {
                        Array.Clear(PulseHits, 0, numHit);
                        return; // this empire's chain budget is spent for now
                    }
                    Ship next = NearestNewEnemy(from.Position, numHit);
                    if (next == null)
                        break; // nobody left in reach: this chain ends

                    Loyalty.UseChainHit();
                    PulseHits[numHit++] = next;
                    double start = now + j * jumpTime; // each jump leaves when the one before it arrives
                    AddPendingHit(from, next, damage, start + jumpTime);
                    ArcsBuffer[NumArcs++] = new ChainArc { From = from, To = next, Power = damage / DamageAmount, StartTime = start };
                    from = next;
                }
            }
            Array.Clear(PulseHits, 0, numHit); // hold no ships past the pulse
        }

        void AddPendingHit(Ship from, Ship to, float damage, double hitTime)
        {
            Pending ??= ArrayPool<PendingHit>.Shared.Rent(MaxPendingHits);
            if (NumPending >= Pending.Length)
                StrikePending(0); // full: the oldest strikes now
            Pending[NumPending++] = new PendingHit { From = from, To = to, Damage = damage, HitTime = hitTime };
            NextHitTime = Math.Min(NextHitTime, hitTime);
        }

        // strikes every jump that has arrived by `now`
        void StrikeArrivedJumps(double now)
        {
            if (NumPending == 0 || now < NextHitTime)
                return;
            double next = double.MaxValue;
            for (int i = 0; i < NumPending; )
            {
                if (Pending[i].HitTime <= now)
                {
                    StrikePending(i); // moves the last one into i
                }
                else
                {
                    next = Math.Min(next, Pending[i].HitTime);
                    ++i;
                }
            }
            NextHitTime = next;
        }

        // the jump at `index` strikes now, if its target can still be struck, and leaves the list
        void StrikePending(int index)
        {
            PendingHit hit = Pending[index];
            Pending[index] = Pending[--NumPending];
            Pending[NumPending] = default;
            if (hit.To is { Active: true } && Weapon.CanChainStrike(hit.To, Loyalty))
            {
                Vector2 from = hit.From?.Position ?? hit.To.Position;
                Strike(hit.To, from, hit.To.Position, hit.Damage);
            }
        }

        int JumpNumHit; // the pulse's ships hit so far, for IsJumpCandidate
        SearchFilterFunc JumpFilter;

        // the spatial search sorts only its cells, not the ships in them, so the nearest is picked here
        Ship NearestNewEnemy(Vector2 pos, int numHit)
        {
            JumpNumHit = numHit;
            var opt = new SearchOptions(pos, Weapon.ChainJumpRange, GameObjectType.Ship)
            {
                MaxResults = MaxJumpCandidates,
                ExcludeLoyalty = Loyalty,
                FilterFunction = JumpFilter ??= IsJumpCandidate,
            };
            using SpatialManager.Found found = Universe.Spatial.FindNearbyBuffered(ref opt);
            Ship nearest = null;
            float nearestSqDist = float.MaxValue;
            for (int i = 0; i < found.Length; ++i)
            {
                var ship = (Ship)found[i];
                float sqDist = ship.Position.SqDist(pos);
                if (sqDist < nearestSqDist)
                {
                    nearest = ship;
                    nearestSqDist = sqDist;
                }
            }
            return nearest;
        }

        bool IsJumpCandidate(SpatialObjectBase go)
            => go is Ship ship && !PulseHits.ContainsRef(JumpNumHit, ship) && Weapon.CanChainStrike(ship, Loyalty);

        // Strikes `ship` along the line from `from` to `at`: the first shield or module on that line takes
        // the damage, through the normal damage rules. False if nothing could be struck.
        bool Strike(Ship ship, Vector2 from, Vector2 at, float damage)
        {
            ShipModule hit = ship.RayHitTestSingle(from, at, IgnoresShields) ?? ship.FindClosestModule(at);
            if (hit == null)
                return false;
            hit.Damage(this, damage);
            return true;
        }

        public override void Die(GameObject source, bool cleanupOnly)
        {
            base.Die(source, cleanupOnly);
            ReleaseBuffers();
        }

        protected override void Dispose(bool disposing)
        {
            ReleaseBuffers();
            base.Dispose(disposing);
        }

        // hands the pooled buffers back
        void ReleaseBuffers()
        {
            ChainArc[] arcs = ArcsBuffer;
            ArcsBuffer = null;
            NumArcs = 0;
            if (arcs != null)
                ArrayPool<ChainArc>.Shared.Return(arcs, clearArray: true);

            PendingHit[] pending = Pending;
            Pending = null;
            NumPending = 0;
            NextHitTime = double.MaxValue;
            if (pending != null)
                ArrayPool<PendingHit>.Shared.Return(pending, clearArray: true);
        }

        public override string ToString() => $"ChainBeam[{WeaponType}] Wep={Weapon?.Name} Pulses={PulsesLeftVal} Loy=[{Loyalty}]";
    }
}
