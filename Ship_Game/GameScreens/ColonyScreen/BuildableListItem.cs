using System;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using SDGraphics;
using SDUtils;
using Ship_Game.Graphics;
using Ship_Game.Ships;
using Vector2 = SDGraphics.Vector2;

namespace Ship_Game
{
    public class BuildableListItem : ScrollListItem<BuildableListItem>
    {
        public readonly ColonyScreen Screen;
        public Building Building;
        public IShipDesign Ship;
        public Troop Troop;
        public TroopDesign TroopDesign;
        public string TroopBody;
        string BuildingDescr;
        string TroopTitle;
        string TroopLoadout;
        string TroopLoadoutCut;
        float TroopLoadoutCutWidth;
        bool IsDefaultDesign;
        internal readonly bool CannotMove;
        readonly SubTexture ProdIcon = ResourceManager.Texture("NewUI/icon_production");
        readonly SubTexture CostIcon = ResourceManager.Texture("UI/icon_money_22");
        readonly Font Font8 = Fonts.Arial8Bold;
        readonly Font Font12 = Fonts.Arial12Bold;
        readonly bool LowRes;

        public BuildableListItem(ColonyScreen screen, string headerText) : base(headerText)
        {
            Screen = screen;
            LowRes = screen.LowRes;
        }
        public BuildableListItem(ColonyScreen screen, Building b) : this(screen, false, false)
        {
            Building = b;
        }
        public BuildableListItem(ColonyScreen screen, IShipDesign s, bool edit = true) : this(screen, true, edit)
        {
            Ship = s;
        }
        public BuildableListItem(ColonyScreen screen, string headerText, string troopBody) : this(screen, headerText)
        {
            TroopBody = troopBody;
        }
        public BuildableListItem(ColonyScreen screen, TroopDesign design, Troop sample) : this(screen, true, false)
        {
            TroopDesign = design;
            Troop = sample;
            Empire owner = screen.P.Owner;
            TroopTitle = design.IsAutomatic ? Localizer.Token(GameText.TroopBestLoadoutRow)
                       : design.IsPremade ? sample.DisplayNameEmpire(owner) : design.Name;
            TroopLoadout = design.IsCreature ? sample.Class : design.LoadoutSummary(sample.Figures, sample.IsVehicle);
            IsDefaultDesign = design.IsPlayerDesign && owner.TroopDesignFor(design.Troop) == design;
            CannotMove = ResourceManager.TroopDesignCannotMove(design);
            if (owner == screen.Player && owner.CanMarkObsolete(design))
                AddCancel(new Vector2(LowRes ? -14 : -20, 0), GameText.TroopDesignObsoleteTip, OnObsoleteClicked);
        }

        BuildableListItem(ColonyScreen screen, bool plus, bool edit)
        {
            Screen = screen;
            LowRes = screen.LowRes;
            if (plus) AddPlus(new Vector2(LowRes ? -36 : -50, 0), GameText.AddThisItemToThe, OnPlusClicked);
            if (edit) AddEdit(new Vector2(LowRes ? -14 : -20, 0), GameText.EditThisShipInThe, OnEditClicked);
        }

        void OnPlusClicked()
        {
            int repeat = 1;
            if (Screen.Input.IsShiftKeyDown)     repeat = 5;
            else if (Screen.Input.IsCtrlKeyDown) repeat = 10;
            BuildIt(repeat);
        }

        void OnObsoleteClicked()
        {
            Empire owner = Screen.P.Owner;
            TroopDesign design = TroopDesign;
            bool obsolete = !owner.IsObsolete(design);
            Screen.P.Universe.Screen.RunOnSimThread(() => owner.SetObsolete(design, obsolete));
        }

        public BuildableListItem HoveredRow()
        {
            if (!IsHeader)
                return Hovered ? this : null;
            if (!Expanded)
                return null;
            for (int i = 0; i < SubEntries.Count; ++i)
                if (((BuildableListItem)SubEntries[i]).HoveredRow() is BuildableListItem row)
                    return row;
            return null;
        }

        void OnEditClicked()
        {
            if (Ship != null)
            {
                var sdScreen = new ShipDesignScreen(Screen.Universe.Screen, Screen.Eui);
                sdScreen.OnLoaded = () => { sdScreen.ChangeHull(Ship); };
                Screen.ScreenManager.AddScreen(sdScreen);
            }
        }

        public void BuildIt(int numItemsToBuild = 1)
        {
            // Note: for ships, the queue item code knows how to handle production cost modifiers
            if (Building != null)   Screen.Build(Building);
            else if (Ship != null)  Screen.Build(Ship, numItemsToBuild);
            else if (TroopDesign != null) Screen.Build(TroopDesign, numItemsToBuild);
        }

        public override bool HandleInput(InputState input)
        {
            return base.HandleInput(input);
        }

        public override void Update(float fixedDeltaTime)
        {
            Troop?.Update(fixedDeltaTime);
            base.Update(fixedDeltaTime);
        }

        // Give a custom height for this scroll list item
        public override int ItemHeight => LowRes ? 32 : 42;

        float IconSize  => LowRes ? 36 : 48;
        float ProdWidth => LowRes ? 90 : 120;
        float TextWidth => Width - IconSize - ProdWidth;
        float TextX     => X + IconSize;

        internal string TroopLoadoutShown
        {
            get
            {
                float width = TextWidth - 8f;
                if (TroopLoadoutCut == null || TroopLoadoutCutWidth != width)
                {
                    TroopLoadoutCut = Font8.FitText(TroopLoadout, width);
                    TroopLoadoutCutWidth = width;
                }
                return TroopLoadoutCut;
            }
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            base.Draw(batch, elapsed);
            if   (Building != null)  DrawBuilding(batch, Building);
            else if (TroopDesign != null) DrawTroopDesign(batch, TroopDesign, Troop);
            else if (Ship != null)   DrawShip(batch, Ship);
        }

        void DrawProductionInfo(SpriteBatch batch, float maintenance, float prod, int cost = 0)
        {
            Font font = LowRes ? Fonts.Arial10 : Font12;
            float x = Right - ProdWidth;
            float y = Y+4;
            var iconSize = new Vector2(font.LineSpacing+2);
            batch.Draw(ProdIcon, new Vector2(x, y), iconSize); // Production Icon
            batch.DrawString(font, prod.String(), x + iconSize.X + 2, y); // Build Production Cost

            string maintString = (-maintenance).String(2) + " BC/T";
            float maintX       = x + iconSize.X + 50;

            if (cost > 0)
            {
                batch.Draw(CostIcon, new Vector2(x, y + iconSize.Y + 5), iconSize); // Credits Icon
                batch.DrawString(font, cost.String(), x + iconSize.X + 2, y + iconSize.Y + 5); // Build Credit Cost
            }

            if (maintenance > 0f)
                batch.DrawString(Font8, maintString, maintX, y + iconSize.Y + 6, Color.DarkRed); // Maintenance

            if (maintenance < 0f)
                batch.DrawString(Font8, maintString, maintX, y + iconSize.Y + 6, Color.Green); // Credits per turn
        }

        void DrawBuilding(SpriteBatch batch, Building b)
        {
            Planet p = Screen.P;
            float netCost = p.Money.NetCostOf(b);
            bool unprofitable = !b.IsBiospheres && netCost > 0f && netCost > p.Money.NetRevenue;
            Color buildColor  = Hovered ? Color.White  : unprofitable ? new Color(255,200,200) : Color.White;
            Color profitColor = Hovered ? Color.Orange : unprofitable ? Color.Chocolate : Color.Green;

            if (BuildingDescr == null)
                BuildingDescr = Font8.ParseText(BuildingShortDescription(b), TextWidth);

            batch.Draw(b.IconTex, new Vector2(X, Y-2), new Vector2(IconSize), buildColor); // Icon
            batch.DrawString(Font12, b.TranslatedName.Text, TextX+2, Y+2, buildColor); // Title
            batch.DrawString(Font8, BuildingDescr, TextX+4, Y+16, profitColor); // Description
            int creditCost = b.IsMilitary ? GetCreditCharge((int)b.ActualCost(Screen.Player)) : 0;
            DrawProductionInfo(batch, GetMaintenance(b), b.ActualCost(Screen.Player), creditCost);
        }

        void DrawTroopDesign(SpriteBatch batch, TroopDesign design, Troop sample)
        {
            Empire owner = Screen.P.Owner;
            sample.Draw(Screen.Universe, batch, new Vector2(X, Y-2), new Vector2(IconSize));
            batch.DrawString(Font12, TroopTitle, TextX+2, Y+2, owner.IsObsolete(design) || CannotMove ? Color.Red : Color.White);
            if (IsDefaultDesign)
                batch.DrawString(Font8, Localizer.Token(GameText.TroopDefaultTag), TextX + 8 + Font12.TextWidth(TroopTitle), Y+5, Color.LightGreen);
            batch.DrawString(Font8, TroopLoadoutShown, TextX+4, Y+16, Color.Orange);
            DrawProductionInfo(batch, ShipMaintenance.TroopMaint, owner.TroopDesignActualCost(design));
        }

        void DrawShip(SpriteBatch batch, IShipDesign ship)
        {
            // Everything from Left --> to --> Right 
            batch.Draw(ship.BaseHull.Icon, new Vector2(X, Y-2), new Vector2(IconSize)); // Icon
            batch.DrawString(Font12, GetShipName(ship), TextX+2, Y+2, Hovered ? Color.Green : Color.White); // Title
            batch.DrawLine(Font8, TextX+4, Y+16, (ship.BaseHull.VisibleName, Color.DarkGray),
                                                 ($" strength:{ship.GetStrength(Screen.P.Owner).GetNumberString()}", Color.Orange)); // Description

            int shipProdCost = GetShipProdCost(ship);
            int shipCost     = GetCreditCharge(shipProdCost);
            DrawProductionInfo(batch, GetShipUpkeep(ship), shipProdCost, shipCost);
        }

        static string GetShipName(IShipDesign ship)
        {
            return ship.IsPlatformOrStation ? ship.Name + " " + Localizer.Token(GameText.OrbitsPlanet)
                                            : ship.Name;
        }

        float GetShipUpkeep(IShipDesign ship)
        {
            return ship.GetMaintenanceCost(Screen.P.Owner);
        }

        int GetShipProdCost(IShipDesign ship)
        {
            return (int)(ship.GetCost(Screen.P.Owner) * Screen.P.ShipCostModifier);
        }

        int GetCreditCharge(float cost)
        {
            return Screen.P.Owner.EstimateCreditCost(cost);
        }

        float GetMaintenance(Building b) => b.ActualMaintenance(Screen.P) - b.Income;

        string BuildingShortDescription(Building b)
        {
            Planet p = Screen.P;
            string description = b.GetShortDescrText(p);

            if (b.IsBiospheres) // Override for special biosphere case
                description = $"{(p.PopPerBiosphere(p.Universe.Player)/1000).String(2)} {description}";
            
            return description;
        }
    }
}
