using Ship_Game.Data.Serialization;

namespace Ship_Game
{
    [StarDataType]
    public sealed class TroopMount
    {
        [StarData] public string Weapon;
        [StarData] public float Cooldown;
        [StarData] public int SalvoLeft;
        [StarData] public TroopUnit Target;
        [StarData] public bool TargetsBuilding;

        public void ClearTarget()
        {
            Target = null;
            TargetsBuilding = false;
        }
    }
}
