using System;
using Microsoft.Xna.Framework.Graphics;
using SDGraphics;
using SDUtils;
using Ship_Game.AI;
using Ship_Game.Gameplay;
using Ship_Game.Ships;
using Ship_Game.UI;
using Ship_Game.Universe;

namespace Ship_Game
{
    // the shipyard module list's tab, and whether the player left each category open, kept while this game is loaded
    public sealed class ModuleListMemory
    {
        public int Tab;
        readonly Map<int, bool> CategoryOpen = new(); // a category id is in one tab only

        public bool TryGetCategoryOpen(int categoryId, out bool open) => CategoryOpen.TryGetValue(categoryId, out open);

        // a category the list does not show, for this hull or tab, keeps what was remembered for it
        public void Remember(Map<int, ModuleSelectListItem> shown)
        {
            foreach (var category in shown)
                CategoryOpen[category.Key] = category.Value.Expanded;
        }
    }

    public class ModuleSelectScrollList : ScrollList<ModuleSelectListItem>
    {
        public readonly ShipDesignScreen Screen;
        Empire Player => Screen.Player;
        ModuleListMemory Memory => Screen.ParentUniverse.ShipyardModuleList;

        public ModuleSelectScrollList(IClientArea rectSource, ShipDesignScreen screen) : base(rectSource)
        {
            Screen = screen;
            EnableItemHighlight = true;
        }

        public override void OnItemClicked(ScrollListItemBase item)
        {
            var weaponItem = (ModuleSelectListItem)item;
            if (weaponItem.Module != null)
            {
                Screen.SetActiveModule(weaponItem.Module.UID, ModuleOrientation.Normal, 0, DynamicHangarOptions.DynamicLaunch.ToString());
            }
            else if (item.IsHeader)
            {
                Memory.Remember(Categories);
            }
            base.OnItemClicked(item);
        }

        bool CanNeverFitModuleGrid(ShipModule module)
        {
            if (Screen.Input.IsShiftKeyDown || Screen.CurrentDesign == null || module.XSize + module.YSize == 2)
                return false;
            return Screen.CanNeverFitModuleGrid(module);
        }

        // a rule option that turns a mechanic off takes its modules out of the list
        public static bool IsTurnedOff(ShipModule m, UniverseParams p)
        {
            return m.IsMiningBay && p.DisableMiningOps
                || m.ResearchPerTurn > 0 && p.DisableResearchStations
                || m.Salvage && !p.SalvageOps;
        }

        bool ShouldBeFiltered(ShipModule m)
        {
            return CanNeverFitModuleGrid(m) 
                || m.IsObsolete(Player) && Screen.IsFilterOldModulesMode
                || IsTurnedOff(m, Player.Universe.P);
        }

        readonly Map<int, ModuleSelectListItem> Categories = new Map<int, ModuleSelectListItem>();

        void AddCategoryItem(int categoryId, string categoryName, ShipModule mod)
        {
            if (ShouldBeFiltered(mod))
                return;

            if (!Categories.TryGetValue(categoryId, out ModuleSelectListItem e))
            {
                e = AddItem(new(Player, categoryName));
                Categories.Add(categoryId, e);
            }
            e.AddSubItem(new ModuleSelectListItem(Player, mod));
        }

        bool OpenCategory(int categoryId)
        {
            if (Categories.TryGetValue(categoryId, out ModuleSelectListItem e))
            {
                e.Expand(true);
                return true;
            }
            return false;
        }

        void OpenCategoryByIndex(int index)
        {
            if (index < NumEntries)
            {
                this[index].Expand(true);
            }
        }

        public void SetActiveCategory(int index)
        {
            Reset();
            Categories.Clear();
            switch (index)
            {
                default:
                case 0: AddWeaponCategories();  break;
                case 1: AddPowerCategories();   break;
                case 2: AddDefenseCategories(); break;
                case 3: AddSpecialCategories(); break;
            }
            if (!OpenRememberedCategories())
                OpenDefaultCategories(index);
        }

        // false if the list shows no category the player left open or closed
        bool OpenRememberedCategories()
        {
            bool remembered = false;
            foreach (var category in Categories)
            {
                if (Memory.TryGetCategoryOpen(category.Key, out bool open))
                {
                    remembered = true;
                    if (open)
                        category.Value.Expand(true);
                }
            }
            return remembered;
        }

        void OpenDefaultCategories(int tab)
        {
            switch (tab)
            {
                default:
                case 0:
                    OpenCategoryByIndex(0);
                    break;
                case 1:
                    if (!OpenCategory((int)ShipModuleType.PowerPlant))
                        OpenCategoryByIndex(0);
                    break;
                case 2:
                    if (!OpenCategory((int)ShipModuleType.Shield))
                        OpenCategoryByIndex(0);
                    break;
                case 3:
                    OpenCategory((int)ShipModuleType.Command);
                    OpenCategory((int)ShipModuleType.Storage);
                    break;
            }
        }

        public override void Draw(SpriteBatch batch, DrawTimes elapsed)
        {
            base.Draw(batch, elapsed);
        }

        // Tries to get a ModuleListItem, if the ShipModule is unlocked and available for current hull
        bool TryGetModuleListItem(ShipModule template, out ShipModule m)
        {
            if (Player.IsModuleUnlocked(template.UID))
            {
                if (IsModuleAvailableForHull(Screen.CurrentHull, template))
                {
                    m = Screen.CreateModuleListItem(template);
                    return true;
                }
            }
            m = null;
            return false;
        }

        Array<ShipModule> SortedModules
        {
            get
            {
                var modules = new Array<ShipModule>(); // gather into a list so we can sort the modules logically
                foreach (ShipModule template in ResourceManager.ShipModuleTemplates)
                    if (TryGetModuleListItem(template, out ShipModule tmp))
                        modules.Add(tmp);
                
                modules.Sort((a, b) =>
                {
                    // PowerConduit must always be first, so give them ordinal 0
                    int ta = a.ModuleType == ShipModuleType.PowerConduit ? 0 : (int)a.ModuleType;
                    int tb = b.ModuleType == ShipModuleType.PowerConduit ? 0 : (int)b.ModuleType;
                    if (ta != tb) return ta - tb;

                    // then by Area
                    int aa = a.Area;
                    int ab = b.Area;
                    if (aa != ab) return aa - ab;

                    // and finally by UID
                    return string.Compare(a.UID, b.UID, StringComparison.Ordinal);
                });
                return modules;
            }
        }

        void AddWeaponCategories()
        {
            foreach (ShipModule m in SortedModules)
            {
                if (m.IsWeapon)
                {
                    Weapon w = m.InstalledWeapon;
                    AddCategoryItem(w.WeaponType.GetHashCode(), w.WeaponType, m);
                }
                else if (m.ModuleType == ShipModuleType.Bomb)
                {
                    AddCategoryItem("Bomb".GetHashCode(), "Bomb", m);
                }
            }
        }

        void AddPowerCategories()
        {
            foreach (ShipModule m in SortedModules)
            {
                ShipModuleType type = m.ModuleType;
                if (type == ShipModuleType.PowerConduit) // force PowerConduit into PowerPlant category
                    type = ShipModuleType.PowerPlant;

                if (type == ShipModuleType.PowerPlant || type == ShipModuleType.Engine)
                    AddCategoryItem((int)type, type.ToString(), m);
                else if (type == ShipModuleType.FuelCell)
                    AddCategoryItem((int)type, Localizer.Token(GameText.PowerCell), m);
            }
        }

        void AddDefenseCategories()
        {
            foreach (ShipModule m in SortedModules)
            {
                ShipModuleType type = m.ModuleType;
                if (type == ShipModuleType.Shield ||
                    type == ShipModuleType.Countermeasure ||
                    (type == ShipModuleType.Armor && !m.IsBulkhead && !m.IsPowerArmor && !m.IsRegenArmor))
                {
                    AddCategoryItem((int)type, type.ToString(), m);
                }
                else if (m.IsRegenArmor && type == ShipModuleType.Armor) // before power armor, since regenerating plates draw power
                {
                    AddCategoryItem((int)GameText.RegenArmor, Localizer.Token(GameText.RegenArmor), m);
                }
                // These need special booleans as they are ModuleType ARMOR - and the armor ModuleType
                // is needed for vsArmor damage calculations - don't want to use new moduletype therefore.
                else if (m.IsPowerArmor && type == ShipModuleType.Armor)
                {
                    AddCategoryItem(6172, Localizer.Token(GameText.PowerArmour), m);
                }
                else if (m.IsBulkhead && type == ShipModuleType.Armor)
                {
                    AddCategoryItem(6173, Localizer.Token(GameText.Bulkhead), m);
                }
            }
        }

        // a habitat module goes under the heading of the first bonus it gives
        public static GameText HabitatCategoryOf(ShipModule m)
        {
            if (m.MaxPopIncrease > 0)         return GameText.HabitatHousing;
            if (m.PlusFlatFoodAmount > 0)     return GameText.HabitatFoodLabel;
            if (m.Income > 0)                 return GameText.HabitatCreditsLabel;
            if (m.PlusFlatResearchAmount > 0) return GameText.HabitatResearchLabel;
            return 0;
        }

        void AddSpecialCategories()
        {
            Array<ShipModule> modules = SortedModules;
            GameText[] habitatHeadings = { GameText.HabitatHousing, GameText.HabitatFoodLabel,
                                           GameText.HabitatCreditsLabel, GameText.HabitatResearchLabel };
            foreach (GameText heading in habitatHeadings) // the habitat headings first, in this order
                foreach (ShipModule m in modules)
                    if (m.ModuleType == ShipModuleType.Special && HabitatCategoryOf(m) == heading)
                        AddCategoryItem((int)heading, Localizer.Token(heading), m);

            foreach (ShipModule m in modules)
            {
                ShipModuleType type = m.ModuleType;
                if (type == ShipModuleType.Special && HabitatCategoryOf(m) != 0)
                    continue;
                if (type == ShipModuleType.Troop    || type == ShipModuleType.Colony      ||
                    type == ShipModuleType.Command  || type == ShipModuleType.Storage     ||
                    type == ShipModuleType.Hangar   || type == ShipModuleType.Sensors     ||
                    type == ShipModuleType.Special  || type == ShipModuleType.Transporter ||
                    type == ShipModuleType.Ordnance || type == ShipModuleType.Construction)
                    AddCategoryItem((int)type, type.ToString(), m);
            }
        }

        public static bool IsModuleAvailableForHull(ShipHull hull, ShipModule mod)
        {
            return hull.IsHabitatHull ? FitsHabitatHull(mod) : IsModuleAvailableForHullRole(hull.Role, mod);
        }

        // a habitat hull takes what a platform takes, and its habitat modules even when platforms may not
        public static bool FitsHabitatHull(ShipModule mod)
        {
            return mod.HabitatModule && (mod.PlatformModule || mod.IsHabitatModule);
        }

        static bool IsModuleAvailableForHullRole(RoleName role, ShipModule mod)
        {
            switch (role)
            {
                case RoleName.drone      when mod.DroneModule      == false:
                case RoleName.scout      when mod.FighterModule    == false:
                case RoleName.fighter    when mod.FighterModule    == false:
                case RoleName.corvette   when mod.CorvetteModule   == false:
                case RoleName.gunboat    when mod.CorvetteModule   == false:
                case RoleName.frigate    when mod.FrigateModule    == false:
                case RoleName.destroyer  when mod.DestroyerModule  == false:
                case RoleName.cruiser    when mod.CruiserModule    == false:
                case RoleName.battleship when mod.BattleshipModule == false:
                case RoleName.capital    when mod.CapitalModule    == false:
                case RoleName.freighter  when mod.FreighterModule  == false:
                case RoleName.platform   when mod.PlatformModule   == false:
                case RoleName.station    when mod.StationModule    == false: return false;
            }
            return true;
        }
    }
}
