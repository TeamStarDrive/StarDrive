using System;
using SDGraphics;
using SDUtils;
using Ship_Game.Data.Serialization;
using Ship_Game.Ships;
using Ship_Game.Utils;

namespace Ship_Game
{
    public static class AirDefense
    {
        public const float MostChance = 75f;
        public const float CutPerLevel = 0.05f;
        public const float FlightSeconds = 5f;
        public const float GroundSeconds = 1f;
        public const float TakeOffSeconds = 2f;
        public const float EarliestHit = 0.5f;
        public const float LatestHit = 4f;
        public const float FallSeconds = 1.5f;
        public const float CrashChance = 50f;
        public const float ChancePerBombMinute = 5f;
        public const float TroopShipPenalty = 5f;

        // the planet's chance, a troop ship's raised by TroopShipPenalty up to MostChance, less a share of it for each level
        public static float ChanceAgainst(Planet planet, Troop squad, Ship craft)
        {
            float chance = planet.InterceptChance;
            if (chance > 0f && craft != null && !ComesDownInShuttle(craft))
                chance = Math.Min(chance + TroopShipPenalty, MostChance);
            return chance * (1f - CutPerLevel * squad.Level).LowerBound(0f);
        }

        // an assault shuttle, a carrier's shuttle or a carrier sending its squads down in its shuttles
        public static bool ComesDownInShuttle(Ship ship)
            => ship.IsDefaultAssaultShuttle || ship.IsHangarShip || ship.Carrier.HasActiveTroopBays;

        public static float LandingChance(Planet planet, Troop squad)
        {
            Empire owner = planet.Owner;
            if (owner == null || !squad.Loyalty.IsAtWarWith(owner) || squad.HostShip is not { } ship
                || ship.ShipData.Role != RoleName.troop && !ship.Carrier.HasActiveTroopBays)
                return 0f;
            return ChanceAgainst(planet, squad, ship);
        }

        public static float SeenChance(Planet planet, Empire empire)
            => planet.Owner != null && !GroundFight.OnOwnersSide(empire, planet) && planet.IsExploredBy(empire)
                ? planet.InterceptChance : 0f;

        public static float LossFactor(Planet planet, Empire empire)
            => (1f / (1f - SeenChance(planet, empire) / 100f)).UpperBound(empire.DifficultyModifiers.AirDefenseLossCap);

        public static int BombMinutesAgainst(Planet planet, Empire empire)
            => (int)(SeenChance(planet, empire) / ChancePerBombMinute);

        public static bool Intercepts(Building b) => GroundFight.StandsInFight(b) && b.ActualInterceptChance > 0f;

        public static bool TryStartApproach(Ship craft, Planet planet, out bool refused)
        {
            refused = false;
            Troop squad = SquadAboard(craft, planet);
            Empire owner = planet.Owner;
            if (squad == null || owner != null && owner != craft.Loyalty && !craft.Loyalty.IsAtWarWith(owner))
                return false;

            GroundField field = planet.Troops.Field;
            bool hostile = !GroundFight.OnOwnersSide(squad, planet);
            if (!hostile && !field.Fighting)
                return false;
            if (planet.RoomForSquads(squad.Loyalty) <= ComingIn(planet, squad.Loyalty))
            {
                refused = true;
                return false;
            }

            RandomBase random = planet.Random;
            bool hit = hostile && random.RollDice(ChanceAgainst(planet, squad, craft));
            float hitAt = hit ? random.Float(EarliestHit, LatestHit) : 0f;
            bool blownUp = hit && !random.RollDice(CrashChance);
            float lane = random.Float(GroundFight.EntrySpread, GroundFight.FieldDepth - GroundFight.EntrySpread);
            var spot = hostile
                ? new Vector2(random.Float(GroundFight.EntrySpread, GroundFight.StagingWidth - GroundFight.EntrySpread), lane)
                : new Vector2(GroundFight.FieldWidth - GroundFight.EntrySpread / 2f, lane);
            Vector2 fallSpot = hit
                ? new Vector2(random.Float(GroundFight.StagingWidth, GroundFight.FieldWidth), random.Float(0f, GroundFight.FieldDepth))
                : Vector2.Zero;
            field.AddApproach(new FieldApproach(craft, squad, hostile, spot, hitAt, blownUp, fallSpot));
            if (hostile)
                GroundFight.StartForApproach(planet, squad);
            planet.SetInGroundCombat(squad.Loyalty);
            return true;
        }

        static int ComingIn(Planet planet, Empire empire)
        {
            FieldApproach[] approaches = planet.Troops.Field.Approaches;
            if (approaches == null)
                return 0;
            bool ownersSide = GroundFight.OnOwnersSide(empire, planet);
            int count = 0;
            for (int i = 0; i < approaches.Length; ++i)
            {
                FieldApproach approach = approaches[i];
                if (approach.Landed || approach.HitAt > 0f || approach.Squad == null)
                    continue;
                Empire loyalty = approach.Squad.Loyalty;
                if (ownersSide ? GroundFight.OnOwnersSide(loyalty, planet) : loyalty == empire || loyalty.IsAlliedWith(empire))
                    ++count;
            }
            return count;
        }

        static Troop SquadAboard(Ship craft, Planet planet)
        {
            var troops = craft.GetOurTroops();
            for (int i = 0; i < troops.Count; ++i)
                if (troops[i].MayLandOn(planet))
                    return troops[i];
            return null;
        }

        public static void Update(Planet planet, float dt)
        {
            GroundField field = planet.Troops.Field;
            FieldApproach[] approaches = field.Approaches;
            if (approaches == null)
                return;

            for (int i = 0; i < approaches.Length; ++i)
            {
                FieldApproach approach = approaches[i];
                approach.Seconds += dt;
                if (approach.HitAt > 0f)
                {
                    if (!approach.Hit && approach.Seconds >= approach.HitAt)
                        ShootDown(approach);
                    if (approach.Seconds >= approach.HitAt + FallSeconds)
                    {
                        Crash(planet, approach);
                        field.RemoveApproach(approach);
                    }
                    continue;
                }

                if (!approach.Landed && approach.Seconds >= FlightSeconds)
                    Land(planet, field, approach);
                if (approach.Seconds >= FlightSeconds + GroundSeconds + TakeOffSeconds)
                    field.RemoveApproach(approach);
            }
        }

        static void ShootDown(FieldApproach approach)
        {
            approach.Hit = true;
            if (approach.Craft is not { Active: true } craft)
                return;
            craft.QueueTotalRemoval();
            craft.Mothership?.OnLaunchedShipDie(craft);
        }

        static void Crash(Planet planet, FieldApproach approach)
        {
            float radius = GroundField.CrashRadius(approach.SurfaceArea);
            if (approach.BlownUp || !planet.Troops.Field.Fighting)
                return;
            planet.Universe.Screen?.QueueFieldBurst(planet, approach.FallSpot, radius, sound: true);
            GroundField.CrashAt(planet, approach.FallSpot, radius);
            planet.Troops.Field.LeaveWreck(approach);
        }

        static void Land(Planet planet, GroundField field, FieldApproach approach)
        {
            try
            {
                field.EntrySpot = approach.Spot;
                if (approach.Craft is { Active: true } craft)
                    craft.LandTroopsAfterTouchdown(planet);
            }
            finally
            {
                field.EntrySpot = null;
                approach.Landed = true;
            }
        }

        public static bool HostileComingIn(Planet planet)
        {
            FieldApproach[] approaches = planet.Troops.Field.Approaches;
            if (approaches == null)
                return false;
            for (int i = 0; i < approaches.Length; ++i)
            {
                FieldApproach approach = approaches[i];
                if (approach.Hostile && !approach.Landed && approach.Squad != null && GroundFight.Fights(planet, approach.Squad))
                    return true;
            }
            return false;
        }
    }

    [StarDataType]
    public sealed class FieldApproach
    {
        [StarData] public readonly Ship Craft;
        [StarData] public readonly Troop Squad;
        [StarData] public readonly Empire Loyalty;
        [StarData] public readonly bool Shuttle;
        [StarData] public readonly bool Hostile;
        [StarData] public readonly float SurfaceArea;
        [StarData] public readonly Vector2 Spot;
        [StarData] public readonly float HitAt;
        [StarData] public readonly bool BlownUp;
        [StarData] public readonly Vector2 FallSpot;
        [StarData] public float Seconds;
        [StarData] public bool Landed;
        [StarData] public bool Hit;

        public FieldApproach()
        {
        }

        public FieldApproach(Ship craft, Troop squad, bool hostile, Vector2 spot, float hitAt, bool blownUp, Vector2 fallSpot)
        {
            Craft = craft;
            Squad = squad;
            Loyalty = craft.Loyalty;
            Shuttle = craft.IsDefaultAssaultShuttle || craft.IsHangarShip;
            Hostile = hostile;
            SurfaceArea = craft.SurfaceArea;
            Spot = spot;
            HitAt = hitAt;
            BlownUp = blownUp;
            FallSpot = fallSpot;
        }

        public bool Released => Hit || Seconds >= AirDefense.FlightSeconds + AirDefense.GroundSeconds;
    }
}
