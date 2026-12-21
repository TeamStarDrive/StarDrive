using SDGraphics;
using Ship_Game.Audio;
using Ship_Game.Ships;

namespace Ship_Game
{
    public partial class UniverseScreen
    {
        void CreatePieMenu()
        {
            pieMenu = new PieMenu();
            planetMenu = new PieMenuNode();
            shipMenu = new PieMenuNode();
        }

        void LoadPieMenuNodesForPlanet(Planet p)
        {
            planetMenu.Children?.Clear();
            var viewPlanet = ResourceManager.Texture("UI/viewPlanetIcon");
            planetMenu.Add(new(GameText.ViewPlanet, viewPlanet, () => SnapViewColony(p, false)));

            if (p.Habitable)
            {
                var colonize = ResourceManager.Texture("UI/ColonizeIcon");
                if (p.Owner == null)
                {
                    planetMenu.Add(new(GameText.MarkForColonization, colonize, () => MarkForColonization(p)));
                }
                planetMenu.Add(new(GameText.TacticalView, colonize, () => SnapViewColony(p, combatView: true)));
            }

            pieMenu.Show(planetMenu);
        }

        void LoadPieMenuShipNodes(Ship s)
        {
            if (s is {CanBeScrapped: false})
                return;

            shipMenu.Children?.Clear();
            if (s.Loyalty.isPlayer)
            {
                if (s.CanExplore)
                {
                    var orders = new PieMenuNode(GameText.Orders2, ResourceManager.Texture("UI/OrdersIcon"), null);
                    orders.Add(new(GameText.GoExploring, ResourceManager.Texture("UI/marketIcon"), () => DoExplore(s)));
                    //orders.Add(new("Empire Defense", ResourceManager.Texture("UI/PatrolIcon"), () => DoDefense(s)));
                    shipMenu.Add(orders);
                }

                var followIcon = ResourceManager.Texture("UI/FollowIcon");
                var holdPosition = ResourceManager.Texture("UI/HoldPositionIcon");
                var other = new PieMenuNode(GameText.Other, followIcon, null);
                if (s is {IsPlatformOrStation: false, IsSubspaceProjector: false, CanBeScrapped: true})
                {
                    other.Add(new(GameText.RefitTo, followIcon, () => RefitTo(s)));
                }
                if (s is {IsPlatformOrStation: true})
                {
                    other.Add(new("Scuttle", holdPosition, () => OrderScuttle(s)));
                }
                else if (s.ShipData.Role < RoleName.construction)
                {
                    other.Add(new(GameText.OrderScrap, holdPosition, () => OrderScrap(s)));
                }
                shipMenu.Add(other);
            }
            else
            {
                var viewPlanet = ResourceManager.Texture("UI/viewPlanetIcon");
                shipMenu.Add(new(GameText.ContactLeader, viewPlanet, () => ContactLeader(s)));
            }

            pieMenu.Show(shipMenu);
        }

        Vector2 GetPieMenuPosition()
        {
            if (SelectedShip != null)
                return ProjectToScreenPosition(SelectedShip.Position).ToVec2f();
            if (SelectedPlanet != null)
                return ProjectToScreenPosition(SelectedPlanet.Position3D).ToVec2f();
            return ScreenCenter; // the HUD's, in its UI Scale
        }

        public void OpenCombatMenu(Planet planet, bool stayOnPlanet = false)
        {
            bool doReturnToShip = ViewingShip;
            SetSelectedPlanet(planet);
            returnToShip = doReturnToShip;
            RememberViewBeforePlanet(stayOnPlanet, CamDestination.Z);

            workersPanel = new CombatScreen(this, planet);

            SnapViewTo(new(planet.Position.X, planet.Position.Y + 400, 2500), 5f, 2f);
            LookingAtPlanet = true;
        }

        void ToggleUIComponent(string audioCue, ref bool toggle)
        {
            GameAudio.PlaySfxAsync(audioCue);
            toggle = !toggle;
        }

        public void InputOpenDeepSpaceBuildWindow()
        {
            if (!DeepSpaceBuildWindow.Visible)
            {
                GameAudio.AcceptClick();
                DeepSpaceBuildWindow.InitializeAndShow();
            }
            else
            {
                DeepSpaceBuildWindow.Hide();
            }
        }
    }
}
