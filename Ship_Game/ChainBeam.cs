using System;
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
    // The bolt of a chain lightning weapon, see docs/chain-lightning.md
    [StarDataType]
    public sealed class ChainBeam : Beam
    {
        [StarData] int PulsesLeftVal;
        [StarData] float PulseTimer;   // seconds to the next pulse
        [StarData] double FireTimeVal; // UniverseState.SimSeconds
        int PulsesDue;
        internal bool Queued;

        public int PulsesLeft => PulsesLeftVal;
        public double FireTime => FireTimeVal;
        public double LastPulseTime { get; private set; }

        internal double ImpactShownFor = -1; // draw thread only

        public struct ChainArc
        {
            public Ship From;
            public Ship To;
            public float Power;       // share of full damage
            public double StartTime;  // it arrives ChainJumpGrowTime later
            public bool Sparked;      // draw thread only
        }

        ChainArc[] ArcsBuffer;
        public int NumArcs { get; private set; }

        // read once: the draw thread reads these while the sim thread may end the bolt
        public ReadOnlySpan<ChainArc> Arcs
        {
            get
            {
                ChainArc[] arcs = ArcsBuffer;
                return arcs == null ? default : arcs.AsSpan(0, Math.Min(NumArcs, arcs.Length));
            }
        }

        internal void MarkArcSparked(int index)
        {
            ChainArc[] arcs = ArcsBuffer;
            if (arcs != null && (uint)index < (uint)Math.Min(NumArcs, arcs.Length))
                arcs[index].Sparked = true;
        }

        struct PendingHit
        {
            public Ship From, To;
            public float Damage;
            public double HitTime;
        }

        const int FirstPendingHits = WeaponTemplate.MaxChainHopsPerPulse * 2;
        PendingHit[] Pending;
        int NumPending;
        double NextHitTime = double.MaxValue;
        internal int JumpsOnTheirWay => NumPending;

        // pulses fire on the sim thread only, so one buffer serves every bolt
        static readonly Ship[] PulseHits = new Ship[WeaponTemplate.MaxChainHopsPerPulse + 1];

        const int MaxJumpCandidates = 32;

        [StarDataConstructor] ChainBeam() {}

        public ChainBeam(int id, Weapon weapon, Vector2 source, Vector2 destination, GameObject target)
            : base(id, weapon, source, destination, target)
        {
            PulsesLeftVal = weapon.ChainPulses;
            PulseTimer = weapon.ChainGrowTime;
            FireTimeVal = Universe.SimSeconds;
            DisableSpatialCollision = true; // its damage comes from pulses
            Infinite = true; // it ends when its pulses and jumps are done, not when its duration runs out
            Universe.Objects.HasChainBolts = true;
        }

        [StarDataDeserialized]
        public override void OnDeserialized(UniverseState us)
        {
            base.OnDeserialized(us);
            DisableSpatialCollision = true;
            Infinite = true;
            if (Weapon is { ChainLightning: false })
                PulsesLeftVal = 0;
            if (Weapon != null) // the clock restarts on load
            {
                float crawled = PulsesLeftVal < Weapon.ChainPulses ? Weapon.ChainGrowTime : Weapon.ChainGrowTime - PulseTimer;
                FireTimeVal = us.SimSeconds - Math.Max(0f, crawled);
            }
            LastPulseTime = double.MinValue;
        }

        Ship LockedTarget()
        {
            Ship target = TargetShip;
            if (target == null || !Weapon.CanChainStrike(target, Loyalty))
                return null;
            return Source.InRadius(target.Position, Range + target.Radius) ? target : null;
        }

        // its shooter let go of it: no more pulses, but the jumps on their way still land
        bool Released;

        protected override void GoOut()
        {
            PulsesLeftVal = 0;
            Released = true;
            if (NumPending == 0)
                base.GoOut();
        }

        public override void Update(FixedSimTime timeStep)
        {
            if (!Released)
                base.Update(timeStep);
            if (!Active)
                return;

            if (!Released)
            {
                Ship target = LockedTarget();
                if (target == null)
                {
                    PulsesLeftVal = 0;
                }
                else
                {
                    SetActualHitDestination((Target ?? target).Position);
                    UpdatePosition();
                }
            }

            if (PulsesLeftVal == 0 && NumPending == 0)
            {
                Die(null, false);
                Duration = 0f;
                return;
            }

            if (timeStep.FixedTime <= 0f)
                return;

            PulseTimer -= timeStep.FixedTime;
            int due = 0;
            while (PulsesLeftVal - due > 0 && PulseTimer <= 0f)
            {
                ++due;
                PulseTimer += Weapon.ChainPulseInterval;
            }
            PulsesDue = due;

            // they strike on the sim thread, after collisions
            bool hitsDue = NumPending > 0 && Universe.SimSeconds >= NextHitTime;
            if ((due > 0 || hitsDue) && !Queued)
            {
                Queued = true;
                Universe.Objects.QueueChainPulse(this);
            }
        }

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

        void Pulse(Ship target, Vector2 aimPos, double now)
        {
            NumArcs = 0;
            LastPulseTime = now;
            Strike(target, Source, aimPos, DamageAmount);

            int chains = Weapon.ChainsPerPulse, jumps = Weapon.ChainJumps;
            if (chains <= 0 || jumps <= 0 || Weapon.ChainJumpRange <= 0f)
                return;

            ArcsBuffer ??= new ChainArc[WeaponTemplate.MaxChainHopsPerPulse];
            float keep = 1f - Weapon.ChainFalloff * 0.01f;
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
                        return;
                    }
                    Ship next = NearestNewEnemy(from.Position, numHit);
                    if (next == null)
                        break;

                    Loyalty.UseChainHit();
                    PulseHits[numHit++] = next;
                    double start = now + j * jumpTime;
                    AddPendingHit(from, next, damage, start + jumpTime);
                    ArcsBuffer[NumArcs++] = new ChainArc { From = from, To = next, Power = damage / DamageAmount, StartTime = start };
                    from = next;
                }
            }
            Array.Clear(PulseHits, 0, numHit);
        }

        void AddPendingHit(Ship from, Ship to, float damage, double hitTime)
        {
            Pending ??= new PendingHit[FirstPendingHits];
            if (NumPending >= Pending.Length)
                Array.Resize(ref Pending, Pending.Length * 2);
            Pending[NumPending++] = new PendingHit { From = from, To = to, Damage = damage, HitTime = hitTime };
            NextHitTime = Math.Min(NextHitTime, hitTime);
        }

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

        int JumpNumHit;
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

        void Strike(Ship ship, Vector2 from, Vector2 at, float damage)
        {
            ShipModule hit = ship.RayHitTestSingle(from, at, IgnoresShields) ?? ship.FindClosestModule(at);
            if (hit == null)
                return;
            Vector2 walkFrom = hit.Position;
            if (!IgnoresShields && hit.ShieldsAreActive)
            {
                // a shield is struck at its bubble, not at its generator
                float entry = from.SegmentCircleEntry(at, hit.Position, hit.ShieldHitRadius);
                if (entry <= 1f)
                    walkFrom = from + (at - from) * entry;
            }
            hit.Damage(this, damage, out damage);
            if (damage <= 0f)
                return;
            float reach = ship.Radius + walkFrom.Distance(hit.Position);
            foreach (ShipModule next in ship.RayHitTestWalkModules(walkFrom, (at - from).Normalized(), reach, IgnoresShields))
            {
                next.Damage(this, damage, out damage);
                if (damage <= 0f)
                    return;
            }
        }

        // the arcs stay as they are: the draw thread may still be reading them this frame
        public override void Die(GameObject source, bool cleanupOnly)
        {
            lock (this)
            {
                base.Die(source, cleanupOnly);
                if (Pending != null)
                    Array.Clear(Pending, 0, NumPending);
                NumPending = 0;
                NextHitTime = double.MaxValue;
            }
        }

        public override string ToString() => $"ChainBeam[{WeaponType}] Wep={Weapon?.Name} Pulses={PulsesLeftVal} Loy=[{Loyalty}]";
    }
}
