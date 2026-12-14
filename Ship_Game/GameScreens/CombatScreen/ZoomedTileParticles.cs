using System;
using Ship_Game.Data;
using Ship_Game.Graphics.Particles;

namespace Ship_Game
{
    public sealed class ZoomedTileParticles : IDisposable
    {
        public const double LongestGap = 0.25;
        public const double Forgetting = 30.0;
        const string SmokePool = "GroundSmoke";
        const string DustPool = "GroundDust";

        public readonly ParticleManager Manager;
        double Clock;

        public ZoomedTileParticles(GameContentManager content)
        {
            Manager = new ParticleManager(content);
        }

        public IParticle Smoke => Manager.GetParticleOrNull(SmokePool) ?? Manager.ExplosionSmoke;
        public IParticle Dust => Manager.GetParticleOrNull(DustPool) ?? Manager.ExplosionSmoke;

        public void Advance(double elapsed)
        {
            Clock += elapsed > LongestGap ? Forgetting : Math.Max(elapsed, 0.0);
            Manager.Update((float)Clock);
        }

        public void Dispose()
        {
            Manager.Dispose();
        }
    }
}
