using System.Xml.Serialization;
using SDGraphics;
using SDUtils;

namespace Ship_Game
{
    public enum GearSlot
    {
        None,
        Armor,
        Equipment,
    }

    public sealed class GroundGear
    {
        public string UID;
        public int NameIndex;
        public GearSlot Slot;
        public GroundMount GroundMount;
        public int Armor;
        public int APResist;
        public float GroundSpeed;
        public float AirborneSpeed = float.NaN;
        public float ShieldPowerMax;
        public float ShieldRechargeRate;
        public float ShieldRechargeCombatRate;
        public float ShieldRechargeDelay;
        public float HealPerSecond;
        public bool Stabilized;
        public float HitChanceBonus;
        public float GroundCost;
        public string Picture;

        [XmlIgnore] public string DebugSourceFile;

        [XmlIgnore] public string DisplayName => NameIndex > 0 && Localizer.Contains(NameIndex) ? Localizer.Token(NameIndex) : UID;

        [XmlIgnore] public SubTexture PictureTexture => Picture.NotEmpty() ? ResourceManager.TextureOrNull(Picture) : null;

        public float SpeedOn(bool airborne) => airborne && !float.IsNaN(AirborneSpeed) ? AirborneSpeed : GroundSpeed;
        public bool Fits(Troop body) => body != null && GroundMount == (body.IsVehicle ? GroundMount.Vehicle : GroundMount.Infantry);

        public override string ToString() => $"GroundGear {UID} {Slot} {GroundMount}";
    }
}
