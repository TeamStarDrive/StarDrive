using System;
using System.Runtime.CompilerServices;
using System.Xml.Serialization;
using SDGraphics;
using SDUtils;
using Ship_Game.Ships;

namespace Ship_Game.Gameplay
{
    // Mutable view of WeaponTemplate
    // This should not be used outside of WeaponTemplates manager
    [XmlType(TypeName = "Weapon")] // for Weapons/*.xml compatibility
    public class WeaponTemplate : IWeaponTemplate
    {
        // This is the WeaponTemplate UID string
        public string UID { get; set; }

        public string DebugSourceFile;

        public override string ToString() => $"WeaponTemplate Type={WeaponType} UID={UID} Name={Name}";

        // Active Tag Bits for this WeaponTemplate
        WeaponTag TagBits;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void Tag(WeaponTag tag, bool value) => TagBits = value ? TagBits|tag : TagBits & ~tag;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        bool Tag(WeaponTag tag) => (TagBits & tag) != 0;

        public static readonly WeaponTag[] TagValues = (WeaponTag[])typeof(WeaponTag).GetEnumValues();

        [XmlIgnore] public WeaponTag[] ActiveWeaponTags { get; set; }

        // @note These are initialized from XML during serialization
        public bool Tag_Kinetic   { get => Tag(WeaponTag.Kinetic);   set => Tag(WeaponTag.Kinetic, value);   }
        public bool Tag_Energy    { get => Tag(WeaponTag.Energy);    set => Tag(WeaponTag.Energy, value);    }
        public bool Tag_Guided    { get => Tag(WeaponTag.Guided);    set => Tag(WeaponTag.Guided, value);    }
        public bool Tag_Missile   { get => Tag(WeaponTag.Missile);   set => Tag(WeaponTag.Missile, value);   }
        public bool Tag_Plasma    { get => Tag(WeaponTag.Plasma);    set => Tag(WeaponTag.Plasma, value);    }
        public bool Tag_Beam      { get => Tag(WeaponTag.Beam);      set => Tag(WeaponTag.Beam, value);      }
        public bool Tag_Intercept { get => Tag(WeaponTag.Intercept); set => Tag(WeaponTag.Intercept, value); }
        public bool Tag_Bomb      { get => Tag(WeaponTag.Bomb);      set => Tag(WeaponTag.Bomb, value);      }
        public bool Tag_Torpedo   { get => Tag(WeaponTag.Torpedo);   set => Tag(WeaponTag.Torpedo, value);   }
        public bool Tag_Cannon    { get => Tag(WeaponTag.Cannon);    set => Tag(WeaponTag.Cannon, value);    }
        public bool Tag_PD        { get => Tag(WeaponTag.PD);        set => Tag(WeaponTag.PD, value);        }
        public bool Tag_Ground    { get => Tag(WeaponTag.Ground);    set => Tag(WeaponTag.Ground, value);    }

        public float HitPoints { get; set; }
        public bool IsBeam { get; set; }
        public bool TruePD { get; set; }
        public float EffectVsArmor { get; set; } = 1f;
        public float EffectVsShields { get; set; } = 1f;
        public float TroopDamageChance { get; set; }
        public float TractorDamage { get; set; }
        public float BombPopulationKillPerHit { get; set; }
        public int BombTroopDamageMin { get; set; }
        public int BombTroopDamageMax { get; set; }
        public int BombHardDamageMin { get; set; }
        public int BombHardDamageMax { get; set; }
        public string HardCodedAction { get; set; }
        public float RepulsionDamage { get; set; }
        public float EMPDamage { get; set; }
        public float ShieldPenChance { get; set; }
        public float HitChance { get; set; }
        public float CritChance { get; set; }
        public int NameIndex { get; set; }
        public GroundTarget GroundTarget { get; set; }
        [XmlElement("GroundMount")] public string GroundMountLetters { get; set; }
        [XmlIgnore] public GroundMount GroundMount { get; set; }
        [XmlElement("Hits")] public string HitsLetters { get; set; }
        [XmlIgnore] public GroundMount Hits { get; set; } = GroundMount.Any;
        public float GroundDamageSoft { get; set; }
        public float GroundDamageHard { get; set; }
        public float GroundEffectiveRange { get; set; }
        public float GroundMaxRange { get; set; }
        public int GroundArmorPiercing { get; set; }
        public float GroundCost { get; set; }
        public float GroundSpeed { get; set; }
        public float AirborneSpeed { get; set; } = float.NaN;
        public string GroundPicture { get; set; }
        public float PowerDamage { get; set; }
        public float SiphonDamage { get; set; }
        public int BeamThickness { get; set; }
        public float BeamDuration { get; set; }
        public int BeamPowerCostPerSecond { get; set; }
        public string BeamTexture { get; set; }
        public int Animated { get; set; }
        public int Frames { get; set; }
        public string AnimationPath { get; set; }
        public ExplosionType ExplosionType { get; set; } = ExplosionType.Projectile;
        public string DieCue { get; set; }
        public string ToggleSoundName { get; set; } = "";
        public string Light { get; set; }
        public bool IsTurret { get; set; }
        public bool IsMainGun { get; set; }
        public float OrdinanceRequiredToFire { get; set; }

        // This is the weapons base unaltered range. In addition to this, many bonuses could be applied.
        // Use GetActualRange() to the true range with bonuses
        [XmlElement(ElementName = "Range")]
        public float BaseRange { get; set; }

        public float DamageAmount { get; set; }
        public float ProjectileSpeed { get; set; }

        // The number of projectiles spawned from a single "shot".
        // Most commonly it is 1. AFAIK, only some FLAK cannons spawn buck-shots.
        public int ProjectileCount { get; set; } = 1;

        // for cannons that have ProjectileCount > 1, this spreads projectiles out in an arc
        // this spreading out has a very strict pattern
        [XmlElement(ElementName = "FireArc")]
        public int FireDispersionArc { get; set; }

        // this is the fire imprecision angle, direction spread is randomized [-FireCone,+FireCone]
        // the cannon simply has random variability in its shots
        [XmlElement(ElementName = "FireCone")]
        public int FireImprecisionAngle { get; set; }

        public string ProjectileTexturePath { get; set; }
        public string ModelPath { get; set; }
        public string WeaponType { get; set; }

        // Determines Hit, ShieldHit, Death and Trail effects from ParticleEffects.yaml
        public string WeaponHitEffect { get; set; }
        public string WeaponShieldHitEffect { get; set; }
        public string WeaponDeathEffect { get; set; }
        public string WeaponTrailEffect { get; set; }

        // The trail offset behind missile center
        public float TrailOffset { get; set; }

        public float FireDelay { get; set; }
        public float PowerRequiredToFire { get; set; }
        public float ExplosionRadius { get; set; } // If > 0 it means the projectile wil explode
        public string FireCueName { get; set; }
        public string MuzzleFlash { get; set; }
        public bool IsRepairDrone { get; set; }
        public bool FakeExplode { get; set; }
        public float ProjectileRadius { get; set; } = 4f;
        public string Name { get; set; }
        public byte LoopAnimation { get; set; }
        public float Scale { get; set; } = 1f;
        public float RotationRadsPerSecond { get; set; } = 2f;
        public string InFlightCue { get; set; } = "";
        public float ParticleDelay { get; set; }
        public float ECMResist { get; set; }
        public bool ExcludesFighters { get; set; }
        public bool ExcludesCorvettes { get; set; }
        public bool ExcludesCapitals { get; set; }
        public bool ExcludesStations { get; set; }
        public bool TerminalPhaseAttack { get; set; }
        public float TerminalPhaseDistance { get; set; }
        public float TerminalPhaseSpeedMod { get; set; } = 2f;
        public float DelayedIgnition { get; set; }
        public float MirvSeparationDistance { get; set; }
        public string MirvWeapon { get; set; }
        public int ArmorPen { get; set; }
        public float OffPowerMod { get; set; } = 1f;
        public float FertilityDamage { get; set; }
        public bool RangeVariance { get; set; }
        public float ExplosionRadiusVisual { get; set; } = 4.5f;
        public bool UseVisibleMesh { get; set; }
        public bool PlaySoundOncePerSalvo { get; set; } // @todo DEPRECATED
        public int SalvoSoundInterval { get; set; } = 1; // play sound effect every N salvos

        // STAT Generated automatically after all weapons are loaded
        [XmlIgnore] public float DamagePerSecond { get; private set; }

        // Number of salvos that will be sequentially spawned.
        // For example, Vulcan Cannon fires a salvo of 20
        public int SalvoCount { get; set; } = 1;

        // This is the total salvo duration
        // TimeBetweenShots = SalvoTimer / SalvoCount;
        [XmlElement(ElementName = "SalvoTimer")]
        public float SalvoDuration { get; set; }


        [XmlIgnore]
        public float NetFireDelay => IsBeam ? FireDelay+BeamDuration : FireDelay+SalvoDuration;

        [XmlIgnore]
        public float AverageOrdnanceUsagePerSecond => OrdinanceRequiredToFire * ProjectileCount * SalvoCount / NetFireDelay;

        [XmlIgnore]
        public float TotalOrdnanceUsagePerFire => OrdinanceRequiredToFire * ProjectileCount * SalvoCount;

        [XmlIgnore]
        public bool Explodes => ExplosionRadius > 0;

        [XmlIgnore] // only usage during fire, not power maintenance
        public float PowerFireUsagePerSecond => (BeamPowerCostPerSecond * BeamDuration + PowerRequiredToFire * ProjectileCount * SalvoCount) / NetFireDelay;

        [XmlIgnore]
        public bool IsMirv => MirvWeapon.NotEmpty();

        public void InitializeTemplate()
        {
            ActiveWeaponTags = TagValues.Filter(tag => (TagBits & tag) != 0);

            BeamDuration = BeamDuration > 0 ? BeamDuration : 2f;
            FireDelay = Math.Max(0.016f, FireDelay);
            SalvoDuration = Math.Max(0, SalvoDuration);
            ExplosionRadiusVisual *= GlobalStats.Defaults.ExplosionVisualIncreaser;

            if (PlaySoundOncePerSalvo) // @note Backwards compatibility
                SalvoSoundInterval = 9999;

            if (Tag_Missile)
            {
                if (WeaponType.IsEmpty()) WeaponType = "Missile";
                else if (WeaponType != "Missile" && !UseVisibleMesh)
                {
                    Log.Warning($"Weapon '{UID}' has 'tag_missile' but Weapontype is '{WeaponType}' instead of missile. This Causes invisible projectiles.");
                }
            }

            DamagePerSecond = GetDamagePerSecond();
        }

        float GetDamagePerSecond()
        {
            IWeaponTemplate wOrMirv = this;
            if (IsMirv)
            {
                wOrMirv = ResourceManager.GetWeaponTemplateOrNull(MirvWeapon);
                if (wOrMirv == null)
                {
                    Log.Error($"Mirv weapon template {MirvWeapon} not found, using {UID}");
                    wOrMirv = this;
                }
            }

            // TODO: DamagePerSecondWithTechs repeats this with the empire's bonuses, though it counts no PowerDamage for a beam
            float dps;
            if (IsBeam)
            {
                float beamMultiplier = BeamDuration * 60f;
                float damage = DamageAmount != 0 ? DamageAmount : PowerDamage;
                dps = (damage * beamMultiplier) / NetFireDelay;
            }
            else
            {
                dps = (SalvoCount.LowerBound(1) / NetFireDelay)
                    * ProjectileCount
                    * wOrMirv.DamageAmount;

                if (wOrMirv != this)
                    dps *= wOrMirv.ProjectileCount.LowerBound(1);
            }
            return dps;
        }

        public static float ActualShieldPenChance(IWeaponTemplate weapon, EmpireData empire)
        {
            float chance = weapon.ShieldPenChance + empire.ShieldPenBonusChance * 100f;
            foreach (WeaponTag tag in weapon.ActiveWeaponTags)
                chance += empire.WeaponTags[tag].ShieldPenetration * 100f;
            return chance;
        }

        public static float PowerPerShot(IWeaponTemplate weapon) => weapon.PowerRequiredToFire * weapon.ProjectileCount;
        public static float OrdnancePerShot(IWeaponTemplate weapon) => weapon.OrdinanceRequiredToFire * weapon.ProjectileCount;

        public static float GetWeaponInaccuracyBase(float moduleArea, float overridePercent)
        {
            float powerMod;
            float moduleSize;

            if (overridePercent >= 0)
            {
                powerMod = 1 - overridePercent;
                moduleSize = 8 * 8 * 16 + 160;
            }
            else
            {
                powerMod = 1.2f;
                moduleSize = moduleArea * 16f + 160;
            }

            return (float)Math.Pow(moduleSize, powerMod);
        }

        public float CalculateOffense(ShipModule m)
        {
            return CalculateOffense(m, this);
        }

        public static float CalculateOffense(ShipModule m, IWeaponTemplate t)
        {
            float off = PayloadOffense(t, t, t.ProjectileCount);

            // Multiple warheads: every projectile releases them, so they come at this weapon's rate and over its reach
            if (t.IsMirv && ResourceManager.GetWeaponTemplate(t.MirvWeapon, out IWeaponTemplate warhead))
            {
                off *= 0.25f; // the carrier deals its own damage only if it hits something before it splits
                off += PayloadOffense(warhead, t, t.ProjectileCount * warhead.ProjectileCount)
                     * FlightFactor(warhead) * warhead.OffPowerMod;
            }

            if (m == null)
                return off * t.OffPowerMod;

            // FB: Kinetics which does also require more than minimal power to shoot is less effective
            off *= t.Tag_Kinetic && t.PowerRequiredToFire > 10 * m.Area ? 0.5f : 1f;

            // FB: Kinetics which does also require more than minimal power to maintain is less effective
            off *= t.Tag_Kinetic && m.PowerDraw > 2 * m.Area ? 0.5f : 1f;
            // FB: Turrets get some off
            off *= m.ModuleType == ShipModuleType.Turret ? 1.25f : 1f;

            // FB: Field of Fire is also important
            off *= (m.FieldOfFire / (RadMath.PI * 0.34f)).Clamped(1,4);

            // Doctor: If there are manual XML override modifiers to a weapon for manual balancing, apply them.
            return off * t.OffPowerMod;
        }

        // What `payload` deals, fired by `delivery`: the weapon itself, or the carrier of a MIRV warhead
        static float PayloadOffense(IWeaponTemplate payload, IWeaponTemplate delivery, int projectiles)
        {
            float off = 0f;
            float empAndPowerShare = 0f;
            float shotsPerSec = (1.0f / delivery.NetFireDelay);

            if (payload.IsBeam)
            {
                off += payload.DamageAmount * 60 * payload.BeamDuration * shotsPerSec;
                off += payload.TractorDamage * 30 * shotsPerSec;
                off += payload.PowerDamage * 45 * shotsPerSec;
                off += payload.RepulsionDamage * 45 * shotsPerSec;
                off += payload.SiphonDamage * 45 * shotsPerSec;
                off += payload.TroopDamageChance * shotsPerSec;
            }
            else
            {
                float empAndPower = payload.EMPDamage * delivery.SalvoCount * projectiles * shotsPerSec * 0.5f
                                  + payload.PowerDamage * delivery.SalvoCount * projectiles * shotsPerSec * 0.75f;
                off += payload.DamageAmount * delivery.SalvoCount * projectiles * shotsPerSec;
                off += empAndPower;
                if (off > 0f)
                    empAndPowerShare = empAndPower / off;
            }

            //Doctor: Guided weapons attract better offensive rating than unguided - more likely to hit
            off *= payload.Tag_Guided ? 2.5f : 1f;

            off *= 1 + payload.ArmorPen * 0.2f;
            // FB: simpler calcs for these.
            off *= payload.EffectVsArmor > 1 ? 1f + (payload.EffectVsArmor - 1f) * 0.5f : 1f;
            off *= payload.EffectVsArmor < 1 ? 1f - (1f - payload.EffectVsArmor) * 0.5f : 1f;
            off *= payload.EffectVsShields > 1 ? 1f + (payload.EffectVsShields - 1f) * 0.5f : 1f;
            off *= payload.EffectVsShields < 1 ? 1f - (1f - payload.EffectVsShields) * 0.5f : 1f;

            off *= payload.TruePD ? 0.2f : 1f;
            off *= delivery.ProjectileSpeed > 1 ? delivery.ProjectileSpeed / delivery.BaseRange : 1f;
            off *= FlightFactor(delivery);

            // FB: offense calcs for damage radius
            if (payload.ExplosionRadius > 16 && !payload.TruePD)
                off *= empAndPowerShare + (1f - empAndPowerShare) * payload.ExplosionRadius * 0.0625f;

            // FB: Added shield pen chance
            off *= 1 + payload.ShieldPenChance * 0.01f;

            if (payload.TerminalPhaseAttack)
            {
                if (payload.TerminalPhaseSpeedMod > 1)
                    off *= 1 + payload.TerminalPhaseDistance * payload.TerminalPhaseSpeedMod * 0.00002f;
                else
                    off *= payload.TerminalPhaseSpeedMod * 0.5f;
            }

            // FB: Added correct exclusion offense calcs
            float exclusionMultiplier = 1;
            if (delivery.ExcludesFighters)  exclusionMultiplier -= 0.15f;
            if (delivery.ExcludesCorvettes) exclusionMultiplier -= 0.15f;
            if (delivery.ExcludesCapitals)  exclusionMultiplier -= 0.45f;
            if (delivery.ExcludesStations)  exclusionMultiplier -= 0.25f;
            off *= exclusionMultiplier;

            // Imprecision gets worse when range gets higher
            off *= !delivery.Tag_Guided ? (1 - delivery.FireImprecisionAngle * 0.01f * (delivery.BaseRange * 0.0005f)).LowerBound(0.1f) : 1f;

            // FB: Range margins are less steep for missiles (with speed/range above: unguided ~ range, guided ~ its square root)
            float reach = delivery.BaseRange * 0.00025f;
            off *= !delivery.Tag_Guided ? reach * reach : reach * (float)Math.Sqrt(reach);
            return off;
        }

        // How well a projectile gets through its flight: interception, its hit points and a delayed ignition
        static float FlightFactor(IWeaponTemplate w)
        {
            float factor = w.Tag_Intercept && (w.Tag_Missile || w.Tag_Torpedo) ? 0.8f : 1f;

            // FB: Missiles which can be intercepted might get str modifiers
            factor *= w.Tag_Intercept && w.RotationRadsPerSecond > 1 ? 1 + w.HitPoints * 0.02f / w.ProjectileRadius.LowerBound(2) : 1;

            if (w.DelayedIgnition.Greater(0))
                factor *= 1 - (w.DelayedIgnition * 0.1f).UpperBound(0.95f);
            return factor;
        }

        // modify damage amount utilizing tech bonus. Currently this is only ordnance bonus.
        public static float GetDamageWithBonuses(Ship owner, IWeaponTemplate t)
        {
            float damageAmount = t.DamageAmount;
            if (owner?.Loyalty.data != null && t.OrdinanceRequiredToFire > 0)
                damageAmount += damageAmount * owner.Loyalty.data.OrdnanceEffectivenessBonus;

            if (owner?.Level > 0)
                damageAmount += damageAmount * owner.Level * 0.05f;

            return damageAmount;
        }

        // a planet's shot: its owner's ordnance bonus, with no crew to add levels
        public static float DamageWithOrdnanceBonus(EmpireData empire, IWeaponTemplate t)
        {
            float damageAmount = t.DamageAmount;
            if (t.OrdinanceRequiredToFire > 0)
                damageAmount += damageAmount * empire.OrdnanceEffectivenessBonus;
            return damageAmount;
        }

        // what one projectile or beam tick deals with the empire's weapon technologies, before crew levels, as combat applies them
        public static float DamageWithTechs(IWeaponTemplate w, EmpireData empire) => WithDamageTechs(w, empire, w.DamageAmount);

        static float WithDamageTechs(IWeaponTemplate w, EmpireData empire, float damage)
        {
            if (w.OrdinanceRequiredToFire > 0f)
                damage += damage * empire.OrdnanceEffectivenessBonus;
            for (int i = 0; i < w.ActiveWeaponTags.Length; ++i)
                damage += damage * empire.GetStatBonusForWeaponTag(WeaponStat.Damage, w.ActiveWeaponTags[i]);
            return damage;
        }

        // damage per second at full rate of fire with the empire's weapon technologies, counting salvos, projectiles and warheads
        public static float DamagePerSecondWithTechs(IWeaponTemplate w, EmpireData empire)
        {
            IWeaponTemplate wOrMirv = w.IsMirv ? ResourceManager.GetWeaponTemplateOrNull(w.MirvWeapon) ?? w : w;
            float damage = DamageWithTechs(wOrMirv, empire);
            if (w.IsBeam)
                return damage * w.BeamDuration * 60f / w.NetFireDelay;

            float dps = w.SalvoCount.LowerBound(1) / w.NetFireDelay * w.ProjectileCount * damage;
            if (wOrMirv != w)
                dps *= wOrMirv.ProjectileCount.LowerBound(1);
            return dps;
        }

        public static float GroundDamage(IWeaponTemplate w, bool hard) => hard ? w.GroundDamageHard : w.GroundDamageSoft;

        public static bool DealsGroundDamage(IWeaponTemplate w) => w.GroundDamageSoft > 0f || w.GroundDamageHard > 0f;

        public static float GroundDamageWithTechs(IWeaponTemplate w, EmpireData empire, bool hard)
            => WithDamageTechs(w, empire, GroundDamage(w, hard));

        public static float GroundDamagePerSecondWithTechs(IWeaponTemplate w, EmpireData empire, bool hard)
            => GroundDamagePerSecondOf(w, GroundDamageWithTechs(w, empire, hard));

        public static float GroundDamagePerSecond(IWeaponTemplate w, bool hard) => GroundDamagePerSecondOf(w, GroundDamage(w, hard));

        public static float GroundDamagePerSecond(IWeaponTemplate w, EmpireData empire, bool hard)
            => empire != null ? GroundDamagePerSecondWithTechs(w, empire, hard) : GroundDamagePerSecond(w, hard);

        public static float GroundMeanDamagePerSecond(IWeaponTemplate w, EmpireData empire)
            => (GroundDamagePerSecond(w, empire, hard: false) + GroundDamagePerSecond(w, empire, hard: true)) / 2f;

        public static string SoftHardText(float soft, float hard, int decimals) => $"{soft.String(decimals)} / {hard.String(decimals)}";

        public static float GroundSpeedOn(IWeaponTemplate w, bool airborne)
            => airborne && !float.IsNaN(w.AirborneSpeed) ? w.AirborneSpeed : w.GroundSpeed;

        public static string GroundDamageText(IWeaponTemplate w) => SoftHardText(w.GroundDamageSoft, w.GroundDamageHard, 2);

        static float GroundDamagePerSecondOf(IWeaponTemplate w, float damage)
        {
            float seconds = w.IsBeam ? w.BeamDuration : 1f;
            return damage * seconds * w.HitChance / 100f * GroundShotsPerFiring(w) / GroundFiringCycle(w);
        }

        public static int GroundShotsPerFiring(IWeaponTemplate w) => w.IsBeam ? w.ProjectileCount : w.SalvoCount * w.ProjectileCount;

        public static float GroundFiringCycle(IWeaponTemplate w) => GroundFiringCycle(w, 1f);

        public static float GroundFiringCycle(IWeaponTemplate w, float delayFactor)
            => w.FireDelay * delayFactor + (w.IsBeam ? w.BeamDuration : w.SalvoDuration);

        public static string GroundRangeText(IWeaponTemplate w)
            => w.GroundMaxRange > w.GroundEffectiveRange ? $"{w.GroundEffectiveRange.String()}-{w.GroundMaxRange.String()}"
                                                         : w.GroundEffectiveRange.String();

        public static string GroundDisplayName(IWeaponTemplate w)
        {
            return w.NameIndex > 0 && Localizer.Contains(w.NameIndex) ? Localizer.Token(w.NameIndex) : w.UID;
        }

        public static float GetActualRange(Empire owner, IWeaponTemplate t)
        {
            float range = t.BaseRange;

            // apply extra range bonus based on weapon tag type:
            for (int i = 0; i < t.ActiveWeaponTags.Length; ++i)
            {
                WeaponTagModifier mod = owner.data.WeaponTags[t.ActiveWeaponTags[i]];
                range += mod.Range * t.BaseRange;
            }
            return range;
        }
    }
}
