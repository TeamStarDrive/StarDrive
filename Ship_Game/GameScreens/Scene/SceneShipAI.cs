using System;
using Ship_Game.GameScreens.MainMenu;

namespace Ship_Game.GameScreens.Scene
{
    public interface ISceneShipAI
    {
        Func<SceneAction>[] States { get; }
        SceneShipAI GetClone(float startDelay);
    }

    public class SceneShipAI : ISceneShipAI
    {
        public Func<SceneAction>[] States { get; }
        SceneAction Current;
        int State;
        float Delay; // seconds out of sight before its first state (4094)
        public bool Finished { get; private set; }
        public float ThrusterHeat { get; private set; }
        public float ThrusterLength { get; private set; } = 1f;
        public float ThrusterScale { get; private set; } = 1f;

        public SceneShipAI(params Func<SceneAction>[] states)
        {
            States = states;
        }

        public SceneShipAI GetClone(float startDelay)
        {
            return new SceneShipAI(States) { Delay = startDelay };
        }

        public void Update(SceneObj ship, FixedSimTime timeStep)
        {
            if (Finished)
                return;

            // it waits in deep space, then starts from its spawn place (4094)
            if (Delay > 0f)
            {
                Delay -= timeStep.FixedTime;
                ThrusterHeat = 0f;
                if (Delay > 0f)
                {
                    ship.Position = IdlingInDeepSpace.DeepSpace;
                    return;
                }
                ship.Position = ship.Spawn.Position;
                ship.Rotation = ship.Spawn.Rotation;
                ship.BankDegrees = 0f;
            }

            if (Current == null)
            {
                Current = States[State]();
                Current.Initialize(ship);
            }

            bool done = Current.Update(timeStep);
            ThrusterHeat = Current.ThrusterHeat;
            ThrusterLength = Current.ThrusterLength;
            ThrusterScale = Current.ThrusterScale;
            if (done)
            {
                if (Current is GoToState goTo)
                {
                    State = goTo.State;
                }
                else
                {
                    ++State;
                }
                Current = null;

                // if out of bounds, then we're done
                if (State >= States.Length)
                {
                    Finished = true;
                }
            }
        }

        public void Draw()
        {
            if (Finished)
                return;
            Current?.Draw();
        }
    }
}
