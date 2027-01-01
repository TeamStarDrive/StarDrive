using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.GameScreens.ShipDesign;
using Ship_Game.Gameplay;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;

namespace UnitTests.Troops;

/// <summary>
/// A faction names its troop designs in its race XML, its infantry by tier and its vehicles if it has any (3876, 3885):
/// its ships fill their squads as the Doctrine does, vehicles for the squads beyond their troop bays up to the number of
/// bays and infantry for the rest, and a pirate faction's squads take the tier its level gives its ships, a ship taking
/// the tier of the moment it is built (3881). The designs in FactionTroopDesigns are found by name but never offered to
/// an empire. A pirate faction or the Remnant naming no infantry, or naming a design that does not exist, is reported at
/// load (3878). A ship design with troop bays whose squads are all vehicles has a design issue, as vehicles never board
/// (3882).
/// </summary>
[TestClass]
public class FactionTroopDesignTests : StarDriveTest
{
    const string CarrierName = "TEST_Excalibur-Class Supercarrier";
    const string Barracks = "MarineBarracks2x2";
    const string Bay = "TroopAssaultBay";
    const string Tank = "Spider Tank";
    const string TankDesign = "TEST_FacTank";
    readonly Planet Home;

    public FactionTroopDesignTests()
    {
        LoadStarterShips(CarrierName);
        CreateUniverseAndPlayerEmpire();
        Home = AddHomeWorldToEmpire(new Vector2(200_000), Player);
    }

    [TestCleanup]
    public void RemoveTestDesigns() => ResourceManager.RemoveTroopDesignForTesting(TankDesign);

    Ship Carrier(Empire owner, int barracks, bool bays, string choice = null)
    {
        Assert.IsTrue(ResourceManager.Ships.GetDesign(CarrierName, out IShipDesign from), "setup: the carrier design");
        ShipDesign design = ((ShipDesign)from).GetClone($"{CarrierName} {barracks} {bays} {choice}");
        var slots = new Array<DesignSlot>();
        int kept = 0;
        foreach (DesignSlot slot in from.GetOrLoadDesignSlots())
        {
            if (slot.ModuleUID == Bay && !bays)
                continue;
            if (slot.ModuleUID == Barracks)
            {
                if (kept++ < barracks)
                    slots.Add(new DesignSlot(slot) { HangarShipUID = choice });
                continue;
            }
            slots.Add(slot);
        }
        design.SetDesignSlots(slots.ToArray(), updateRole: false);
        return SpawnShip(Ship.CreateNewShipTemplate(Empire.Void, design), owner, Home.Position + new Vector2(30_000));
    }

    static int Squads(Ship ship)
    {
        int squads = 0;
        foreach (ShipModule module in ship.Modules)
            squads += module.TroopsSupplied;
        return squads;
    }

    static int Aboard(Ship ship, string design) => ship.GetOurTroops().Count(t => t.Design == design);

    Empire Pirates(params string[] infantry)
    {
        CreateAMinorFaction("Corsairs");
        Faction.data.FactionInfantryDesigns = new(infantry);
        Faction.data.FactionVehicleDesigns = new();
        return Faction;
    }

    [TestMethod]
    public void AFactionsShipsCarryItsInfantryAndItsVehiclesForTheSquadsBeyondTheirBays()
    {
        CreateAMinorFaction("Remnant");
        Faction.data.FactionInfantryDesigns = new(new[] { "Wyvern Basic" });
        Faction.data.FactionVehicleDesigns = new(new[] { "Ancient Assault Drone Basic" });

        Ship carrier = Carrier(Faction, barracks: 8, bays: true);
        int squads = Squads(carrier), bays = carrier.Carrier.AllTroopBays.Length;
        Assert.IsTrue(bays > 0 && squads > 2 * bays, $"setup: more squads, {squads}, than twice the bays, {bays}");
        AssertEqual(bays, Aboard(carrier, "Ancient Assault Drone Basic"), "a vehicle squad for each bay, as the squads go past the bays");
        AssertEqual(squads - bays, Aboard(carrier, "Wyvern Basic"), "and the faction's infantry for the rest");

        Ship few = Carrier(Faction, barracks: 1, bays: true);
        AssertEqual(Squads(few), Aboard(few, "Wyvern Basic"), "a ship with no more squads than bays carries only infantry");
        Ship noBays = Carrier(Faction, barracks: 8, bays: false);
        AssertEqual(Squads(noBays), Aboard(noBays, "Wyvern Basic"), "and so does one with no bays to land vehicles from");

        Faction.data.FactionVehicleDesigns = new();
        Ship infantryOnly = Carrier(Faction, barracks: 8, bays: true);
        AssertEqual(Squads(infantryOnly), Aboard(infantryOnly, "Wyvern Basic"), "a faction naming no vehicles carries only infantry");
    }

    [TestMethod]
    public void APirateFactionsSquadsTakeTheTierItsLevelGivesItsShipsWhenEachShipIsBuilt()
    {
        Empire pirates = Pirates("Wyvern Basic", "Antlion Basic", "Skeleton Basic");
        UState.P.Difficulty = GameDifficulty.Brutal;
        pirates.Pirates.SetLevel(3);
        Ship early = Carrier(pirates, barracks: 2, bays: false);
        AssertEqual(Squads(early), Aboard(early, "Wyvern Basic"), "the first tier up to level 4");

        pirates.Pirates.SetLevel(6);
        AssertEqual("Antlion Basic", pirates.FactionTroopDesign(vehicle: false)?.Name, "the second up to level 9");
        pirates.Pirates.SetLevel(12);
        Ship late = Carrier(pirates, barracks: 2, bays: false);
        AssertEqual(Squads(late), Aboard(late, "Skeleton Basic"), "and the third above it");
        AssertEqual(Squads(early), Aboard(early, "Wyvern Basic"), "a ship built earlier keeps the squads it came with");

        pirates.Pirates.SetLevel(5);
        AssertEqual("Antlion Basic", pirates.FactionTroopDesign(vehicle: false)?.Name, "setup: level 5 is the second tier on Brutal");
        UState.P.Difficulty = GameDifficulty.Normal;
        AssertEqual("Wyvern Basic", pirates.FactionTroopDesign(vehicle: false)?.Name, "but the first on Normal, as for their ships");

        pirates.Pirates.SetLevel(4);
        UState.P.Difficulty = GameDifficulty.Brutal;
        Ship leveling = null;
        pirates.Pirates.SpawnForLevel(5, () => (leveling = Carrier(pirates, barracks: 2, bays: false)) != null);
        AssertEqual(Squads(leveling), Aboard(leveling, "Antlion Basic"), "a ship spawned as they reach a new tier has its squads");
        AssertEqual("Wyvern Basic", pirates.FactionTroopDesign(vehicle: false)?.Name, "and the tier is the level's again after it");

        pirates.data.FactionInfantryDesigns = new(new[] { "Antlion Basic" });
        pirates.Pirates.SetLevel(12);
        AssertEqual("Antlion Basic", pirates.FactionSquadDesign()?.Name, "a faction naming one design has it at every tier");
    }

    [TestMethod]
    public void AFactionNamingNoDesignsFillsItsSquadsWithItsBestInfantryNeverAVehicle()
    {
        Empire pirates = Pirates();
        pirates.UnlockEmpireTroop("Federation Gunship");
        pirates.UnlockEmpireTroop("Space Marine");
        Assert.IsTrue(ResourceManager.GetTroopTemplate("Federation Gunship", out Troop gunship) && ResourceManager.GetTroopTemplate("Space Marine", out Troop marine)
                      && gunship.SoftAttack >= marine.SoftAttack, "setup: the gunship, unlocked first, attacks soldiers as hard as the marines");
        AssertEqual("Space Marine", pirates.FactionSquadDesign()?.Troop, "the infantry, which can board");
    }

    [TestMethod]
    public void FactionDesignsAreFoundByNameButNeverOfferedToAnEmpire()
    {
        string[] factionDesigns = ResourceManager.MinorRaces.Cast<EmpireData>()
            .SelectMany(e => e.FactionInfantryDesigns.Concat(e.FactionVehicleDesigns))
            .Where(name => ResourceManager.GetTroopDesign(name, out TroopDesign d) && !d.IsPremade).ToArray();
        Assert.IsTrue(factionDesigns.Length > 0, "setup: the pirates name designs of their own");
        Player.UnlockEmpireTroop("Space Marine");
        Enemy.UnlockEmpireTroop("Vulfar Grunt");
        foreach (string name in factionDesigns)
        {
            Assert.IsTrue(ResourceManager.GetTroopDesign(name, out TroopDesign design), $"setup: {name} is found by name");
            Empire builder = design.Troop == "Space Marine" ? Player : Enemy;
            foreach (string weapon in design.Weapons.Concat(design.MoreWeapons.SelectMany(w => w)).Where(w => w.NotEmpty()))
                builder.UnlockEmpireGroundWeapon(weapon);
            foreach (string piece in design.Gear.Concat(design.MoreGear.SelectMany(g => g)).Where(g => g.NotEmpty()))
                builder.UnlockEmpireGroundGear(piece);
            Assert.IsFalse(builder.IsTroopDesignUnlocked(design), $"an empire with every piece of {name} still cannot build it");
            Assert.IsFalse(ResourceManager.TroopDesigns.Any(d => d.Name == name), $"{name} is not among the designs empires see");
            Assert.IsFalse(ResourceManager.IsUsableTroopDesignName(name), $"and no player design may take its name, {name}");
            Assert.IsFalse(Player.BuildListTroopDesigns("Space Marine", withObsolete: true).Any(d => d.Name == name)
                           || Enemy.BuildListTroopDesigns("Vulfar Grunt", withObsolete: true).Any(d => d.Name == name),
                           $"no empire may build {name}");
        }
    }

    static EmpireData Data(string name, bool pirate = false, bool remnant = false)
        => new() { Traits = new RacialTrait { Name = name }, IsPirateFaction = pirate, IsRemnantFaction = remnant };

    [TestMethod]
    public void APirateFactionOrTheRemnantNamingNoInfantryOrAMissingDesignIsReportedAtLoad()
    {
        AssertEqual(1, ResourceManager.WarnOfFactionTroopDesigns(Data("TEST_Pirates", pirate: true)),
                    "pirates naming no infantry");
        AssertEqual(1, ResourceManager.WarnOfFactionTroopDesigns(Data("TEST_Remnant", remnant: true)),
                    "the Remnant naming no infantry");
        AssertEqual(0, ResourceManager.WarnOfFactionTroopDesigns(Data("TEST_Faction")),
                    "a faction with no ships of its own need name none");
        var missing = Data("TEST_Pirates", pirate: true);
        missing.FactionInfantryDesigns.Add("Wyvern Basic");
        missing.FactionVehicleDesigns.Add("TEST_NoSuchDesign");
        AssertEqual(1, ResourceManager.WarnOfFactionTroopDesigns(missing), "a design that does not exist");
        var wrongKind = Data("TEST_Remnant", remnant: true);
        wrongKind.FactionInfantryDesigns.Add("Ancient Assault Drone Basic");
        wrongKind.FactionVehicleDesigns.Add("Wyvern Basic");
        AssertEqual(2, ResourceManager.WarnOfFactionTroopDesigns(wrongKind), "a vehicle listed as infantry, and infantry as a vehicle");
        foreach (EmpireData faction in ResourceManager.MinorRaces.Cast<EmpireData>())
            AssertEqual(0, ResourceManager.WarnOfFactionTroopDesigns(faction), $"vanilla's {faction.Name} names designs that exist");
    }

    [TestMethod]
    public void AShipDesignWithTroopBaysAndOnlyVehicleSquadsHasADesignIssue()
    {
        Player.UnlockEmpireTroop(Tank);
        ResourceManager.AddTroopDesignForTesting(new TroopDesign
        {
            Name = TankDesign, Troop = Tank, Weapons = ResourceManager.PremadeTroopDesign(Tank).Weapons, IsPlayerDesign = true,
            Gear = Empty<string>.Array, MoreGear = Empty<string[]>.Array, Ranges = Empty<string>.Array,
        });
        bool HasIssue(Ship ship)
        {
            var issues = new ShipDesignIssues(Universe, ship.ShipData);
            issues.CheckBoardingTroops(ship, ship.Carrier.AllTroopBays.Length);
            return issues.CurrentDesignIssues.Any(i => i.Type == DesignIssueType.NoBoardingTroops);
        }

        Ship tanksOnly = Carrier(Player, barracks: 1, bays: true, choice: TankDesign);
        Assert.IsTrue(Player.SquadDesignsFor(tanksOnly).All(d => d.Name == TankDesign), "setup: a ship whose squads are all tanks");
        Assert.IsTrue(HasIssue(tanksOnly), "cannot board, and the design screen says so");
        Assert.IsFalse(HasIssue(Carrier(Player, barracks: 1, bays: true)), "a ship with infantry has no such issue");
        Assert.IsFalse(HasIssue(Carrier(Player, barracks: 1, bays: false, choice: TankDesign)), "nor one with no troop bays");
    }
}
