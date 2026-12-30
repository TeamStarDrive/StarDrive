using System.Linq;
using SDGraphics;
using SDUtils;
using Ship_Game.Audio;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;

namespace Ship_Game
{
    public partial class ColonyScreen
    {
        bool ResetBuildableList;
        string FilterItemsText;

        readonly string BuildingsTabText = Localizer.Token(GameText.Buildings); // BUILDINGS
        readonly string ShipsTabText = Localizer.Token(GameText.Ships); // SHIPS
        readonly string TroopsTabText = Localizer.Token(GameText.Troops); // TROOPS

        void OnBuildableTabChanged(int tabIndex)
        {
            PlayerDesignsToggle.Visible    = BuildableTabs.IsSelected(ShipsTabText);
            ShowObsoleteTroops.Visible     = BuildableTabs.IsSelected(TroopsTabText);
            BuildableList.EnableDragOutEvents = BuildableTabs.IsSelected(BuildingsTabText);
            ResetBuildableList = true;
        }

        void OnPlayerDesignsToggleClicked(ToggleButton button)
        {
            Universe.P.ShowAllDesigns = !Universe.P.ShowAllDesigns;
            PlayerDesignsToggle.IsToggled = !Universe.P.ShowAllDesigns;
            ResetBuildableList = true;
        }

        void ResetBuildableTabs()
        {
            int selected = BuildableTabs.SelectedIndex;

            BuildableTabs.ClearTabs();
            BuildableTabs.AddTab(BuildingsTabText);
            if (P.HasSpacePort)     BuildableTabs.AddTab(ShipsTabText);
            if (P.CanBuildInfantry) BuildableTabs.AddTab(TroopsTabText);

            BuildableTabs.SelectedIndex = selected;
        }

        void UpdateBuildAndConstructLists(float elapsedTime)
        {
            if (P.HasSpacePort     && !BuildableTabs.ContainsTab(ShipsTabText) ||
                P.CanBuildInfantry && !BuildableTabs.ContainsTab(TroopsTabText))
            {
                ResetBuildableTabs();
            }

            if (BuildableTabs.IsSelected(BuildingsTabText))  
            {
                var buildingsCanBuild = P.GetBuildingsCanBuild();
                ResetBuildableList |= BuildableList.NumEntries != buildingsCanBuild.Count;

                string filter = FilterBuildableItems.Text.ToLower();
                if (ResetBuildableList || FilterItemsText != filter) 
                {
                    FilterItemsText = filter;
                    Building[] buildings = P.GetBuildingsCanBuild().Sorted(b => b.Name);
                    if (filter.NotEmpty())
                        buildings = buildings.Filter(b => b.Name.ToLower().Contains(filter));

                    BuildableList.SetItems(buildings.Select(b => new BuildableListItem(this, b)));
                }
            }
            else if (BuildableTabs.IsSelected(ShipsTabText))
            {
                // NOTE: Ships list is hierarchical, so checking if buildable ships list
                //       changed is also more complicated
                TryPopulateBuildableShips();
            }
            else if (BuildableTabs.IsSelected(TroopsTabText))
            {
                TryPopulateBuildableTroops();
            }

            if (!ConstructionQueue.IsDragging)
            {
                // Snapshot once under lock: the sim thread mutates the live queue while we read it.
                QueueItem[] queue = P.ConstructionQueueSnapshot;
                if (!ConstructionQueue.AllEntries.Select(item => item.Item).EqualElements(queue))
                {
                    var newItems = queue.Select(qi => new ConstructionQueueScrollListItem(qi, LowRes));
                    ConstructionQueue.SetItems(newItems);
                }
            }
            ResetBuildableList = false;
        }

        class ShipCategory
        {
            public string Name;
            public readonly Array<IShipDesign> Ships = new();
            public int Size;
            public override string ToString() => $"Category {Name} Size={Size} Count={Ships.Count}";
        }

        ShipCategory[] BuildableShipHierarchy = Empty<ShipCategory>.Array;

        bool BuildableShipsChanged(ShipCategory[] newHierarchy)
        {
            return !BuildableShipHierarchy.EqualElements(newHierarchy, (catA, catB) =>
            {
                return catA.Name == catB.Name
                    && catA.Ships.EqualElements(catB.Ships, (shipA, shipB) => shipA.Name == shipB.Name);
            });
        }

        void TryPopulateBuildableShips()
        {
            IShipDesign[] buildableShips = Empty<IShipDesign>.Array;

            // enable all ships in the sandbox
            if (Universe.Debug && Universe.Screen is DeveloperUniverse)
            {
                buildableShips = ResourceManager.Ships.Designs.ToArr();
            }
            else if (P.Owner != null)
            {
                buildableShips = P.Owner.ShipsWeCanBuildSnapshot
                    .Filter(ship => (ship.IsBuildableByPlayer(Universe.Player) && Universe.Screen.Player.WeCanBuildThis(ship) || Universe.Debug)
                                    && !ship.IsResearchStation
                                    && !ship.IsMiningStation
                                    && !ship.IsConstructor
                                    && !ship.IsSubspaceProjector
                                    && !ship.IsDysonSwarmController);
            }

            var strengths = new Map<IShipDesign, float>(buildableShips.Length);
            foreach (IShipDesign ship in buildableShips)
                strengths[ship] = ship.GetStrength(P.Owner);

            string filter = FilterBuildableItems.Text.ToLower();
            if (filter.IsEmpty() && FilterItemsText.NotEmpty())
            {
                FilterItemsText = "";
                ResetBuildableList = true; // filter is empty so revert back to Ship Categories
            }

            if (filter.NotEmpty() && (ResetBuildableList || FilterItemsText != filter))
            {
                FilterItemsText = filter;
                var shipList = buildableShips.Filter(s => s.Name.ToLower().Contains(filter));
                shipList = shipList.SortedDescending(s => strengths[s]);
                BuildableList.SetItems(shipList.Select(s => new BuildableListItem(this, s)));
                return;
            }

            var categoryMap = new Map<string, ShipCategory>();

            foreach (IShipDesign ship in buildableShips)
            {
                string name = Localizer.GetRole(ship, P.Owner);
                if (!categoryMap.TryGetValue(name, out ShipCategory c))
                {
                    c = new(){ Name = name, Size = ship.SurfaceArea };
                    categoryMap.Add(name, c);
                }
                c.Ships.Add(ship);
            }

            // first sort the categories by name:
            ShipCategory[] categories = categoryMap.Values.Sorted(c => c.Name);
            foreach (ShipCategory category in categories)
            {
                category.Ships.Sort((a, b) => // rank better ships as first:
                {
                    int byStrength = strengths[b].CompareTo(strengths[a]);
                    return byStrength != 0 ? byStrength : string.CompareOrdinal(b.Name, a.Name);
                });
            }

            if (ResetBuildableList || BuildableShipsChanged(categories))
            {
                BuildableShipHierarchy = categories;
                BuildableList.Reset();

                // and then sort each ship category individually by Strength
                foreach (ShipCategory category in categories)
                {
                    // and add to Build list
                    BuildableListItem catHeader = BuildableList.AddItem(new(this, category.Name));
                    foreach (IShipDesign ship in category.Ships)
                        catHeader.AddSubItem(new BuildableListItem(this, ship, !ship.IsShipyard));
                }
            }
        }

        sealed class TroopBodyDesigns
        {
            public string Body;
            public Troop Template;
            public Array<TroopDesign> Designs;
        }

        TroopBodyDesigns[] BuildableTroopHierarchy = Empty<TroopBodyDesigns>.Array;
        Array<string> ExpandedTroopBodies;

        bool BuildableTroopsChanged(TroopBodyDesigns[] newHierarchy)
        {
            return !BuildableTroopHierarchy.EqualElements(newHierarchy, (a, b) =>
                a.Body == b.Body && a.Designs.EqualElements(b.Designs, (x, y) => x == y));
        }

        static int CompareTroopBodies(TroopBodyDesigns a, TroopBodyDesigns b)
        {
            if (a.Template.IsVehicle != b.Template.IsVehicle)
                return a.Template.IsVehicle ? 1 : -1;
            return string.CompareOrdinal(a.Body, b.Body);
        }

        void RememberExpandedTroopBodies()
        {
            Array<string> expanded = null;
            var entries = BuildableList.AllEntries;
            for (int i = 0; i < entries.Count; ++i)
            {
                BuildableListItem header = entries[i];
                if (header.TroopBody == null)
                    continue;
                expanded ??= new();
                if (header.Expanded)
                    expanded.Add(header.TroopBody);
            }
            if (expanded != null)
                ExpandedTroopBodies = expanded;
        }

        void TryPopulateBuildableTroops()
        {
            Empire owner = P.Owner;
            bool withObsolete = Universe.P.ShowObsoleteTroopDesigns;
            string[] bodies = owner.GetTroopsWeCanBuild();
            var hierarchy = new Array<TroopBodyDesigns>();
            for (int i = 0; i < bodies.Length; ++i)
            {
                if (!ResourceManager.GetTroopTemplate(bodies[i], out Troop template))
                    continue;
                Array<TroopDesign> designs = owner.BuildListTroopDesigns(bodies[i], withObsolete);
                if (designs.NotEmpty)
                    hierarchy.Add(new() { Body = bodies[i], Template = template, Designs = designs });
            }
            hierarchy.Sort(CompareTroopBodies);
            TroopBodyDesigns[] newHierarchy = hierarchy.ToArray();

            if (!ResetBuildableList)
                RememberExpandedTroopBodies();
            if (!ResetBuildableList && !BuildableTroopsChanged(newHierarchy))
                return;

            BuildableTroopHierarchy = newHierarchy;
            BuildableList.Reset();
            bool firstTime = ExpandedTroopBodies == null;
            foreach (TroopBodyDesigns body in newHierarchy)
            {
                BuildableListItem bodyHeader = BuildableList.AddItem(new(this, body.Template.DisplayNameEmpire(owner), body.Body));
                foreach (TroopDesign design in body.Designs)
                    if (ResourceManager.TryCreateTroop(design, owner, out Troop sample))
                        bodyHeader.AddSubItem(new BuildableListItem(this, design, sample));
                if (firstTime || ExpandedTroopBodies.Contains(body.Body))
                    bodyHeader.Expand(true);
            }
            RememberExpandedTroopBodies();
        }

        void OnBuildableItemDoubleClicked(BuildableListItem item)
        {
            if (P.Owner != Player && !P.Universe.Debug)
                return;

            item.BuildIt(1);
        }

        void OnBuildableHoverChange(BuildableListItem item)
        {
            if (item == null) // lost hover
            {
                ShipInfoOverlay.Hide();
                TroopInfoOverlay.Hide();
            }
            else
            {
                ShipInfoOverlay.ShowToLeftOf(new Vector2(BuildableList.X, item.Y), item.Ship);
                TroopInfoOverlay.ShowToLeftOf(new Vector2(BuildableList.X, item.Y), item.TroopDesign);
            }
        }

        void OnBuildableListDrag(BuildableListItem item, DragEvent evt, bool outside)
        {
            if (evt != DragEvent.End)
                return;

            if (outside && item != null) // TODO: somehow `item` can be null, not sure how it happens
            {
                Building b = item.Building;
                if (b != null)
                {
                    PlanetGridSquare tile = ShowsGrid ? P.FindTileUnderMouse(Input.CursorPosition) : null;
                    if (tile != null && Build(b, tile))
                        return;
                }
            }

            GameAudio.NegativeClick();
        }

        void OnConstructionItemReorder(ConstructionQueueScrollListItem item, int relativeChange)
        {
            int row = ConstructionQueue.AllEntries.IndexOf(item);
            if (row >= 0)
                P.Construction.Reorder(item.Item, row);
        }

        void OnConstructionItemHovered(ConstructionQueueScrollListItem item)
        {
            if (item == null) // lost hover
            {
                ShipInfoOverlay.Hide();
                TroopInfoOverlay.Hide();
            }
            else
            {
                ShipInfoOverlay.ShowToLeftOf(item.Pos, item.Item.isShip ? item.Item.ShipData : null);
                TroopInfoOverlay.ShowToLeftOf(item.Pos, item.Item.isTroop ? QueuedTroopDesign(item.Item) : null);
            }
        }

        // the design a queued squad trains in: its named design, or its body's best loadout (4061)
        TroopDesign QueuedTroopDesign(QueueItem item)
            => item.TroopDesignName != null && ResourceManager.GetTroopDesign(item.TroopDesignName, out TroopDesign design)
                ? design : P.Owner?.AutomaticTroopDesign(item.TroopType);

        public bool Build(Building b, PlanetGridSquare where = null)
        {
            if (P.Construction.Enqueue(b, where, true))
            {
                GameAudio.AcceptClick();
                ClearItemsFilter();
                return true;
            }
            GameAudio.NegativeClick();
            return false;
        }

        public void Build(IShipDesign ship, int repeat = 1)
        {
            // Orbitals are added via marshalled goals that don't apply until the sim thread runs,
            // so the limit check can't see what we queued earlier in this same loop. Track it locally.
            int orbitalsQueued = 0;
            for (int i = 0; i < repeat; i++)
            {
                if (P.IsOutOfOrbitalsLimit(ship, orbitalsQueued))
                {
                    GameAudio.NegativeClick();
                    return;
                }

                if (ship.IsPlatformOrStation || ship.IsShipyard)
                {
                    P.AddOrbital(ship);
                    orbitalsQueued++;
                }
                else
                {
                    P.Construction.Enqueue(ship, ship.IsFreighter ? QueueItemType.Freighter : QueueItemType.CombatShip);
                }
            }

            GameAudio.AcceptClick();
        }

        public void Build(TroopDesign design, int repeat = 1)
        {
            if (!P.Owner.CanBuildTroopDesign(design))
            {
                GameAudio.NegativeClick();
                return;
            }
            for (int i = 0; i < repeat; i++)
            {
                P.Construction.Enqueue(design, design.IsAutomatic ? null : design.Name, QueueItemType.Troop);
            }

            GameAudio.AcceptClick();
        }

        void ClearItemsFilter()
        {
            if (FilterItemsText.IsEmpty())
                return;

            FilterItemsText    = "";
            ResetBuildableList = true;
            FilterBuildableItems.Clear();
        }

        void OnClearFilterClick(UIButton b)
        {
            ClearItemsFilter();
        }
    }
}
