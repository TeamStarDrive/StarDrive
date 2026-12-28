using System.Xml.Serialization;
using SDGraphics;
using SDUtils;

namespace Ship_Game
{
    public sealed class GroundGear
    {
        public string UID;
        public int NameIndex;
        public int DescriptionIndex;
        public string Group;
        [XmlElement("GroundMount")] public string GroundMountLetters;
        [XmlIgnore] public GroundMount GroundMount;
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

        [XmlIgnore] public string Description => DescriptionIndex > 0 && Localizer.Contains(DescriptionIndex) ? Localizer.Token(DescriptionIndex) : "";

        [XmlIgnore] public SubTexture PictureTexture => Picture.NotEmpty() ? ResourceManager.TextureOrNull(Picture) : null;

        public const string ArmorGroup = "Armor";
        public const string ShieldGroup = "Shield";
        public const string HealingGroup = "Healing";

        public bool SameGroup(GroundGear other) => Group.NotEmpty() && other != null && other.Group == Group;
        public float SpeedOn(bool airborne) => airborne && !float.IsNaN(AirborneSpeed) ? AirborneSpeed : GroundSpeed;
        public bool Fits(Troop body) => body != null && (GroundMount & body.MountKind) != 0;

        public override string ToString() => $"GroundGear {UID} {Group} {GroundFight.GroundKindLetters(GroundMount)}";
    }
}
