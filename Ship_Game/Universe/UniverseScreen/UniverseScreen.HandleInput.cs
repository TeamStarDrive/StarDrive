using Ship_Game.AI;
using Ship_Game.Debug;
using Ship_Game.Ships;
using System;
using System.Collections.Generic;
using System.Linq;
using SDGraphics;
using SDUtils;
using Ship_Game.Audio;
using Ship_Game.Fleets;
using Ship_Game.GameScreens;
using Ship_Game.GameScreens.FleetDesign;
using Ship_Game.Spatial;
using Keys = SDGraphics.Input.Keys;
using Vector2 = SDGraphics.Vector2;
using Rectangle = SDGraphics.Rectangle;

namespace Ship_Game
{
    public partial class UniverseScreen
    {

        public ClickableSpaceBuildGoal[] ClickableBuildGoals = Empty<ClickableSpaceBuildGoal>.Array;
        readonly Array<ClickableFleet> ClickableFleetsList = new();

        RectF SelectionBox = new(-1, -1, 0, 0);

        bool HandleGUIClicks(InputState input)
        {
            bool captured = DeepSpaceBuildWindow.HandleInput(input);

            if (MinimapDisplayRect.HitTest(input.CursorPosition) && !SelectingWithBox)
            {
                HandleCameraZoomScrolling(input);
                if (input.LeftMouseDown)
                {
                    Vector2 pos = input.CursorPosition - new Vector2(MinimapDisplayRect.X, MinimapDisplayRect.Y);
                    float num = MinimapDisplayRect.Width / (UState.Size * 2);
                    CamDestination.X = -UState.Size + (pos.X / num); //Fixed clicking on the mini-map on location with negative coordinates -Gretman
                    CamDestination.Y = -UState.Size + (pos.Y / num);
                    snappingToShip = false;
                    ViewingShip = false;
                }
                captured = true;
            }

            // @note Make sure HandleInputs are called here
            if (!LookingAtPlanet)
            {
                captured |= SelectedShip != null && ShipInfoUIElement.HandleInput(input);
                captured |= SelectedPlanet != null && pInfoUI.HandleInput(input);
                captured |= SelectedShipList != null && shipListInfoUI.HandleInput(input);
                captured |= SelectedDerelict != null && DerelictInfoUI.HandleInput(input);
            }

            if (SelectedSystem == null)
            {
                SystemInfoOverlay.SelectionTimer = 0.0f;
            }
            else
            {
                captured |= !LookingAtPlanet && SystemInfoOverlay.HandleInput(input);
            }

            if (NotificationManager.HandleInput(input))
                return true;

            // @todo Why are these needed??
            captured |= ShipsInCombat.Rect.HitTest(input.CursorPosition);
            captured |= PlanetsInCombat.Rect.HitTest(input.CursorPosition);

            return captured;
        }

        bool HandleInputNotLookingAtPlanet(InputState input)
        {
            if (input.DeepSpaceBuildWindow && !(Debug && input.IsCtrlKeyDown)) InputOpenDeepSpaceBuildWindow(); // Ctrl + 'B' in debug blows a part off
            if (input.FTLOverlay)                 ToggleUIComponent("sd_ui_accept_alt3", ref ShowingFTLOverlay);
            if (input.RangeOverlay)               ToggleUIComponent("sd_ui_accept_alt3", ref ShowingRangeOverlay);
            if (input.BlueprintsSceen)            ScreenManager.AddScreen(new BlueprintsScreen(this, Player));
            if (input.EmpirePatrolsScreen)        ScreenManager.AddScreen(new EmpirePatrolsScreen(this, Player));
            if (input.AutomationWindow && !Debug) aw.ToggleVisibility();
            if (input.ExoticBonusesWindow) ExoticBonusesWindow.ToggleVisibility();
            if (input.FreighterUtilWindow) FreighterUtilizationWindow.ToggleVisibility();
            if (input.PlanetListScreen)  ScreenManager.AddScreen(new PlanetListScreen(this, EmpireUI, "sd_ui_accept_alt3"));
            if (input.ExoticListScreen)  ScreenManager.AddScreen(new ExoticSystemsListScreen(this, EmpireUI, "sd_ui_accept_alt3"));
            if (input.ShipListScreen)    ScreenManager.AddScreen(new ShipListScreen(this, EmpireUI, "sd_ui_accept_alt3"));
            if (input.FleetDesignScreen) ScreenManager.AddScreen(new FleetDesignScreen(this, EmpireUI, "sd_ui_accept_alt3"));
            if (input.ZoomToShip) InputZoomToShip();
            if (input.ZoomOut)    InputZoomOut();
            if (input.Escaped)    DefaultZoomPoints();
            if (input.Tab && !input.LeftCtrlShift) ShowShipNames = !ShowShipNames;

            HandleCameraZoomScrolling(input);
            HandleShipSelectionAndOrders();

            if (input.LeftMouseDoubleClick && HandleDoubleClickShipsAndSolarObjects(input))
                return true;

            if (!LookingAtPlanet)
            {
                if (HandleSelectionBox(input))
                    return true;

                if (HandlePieMenu(input))
                    return true;

                if (input.LeftMouseClick && LeftClickOnClickableItem(input))
                    return true;
            }

            if (Debug)
                HandleDebugEvents(input);

            return false;
        }

        void HandleDebugEvents(InputState input)
        {
            Empire player = Player;

            if (input.EmpireToggle) 
                player  = input.RemnantToggle ? UState.Remnants : UState.Corsairs;

            if (input.SpawnShip)
                Ship.CreateShipAtPoint(UState, "Bondage-Class Mk IIIa Cruiser", player, CursorWorldPosition2D);

            if (input.SpawnFleet2) HelperFunctions.DebugCreateFleetAt(UState, "Fleet 2", player, CursorWorldPosition2D);
            if (input.SpawnFleet1) HelperFunctions.DebugCreateFleetAt(UState, "Fleet 1", player, CursorWorldPosition2D);

            if (SelectedShip != null)
            {
                if (input.DebugKillShip && input.IsCtrlKeyDown) // Ctrl + 'X' or 'Delete': dies as a drifting derelict; with Shift, a salvageable one
                {
                    Ship ship = SelectedShip;
                    bool salvageable = input.IsShiftKeyDown;
                    RunOnSimThread(() => ship.DebugDieAsDerelict(salvageable));
                }
                else if (input.DebugKillShip) // 'X' or 'Delete'
                {
                    // Apply damage as a percent of module health to all modules.
                    var damage = input.IsShiftKeyDown ? 0.9f : 1f;
                    SelectedShip.DebugDamage(damage);
                }

                if (input.BlowExplodingModule) // "N" key
                {
                    if (input.IsShiftKeyDown)
                        SelectedShip.DebugBlowSmallestExplodingModule();
                    else
                        SelectedShip.DebugBlowBiggestExplodingModule();
                }

                if (input.DebugBlowOffPart) // Ctrl + 'B': a random hull part still on comes off, its modules all dead
                {
                    Ship ship = SelectedShip;
                    RunOnSimThread(() => ship.DebugBlowOffRandomPart());
                }
            }
            else if (SelectedPlanet != null && input.DebugKillShip)
            {
                Planet planet = SelectedPlanet;
                foreach (string troopType in ResourceManager.TroopTypes)
                    if (ResourceManager.TryCreateTroop(troopType, UState.Remnants, out Troop t))
                        RunOnSimThread(() => t.TryLandTroop(planet));
            }

            if (input.SpawnRemnant)
                UState.Remnants.Remnants.DebugSpawnRemnant(input, CursorWorldPosition2D);

            if (input.ToggleSpatialManagerType)
                UState.Spatial.ToggleSpatialType();

            if (input.IsShiftKeyDown && input.KeyPressed(Keys.B))
                StressTestShipLoading();
        }

        void HandleInputLookingAtPlanet(InputState input)
        {
            if (input.Tab)
                ShowShipNames = !ShowShipNames;

            var colonyScreen = workersPanel as ColonyScreen;
            bool dismiss = (input.Escaped || input.RightMouseClick) && colonyScreen?.ClickedTroop == false;
            if (dismiss || !workersPanel.IsActive)
            {
                AdjustCamTimer = 1f;
                if (StayOnViewedPlanet) // a view moved on to another colony, or opened from the colonies list, closes on it even when a ship was followed
                {
                    Planet viewed = workersPanel.P;
                    CamDestination = new(viewed.Position.X, viewed.Position.Y + 400f, HeightBeforePlanetView);
                    SetSelectedPlanet(viewed);
                }
                else if (returnToShip)
                {
                    ViewingShip = true;
                    returnToShip = false;
                    snappingToShip = true;
                    CamDestination.Z = transitionStartPosition.Z;
                }
                else
                {
                    CamDestination = transitionStartPosition;
                    SetSelectedPlanet(workersPanel.P);
                }
                transitionElapsedTime = 0f;
                StayOnViewedPlanet = false;
                LookingAtPlanet = false;
            }
        }

        void OnFleetButtonClicked(FleetButton b)
        {
            Fleet f = Player?.GetFleetOrNull(b.FleetKey);
            if (f != null)
            {
                SetSelectedFleet(f);

                if (Input.LeftMouseDoubleClick)
                {
                    SnapViewFleet(f);
                }
            }
        }
        
        void OnFleetHotKeyPressed(FleetButton b)
        {
            // this can be null if a new fleet is being created
            Fleet selectedFleet = Player.GetFleetOrNull(b.FleetKey);

            if (Input.ReplaceFleet)
            {
                CreateNewFleet(selectedFleet, b.FleetKey);
            }
            else if (Input.AddToFleet)
            {
                AddShipsToExistingFleet(selectedFleet, b.FleetKey);
            }
            else
            {
                ShowSelectedFleetInfo(selectedFleet, b.FleetKey);
            }
        }

        public void ToggleDebugWindow() // toggle Debug Window overlay
        {
            if (DebugWin == null)
                DebugWin = Add(new DebugInfoScreen(this));
            else
                HideDebugWindow();
        }

        public void HideDebugWindow()
        {
            DebugWin?.RemoveFromParent();
            DebugWin = null;
        }

        public override bool HandleInput(InputState input)
        {
            Input = input;

            if (input.PauseGame && !GlobalStats.TakingInput)
                UState.Paused = !UState.Paused;

            if (input.DebugMode)
            {
                UState.SetDebugMode(!UState.Debug);

                foreach (SolarSystem solarSystem in UState.Systems)
                {
                    solarSystem.SetExploredBy(Player);
                    foreach (Planet planet in solarSystem.PlanetList)
                        planet.SetExploredBy(Player);

                    solarSystem.UpdateFullyExploredBy(Player);
                }

                if (!UState.P.UseLegacyEspionage)
                {
                    if (UState.Debug)
                    {
                        foreach (Empire empire in UState.ActiveEmpires)
                            empire.SetCanBeScannedByPlayer(true);
                    }
                }
            }

            if (Debug)
            {
                if (input.ShowDebugWindow)
                {
                    ToggleDebugWindow();
                }

                if (input.GetMemory)
                {
                    GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
                }
            }

            // ensure universe has the correct light rig
            ResetLighting(forceReset: false);

            HandleEdgeDetection(input);
            UpdateVisibleShields();

            if (HandleDragAORect(input))
                return true;

            if (HandleTradeRoutesDefinition(input))
                return true;

            // Handle new UIElementV2 items
            if (base.HandleInput(input))
                return true;

            UpdateSelectedShips();
            UpdateSelectedDerelict();
            if (HandlePrevSelectedShipChange(input))
                return true;

            // fbedard: Set camera chase on ship
            if (input.MiddleMouseClick)
            {
                if (ViewingShip)
                    ToggleViewingShip(); // exit easily
                else if (input.IsCtrlKeyDown) // only enter if ctrl key is down
                    ToggleViewingShip();
            }

            if (input.CinematicMode)
                ToggleCinematicMode();

            ShowTacticalCloseup = input.TacticalIcons;

            if (input.QuickSave && !IsSaving)
            {
                SaveDuringNextUpdate($"Quicksave, {Player.data.Traits.Name}, {UState.StarDate.String()}");
            }

            if (input.UseRealLights)
            {
                UseRealLights = !UseRealLights; // toggle real lights
                ResetLighting(forceReset: true);
            }
            if (input.ShowExceptionTracker)
            {
                UState.Paused = true;
                Log.OpenURL(GlobalStats.VanillaDefaults.URL);
            }

            HandleGameSpeedChange(input);

            if (!LookingAtPlanet)
            {
                if (HandleGUIClicks(input))
                    return true;
            }
            else
            {
                ClearSelectedItems();
            }

            if (input.ScrapShip && (SelectedItem != null && SelectedItem.AssociatedGoal.Owner == Player))
                OnScrapSelectedItem();

            ShipsInCombat.Visible = !LookingAtPlanet;
            PlanetsInCombat.Visible = !LookingAtPlanet;

            if (LookingAtPlanet && workersPanel.HandleInput(input))
                return true;

            if (IsActive && EmpireUI.HandleInput(input))
                return true;

            if (!LookingAtPlanet)
            {
                if (HandleInputNotLookingAtPlanet(input))
                    return true;
            }
            else
            {
                HandleInputLookingAtPlanet(input);
            }

            return false;
        }

        protected override GameCursor GetCurrentCursor()
        {
            if (IsCinematicModeEnabled)
                return GameCursors.Cinematic;

            if (SelectedFleet != null || SelectedShip != null || SelectedShipList.NotEmpty)
            {
                MoveOrder mo = ShipCommands.GetMoveOrderType();
                if (mo.IsSet(MoveOrder.AddWayPoint))
                {
                    if (mo.IsSet(MoveOrder.FullSpeed)) return GameCursors.FullSpeedNav;
                    if (mo.IsSet(MoveOrder.Aggressive)) return GameCursors.AggressiveNav;
                    if (mo.IsSet(MoveOrder.StandGround)) return GameCursors.StandGroundNav;
                    return GameCursors.RegularNav;
                }
                else
                {
                    if (mo.IsSet(MoveOrder.FullSpeed)) return GameCursors.FullSpeed;
                    if (mo.IsSet(MoveOrder.Aggressive)) return GameCursors.Aggressive;
                    if (mo.IsSet(MoveOrder.StandGround)) return GameCursors.StandGround;
                    return GameCursors.Regular;
                }
            }
            return GameCursors.Regular;
        }

        internal void CreateNewFleet(Fleet selectedFleet, int index)
        {
            // clear the fleet if no ships selected and pressing Ctrl + NumKey[1-9]
            if (SelectedShipList.IsEmpty)
            {
                selectedFleet?.Reset(fleeIfOutmatched: false);
                return;
            }

            // a selection with none of our ships that can join a fleet leaves the old fleet as it is
            if (!SelectedShipList.Any(CanJoinOurFleet))
            {
                GameAudio.NegativeClick();
                return;
            }

            // else: we have selected some ships, delete old fleet
            selectedFleet?.Reset(fleeIfOutmatched: false, clearOrders: false);

            // create new fleet
            if (CreateNewFleet(index, SelectedShipList) is { } fleet)
                SetSelectedFleet(fleet);
        }

        internal void AddShipsToExistingFleet(Fleet selectedFleet, int index)
        {
            if (SelectedShipList.IsEmpty)
            {
                GameAudio.NegativeClick();
                return;
            }

            Fleet fleet;
            if (selectedFleet?.Ships.Count > 0)
            {
                // create a list of ships that are not part of the target fleet.
                var newShips = SelectedShipList.Filter(s => s.Fleet != selectedFleet && CanJoinOurFleet(s));
                if (newShips.Length == 0) // nothing to add
                {
                    GameAudio.NegativeClick();
                    return;
                }

                fleet = AddShipsToFleet(selectedFleet, newShips);
            }
            else
            {
                fleet = CreateNewFleet(index, SelectedShipList);
                if (fleet == null)
                {
                    GameAudio.NegativeClick();
                    return;
                }
            }

            SetSelectedFleet(fleet);

            if (fleet.Name.IsEmpty() || Fleet.IsDefaultFleetName(fleet.Name))
                fleet.Name = Fleet.GetDefaultFleetName(index);

            fleet.Update(FixedSimTime.Zero /*paused during init*/);
        }

        // Fleet hotkey double-tap detection: a single press of the fleet key just
        // selects (no camera jump); a second press of the SAME key within the
        // window snaps the camera to the fleet.
        int LastFleetKeyPressed = -1;
        int LastFleetKeyPressTickMs;
        const int FleetKeyDoubleTapWindowMs = 500;

        void ShowSelectedFleetInfo(Fleet selectedFleet, int fleetKey)
        {
            // nothing selected
            if (selectedFleet == null || selectedFleet.Ships.IsEmpty)
                return;

            int nowMs = Environment.TickCount;
            bool isDoubleTap = LastFleetKeyPressed == fleetKey
                            && (nowMs - LastFleetKeyPressTickMs) < FleetKeyDoubleTapWindowMs
                            && SelectedFleet == selectedFleet;

            SetSelectedFleet(selectedFleet);
            GameAudio.FleetClicked();

            if (isDoubleTap && SelectedFleet != null)
            {
                SnapViewFleet(SelectedFleet);
                LastFleetKeyPressed = -1; // require a fresh pair for the next zoom
            }
            else
            {
                LastFleetKeyPressed = fleetKey;
                LastFleetKeyPressTickMs = nowMs;
            }
        }

        void UpdateVisibleShields()
        {
            Array<Shield> shields = new();

            Ship[] ships = UState.Objects.VisibleShips;
            for (int i = 0; i < ships.Length; i++)
            {
                Ship ship = ships[i];
                if (ship.Active && ship.ShieldMax > 0f && ship.IsVisibleToPlayerInMap && !ship.IsLaunching && !ship.IsLanding)
                {
                    ShipModule[] modules = ship.Modules;
                    int numShields = modules.Length == 0 ? 0 : ship.Grid.NumShields;
                    for (int s = 0; s < numShields; ++s)
                    {
                        ShipModule shield = ship.Grid.GetShield(modules, s);
                        if (shield.ShieldsAreActive)
                            shields.Add(shield.Shield);
                    }
                }
            }

            // TODO: this needs to be rewritten
            Shields.SetVisibleShields(shields.ToArr());

            if (viewState <= UnivScreenState.SectorView)
            {
                Array<Shield> visibleShields = new();

                Planet[] planets = UState.GetVisiblePlanets();
                foreach (Planet planet in planets)
                {
                    if (planet.Shield != null && planet.IsExploredBy(Player))
                        visibleShields.Add(planet.Shield);
                }

                Shields.SetVisiblePlanetShields(visibleShields.ToArr());
            }
        }

        bool CanClickOnShip(SpatialObjectBase go)
        {
            return go is Ship { InPlayerSensorRange: true, IsLanding: false } ship
                // feature: if we're zoomed OUT a lot, ignore subspace projector clicks
                && (!ship.IsSubspaceProjector || CamPos.Z <= 1_200_000.0);
        }

        public Ship[] GetVisibleShipsInScreenRect(in RectF screenRect, int maxResults = 1024)
        {
            AABoundingBox2D worldRect = UnprojectToWorldRect(new(screenRect));
            SearchOptions opt = new(worldRect, GameObjectType.Ship)
            {
                MaxResults = maxResults,
                SortByDistance = true, // only care about closest results
                FilterFunction = CanClickOnShip
            };
            return UState.Spatial.FindNearby(ref opt).FastCast<SpatialObjectBase, Ship>();
        }

        public Ship[] GetVisibleEnemyShipsInScreen()
        {
            Ship[] Ships = GetVisibleShipsInScreenRect(new RectF(0,0, new Vector2(ScreenArea.X, ScreenArea.Y)));
            return Ships.Filter(s => !s.IsInWarp && Player.IsEmpireAttackable(s.Loyalty, s));
        }

        Ship FindClickedShip(InputState input)
        {
            // Workaround for #254 (Matrix.Invert precision loss at CamPos.Z in the millions).
            // The old spatial-search approach built the world click rect by unprojecting the
            // cursor pixel ± a screen-pixel radius. On epic maps Unproject diverges from Project
            // by ~17 pixels / ~500 world units (float matrix invert amplifies error after
            // perspective division), so the rect was offset from the ship's actual position and
            // the spatial search returned 0 even when the cursor was visually on the icon.
            // We instead project each candidate ship forward to screen and compare in pixel
            // space — Project alone is fine, only the invert step loses precision.
            //
            // Per-ship click radius: take whichever is larger — the ship's actual on-screen
            // radius (close zoom: many pixels) or the icon-mode floor (far zoom: ~12 px).
            // Without this the click box is fixed at 12 px and you can only select close-up
            // ships by clicking near their geometric center.
            //
            // No prefilter: iterating 5000 ships with a Vector2 distance check is sub-
            // millisecond and avoids the same Unproject-precision trap on cursor→world.
            // Also no InFrustum gate: a Project per candidate already validates on-screen
            // position, and InFrustum can be momentarily stale in the camera-move window
            // before UpdateVisibleObjects re-runs.
            Vector2 cursor = input.CursorPosition;
            Ship best = null;
            float bestDistPx = float.MaxValue;

            Ship[] ships = UState.Ships;
            for (int i = 0; i < ships.Length; i++)
            {
                Ship ship = ships[i];
                if (!ship.Active || ship.IsLanding || !ship.InPlayerSensorRange)
                    continue;
                if (ship.IsSubspaceProjector && CamPos.Z > 1_200_000.0)
                    continue;

                ProjectToScreenCoords(ship.Position, ship.Radius,
                                      out Vector2d shipScreen, out double shipScreenRadius);
                float threshold = ClickRadiusPx(shipScreenRadius);
                float distPx = cursor.Distance(shipScreen.ToVec2f());
                if (distPx <= threshold && distPx < bestDistPx)
                {
                    best = ship;
                    bestDistPx = distPx;
                }
            }
            return best;
        }

        // the larger of its on-screen radius and its icon's
        static float ClickRadiusPx(double screenRadius)
        {
            const float MarginPx = 4f;
            float iconClickRadiusPx = (16f + GlobalStats.IconSize) * 0.5f + MarginPx;
            return Math.Max(iconClickRadiusPx, (float)screenRadius + MarginPx);
        }

        // like a ship's, from the salvageable derelicts the player knows of
        internal Derelict FindClickedDerelict(Vector2 cursor)
        {
            Derelict best = null;
            float bestDistPx = float.MaxValue;

            Derelict[] derelicts = UState.Derelicts.Current;
            for (int i = 0; i < derelicts.Length; i++)
            {
                Derelict d = derelicts[i];
                if (!d.SelectableByPlayer)
                    continue;

                ProjectToScreenCoords(d.Position, d.Radius, out Vector2d screenPos, out double screenRadius, zAxis: d.Z);
                float distPx = cursor.Distance(screenPos.ToVec2f());
                if (distPx <= ClickRadiusPx(screenRadius) && distPx < bestDistPx)
                {
                    best = d;
                    bestDistPx = distPx;
                }
            }
            return best;
        }

        Planet FindPlanetUnderCursor()
        {
            // Mitigates #254 on the planet click path: a wider screen-pixel radius gives more
            // forgiveness against the same Unproject precision drift that affected ships.
            // Was: UnprojectToWorldSize(16) - 500, which subtracted a magic number that did
            // nothing useful at large world coords (where the value is huge) and over-trimmed
            // at small ones (forcing the LowerBound floor). Removed the subtraction and
            // widened the source pixel size for click forgiveness on large maps.
            float searchRadius = UnprojectToWorldSize(sizeOnScreen: 24).LowerBound(100);

            Vector3d worldPos = UnprojectToWorldPosition3D(Input.CursorPosition, ZPlane: 2500);
            Planet p = UState.FindPlanetAt(worldPos.ToVec2f(), searchRadius: searchRadius);
            return p != null && p.System.IsExploredBy(Player) ? p : null;
        }

        // should be called for >= SectorView
        SolarSystem FindSolarSystemUnderCursor()
        {
            // convert cam Z pos at high zoom to a relative [0.0, 1.0] linear range
            float minZ = 1_500_000f;
            float maxZ = 2_500_000f;
            float relZ = MathExt.LerpInverse((float)CamPos.Z, minZ, maxZ).Clamped(0, 1);

            // convert the relative Z to a solar hit radius
            float hitRadius = 5_000f.LerpTo(50_000f, relZ);

            // Mitigates #254 on the sun click path. Large maps allow MaxCamHeight up to
            // CAM_MAX (15M), well past maxZ. Without continued scaling the sun icon visually
            // grows but the hit radius stops at 50_000, so clicks on the icon's edge miss.
            // Scale linearly with CamPos.Z above maxZ to keep the hit zone in step with the
            // icon size and absorb the Unproject precision drift at extreme zoom.
            if (CamPos.Z > maxZ)
                hitRadius *= (float)(CamPos.Z / maxZ);

            return UState.FindSolarSystemAt(CursorWorldPosition2D, hitRadius: hitRadius);
        }

        Fleet CheckFleetClicked()
        {
            foreach(ClickableFleet clickableFleet in ClickableFleetsList)
                if (Input.CursorPosition.InRadius(clickableFleet.ScreenPos, clickableFleet.ClickRadius))
                    return clickableFleet.fleet;
            return null;
        }

        ClickableSpaceBuildGoal GetSpaceBuildGoalUnderCursor()
        {
            var goals = ClickableBuildGoals;
            for (int i = 0; i < goals.Length; ++i)
            {
                ClickableSpaceBuildGoal goal = goals[i];
                if (Input.CursorPosition.InRadius(goal.ScreenPos, goal.Radius))
                    return goal;
            }
            return null;
        }

        bool HandlePieMenu(InputState input)
        {
            if (input.ShipPieMenu)
            {
                if (!pieMenu.Visible)
                {
                    if (SelectedPlanet != null)
                        LoadPieMenuNodesForPlanet(SelectedPlanet);
                    else if (SelectedShip is { IsHangarShip: false, IsConstructor: false } s)
                        LoadPieMenuShipNodes(s);
                }
                else
                {
                    pieMenu.Hide();
                }
                return true;
            }

            if (pieMenu.Visible)
            {
                pieMenu.HandleInput(input);
                return true; // always capture input from pie menu
            }
            return false;
        }

        bool UnselectableShip(Ship ship = null)
        {
            ship ??= SelectedShip;
            if (!ship.IsConstructor && !ship.IsSupplyShuttle)
                return false;

            GameAudio.NegativeClick();
            return true;
        }

        bool SelectShipClicks(InputState input)
        {
            Ship ship = FindClickedShip(input);
            if (ship == null)
                return false;

            if (SelectedShipList.Count > 0 && input.IsShiftKeyDown)
                ShiftClickShip(ship);
            else
                SetSelectedShip(ship);
            return true;
        }

        // a ship of the selection's side comes out of it or goes in, and one of the other side starts a new selection
        internal void ShiftClickShip(Ship ship)
        {
            if (!SameSide(SelectedShipList, ship))
            {
                SetSelectedShip(ship);
                return;
            }

            var ships = new Array<Ship>(SelectedShipList);
            if (!ships.RemoveRef(ship))
                ships.Add(ship);

            SelectedSomethingTimer = 3f;
            if (ships.IsEmpty)
                ClearSelectedItems(clearFlags: false);
            else
                SetSelectedShipList(ships, WholeFleetOf(ships), clearFlags: false);
        }

        // a selection holds either the player's own ships or none of them
        static bool SameSide(IReadOnlyList<Ship> selection, Ship ship)
        {
            return selection.Count == 0 || selection[0].Loyalty.isPlayer == ship.Loyalty.isPlayer;
        }

        // the player's fleet when the ships are all of it and nothing else
        internal static Fleet WholeFleetOf(IReadOnlyList<Ship> ships)
        {
            Fleet fleet = ships.Count > 0 ? ships[0].Fleet : null;
            if (fleet == null || fleet.Owner?.isPlayer != true || fleet.Ships.Count != ships.Count)
                return null;

            for (int i = 1; i < ships.Count; ++i)
                if (ships[i].Fleet != fleet)
                    return null;
            return fleet;
        }

        bool SelectPlanetClicks(InputState input)
        {
            Planet planet = FindPlanetUnderCursor();
            if (planet != null)
            {
                if (input.LeftMouseDoubleClick)
                {
                    SnapViewColony(planet, planet.Owner != Player && !Debug);
                    SelectionBox = new();
                }
                else
                {
                    SetSelectedPlanet(planet);
                    GameAudio.PlanetClicked();
                }
                return true;
            }
            return false;
        }

        bool LeftClickOnClickableItem(InputState input)
        {
            Project.Started = false;

            if (viewState >= UnivScreenState.SectorView)
            {
                SolarSystem system = FindSolarSystemUnderCursor();
                if (system != null)
                {
                    SetSelectedSystem(system);
                    GameAudio.MouseOver();
                    return true;
                }

                // in SectorView, always prefer selecting planets
                if (SelectPlanetClicks(input))
                    return true;
            }

            Fleet fleet = CheckFleetClicked();
            if (fleet != null)
            {
                SetSelectedFleet(fleet);
                GameAudio.FleetClicked();
                return true;
            }

            if (SelectShipClicks(input))
            {
                GameAudio.ShipClicked();
                return true;
            }

            Derelict derelict = FindClickedDerelict(input.CursorPosition);
            if (derelict != null)
            {
                SetSelectedDerelict(derelict);
                GameAudio.ShipClicked();
                return true;
            }

            // in SystemView, prefer ship clicks over planet clicks
            if (viewState < UnivScreenState.SectorView)
            {
                if (SelectPlanetClicks(input))
                    return true;
            }

            ClickableSpaceBuildGoal goal = GetSpaceBuildGoalUnderCursor();
            if (goal != null)
            {
                SetSelectedItem(goal);
                GameAudio.BuildItemClicked();
                return true;
            }

            if (!input.IsShiftKeyDown && !input.IsAltKeyDown && !input.IsCtrlKeyDown)
                ClearSelectedItems(clearFlags: false);
            return false;
        }

        bool HandleSelectionBox(InputState input)
        {
            if (input.LeftMouseHeld(0.1f)) // we started dragging selection box
            {
                SelectionBox = input.LeftHold.GetSelectionBox();
                SelectingWithBox = true;
                return true;
            }

            if (!SelectingWithBox) // mouse released, but we weren't selecting
                return false;

            if (SelectingWithBox) // trigger! mouse released after selecting
                SelectingWithBox = false;

            var ships = GetAllShipsInArea(SelectionBox, input, out Fleet fleet);
            if (ships.NotEmpty)
            {
                SetSelectedFleet(fleet, ships);
            }

            SelectionBox = new(0, 0, -1, -1);
            return true;
        }

        static bool IsCombatShip(Ship ship)
        {
            return NonCombatShip(ship) == false;
        }

        static bool NonCombatShip(Ship ship)
        {
            return ship != null
                && (ship.ShipData.Role <= RoleName.freighter 
                    || ship.ShipData.ShipCategory == ShipCategory.Civilian 
                    || ship.DesignRole == RoleName.troop
                    || ship.Weapons.Count == 0 && !ship.Carrier.HasFighterBays
                    || ship.AI.State == AIState.Colonize);
        }

        Array<Ship> GetAllShipsInArea(in RectF screenArea, InputState input, out Fleet fleet)
        {
            Ship[] potentialShips = GetVisibleShipsInScreenRect(screenArea);
            return FilterBoxSelection(potentialShips, SelectedShipList, input.IsShiftKeyDown,
                                      input.IsCtrlKeyDown, input.IsAltKeyDown, out fleet);
        }

        internal static Array<Ship> FilterBoxSelection(Ship[] potentialShips, IReadOnlyList<Ship> currentSelection,
                                                       bool addToSelection, bool ctrlSelect, bool altSelect,
                                                       out Fleet fleet)
        {
            fleet = null;
            if (potentialShips.Length == 0)
                return new();

            bool hasCombatShips = potentialShips.Any(s => s.Loyalty.isPlayer && IsCombatShip(s));

            bool selectAll      = ctrlSelect || !hasCombatShips;
            bool nonPlayer      = altSelect || !potentialShips.Any(s => s.Loyalty.isPlayer);
            bool onlyPlayer     = !nonPlayer && potentialShips.Any(s => s.Loyalty.isPlayer);

            var picked = new Array<Ship>();
            foreach (Ship ship in potentialShips)
            {
                if       (onlyPlayer && ship.Loyalty.isPlayer) picked.AddUnique(ship);
                else if  (nonPlayer && !ship.Loyalty.isPlayer) picked.AddUnique(ship);
            }

            if (onlyPlayer && !selectAll) // Need to remove non combat ship.
            {
                picked.RemoveAll(NonCombatShip);
            }

            if (onlyPlayer && !ctrlSelect && !hasCombatShips)
            {
                // if we selected a bunch of civilian ships, but some of them are troop transports
                // then discard all ships that aren't troop transports
                bool hasTroopTransports = potentialShips.Any(s => s.Loyalty.isPlayer && s.IsSingleTroopShip);
                if (hasTroopTransports)
                    picked.RemoveAll(s => !s.IsSingleTroopShip);
            }

            // shift keeps a selection of the same side as it was and adds the box to it
            var ships = new Array<Ship>();
            if (addToSelection && picked.NotEmpty && SameSide(currentSelection, picked.First))
                ships.AddRange(currentSelection);
            foreach (Ship ship in picked)
                ships.AddUnique(ship);

            fleet = WholeFleetOf(ships);
            return ships;
        }

        public void UpdateClickableItems()
        {
            var buildGoals = new Array<ClickableSpaceBuildGoal>();
            EmpireAI playerAI = Player.AI;

            // ToArray() used for thread safety
            foreach (Goal goal in playerAI.Goals.ToArr())
            {
                if (goal.IsDeploymentGoal)
                {
                    ProjectToScreenCoords(goal.BuildPosition, 100f, out Vector2d buildPos, out double clickableRadius);
                    buildGoals.Add(new ClickableSpaceBuildGoal
                    {
                        ScreenPos = buildPos.ToVec2f(),
                        BuildPos = goal.BuildPosition,
                        Radius = (float)(clickableRadius + 10),
                        UID = goal.ToBuild.Name,
                        AssociatedGoal = goal
                    });
                }
            }
            ClickableBuildGoals = buildGoals.ToArray();
        }

        bool HandleTradeRoutesDefinition(InputState input)
        {
            if (!DefiningTradeRoutes)
                return false;

            DefiningTradeRoutes = !DefiningAO;
            HandleCameraZoomScrolling(input); // allow exclusive scrolling during Trade Route define
            if (!LookingAtPlanet && HandleGUIClicks(input))
                return true;

            if (input.LeftMouseClick || input.RightMouseClick)
                InputPlanetsForTradeRoutes(input); // add or remove a planet from the list

            if (SelectedShip == null || input.Escaped) // exit the trade routes mode
            {
                DefiningTradeRoutes = false;
                return true;
            }
            return true;
        }

        void InputPlanetsForTradeRoutes(InputState input)
        {
            if (viewState > UnivScreenState.SystemView)
                return;

            Planet planet = FindPlanetUnderCursor();
            if (planet != null)
            {
                if (input.LeftMouseClick)
                {
                    if (SelectedShip.AddTradeRoute(planet))
                        GameAudio.AcceptClick();
                    else
                        GameAudio.NegativeClick();
                }
                else
                {
                    SelectedShip.RemoveTradeRoute(planet);
                    GameAudio.AffirmativeClick();
                }
            }
        }

        bool HandleDragAORect(InputState input)
        {
            if (!DefiningAO)
                return false;

            DefiningAO = !DefiningTradeRoutes;
            HandleCameraZoomScrolling(input); // allow exclusive scrolling during AO define
            if (!LookingAtPlanet && HandleGUIClicks(input))
                return true;

            if (input.RightMouseClick) // erase existing AOs
            {
                Vector2 cursorWorld = UnprojectToWorldPosition(input.CursorPosition);
                SelectedShip.AreaOfOperation.RemoveFirst(ao => ao.HitTest(cursorWorld));
                return true;
            }

            // no ship selection? abort
            // Easier out from defining an AO. Used to have to left and Right click at the same time.    -Gretman
            if (SelectedShip == null || input.Escaped)
            {
                DefiningAO = false;
                return true;
            }

            if (input.LeftMouseHeld(0.1f))
            {
                Vector2 start = UnprojectToWorldPosition(input.StartLeftHold);
                Vector2 end   = UnprojectToWorldPosition(input.EndLeftHold);
                AORect = new Rectangle((int)Math.Min(start.X, end.X),  (int)Math.Min(start.Y, end.Y), 
                                       (int)Math.Abs(end.X - start.X), (int)Math.Abs(end.Y - start.Y));
            }
            else if ((AORect.Width+AORect.Height) > 1000 && input.LeftMouseReleased)
            {
                if (AORect.Width >= 5000 && AORect.Height >= 5000)
                {
                    GameAudio.EchoAffirmative();
                    SelectedShip.AreaOfOperation.Add(AORect);
                }
                else
                {
                    GameAudio.NegativeClick(); // eek-eek! AO not big enough!
                }
                AORect = Rectangle.Empty;
            }
            return true;
        }

        bool HandleDoubleClickShipsAndSolarObjects(InputState input)
        {
            if (viewState <= UnivScreenState.SystemView)
            {
                Planet planet = FindPlanetUnderCursor();
                if (planet != null)
                {
                    GameAudio.SubBassWhoosh();
                    SnapViewColony(planet, planet.Owner != Player && !Debug);
                    return true;
                }
            }

            if (SelectMultipleShipsByClickingOnShip(input))
                return true;

            if (viewState >= UnivScreenState.SectorView)
            {
                SolarSystem system = FindSolarSystemUnderCursor();
                if (system != null)
                {
                    if (system.IsExploredBy(Player))
                    {
                        GameAudio.SubBassWhoosh();
                        ViewSystem(system);
                    }
                    else
                    {
                        GameAudio.NegativeClick();
                    }
                    return true;
                }
            }

            return false;
        }

        bool SelectMultipleShipsByClickingOnShip(InputState input)
        {
            Ship clicked = FindClickedShip(input);
            if (clicked == null)
                return false;

            SelectShipsLike(clicked, ctrl: input.IsCtrlKeyDown, alt: input.IsAltKeyDown);
            return true;
        }

        // every ship on screen the player can see with the clicked ship's owner and role; Ctrl and Alt narrow it
        internal void SelectShipsLike(Ship clicked, bool ctrl, bool alt)
        {
            Array<Ship> selected = new() { clicked };

            Ship[] ships = UState.Objects.VisibleShips;
            foreach (Ship ship in ships)
            {
                if (clicked == ship || ship.Loyalty != clicked.Loyalty || !CanClickOnShip(ship))
                    continue;

                bool sameHull   = ship.BaseHull == clicked.BaseHull;
                bool sameRole   = ship.DesignRole == clicked.DesignRole;
                bool sameDesign = ship.Name == clicked.Name;

                if (ctrl && alt) // Ctrl+Alt+DoubleClick
                {
                    if (sameDesign)
                        selected.AddUnique(ship);
                }
                else if (ctrl) // Ctrl+DoubleClick
                {
                    if (sameRole && sameHull)
                        selected.AddUnique(ship);
                }
                else if (alt) // Alt+DoubleClick
                {
                    if (sameHull)
                        selected.AddUnique(ship);
                }
                else // simple DoubleClick, select Same Role
                {
                    if (sameRole)
                        selected.AddUnique(ship);
                }
            }

            SetSelectedShipList(selected, WholeFleetOf(selected));
        }

        void CyclePlanetsInCombat(UIButton b)
        {
            if (Player.EmpirePlanetCombat > 0)
            {
                Planet planetToView = null;
                int planetIdx = 0;

                // try to select the next planet which is in combat
                foreach (SolarSystem system in UState.Systems)
                {
                    foreach (Planet p in system.PlanetList)
                    {
                        if (p.IsExploredBy(Player) && p.RecentCombat)
                        {
                            if (p.Owner?.isPlayer == true || p.Troops.WeHaveTroopsHere(UState.Player))
                            {
                                if (planetIdx == nextPlanetCombat)
                                    planetToView = p;
                                ++planetIdx;
                            }
                        }
                    }
                }

                ++nextPlanetCombat;
                if (nextPlanetCombat >= Player.EmpirePlanetCombat)
                    nextPlanetCombat = 0;

                if (planetToView != null)
                {
                    SetSelectedPlanet(planetToView);
                    SnapViewTo(new(planetToView.Position, 9000.0), 5f, 2f);
                    LookingAtPlanet = false;
                }
            }
        }

        void OnScrapSelectedItem()
        {
            Player.AI.RemoveGoal(SelectedItem.AssociatedGoal);

            bool found = false;
            var ships = Player.OwnedShips;
            foreach (Ship ship in ships)
            {
                if (ship.IsConstructor && ship.AI.OrderQueue.NotEmpty)
                {
                    for (int i = 0; i < ship.AI.OrderQueue.Count; ++i)
                    {
                        if (ship.AI.OrderQueue[i].Goal == SelectedItem.AssociatedGoal)
                        {
                            found = true;
                            ship.AI.OrderScrapShip();
                            break;
                        }
                    }
                }
            }

            if (!found)
            {
                foreach (Planet planet in Player.GetPlanets())
                {
                    foreach (QueueItem qi in planet.ConstructionQueue)
                    {
                        if (qi.Goal == SelectedItem.AssociatedGoal)
                        {
                            qi.IsCancelled = true; // cancel on next SBProduction update
                        }
                    }
                }
            }

            if (ClickableBuildGoals.ContainsRef(SelectedItem))
            {
                GameAudio.BlipClick();
            }

            ClearSelectedItems();
        }

        // the fleet keys gather only the player's own ships that can join a fleet
        bool CanJoinOurFleet(Ship ship) => ship.Loyalty == Player && ship.CanBeAddedToFleets();

        Fleet CreateNewFleet(int fleetId, IReadOnlyList<Ship> ships)
        {
            Ship[] ours = ships.Filter(CanJoinOurFleet);
            if (ours.Length == 0)
                return null;

            Fleet newFleet = Player.CreateFleet(fleetId, null);
            AddShipsToFleet(newFleet, ours);
            return newFleet;
        }

        Fleet AddShipsToFleet(Fleet fleet, IReadOnlyList<Ship> ships)
        {
            if (ships.Count != 0)
            {
                ClearShipFleetsWithDataNodes(ships);
                fleet.AddShipsJoiningFleet(ships);

                fleet.SetCommandShip(null);
                fleet.AutoArrange(); // arrange new ships into formation
                fleet.Update(FixedSimTime.Zero/*paused during init*/);

                GameAudio.FleetClicked();
                return fleet;
            }
            return fleet;
        }

        // to handle the case where a ship is being reassigned,
        // the original datanodes must be cleared as well, which is only necessary
        // during reassignment
        void ClearShipFleetsWithDataNodes(IReadOnlyList<Ship> ships)
        {
            foreach (Ship ship in ships.Filter(s => s.CanBeAddedToFleets()))
            {
                // remove the DataNode
                ship.Fleet?.DataNodes.RemoveFirst(n => n.Ship == ship);
                ship.ClearFleet(returnToManagedPools: false, clearOrders: false);
            }
        }

        Vector2 StartDragPos;

        void HandleEdgeDetection(InputState input)
        {
            if (LookingAtPlanet)
                return;

            if (input.OpenScreenSaveMenu)
                ScreenManager.AddScreen(new SaveGameScreen(this));

            float worldWidthOnScreen = (float)VisibleWorldRect.Width;

            float x = input.CursorX, y = input.CursorY;
            float outer = -50f;
            float inner = +5.0f;
            float minLeft = outer, maxLeft = inner;
            float minTop  = outer, maxTop  = inner;
            float minRight  = ScreenWidth  - inner, maxRight  = ScreenWidth  - outer;
            float minBottom = ScreenHeight - inner, maxBottom = ScreenHeight - outer;

            bool InRange(float pos, float min, float max)
            {
                return min <= pos && pos <= max;
            }

            bool enableKeys = !ViewingShip;
            bool arrowKeys = Debug == false;

            if (!input.IsCtrlKeyDown && input.MiddleMouseClick)
            {
                StartDragPos = input.CursorPosition;
            }

            if (input.MiddleMouseHeld())
            {
                float dx = input.CursorPosition.X - StartDragPos.X;
                float dy = input.CursorPosition.Y - StartDragPos.Y;
                StartDragPos = input.CursorPosition;
                CamDestination.X += -dx * worldWidthOnScreen * 0.001f;
                CamDestination.Y += -dy * worldWidthOnScreen * 0.001f;
                snappingToShip = false;
                ViewingShip    = false;
            }
            else
            {
                if (ShipInfoUIElement.IsHandlingNameInput)
                    return; // don't pan the camera if the ship name area is being edited

                bool enableMousePanning = !GlobalStats.DisableScreenPanning;
                if (enableMousePanning && InRange(x, minLeft, maxLeft) || (enableKeys && input.KeysLeftHeld(arrowKeys)))
                {
                    CamDestination.X -= 0.008f * worldWidthOnScreen;
                    snappingToShip = false;
                    ViewingShip    = false;
                }
                if (enableMousePanning && InRange(x, minRight, maxRight) || (enableKeys && input.KeysRightHeld(arrowKeys)))
                {
                    CamDestination.X += 0.008f * worldWidthOnScreen;
                    snappingToShip = false;
                    ViewingShip    = false;
                }
                if (enableMousePanning && InRange(y, minTop, maxTop) || (enableKeys && input.KeysUpHeld(arrowKeys)))
                {
                    CamDestination.Y -= 0.008f * worldWidthOnScreen;
                    snappingToShip = false;
                    ViewingShip    = false;
                }
                if (enableMousePanning && InRange(y, minBottom, maxBottom) || (enableKeys && input.KeysDownHeld(arrowKeys) && !input.IsCtrlKeyDown))
                {
                    CamDestination.Y += 0.008f * worldWidthOnScreen;
                    snappingToShip = false;
                    ViewingShip    = false;
                }
            }

            CamDestination.X = CamDestination.X.Clamped(-UState.Size, UState.Size);
            CamDestination.Y = CamDestination.Y.Clamped(-UState.Size, UState.Size);
        }

        void HandleCameraZoomScrolling(InputState input)
        {
            if (AdjustCamTimer >= 0f)
                return;

            double scrollAmount = 1000.0;
            double camDestZ = CamDestination.Z;

            if ((input.ScrollOut || input.BButtonHeld) && !LookingAtPlanet)
            {
                // gradually adjust scroll-out based on CamPos.Z
                if      (camDestZ >= 5_000_000) scrollAmount = 2000_000;
                if      (camDestZ >= 1200_000) scrollAmount = 1000_000;
                else if (camDestZ >= 600_000)  scrollAmount = 400_000;
                else if (camDestZ >= 250_000)  scrollAmount = 96_000; // 250_000: SystemView
                else if (camDestZ >= 100_000)  scrollAmount = 40_000;
                else if (camDestZ >= 35_000)   scrollAmount = 20_000; // 35_000: PlanetView
                else if (camDestZ >= 15_000)   scrollAmount = 7_000;  // 15_000: ShipView
                else if (camDestZ >= 7_000)    scrollAmount = 4_000;  // 7_000:  DetailView
                else if (camDestZ >= 3_000)    scrollAmount = 1_500;

                CamDestination.Z = (camDestZ + scrollAmount).Clamped(MinCamHeight, MaxCamHeight);
                //Log.Info($"scrollAmount: {scrollAmount}  Z={CamDestination.Z}");

                // turbo zoom out when Ctrl key is down
                if (input.IsCtrlKeyDown)
                {
                    // zoom out in two stages
                    CamDestination.Z = camDestZ < 55000.0 ? 60000.0 : MaxCamHeight;
                    AdjustCamTimer = 1f; // animated camera transition over 1sec
                    transitionElapsedTime = 0f;
                }
            }
            else if ((input.ScrollIn || input.YButtonHeld) && !LookingAtPlanet)
            {
                // gradually adjusts scroll-in based on CamPos.Z
                if      (camDestZ >= 3200_000) scrollAmount = 1800_000;
                else if (camDestZ >= 1200_000) scrollAmount = 400_000;
                else if (camDestZ >= 600_000)  scrollAmount = 150_000;
                else if (camDestZ >= 300_000)  scrollAmount = 96_000;
                else if (camDestZ >= 100_000)  scrollAmount = 44_000;
                else if (camDestZ >= 60_000)   scrollAmount = 24_000;
                else if (camDestZ >= 35_000)   scrollAmount = 15_000; // 35_000: PlanetView
                else if (camDestZ >= 15_000)   scrollAmount = 7_500;  // 15_000: ShipView
                else if (camDestZ >= 7_000)    scrollAmount = 3_500;  // 7_000:  DetailView
                else if (camDestZ >= 3_000)    scrollAmount = 1_500;  // 7_000:  DetailView

                CamDestination.Z = (camDestZ - scrollAmount).Clamped(MinCamHeight, MaxCamHeight);
                //Log.Info($"scrollAmount: {scrollAmount}  Z={CamDestination.Z}");

                // turbo zoom in when Ctrl key is down
                if (input.IsCtrlKeyDown && camDestZ > 10000.0)
                {
                    CamDestination.Z = camDestZ <= 65000.0 ? 10000.0 : 60000.0;
                }

                // if we're not view-following a ship, adjust the camera towards target
                if (!ViewingShip)
                {
                    //fbedard: add a scroll on selected object
                    if ((!input.IsShiftKeyDown && GlobalStats.ZoomTracking) || (input.IsShiftKeyDown && !GlobalStats.ZoomTracking))
                        CamDestination = GetZoomTrackingTarget(input, CamDestination.Z);
                    else
                        CamDestination = GetCameraPosFromCursorTarget(input, CamDestination.Z);
                }
            }
        }

        Vector3d GetZoomTrackingTarget(InputState input, double camDestZ)
        {
            if (SelectedShip is { Active: true })
                return new(SelectedShip.Position, camDestZ);

            if (SelectedPlanet != null)
                return new(SelectedPlanet.Position, camDestZ);

            if (SelectedFleet != null && SelectedFleet.Ships.NotEmpty)
                return new(SelectedFleet.AveragePosition(), camDestZ);

            if (SelectedShipList.NotEmpty && SelectedShipList[0]?.Active == true)
                return new(SelectedShipList[0].Position, camDestZ);

            return GetCameraPosFromCursorTarget(input, camDestZ);
        }

        public bool IsShipUnderFleetIcon(Ship ship, Vector2 screenPos, float fleetIconScreenRadius)
        {
            foreach (ClickableFleet clickableFleet in ClickableFleetsList)
                if (clickableFleet.fleet == ship.Fleet && screenPos.InRadius(clickableFleet.ScreenPos, fleetIconScreenRadius))
                    return true;
            return false;
        }
    }
}