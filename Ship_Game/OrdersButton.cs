using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Ship_Game.Ships;
using System;
using SDGraphics;
using Ship_Game.Audio;
using Vector2 = SDGraphics.Vector2;
using Rectangle = SDGraphics.Rectangle;
using SDUtils;
using Ship_Game.Fleets;
using Ship_Game.Ships.AI;

namespace Ship_Game
{
    public sealed class OrdersButton // Cleaned Up by Fat Bastard - May, 22 2019
    {
        private readonly OrderType OrderType;
        private readonly Ship Ship;
        private bool Hovering;
        public Ref<bool> ValueToModify;
        public Rectangle ClickRect;
        public bool SimpleToggle;
        public LocalizedText Tooltip;
        public Array<Ship> ShipList = new Array<Ship>();
        readonly Fleet Fleet;

        public OrdersButton(Ship ship, OrderType ot, LocalizedText tooltip)
        {
            Tooltip = tooltip;
            OrderType = ot;
            Ship      = ship;
            ClickRect = new Rectangle(0, 0, 48, 48);
        }

        public OrdersButton(Array<Ship> shipList, OrderType ot, LocalizedText tooltip)
        {
            Tooltip   = tooltip;
            ShipList  = shipList;
            Fleet     = ShipList.Count > 0 ? shipList.First.Fleet : null;
            OrderType = ot;
            ClickRect = new Rectangle(0, 0, 48, 48);
        }

        public void Draw(SpriteBatch batch, Vector2 cursor, Rectangle rect)
        {
            bool hovering = rect.HitTest(cursor);
            if (SimpleToggle)
            {
                batch.Draw(!hovering
                    ? ResourceManager.Texture("SelectionBox/button_action_disabled")
                    : ResourceManager.Texture("SelectionBox/button_action_hover"), rect, Color.White);
            }
            else
            {
                if (hovering)
                    batch.Draw(ResourceManager.Texture("SelectionBox/button_action_hover"), rect, Color.White);
                else if (!ValueToModify.Value)
                    batch.Draw(ResourceManager.Texture("SelectionBox/button_action_disabled"), rect, Color.White);
                else
                    batch.Draw(ResourceManager.Texture("SelectionBox/button_action"), rect, Color.White);
            }

            switch (OrderType)
            {
                case OrderType.FighterToggle:      DrawButton(batch, rect, ResourceManager.Texture("OrderButtons/UI_Fighters"));      break;
                case OrderType.FighterRecall:      DrawButton(batch, rect, ResourceManager.Texture("OrderButtons/UI_FighterRecall")); break;
                case OrderType.SendTroops:         DrawButton(batch, rect, ResourceManager.Texture("NewUI/UI_SendTroops"));           break;
                case OrderType.TradeFood:          DrawButton(batch, rect, ResourceManager.Texture("NewUI/icon_food"));               break;
                case OrderType.TradeProduction:    DrawButton(batch, rect, ResourceManager.Texture("NewUI/icon_production"));         break;
                case OrderType.TransportColonists: DrawButton(batch, rect, ResourceManager.Texture("UI/icon_passtran"));              break;
                case OrderType.TroopToggle:        DrawButton(batch, rect, ResourceManager.Texture("UI/icon_troop"));                 break;
                case OrderType.AllowBoarding:      DrawButton(batch, rect, ResourceManager.Texture("OrderButtons/UI_AllowBoarding")); break;
                case OrderType.Explore:            DrawButton(batch, rect, ResourceManager.Texture("UI/icon_explore"));               break;
                case OrderType.OrderResupply:      DrawButton(batch, rect, ResourceManager.Texture("Modules/Ordnance"));              break;
                case OrderType.Scrap:              DrawButton(batch, rect, ResourceManager.Texture("UI/icon_planetslist"));           break;
                case OrderType.Refit:              DrawButton(batch, rect, ResourceManager.Texture("UI/icon_dsbw"));                  break;
                case OrderType.AllowInterTrade:    DrawButton(batch, rect, ResourceManager.Texture("NewUI/icon_intertrade"));         break;
                case OrderType.DefineTradeRoutes:  DrawTradeRoutesButton(batch, rect, Ship);                                          break;
                case OrderType.DefineAO:           DrawAOButton(batch, rect, Ship);                                                   break;
                case OrderType.Patrol:             DrawPatrolButton(batch, rect, Fleet);                                              break;
            }
        }

        private void DrawTradeRoutesButton(SpriteBatch batch, Rectangle rect, Ship ship)
        {
            if (ship == null)
                return;

            DrawDynamicButton(batch, rect, ResourceManager.Texture("NewUI/icon_routes_Active"),
                                           ResourceManager.Texture("NewUI/icon_routes"),
                                           ship.TradeRoutes.Count);
        }

        private void DrawAOButton(SpriteBatch batch, Rectangle rect, Ship ship)
        {
            if (ship == null)
                return;

            DrawDynamicButton(batch, rect, ResourceManager.Texture("NewUI/UI_AO_Active"),
                                           ResourceManager.Texture("OrderButtons/UI_AO"),
                                           ship.AreaOfOperation.Count);
        }

        void DrawPatrolButton(SpriteBatch batch, Rectangle rect, Fleet fleet)
        {
            if (fleet == null)
                return;

            DrawDynamicButton(batch, rect, ResourceManager.Texture("SelectionBox/button_action"),
                                           ResourceManager.Texture("SelectionBox/button_action_disabled"),
                                           fleet.HasPatrolPlan ? 1 : 0);

            DrawButton(batch, rect, ResourceManager.Texture("UI/icon_shield"));
        }

        private void DrawDynamicButton(SpriteBatch batch, Rectangle rect, SubTexture activated, SubTexture deactivated, int counter)
        {
            SubTexture tex = counter > 0 ? activated : deactivated;
            DrawButton(batch, rect, tex);
        }

        private void DrawButton(SpriteBatch batch, Rectangle rect, SubTexture tex)
        {
            int texWidth       = Math.Min(32, tex.Width);
            int texHeight      = Math.Min(32, tex.Height);
            Rectangle iconRect = new Rectangle(rect.X + rect.Width / 2 - texWidth / 2, 
                                               rect.Y + rect.Height / 2 - texHeight / 2,
                                               texWidth,
                                               texHeight);

            batch.Draw(tex, iconRect, Color.White);
        }

        public bool HandleInput(InputState input)
        {
            if (!ClickRect.HitTest(input.CursorPosition))
            {
                Hovering = false;
                return Hovering;
            }

            ToolTip.CreateTooltip(Tooltip);
            if (SimpleToggle && (input.InGameSelect || input.RightMouseClick))
            {
                GameAudio.AcceptClick();
                for (int i = 0; i < ShipList.Count; i++)
                {
                    Ship ship = ShipList[i];
                    if (ship.DeliversRefund || ship.WorksForSalvage) // a builder carrying a refund, or a salvage ship at work, takes no orders
                        continue;
                    switch (OrderType)
                    {
                        case OrderType.Patrol:             OnPatrolClicked(input);                                 return true;
                        case OrderType.TradeFood:          ship.TransportingFood         = !input.RightMouseClick; break;
                        case OrderType.TradeProduction:    ship.TransportingProduction   = !input.RightMouseClick; break;
                        case OrderType.TransportColonists: ship.TransportingColonists    = !input.RightMouseClick; break;
                        case OrderType.AllowInterTrade:    ship.AllowInterEmpireTrade    = !input.RightMouseClick; break;
                        case OrderType.FighterToggle:      ship.Carrier.FightersOut      = !input.RightMouseClick; break;
                        case OrderType.TroopToggle:        ship.Carrier.TroopsOut        = !input.RightMouseClick; break;
                        case OrderType.AllowBoarding:      if (ship.Carrier.HasTroopBays) ship.Carrier.SetAllowBoarding(!input.RightMouseClick); break;
                        case OrderType.Explore:            ship.AI.OrderExplore();                                 break;
                        case OrderType.OrderResupply:      ship.Supply.ResupplyFromButton();                       break;
                        case OrderType.Scrap:              ship.AI.OrderScrapShip();                               break;
                        case OrderType.FighterRecall:      ship.Carrier.SetRecallFightersBeforeFTL(!input.RightMouseClick); break;
                        case OrderType.SendTroops:         ship.Carrier.SetSendTroopsToShip(!input.RightMouseClick);        break;
                    }
                }
                return true;
            }

            if (input.InGameSelect)
            {
                GameAudio.AcceptClick();
                ValueToModify.Value = !ValueToModify.Value;
                return true;
            }

            if (input.RightMouseClick)
            {
                GameAudio.AcceptClick();
                if (ValueToModify.Value)
                    ValueToModify.Value = !ValueToModify.Value; // this button has single functionality, so right click disables it as well

                return true;
            }
            return Hovering;
        }

        static bool OnTroopRow(OrderType type) => type is OrderType.TroopToggle or OrderType.AllowBoarding or OrderType.SendTroops;

        // two buttons to a column from the left; Troops, Allow Boarding and Send Troops take the top of the next columns, and the buttons after them fill the row below first
        public static int LayOut(Array<OrdersButton> orders, int left, int top)
        {
            int column = 0, row = 0, columns = 0;
            int troopRowStart = -1, onTroopRow = 0, underTroopRow = 0;
            for (int i = 0; i < orders.Count; i++)
            {
                OrdersButton ob = orders[i];
                int x, y;
                if (OnTroopRow(ob.OrderType))
                {
                    if (troopRowStart < 0)
                        troopRowStart = row == 0 ? column : column + 1;
                    x = troopRowStart + onTroopRow++;
                    y = 0;
                    column = x + 1;
                    row = 0;
                }
                else if (underTroopRow < onTroopRow)
                {
                    x = troopRowStart + underTroopRow++;
                    y = 1;
                }
                else
                {
                    x = column;
                    y = row;
                    if (++row == 2)
                    {
                        column++;
                        row = 0;
                    }
                }
                ob.ClickRect.X = left + 52 * x;
                ob.ClickRect.Y = top + 52 * y;
                columns = Math.Max(columns, x + 1);
            }
            return columns;
        }

        void OnPatrolClicked(InputState input)
        {
            if (Fleet == null || Fleet.Ships.Count == 0)
            {
                GameAudio.NegativeClick();
                return;
            }

            if (input.RightMouseClick)
            {
                if (Fleet.HasPatrolPlan)
                    Fleet.ClearPatrol();

                return;
            }

            Ship firstShip = Fleet.Ships.First;
            if (Fleet.HasPatrolPlan || !firstShip.AI.HasValidPatrolWaypoints)
            {
                Fleet.Owner.Universe.Screen.ScreenManager.AddScreen(new ChoosePatrolPlan(Fleet.Owner.Universe.Screen, Fleet));
            }
            else
            {
                WayPoints waypoints = new WayPoints();
                waypoints.Set(firstShip.AI.CopyWayPoints());
                Fleet.CreatePatrol(waypoints);  
            }
        }
    }
}