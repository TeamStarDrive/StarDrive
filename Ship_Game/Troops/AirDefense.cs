using System;
using System.Collections.Generic;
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
        public const float FallCarry = 0.3f;
        public const float CrashChance = 50f;
        public const float ChancePerBombMinute = 5f;
        public const float TroopShipPenalty = 5f;
        public const float EntryOut = 30f;
        public const float EntryHeight = 70f;
        public const float TakeOffHeight = 160f;
        const float GlideExponent = 3f;
        const float DescentExponent = 2f;
        const int CrashTimeSteps = 30;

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
            bool blownUp = hit && !random.RollDice(CrashChance);
            float lane = random.Float(GroundFight.EntrySpread, GroundFight.FieldDepth - GroundFight.EntrySpread);
            var spot = hostile
                ? new Vector2(random.Float(GroundFight.EntrySpread, GroundFight.StagingWidth - GroundFight.EntrySpread), lane)
                : new Vector2(GroundFight.FieldWidth - GroundFight.EntrySpread / 2f, lane);
            float hitAt = 0f;
            Vector2 fallSpot = Vector2.Zero;
            if (blownUp)
            {
                hitAt = random.Float(EarliestHit, LatestHit);
            }
            else if (hit)
            {
                fallSpot = new Vector2(random.Float(GroundFight.StagingWidth, FarthestFallX(spot)),
                                       random.Float(0f, GroundFight.FieldDepth));
                hitAt = CrashHitTime(spot, fallSpot.X);
            }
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

        public static float EntryXOf(bool hostile) => hostile ? GroundFight.FieldWidth + EntryOut : -EntryOut;

        public static Vector3 CourseAt(FieldApproach approach, float seconds) => CourseAt(approach.Spot, approach.Hostile, seconds);

        public static Vector3 CourseAt(Vector2 spot, bool hostile, float seconds)
        {
            if (seconds < FlightSeconds)
            {
                float left = 1f - Math.Max(seconds / FlightSeconds, 0f);
                return new Vector3(spot.X + (EntryXOf(hostile) - spot.X) * MathF.Pow(left, GlideExponent), spot.Y,
                                   EntryHeight * MathF.Pow(left, DescentExponent));
            }
            float up = ((seconds - FlightSeconds - GroundSeconds) / TakeOffSeconds).Clamped(0f, 1f);
            return new Vector3(spot.X, spot.Y, TakeOffHeight * up * up);
        }

        public static float FallShare(FieldApproach approach, float seconds)
            => ((seconds - approach.HitAt) / FallSeconds).Clamped(0f, 1f);

        public static Vector3 FallAt(FieldApproach approach, float seconds)
        {
            Vector3 from = CourseAt(approach, approach.HitAt);
            float t = FallShare(approach, seconds);
            float along = t * (2f - t);
            return new Vector3(from.X + (approach.FallSpot.X - from.X) * along, from.Y + (approach.FallSpot.Y - from.Y) * along,
                               from.Z * (1f - t * t));
        }

        public static bool Falling(FieldApproach approach, float seconds) => approach.HitAt > 0f && seconds >= approach.HitAt;

        public static Vector3 FlightAt(FieldApproach approach, float seconds)
            => !Falling(approach, seconds) ? CourseAt(approach, seconds)
             : approach.BlownUp ? CourseAt(approach, approach.HitAt) : FallAt(approach, seconds);

        // where an attacker's craft hit at that time comes down, carried on by a share of its speed
        public static float FallX(Vector2 spot, float hitAt)
        {
            float left = 1f - hitAt / FlightSeconds;
            float speed = (EntryXOf(true) - spot.X) * GlideExponent * MathF.Pow(left, GlideExponent - 1f) / FlightSeconds;
            return CourseAt(spot, true, hitAt).X - FallCarry * speed * FallSeconds / 2f;
        }

        public static float TimeOver(Vector2 spot, float x)
            => FlightSeconds * (1f - MathF.Pow((x - spot.X) / (EntryXOf(true) - spot.X), 1f / GlideExponent));

        public static float FarthestFallX(Vector2 spot) => FallX(spot, TimeOver(spot, GroundFight.FieldWidth));

        public static float CrashHitTime(Vector2 spot, float fallX)
        {
            float early = TimeOver(spot, GroundFight.FieldWidth), late = TimeOver(spot, GroundFight.StagingWidth);
            for (int i = 0; i < CrashTimeSteps; ++i)
            {
                float middle = (early + late) / 2f;
                if (FallX(spot, middle) > fallX)
                    early = middle;
                else
                    late = middle;
            }
            return (early + late) / 2f;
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
        [StarData] public readonly string Style;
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
            Style = craft.ShipData.ShipStyle;
            Shuttle = craft.IsDefaultAssaultShuttle || craft.IsHangarShip || SomeRacesShuttle(craft);
            Hostile = hostile;
            SurfaceArea = craft.SurfaceArea;
            Spot = spot;
            HitAt = hitAt;
            BlownUp = blownUp;
            FallSpot = fallSpot;
        }

        public bool Released => Hit || Seconds >= AirDefense.FlightSeconds + AirDefense.GroundSeconds;

        static bool SomeRacesShuttle(Ship craft)
        {
            IReadOnlyList<Empire> empires = craft.Universe.Empires;
            for (int i = 0; i < empires.Count; ++i)
                if (empires[i].data.DefaultAssaultShuttle == craft.Name)
                    return true;
            return false;
        }
    }
}
