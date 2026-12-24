using System.IO;
using System.Xml.Serialization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ship_Game;
using Ship_Game.Gameplay;
using Color = Microsoft.Xna.Framework.Color;
#pragma warning disable CA2213

namespace UnitTests.Ships;

/// <summary>
/// Chain lightning settings read from a weapon's XML (WeaponTemplate), with their bounds and cap.
/// </summary>
[TestClass]
public class ChainLightningTemplateTests : StarDriveTest
{
    public ChainLightningTemplateTests()
    {
        ChainTestWeapons.Register();
    }

    [TestCleanup]
    public override void Cleanup()
    {
        ChainTestWeapons.Unregister();
        base.Cleanup();
    }

    const string ChainXml = """
        <?xml version="1.0"?>
        <Weapon xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns:xsd="http://www.w3.org/2001/XMLSchema">
          <UID>Xml Chain Lightning</UID>
          <Tag_Beam>true</Tag_Beam>
          <FireDelay>2</FireDelay>
          <Range>3000</Range>
          <DamageAmount>40</DamageAmount>
          <ChainLightning>true</ChainLightning>
          <ChainPulses>4</ChainPulses>
          <ChainPulseInterval>0.25</ChainPulseInterval>
          <ChainsPerPulse>2</ChainsPerPulse>
          <ChainJumps>3</ChainJumps>
          <ChainFalloff>25</ChainFalloff>
          <ChainJumpRange>600</ChainJumpRange>
          <ChainColor>150,190,255</ChainColor>
          <ChainGrowTime>0</ChainGrowTime>
          <ChainJumpGrowTime>0</ChainJumpGrowTime>
        </Weapon>
        """;

    [TestMethod]
    public void TheXmlTagsAreRead()
    {
        var w = (WeaponTemplate)new XmlSerializer(typeof(WeaponTemplate)).Deserialize(new StringReader(ChainXml));
        w.InitializeTemplate();
        Assert.IsTrue(w.ChainLightning, "ChainLightning");
        Assert.IsTrue(w.IsBeam, "a chain lightning weapon is a beam");
        AssertEqual(4, w.ChainPulses, "ChainPulses");
        AssertEqual(0.25f, w.ChainPulseInterval, "ChainPulseInterval");
        AssertEqual(2, w.ChainsPerPulse, "ChainsPerPulse");
        AssertEqual(3, w.ChainJumps, "ChainJumps");
        AssertEqual(25f, w.ChainFalloff, "ChainFalloff");
        AssertEqual(600f, w.ChainJumpRange, "ChainJumpRange");
        AssertEqual(new Color(150, 190, 255), w.ChainBoltColor, "ChainColor");
        AssertEqual(1f, w.BeamDuration, "a shot lasts its pulses: 4 x 0.25 seconds");
    }

    [TestMethod]
    public void TheDesignerShowsNoAccuracyForABoltThatNeverMisses()
    {
        Assert.IsFalse(ModuleSelection.ShowsAccuracy(ResourceManager.GetWeaponTemplateOrNull(ChainTestWeapons.Chain)),
                       "the bolt locks on and never misses, as a guided weapon's row is hidden");
        Assert.IsTrue(ModuleSelection.ShowsAccuracy(ResourceManager.GetWeaponTemplateOrNull("LaserBeam")), "a normal beam shows it");
    }

    [TestMethod]
    public void TheDesignerDamageRowCountsPulsesAndJumps()
    {
        IWeaponTemplate chain = ResourceManager.GetWeaponTemplateOrNull(ChainTestWeapons.Chain);
        AssertEqual(0.01f, WeaponTemplate.ChainDamagePerShot(chain, 40f), ModuleSelection.DamageRow(chain, 40f),
                    "a chain shot's pulses and jumps, not a beam's burn every frame");
        IWeaponTemplate laser = ResourceManager.GetWeaponTemplateOrNull("LaserBeam");
        AssertEqual(0.01f, 40f * laser.BeamDuration * 60f, ModuleSelection.DamageRow(laser, 40f), "a normal beam burns every frame");
        IWeaponTemplate massDriver = ResourceManager.GetWeaponTemplateOrNull("MassDriver");
        AssertEqual(0.01f, 40f, ModuleSelection.DamageRow(massDriver, 40f), "a projectile weapon shows one shot's damage");
    }

    static WeaponTemplate Initialized(WeaponTemplate t)
    {
        t.UID = "Chain Test";
        t.ChainLightning = true;
        t.InitializeTemplate();
        return t;
    }

    [TestMethod]
    public void TheJumpsOfOnePulseAreCapped()
    {
        WeaponTemplate t = Initialized(new WeaponTemplate { ChainsPerPulse = 4, ChainJumps = 10 });
        Assert.IsTrue(t.ChainsPerPulse * t.ChainJumps <= WeaponTemplate.MaxChainHopsPerPulse, "at most 16 jumps a pulse");
        AssertEqual(4, t.ChainsPerPulse, "the chains are kept");
        AssertEqual(4, t.ChainJumps, "the jumps are cut");
    }

    [TestMethod]
    public void SettingsOutsideTheirBoundsAreClamped()
    {
        WeaponTemplate t = Initialized(new WeaponTemplate { ChainPulses = 0, ChainPulseInterval = 0f, ChainFalloff = 150f, ChainJumpRange = -5f });
        AssertEqual(1, t.ChainPulses, "at least one pulse");
        AssertEqual(0.05f, t.ChainPulseInterval, "pulses at least 0.05 seconds apart");
        AssertEqual(100f, t.ChainFalloff, "falloff at most 100%");
        AssertEqual(0f, t.ChainJumpRange, "no negative range");
    }

    [TestMethod]
    public void TagsThatCannotWorkOnAChainWeaponAreRefused()
    {
        WeaponTemplate t = Initialized(new WeaponTemplate
        {
            Tag_PD = true, TruePD = true, BeamDuration = 9f,
            TractorDamage = 5f, SiphonDamage = 5f, PowerDamage = 5f, TroopDamageChance = 5f, RepulsionDamage = 5f, EMPDamage = 5f,
        });
        Assert.IsFalse(t.Tag_PD || t.TruePD, "never point defense: it locks on ships only");
        CollectionAssert.DoesNotContain(t.ActiveWeaponTags, WeaponTag.PD, "so no point defense bonuses from its tag list either");
        AssertEqual(0f, t.TractorDamage + t.SiphonDamage + t.PowerDamage + t.TroopDamageChance + t.RepulsionDamage + t.EMPDamage,
                    "no beam effects rated as every-frame damage while a strike applies them once");
        AssertEqual(0.01f, t.ChainGrowTime + t.ChainPulses * t.ChainPulseInterval + t.ChainJumps * t.ChainJumpGrowTime, t.BeamDuration,
                    "the shot's time comes from its pulses, not the XML");
    }

    [TestMethod]
    public void AWeaponThatCanNeverJumpHasNoJumpTimeOrJumpDamage()
    {
        WeaponTemplate t = Initialized(new WeaponTemplate { DamageAmount = 100f, ChainPulses = 1, ChainsPerPulse = 0,
                                                            ChainJumps = 3, ChainJumpGrowTime = 0.5f });
        AssertEqual(0, t.ChainJumps, "no chains: no jumps");
        AssertEqual(0.01f, t.ChainGrowTime + t.ChainPulseInterval, t.BeamDuration, "a shot with no time for jumps");
        AssertEqual(0.01f, 100f, WeaponTemplate.ChainDamagePerShot(t, t.DamageAmount), "and no jumps in its rating");
    }

    [TestMethod]
    public void AJumpRangePastTheMaximumIsCut()
    {
        WeaponTemplate t = Initialized(new WeaponTemplate { ChainJumpRange = 5000f });
        AssertEqual(WeaponTemplate.MaxChainJumpRange, t.ChainJumpRange, "a jump reaches at most MaxChainJumpRange");
    }

    // ChainTestWeapons.Chain: 40 damage, 4 pulses, 2 chains of 3 jumps at 25% falloff (30, 22.5, 16.875), a 1s shot every 3s
    const float ExpectedShotDamage = 4 * (40f + 2 * (30f + 22.5f + 16.875f) * WeaponTemplate.ChainJumpRatingShare);

    [TestMethod]
    public void AShotCountsItsPulsesAndHalfItsJumps()
    {
        IWeaponTemplate w = ResourceManager.GetWeaponTemplateOrNull(ChainTestWeapons.Chain);
        AssertEqual(0.01f, ExpectedShotDamage, WeaponTemplate.ChainDamagePerShot(w, w.DamageAmount), "damage per shot");
        AssertEqual(0.01f, ExpectedShotDamage / 3f, w.DamagePerSecond, "DPS: one shot every 3 seconds (2s delay + 1s shot)");
        AssertEqual(0.01f, ExpectedShotDamage / 3f, WeaponTemplate.DamagePerSecondWithTechs(w, Player?.data ?? new EmpireData()),
                    "the designer's DPS, with no weapon technologies");
    }

    [TestMethod]
    public void TheAIRatesAShotLikeABeamDealingTheSameDamage()
    {
        IWeaponTemplate chain = ResourceManager.GetWeaponTemplateOrNull(ChainTestWeapons.Chain);
        // the same weapon as a normal beam, with the same timing, whose burn deals the same damage per shot
        WeaponTemplate same = ChainTestWeapons.Copy((WeaponTemplate)chain);
        same.UID = "Same Beam";
        same.ChainLightning = false;
        same.BeamDuration = 1f;
        same.DamageAmount = ExpectedShotDamage / 60f;
        same.InitializeTemplate();
        AssertEqual(0.01f, WeaponTemplate.CalculateOffense(null, same), WeaponTemplate.CalculateOffense(null, chain),
                    "the AI's rating counts pulses and jumps, not a burn every frame");
    }

    [TestMethod]
    public void ByDefaultEveryShipStruckTakesTheSameDamage()
    {
        WeaponTemplate t = Initialized(new WeaponTemplate { DamageAmount = 100f, ChainPulses = 1, ChainsPerPulse = 2, ChainJumps = 3 });
        AssertEqual(0f, t.ChainFalloff, "no falloff unless a weapon sets one");
        // 1 pulse: the first target + 2 chains x 3 jumps, all at 100, the jumps counted at half for the rating
        AssertEqual(0.01f, 100f + 2 * 3 * 100f * WeaponTemplate.ChainJumpRatingShare,
                    WeaponTemplate.ChainDamagePerShot(t, t.DamageAmount), "every jump at full damage");
    }

    [TestMethod]
    public void AShotLastsItsCrawlItsPulsesAndItsLastJumps()
    {
        IWeaponTemplate w = ResourceManager.GetWeaponTemplateOrNull(ChainTestWeapons.Grow);
        // 0.8s for the tip to reach the target, 4 pulses x 0.25s, then the last pulse's 3 jumps x 0.15s
        AssertEqual(0.01f, 0.8f + 4 * 0.25f + 3 * 0.15f, w.BeamDuration, "the whole shot");
        AssertEqual(0.01f, 2f + w.BeamDuration, w.NetFireDelay, "so the time between shots grows by the crawl");
        AssertEqual(0.01f, WeaponTemplate.ChainDamagePerShot(w, w.DamageAmount) / w.NetFireDelay, w.DamagePerSecond,
                    "and the damage per second counts it");
    }

    [TestMethod]
    public void TheLookIsKeptWithinWhatDrawsWell()
    {
        WeaponTemplate t = Initialized(new WeaponTemplate { ChainGrowTime = 5f, ChainCurve = 3f, ChainRoughness = -1f,
                                                            ChainStrands = 9, ChainForks = 20, ChainRestrikes = 100f, ChainAfterglow = 2f });
        AssertEqual(3f, t.ChainGrowTime, "grow time at most 3s");
        AssertEqual(1f, t.ChainCurve, "curve at most 1");
        AssertEqual(0f, t.ChainRoughness, "roughness at least 0");
        AssertEqual(3, t.ChainStrands, "at most 3 strands");
        AssertEqual(3, t.ChainForks, "at most 3 forks");
        AssertEqual(30f, t.ChainRestrikes, "at most 30 strikes a second");
        AssertEqual(0.01f, 1f / 30f, t.ChainAfterglow, "the afterglow fits within one strike");
    }

    [TestMethod]
    public void TheStrandsMayHaveTheirOwnColor()
    {
        WeaponTemplate same = Initialized(new WeaponTemplate { ChainColor = "40,140,255" });
        AssertEqual(new Color(40, 140, 255), same.ChainStrandBoltColor, "unset: the strands are the bolt's color");
        WeaponTemplate own = Initialized(new WeaponTemplate { ChainColor = "40,140,255", ChainStrandColor = "0,220,255" });
        AssertEqual(new Color(0, 220, 255), own.ChainStrandBoltColor, "set: their own color");
        AssertEqual(3f, Initialized(new WeaponTemplate { ChainImpact = 9f }).ChainImpact, "an impact at most 3x");
        AssertEqual(2f, Initialized(new WeaponTemplate { ChainStrandThickness = 5f }).ChainStrandThickness, "strands at most twice as thick");
    }

    [TestMethod]
    public void TheImpactStrikeFlaresAfterEachPulseThenSettles()
    {
        float atPulse = Ship_Game.Graphics.ChainLightningRenderer.ImpactStrikeScale(0f, 1f);
        float later = Ship_Game.Graphics.ChainLightningRenderer.ImpactStrikeScale(0.1f, 1f);
        Assert.IsTrue(atPulse > later && later > 1f, "the impact glow flares at the pulse and shrinks back");
        AssertEqual(1f, Ship_Game.Graphics.ChainLightningRenderer.ImpactStrikeScale(0.2f, 1f), "back to normal after the strike");
        AssertEqual(1f, Ship_Game.Graphics.ChainLightningRenderer.ImpactStrikeScale(0f, 0f), "ChainImpact 0: no strike");
    }

    [TestMethod]
    public void ABadColorFallsBackToTheDefault()
    {
        Color unset = Initialized(new WeaponTemplate()).ChainBoltColor;
        AssertEqual(unset, Initialized(new WeaponTemplate { ChainColor = "blue" }).ChainBoltColor, "not R,G,B: the color an unset one gets");
    }
}
