using System;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using SDGraphics;
using SDUtils;
using Ship_Game.Audio;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;
using Ship_Game.Universe;
using Ship_Game.UI;
using System.Diagnostics;
using System.Web;

namespace Ship_Game.GameScreens.ShipDesign
{
    public sealed class ShipDesignLoadScreen : GameScreen
    {
        readonly ShipDesignScreen Screen;
        UniverseState Universe => Screen.ParentUniverse.UState;

        bool ShowOnlyPlayerDesigns;
        bool ShowEmpireLockedDesigns;
        readonly bool UnlockAllDesigns;

        UITextEntry Filter;
        string DefaultFilterText;
        PlayerDesignToggleButton PlayerDesignsToggle;
        ToggleButton ShowMissingTechDesignToggleButton;
        ScrollList<DesignListItem> AvailableDesignsList;
        ShipInfoOverlayComponent ShipInfoOverlay;

        IShipDesign SelectedShip;
        IShipDesign SelectedWIP;

        Array<Ships.ShipDesign> WIPs = new Array<Ships.ShipDesign>();
        string[] AlligibleEmpiresForLockedShipDisplay;

        public ShipDesignLoadScreen(ShipDesignScreen screen, bool unlockAll) : base(screen, toPause: null)
        {
            Screen = screen;
            IsPopup = true;
            TransitionOnTime  = 0.25f;
            TransitionOffTime = 0.25f;
            UnlockAllDesigns = unlockAll;
            PopulateAlligibleEmpiresForLockedShipDisplay();
        }

        void PopulateAlligibleEmpiresForLockedShipDisplay()
        {
            AlligibleEmpiresForLockedShipDisplay = Universe.MajorEmpires.FilterSelect
                (e => e.isPlayer || e.data.AbsorbedBy == Screen.Player.data.Traits.Name, e => e.data.ShipType);
        }

        class DesignListItem : ScrollListItem<DesignListItem>
        {
            readonly ShipDesignLoadScreen Screen;
            public readonly IShipDesign Design;
            public readonly bool IsWIP;
            public readonly bool CanBeBuilt;
            readonly string[] MissingTechs;
            readonly string[] MissingTechsAlreadyIQueue;
            readonly Empire Player;
            readonly float Strength;
            readonly string StrengthText;
            readonly float StrengthWidth;
            readonly string Population; // a habitat's population bonus, null for other designs

            public DesignListItem(ShipDesignLoadScreen screen, string headerText) : base(headerText)
            {
                Screen = screen;
                Player = screen.Screen.Player;
                MissingTechs = Array.Empty<string>();
                MissingTechsAlreadyIQueue = Array.Empty<string>();
            }

            public DesignListItem(ShipDesignLoadScreen screen, IShipDesign design, bool isWIP)
            {
                Screen = screen;
                Design = design;
                IsWIP  = isWIP;
                Player = screen.Screen.Player;
                CanBeBuilt = Player.WeCanBuildThis(design);
                MissingTechs = Design.TechsNeeded.Filter(t => !Player.UnlockedTechs.Any(te => te.UID == t));
                MissingTechsAlreadyIQueue = MissingTechs.Filter(Player.Research.IsQueued);
                // a WIP is read again each time the screen opens, so it stays out of the empire's cache
                Strength = isWIP ? ShipStrength.OfDesign(design, design.GetOrLoadDesignSlots(), Player) : design.GetStrength(Player);
                StrengthText = $"{Localizer.Token(GameText.Strength)}: {Strength.GetNumberString()}";
                StrengthWidth = Fonts.Arial8Bold.TextWidth(StrengthText);
                float pop = design.HabitatMaxPopIncrease / 1000f;
                if (pop > 0f)
                    Population = $"{Localizer.Token(GameText.MaxPopulation)}: {pop.GetNumberString()}";

                if (!isWIP)
                {
                    if (!design.IsReadonlyDesign && !design.IsFromSave)
                        AddCancel(new(-30, 0), Localizer.Token(GameText.DeleteShipDesignTip),
                            () => PromptDeleteShip(design.Name));

                    if (!CanBeBuilt && MissingTechs.Length > 0 && MissingTechsAlreadyIQueue.Length < MissingTechs.Length)
                    {
                        AddResearch(new(-50, 0), Localizer.Token(GameText.ResearchShipDesignTip),
                            () => PromptResearchShip(design.Name, MissingTechs, MissingTechsAlreadyIQueue));
                    }

                }
                else
                {
                    AddCancel(new(-30, -45), Localizer.Token(GameText.DeleteWipDesignTip),
                        () => PromptDeleteShip(design.Name));

                    AddDelete(new(-30, 15), Localizer.Token(GameText.DeleteAllWipVersionsTip),
                        () => PromptDeleteWIPVersions(design.Name));
                }
            }

            void PromptResearchShip(string shipId, string[] missingTechs, string[] techsInQueue)
            {
                string techList = string.Join("\n", EnrichTechListWithTranslatedNames(missingTechs.Filter(t => !techsInQueue.Contains(t))));
                string inQueue = string.Join("\n", EnrichTechListWithTranslatedNames(techsInQueue));
                string alreadyInQueue = inQueue.IsEmpty() ? string.Empty : string.Format(Localizer.Token(GameText.ResearchTechsAlreadyQueued), inQueue);
                string confirm = string.Format(Localizer.Token(GameText.ConfirmResearchMissingTechs), missingTechs.Length, shipId, alreadyInQueue, techList);
                Screen.ScreenManager.AddScreen(new MessageBoxScreen(Screen, confirm, width: ShipDesignSaveScreen.MessageBoxWidth)
                {
                    Accepted = () => Screen.ResearchShipTech(missingTechs)
                });

                Array<string> EnrichTechListWithTranslatedNames(string[] techList)
                {
                    Array<string> translatedTechs = new Array<string>();
                    foreach (string techName in techList)
                    {
                        if (Player.TryGetTechEntry(techName, out TechEntry tech))
                            translatedTechs.Add(tech.Tech.Name.Text);
                    }

                    return translatedTechs;
                }
            }

            void PromptDeleteShip(string shipId)
            {
                if (Screen.Universe.Ships.Any(s => s.Name == shipId))
                {
                    GameAudio.NegativeClick();
                    Screen.ScreenManager.AddScreen(new MessageBoxScreen(Screen.Screen, string.Format(Localizer.Token(GameText.DesignInUniverseNoDelete), shipId),
                                                                        MessageBoxButtons.Ok, ShipDesignSaveScreen.MessageBoxWidth));
                    return;
                }

                if (Screen.Universe.Derelicts.AnyMayComeBackAs(shipId))
                {
                    GameAudio.NegativeClick();
                    Screen.ScreenManager.AddScreen(new MessageBoxScreen(Screen.Screen, string.Format(Localizer.Token(GameText.DesignDerelictNoDelete), shipId),
                                                                        MessageBoxButtons.Ok, ShipDesignSaveScreen.MessageBoxWidth));
                    return;
                }

                if (HelperFunctions.DesignInQueue(Screen.Screen, shipId, out string playerPlanets))
                {
                    GameAudio.NegativeClick();
                    if (playerPlanets.NotEmpty())
                    {
                        Screen.ScreenManager.AddScreen(new MessageBoxScreen
                            (Screen, string.Format(Localizer.Token(GameText.DesignInOurQueuesNoDelete), shipId, playerPlanets),
                                     MessageBoxButtons.Ok, ShipDesignSaveScreen.MessageBoxWidth));
                    }
                    else
                    {
                        Screen.ScreenManager.AddScreen(new MessageBoxScreen
                            (Screen, string.Format(Localizer.Token(GameText.DesignInOtherQueueNoDelete), shipId),
                                     MessageBoxButtons.Ok, ShipDesignSaveScreen.MessageBoxWidth));
                    }

                    return;
                }

                Screen.ScreenManager.AddScreen(new MessageBoxScreen(Screen, string.Format(Localizer.Token(GameText.ConfirmDeleteDesign), shipId),
                                                                    width: ShipDesignSaveScreen.MessageBoxWidth)
                {
                    Accepted = () => Screen.DeleteAccepted(shipId)
                });
            }

            void PromptDeleteWIPVersions(string shipId)
            {
                string shipPrefix = ShipDesignWIP.GetWipShipNameAndNum(shipId);
                Screen.ScreenManager.AddScreen(new MessageBoxScreen(Screen, string.Format(Localizer.Token(GameText.ConfirmDeleteAllWipVersions), shipPrefix),
                                                                    width: ShipDesignSaveScreen.MessageBoxWidth)
                {
                    Accepted = () => Screen.DeleteWIPVersionAccepted(shipId)
                });
            }

            public override void Draw(SpriteBatch batch, DrawTimes elapsed)
            {
                base.Draw(batch, elapsed);
                if (Design != null)
                {
                    var icon = new Vector2(X + 35f, Y);
                    batch.Draw(Design.Icon, new RectF(icon.X, icon.Y, 29, 30), Color.White);
                    var p = new Vector2(icon.X + 40f, icon.Y + 3f);
                    batch.DrawString(Fonts.Arial12Bold, Design.Name, p, CanBeBuilt ? Screen.Screen.Player.EmpireColor : Color.Gray);
                    p.Y += Fonts.Arial12Bold.LineSpacing;

                    if (!IsWIP)
                    {
                        var hullName = Design.BaseHull.VisibleName ?? "<VisibleName was null>";
                        batch.DrawString(Fonts.Arial8Bold, hullName, p, Color.DarkGray);
                        p.X += Fonts.Arial8Bold.TextWidth(hullName) + 8;
                    }
                    else
                    {
                        var roleName = Localizer.GetRole(Design.Role, Screen.Screen.Player);
                        batch.DrawString(Fonts.Arial8Bold, roleName, p, Color.Orange);
                        p.X += Fonts.Arial8Bold.TextWidth(roleName) + 8;
                    }

                    batch.DrawString(Fonts.Arial8Bold, StrengthText, p, Color.Orange);

                    if (Population != null)
                    {
                        p.X += StrengthWidth + 8;
                        batch.DrawString(Fonts.Arial8Bold, Population, p, Color.LightGreen);
                    }
                }
            }
        }

        public override void LoadContent()
        {
            Elements.Clear();

            Rect = new(ScreenWidth / 2 - 250, ScreenHeight / 2 - 300, 500, 600);

            RectF designsRect = new(X + 20, Y + 60, Width - 40, Height - 80);
            var designs = Add(new SubmenuScrollList<DesignListItem>(designsRect, GameText.AvailableDesigns));
            designs.SetBackground(new Menu1(Rect));

            AvailableDesignsList = designs.List;
            AvailableDesignsList.EnableItemHighlight = true;
            AvailableDesignsList.OnClick       = OnDesignListItemClicked;
            AvailableDesignsList.OnDoubleClick = OnDesignListItemDoubleClicked;

            PlayerDesignsToggle = Add(new PlayerDesignToggleButton(new Vector2(designs.Right - 65, designs.Y+1)));
            PlayerDesignsToggle.IsToggled = ShowOnlyPlayerDesigns = !Screen.Player.Universe.P.ShowAllDesigns;
            PlayerDesignsToggle.OnClick = p =>
            {
                GameAudio.AcceptClick();
                Screen.Player.Universe.P.ShowAllDesigns = !Screen.Player.Universe.P.ShowAllDesigns;
                ShowOnlyPlayerDesigns = !Screen.Player.Universe.P.ShowAllDesigns;
                PlayerDesignsToggle.IsToggled = !Screen.Player.Universe.P.ShowAllDesigns;
                Filter.Text = DefaultFilterText;
                LoadShipTemplates(filter:null);
            };

            ShowMissingTechDesignToggleButton = Add(new ToggleButton(new Vector2(designs.Right - 30, designs.Y + 1),  ToggleButtonStyle.LockedDesigns, "SelectionBox/icon_formation_stop"));
            ShowMissingTechDesignToggleButton.IsToggled = ShowEmpireLockedDesigns;
            ShowMissingTechDesignToggleButton.Tooltip = GameText.ShowEmpireLockedDesignsTip;
            ShowMissingTechDesignToggleButton.OnClick = p =>
            {
                GameAudio.AcceptClick();
                ShowEmpireLockedDesigns = !ShowEmpireLockedDesigns;
                ShowMissingTechDesignToggleButton.IsToggled = ShowEmpireLockedDesigns;
                Filter.Text = DefaultFilterText;
                LoadShipTemplates(filter: null);
            };

            DefaultFilterText = Localizer.Token(GameText.ChooseAShipToLoad);
            Filter = Add(new UITextEntry(X + 20, Y + 20, designs.Width - 120, Fonts.Arial20Bold, DefaultFilterText));
            Filter.AutoCaptureOnKeys = true;
            Filter.AutoCaptureLoseFocusTime = 0.5f;
            Filter.OnTextChanged = LoadShipTemplates;
            Filter.OnTextInputCapture = () =>
            {
                if (Filter.Text == DefaultFilterText)
                    Filter.Text = "";
            };

            ButtonSmall(designs.Right - 88, Filter.Y - 2, text:GameText.Load, click: b =>
            {
                LoadShipToScreen();
            });

            ShipInfoOverlay = Add(new ShipInfoOverlayComponent(this, Universe));
            AvailableDesignsList.OnHovered = (item) =>
            {
                ShipInfoOverlay.ShowToLeftOf(item?.Pos ?? Vector2.Zero, item?.Design);
            };

            WIPs.Clear();
            foreach (FileInfo info in Dir.GetFiles(Dir.StarDriveAppData + "/WIP", "design"))
            {
                Ships.ShipDesign newShipData = Ships.ShipDesign.Parse(info);
                if (newShipData == null)
                    continue;
                if (UnlockAllDesigns || Screen.Player.WeCanShowThisWIP(newShipData) && !IsTurnedOff(newShipData, Universe.P))
                    WIPs.Add(newShipData);
            }

            LoadShipTemplates(filter:null);
        }

        void OnDesignListItemClicked(DesignListItem item)
        {
            if (item.Design != null)
            {
                if (item.IsWIP)
                    SelectedWIP = item.Design;
                else
                    SelectedShip = item.Design;
            }
        }

        void OnDesignListItemDoubleClicked(DesignListItem item)
        {
            if (item.CanBeBuilt)
            {
                OnDesignListItemClicked(item);
                LoadShipToScreen();
            }
            else
            {
                GameAudio.NegativeClick();
            }
        }

        void ResearchShipTech(string[] neededTechs)
        {
            var techEntries = neededTechs.Select(t => Screen.Player.GetTechEntry(t)).Sorted(t => t.TechCost);
            foreach (TechEntry enrty in techEntries)
                Screen.Player.Research.AddTechToQueue(enrty.UID);

            PostResearchOrDeleteDesign();
        }

        void DeleteAccepted(string shipToDelete)
        {
            ResourceManager.DeleteShip(Universe, shipToDelete);
            PostResearchOrDeleteDesign();
        }

        void DeleteWIPVersionAccepted(string wipToDelete)
        {
            ShipDesignWIP.RemoveRelatedWiPs(Universe, wipToDelete);
            PostResearchOrDeleteDesign();
        }

        void PostResearchOrDeleteDesign()
        {
            GameAudio.EchoAffirmative();
            ShipInfoOverlay.Hide();
            LoadContent();
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            ScreenManager.FadeBackBufferToBlack(TransitionAlpha * 2 / 3);
            batch.SafeBegin();            
            base.Draw(batch, elapsed);
            PlayerDesignsToggle.Draw(batch, elapsed);
            batch.SafeEnd();
        }

        void LoadShipTemplates(string filter)
        {
            // if filter is set to the default prompt, treat it as if there is no filter
            if (filter == DefaultFilterText)
                filter = null;

            filter = filter?.ToLower();

            SelectedShip = null;
            SelectedWIP = null;

            Ship[] ships = ResourceManager.Ships.Ships
                .Filter(s => CanShowDesign(s, filter))
                .OrderBy(s => !s.ShipData.IsPlayerDesign)
                .ThenBy(s => s.BaseHull.Style != Screen.Player.data.Traits.ShipType)
                .ThenBy(s => s.BaseHull.Style)
                .ThenByDescending(s => s.ShipData.GetStrength(Screen.Player))
                .ThenBy(s => s.Name).ToArr();

            AvailableDesignsList.Reset();

            if (filter.IsEmpty())
            {
                var shipsByRole = new Map<string, Array<Ship>>();

                foreach (Ship ship in ships)
                {
                    string role = ship.BaseHull.IsHabitatHull ? ship.BaseHull.RoleText(Screen.Player) : Localizer.GetRole(ship.DesignRole, Screen.Player);
                    if (!shipsByRole.TryGetValue(role, out Array<Ship> roleShips))
                    {
                        shipsByRole[role] = roleShips = new Array<Ship>();
                    }
                    roleShips.Add(ship);
                }

                var shipsByRoleArray = shipsByRole.ToArray();
                Array.Sort(keys:shipsByRole.Keys.ToArr(), shipsByRoleArray);

                foreach (var roleAndShips in shipsByRoleArray)
                {
                    string role = roleAndShips.Key;
                    DesignListItem group = AvailableDesignsList.AddItem(new DesignListItem(this, role));
                    foreach (Ship ship in roleAndShips.Value)
                        group.AddSubItem(new DesignListItem(this, ship.ShipData, isWIP:false));
                }

                if (WIPs.Count > 0)
                {
                    DesignListItem wip = AvailableDesignsList.AddItem(new DesignListItem(this, Localizer.Token(GameText.WipDesignsHeader)));
                    foreach (Ships.ShipDesign wipHull in WIPs)
                        wip.AddSubItem(new DesignListItem(this, wipHull, isWIP:true));
                }
            }
            else
            {
                foreach (Ship ship in ships)
                    AvailableDesignsList.AddItem(new DesignListItem(this, ship.ShipData, isWIP:false));
                foreach (Ships.ShipDesign wipHull in WIPs)
                    AvailableDesignsList.AddItem(new DesignListItem(this, wipHull, isWIP:true));
            }
        }

        bool CanShowDesign(Ship ship, string filter)
        {
            if (filter.NotEmpty() &&
                !ship.Name.ToLower().Contains(filter) &&
                !ship.BaseHull.HullName.ToLower().Contains(filter))
            {
                return false;
            }

            IShipDesign design = ship.ShipData;
            if (ShowOnlyPlayerDesigns && !design.IsPlayerDesign)
                return false;

            if (UnlockAllDesigns) // if universe is DeveloperUniverse, all designs are visible
                return !design.Deleted;

            return !design.Deleted
                && !design.IsShipyard
                && (Screen.Player.WeCanBuildThis(design) || CanShowPlayerLockedDesign(design))
                && (!design.IsSubspaceProjector || Screen.EnableDebugFeatures) // ignore subspace projectors (unless debug features are enabled)
                && (!design.IsDysonSwarmController || Screen.EnableDebugFeatures) // ignore Dyson Swarm Sats (unless debug features are enabled)
                && (!design.IsSalvagePlatform || Screen.EnableDebugFeatures) // ignore the salvage platform (unless debug features are enabled)
                && (!design.IsUnitTestShip || Screen.EnableDebugFeatures) // ignore unit testing ships (unless debug features are enabled)
                && !IsTurnedOff(design, Universe.P)
                && ResourceManager.ShipRoles.TryGetValue(design.Role, out ShipRole sr) && !sr.Protected;
        }

        // with salvage ops off, the salvage stations, the salvage ships and the salvage platform are not listed, debug features or not
        public static bool IsTurnedOff(IShipDesign design, UniverseParams p)
        {
            return !p.SalvageOps && (design.IsSalvageStation || design.IsSalvageShip || design.IsSalvagePlatform);
        }

        void LoadShipToScreen()
        {
            Screen.ChangeHull(SelectedShip ?? SelectedWIP);
            ExitScreen();
        }

        bool CanShowPlayerLockedDesign(IShipDesign design)
        {
            if (!ShowEmpireLockedDesigns || !Screen.Player.IsHullUnlocked(design.Hull))
                return false;

            return AlligibleEmpiresForLockedShipDisplay.Contains(design.ShipStyle);
        }

        public class PlayerDesignToggleButton : ToggleButton
        {
            public PlayerDesignToggleButton(Vector2 pos) :  base(pos, ToggleButtonStyle.PlayerDesigns, "SelectionBox/icon_PlayerDesigns")
            {
                Tooltip = GameText.ToggleToDisplayOnlyPlayerdesigned;
            }
        }
    }
}
