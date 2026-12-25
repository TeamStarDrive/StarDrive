using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;
using Ship_Game.GameScreens.Armory;
using Vector2 = SDGraphics.Vector2;
using static UnitTests.Troops.FieldSetup;

namespace UnitTests.Troops;

/// <summary>
/// Medkits and repair kits: in a fight, each living wearer heals the most wounded living unit anywhere in its squad
/// at its HealPerSecond, never bringing the dead back (3182), and only while its planet has a fight (3183). Five vanilla
/// kits in the gear slot; a squad's strength counts 20 s of its kits' healing as HP, and the AI's automatic design
/// weighs kits against shields that way (3184).
/// </summary>
[TestClass]
public class GroundKitTests : StarDriveTest
{
    const string Kit = "TEST_Kit";
    const string BigKit = "TEST_BigKit";
    const string KitShield = "TEST_KitShield";
    const string RepairKit = "TEST_RepairKit";
    const string Projector = "TEST_Projector";
    readonly Planet Homeworld;

    public GroundKitTests()
    {
        CreateUniverseAndPlayerEmpire();
        UState.Paused = false;
        Universe.NotificationManager = new NotificationManager(Universe.ScreenManager, Universe);
        Homeworld = AddHomeWorldToEmpire(new Vector2(200_000), Player);
        Player.UnlockEmpireTroop("Space Marine");
        Player.UnlockEmpireTroop("Spider Tank");
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = Kit, Group = GroundGear.HealingGroup, GroundMount = GroundMount.Infantry, HealPerSecond = 0.05f, GroundCost = 1.5f,
        });
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = BigKit, Group = GroundGear.HealingGroup, GroundMount = GroundMount.Infantry, HealPerSecond = 0.1f, GroundCost = 3f,
        });
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = KitShield, Group = GroundGear.ShieldGroup, GroundMount = GroundMount.Infantry, ShieldPowerMax = 4f,
            ShieldRechargeRate = 1f, ShieldRechargeDelay = 4f, GroundSpeed = -0.25f, GroundCost = 2f,
        });
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = RepairKit, Group = GroundGear.HealingGroup, GroundMount = GroundMount.Vehicle, HealPerSecond = 0.4f, GroundCost = 4f,
        });
        ResourceManager.AddGroundGearForTesting(new GroundGear
        {
            UID = Projector, Group = GroundGear.ShieldGroup, GroundMount = GroundMount.Vehicle, ShieldPowerMax = 10f,
            ShieldRechargeRate = 3f, ShieldRechargeDelay = 4f, GroundSpeed = -0.25f, GroundCost = 6f,
        });
    }

    [TestCleanup]
    public void RemoveTestContent()
    {
        foreach (string uid in new[] { "TEST_BadKit", Kit, BigKit, KitShield, RepairKit, Projector })
            ResourceManager.RemoveGroundGearForTesting(uid);
    }

    static TroopDesign Marines(string gear)
        => TroopDesign.Parse("x", $"Version=4\nName=TEST_Kitted\nTroop=Space Marine\nWeapons=Basic Rifle\nGear={gear}\n");

    static GroundGear Piece(string uid) => ResourceManager.GetGroundGearOrNull(uid);

    Troop Squad(TroopDesign design, Empire owner)
    {
        Assert.IsTrue(ResourceManager.TryCreateTroop(design, owner, out Troop squad), "setup: the squad");
        return squad;
    }

    [TestMethod]
    public void EveryVanillaKitLoadsInTheGearSlotWithItsHealingCostTechAndPicture()
    {
        var expected = new (string uid, GroundMount mount, string tech)[]
        {
            ("Medkit", GroundMount.Infantry, "SustainedWarefare"),
            ("Field Surgery Kit", GroundMount.Infantry, "Rapid Cloning"),
            ("Repair Kit", GroundMount.Vehicle, "Fleet Supply"),
        };
        AssertEqual(expected.Length, ResourceManager.AllGroundGear.Count(p => p.HealPerSecond > 0f && !p.UID.StartsWith("TEST_")), "three kits (3184)");
        Assert.IsNull(Piece("Nanite Medkit") ?? Piece("Nanite Repair Swarm"), "the nanite kits are gone (3215)");
        foreach ((string uid, GroundMount mount, string tech) in expected)
        {
            GroundGear piece = Piece(uid);
            Assert.IsNotNull(piece, $"{uid} loads");
            Assert.AreEqual("Healing", piece.Group, uid + " is a kit, and a unit wears one");
            Assert.AreEqual(mount, piece.GroundMount, uid);
            Assert.IsTrue(piece.HealPerSecond > 0f && piece.GroundCost > 0f, $"{uid} heals, at a cost");
            Assert.AreEqual(Localizer.Token(piece.NameIndex), piece.DisplayName, uid);
            Assert.IsTrue(ResourceManager.Tech(tech).GroundGearUnlocked.Any(g => g.Name == uid), $"{tech} unlocks {uid}");
            Assert.AreEqual("GroundGear/" + uid.Replace(" ", ""), piece.Picture, $"{uid} has its picture (3266)");
            Assert.IsTrue(piece.PictureTexture is { Width: 96, Height: 96 }, $"{uid}'s is 2x2 tiles, 96 x 96");
        }
        UnlockItem shown = UnlockItem.CreateUnlocksList(ResourceManager.Tech("SustainedWarefare"), Player)
                                     .First(u => u.groundGear?.UID == "Medkit");
        Assert.AreEqual(UnlockItem.GroundGearStats(Piece("Medkit")), shown.Description, "the research screen gives its stats");
        Assert.AreEqual("Each wearer heals the squad's most wounded 0.05 HP per second in a fight.", UnlockItem.GroundGearStats(Piece(Kit)));
    }

    void FightWith(Troop squad)
    {
        DisarmBuildings(Homeworld);
        Troop enemies = Squad(Marines("-"), Enemy);
        Homeworld.AddTroop(squad);
        Homeworld.AddTroop(enemies);
        foreach (TroopUnit unit in squad.Units.Concat(enemies.Units))
            unit.Weapon = null;
    }

    [TestMethod]
    public void InAFightEachWearerHealsTheMostWoundedLivingUnitOfItsSquad()
    {
        Troop squad = Squad(Marines(Kit + "; -"), Player);
        AssertEqual(0.001f, 4 * 0.05f, squad.SquadHealRate(livingOnly: true), "setup: team 1's four soldiers carry medkits");
        float max = squad.UnitMaxHP;
        squad.Units[7].HP = 8f;
        squad.Units[10].HP = 5f;
        squad.Units[11].HP = 0f;
        FightWith(squad);
        Assert.IsTrue(GroundFight.Update(Homeworld, 1f), "setup: a fight runs");
        AssertEqual(0.001f, 5f + 0.2f, squad.Units[10].HP, "the most wounded unit, in another team, gets the second's healing (3182)");
        AssertEqual(0.001f, 8f, squad.Units[7].HP, "a less wounded one waits");
        AssertEqual(0f, squad.Units[11].HP, "the dead stay dead");

        GroundFight.Update(Homeworld, 1000f);
        AssertEqual(0.001f, max, squad.Units[10].HP, "a long fight heals the wounded to full");
        AssertEqual(0.001f, max, squad.Units[7].HP, "one after another");
        Assert.IsTrue(squad.Units.All(u => u.HP <= max), "and never past it");

        for (int i = 0; i < 4; ++i)
            squad.Units[i].HP = 0f;
        squad.Units[10].HP = 5f;
        GroundFight.Update(Homeworld, 1f);
        AssertEqual(5f, squad.Units[10].HP, "dead wearers heal nobody");
    }

    [TestMethod]
    public void KitsHealOnlyWhileTheirPlanetHasAFight()
    {
        Troop squad = Squad(Marines("Medkit"), Player);
        squad.Units[5].HP = 4f;
        Homeworld.AddTroop(squad);
        Assert.IsFalse(GroundFight.Update(Homeworld, 5f), "setup: no fight on the planet");
        AssertEqual(4f, squad.Units[5].HP, "no fight, no healing (3183)");
    }

    [TestMethod]
    public void AStrengthCountsTwentySecondsOfHealingAndTheAIWeighsKitsAgainstShields()
    {
        Troop plain = Squad(Marines("-"), Player);
        Troop kitted = Squad(Marines(Kit), Player);
        IWeaponTemplate rifle = kitted.UnitWeapon(kitted.Units[0]);
        float speed = kitted.SpeedOf(kitted.Units[0]);
        AssertEqual(0.01f, Troop.StrengthOf(plain.MaxHP + Piece(Kit).HealPerSecond * kitted.TotalUnits * Troop.ReferenceHealTime, RatedDamagePerSecond(plain, Player, rifle), 0f, false,
                                            speed: speed),
                    kitted.FormulaStrengthFor(Player), "20 s of the kits' healing counts as HP (3184)");
        AssertEqual(0.01f, Troop.StrengthOf(plain.MaxHP + Piece(Kit).HealPerSecond * kitted.TotalUnits * Troop.ReferenceHealTime, RatedDamagePerSecond(kitted, Player, rifle), 0f, false,
                                            speed: speed),
                    kitted.FormulaStrength(livingOnly: false), "in its full strength");
        AssertEqual(0.01f, kitted.ActualStrengthMax, kitted.Strength, "and in its strength while unhurt");

        Enemy.UnlockEmpireTroop("Space Marine");
        Enemy.UnlockEmpireTroop("Spider Tank");
        Enemy.UnlockEmpireGroundGear(Kit);
        Assert.AreEqual(Kit, Enemy.ReferenceTroopDesign("Space Marine").GearOf(0), "a kit when it is the only gear");
        Enemy.UnlockEmpireGroundGear(BigKit);
        Assert.AreEqual(BigKit, Enemy.ReferenceTroopDesign("Space Marine").GearOf(0), "the kit that heals more, though it costs more");
        Enemy.UnlockEmpireGroundGear(KitShield);
        Assert.AreEqual(KitShield, Enemy.ReferenceTroopDesign("Space Marine").GearOf(0),
                        "a shield of 4 beats a medkit's 1 HP in 20 s");
        Enemy.UnlockEmpireGroundGear(Projector);
        Enemy.UnlockEmpireGroundGear(RepairKit);
        Assert.AreEqual(RepairKit, Enemy.ReferenceTroopDesign("Spider Tank").GearOf(0),
                        "8 repaired HP behind a tank's armor beat a projector's shield of 10");
    }

    [TestMethod]
    public void TheArmoryShowsAKitsHealingAndBadNumbersAreMadeValid()
    {
        bool paused = UState.Paused;
        var screen = new ArmoryScreen(Universe, null);
        try
        {
            screen.LoadContent();
            Assert.IsTrue(ResourceManager.GetTroopTemplate("Space Marine", out Troop marine), "setup: the Space Marine");
            Assert.IsTrue(screen.Editor.NewDesign(marine), "setup: a marine design");
            var rows = new Map<GameText, string>();
            screen.PieceStatRows(Piece(BigKit), (label, value) => rows.Add(label, value));
            Assert.AreEqual("0.1 HP per second", rows[GameText.ItemHeals]);
            Assert.IsFalse(rows.ContainsKey(GameText.ItemShieldPower), "no shield row for a kit");
        }
        finally
        {
            screen.Dispose();
            UState.Paused = paused;
        }

        var bad = new GroundGear { UID = "TEST_BadKit", GroundMount = GroundMount.Infantry, HealPerSecond = -1f };
        Assert.IsTrue(ResourceManager.AddLoadedGroundGear(bad));
        AssertEqual(0f, bad.HealPerSecond, "negative healing is none");
    }
}
