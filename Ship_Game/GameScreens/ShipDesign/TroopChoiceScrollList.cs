using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using SDGraphics;
using SDUtils;
using Ship_Game.Audio;
using Ship_Game.Ships;
using Ship_Game.UI;
using Ship_Game.Universe;
using Vector2 = SDGraphics.Vector2;

// ReSharper disable once CheckNamespace
namespace Ship_Game
{
    public class TroopChoiceListItem : ScrollListItem<TroopChoiceListItem>
    {
        public readonly string Choice;
        public readonly string Title;
        readonly string Info;
        readonly Color TitleColor;
        readonly Troop Icon;
        readonly UniverseState Us;
        string InfoCut;
        float InfoCutWidth;

        public TroopChoiceListItem(string choice, string title, string info, Color titleColor, Troop icon, UniverseState us)
        {
            Us = us;
            Choice = choice;
            Title = title;
            Info = info;
            TitleColor = titleColor;
            Icon = icon;
        }

        public override int ItemHeight => 38;

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            var at = new Vector2(List.X + 15, Y);
            Icon?.Draw(Us, batch, at, new Vector2(30));
            batch.DrawString(Fonts.Arial12Bold, Title, at.X + 40f, at.Y + 1f, TitleColor);
            float width = List.Right - 20f - (at.X + 42f);
            if (InfoCut == null || InfoCutWidth != width)
            {
                InfoCut = Fonts.Arial8Bold.FitText(Info, width);
                InfoCutWidth = width;
            }
            batch.DrawString(Fonts.Arial8Bold, InfoCut, at.X + 42f, at.Y + 17f, TitleColor == Color.White ? Color.Orange : Color.Gray);
        }
    }

    public class TroopChoiceScrollList : ScrollList<TroopChoiceListItem>
    {
        readonly ShipDesignScreen Screen;
        Empire Player => Screen.Player;
        public ShipModule ActiveModule;
        ShipModule ListedFor;
        bool ListedVehicles;
        Vector2 Cursor;

        public TroopChoiceScrollList(IClientArea rectSource, ShipDesignScreen screen) : base(rectSource)
        {
            Screen = screen;
        }

        public ShipModule GetTroopModule()
        {
            ShipModule module = Screen.ActiveModule ?? Screen.HighlightedModule;
            return module != null && TroopModuleChoice.Takes(module) ? module : null;
        }

        public bool HitTest(InputState input) => GetTroopModule() != null && base.HitTest(input.CursorPosition);

        public override bool HandleInput(InputState input)
        {
            ActiveModule = GetTroopModule();
            Cursor = input.CursorPosition;
            if (ActiveModule == null)
            {
                ListedFor = null;
                return false;
            }
            Refresh();
            return base.HandleInput(input) || HitTest(input);
        }

        public void Refresh()
        {
            ActiveModule = GetTroopModule();
            if (ActiveModule == null)
                return;
            bool vehicles = Screen.ModuleGrid.TroopBays() > 0;
            if (ActiveModule == ListedFor && vehicles == ListedVehicles)
                return;
            ListedFor = ActiveModule;
            ListedVehicles = vehicles;
            Populate(vehicles);
        }

        public static string TitleOf(string choice)
        {
            if (choice.IsEmpty())
                return Localizer.Token(GameText.TroopChoiceDynamic);
            if (TroopModuleChoice.CurrentBody(choice) is string body)
                return string.Format(Localizer.Token(GameText.TroopChoiceCurrent), body);
            return choice;
        }

        public static Color ColorOf(string choice)
            => choice.IsEmpty() ? Color.Gold : TroopModuleChoice.CurrentBody(choice) != null ? Color.Cyan : Color.White;

        public static string InfoOf(string choice)
        {
            if (choice.IsEmpty())
                return Localizer.Token(GameText.TroopChoiceDynamicInfo);
            if (TroopModuleChoice.CurrentBody(choice) != null)
                return Localizer.Token(GameText.TroopChoiceCurrentInfo);
            if (!ResourceManager.GetTroopDesign(choice, out TroopDesign design) || !ResourceManager.GetTroopTemplate(design.Troop, out Troop body))
                return "";
            return design.LoadoutSummary(body.Figures, body.IsVehicle);
        }

        void Add(string choice, Troop icon)
        {
            AddItem(new(choice, TitleOf(choice), InfoOf(choice), ColorOf(choice), icon, Screen.ParentUniverse.UState));
        }

        public static bool Offers(TroopDesign design, Empire player, bool vehicles)
            => (design.IsPlayerDesign || design.IsPremade || design.IsAIDesign) && !design.IsCreature && !player.IsObsolete(design)
               && player.CanBuildTroopDesign(design) && (vehicles || !TroopModuleChoice.IsVehicle(design.Name));

        void Populate(bool vehicles)
        {
            Reset();
            Add(null, null);

            var bodies = new Array<Troop>();
            var unlocked = Player.GetUnlockedTroops();
            for (int i = 0; i < unlocked.Count; ++i)
            {
                Troop body = unlocked[i];
                if ((vehicles || !body.IsVehicle) && ResourceManager.PremadeTroopDesign(body.Name) is { IsCreature: false })
                    bodies.Add(body);
            }
            bodies.Sort((a, b) => a.IsVehicle != b.IsVehicle ? a.IsVehicle.CompareTo(b.IsVehicle) : string.CompareOrdinal(a.Name, b.Name));
            for (int i = 0; i < bodies.Count; ++i)
                Add(TroopModuleChoice.Current(bodies[i].Name), bodies[i]);

            var designs = new Array<TroopDesign>();
            foreach (TroopDesign design in ResourceManager.TroopDesigns)
            {
                if (!Offers(design, Player, vehicles))
                    continue;
                designs.Add(design);
            }
            designs.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            for (int i = 0; i < designs.Count; ++i)
                Add(designs[i].Name, ResourceManager.GetTroopTemplate(designs[i].Troop));
        }

        public override void OnItemHovered(ScrollListItemBase item)
        {
            if (item == null)
            {
                foreach (TroopChoiceListItem e in AllEntries)
                    if (ActiveModule != null && TroopModuleChoice.Normalized(ActiveModule.HangarShipUID) == e.Choice)
                        Highlight = new(e.Rect.Bevel(4, 2), new(Color.Yellow, 25));
            }
            base.OnItemHovered(item);
        }

        public override void OnItemClicked(ScrollListItemBase item)
        {
            if (ActiveModule != null)
            {
                string choice = ((TroopChoiceListItem)item).Choice;
                if (VehiclesPastTroopBays(choice))
                {
                    GameAudio.NegativeClick();
                    string text = string.Format(Localizer.Token(GameText.TroopVehiclesOverBays), Screen.ModuleGrid.TroopBays());
                    ToolTip.CreateFloatingText(text, "", Cursor, 5);
                }
                else
                {
                    if (ActiveModule != Screen.ActiveModule && TroopModuleChoice.Normalized(ActiveModule.HangarShipUID) != choice)
                        Screen.OnTroopChoiceChanged();
                    ActiveModule.HangarShipUID = choice;
                }
            }
            base.OnItemClicked(item);
        }

        bool VehiclesPastTroopBays(string choice)
        {
            if (!TroopModuleChoice.IsVehicle(choice))
                return false;
            int others = ActiveModule == Screen.ActiveModule ? 0 : Screen.ModuleGrid.VehicleSquads() - TroopModuleChoice.VehicleSquads(ActiveModule);
            return others + ActiveModule.TroopsSupplied > Screen.ModuleGrid.TroopBays();
        }
    }
}
