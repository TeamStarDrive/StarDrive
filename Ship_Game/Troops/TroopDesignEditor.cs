using System;
using System.Collections.Generic;
using SDUtils;
using Ship_Game.Gameplay;
using Color = Microsoft.Xna.Framework.Color;

namespace Ship_Game
{
    public sealed class TroopDesignEditor
    {
        public readonly Empire Player;
        public TroopDesign Design { get; private set; }
        public Troop Body { get; private set; }
        public Troop Squad { get; private set; }
        public int SelectedUnit { get; private set; }
        public int SelectedMount { get; private set; }
        public bool Changed { get; private set; }

        public TroopDesignEditor(Empire player)
        {
            Player = player;
        }

        public int Units => Body?.SquadSize ?? 0;
        public int Mounts => Body?.MountsPerUnit ?? 0;
        public string[] WeaponsOfSelectedUnit => Design?.Weapons[SelectedUnit] ?? Empty<string>.Array;
        public bool CanBuild { get; private set; }
        string[] UnitLabels = Empty<string>.Array;

        public string UnitLabel(int unit) => unit < UnitLabels.Length ? UnitLabels[unit] : "";

        public Array<Troop> Bodies()
        {
            var bodies = new Array<Troop>();
            IReadOnlyList<Troop> unlocked = Player.GetUnlockedTroops();
            for (int i = 0; i < unlocked.Count; ++i)
            {
                TroopDesign premade = ResourceManager.PremadeTroopDesign(unlocked[i].Name);
                if (premade != null && !IsCreature(premade))
                    bodies.Add(unlocked[i]);
            }
            return bodies;
        }

        static bool IsCreature(TroopDesign premade)
            => ResourceManager.GetGroundWeapon(premade.WeaponOfUnit(0), out IWeaponTemplate w) && w.GroundMount == GroundMount.Creature;

        public bool Edit(TroopDesign source)
        {
            if (source?.Troop == null || !ResourceManager.GetTroopTemplate(source.Troop, out Troop body))
                return false;

            TroopDesign design = source.Clone();
            design.IsPremade = false;
            design.IsPlayerDesign = false;
            design.Source = null;
            if (!source.IsPlayerDesign)
            {
                design.Name = FreeName(body.Name);
                design.IsDefault = false;
            }
            Body = body;
            Design = design;
            ExpandUnits();
            SelectedUnit = 0;
            SelectedMount = 0;
            Changed = false;
            Rebuild();
            return true;
        }

        public bool NewDesign(Troop body)
        {
            return body != null && Edit(ResourceManager.PremadeTroopDesign(body.Name));
        }

        void ExpandUnits()
        {
            var units = new string[Units][];
            for (int i = 0; i < units.Length; ++i)
            {
                string[] weapons = Design.WeaponsOfUnit(i);
                int mounts = Math.Min(weapons.Length, Mounts);
                units[i] = new string[mounts];
                Array.Copy(weapons, units[i], mounts);
            }
            Design.Weapons = units;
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

        public void SelectUnit(int unit)
        {
            if (unit < 0 || unit >= Units)
                return;
            SelectedUnit = unit;
            SelectedMount = Math.Min(SelectedMount, WeaponsOfSelectedUnit.Length);
            SelectedMount = Math.Min(SelectedMount, Mounts - 1);
        }

        public void SelectMount(int mount)
        {
            if (mount < 0 || mount >= Mounts)
                return;
            SelectedMount = Math.Min(mount, WeaponsOfSelectedUnit.Length);
        }

        public Array<IWeaponTemplate> WeaponsFor(int mount)
        {
            var weapons = new Array<IWeaponTemplate>();
            if (Body == null)
                return weapons;
            foreach (IWeaponTemplate w in ResourceManager.GroundWeapons)
            {
                if (w.DamageAmount > 0f && w.HitChance > 0f && w.GroundMount != GroundMount.Creature
                    && ResourceManager.GroundWeaponFits(Body, mount, w)
                    && Player.IsGroundWeaponAvailableForDesigns(w.UID))
                {
                    weapons.Add(w);
                }
            }
            weapons.Sort(w => w.GroundCost);
            return weapons;
        }

        public bool Put(IWeaponTemplate weapon)
        {
            if (Design == null || weapon == null || !ResourceManager.GroundWeaponFits(Body, SelectedMount, weapon))
                return false;

            string[] weapons = WeaponsOfSelectedUnit;
            if (SelectedMount < weapons.Length)
            {
                weapons[SelectedMount] = weapon.UID;
            }
            else
            {
                var more = new string[weapons.Length + 1];
                Array.Copy(weapons, more, weapons.Length);
                more[weapons.Length] = weapon.UID;
                Design.Weapons[SelectedUnit] = more;
            }
            OnChanged();
            return true;
        }

        public bool ClearMount(int mount)
        {
            string[] weapons = WeaponsOfSelectedUnit;
            if (mount <= 0 || mount >= weapons.Length)
                return false;

            var fewer = new string[weapons.Length - 1];
            Array.Copy(weapons, fewer, mount);
            Array.Copy(weapons, mount + 1, fewer, mount, weapons.Length - mount - 1);
            Design.Weapons[SelectedUnit] = fewer;
            SelectedMount = Math.Min(SelectedMount, fewer.Length);
            OnChanged();
            return true;
        }

        public void ClearUnit()
        {
            if (Design == null)
                return;
            TroopDesign premade = ResourceManager.PremadeTroopDesign(Body.Name);
            string[] standard = premade?.WeaponsOfUnit(SelectedUnit) ?? Empty<string>.Array;
            int mounts = Math.Min(standard.Length, Mounts);
            var weapons = new string[mounts];
            Array.Copy(standard, weapons, mounts);
            Design.Weapons[SelectedUnit] = weapons;
            SelectedMount = 0;
            OnChanged();
        }

        public void CopyToAllUnits()
        {
            if (Design == null)
                return;
            string[] weapons = WeaponsOfSelectedUnit;
            for (int i = 0; i < Units; ++i)
                if (i != SelectedUnit)
                    Design.Weapons[i] = (string[])weapons.Clone();
            OnChanged();
        }

        public void SetColor(Color? color)
        {
            if (Design == null || Design.Color == color)
                return;
            Design.Color = color;
            Changed = true;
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
            UnitLabels = new string[Units];
            var names = new Array<string>();
            for (int i = 0; i < UnitLabels.Length; ++i)
            {
                names.Clear();
                string[] weapons = Design.Weapons[i];
                for (int m = 0; m < weapons.Length; ++m)
                    names.Add(ResourceManager.GetGroundWeapon(weapons[m], out IWeaponTemplate w) ? WeaponTemplate.GroundDisplayName(w) : weapons[m]);
                UnitLabels[i] = string.Join(" + ", names);
            }
        }

        public bool IsValid => Design != null && ResourceManager.IsValidTroopDesign(Design, Design.Name);

        public float BodyCost => Body == null ? 0f : ResourceManager.TroopBodyCost(Body.Name) * CostModifier;
        public float Cost => Squad?.ActualCost(Player) ?? 0f;
        public float LoadoutCost => Math.Max(Cost - BodyCost, 0f);
        public float ActualItemCost(IWeaponTemplate weapon) => weapon.GroundCost * CostModifier;
        float CostModifier => (1 + Player.DifficultyModifiers.TroopCostMod) * Player.Universe.ProductionPace;

        public bool Save()
        {
            if (Design == null || !ResourceManager.SaveTroopDesign(Design))
                return false;
            Changed = false;
            return true;
        }
    }
}
