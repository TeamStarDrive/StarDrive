using System;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;
using Rectangle = SDGraphics.Rectangle;

namespace Ship_Game
{
    public class FleetDesignShipListItem : ScrollListItem<FleetDesignShipListItem>
    {
        readonly FleetDesignScreen Screen;
        public Ship Ship;
        public IShipDesign Design;
        readonly string Role;

        public FleetDesignShipListItem(FleetDesignScreen screen, string headerText) : base(headerText)
        {
            Screen = screen;
        }

        public FleetDesignShipListItem(FleetDesignScreen screen, Ship ship)
        {
            Screen = screen;
            Ship = ship;
            Role = Localizer.GetRole(ship.ShipData.Role, screen.Player);
        }

        public FleetDesignShipListItem(FleetDesignScreen screen, IShipDesign design)
        {
            Screen = screen;
            Design = design;
            Role = Localizer.GetRole(design.Role, screen.Player);
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            base.Draw(batch, elapsed);
            
            IShipDesign design = Ship?.ShipData ?? Design;
            if (design != null)
            {
                batch.Draw(design.Icon, new Rectangle((int)X, (int)Y, 29, 30), Color.White);

                var tCursor = new Vector2(X + 40f, Y + 3f);
                batch.DrawString(Fonts.Arial12Bold, Ship?.VanityName ?? design.Name, tCursor, Color.White);
                tCursor.Y += Fonts.Arial12Bold.LineSpacing;

                if (Hovered)
                {
                    batch.DrawString(Fonts.Arial12Bold, Role, tCursor, Color.Orange);
                }
                else
                {
                    if (Screen.SubShips.SelectedIndex == 0)
                    {
                        batch.DrawString(Fonts.Arial12Bold, Role, tCursor, Color.Orange);
                    }
                    else if (Ship != null)
                    {
                        if (Ship.System != null)
                            batch.DrawString(Fonts.Arial12Bold, $"{Ship.System.Name} system", tCursor, Color.Orange);
                        else
                            batch.DrawString(Fonts.Arial12Bold, "Deep Space", tCursor, Color.Orange);
                    }
                }
            }
        }
    }
}
