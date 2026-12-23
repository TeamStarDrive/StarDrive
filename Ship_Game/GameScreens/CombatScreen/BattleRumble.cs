using System;

namespace Ship_Game
{
    public sealed class BattleRumble
    {
        public static readonly string[] Cues = { "sd_ground_rumble_near", "sd_ground_rumble_muffled", "sd_ground_rumble_far" };
        public static readonly float[] LeastGaps = { 15f, 9f, 7f };
        public static readonly float[] MostGaps = { 30f, 18f, 14f };
        public const float AnyGap = 2f;
        public const float FirstDelay = 2f;

        readonly Random Random;
        readonly double[] Due = new double[3];
        double Last = double.NegativeInfinity;
        bool Running;

        public BattleRumble(Random random)
        {
            Random = random;
        }

        public string Update(bool fighting, double clock)
        {
            if (!fighting)
            {
                Running = false;
                return null;
            }
            if (!Running)
            {
                Running = true;
                for (int i = 0; i < Due.Length; ++i)
                    Due[i] = clock + FirstDelay + Spread(i);
            }

            int next = 0;
            for (int i = 1; i < Due.Length; ++i)
                if (Due[i] < Due[next])
                    next = i;
            if (Due[next] > clock || clock - Last < AnyGap)
                return null;

            Last = clock;
            Due[next] = clock + LeastGaps[next] + Spread(next);
            return Cues[next];
        }

        double Spread(int kind) => Random.NextDouble() * (MostGaps[kind] - LeastGaps[kind]);
    }
}
