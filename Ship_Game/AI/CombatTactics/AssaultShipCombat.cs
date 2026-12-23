using SDGraphics;
using Ship_Game.Ships;

namespace Ship_Game.AI.CombatTactics
{
    public sealed class AssaultShipCombat
    {
        Ship Target => Owner.AI.Target;
        Ship Owner;
        ShipAI AI => Owner.AI;
        CarrierBays Carrier => Owner.Carrier;

        public AssaultShipCombat(Ship ship)
        {
            Owner = ship;
        }

        public void TryBoardShip()
        {
            if (Owner == null
                || Owner.IsSpoolingOrInWarp
                || Owner.Loyalty.isPlayer && !Owner.Carrier.AllowBoardShip)
            {
                return;
            }

            if (!Owner.Carrier.HasActiveTroopBays || Owner.Carrier.NumTroopsInShipAndInSpace <= 0)
                return;
            Ship target = Target;
            bool ordered = Owner.Loyalty.isPlayer && AI.HasPriorityTarget; // the player's own pick is boarded whatever its role, strength and defense
            if (!Owner.Loyalty.IsFaction && !ordered && target != null && !BoardsOnItsOwn(target.ShipData.Role))
                return;

            float totalTroopStrengthToCommit = Owner.Carrier.MaxBoardingStrengthInShipToCommit + Owner.Carrier.MaxBoardingStrengthInSpaceToCommit;
            if (totalTroopStrengthToCommit <= 0)
                return;

            if (!AssaultTargetShip(target, ordered) && !Owner.TroopsAreBoardingShip)
            {
                if (Owner.Loyalty.WeArePirates && totalTroopStrengthToCommit <= 0)
                    Owner.AI.OrderPirateFleeHome();
            }
        }

        static bool BoardsOnItsOwn(RoleName targetRole)
            => ShipDesign.IsMilitaryOrScoutShipRole(targetRole) && !ShipDesign.IsSmallCraftRole(targetRole);

        bool AssaultTargetShip(Ship targetShip, bool ordered)
        {
            if (Owner.SecondsAlive < 2)
                return false; // Initial Delay in launching shuttles if spawned

            if (Owner == null || targetShip == null || targetShip.Loyalty == Owner.Loyalty || !targetShip.CanBeBoardedBy(Owner.Loyalty)
                || Owner.Loyalty.MayNotBoard(targetShip.Loyalty))
                return false;

            if (!Owner.Carrier.AnyAssaultOpsAvailable || !targetShip.Position.InRadius(Owner.Position, Owner.DesiredCombatRange * 2))
                return false;

            bool sendingTroops = false;
            float inSpace = Carrier.MaxBoardingStrengthInSpaceToCommit;
            float totalTroopStrengthToCommit = Carrier.MaxBoardingStrengthInShipToCommit + inSpace;
            float enemyStrength = targetShip.BoardingDefenseTotal / 2;

            if ((ordered || totalTroopStrengthToCommit > enemyStrength)
                && (Owner.Loyalty.IsFaction || ordered || targetShip.GetStrength() > 0f))
            {
                if (inSpace.AlmostZero() || inSpace < enemyStrength)
                    // This will launch salvos of assault shuttles if possible
                    sendingTroops = Carrier.ScrambleAssaultShips(enemyStrength, boarding: true);

                for (int i = 0; i < Carrier.AllTroopBays.Length; i++)
                {
                    ShipModule hangar = Carrier.AllTroopBays[i];
                    if (hangar.TryGetHangarShipActive(out Ship hangarShip) && hangarShip.HasOurBoarders)
                    {
                        sendingTroops = true;
                        if (!hangarShip.AI.HasPriorityOrder && hangarShip.AI.State != AIState.Boarding && hangarShip.AI.State != AIState.Resupply)
                            hangarShip.AI.OrderTroopToBoardShip(targetShip);
                    }
                }
            }

            return sendingTroops;
        }
    }
}

