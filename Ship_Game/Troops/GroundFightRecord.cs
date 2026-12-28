using System;
using SDUtils;

namespace Ship_Game
{
    public struct EmpireFightSample
    {
        public float Strength;
        public float HP;
        public int Units;
        public int Squads;
        public bool Defends;
    }

    public struct GroundFightSample
    {
        public float Time;
        public float BuildingStrength;
        public int Buildings;
        public EmpireFightSample[] Empires;

        public readonly float DefenderStrength => Sum(defends: true, e => e.Strength);
        public readonly float AttackerStrength => Sum(defends: false, e => e.Strength);
        public readonly float DefenderHP => Sum(defends: true, e => e.HP);
        public readonly float AttackerHP => Sum(defends: false, e => e.HP);
        public readonly int DefenderUnits => (int)Sum(defends: true, e => e.Units);
        public readonly int AttackerUnits => (int)Sum(defends: false, e => e.Units);
        public readonly int DefenderSquads => (int)Sum(defends: true, e => e.Squads);
        public readonly int AttackerSquads => (int)Sum(defends: false, e => e.Squads);

        readonly float Sum(bool defends, Func<EmpireFightSample, float> value)
        {
            float sum = 0f;
            if (Empires != null)
                for (int i = 0; i < Empires.Length; ++i)
                    if (Empires[i].Defends == defends)
                        sum += value(Empires[i]);
            return sum;
        }
    }

    public sealed class GroundFightRecord
    {
        public const int MostSamples = 300;
        public const float FirstInterval = 1f;

        public sealed class Snapshot
        {
            public readonly GroundFightSample[] Samples;
            public readonly int Count;
            public readonly Empire[] Empires;
            public readonly float Seconds;
            public readonly bool Ended;

            public Snapshot(GroundFightSample[] samples, int count, Empire[] empires, float seconds, bool ended)
            {
                Samples = samples;
                Count = count;
                Empires = empires;
                Seconds = seconds;
                Ended = ended;
            }

            public GroundFightSample Last => Samples[Count - 1];
        }

        GroundFightSample[] Samples = new GroundFightSample[MostSamples];
        Empire[] Empires = Array.Empty<Empire>();
        int Count;
        float Seconds;
        float Interval = FirstInterval;
        float NextSampleAt;
        bool Ended;
        volatile Snapshot Published;

        public Snapshot Shown => Published;
        public float SampleInterval => Interval;

        public static GroundFightRecord Start(Planet planet)
        {
            var record = new GroundFightRecord();
            if (planet.Owner != null)
                record.Empires = new[] { planet.Owner };
            record.Take(planet);
            return record;
        }

        public void Advance(Planet planet, float dt)
        {
            if (Ended)
                return;
            Seconds += dt;
            if (Seconds >= NextSampleAt)
                Take(planet);
        }

        public void End(Planet planet)
        {
            if (Ended)
                return;
            if (Seconds <= Samples[Count - 1].Time)
            {
                var kept = new GroundFightSample[MostSamples];
                Array.Copy(Samples, kept, Count - 1);
                Samples = kept;
                --Count;
            }
            Ended = true;
            Take(planet);
        }

        void Take(Planet planet)
        {
            if (Count == MostSamples)
                Halve();
            Samples[Count++] = Measure(planet);
            NextSampleAt = Seconds + Interval;
            Publish();
        }

        void Publish() => Published = new(Samples, Count, Empires, Seconds, Ended);

        void Halve()
        {
            var kept = new GroundFightSample[MostSamples];
            int count = 0;
            for (int i = 0; i < Count; i += 2)
                kept[count++] = Samples[i];
            Samples = kept;
            Count = count;
            Interval *= 2f;
        }

        int IndexOf(Empire empire)
        {
            for (int i = 0; i < Empires.Length; ++i)
                if (Empires[i] == empire)
                    return i;
            var more = new Empire[Empires.Length + 1];
            Array.Copy(Empires, more, Empires.Length);
            more[Empires.Length] = empire;
            Empires = more;
            return Empires.Length - 1;
        }

        GroundFightSample Measure(Planet planet)
        {
            var sample = new GroundFightSample { Time = Seconds };
            Array<Troop> troops = planet.Troops.FieldTroops;
            for (int i = 0; i < troops.Count; ++i)
            {
                Troop troop = troops[i];
                if (troop.Units != null && !troop.IsDead)
                    IndexOf(troop.Loyalty);
            }

            sample.Empires = new EmpireFightSample[Empires.Length];
            for (int i = 0; i < Empires.Length; ++i)
                sample.Empires[i].Defends = GroundFight.OnOwnersSide(Empires[i], planet);

            for (int i = 0; i < troops.Count; ++i)
            {
                Troop troop = troops[i];
                if (troop.Units == null || troop.IsDead)
                    continue;
                ref EmpireFightSample e = ref sample.Empires[IndexOf(troop.Loyalty)];
                e.Strength += troop.Strength;
                e.HP += troop.HP;
                e.Units += troop.LivingUnits;
                ++e.Squads;
            }

            if (planet.Owner != null)
            {
                ReadOnlySpan<Building> buildings = planet.Buildings;
                for (int i = 0; i < buildings.Length; ++i)
                {
                    Building b = buildings[i];
                    if (!GroundFight.StandsInFight(b))
                        continue;
                    sample.BuildingStrength += b.GroundStrength(planet);
                    ++sample.Buildings;
                }
            }
            return sample;
        }
    }
}
