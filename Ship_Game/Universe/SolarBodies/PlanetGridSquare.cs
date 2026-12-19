using System;
using SDGraphics;
using Ship_Game.Data.Serialization;
using Ship_Game.Universe.SolarBodies;
using SDUtils;
using Rectangle = SDGraphics.Rectangle;
using Color = Microsoft.Xna.Framework.Color;
using System.Windows.Forms;
using System.Drawing.Drawing2D;

namespace Ship_Game
{
    // Refactored by Fat Bastard, Feb 6, 2019
    [StarDataType]
    public sealed class PlanetGridSquare
    {
        [StarData] public Planet P;
        [StarData] public int X;
        [StarData] public int Y;
        [StarData] public bool Biosphere;
        [StarData] public bool Terraformable; // This tile can be habitable if terraformed
        [StarData] public Building Building { get; private set; }
        [StarData] public bool Habitable { get; private set; } // FB - this also affects max population (because of pop per habitable tile)
        [StarData] public QueueItem QItem { get; private set; }
        public Rectangle ClickRect = new();
        [StarData] public short EventOutcomeNum { get; private set; }
        public bool Highlighted;

        public bool NoBuildingOnTile     => Building == null;
        public bool BuildingOnTile       => Building != null;
        public bool CombatBuildingOnTile => Building is Building building && building.IsAttackable;
        public bool BuildingDestroyed    => BuildingOnTile && Building.IsDestroyed;
        public bool EventOnTile          => BuildingOnTile && (Building.EventHere || IsCrashSiteActive);
        public bool BioCanTerraform      => Biosphere && Terraformable;
        public bool CanTerraform         => Terraformable && (!Habitable || Habitable && Biosphere);
        public bool VolcanoHere          => Volcano != null;
        public bool LavaHere             => BuildingOnTile && Building.IsLava;
        public bool CraterHere           => BuildingOnTile && Building.IsCrater;
        public bool CapitalHere          => BuildingOnTile && Building.IsCapital;
        public bool CanCrashHere         => !IsCrashSiteActive && !CraterHere && !VolcanoHere && (!BuildingOnTile || !CapitalHere);
        public bool IsCrashSiteActive => CrashSite?.Active == true;
        public bool TerrainCanBeTerraformed => BuildingOnTile && Building.CanBeTerraformed;
        public bool ImmuneToLava => LavaHere || VolcanoHere || BuildingOnTile && Building.ImmueToLava;

        public bool NoQueuedBuildings => QItem == null;

        [StarData] public DynamicCrashSite CrashSite;
        [StarData] public Volcano Volcano;
        
        [StarDataConstructor] PlanetGridSquare() { }

        public PlanetGridSquare(Planet p, int x, int y, Building b, bool hab, bool terraformable)
        {
            P = p;
            X = x;
            Y = y;
            Habitable = hab;
            Building = b;
            Terraformable = terraformable;
        }

        public override string ToString()
        {
            string stuffOnTile = "";
            if (BuildingOnTile)
                stuffOnTile += "building="+Building.Name;
            if (Biosphere)
                stuffOnTile += ":biosphere";
            return $"Tile X:{X} Y:{Y} {stuffOnTile} Planet={P}";
        } 

        public void SetHabitable(bool value)
        {
            Habitable = value;
            if (!Habitable)
                P.VerifyQueueBuildingsCanBePlacedAt(this);
        }

        public void RemoveQueueItem()
        {
            QItem = null;
        }

        public void SetQueueItem(QueueItem qItem)
        {
            QItem = qItem;
        }

        // The building here, or the one queued here, is no longer protected as player built
        public void RemovePlayerBuiltProtection()
        {
            if (Building != null)
                Building.IsPlayerAdded = false;
            else if (QItem != null)
                QItem.IsPlayerAdded = false;
        }

        public void CreateVolcano(Planet p)
        {
            Volcano = new Volcano(this, p);
        }

        public bool CanEnqueueBuildingHere(Building b)
        {
            return NoQueuedBuildings && CanPlaceBuildingHere(b);
        }

        public bool CanPlaceBuildingHere(Building b)
        {
            // Don't allow biospheres on habitable tiles (including tiles with biospheres or specific buildings)
            if (b.IsBiospheres)
                return !Habitable && !VolcanoHere && !LavaHere;

            return NoBuildingOnTile && (Habitable || b.CanBuildAnywhere);
        }

        public void PlaceBuilding(Building b, Planet p)
        {
            RemoveQueueItem();
            if (b.IsBiospheres)
            {
                if (Habitable)
                    return; // Tile was Habitable when Biospheres completed. Probably due to Terraforming

                SetHabitable(true);
                Biosphere = true;
            }
            else
            {
                if (Building != null)
                {
                    Log.Write($"Planet {p.Name} destroy Building={Building.Name} ReplacedBy={b.Name}");
                    p.DestroyBuildingOn(this);
                }
                Building = b;
                p.VerifyQueueBuildingsCanBePlacedAt(this);
            }

            p.PlaceBuildingAt(b);
        }

        // don't call this directly, always use Planet.DestroyBuilding()/ScrapBuilding() instead
        public void ClearBuilding()
        {
            Building = null;
        }

        public bool InRangeOf(PlanetGridSquare tileToCheck, int range)
        {
            return Math.Abs(X - tileToCheck.X) <= range
                && Math.Abs(Y - tileToCheck.Y) <= range;
        }

        public void CrashShip(Empire empire, string shipName, string troopName, int numTroopsSurvived,
                              Planet p, int shipSize)
        {
            if (CrashSite == null)
                CrashSite = new(false);
            CrashSite.CrashShip(empire, shipName, troopName, numTroopsSurvived, p, this, shipSize);
        }

        public void CheckAndTriggerEvent(Planet planet, Empire empire)
        {
            if (EventOnTile)
            {
                if (IsCrashSiteActive)
                {
                    if (!planet.SpaceCombatNearPlanet
                        && (planet.Owner == null || planet.Owner == empire))
                    {
                        CrashSite.ActivateSite(planet.Universe, planet, empire, this);
                    }
                }
                else
                {
                    ResourceManager.Event(Building.EventTriggerUID)
                        .TriggerPlanetEvent(planet, empire, this, planet.Universe.Screen);
                }
            }
        }

        public bool SetEventOutComeNum(Planet p, Building b)
        {
            EventOutcomeNum = ResourceManager.Event(b.EventTriggerUID).SetOutcomeNum(p);
            return EventOutcomeNum != 0;
        }

        public struct Ping
        {
            public readonly int Left;
            public readonly int Right;
            public readonly int Top;
            public readonly int Bottom;
            public readonly int Width;

            public Ping(PlanetGridSquare tile, int pingSize)
            {
                Left   = (tile.X - pingSize).LowerBound(0);
                Right  = (tile.X + pingSize).UpperBound(SolarSystemBody.TileMaxX - 1);
                Top    = (tile.Y - pingSize).LowerBound(0);
                Bottom = (tile.Y + pingSize).UpperBound(SolarSystemBody.TileMaxY - 1);
                Width  = SolarSystemBody.TileMaxX;
            }
        }
    }

    public sealed class BlueprintsTile
    {
        public readonly UIPanel Panel;
        public Building Building { get; private set; }

        public bool Unlocked { get; private set; }
        public bool IsFree => Building == null;
        public bool HasBuilding => !IsFree;

        public void UpdatePanelColor(bool isHovered)
        {
            if      (!HasBuilding)       Panel.Color = Color.White;
            else if (Building.IsOutpost) Panel.Color = Color.Gray;
            else if (isHovered)          Panel.Color = Color.Red;
            else                         Panel.Color = Unlocked ? Color.White : Color.Yellow;
        }


        public BlueprintsTile(UIPanel uiPanel)
        {
            Panel = uiPanel;
            Panel.Visible = false;
        }

        public void AddBuilding(Building b, bool unlocked = false)
        {
            Building = b;
            Panel.Sprite = new SpriteSystem.DrawableSprite(ResourceManager.Texture("Buildings/icon_" + b.Icon + "_64x64"));
            Panel.Visible = true;
            Unlocked = unlocked;
            if (b.IsOutpost)
                Panel.Tooltip = GameText.OutpostsCannotBeRemoved;
            else 
                Panel.Tooltip = unlocked ? GameText.RightClickToRemove : GameText.LockedRightClickToRemove;
        }

        public void RemoveBuilding()
        {
            Building = null;
            Panel.Sprite = null;
            Panel.Visible = false;
            Unlocked = false;
        }

        public bool BuildingNameHereIS(string name)
        {
            return HasBuilding && Building.Name == name;
        }
    }

}
