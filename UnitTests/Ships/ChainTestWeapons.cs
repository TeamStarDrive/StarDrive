using System.Reflection;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;

namespace UnitTests.Ships;

/// <summary>
/// The chain lightning weapons the tests fire, built from the vanilla LaserBeam template and registered
/// only while a test runs, so nothing test-only ships in game/Content.
/// TEST_ChainLightning: 40 damage, 4 pulses 0.25s apart, 2 chains of 3 jumps, 25% falloff, 600 jump range,
/// no crawl. TEST_ChainLightningGrow: the same with a 0.8s crawl to the target and 0.15s per jump.
/// </summary>
public static class ChainTestWeapons
{
    public const string Chain = "TEST_ChainLightning";
    public const string Grow = "TEST_ChainLightningGrow";

    static Map<string, IWeaponTemplate> Weapons => (Map<string, IWeaponTemplate>)typeof(ResourceManager)
        .GetField("WeaponsDict", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null);

    static readonly Array<string> Variants = new();

    public static void Register()
    {
        Weapons[Chain] = Create(Chain, growTime: 0f, jumpGrowTime: 0f);
        Weapons[Grow] = Create(Grow, growTime: 0.8f, jumpGrowTime: 0.15f);
    }

    public static void Unregister()
    {
        Weapons.Remove(Chain);
        Weapons.Remove(Grow);
        foreach (string uid in Variants)
            Weapons.Remove(uid);
        Variants.Clear();
    }

    // a copy of TEST_ChainLightning with `change` made before it is initialized, registered as `uid` until Unregister
    public static string Variant(string uid, System.Action<WeaponTemplate> change)
    {
        WeaponTemplate t = Copy((WeaponTemplate)Weapons[Chain]);
        t.UID = t.Name = uid;
        t.BeamDuration = 0f;
        change(t);
        t.InitializeTemplate();
        Weapons[uid] = t;
        Variants.Add(uid);
        return uid;
    }

    public static WeaponTemplate Copy(WeaponTemplate t)
        => (WeaponTemplate)typeof(object).GetMethod("MemberwiseClone", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(t, null);

    static WeaponTemplate Create(string uid, float growTime, float jumpGrowTime)
    {
        var laser = (WeaponTemplate)ResourceManager.GetWeaponTemplate("LaserBeam");
        WeaponTemplate t = Copy(laser);
        t.UID = uid;
        t.Name = uid;
        t.FireDelay = 2f;
        t.BaseRange = 3000f;
        t.PowerRequiredToFire = 0f;
        t.BeamTexture = "beam_blue";
        t.DamageAmount = 40f;
        t.BeamThickness = 12;
        t.BeamPowerCostPerSecond = 100;
        t.BeamDuration = 0f;
        t.Tag_Energy = true;
        t.ChainLightning = true;
        t.ChainPulses = 4;
        t.ChainPulseInterval = 0.25f;
        t.ChainsPerPulse = 2;
        t.ChainJumps = 3;
        t.ChainFalloff = 25f;
        t.ChainJumpRange = 600f;
        t.ChainColor = "150,190,255";
        t.ChainGrowTime = growTime;
        t.ChainJumpGrowTime = jumpGrowTime;
        t.InitializeTemplate();
        return t;
    }
}
