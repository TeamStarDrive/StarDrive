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

        public LoadoutShare[] Pieces(LoadoutKind kind)
        {
            if (Design == null)
                return Empty<LoadoutShare>.Array;
            return kind switch
            {
                LoadoutKind.Armor => Design.Armor,
                LoadoutKind.Gear => Design.Gear,
                _ => Design.Weapons,
            };
        }

        void SetPieces(LoadoutKind kind, LoadoutShare[] pieces)
        {
            switch (kind)
            {
                case LoadoutKind.Armor: Design.Armor = pieces; break;
                case LoadoutKind.Gear: Design.Gear = pieces; break;
                default: Design.Weapons = pieces; break;
            }
            OnChanged();
        }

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
            => premade.Weapons.Length > 0 && ResourceManager.GetGroundWeapon(premade.Weapons[0].Item, out IWeaponTemplate w)
                                          && w.GroundMount == GroundMount.Creature;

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
                if (w.DamageAmount > 0f && w.HitChance > 0f && w.GroundMount != GroundMount.Creature
                    && ResourceManager.GroundWeaponFits(Body, w)
                    && Player.IsGroundWeaponAvailableForDesigns(w.UID))
                {
                    weapons.Add(w);
                }
            }
            weapons.Sort(w => w.GroundCost);
            return weapons;
        }

        bool Fits(LoadoutKind kind, string item)
        {
            if (kind != LoadoutKind.Weapons)
                return false;
            return ResourceManager.GetGroundWeapon(item, out IWeaponTemplate w) && w.GroundMount != GroundMount.Creature
                && ResourceManager.GroundWeaponFits(Body, w);
        }

        public bool Put(LoadoutKind kind, int slot, string item)
        {
            if (Design == null || item == null || !Fits(kind, item))
                return false;
            LoadoutShare[] pieces = Pieces(kind);
            for (int i = 0; i < pieces.Length; ++i)
                if (pieces[i].Item == item)
                    return false;

            if (slot >= 0 && slot < pieces.Length)
            {
                var replaced = (LoadoutShare[])pieces.Clone();
                replaced[slot] = new LoadoutShare(item, pieces[slot].Percent);
                SetPieces(kind, replaced);
                return true;
            }
            if (pieces.Length >= TroopDesign.MaxPieces)
                return false;

            var added = new LoadoutShare[pieces.Length + 1];
            int[] equal = TroopDesign.SnapShares(new float[added.Length]);
            for (int i = 0; i < pieces.Length; ++i)
                added[i] = new LoadoutShare(pieces[i].Item, equal[i]);
            added[pieces.Length] = new LoadoutShare(item, equal[pieces.Length]);
            SetPieces(kind, added);
            return true;
        }

        public bool Add(LoadoutKind kind, string item) => Put(kind, -1, item);

        public bool Remove(LoadoutKind kind, int slot)
        {
            LoadoutShare[] pieces = Pieces(kind);
            if (Design == null || slot < 0 || slot >= pieces.Length || kind == LoadoutKind.Weapons && pieces.Length == 1)
                return false;

            var weights = new float[pieces.Length - 1];
            var left = new LoadoutShare[pieces.Length - 1];
            for (int i = 0, k = 0; i < pieces.Length; ++i)
            {
                if (i == slot)
                    continue;
                left[k] = pieces[i];
                weights[k++] = pieces[i].Percent;
            }
            int[] percents = TroopDesign.SnapShares(weights);
            for (int i = 0; i < left.Length; ++i)
                left[i] = new LoadoutShare(left[i].Item, percents[i]);
            SetPieces(kind, left);
            return true;
        }

        public bool SetShares(LoadoutKind kind, int[] percents)
        {
            LoadoutShare[] pieces = Pieces(kind);
            if (Design == null || percents.Length != pieces.Length)
                return false;
            int total = 0;
            bool same = true;
            for (int i = 0; i < percents.Length; ++i)
            {
                if (percents[i] <= 0 || percents[i] % TroopDesign.ShareStep != 0)
                    return false;
                total += percents[i];
                same &= percents[i] == pieces[i].Percent;
            }
            if (total != 100)
                return false;
            if (same)
                return true;
            var shared = new LoadoutShare[pieces.Length];
            for (int i = 0; i < pieces.Length; ++i)
                shared[i] = new LoadoutShare(pieces[i].Item, percents[i]);
            SetPieces(kind, shared);
            return true;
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
        }

        public bool IsValid => Design != null && ResourceManager.IsValidTroopDesign(Design, Design.Name);

        public float BodyCost => Body == null ? 0f : ResourceManager.TroopBodyCost(Body.Name) * CostModifier;
        public float Cost => Squad?.ActualCost(Player) ?? 0f;
        public float LoadoutCost => Math.Max(Cost - BodyCost, 0f);
        public float ActualItemCost(IWeaponTemplate weapon) => weapon.GroundCost * Mounts * CostModifier;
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
