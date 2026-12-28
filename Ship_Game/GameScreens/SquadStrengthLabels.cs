using SDUtils;

namespace Ship_Game
{
    public sealed class SquadStrengthLabels
    {
        const float RefreshSeconds = 0.5f;
        readonly Map<Troop, string> Labels = new();
        float Timer;

        public void Update(float elapsedTime)
        {
            Timer -= elapsedTime;
            if (Timer > 0f)
                return;
            Timer = RefreshSeconds;
            Labels.Clear();
        }

        public string Of(Troop troop)
        {
            if (!Labels.TryGetValue(troop, out string label))
                Labels[troop] = label = troop.Strength.String(1);
            return label;
        }
    }
}
