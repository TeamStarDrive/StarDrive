using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDGraphics;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.GameScreens.Armory;
using Ship_Game.GameScreens.LoadGame;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;
using static UnitTests.Troops.FieldSetup;

namespace UnitTests.Troops;

/// <summary>
/// Any stat on a piece works whatever slot it sits in, as on ship modules (3175). Personal shields: a unit's shield takes
/// every hit first, critical or not, and armor piercing does nothing to it; what gets through meets armor (3176). A
/// spent shield recharges at its rate once its unit has gone its pause without a hit, and at its combat rate during the
/// pause (3177). Seven vanilla shields sit on the ship shield techs; the AI's automatic design wears the best that does
/// not slow, and a squad's strength counts shields as HP (3178). Bombs, landing injuries and boarding spend shields too
/// (3179). A hit a shield takes flashes a bubble in the unit's empire color, its alpha the shield left (at least 20%)
/// and a little smaller as it drains; a shield bar and the troop panel's Shield row show what is left (3180, 3181).
/// </summary>
[TestClass]
public class GroundShieldTests : StarDriveTest
{
    const string Gun = "TEST_ShieldGun";
    const string CritGun = "TEST_ShieldCritGun";
    const string PenGun = "TEST_ShieldPenGun";
    const string PenBeam = "TEST_ShieldPenBeam";
    const string Shield = "TEST_Shield";
    const string BigArmoredPack = "TEST_BigArmoredPack";
    readonly Planet Homeworld;

    public GroundShieldTests()
    {
        CreateUniverseAndPlayerEmpire();
        UState.Paused = false;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
        Player.UnlockEmpireTroop("Space Marine");
        Player.UnlockEmpireTroop("Spider Tank");
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = Shield, Group = GroundGear.ShieldGroup, GroundMount = GroundMount.Infantry, ShieldPowerMax = 4f,
            ShieldRechargeRate = 1f, ShieldRechargeDelay = 4f, GroundSpeed = -0.25f, GroundCost = 2f,
        });
    }

    const string ArmoredPack = "TEST_ArmoredPack";

    static void AddArmoredPack() => ResourceManager.AddGroundGearForTesting(new GroundGear
    {
        UID = ArmoredPack, GroundMount = GroundMount.Infantry, Armor = 2, ShieldPowerMax = 6f,
        ShieldRechargeRate = 1.5f, ShieldRechargeDelay = 4f, GroundCost = 5f,
    });

    [TestCleanup]
    public void RemoveTestContent()
    {
        ResourceManager.RemoveGroundWeaponForTesting(Gun);
        ResourceManager.RemoveGroundWeaponForTesting(CritGun);
        ResourceManager.RemoveGroundWeaponForTesting(PenGun);
        ResourceManager.RemoveGroundWeaponForTesting(PenBeam);
        foreach (string uid in new[] { "TEST_ShieldedPlate", "TEST_ResistVest", "TEST_SlowGear", "TEST_Rallying", "TEST_BadShield", ArmoredPack,
                                       Shield, BigArmoredPack })
            ResourceManager.RemoveGroundGearForTesting(uid);
        UState.SimSeconds = 0.0;
    }

    static TroopDesign Marines(string gear, string armor = "-")
        => TroopDesign.Parse("x", $"Version=4\nName=TEST_Shielded\nTroop=Space Marine\nWeapons=Basic Rifle\nGear={gear}"
                                  + (armor != "-" ? $" + {armor}" : "") + "\n");

    static GroundGear Piece(string uid) => ResourceManager.GetGroundGearOrNull(uid);

    static void AddGun(string uid, float damage, float crit = 0f, int armorPiercing = 0)
    {
        ResourceManager.RemoveGroundWeaponForTesting(uid);
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = uid, Name = uid, GroundDamageSoft = damage, GroundDamageHard = damage, HitChance = 100f, CritChance = crit, FireDelay = 100f,
            GroundEffectiveRange = 500f, GroundMaxRange = 500f, GroundArmorPiercing = armorPiercing, GroundMount = GroundMount.Vehicle,
        });
    }

    Troop Squad(TroopDesign design, Empire owner)
    {
        Assert.IsTrue(ResourceManager.TryCreateTroop(design, owner, out Troop squad), "setup: the squad");
        return squad;
    }

    [TestMethod]
    public void EveryVanillaShieldLoadsInTheGearSlotWithItsShieldRechargeAndCost()
    {
        var expected = new (string uid, GroundMount mount)[]
        {
            ("Personal Shield", GroundMount.Infantry), ("Heavy Personal Shield", GroundMount.Infantry),
            ("Vehicle Shield Projector", GroundMount.Vehicle), ("Heavy Vehicle Shield", GroundMount.Vehicle),
        };
        AssertEqual(expected.Length, ResourceManager.AllGroundGear.Count(p => p.ShieldPowerMax > 0f && !p.UID.StartsWith("TEST_")),
                    "four shields (3178)");
        Assert.IsNull(Piece("Armored Shield Pack") ?? Piece("Canopy Shield") ?? Piece("Canopy Vehicle Shield"),
                      "two for infantry and two for vehicles, the rest gone (3212)");
        AssertEqual(ResourceManager.AllGroundGear.Count(p => !p.UID.StartsWith("TEST_")), Directory.GetFiles("Content/GroundGear", "*.xml").Length,
                    "armor and gear in one folder, one file per piece");
        foreach ((string uid, GroundMount mount) in expected)
        {
            GroundGear piece = Piece(uid);
            Assert.IsNotNull(piece, $"{uid} loads");
            Assert.AreEqual("Shield", piece.Group, uid + " is a shield, and a unit wears one");
            Assert.AreEqual(mount, piece.GroundMount, uid);
            Assert.IsTrue(piece.ShieldPowerMax > 0f && piece.ShieldRechargeRate > 0f && piece.GroundCost > 0f, $"{uid}: a shield that recharges, at a cost");
            Assert.AreEqual(Localizer.Token(piece.NameIndex), piece.DisplayName, uid);
            Assert.AreEqual("GroundGear/" + uid.Replace(" ", ""), piece.Picture, $"{uid} has its picture (3214)");
            Assert.IsTrue(piece.PictureTexture is { Width: 96, Height: 96 }, $"{uid}'s is 2x2 tiles, 96 x 96");
        }
    }

    [TestMethod]
    public void TheShieldTechsUnlockThemAndTheResearchScreenGivesTheirShieldAndRecharge()
    {
        Assert.IsFalse(Player.IsGroundGearUnlocked("Personal Shield"), "setup: no race starts with shields");
        Player.UnlockTech("EnergyShielding", TechUnlockType.Normal);
        Assert.IsTrue(Player.IsGroundGearUnlocked("Personal Shield") && Player.IsGroundGearUnlocked("Vehicle Shield Projector"),
                      "Energy Shielding unlocks the first infantry and vehicle shields");
        UnlockItem shown = UnlockItem.CreateUnlocksList(ResourceManager.Tech("EnergyShielding"), Player)
                                     .First(u => u.groundGear?.UID == "Personal Shield");
        Assert.AreEqual(UnlockItem.GroundGearStats(Piece("Personal Shield")), shown.Description, "the research screen gives its stats");
        Assert.AreEqual("Gives a shield of 4. It recharges 1 per second after 4 s without a hit. Slows the unit carrying it by 0.25.",
                        UnlockItem.GroundGearStats(Piece(Shield)));
        AddArmoredPack();
        StringAssert.StartsWith(UnlockItem.GroundGearStats(Piece(ArmoredPack)), "Adds 2 armor. Gives a shield of 6.",
                                "a piece shows every stat it has");
        Assert.IsFalse(UnlockItem.CreateUnlocksList(ResourceManager.Tech("ArmoredShield"), Player).Any(u => u.Type == UnlockType.GroundGear)
                       || UnlockItem.CreateUnlocksList(ResourceManager.Tech("CanopyShields"), Player).Any(u => u.Type == UnlockType.GroundGear),
                       "Armored Shield and Canopy Shields unlock no ground gear (3212)");
    }

    [TestMethod]
    public void AnyStatWorksFromEverySlot()
    {
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = "TEST_ShieldedPlate", Group = GroundGear.ArmorGroup, GroundMount = GroundMount.Infantry, Armor = 1, ShieldPowerMax = 5f,
            GroundSpeed = -1f,
        });
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = "TEST_SlowGear", GroundMount = GroundMount.Infantry, GroundSpeed = -10f,
        });
        AddArmoredPack();
        Troop squad = Squad(Marines(ArmoredPack, armor: "TEST_ShieldedPlate"), Player);
        TroopUnit unit = squad.Units[0];
        AssertEqual(0.001f, squad.UnitArmor + 1 + 2, squad.ArmorOf(unit), "armor from the armor piece and from the gear piece beside it (3175)");
        AssertEqual(0.001f, 5f + 6f, squad.ShieldMaxOf(unit), "and a shield from both");
        AssertEqual(0.001f, squad.UnitSpeed - 1f, squad.SpeedOf(unit), "the armor piece's speed");

        unit.Equipment = "TEST_SlowGear";
        AssertEqual(0f, squad.SpeedOf(unit), "a slowing gear piece adds to it, and a unit's speed never goes below 0 (3243)");
    }

    [TestMethod]
    public void AShieldTakesEveryHitFirstCriticalOrNotAndWhatGetsThroughMeetsArmor()
    {
        AddGun(Gun, damage: 6f, armorPiercing: 1);
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = "TEST_ResistVest", Group = GroundGear.ArmorGroup, GroundMount = GroundMount.Infantry, Armor = 1, APResist = 1,
        });
        AddGun(CritGun, damage: 6f, crit: 100f);
        DisarmBuildings(Homeworld);
        Troop defenders = Squad(Marines(Shield, armor: "TEST_ResistVest"), Player);
        Troop attackers = Squad(Marines("-"), Enemy);
        Homeworld.AddTroop(defenders);
        Homeworld.AddTroop(attackers);
        for (int i = 0; i < defenders.Units.Count; ++i)
        {
            TroopUnit d = defenders.Units[i];
            TroopUnit a = attackers.Units[i];
            d.Weapon = null;
            d.HP = 100f;
            d.X = 65f;
            d.Y = a.Y = 6f * i;
            a.Weapon = i == 1 ? CritGun : i == 0 ? Gun : null;
            a.Cooldown = 0f;
            a.Target = d;
            a.X = 60f;
        }
        GroundFight.Update(Homeworld, 0.02f);
        AssertEqual(0.001f, 0f, defenders.ShieldOf(defenders.Units[0]), "the shield spends its 4 first (3176)");
        AssertEqual(0.001f, 99f, defenders.Units[0].HP,
                    "then the 2 left meet the vest's armor of 1, the gun's armor piercing of 1 not above its AP resist of 1");
        AssertEqual(0.001f, 0f, defenders.ShieldOf(defenders.Units[1]), "a critical hit spends the shield too");
        AssertEqual(0.001f, 98f, defenders.Units[1].HP, "and only what gets through ignores the armor");
        AssertEqual(0.001f, 4f, defenders.ShieldOf(defenders.Units[2]), "a unit not hit keeps its shield");
    }

    [TestMethod]
    public void AHitGetsPastAShieldAtItsShieldPenChancePlusTheEmpiresBonusesAndABeamRollsOnceAtItsStart()
    {
        AddGun(Gun, damage: 3f);
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = PenGun, Name = PenGun, GroundDamageSoft = 3f, GroundDamageHard = 3f, HitChance = 100f, FireDelay = 100f, ShieldPenChance = 100f,
            GroundEffectiveRange = 500f, GroundMaxRange = 500f, GroundMount = GroundMount.Vehicle,
        });
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = PenBeam, Name = PenBeam, GroundDamageSoft = 3f, GroundDamageHard = 3f, HitChance = 100f, FireDelay = 100f, ShieldPenChance = 100f,
            IsBeam = true, BeamDuration = 10f, GroundEffectiveRange = 500f, GroundMaxRange = 500f, GroundMount = GroundMount.Vehicle,
        });
        DisarmBuildings(Homeworld);
        Troop defenders = Squad(Marines(Shield), Player);
        Troop attackers = Squad(Marines("-"), Enemy);
        Homeworld.AddTroop(defenders);
        Homeworld.AddTroop(attackers);
        for (int i = 0; i < defenders.Units.Count; ++i)
        {
            TroopUnit d = defenders.Units[i];
            TroopUnit a = attackers.Units[i];
            d.Weapon = null;
            d.HP = 100f;
            d.X = 65f;
            d.Y = a.Y = 6f * i;
            a.Weapon = i == 0 ? PenGun : i == 1 ? Gun : i == 2 ? PenBeam : null;
            a.Cooldown = 0f;
            a.Target = d;
            a.X = 60f;
        }
        float full = defenders.ShieldMaxOf(defenders.Units[0]);
        float armor = defenders.ArmorOf(defenders.Units[0]);
        Assert.IsTrue(full > 3f, "setup: the shield would soak a whole hit");
        GroundFight.Update(Homeworld, 0.02f);
        AssertEqual(0.001f, full, defenders.ShieldOf(defenders.Units[0]), "a hit with a shield pen chance of 100 leaves the shield alone (3503 A)");
        AssertEqual(0.001f, 100f - System.Math.Max(3f - armor, 0f), defenders.Units[0].HP, "and its whole damage meets the unit's armor and HP");
        AssertEqual(0.001f, full - 3f, defenders.ShieldOf(defenders.Units[1]), "a hit with none spends the shield first, as before (3176)");
        AssertEqual(0.001f, 100f, defenders.Units[1].HP, "and the shield took it all");

        GroundBeam beam = Homeworld.Troops.Field.Beams?.FirstOrDefault(b => b.Weapon == PenBeam);
        Assert.IsTrue(beam is { PastShield: true }, "a beam rolls its shield pen chance when it starts");
        GroundFight.Update(Homeworld, 0.02f);
        Assert.IsTrue(defenders.Units[2].HP < 100f, "setup: the beam burns");
        AssertEqual(0.001f, full, defenders.ShieldOf(defenders.Units[2]), "and burns past the shield");
        beam.PastShield = false;
        GroundFight.Update(Homeworld, 0.02f);
        Assert.IsTrue(defenders.ShieldOf(defenders.Units[2]) < full, "its every tick follows that one roll, not a new one");

        float bonus = Enemy.data.ShieldPenBonusChance;
        try
        {
            Enemy.data.ShieldPenBonusChance = 1f;
            defenders.Units[1].ShieldSpent = 0f;
            attackers.Units[1].Cooldown = 0f;
            GroundFight.Update(Homeworld, 0.02f);
            AssertEqual(0.001f, full, defenders.ShieldOf(defenders.Units[1]),
                        "the empire's shield penetration bonuses count, as for its ships' weapons");
            AssertEqual(0.001f, 100f - System.Math.Max(3f - armor, 0f), defenders.Units[1].HP, "the hit going to armor and HP");
        }
        finally
        {
            Enemy.data.ShieldPenBonusChance = bonus;
        }
    }

    [TestMethod]
    public void TheArmoryShowsAWeaponsShieldPenWithItsEmpiresBonusesInGoldAndTheResearchPopupItsOwn()
    {
        ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
        {
            UID = PenGun, Name = PenGun, GroundDamageSoft = 3f, GroundDamageHard = 3f, HitChance = 100f, FireDelay = 1f, ShieldPenChance = 5f,
            GroundEffectiveRange = 50f, GroundMaxRange = 50f, GroundMount = GroundMount.Vehicle,
        });
        AddGun(Gun, damage: 3f);
        IWeaponTemplate pen = ResourceManager.GetGroundWeaponOrNull(PenGun);
        Map<GameText, (string value, Microsoft.Xna.Framework.Color color)> Rows(IWeaponTemplate w)
        {
            var rows = new Map<GameText, (string, Microsoft.Xna.Framework.Color)>();
            ArmoryScreen.WeaponStatRows(w, Player, (label, value, color) => rows[label] = (value, color), forBuilding: false);
            return rows;
        }

        Assert.IsTrue(Rows(pen).TryGetValue(GameText.ItemShieldPen, out var row) && row.value == "5%" && row.color != Microsoft.Xna.Framework.Color.Gold,
                      $"the Armory shows a weapon's shield pen (3503): {row.value}");
        Assert.IsFalse(Rows(ResourceManager.GetGroundWeaponOrNull(Gun)).ContainsKey(GameText.ItemShieldPen), "and no row for a weapon without one");
        float bonus = Player.data.ShieldPenBonusChance;
        try
        {
            Player.data.ShieldPenBonusChance = 0.1f;
            Assert.IsTrue(Rows(pen).TryGetValue(GameText.ItemShieldPen, out row) && row.value == "15%" && row.color == Microsoft.Xna.Framework.Color.Gold,
                          $"with its empire's bonuses, in gold when they raised it: {row.value}");
        }
        finally
        {
            Player.data.ShieldPenBonusChance = bonus;
        }
        StringAssert.Contains(UnlockItem.GroundWeaponStats(pen), string.Format(Localizer.Token(GameText.GroundWeaponShieldPen), "5"),
                              "the research popup gives the weapon's own");
        Assert.IsFalse(UnlockItem.GroundWeaponStats(ResourceManager.GetGroundWeaponOrNull(Gun)).Contains(Localizer.Token(GameText.ItemShieldPen)),
                       "and says nothing of it for a weapon without one");
    }

    [TestMethod]
    public void ASpentShieldRechargesAtItsRateAfterItsPauseAndAtItsCombatRateDuringIt()
    {
        Troop squad = Squad(Marines(Shield), Player);
        TroopUnit unit = squad.Units[0];
        UState.SimSeconds = 100.0;
        AssertEqual(0.001f, 0f, squad.SoakWithShield(unit, 4f), "setup: a hit of 4 empties the shield");
        UState.SimSeconds = 103.0;
        AssertEqual(0.001f, 0f, squad.ShieldOf(unit), "nothing comes back during the 4 s pause (3177)");
        UState.SimSeconds = 105.0;
        AssertEqual(0.001f, 1f, squad.ShieldOf(unit), "then 1 per second");
        AssertEqual(0.001f, 0f, squad.SoakWithShield(unit, 0.5f), "setup: a hit of 0.5 leaves 0.5");
        UState.SimSeconds = 108.5;
        AssertEqual(0.001f, 0.5f, squad.ShieldOf(unit), "a hit starts the pause again");
        UState.SimSeconds = 500.0;
        AssertEqual(0.001f, 4f, squad.ShieldOf(unit), "and it fills up to its most, no further");

        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = "TEST_Rallying", GroundMount = GroundMount.Infantry, ShieldPowerMax = 10f,
            ShieldRechargeRate = 1f, ShieldRechargeCombatRate = 2f, ShieldRechargeDelay = 4f,
        });
        unit.Equipment = "TEST_Rallying";
        AssertEqual(0.001f, 3f, squad.SoakWithShield(unit, 13f), "setup: a hit of 13 empties the 10 and 3 get through");
        UState.SimSeconds = 501.5;
        AssertEqual(0.001f, 3f, squad.ShieldOf(unit), "a combat rate recharges it during the pause, as ship shields do");
        UState.SimSeconds = 505.0;
        AssertEqual(0.001f, 2f * 4f + 1f, squad.ShieldOf(unit), "and its rate after the pause");
    }

    [TestMethod]
    public void AHitTheShieldTakesIsMarkedAndItsBubbleFadesAndShrinksWithTheShieldLeft()
    {
        AddGun(Gun, damage: 2f);
        DisarmBuildings(Homeworld);
        Troop defenders = Squad(Marines(Shield), Player);
        Troop attackers = Squad(Marines("-"), Enemy);
        Homeworld.AddTroop(defenders);
        Homeworld.AddTroop(attackers);
        for (int i = 0; i < defenders.Units.Count; ++i)
        {
            defenders.Units[i].Weapon = null;
            defenders.Units[i].X = 65f;
            defenders.Units[i].Y = attackers.Units[i].Y = 6f * i;
            attackers.Units[i].Weapon = i < 2 ? Gun : null;
            attackers.Units[i].Cooldown = 0f;
            attackers.Units[i].Target = defenders.Units[i];
            attackers.Units[i].X = 60f;
        }
        defenders.Units[1].ShieldSpent = 4f;
        var shielded = new Map<TroopUnit, bool>();
        UState.EvtOnGroundShot += shot => { if (shot.TargetUnit != null) shielded[shot.TargetUnit] = shot.Shielded; };
        GroundFight.Update(Homeworld, 0.02f);
        Assert.IsTrue(shielded[defenders.Units[0]], "a hit the shield took is marked for the zoomed view (3180)");
        Assert.IsFalse(shielded[defenders.Units[1]], "a hit on a spent shield is not");

        AssertEqual(0.001f, 0.5f * ZoomedTileView.RestingShieldBubbleAlpha, ZoomedTileView.ShieldBubbleAlpha(0.5f, -1.0),
                    "between hits the bubble stays, at half strength times the share of shield left (3213)");
        AssertEqual(0f, ZoomedTileView.ShieldBubbleAlpha(0f, -1.0), "and is gone with the shield");
        AssertEqual(0.001f, 0.5f, ZoomedTileView.ShieldBubbleAlpha(0.5f, 0.0), "a hit flashes it to the share of shield left");
        AssertEqual(0.001f, ZoomedTileView.LeastShieldBubbleAlpha, ZoomedTileView.ShieldBubbleAlpha(0.05f, 0.0), "never below 20%");
        AssertEqual(0.001f, 0.6f, ZoomedTileView.ShieldBubbleAlpha(0.8f, ZoomedTileView.ShieldFlashTime / 4.0), "fading over the flash");
        AssertEqual(0.001f, ZoomedTileView.RestingShieldBubbleAlpha, ZoomedTileView.ShieldBubbleAlpha(1f, ZoomedTileView.ShieldFlashTime * 0.75),
                    "a flash fading below the steady bubble leaves the steady bubble");
        AssertEqual(0.001f, ZoomedTileView.RestingShieldBubbleAlpha, ZoomedTileView.ShieldBubbleAlpha(1f, ZoomedTileView.ShieldFlashTime),
                    "back to the steady bubble after it");
        Assert.IsNotNull(ResourceManager.TextureOrNull("GroundCombat/shield_bubble"), "the bubble's picture is there");
        RectF full = ZoomedTileView.ShieldBubbleRect(new Vector2(100f, 200f), 80f, 1f);
        AssertEqual(0.01f, ZoomedTileView.ShieldBubbleSize * 80f, full.W, "the bubble is sized to the unit's drawn frame");
        AssertEqual(0.01f, 100f, full.CenterX, "centered over its feet");
        AssertEqual(0.01f, 200f - 80f * ZoomedTileView.FootShare * 0.5f, full.CenterY, "at the middle of its body");
        AssertEqual(0.001f, 1f, ZoomedTileView.ShieldBubbleScale(1f), "a full shield's bubble at its full size");
        AssertEqual(0.001f, ZoomedTileView.SmallestShieldBubble, ZoomedTileView.ShieldBubbleScale(0f), "an empty one a little smaller");
        Assert.IsTrue(ZoomedTileView.ShieldBubbleScale(0.5f) < 1f && ZoomedTileView.ShieldBubbleScale(0.5f) > ZoomedTileView.SmallestShieldBubble,
                      "shrinking as it drains");

        Troop panel = Squad(Marines(Shield), Player);
        Assert.AreEqual("4", TroopInfoUIElement.ShieldText(panel), "the troop panel shows a full shield per unit");
        panel.SoakWithShield(panel.Units[0], 4f);
        panel.SoakWithShield(panel.Units[1], 4f);
        Assert.AreEqual("3.3/4", TroopInfoUIElement.ShieldText(panel), "and what is left of it, on average, while it recharges");
        panel.DamageUnit(panel.Units[0], 1000f);
        Assert.AreEqual("3.6/4", TroopInfoUIElement.ShieldText(panel), "over the living units only");
        Assert.AreEqual("0", TroopInfoUIElement.ShieldText(Squad(Marines("-"), Player)), "none without a shield");
    }

    [TestMethod]
    public void BombsLandingInjuriesAndBoardingSpendShieldsFirst()
    {
        Troop boarders = Squad(Marines(Shield), Player);
        float hp = boarders.Units[0].HP;
        AssertEqual(0f, boarders.DamageUnits(3f), "setup: all of it lands");
        AssertEqual(0.001f, hp, boarders.Units[0].HP, "the weakest unit's shield takes a landing injury or boarding hit (3179)");
        AssertEqual(0.001f, 1f, boarders.ShieldOf(boarders.Units[0]), "and keeps what it did not spend");
        boarders.DamageUnits(5f);
        AssertEqual(0.001f, hp - 4f, boarders.Units[0].HP, "the next hit spends the rest first");

        PlanetGridSquare tile = EmptyTile(Homeworld);
        Troop marines = Squad(Marines(Shield), Enemy);
        Homeworld.AddTroop(marines);
        var drop = new OrbitalDrop { TargetTile = tile, Surface = Homeworld };
        for (int i = 0; i < 40 && marines.Units.All(u => u.ShieldSpent <= 0f); ++i)
            drop.DamageTroops(4, Player);
        Assert.IsTrue(marines.Units.Any(u => u.ShieldSpent > 0f), "setup: a bomb hit some soldiers");
        Assert.IsTrue(marines.Units.All(u => u.HP.AlmostEqual(marines.UnitMaxHP, 0.001f)),
                      "a bomb's share smaller than a soldier's shield is all spent on the shield");
    }

    [TestMethod]
    public void ASquadsStrengthCountsItsShieldsAsHP()
    {
        Troop plain = Squad(Marines("-"), Player);
        Troop shielded = Squad(Marines(Shield), Player);
        AssertEqual(0.001f, 4f * shielded.TotalUnits, shielded.TotalShields(livingOnly: false), "setup: 4 for every soldier");
        IWeaponTemplate rifle = ResourceManager.GetGroundWeaponOrNull("Basic Rifle");
        float Landed(Troop squad)
            => RatedDamagePerSecond(squad, Player, rifle) * GroundFight.AimFactor(rifle, rifle, false, squad.SpeedOf(squad.Units[0]), 0, false);
        AssertEqual(0.001f, Troop.StrengthOf(plain.MaxHP, Landed(shielded), 0f, false, 4f * shielded.TotalUnits, shielded.SpeedOf(shielded.Units[0])),
                    shielded.StrengthFor(Player), "the shields count as HP (3178), the damage at the speed the shield leaves (3251)");
        Troop armored = Squad(Marines(Shield, armor: "Crystal Weave"), Player);
        float dps = Landed(armored);
        float effectiveHP = (armored.MaxHP * Troop.ReferenceSoftShot / Troop.ReferenceShotThroughArmor(armored.AverageArmor(livingOnly: false), vehicle: false)
                          + 4f * armored.TotalUnits) * Troop.Evasion(armored.SpeedOf(armored.Units[0]));
        float expected = Troop.ReferenceSquadStrength
                       * (float)System.Math.Sqrt(effectiveHP * dps / (Troop.ReferenceSquadHP * Troop.ReferenceSquadDPS));
        AssertEqual(0.01f, expected, armored.StrengthFor(Player), "as HP that armor does not protect, since a shield takes hits before armor");
        Assert.IsTrue(shielded.Strength > plain.Strength, "for a living squad too");
    }

    [TestMethod]
    public void TheAIsAutomaticDesignWearsTheShieldThatAddsTheMostEffectiveHP()
    {
        Enemy.UnlockEmpireTroop("Space Marine");
        Enemy.UnlockEmpireTroop("Spider Tank");
        Assert.AreEqual(null, Enemy.AutomaticTroopDesign("Space Marine").GearOf(0), "setup: no shield yet");
        Enemy.UnlockEmpireGroundGear("Personal Shield");
        Enemy.UnlockEmpireGroundGear("Vehicle Shield Projector");
        Assert.AreEqual("Personal Shield", Enemy.AutomaticTroopDesign("Space Marine").GearOf(4), "on every team (3178)");
        Assert.AreEqual("Vehicle Shield Projector", Enemy.AutomaticTroopDesign("Spider Tank").GearOf(0), "vehicles wear vehicle shields");
        Enemy.UnlockEmpireGroundGear("Heavy Personal Shield");
        Assert.AreEqual("Heavy Personal Shield", Enemy.AutomaticTroopDesign("Space Marine").GearOf(0),
                        "the bigger shield, though it costs more");
        GroundGear heavy = Piece("Heavy Personal Shield");
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = BigArmoredPack, GroundMount = GroundMount.Infantry, Armor = 2, ShieldPowerMax = heavy.ShieldPowerMax - 1f,
            ShieldRechargeRate = heavy.ShieldRechargeRate, ShieldRechargeDelay = heavy.ShieldRechargeDelay, GroundSpeed = heavy.GroundSpeed,
            GroundCost = heavy.GroundCost,
        });
        Enemy.UnlockEmpireGroundGear(BigArmoredPack);
        Assert.AreEqual(BigArmoredPack, Enemy.AutomaticTroopDesign("Space Marine").GearOf(0),
                        "a point less shield with 2 armor holds more than the Heavy Personal Shield");
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Spider Tank", out Troop tank), "setup: the Spider Tank");
        AssertEqual(0.01f, tank.UnitHP * Troop.ReferenceHardShot / Troop.ReferenceShotThroughArmor(tank.UnitArmor, vehicle: true)
                           + Piece("Heavy Vehicle Shield").ShieldPowerMax,
                    Empire.EffectiveHPWith(tank, Piece("Heavy Vehicle Shield")),
                    "a shield adds its points to the HP its armor protects, not through the armor");
    }

    [TestMethod]
    public void TheGearTabListsTheShieldsTheBodyCanCarryAndShowsTheirStats()
    {
        Player.UnlockEmpireGroundGear("Personal Shield");
        Player.UnlockEmpireGroundGear("Heavy Personal Shield");
        Player.UnlockEmpireGroundGear("Vehicle Shield Projector");
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = "TEST_Rallying", GroundMount = GroundMount.Infantry, ShieldPowerMax = 10f,
            ShieldRechargeRate = 1f, ShieldRechargeCombatRate = 2f, ShieldRechargeDelay = 4f,
        });
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = "TEST_ResistVest", Group = GroundGear.ArmorGroup, GroundMount = GroundMount.Infantry, Armor = 1, APResist = 1,
        });
        bool paused = UState.Paused;
        var screen = new ArmoryScreen(Universe, null);
        try
        {
            screen.LoadContent();
            Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out Troop marine), "setup: the Space Marine");
            Assert.IsTrue(screen.Editor.NewDesign(marine), "setup: a marine design");
            screen.OnDesignChanged();
            screen.SelectGearTabForTesting(1);
            GroundGear[] listed = screen.ListedGearForTesting.Select(e => e.Piece).ToArray();
            CollectionAssert.AreEquivalent(new[] { "Personal Shield", "Heavy Personal Shield" },
                                           listed.Where(p => p.ShieldPowerMax > 0f).Select(p => p.UID).ToArray(),
                                           "the unlocked infantry shields, not the vehicles' nor locked pieces");
            Assert.IsTrue(listed.All(p => p.GroundMount == GroundMount.Infantry && Player.IsGroundGearUnlocked(p.UID)),
                          "beside the other pieces the soldier can wear, armor among them");

            TroopDesign vested = TroopDesign.Parse("x", "Version=5\nName=TEST_Shielded\nTroop=Space Marine\nWeapons=Basic Rifle\nGear=Flak Vest + Personal Shield\n");
            StringAssert.EndsWith(vested.LoadoutSummary(5, vehicles: false),
                                  $"; {Piece("Flak Vest").DisplayName}, {Piece("Personal Shield").DisplayName}",
                                  "the build list's loadout line names every piece a team wears, in slot order");

            var rows = new Map<GameText, string>();
            screen.PieceStatRows(Piece(Shield), (label, value) => rows.Add(label, value));
            Assert.AreEqual("4", rows[GameText.ItemShieldPower]);
            Assert.AreEqual("1 per second", rows[GameText.ItemShieldRecharge]);
            Assert.AreEqual("4 s", rows[GameText.ItemShieldPause]);
            Assert.IsFalse(rows.ContainsKey(GameText.ItemShieldCombatRecharge), "no combat rate, no row");
            Assert.IsFalse(rows.ContainsKey(GameText.ItemArmorAdded), "nor an armor row for a piece with none");
            Assert.IsFalse(rows.ContainsKey(GameText.ItemAPResist), "nor an AP resist row");
            rows.Clear();
            screen.PieceStatRows(Piece("TEST_ResistVest"), (label, value) => rows.Add(label, value));
            Assert.AreEqual("1", rows[GameText.ItemArmorAdded], "a piece's armor shows");
            Assert.AreEqual("1", rows[GameText.ItemAPResist], "and its AP resist (3439)");
            rows.Clear();
            screen.PieceStatRows(Piece("TEST_Rallying"), (label, value) => rows.Add(label, value));
            Assert.AreEqual("2 per second", rows[GameText.ItemShieldCombatRecharge], "a combat rate shows");
        }
        finally
        {
            screen.Dispose();
            UState.Paused = paused;
        }
    }

    [TestMethod]
    public void BadShieldNumbersAreMadeValidAtLoadAndASpentShieldIsSaved()
    {
        var bad = new GroundGear
        {
            UID = "TEST_BadShield", GroundMount = GroundMount.Infantry, ShieldPowerMax = 1e12f,
            ShieldRechargeRate = float.NaN, ShieldRechargeCombatRate = -1f, ShieldRechargeDelay = -2f,
        };
        Assert.IsTrue(ResourceManager.AddLoadedGroundGear(bad));
        AssertEqual(ResourceManager.MostShieldStat, bad.ShieldPowerMax, "a shield too big to add up is cut to the most");
        AssertEqual(0f, bad.ShieldRechargeRate, "a rate that is not a number is none");
        AssertEqual(0f, bad.ShieldRechargeCombatRate, "and so is a negative one");
        AssertEqual(0f, bad.ShieldRechargeDelay, "a negative pause is none");

        Troop squad = Squad(Marines(Shield), Player);
        Homeworld.AddTroop(squad);
        LoadStarterShips(Player.data.DefaultTroopShip);
        Ship ship = SpawnShip(Player.data.DefaultTroopShip, Player, new Vector2(210_000));
        Troop aboard = Squad(Marines(Shield), Player);
        ship.AddTroop(aboard);
        UState.SimSeconds = 100.0;
        squad.SoakWithShield(squad.Units[2], 4f);
        aboard.SoakWithShield(aboard.Units[0], 4f);
        UState.SimSeconds = 102.0;
        UState.PrepareForSave();
        AssertEqual(0.001f, 2f, squad.Units[2].ShieldHitAgo, "setup: saved while recharging, its last hit 2 s before");
        UState.SimSeconds = 194.0;
        squad.SoakWithShield(squad.Units[4], 4f);
        UState.SimSeconds = 200.0;
        squad.SoakWithShield(squad.Units[3], 2.5f);
        UState.PrepareForSave();
        AssertEqual(0f, aboard.Units[0].ShieldSpent, "a shield aboard a ship that has recharged is saved as full");
        AssertEqual(0f, squad.Units[2].ShieldHitAgo, "and one that has recharged since an earlier save saves no hit time");

        AddHomeWorldToEmpire(new Vector2(-400_000), Enemy);
        SavedGame save = Universe.Save("UnitTest.GroundShield", throwOnError: true);
        UniverseScreen loaded = LoadSave(save.SaveFile);
        Planet home = loaded.UState.Planets.First(p => p.Name == Homeworld.Name);
        Troop back = home.Troops.GetTroopsOf(loaded.UState.Player).Single(t => t.Design == "TEST_Shielded");
        loaded.UState.SimSeconds = 0.0;
        AssertEqual(0.001f, 4f, back.ShieldOf(back.Units[2]), "a shield that recharged before the save comes back full");
        AssertEqual(0.001f, 2.5f, back.Units[3].ShieldSpent, "one still recharging keeps what it had spent");
        AssertEqual(0.001f, 1.5f, back.ShieldOf(back.Units[3]), "with what it had left");
        AssertEqual(0.001f, 2f, back.ShieldOf(back.Units[4]), "one partly recharged comes back with what it had regained");
        loaded.UState.SimSeconds = 1.0;
        AssertEqual(0.001f, 3f, back.ShieldOf(back.Units[4]), "and goes on recharging, its pause already over");
        AssertEqual(0.001f, 1.5f, back.ShieldOf(back.Units[3]), "while one hit just before the save still waits out its pause");
    }
}
