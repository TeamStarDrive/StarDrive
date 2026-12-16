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
        Armor,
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

        public TroopDesignEditor(Empire player)
        {
            Player = player;
        }

        public int Units => Body?.SquadSize ?? 0;
        public int Mounts => Body?.MountsPerUnit ?? 0;
        public int Figures => Body?.Figures ?? 0;
        public int TeamSize => Body?.TeamSize ?? 0;

        public string ItemOf(LoadoutKind kind, int figure)
        {
            if (Design == null)
                return null;
            return kind switch
            {
                LoadoutKind.Armor => Design.ArmorOf(figure),
                LoadoutKind.Gear => Design.GearOf(figure),
                _ => Design.WeaponOf(figure),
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

        void SetItem(LoadoutKind kind, int figure, string item)
        {
            var items = new string[Figures];
            for (int i = 0; i < items.Length; ++i)
                items[i] = ItemOf(kind, i) ?? "";
            items[figure] = item ?? "";
            switch (kind)
            {
                case LoadoutKind.Armor: Design.Armor = items; break;
                case LoadoutKind.Gear: Design.Gear = items; break;
                default: Design.Weapons = items; break;
            }
        }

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

        public Array<GroundGear> PiecesFor(GearSlot slot)
        {
            var pieces = new Array<GroundGear>();
            if (Body == null)
                return pieces;
            foreach (GroundGear piece in ResourceManager.AllGroundGear)
            {
                if (Player.CanWear(Body, piece, slot))
                    pieces.Add(piece);
            }
            pieces.Sort(p => p.GroundCost);
            return pieces;
        }

        bool Fits(LoadoutKind kind, string item)
        {
            if (kind != LoadoutKind.Weapons)
            {
                GearSlot slot = kind == LoadoutKind.Armor ? GearSlot.Armor : GearSlot.Equipment;
                return ResourceManager.GetGroundGear(item, out GroundGear piece) && piece.Slot == slot && piece.Fits(Body);
            }
            return ResourceManager.GetGroundWeapon(item, out IWeaponTemplate w) && w.GroundMount != GroundMount.Creature
                && ResourceManager.GroundWeaponFits(Body, w);
        }

        public bool Put(LoadoutKind kind, int figure, string item)
        {
            if (Design == null || figure < 0 || figure >= Figures || item == null || !Fits(kind, item))
                return false;
            if (ItemOf(kind, figure) == item)
                return true;
            SetItem(kind, figure, item);
            OnChanged();
            return true;
        }

        public bool PutAll(LoadoutKind kind, string item)
        {
            if (Design == null || item == null || !Fits(kind, item))
                return false;
            for (int i = 0; i < Figures; ++i)
                SetItem(kind, i, item);
            OnChanged();
            return true;
        }

        public bool Remove(LoadoutKind kind, int figure)
        {
            if (Design == null || kind == LoadoutKind.Weapons || figure < 0 || figure >= Figures || ItemOf(kind, figure) == null)
                return false;
            SetItem(kind, figure, null);
            OnChanged();
            return true;
        }

        public bool CopyToAll(int figure)
        {
            if (Design == null || figure < 0 || figure >= Figures)
                return false;
            string weapon = ItemOf(LoadoutKind.Weapons, figure);
            string armor = ItemOf(LoadoutKind.Armor, figure);
            string gear = ItemOf(LoadoutKind.Gear, figure);
            bool closesIn = ClosesIn(figure);
            Color? color = Design.ColorOf(figure);
            for (int i = 0; i < Figures; ++i)
            {
                SetItem(LoadoutKind.Weapons, i, weapon);
                SetItem(LoadoutKind.Armor, i, armor);
                SetItem(LoadoutKind.Gear, i, gear);
                SetRange(i, closesIn);
                SetTeamColor(i, color);
            }
            OnChanged();
            return true;
        }

        public bool Clear(int figure)
        {
            if (Design == null || figure < 0 || figure >= Figures)
                return false;
            TroopDesign standard = ResourceManager.PremadeTroopDesign(Body.Name);
            SetItem(LoadoutKind.Weapons, figure, standard?.WeaponOf(figure));
            SetItem(LoadoutKind.Armor, figure, standard?.ArmorOf(figure));
            SetItem(LoadoutKind.Gear, figure, standard?.GearOf(figure));
            SetRange(figure, standard?.ClosesIn(figure) ?? true);
            SetTeamColor(figure, null);
            OnChanged();
            return true;
        }

        void SetTeamColor(int figure, Color? color)
        {
            var colors = new Color?[Figures];
            for (int i = 0; i < colors.Length; ++i)
                colors[i] = Design.ColorOf(i);
            colors[figure] = color;
            Design.Colors = colors;
        }

        public bool SetColor(int figure, Color? color)
        {
            if (Design == null || figure < 0 || figure >= Figures)
                return false;
            if (Design.ColorOf(figure) != color)
            {
                SetTeamColor(figure, color);
                Changed = true;
            }
            return true;
        }

        public bool SetAllColors(Color? color)
        {
            if (Design == null)
                return false;
            for (int i = 0; i < Figures; ++i)
                SetColor(i, color);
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
        }

        public bool IsValid => Design != null && ResourceManager.IsValidTroopDesign(Design, Design.Name);

        public float BodyCost => Body == null ? 0f : ResourceManager.TroopBodyCost(Body.Name) * CostModifier;
        public float Cost => Squad?.ActualCost(Player) ?? 0f;
        public float LoadoutCost => Math.Max(Cost - BodyCost, 0f);
        public float ActualItemCost(IWeaponTemplate weapon) => weapon.GroundCost * Mounts * (Body?.SoldierShare ?? 1f) * CostModifier;
        public float ActualPieceCost(GroundGear piece) => piece.GroundCost * (Body?.SoldierShare ?? 1f) * CostModifier;
        float CostModifier => Player.TroopCostModifier;

        public bool Save()
        {
            if (Design == null || !ResourceManager.SaveTroopDesign(Design))
                return false;
            Changed = false;
            return true;
        }
    }
}
