using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SDUtils;
using Ship_Game;
using Ship_Game.Gameplay;

namespace UnitTests.Troops;

static class FieldSetup
{
    public const float BattleX = GroundFight.StagingWidth + 10f;

    public static void DisarmBuildings(Planet p, Building except = null)
    {
        foreach (Building b in p.Buildings)
            if (b != except)
                b.Attackable = false;
        foreach (Building b in p.Buildings)
            Assert.IsTrue(b == except || !GroundFight.StandsInFight(b), "setup: no other combat building stands");
    }

    public static Building ArmedBuilding(Planet p)
    {
        foreach (Building b in p.Buildings)
            if (GroundFight.StandsInFight(b) && b.GroundSlots > 0)
                return b;
        throw new AssertFailedException("setup: no armed combat building on the planet");
    }

    public static Building OnlyArmedBuilding(Planet p)
    {
        Building b = ArmedBuilding(p);
        DisarmBuildings(p, except: b);
        return b;
    }

    public static string PlainBuilding()
        => ResourceManager.BuildingsDict.Values.First(b => b.Scrappable && !b.IsBiospheres && !b.Attackable).Name;

    public const string PeaGun = "TEST_PeaGun";

    // the empire's reference enemies become a Space Marine, a Federation Battle Tank and a Federation Gunship squad wearing
    // nothing, with the health and speed set here, whose guns reach 30 and do next to no harm: a combat building's
    // reference fight against them is decided by how soon it kills them from where they stop; RemoveHarmlessReferenceGun
    // cleans up after
    public static void GiveHarmlessReferenceEnemies(Empire empire)
    {
        if (ResourceManager.GetGroundWeaponOrNull(PeaGun) == null)
        {
            ResourceManager.AddGroundWeaponForTesting(new WeaponTemplate
            {
                UID = PeaGun, Name = PeaGun, GroundDamageSoft = 0.001f, GroundDamageHard = 0.001f, HitChance = 100f, FireDelay = 1f,
                GroundEffectiveRange = 30f, GroundMaxRange = 30f, GroundMount = GroundMount.Any,
            });
        }
        empire.SetReferenceSquadsForTesting(Harmless("Space Marine", empire, hp: 20f, speed: 5f),
                                            Harmless("Federation Battle Tank", empire, hp: 200f, speed: 10f),
                                            Harmless("Federation Gunship", empire, hp: 120f, speed: 30f));
    }

    static Troop Harmless(string body, Empire owner, float hp, float speed)
    {
        Troop squad = ResourceManager.CreateTroop(body, owner);
        squad.UnitHP = hp;
        squad.UnitSpeed = speed;
        squad.UnitArmor = 0;
        squad.UnitAPResist = 0;
        foreach (TroopUnit unit in squad.Units)
        {
            unit.Weapon = PeaGun;
            unit.MoreWeapons = null;
            TakeOffPieces(unit);
        }
        return squad;
    }

    public static void RemoveHarmlessReferenceGun() => ResourceManager.RemoveGroundWeaponForTesting(PeaGun);

    public static PlanetGridSquare PlaceBuilding(Planet p, PlanetGridSquare tile)
    {
        tile.PlaceBuilding(ResourceManager.CreateBuilding(p, PlainBuilding()), p);
        Assert.IsTrue(tile.BuildingOnTile, "setup: a building on the tile");
        return tile;
    }

    public static PlanetGridSquare PlaceArmedBuilding(Planet p, PlanetGridSquare tile)
    {
        string armed = ResourceManager.BuildingsDict.Values.First(b => Building.GroundSlotsOf(b) > 0 && !b.IsCapitalOrOutpost).Name;
        tile.PlaceBuilding(ResourceManager.CreateBuilding(p, armed), p);
        Assert.IsTrue(GroundFight.StandsInFight(tile.Building) && tile.Building.GroundSlots > 0, "setup: an armed combat building on the tile");
        return tile;
    }

    public static void AddUnarmedCombatBuildings(Planet p, int count)
    {
        foreach (PlanetGridSquare tile in p.TilesList)
        {
            if (count == 0)
                break;
            if (tile.BuildingOnTile)
                continue;
            Building b = PlaceBuilding(p, tile).Building;
            b.Attackable = true;
            Assert.AreEqual(0, b.GroundSlots, "setup: a combat building with no weapons");
            --count;
        }
        Assert.AreEqual(0, count, "setup: room for the buildings");
    }

    public static PlanetGridSquare TileOf(Planet p, Building b)
    {
        foreach (PlanetGridSquare tile in p.TilesList)
            if (tile.Building == b)
                return tile;
        throw new AssertFailedException("setup: the building stands on no tile");
    }

    public static PlanetGridSquare EmptyTile(Planet p, int skip = 0)
    {
        foreach (PlanetGridSquare tile in p.TilesList)
            if (tile.NoBuildingOnTile && skip-- == 0)
                return tile;
        throw new AssertFailedException("setup: no empty tile");
    }

    public static void Deploy(Troop troop, float x = BattleX)
    {
        foreach (TroopUnit unit in troop.Units)
            unit.X = x;
    }

    public static void Deploy(Troop troop, float x, float y)
    {
        foreach (TroopUnit unit in troop.Units)
        {
            unit.X = x;
            unit.Y = y;
        }
    }

    public static void PutPiece(TroopUnit unit, int slot, string uid)
    {
        if (slot == 0)
            unit.Equipment = uid;
        else
            unit.MoreGear[slot - 1] = uid;
    }

    public static void TakeOffArmor(TroopUnit unit)
    {
        for (int p = 0; p < unit.Pieces; ++p)
            if (Troop.PieceOf(unit, p)?.Group == GroundGear.ArmorGroup)
                PutPiece(unit, p, null);
    }

    public static void TakeOffPieces(TroopUnit unit)
    {
        for (int p = 0; p < unit.Pieces; ++p)
            PutPiece(unit, p, null);
    }

    public static string ArmorWornBy(TroopDesign design, int figure)
    {
        for (int s = 0; s < Troop.MostGearSlots; ++s)
            if (ResourceManager.GetGroundGear(design.GearAt(figure, s), out GroundGear piece) && piece.Group == GroundGear.ArmorGroup)
                return piece.UID;
        return null;
    }

    public static bool WearsPiece(TroopDesign design, int figure, string uid)
    {
        for (int s = 0; s < Troop.MostGearSlots; ++s)
            if (design.GearAt(figure, s) == uid)
                return true;
        return false;
    }

    public static float RatedDamagePerSecond(Troop squad, Empire empire, IWeaponTemplate weapon)
        => (squad.GroundDamagePerSecond(empire, hard: false) * GroundFight.HitChanceFactor(weapon, 0f, GroundFight.ReferenceSoldierSpeed)
          + squad.GroundDamagePerSecond(empire, hard: true) * GroundFight.HitChanceFactor(weapon, 0f, GroundFight.ReferenceVehicleSpeed)) / 2f;

    public static void SetWar(Empire a, Empire b, bool atWar)
    {
        a.GetRelations(b).AtWar = atWar;
        b.GetRelations(a).AtWar = atWar;
    }

    public static void Ally(Empire a, Empire b)
    {
        a.GetRelations(b).Treaty_Alliance = true;
        b.GetRelations(a).Treaty_Alliance = true;
    }

    sealed class FixedRandom : Ship_Game.Utils.RandomBase
    {
        public FixedRandom(double value) : base(1) => Rand = new FixedSource(value);
        protected override System.Random Rand { get; }

        sealed class FixedSource : System.Random
        {
            readonly double Value;
            public FixedSource(double value) => Value = value;
            protected override double Sample() => Value;
            public override double NextDouble() => Value;
            public override int Next() => (int)(int.MaxValue * Value);
            public override int Next(int maxValue) => (int)(maxValue * Value);
            public override int Next(int minValue, int maxValue) => minValue + (int)((maxValue - minValue) * Value);
        }
    }

    // every roll of the planet's dice gives this value, from 0 to 1
    public static void RollAlways(Planet p, double value)
        => typeof(SolarSystemBody).GetField(nameof(SolarSystemBody.Random))!.SetValue(p, new FixedRandom(value));
}
