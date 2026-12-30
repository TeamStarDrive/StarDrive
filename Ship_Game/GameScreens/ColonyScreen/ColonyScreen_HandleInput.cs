using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using SDGraphics;
using SDUtils;
using Ship_Game.Audio;
using Ship_Game.Ships;
using Rectangle = SDGraphics.Rectangle;

namespace Ship_Game
{
    public partial class ColonyScreen
    {
        int PFacilitiesPlayerTabSelected;

        // Gets the item which we want to use for detail info text
        object GetHoveredDetailItem(InputState input)
        {
            // TODO: replace with a popup window
            if (BuildableList.HitTest(input.CursorPosition))
            {
                foreach (BuildableListItem e in BuildableList.AllEntries)
                {
                    if (e.HoveredRow() is BuildableListItem row)
                    {
                        if (row.Building != null) return row.Building;
                        if (row.Troop != null) return row.Troop;
                    }
                }
            }
            else if (ConstructionQueue.HitTest(input.CursorPosition))
            {
                foreach (ConstructionQueueScrollListItem e in ConstructionQueue.AllEntries)
                {
                    if (e.Hovered)
                    {
                        if (e.Item.Building != null) return e.Item.Building;
                        if (e.Item.TroopType != null) return QueuedTroopSample(e.Item);
                    }
                }
            }

            if (TroopList.Visible && TroopList.HitTest(input.CursorPosition))
            {
                var entries = TroopList.AllEntries;
                for (int i = 0; i < entries.Count; ++i)
                    if (entries[i] is { Troop: not null } e && e.Rect.HitTest(input.CursorPosition))
                        return e.Troop;
            }

            if (SquadAt(input.CursorPosition) is { } squad)
                return squad;

            if (ShowsGrid)
                foreach (PlanetGridSquare pgs in P.TilesList)
                    if (pgs.ClickRect.HitTest(input.CursorPosition))
                        return pgs;

            return null; // default: use planet description text
        }

        QueueItem SampledQueueItem;
        TroopDesign SampledDesign;
        Troop QueueSample;

        Troop QueuedTroopSample(QueueItem q)
        {
            TroopDesign design = P.Owner.QueuedTroopDesign(q.TroopType, q.TroopDesignName);
            if (q != SampledQueueItem || design != SampledDesign)
            {
                SampledQueueItem = q;
                SampledDesign = design;
                ResourceManager.TryCreateTroop(design, P.Owner, out QueueSample);
            }
            return QueueSample ?? ResourceManager.GetTroopTemplate(q.TroopType);
        }

        // the mouse wheel on the planet grid scrolls the details, which start at the top for each new item (4075)
        void ScrollDetailInfo(InputState input)
        {
            if (DetailInfo != DetailScrolledFor)
            {
                DetailScrolledFor = DetailInfo;
                DetailScroll = 0;
            }

            if ((input.ScrollIn || input.ScrollOut) && CanScrollDetails(input.CursorPosition))
                DetailScroll = (DetailScroll + (input.ScrollOut ? 3 : -3) * TextFont.LineSpacing).Clamped(0, MaxDetailScroll);
        }

        public void OnPFacilitiesTabChange(int tabindex)
        {
            // Using PlayerSelectedTab here to be able to return to the tab the player selected when there is no Detail Info item.
            // So if the player selected the trade tab, then viewed a planet tile and then moved the cursor away, the trade tab will be set again
            if (DetailInfo == null)
                PFacilitiesPlayerTabSelected = tabindex;
        }

        public override bool HandleInput(InputState input)
        {
            // always get the currently hovered item
            DetailInfo = GetHoveredDetailItem(input);

            // If there is a detail info, display the Description TAB, else display last tab the player selected.
            PFacilities.SelectedIndex = DetailInfo == null ? PFacilitiesPlayerTabSelected : 1;
            ScrollDetailInfo(input);

            if (!FilterBuildableItems.HandlingInput && !PlanetName.HandlingInput &&  HandleCycleColoniesLeftRight(input))
                return true;

            FilterBuildableItemsLabel.Color = FilterBuildableItems.HandlingInput ? Color.White : Color.Gray;
            P.UpdateIncomes();

            if (SubColonyGrid.HandleInput(input))
                return true;

            // We are monitoring AI Colonies
            if (P.Owner != Player && !Log.HasDebugger)
            {
                if (TroopList.Visible)
                    TroopList.HandleInput(input);
                // Input not captured, let Universe Screen manager what happens
                return false;
            }

            if (HandleTroopSelect(input))
                return true;

            // update all Added UI elements
            if (base.HandleInput(input))
                return true;

            if (HandleExportImportButtons(input))
                return true;

            return false;
        }

        bool HandleTroopSelect(InputState input)
        {
            ClickedTroop = false;
            if (!ShowsGrid)
            {
                foreach (PlanetGridSquare pgs in P.TilesList)
                    pgs.Highlighted = false;
                return false;
            }
            if (HandlePlayerBuiltClick(input))
                return true;

            foreach (PlanetGridSquare pgs in P.TilesList)
            {
                if (!pgs.ClickRect.HitTest(MousePos))
                {
                    pgs.Highlighted = false;
                }
                else
                {
                    if (!pgs.Highlighted)
                    {
                        GameAudio.ButtonMouseOver();
                    }

                    pgs.Highlighted = true;
                }
            }

            if ((Input.RightMouseClick || Input.LeftMouseClick) && SquadAt(MousePos) is { } squad)
            {
                if (Input.RightMouseClick && squad.Loyalty == Player)
                {
                    if (squad.CanLaunch)
                    {
                        P.QueueLaunch(squad);
                        GameAudio.TroopTakeOff();
                    }
                    else
                    {
                        GameAudio.NegativeClick();
                    }
                }
                ClickedTroop = true;
                return true;
            }

            if (!ClickedTroop && (P.OwnerIsPlayer || P.Universe.Debug))
            {
                Vector2 cursor = input.CursorPosition;
                PlanetGridSquare under = TileUnderCursor(cursor);
                if (Input.RightMouseClick && under != null && IconBuildingAt(under, cursor) is { } own)
                    return OfferScrap(own);

                if (under is { Biosphere: true } && new Rectangle(under.ClickRect.X, under.ClickRect.Y, 20, 20).HitTest(cursor)
                    && (Input.RightMouseClick || Input.LeftMouseClick))
                {
                    if (!RefusedInGroundCombat())
                    {
                        BioToScrap = under;
                        OwnerWhenScrapOffered = P.Owner;
                        string message = Localizer.Token(GameText.DoYouWishToScrap);
                        var messageBox = new MessageBoxScreen(P.Universe.Screen, message);
                        messageBox.Accepted = ScrapBioAccepted;
                        ScreenManager.AddScreen(messageBox);
                    }

                    ClickedTroop = true;
                    return true;
                }

                if (Input.RightMouseClick && IconReachingOver(cursor) is { } neighbors)
                    return OfferScrap(neighbors);
            }

            return false;
        }

        PlanetGridSquare TileUnderCursor(Vector2 cursor)
        {
            foreach (PlanetGridSquare pgs in P.TilesList)
                if (pgs.ClickRect.HitTest(cursor))
                    return pgs;
            return null;
        }

        // the building on this tile, if its icon is under the cursor
        static Building IconBuildingAt(PlanetGridSquare pgs, Vector2 cursor)
            => pgs.Building is { } b && BuildingIconRect(pgs).HitTest(cursor) ? b : null;

        // a building whose icon, wider than its tile, reaches over the cursor
        Building IconReachingOver(Vector2 cursor)
        {
            foreach (PlanetGridSquare pgs in P.TilesList)
                if (IconBuildingAt(pgs, cursor) is { } b)
                    return b;
            return null;
        }

        // nothing is scrapped while troops fight on the planet
        bool RefusedInGroundCombat()
        {
            if (!P.RecentCombat)
                return false;
            GameAudio.NegativeClick();
            return true;
        }

        bool OfferScrap(Building b)
        {
            if (!RefusedInGroundCombat() && b.Scrappable)
            {
                ToScrap = b;
                OwnerWhenScrapOffered = P.Owner;
                string message = string.Format(Localizer.Token(GameText.ScrapBuildingConfirm), b.TranslatedName.Text);
                var messageBox = new MessageBoxScreen(P.Universe.Screen, message);
                messageBox.Accepted = ScrapAccepted;
                ScreenManager.AddScreen(messageBox);
            }

            ClickedTroop = true;
            return true;
        }

        // Checked before the troops, whose icons can cover part of the lock
        bool HandlePlayerBuiltClick(InputState input)
        {
            if (!input.LeftMouseClick)
                return false;

            foreach (PlanetGridSquare pgs in P.TilesList)
            {
                if (!PlayerBuiltRect(pgs).HitTest(input.CursorPosition) || !IsProtectedPlayerBuilt(pgs))
                    continue;

                Building protectedBuilding = pgs.Building ?? pgs.QItem?.Building;
                if (protectedBuilding == null)
                    return false;

                ToUnprotect = pgs;
                string message = string.Format(Localizer.Token(GameText.RemovePlayerBuiltProtectionConfirm),
                                               protectedBuilding.TranslatedName.Text);
                var messageBox = new MessageBoxScreen(P.Universe.Screen, message);
                messageBox.Accepted = RemovePlayerBuiltProtectionAccepted;
                ScreenManager.AddScreen(messageBox);
                return true;
            }

            return false;
        }

        void OnChangeColony(int change)
        {
            var planets = P.Owner.GetPlanets();
            int newIndex = planets.IndexOf(P) + change;
            if (newIndex >= planets.Count) newIndex = 0;
            else if (newIndex < 0) newIndex = planets.Count - 1;

            Planet nextOrPrevPlanet = planets[newIndex];
            if (nextOrPrevPlanet != P)
            {
                Universe.Screen.workersPanel = new ColonyScreen(Universe.Screen, nextOrPrevPlanet, Eui,
                    GovernorDetails.CurrentTabIndex, PFacilitiesPlayerTabSelected);
                Universe.Screen.StayOnViewedPlanetWhenClosed();
            }
        }

        bool HandleCycleColoniesLeftRight(InputState input)
        {
            bool canView = (P.Universe.Debug || P.OwnerIsPlayer);
            if (canView && (input.Left || input.Right))
            {
                int change = input.Left ? -1 : +1;
                OnChangeColony(change);
                return true; // planet changed, ColonyScreen will be replaced
            }

            return false;
        }

        bool HandleExportImportButtons(InputState input)
        {
            if (FoodDropDown.r.HitTest(input.CursorPosition) && input.LeftMouseClick)
            {
                FoodDropDown.Toggle();
                GameAudio.AcceptClick();
                P.FS = (Planet.GoodState) ((int) P.FS + (int) Planet.GoodState.IMPORT);
                if (P.FS > Planet.GoodState.EXPORT)
                    P.FS = Planet.GoodState.STORE;
                return true;
            }

            if (ProdDropDown.r.HitTest(input.CursorPosition) && input.LeftMouseClick)
            {
                ProdDropDown.Toggle();
                GameAudio.AcceptClick();
                P.PS = (Planet.GoodState) ((int) P.PS + (int) Planet.GoodState.IMPORT);
                if (P.PS > Planet.GoodState.EXPORT)
                    P.PS = Planet.GoodState.STORE;
                return true;
            }
            return false;
        }
    }
}
