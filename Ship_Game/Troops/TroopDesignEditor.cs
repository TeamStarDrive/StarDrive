using System;
using System.Collections.Generic;
using SDUtils;
using Ship_Game.Gameplay;
using Color = Microsoft.Xna.Framework.Color;

namespace Ship_Game
{
    public enum LoadoutKind
    {
        Weapons,
        Gear,
    }

    public sealed class TroopDesignEditor
    {
        public readonly Empire Player;
        public TroopDesign Design { get; private set; }
        public Troop Body { get; private set; }
        public Troop Squad { get; private set; }
        public bool Changed { get; private set; }
        public bool CanBuild { get; private set; }
        public bool CannotMove { get; private set; }

        public TroopDesignEditor(Empire player)
        {
            Player = player;
        }

        public int Units => Body?.SquadSize ?? 0;
        public int WeaponSlots => Body?.WeaponSlotCount ?? 0;
        public int GearSlots => Body?.GearSlotCount ?? 0;

        public int SlotsOf(LoadoutKind kind) => kind switch
        {
            LoadoutKind.Gear => GearSlots,
            _ => WeaponSlots,
        };
        public int Figures => Body?.Figures ?? 0;
        public int TeamSize => Body?.TeamSize ?? 0;

        public string ItemOf(LoadoutKind kind, int figure, int slot = 0)
        {
            if (Design == null)
                return null;
            return kind switch
            {
                LoadoutKind.Gear => Design.GearAt(figure, slot),
                _ => Design.WeaponAt(figure, slot),
            };
        }

        public bool ClosesIn(int figure) => Design?.ClosesIn(figure) ?? true;

        void SetRange(int figure, bool closesIn)
        {
            var ranges = new string[Figures];
            for (int i = 0; i < ranges.Length; ++i)
                ranges[i] = Design.ClosesIn(i) ? "" : TroopDesign.MaxRange;
            ranges[figure] = closesIn ? "" : TroopDesign.MaxRange;
            Design.Ranges = ranges;
        }

        public bool SetClosesIn(int figure, bool closesIn)
        {
            if (Design == null || figure < 0 || figure >= Figures)
                return false;
            if (ClosesIn(figure) == closesIn)
                return true;
            SetRange(figure, closesIn);
            OnChanged();
            return true;
        }

        public bool BacksAway(int figure) => Design?.BacksAway(figure) ?? true;

        void SetBackAway(int figure, bool backsAway)
        {
            var teams = new string[Figures];
            for (int i = 0; i < teams.Length; ++i)
                teams[i] = Design.BacksAway(i) ? "" : TroopDesign.HoldsGroundText;
            teams[figure] = backsAway ? "" : TroopDesign.HoldsGroundText;
            Design.BackAway = teams;
        }

        public bool SetBacksAway(int figure, bool backsAway)
        {
            if (Design == null || figure < 0 || figure >= Figures)
                return false;
            if (BacksAway(figure) == backsAway)
                return true;
            SetBackAway(figure, backsAway);
            OnChanged();
            return true;
        }

        public bool KeepsFormation => Design?.KeepFormation == true;

        public void SetKeepFormation(bool keep)
        {
            if (Design == null || Design.KeepFormation == keep)
                return;
            Design.KeepFormation = keep;
            OnChanged();
        }

        public int Resolve => Design?.Resolve ?? TroopDesign.DoctrineResolve;

        public void SetResolve(int percent)
        {
            int resolve = percent < 0 ? TroopDesign.DoctrineResolve : Math.Min(percent, TroopDoctrine.MostResolvePercent);
            if (Design == null || Design.Resolve == resolve)
                return;
            Design.Resolve = resolve;
            OnChanged();
        }

        void SetItem(LoadoutKind kind, int figure, string item, int slot = 0)
        {
            if (slot > 0)
            {
                SetMoreItem(kind, figure, item, slot);
                return;
            }
            var items = new string[Figures];
            for (int i = 0; i < items.Length; ++i)
                items[i] = ItemOf(kind, i) ?? "";
            items[figure] = item ?? "";
            switch (kind)
            {
                case LoadoutKind.Gear: Design.Gear = items; break;
                default: Design.Weapons = items; break;
            }
        }

        void SetMoreItem(LoadoutKind kind, int figure, string item, int slot)
        {
            int slots = SlotsOf(kind);
            var more = new string[Figures][];
            for (int i = 0; i < more.Length; ++i)
            {
                more[i] = new string[slots - 1];
                for (int s = 1; s < slots; ++s)
                    more[i][s - 1] = ItemOf(kind, i, s) ?? "";
            }
            more[figure][slot - 1] = item ?? "";
            if (kind == LoadoutKind.Gear)
                Design.MoreGear = more;
            else
                Design.MoreWeapons = more;
        }

        void PutInSlot(LoadoutKind kind, int figure, string item, int slot)
        {
            if (kind == LoadoutKind.Gear && item != null)
            {
                GroundGear piece = ResourceManager.GetGroundGearOrNull(item);
                for (int s = 0; s < GearSlots; ++s)
                {
                    string other = s == slot ? null : ItemOf(kind, figure, s);
                    if (other != null && (other == item || piece != null && piece.SameGroup(ResourceManager.GetGroundGearOrNull(other))))
                        SetItem(kind, figure, null, s);
                }
            }
            SetItem(kind, figure, item, slot);
        }

        bool IsSlot(LoadoutKind kind, int slot) => slot >= 0 && slot < SlotsOf(kind);

        public Array<Troop> Bodies()
        {
            var bodies = new Array<Troop>();
            IReadOnlyList<Troop> unlocked = Player.GetUnlockedTroops();
            for (int i = 0; i < unlocked.Count; ++i)
            {
                TroopDesign premade = ResourceManager.PremadeTroopDesign(unlocked[i].Name);
                if (premade != null && !premade.IsCreature)
                    bodies.Add(unlocked[i]);
            }
            return bodies;
        }

        public bool Edit(TroopDesign source)
        {
            if (source?.Troop == null || !ResourceManager.GetTroopTemplate(source.Troop, out Troop body))
                return false;

            TroopDesign design = source.Clone();
            design.IsPremade = false;
            design.IsPlayerDesign = false;
            design.IsAIDesign = false;
            design.Source = null;
            if (!source.IsPlayerDesign)
            {
                design.Name = FreeName(body.Name);
                design.IsDefault = false;
            }
            Body = body;
            Design = design;
            Changed = false;
            Rebuild();
            return true;
        }

        public bool NewDesign(Troop body)
        {
            return body != null && Edit(ResourceManager.PremadeTroopDesign(body.Name));
        }

        public string FreeName(string baseName)
        {
            for (int n = 2; n < 1000; ++n)
            {
                string name = $"{baseName} {n}";
                if (ResourceManager.IsUsableTroopDesignName(name) && !ResourceManager.GetTroopDesign(name, out _))
                    return name;
            }
            return baseName;
        }

        public void SetName(string name)
        {
            if (Design == null || Design.Name == name)
                return;
            Design.Name = name;
            Changed = true;
        }

        public Array<IWeaponTemplate> WeaponsFor()
        {
            var weapons = new Array<IWeaponTemplate>();
            if (Body == null)
                return weapons;
            foreach (IWeaponTemplate w in ResourceManager.GroundWeapons)
            {
                if (Player.CanArm(Body, w))
                    weapons.Add(w);
            }
            weapons.Sort(w => w.GroundCost);
            return weapons;
        }

        public Array<GroundGear> PiecesFor()
        {
            var pieces = new Array<GroundGear>();
            if (Body == null)
                return pieces;
            foreach (GroundGear piece in ResourceManager.AllGroundGear)
            {
                if (Player.CanWear(Body, piece))
                    pieces.Add(piece);
            }
            pieces.Sort(p => p.GroundCost);
            return pieces;
        }

        public bool Fits(LoadoutKind kind, string item)
        {
            if (kind != LoadoutKind.Weapons)
                return ResourceManager.GetGroundGear(item, out GroundGear piece) && piece.Fits(Body);
            return ResourceManager.GetGroundWeapon(item, out IWeaponTemplate w) && ResourceManager.GroundWeaponFits(Body, w);
        }

        public bool Put(LoadoutKind kind, int figure, string item, int slot = 0)
        {
            if (Design == null || figure < 0 || figure >= Figures || !IsSlot(kind, slot) || item == null || !Fits(kind, item))
                return false;
            if (ItemOf(kind, figure, slot) == item)
                return true;
            PutInSlot(kind, figure, item, slot);
            OnChanged();
            return true;
        }

        public bool PutAll(LoadoutKind kind, string item)
        {
            if (Design == null || !IsSlot(kind, 0) || item == null || !Fits(kind, item))
                return false;
            for (int i = 0; i < Figures; ++i)
                PutInSlot(kind, i, item, kind == LoadoutKind.Gear ? GearSlotFor(i, item) : 0);
            OnChanged();
            return true;
        }

        int GearSlotFor(int figure, string item)
        {
            GroundGear piece = ResourceManager.GetGroundGearOrNull(item);
            int empty = -1;
            for (int s = 0; s < GearSlots; ++s)
            {
                string worn = ItemOf(LoadoutKind.Gear, figure, s);
                if (worn == null)
                {
                    if (empty < 0)
                        empty = s;
                }
                else if (worn == item || piece != null && piece.SameGroup(ResourceManager.GetGroundGearOrNull(worn)))
                {
                    return s;
                }
            }
            return empty >= 0 ? empty : 0;
        }

        public bool Remove(LoadoutKind kind, int figure, int slot = 0)
        {
            if (Design == null || kind == LoadoutKind.Weapons && slot == 0 || figure < 0 || figure >= Figures
                || !IsSlot(kind, slot) || ItemOf(kind, figure, slot) == null)
                return false;
            SetItem(kind, figure, null, slot);
            OnChanged();
            return true;
        }

        void SetAllSlots(int figure, LoadoutKind kind, TroopDesign from, int fromFigure)
        {
            for (int s = 0; s < SlotsOf(kind); ++s)
            {
                string item = from == null ? null : kind switch
                {
                    LoadoutKind.Gear => from.GearAt(fromFigure, s),
                    _ => from.WeaponAt(fromFigure, s),
                };
                SetItem(kind, figure, item, s);
            }
        }

        public bool CopyToAll(int figure)
        {
            if (Design == null || figure < 0 || figure >= Figures)
                return false;
            TroopDesign from = Design.Clone();
            bool closesIn = ClosesIn(figure);
            bool backsAway = BacksAway(figure);
            for (int i = 0; i < Figures; ++i)
            {
                SetAllSlots(i, LoadoutKind.Weapons, from, figure);
                SetAllSlots(i, LoadoutKind.Gear, from, figure);
                SetRange(i, closesIn);
                SetBackAway(i, backsAway);
            }
            OnChanged();
            return true;
        }

        public bool Clear(int figure)
        {
            if (Design == null || figure < 0 || figure >= Figures)
                return false;
            TroopDesign standard = ResourceManager.PremadeTroopDesign(Body.Name);
            SetAllSlots(figure, LoadoutKind.Weapons, standard, figure);
            SetAllSlots(figure, LoadoutKind.Gear, standard, figure);
            SetRange(figure, standard?.ClosesIn(figure) ?? true);
            SetBackAway(figure, standard?.BacksAway(figure) ?? true);
            OnChanged();
            return true;
        }

        public bool SetColor(Color? color)
        {
            if (Design == null)
                return false;
            if (Design.SquadColor != color)
            {
                Design.SquadColor = color;
                Changed = true;
            }
            return true;
        }

        public void SetDefault(bool isDefault)
        {
            if (Design == null || Design.IsDefault == isDefault)
                return;
            Design.IsDefault = isDefault;
            Changed = true;
        }

        void OnChanged()
        {
            Changed = true;
            Rebuild();
        }

        void Rebuild()
        {
            ResourceManager.TryCreateTroop(Design, Player, out Troop squad);
            Squad = squad;
            CanBuild = Player.CanBuildTroopDesign(Design);
            CannotMove = ResourceManager.TroopDesignCannotMove(Design);
        }

        public bool IsValid => Design != null && ResourceManager.IsValidTroopDesign(Design, Design.Name);

        public float BodyCost => Body == null ? 0f : ResourceManager.TroopBodyCost(Body.Name) * CostModifier;
        public float Cost => Squad?.ActualCost(Player) ?? 0f;
        public float LoadoutCost => Math.Max(Cost - BodyCost, 0f);
        public float ActualItemCost(IWeaponTemplate weapon) => weapon.GroundCost * CostModifier;
        public float ActualPieceCost(GroundGear piece) => piece.GroundCost * CostModifier;
        float CostModifier => Player.TroopCostModifier;

        public struct TeamStats
        {
            public float Speed;
            public int Armor;
            public int Resist;
            public float Shield;
            public float Healing;
            public float SoftDamagePerSecond;
            public float HardDamagePerSecond;
            public float HitChance;
            public IWeaponTemplate Weapon;
            public float Cost;
        }

        public TeamStats StatsOf(int figure)
        {
            var stats = new TeamStats();
            Troop squad = Squad;
            if (squad?.Units == null || figure < 0 || figure >= Figures)
                return stats;

            TroopUnit first = null;
            int soldiers = 0;
            for (int i = 0; i < squad.Units.Count; ++i)
            {
                if (squad.FigureOf(i) != figure)
                    continue;
                TroopUnit unit = squad.Units[i];
                first ??= unit;
                ++soldiers;
                stats.Healing += Troop.HealRateOf(unit);
                stats.Cost += ItemsCostOf(unit);
            }
            if (first == null)
                return stats;

            stats.Speed = squad.SpeedOf(first);
            stats.Armor = squad.ArmorOf(first);
            stats.Resist = squad.ResistOf(first);
            stats.Shield = squad.ShieldMaxOf(first);
            squad.TeamDamagePerSecond(Player, figure, out stats.SoftDamagePerSecond, out stats.HardDamagePerSecond);
            stats.Weapon = squad.UnitWeapon(first);
            if (stats.Weapon != null)
                stats.HitChance = GroundFight.HitChanceWith(stats.Weapon, Troop.AimOfPieces(first).HitChanceBonus);
            if (Units > 0)
                stats.Cost += BodyCost * soldiers / Units;
            return stats;
        }

        float ItemsCostOf(TroopUnit unit)
        {
            float cost = 0f;
            for (int s = 0; s < unit.WeaponSlots; ++s)
                if (ResourceManager.GetGroundWeapon(unit.WeaponIn(s), out IWeaponTemplate weapon))
                    cost += ActualItemCost(weapon);
            for (int p = 0; p < unit.Pieces; ++p)
                if (Troop.PieceOf(unit, p) is { } piece)
                    cost += ActualPieceCost(piece);
            return cost;
        }

        public bool Save()
        {
            if (Design == null || !ResourceManager.SaveTroopDesign(Design))
                return false;
            Changed = false;
            return true;
        }
    }
}
