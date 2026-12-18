using Ship_Game.Gameplay;
using System;
using System.Linq;
using SDGraphics;
using SDUtils;
using Ship_Game.GameScreens.DiplomacyScreen;
using Ship_Game.Data.Serialization;
using System.Collections.Generic;
using Ship_Game.Utils;

// ReSharper disable once CheckNamespace
namespace Ship_Game
{
    [StarDataType]
    public class TroopManager // Refactored by Fat Bastard. Feb 6, 2019
    {
        [StarData] readonly Planet Ground;
        [StarData] readonly Array<Troop> TroopsHere = new();

        // optimized bit-set for which faction troops are present here
        [StarData] SmallBitSet FactionTroopsPresentHere;

        Empire Owner => Ground.Owner;
        public int Count => TroopsHere.Count;

        public bool RecentCombat => InCombatTimer > 0f && ForeignTroopHere(Owner);
        bool NoTroopsOnPlanet  => TroopsHere.IsEmpty;

        public bool GroundBattle
        {
            get
            {
                Empire owner = Owner;
                if (owner == null || !ForeignTroopHere(owner))
                    return false;
                lock (TroopsHere)
                {
                    for (int i = 0; i < TroopsHere.Count; ++i)
                        if (TileFight.AtWar(TroopsHere[i].Loyalty, owner))
                            return true;
                }
                return false;
            }
        }

        Array<PlanetGridSquare> TilesList => Ground.TilesList;
        SolarSystem ParentSystem => Ground.System;

        // TODO: refactor these getters
        public bool WeAreInvadingHere(Empire us) => Ground.Owner != us && WeHaveTroopsHere(us);
        public bool MightBeAWarZone(Empire us) => RecentCombat || Ground.SpaceCombatNearPlanet || ForeignTroopHere(us);
        public float OwnerTroopStrength
        {
            get
            {
                lock (TroopsHere)
                    return TroopsHere.Sum(troop => troop.Loyalty == Owner ? troop.Strength : 0);
            }
        }

        public int NumDefendingTroopCount => NumTroopsHere(Owner);

        public int NumTroopsCanLaunchFor(Empire empire)
        {
            lock (TroopsHere)
                return TroopsHere.Count(t => t.Loyalty == empire && t.CanLaunch);
        }

        [StarData]  float InCombatTimer;
        [StarData]  float GroundTurnTimer;
        int NumInvadersLast;
        bool Init = true; // Force initial timers update in case of combat when the class is created

        public float SecondsToNextTurn => Math.Max(GroundTurnTimer, 0f);
        public int WholeSecondsToNextTurn => (int)Math.Ceiling(SecondsToNextTurn);

        public void SetInCombat(float timer = 1)
        {
            InCombatTimer = timer;
        }

        [StarDataConstructor] TroopManager() {}

        public TroopManager(Planet planet)
        {
            Ground = planet;
        }

        public void SettleShields()
        {
            lock (TroopsHere)
            {
                for (int i = 0; i < TroopsHere.Count; ++i)
                    TroopsHere[i].SettleShields();
            }
        }

        #region Troop List Add/Remove

        public bool Contains(Troop troop) // troop exists here?
        {
            return TroopsHere.ContainsRef(troop);
        }

        public void AddTroop(PlanetGridSquare tile, Troop troop)
        {
            lock (TroopsHere)
            {
                if (TroopsHere.AddUniqueRef(troop))
                {
                    FactionTroopsPresentHere.Set(troop.Loyalty.Id);
                    tile.AddTroop(troop);
                    OnTroopEntered(tile, troop);
                }
            }
        }

        // quiet: caller knows the troop may already be gone (concurrent removal race) and
        // doesn't want this surfaced to Sentry. Used by Troop.LaunchToSpace where parallel
        // ship updates can pick the same launchable troop.
        public bool TryRemoveTroop(PlanetGridSquare tile, Troop troop, bool quiet = false)
        {
            lock (TroopsHere)
            {
                // not using RemoveSwapLast since the order of troop is important for allied invasion
                if (TroopsHere.Remove(troop))
                {
                    if (tile == null || !tile.TroopsHere.Remove(troop))
                        Ground.SearchAndRemoveTroopFromAllTiles(troop);

                    TileFight.ClearFightState(troop);
                    UpdateFactionTroopsPresentHere(troop.Loyalty);
                    return true;
                }

                if (!quiet)
                    Log.Error($"Could not remove troop {troop} on planet {Ground.Name}");
                return false;
            }
        }

        // quiet: UniverseObjectManager.UpdateAllShips runs ship updates in parallel, so two
        // ships' ProcessResupply → GetTroopShipForRebase calls can pick the same launchable
        // troop from the same planet. The loser hits TryRemoveTroop after the winner already
        // removed it — benign (caller gets null, retries next tick) but used to spam Sentry.
        public bool TryRemoveTroopToLaunch(PlanetGridSquare tile, Troop troop)
        {
            lock (TroopsHere)
            {
                if (InFight(troop))
                    return false;
                return TryRemoveTroop(tile, troop, quiet: true);
            }
        }

        public bool AnyTileFight
        {
            get
            {
                if (!ForeignTroopHere(Owner))
                    return false;
                for (int i = 0; i < TilesList.Count; ++i)
                {
                    PlanetGridSquare tile = TilesList[i];
                    if (tile.TroopsAreOnTile && TileFight.HasFight(tile, Ground))
                        return true;
                }
                return false;
            }
        }

        public bool FightsOnlyBetween(Empire a, Empire b)
        {
            for (int i = 0; i < TilesList.Count; ++i)
            {
                PlanetGridSquare tile = TilesList[i];
                if (tile.TroopsAreOnTile && !TileFight.IsOnlyBetween(tile, Ground, a, b))
                    return false;
            }
            return true;
        }

        public bool InFight(Troop troop)
        {
            if (!ForeignTroopHere(Owner))
                return false;
            PlanetGridSquare tile = TileOf(troop);
            return tile != null && TileFight.HasFight(tile, Ground);
        }

        public PlanetGridSquare TileOf(Troop troop)
        {
            for (int i = 0; i < TilesList.Count; ++i)
            {
                if (TilesList[i].TroopsHere.ContainsRef(troop))
                    return TilesList[i];
            }
            return null;
        }

        public void UpdateFactionTroopsPresentHere(Empire empire)
        {
            bool anyLeftHere = WeHaveTroopsHereUncached(empire);
            FactionTroopsPresentHere.SetValue(empire.Id, anyLeftHere);
        }

        #endregion

        public void Update(FixedSimTime timeStep)
        {
            if (Ground.Universe.Paused) 
                return;

            if (Init)
                ChangeLoyaltyAbsorbed();

            bool startCombatTimer = UpdateGroundTurn(timeStep) && MakeCombatDecisions();
            if (InCombatTimer > 0 || Init || startCombatTimer)
            {
                InCombatTimer -= timeStep.FixedTime;
                ResolvePlanetaryBattle(timeStep, ref startCombatTimer);
                CheckCombatBuildings(ref startCombatTimer);
                DoTroopTimers(timeStep, ref startCombatTimer);
                Init = false;
            }

            if (startCombatTimer) // continue the setting the timer until nothing needs update
                SetInCombat();
        }

        bool UpdateGroundTurn(FixedSimTime timeStep)
        {
            GroundTurnTimer -= timeStep.FixedTime;
            if (GroundTurnTimer > 0f)
                return false;

            GroundTurnTimer = Ground.Universe.P.TurnTimer;
            lock (TroopsHere)
            {
                for (int i = 0; i < TroopsHere.Count; ++i)
                {
                    TroopsHere[i].MovedThisTurn = false;
                    TroopsHere[i].LandedThisTurn = false;
                }
            }
            return true;
        }

        bool MakeCombatDecisions()
        {
            if (NoTroopsOnPlanet || !ForeignTroopHere(Owner) && !Ground.EventsOnTiles())
                return false;

            Troop[] troops;
            lock (TroopsHere)
                troops = TroopsHere.ToArray();

            for (int i = 0; i < troops.Length; ++i)
            {
                Troop troop = troops[i];
                PlanetGridSquare tile = TileOf(troop);
                if (tile != null)
                    PerformGroundActions(troop, tile);
            }
            return true;
        }

        // This is a workaround to solve troop loyalties not changed from some reason after federation on some planets.
        // It runs only after a save is loaded
        // To reproduce - need a before federation save
        void ChangeLoyaltyAbsorbed()
        {
            foreach (Troop t in TroopsHere)
            {
                if (t.Loyalty.data.AbsorbedBy.NotEmpty())
                    t.ChangeLoyalty(Ground.Universe.GetEmpireByName(t.Loyalty.data.AbsorbedBy));
            }
        }

        void PerformGroundActions(Troop t, PlanetGridSquare ourTile)
        {
            if (!t.CanMove || TileFight.HasFight(ourTile, Ground))
                return;

            TakeTile(ourTile, t);
            if (PickNextTileWithEnemy(t, ourTile, out PlanetGridSquare enemyTile))
            {
                MoveTroop(t, ourTile, enemyTile);
                return;
            }

            PlanetGridSquare next = PickSweepStep(t.Loyalty, ourTile);
            if (next == ourTile)
            {
                if (IsEventTarget(ourTile, t.Loyalty))
                    ourTile.CheckAndTriggerEvent(Ground, t.Loyalty);
            }
            else if (next != null)
            {
                MoveTroop(t, ourTile, next);
            }
        }

        bool HasEnemyFor(PlanetGridSquare tile, Troop t)
        {
            return tile.LockOnEnemyTroop(t.Loyalty, out _) || TileFight.BuildingFights(tile, Ground, t);
        }

        bool PickNextTileWithEnemy(Troop t, PlanetGridSquare ourTile, out PlanetGridSquare enemyTile)
        {
            int candidates = NextTilesWithEnemy(t, ourTile, pick: -1, out enemyTile);
            if (candidates == 0)
                return false;

            NextTilesWithEnemy(t, ourTile, Ground.Random.Int(0, candidates - 1), out enemyTile);
            return enemyTile != null;
        }

        int NextTilesWithEnemy(Troop t, PlanetGridSquare ourTile, int pick, out PlanetGridSquare picked)
        {
            picked = null;
            int count = 0;
            PlanetGridSquare.Ping ping = new(ourTile, 1);
            for (int y = ping.Top; y <= ping.Bottom; ++y)
            {
                for (int x = ping.Left; x <= ping.Right; ++x)
                {
                    PlanetGridSquare tile = TilesList[x + y*ping.Width];
                    if (tile == ourTile || !tile.CanEnter(t.Loyalty) || !HasEnemyFor(tile, t))
                        continue;
                    if (count++ == pick)
                    {
                        picked = tile;
                        return count;
                    }
                }
            }
            return count;
        }

        internal PlanetGridSquare PickSweepStep(Empire us, PlanetGridSquare ourTile)
        {
            Span<int> targets = stackalloc int[TilesList.Count];
            int numTargets = 0;
            for (int i = 0; i < TilesList.Count; ++i)
            {
                if (IsSweepTarget(TilesList[i], us))
                    targets[numTargets++] = i;
            }

            if (numTargets == 0)
                return null;

            ReadOnlySpan<int> found = targets.Slice(0, numTargets);
            int ourSteps = StepsToNearest(ourTile, found);
            if (ourSteps == 0)
                return ourTile;

            int best = ourSteps;
            int ties = 0;
            PlanetGridSquare.Ping ping = new(ourTile, 1);
            for (int y = ping.Top; y <= ping.Bottom; ++y)
            {
                for (int x = ping.Left; x <= ping.Right; ++x)
                {
                    PlanetGridSquare tile = TilesList[x + y*ping.Width];
                    if (tile == ourTile || !tile.CanEnter(us))
                        continue;
                    int steps = StepsToNearest(tile, found);
                    if (steps < best)
                    {
                        best = steps;
                        ties = 1;
                    }
                    else if (steps == best && best < ourSteps)
                    {
                        ++ties;
                    }
                }
            }

            if (ties == 0)
                return null;

            int pick = Ground.Random.Int(0, ties - 1);
            for (int y = ping.Top; y <= ping.Bottom; ++y)
            {
                for (int x = ping.Left; x <= ping.Right; ++x)
                {
                    PlanetGridSquare tile = TilesList[x + y*ping.Width];
                    if (tile != ourTile && tile.CanEnter(us) && StepsToNearest(tile, found) == best && pick-- == 0)
                        return tile;
                }
            }
            return null;
        }

        int StepsToNearest(PlanetGridSquare from, ReadOnlySpan<int> targets)
        {
            int nearest = int.MaxValue;
            for (int i = 0; i < targets.Length; ++i)
            {
                PlanetGridSquare target = TilesList[targets[i]];
                int steps = Math.Max(Math.Abs(target.X - from.X), Math.Abs(target.Y - from.Y));
                if (steps < nearest)
                    nearest = steps;
            }
            return nearest;
        }

        bool IsSweepTarget(PlanetGridSquare tile, Empire us)
        {
            return tile.LockOnEnemyTroop(us, out _)
                || EnemyHolds(tile, us)
                || BuildingStands(tile, us)
                || IsEventTarget(tile, us);
        }

        internal bool IsEventTarget(PlanetGridSquare tile, Empire us)
        {
            // Events will not be targeted if there is a space battle near the planet, since its
            // useless to potentially recover damaged ships right into battle.
            return tile.EventOnTile && !Ground.SpaceCombatNearPlanet && !us.IsFaction // factions wont explore events
                && (!tile.IsCrashSiteActive || Owner == null || Owner == us);
        }

        void MoveTroop(Troop t, PlanetGridSquare from, PlanetGridSquare to)
        {
            t.SetFromRect(t.ClickRect);
            t.MovingTimer = 0.75f;
            t.MovedThisTurn = true;
            if (to.X != from.X)
                t.facingRight = to.X > from.X;
            to.AddTroop(t);
            from.TroopsHere.Remove(t);
            OnTroopEntered(to, t);
        }

        void OnTroopEntered(PlanetGridSquare tile, Troop troop)
        {
            TileFight.OnTroopEntered(tile, troop, Ground);
            if (!TileFight.HasFight(tile, Ground))
                TakeTile(tile, troop);
        }

        public Empire HolderOf(PlanetGridSquare tile) => tile.Holder ?? Owner;

        public bool SideHolds(PlanetGridSquare tile, Empire empire)
        {
            Empire holder = HolderOf(tile);
            return holder != null && (holder == empire || holder.IsAlliedWith(empire)) && !BuildingStands(tile, empire);
        }

        public bool SideTookATile(Empire us)
        {
            for (int i = 0; i < TilesList.Count; ++i)
            {
                Empire holder = TilesList[i].Holder;
                if (holder != null && (holder == us || holder.IsAlliedWith(us)))
                    return true;
            }
            return false;
        }

        public bool LandingTakes(PlanetGridSquare tile, Empire us)
        {
            return Owner != null && EnemyHolds(tile, us) && !BuildingStands(tile, us) && !tile.LockOnEnemyTroop(us, out _);
        }

        bool EnemyHolds(PlanetGridSquare tile, Empire us)
        {
            return TileFight.AtWar(us, HolderOf(tile));
        }

        bool BuildingStands(PlanetGridSquare tile, Empire us)
        {
            return tile.CombatBuildingOnTile && TileFight.AtWar(us, Owner);
        }

        void TakeTile(PlanetGridSquare tile, Troop troop)
        {
            if (!troop.IsDead)
                TakeTile(tile, troop.Loyalty);
        }

        internal void TakeTile(PlanetGridSquare tile, Empire taker)
        {
            if (Owner == null || taker == null)
                return;

            Empire holder = HolderOf(tile);
            if (holder == taker || !TileFight.AtWar(taker, holder) || BuildingStands(tile, taker))
                return;

            tile.Holder = TileFight.OnOwnersSide(taker, Ground) ? null : taker;
        }

        internal void TakeTileFromSurvivors(PlanetGridSquare tile)
        {
            Array<Troop> troops = tile.TroopsHere;
            for (int i = troops.Count - 1; i >= 0; --i)
            {
                Empire before = tile.Holder;
                TakeTile(tile, troops[i]);
                if (tile.Holder != before)
                    return;
            }
        }

        bool ReturnTilesOfGoneHolders()
        {
            bool anyHeld = false;
            for (int i = 0; i < TilesList.Count; ++i)
            {
                Empire holder = TilesList[i].Holder;
                if (holder == null)
                    continue;

                if (HeldEarlier(holder, i))
                {
                    anyHeld = true;
                    continue;
                }

                if (Owner != null && WeHaveTroopsHereUncached(holder) && TileFight.AtWar(holder, Owner))
                {
                    anyHeld = true;
                    continue;
                }

                for (int j = i; j < TilesList.Count; ++j)
                    if (TilesList[j].Holder == holder)
                        TilesList[j].Holder = null;
            }
            return anyHeld;
        }

        bool HeldEarlier(Empire holder, int tileIndex)
        {
            for (int i = 0; i < tileIndex; ++i)
                if (TilesList[i].Holder == holder)
                    return true;
            return false;
        }

        int TilesHeldBy(Empire holder)
        {
            int count = 0;
            for (int i = 0; i < TilesList.Count; ++i)
                if (TilesList[i].Holder == holder)
                    ++count;
            return count;
        }

        public void PassHeldTiles(Empire from, Empire to)
        {
            for (int i = 0; i < TilesList.Count; ++i)
            {
                PlanetGridSquare tile = TilesList[i];
                if (tile.Holder == from)
                    tile.Holder = TileFight.OnOwnersSide(to, Ground) ? null : to;
            }
        }

        bool InvadersHoldEveryTile(out Empire newOwner)
        {
            newOwner = null;
            if (Owner == null)
                return false;

            for (int i = 0; i < TilesList.Count; ++i)
            {
                PlanetGridSquare tile = TilesList[i];
                if (tile.Holder == null || tile.CombatBuildingOnTile)
                    return false;
            }

            for (int i = 0; i < TilesList.Count; ++i)
            {
                Empire a = TilesList[i].Holder;
                if (HeldEarlier(a, i))
                    continue;
                for (int j = i + 1; j < TilesList.Count; ++j)
                {
                    Empire b = TilesList[j].Holder;
                    if (b != a && TileFight.AtWar(a, b))
                        return false;
                }
            }

            int most = 0;
            for (int i = 0; i < TilesList.Count; ++i)
            {
                Empire holder = TilesList[i].Holder;
                if (!HeldEarlier(holder, i))
                    most = Math.Max(most, TilesHeldBy(holder));
            }

            lock (TroopsHere)
            {
                for (int i = 0; i < TroopsHere.Count; ++i)
                {
                    Empire empire = TroopsHere[i].Loyalty;
                    if (TileFight.OnOwnersSide(empire, Ground) && AtWarWithAHolder(empire))
                        return false;
                }

                for (int i = 0; i < TroopsHere.Count; ++i)
                {
                    Empire empire = TroopsHere[i].Loyalty;
                    if (TilesHeldBy(empire) == most)
                    {
                        newOwner = empire;
                        return true;
                    }
                }
            }
            return false;
        }

        bool AtWarWithAHolder(Empire empire)
        {
            for (int i = 0; i < TilesList.Count; ++i)
            {
                Empire holder = TilesList[i].Holder;
                if (!HeldEarlier(holder, i) && TileFight.AtWar(empire, holder))
                    return true;
            }
            return false;
        }

        private void CheckCombatBuildings(ref bool startCombatTimer)
        {
            if (Ground.NumBuildings == 0 || Owner == null || !ForeignTroopHere(Owner))
                return;

            foreach (Building b in Ground.Buildings)
            {
                if (b.IsAttackable)
                {
                    startCombatTimer = true;
                    return;
                }
            }
        }

        private void DoTroopTimers(FixedSimTime timeStep, ref bool startCombatTimer)
        {
            if (NoTroopsOnPlanet)
                return;

            for (int x = TroopsHere.Count - 1; x >= 0; x--)
            {
                Troop troop = TroopsHere[x];
                if (troop == null)
                    continue;

                if (troop.IsDead)
                {
                    TryRemoveTroop(null, troop);
                    Log.Warning($"Removed dead troop: {troop}");
                    continue;
                }

                troop.MovingTimer -= timeStep.FixedTime;
                if (Owner != null && troop.Loyalty != Owner)
                    startCombatTimer = true;
            }
        }

        internal bool UpdateTileFights(FixedSimTime timeStep, out bool shotsInFlight)
        {
            bool fighting = false;
            shotsInFlight = false;
            for (int i = 0; i < TilesList.Count; ++i)
            {
                PlanetGridSquare tile = TilesList[i];
                if ((tile.TroopsAreOnTile || tile.Fighting) && TileFight.Update(tile, Ground, timeStep.FixedTime))
                    fighting = true;
                if (tile.ShotsInFlight != null)
                    shotsInFlight = true;
            }
            return fighting;
        }

        private void ResolveDiplomacy(int invadingForces, Array<Empire> invadingEmpires)
        {
            if (Owner == null || invadingForces <= NumInvadersLast || invadingEmpires.Count == 0)
                return; // FB - nothing to change if no new troops invade

            Empire player = Ground.Universe.Player;
            if (invadingEmpires.Any(e => e.isPlayer) && !Owner.IsFaction && !player.IsAtWarWith(Owner))
            {
                if (player.IsNAPactWith(Owner))
                {
                    DiplomacyScreen.Show(Owner, "Invaded NA Pact", ParentSystem);
                    Owner.AI.DeclareWarOn(player, WarType.ImperialistWar);
                    Owner.GetRelations(player).Trust -= 50f;
                    Owner.GetRelations(player).AddAngerDiplomaticConflict(50);
                }
                else
                {
                    DiplomacyScreen.Show(Owner, "Invaded Start War", ParentSystem);
                    Owner.AI.DeclareWarOn(player, WarType.ImperialistWar);
                    Owner.GetRelations(player).Trust -= 25f;
                    Owner.GetRelations(player).AddAngerDiplomaticConflict(25);
                }
            }
        }

        private void ResolvePlanetaryBattle(FixedSimTime timeStep, ref bool startCombatTimer)
        {
            bool combatBeingResolved = UpdateTileFights(timeStep, out bool shotsInFlight);
            bool tilesHeld = ReturnTilesOfGoneHolders();
            if (combatBeingResolved || shotsInFlight || tilesHeld)
                startCombatTimer = true;

            var forces = new Forces(Owner, Ground);
            ResolveDiplomacy(forces.InvadingForces, forces.InvadingEmpires);
            NumInvadersLast = forces.InvadingForces;

            if (InvadersHoldEveryTile(out Empire newOwner)) // Invaders have won
                ChangeOwnerByInvasion(newOwner, forces.InvadingEmpires);
            else if (combatBeingResolved && forces.DefendingForces > 0 && forces.InvadingForces == 0) // Defenders have won
            {
                Ground.LaunchNonOwnerTroops();
                Ground.AbortLandingPlayerFleets();
                IncreaseTrustAlliesWon(Owner, forces.DefendingEmpires);
            }
        }

        void ChangeOwnerByInvasion(Empire newOwner, Array<Empire> empires)
        {
            if (FactionTroopsPresentHere.IsSet(Owner.Id))
            {
                // work around since sometimes this is not unset and  it looks like the planet is under invasion forever
                FactionTroopsPresentHere.Unset(Owner.Id);
                Log.Error($"{Ground.Name} - {Owner.Name} is still set in FactionTroopsPresentHere");
            }

            Ground.ChangeOwnerByInvasion(newOwner, Ground.Level);
            IncreaseTrustAlliesWon(newOwner, empires);
        }

        void IncreaseTrustAlliesWon(Empire newOwner, Array<Empire> empires)
        {
            if (newOwner == null || newOwner.isPlayer || newOwner.IsFaction)
                return;

            for (int i = 0; i < empires.Count; i++)
            {
                Empire e = empires[i];
                if (e != newOwner && !e.IsFaction)
                {
                    Relationship rel = newOwner.GetRelations(e);
                    rel.Trust += newOwner.data.DiplomaticPersonality.Territorialism / 5f;
                }
            }
        }

        public float GroundStrength(Empire empire)
        {
            float strength = 0;
            if (Owner == empire)
                strength += Ground.SumBuildings(BuildingCombatStrength);

            lock (TroopsHere)
                strength += TroopsHere.Sum(t => t.Loyalty == empire ? t.ActualStrengthMax : 0);
            return strength;
        }

        public int GetPotentialGroundTroops()
        {
            int num = 0;

            foreach (PlanetGridSquare pgs in TilesList)
            {
                num += pgs.MaxAllowedTroops;
            }
            return num;
        }

        // on a planet with no owner only troops at war with the empire fight it; a colony ship sends the rest off
        public float GroundStrengthOther(Empire allButThisEmpire)
        {
            bool noOwner = Owner == null;
            float enemyTroopStrength = 0f;
            lock (TroopsHere)
            {
                foreach (Troop t in TroopsHere)
                    if (t.Loyalty != allButThisEmpire && (!noOwner || allButThisEmpire.IsAtWarWith(t.Loyalty)))
                        enemyTroopStrength += t.ActualStrengthMax;
            }

            if (noOwner || Owner == allButThisEmpire)
                return enemyTroopStrength; // the planet is ours, or a colony ship takes it over buildings and all

            foreach (Building b in Ground.Buildings)
            {
                enemyTroopStrength += BuildingCombatStrength(b);
            }
            return enemyTroopStrength;            
        }

        float BuildingCombatStrength(Building b)
        {
            if (b == null)
                return 0;

            float strength = b.InvadeInjurePoints * Ground.TileArea / 2f;
            if (b.IsAttackable)
                strength += b.CombatStrength;

            return strength;
        }

        public int NumTroopsHere(Empire empire)
        {
            int count = 0;
            lock (TroopsHere)
            {
                for (int i = 0; i < TroopsHere.Count; ++i) // using loop for perf
                    if (TroopsHere[i].Loyalty == empire) ++count;
            }
            return count;
        }

        public bool WeHaveTroopsHereUncached(Empire empire)
        {
            lock (TroopsHere)
            {
                for (int i = 0; i < TroopsHere.Count; ++i) // using loop for perf
                    if (TroopsHere[i].Loyalty == empire) return true;
            }
            return false;
        }

        public bool WeHaveTroopsHere(Empire empire)
        {
            if (empire == null)
                return false;
            return FactionTroopsPresentHere.IsSet(empire.Id);
        }

        public bool ForeignTroopHere(Empire us)
        {
            if (us == null)
                return FactionTroopsPresentHere.IsAnyBitsSet;
            return FactionTroopsPresentHere.IsAnyBitsSetExcept(us.Id);
        }

        public bool TroopsHereAreEnemies(Empire empire)
        {
            lock (TroopsHere)
            {
                foreach (Troop t in TroopsHere)
                    if (t.Loyalty != empire && empire.IsAtWarWith(t.Loyalty))
                        return true;
            }
            return false;
        }

        public int NumFreeTiles(Empire empire)
        {
            return TilesList.Count(t => t.CanLandOn(empire));
        }

        public int GetEnemyAssets(Empire empire)
        {
            int numTroops;
            lock (TroopsHere)
                numTroops = TroopsHere.Count(t => t.Loyalty != empire);
            int numCombatBuildings = Owner != empire ? Ground.CountBuildings(b => b.IsAttackable) : 0;

            return numTroops + numCombatBuildings;
        }

        // tries to take up to N Launchable troops
        // Snapshots under lock: callers (and parallel ship updates) can launch troops,
        // mutating TroopsHere; a lazy iterator would index a shrinking list and throw.
        public IEnumerable<Troop> GetLaunchableTroops(Empire of, int maxToTake = int.MaxValue, bool forceLaunch = false)
        {
            Array<Troop> result = null;
            lock (TroopsHere)
            {
                for (int i = TroopsHere.Count - 1; i >= 0 && (result?.Count ?? 0) < maxToTake; --i)
                {
                    Troop troop = TroopsHere[i];
                    if (troop.Loyalty == of && (troop.CanLaunch || forceLaunch))
                        (result ??= new Array<Troop>()).Add(troop);
                }
            }
            return result ?? (IEnumerable<Troop>)Empty<Troop>.Array;
        }

        public IEnumerable<Troop> GetTroopsOf(Empire of)
        {
            Array<Troop> result = null;
            lock (TroopsHere)
            {
                for (int i = TroopsHere.Count - 1; i >= 0; --i)
                {
                    Troop troop = TroopsHere[i];
                    if (troop.Loyalty == of)
                        (result ??= new Array<Troop>()).Add(troop);
                }
            }
            return result ?? (IEnumerable<Troop>)Empty<Troop>.Array;
        }

        public IEnumerable<Troop> GetTroopsNotOf(Empire notOf)
        {
            Array<Troop> result = null;
            lock (TroopsHere)
            {
                for (int i = TroopsHere.Count - 1; i >= 0; --i)
                {
                    Troop troop = TroopsHere[i];
                    if (troop.Loyalty != notOf)
                        (result ??= new Array<Troop>()).Add(troop);
                }
            }
            return result ?? (IEnumerable<Troop>)Empty<Troop>.Array;
        }

        // Added by McShooterz: heal builds and troops every turn
        public void HealTroops(int healAmount)
        {
            if (RecentCombat)
                return;

            foreach (Troop troop in TroopsHere)
            {
                if (Ground.CanRepairOrHeal())
                    troop.HealTroop(healAmount);
            }
        }

        public struct Forces
        {
            public readonly int DefendingForces;
            public readonly int InvadingForces;
            public readonly Array<Empire> InvadingEmpires;
            public readonly Array<Empire> DefendingEmpires;

            public Forces(Empire planetOwner, Planet ground)
            {
                InvadingForces = 0;
                InvadingEmpires = new();
                DefendingEmpires = new();

                if (ground.Owner != null)
                    DefendingEmpires.Add(ground.Owner);
                DefendingForces = ground.Troops.NumDefendingTroopCount;

                foreach (Troop t in ground.Troops.GetTroopsNotOf(planetOwner))
                {
                    if (!t.Loyalty.IsAlliedWith(planetOwner))
                    {
                        InvadingForces += 1;
                        InvadingEmpires.AddUnique(t.Loyalty);
                    }
                    else
                    {
                        DefendingForces += 1;
                        DefendingEmpires.AddUnique(t.Loyalty);
                    }
                }

                // PERF TODO: Maybe cache these? It is quite intensive
                foreach (Building b in ground.Buildings)
                    if (b.IsAttackable)
                        ++DefendingForces;
            }
        }
    }

    public enum TargetType
    {
        Soft,
        Hard
    }
}