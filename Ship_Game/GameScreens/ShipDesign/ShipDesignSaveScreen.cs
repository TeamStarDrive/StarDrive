using System;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using SDGraphics;
using SDUtils;
using Ship_Game.Audio;
using Ship_Game.GameScreens.ShipDesign;
using Ship_Game.Ships;
using Ship_Game.UI;
using Vector2 = SDGraphics.Vector2;
using Rectangle = SDGraphics.Rectangle;
using Ship_Game.Universe;

namespace Ship_Game
{
    public sealed class ShipDesignSaveScreen : GameScreen
    {
        readonly ShipDesignScreen Screen;
        UniverseState Universe => Screen.ParentUniverse.UState;
        public readonly string ShipName;
        UITextEntry EnterNameArea;
        string BaseWIPName;
        SubmenuScrollList<ShipDesignListItem> SubAllDesigns;
        ScrollList<ShipDesignListItem> ShipDesigns;
        ShipInfoOverlayComponent ShipInfoOverlay;

        readonly bool Hulls;

        internal const int MessageBoxWidth = 540;

        public ShipDesignSaveScreen(ShipDesignScreen screen, string shipName, bool hullDesigner = false)
            : base(screen, toPause: null)
        {
            Screen = screen;
            Rect = new Rectangle(ScreenWidth / 2 - 250, ScreenHeight / 2 - 300, 500, 600);
            BaseWIPName = shipName.Contains("_WIP") ? shipName : "";
            ShipName = hullDesigner ? shipName : shipName.Replace("/", "-").Replace("_", "-");
            IsPopup = true;
            TransitionOnTime = 0.25f;
            TransitionOffTime = 0.25f;
            Hulls = hullDesigner;
        }

        public class ShipDesignListItem : ScrollListItem<ShipDesignListItem>
        {
            public readonly string ShipName;
            public readonly IShipDesign Design;
            readonly ShipHull Hull;
            readonly bool CanBuild;
            readonly bool CanModifyDesign;
            readonly string Role;
            Color NameColor = Color.White;
            public ShipDesignListItem(IShipDesign template, bool canBuild, Color color, Empire player)
            {
                ShipName = template.Name;
                Design = template;
                CanBuild = canBuild;
                CanModifyDesign = Design.IsPlayerDesign;
                NameColor = color;
                Role = Localizer.GetRole(template.Role, player);
            }
            public ShipDesignListItem(ShipHull hull, Empire player)
            {
                ShipName = hull.VisibleName;
                Hull = hull;
                CanBuild = true;
                CanModifyDesign = true;
                Role = Localizer.GetRole(hull.Role, player);
            }
            public override void Draw(SpriteBatch batch, DrawTimes elapsed)
            {
                string reserved = CanModifyDesign ? "" : Localizer.Token(GameText.ReservedDesignNameLabel);
                SubTexture icon = Design?.Icon ?? Hull?.Icon;

                batch.Draw(icon, new Rectangle((int)X, (int)Y, 48, 48));
                batch.DrawString(Fonts.Arial12Bold, ShipName, X+52, Y+4, CanBuild ? NameColor : Color.Gray);
                batch.DrawString(Fonts.Arial8Bold, $"{Role} {reserved}", X+54, Y+19, CanModifyDesign ? Color.Green : Color.IndianRed);
                base.Draw(batch, elapsed);
            }
        }

        public override void LoadContent()
        {
            RectF bkg = new(Rect.X + 20, Rect.Y + 20, Rect.Width - 40, 80);
            Submenu background = Add(new Submenu(bkg, Hulls ? GameText.SaveHullDesign : GameText.SaveShipDesign));
            background.SetBackground(new Menu1(Rect));

            RectF subAllDesignsR = new(background.X, background.Y + 90, background.Width, Rect.Height - background.Height - 50);
            SubAllDesigns = Add(new SubmenuScrollList<ShipDesignListItem>(subAllDesignsR, GameText.SimilarDesignNames));

            EnterNameArea = Add(new UITextEntry(background.Pos + new Vector2(20, 40), GameText.DesignName));
            EnterNameArea.Text = ShipName;
            EnterNameArea.Color = Colors.Cream;
            EnterNameArea.OnTextChanged = PopulateDesigns;

            ShipDesigns = SubAllDesigns.List;
            ShipDesigns.EnableItemHighlight = true;
            ShipDesigns.OnClick = OnShipDesignItemClicked;

            PopulateDesigns(ShipName);
            ButtonSmall(background.Right - 88, EnterNameArea.Y - 2, GameText.Save, OnSaveClicked);

            ShipInfoOverlay = Add(new ShipInfoOverlayComponent(this, Universe));
            ShipDesigns.OnHovered = (item) =>
            {
                if (item != null && (Screen.EnableDebugFeatures || Screen.Player.CanBuildShip(item.Design)))
                    ShipInfoOverlay.ShowToLeftOf(item?.Pos ?? Vector2.Zero, item?.Design);
                else
                    ShipInfoOverlay.Hide();
            };

            base.LoadContent();
        }

        void PopulateDesigns(string shipNameMatch)
        {
            string filter = shipNameMatch.ToLower();
            if (Hulls)
            {
                ShipHull[] hulls = ResourceManager.Hulls
                    .Filter(h => h.Style == Screen.CurrentHull.Style && h.VisibleName.ToLower().Contains(filter));

                ShipDesigns.SetItems(hulls.Select(h => new ShipDesignListItem(h, Screen.Player)));
            }
            else
            {
                IShipDesign[] shipList = ResourceManager.Ships.Designs
                    .Filter(s => !s.Deleted && s.Name.ToLower().Contains(filter));

                ShipDesigns.SetItems(shipList.Select(s => 
                    new ShipDesignListItem(s, Screen.Player.CanBuildShip(s), Screen.Player.EmpireColor, Screen.Player)));
            }
        }

        void OnShipDesignItemClicked(ShipDesignListItem item)
        {
            EnterNameArea.Text = item.ShipName;
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            ScreenManager.FadeBackBufferToBlack(TransitionAlpha * 2 / 3);
            batch.SafeBegin();
            base.Draw(batch, elapsed);
            batch.SafeEnd();
        }

        void OnSaveClicked(UIButton b)
        {
            EnterNameArea.StopInput();
            TrySave();
        }

        void OverWriteAccepted(string shipOrHullName, FileInfo overwriteProtected)
        {
            GameAudio.AffirmativeClick();

            if (Hulls)
            {
                ShipHull saved = Screen.SaveHullDesign(shipOrHullName, overwriteProtected);
                if (saved == null)
                {
                    GameAudio.NegativeClick();
                    ScreenManager.AddScreen(new MessageBoxScreen(this, string.Format(Localizer.Token(GameText.HullSaveFailed), shipOrHullName),
                                                                 MessageBoxButtons.Ok, MessageBoxWidth));
                    return;
                }

                if (!ResourceManager.Hull(saved.HullName, out ShipHull _))
                {
                    Log.Error($"Failed to get Hull Template after Save: {saved.HullName}");
                    return;
                }
            }
            else
            {
                Screen.SaveShipDesign(shipOrHullName, overwriteProtected);
                if (BaseWIPName.NotEmpty())
                    ShipDesignWIP.RemoveRelatedWiPs(Universe, BaseWIPName);
                if (!ResourceManager.GetShipTemplate(shipOrHullName, out Ship ship))
                {
                    Log.Error($"Failed to get Ship Template after Save: {shipOrHullName}");
                    return;
                }

                UpdateConstructionQueue(ship, shipOrHullName);
            }

            ExitScreen();
        }

        void UpdateConstructionQueue(Ship ship, string shipOrHullName)
        {
            Empire emp = Screen.Player;
            try
            {
                foreach (Planet p in emp.GetPlanets())
                {
                    foreach (QueueItem qi in p.ConstructionQueue)
                    {
                        if (qi.isShip && qi.ShipData.Name == shipOrHullName)
                        {
                            qi.ShipData = ship.ShipData;
                            qi.Cost = ship.ShipData.GetCost(emp);
                        }
                    }
                }
            }
            catch (Exception x)
            {
                Log.Error(x, "Failed to set strength or rename during ship save");
            }
        }

        void TrySave()
        {
            string shipOrHullName = EnterNameArea.Text;

            if (shipOrHullName.IsEmpty())
            {
                GameText enterName = Hulls ? GameText.EnterHullName : GameText.EnterDesignName;
                ScreenManager.AddScreen(new MessageBoxScreen(this, Localizer.Token(enterName), MessageBoxButtons.Ok, MessageBoxWidth));
                GameAudio.NegativeClick();
                return;
            }

            bool exists = false;
            bool reserved = false;
            FileInfo source = null;
            string existingHullName = null;

            if (Hulls)
            {
                string problem = ShipDesignScreen.HullNameProblem(Screen.CurrentHull, shipOrHullName);
                if (problem != null)
                {
                    GameAudio.NegativeClick();
                    ScreenManager.AddScreen(new MessageBoxScreen(this, problem, MessageBoxButtons.Ok, MessageBoxWidth));
                    return;
                }

                ShipHull hull = ShipDesignScreen.ExistingHull(Screen.CurrentHull, shipOrHullName);
                exists = hull != null;
                source = hull?.Source;
                existingHullName = hull?.HullName;
            }
            else
            {
                IShipDesign ship = ResourceManager.Ships.Designs.FirstOrDefault(s => s.Name == shipOrHullName);
                exists = ship != null;
                source = ship?.Source;
                reserved = ship?.IsReadonlyDesign == true;

                if (reserved && !Screen.EnableDebugFeatures)
                {
                    GameAudio.NegativeClick();
                    ScreenManager.AddScreen(new MessageBoxScreen(this, string.Format(Localizer.Token(GameText.ReservedDesignNoOverwrite), shipOrHullName),
                                                                 width: MessageBoxWidth));
                    return;
                }

                // Note - UState.Ships is not thread safe, but the game is paused in this screen
                if (Universe.Ships.Any(s => s.Name == shipOrHullName))
                {
                    GameAudio.NegativeClick();
                    ScreenManager.AddScreen(new MessageBoxScreen(this, string.Format(Localizer.Token(GameText.DesignInUniverseNoOverwrite), shipOrHullName),
                                                                 MessageBoxButtons.Ok, MessageBoxWidth));
                    return;
                }

                if (Universe.Derelicts.AnyMayComeBackAs(shipOrHullName))
                {
                    GameAudio.NegativeClick();
                    ScreenManager.AddScreen(new MessageBoxScreen(this, string.Format(Localizer.Token(GameText.DesignDerelictNoOverwrite), shipOrHullName),
                                                                 MessageBoxButtons.Ok, MessageBoxWidth));
                    return;
                }

                if (HelperFunctions.DesignInQueue(Screen, shipOrHullName, out string playerPlanets))
                {
                    GameAudio.NegativeClick();
                    if (playerPlanets.NotEmpty())
                    {
                        ScreenManager.AddScreen(new MessageBoxScreen
                            (this, string.Format(Localizer.Token(GameText.DesignInOurQueuesNoOverwrite), shipOrHullName, playerPlanets),
                                   MessageBoxButtons.Ok, MessageBoxWidth));
                    }
                    else
                    {
                        ScreenManager.AddScreen(new MessageBoxScreen
                            (this, string.Format(Localizer.Token(GameText.DesignInOtherQueueNoOverwrite), shipOrHullName),
                                   MessageBoxButtons.Ok, MessageBoxWidth));
                    }

                    return;
                }
            }

            if (exists)
            {
                GameAudio.NegativeClick();
                string alreadyExists = OverwriteQuestion(shipOrHullName, Hulls, existingHullName, reserved, source);
                ScreenManager.AddScreen(new MessageBoxScreen(this, alreadyExists, width: MessageBoxWidth)
                {
                    Accepted = () => OverWriteAccepted(shipOrHullName, reserved ? source : null)
                });;
            }
            else
            {
                OverWriteAccepted(shipOrHullName, null);
            }
        }

        // a design registered from a save (ShipDesign.OnDeserialized) is read-only and has no Source
        internal static string OverwriteQuestion(string name, bool hull, string existingHullName, bool reserved, FileInfo source)
        {
            if (hull)
                return string.Format(Localizer.Token(GameText.OverwriteHullQuestion), name, existingHullName);
            if (reserved && source != null)
                return string.Format(Localizer.Token(GameText.OverwriteReservedDesignFileQuestion), name, source.RelPath());
            if (reserved)
                return string.Format(Localizer.Token(GameText.OverwriteReservedDesignFromSaveQuestion), name);
            return string.Format(Localizer.Token(GameText.OverwriteDesignQuestion), name);
        }

        public override bool HandleInput(InputState input)
        {
            return base.HandleInput(input);
        }
    }
}