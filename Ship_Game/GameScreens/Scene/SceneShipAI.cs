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
        bool Started; // it has started a step the game knows (4100)
        public bool Parked { get; private set; } // it has none, so it stays where it spawned (4100)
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
            if (Finished || Parked)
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

            // a step the game does not know is passed over in the same frame (4099)
            while (Current == null)
            {
                if (State < 0 || State >= States.Length)
                {
                    // past its steps it is done, or parked where it spawned if it never started one it knows (4100)
                    Parked = !Started;
                    Finished = Started;
                    return;
                }
                Current = States[State]();
                if (Current == null)
                {
                    ++State;
                    continue;
                }
                Current.Initialize(ship);
                Started = true;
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
