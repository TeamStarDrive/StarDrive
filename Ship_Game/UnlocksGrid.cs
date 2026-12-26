using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using SDGraphics;
using SDUtils;
using Ship_Game.Ships;
using Ship_Game.Gameplay;
using Ship_Game.GameScreens.Armory;
using Vector2 = SDGraphics.Vector2;
using Rectangle = SDGraphics.Rectangle;

namespace Ship_Game
{
    public enum UnlockType
    {
        ShipModule,
        Troop,
        Building,
        Hull,
        Advance, // BONUS
        GroundWeapon,
        GroundGear,
    }

    public sealed class UnlockItem
    {
        public UnlockType Type;
        public ShipModule module;
        public Troop troop;
        public Building building;
        public ShipHull hull;
        public IWeaponTemplate groundWeapon;
        public GroundGear groundGear;
        public Troop carrier;

        public string Title;
        public string Description;
        public SubTexture Icon;
        public bool IconIsPicture;

        public UnlockItem(string tech, in Technology.UnlockedMod unlockedMod)
        {
            // Allow NULL, so we can display error icon
            if (!ResourceManager.GetModuleTemplate(unlockedMod.ModuleUID, out ShipModule template))
                Log.Warning(ConsoleColor.Red, $"Tech={tech} unlock module={unlockedMod.ModuleUID} missing");

            Type = UnlockType.ShipModule;
            module = template;
            Title = template?.NameText.Text ?? unlockedMod.ModuleUID;
            Description = template?.DescriptionText.Text ?? "Module: " + unlockedMod.ModuleUID;
            Icon = template?.ModuleTexture ?? ResourceManager.InvalidTexture;
        }

        public UnlockItem(string tech, in Technology.UnlockedTroop unlockedTroop)
        {
            // Allow NULL, so we can display error icon
            if (!ResourceManager.GetTroopTemplate(unlockedTroop.Name, out Troop troopTemplate))
                Log.Warning(ConsoleColor.Red, $"Tech={tech} unlock troop={unlockedTroop.Name} missing");

            Type = UnlockType.Troop;
            troop = troopTemplate;
            Title = unlockedTroop.Name;
            Description = unlockedTroop.Name;
            Icon = troopTemplate?.IconTexture ?? ResourceManager.InvalidTexture;
        }

        public UnlockItem(string tech, Empire player, in Technology.UnlockedGroundWeapon unlockedWeapon)
        {
            if (!ResourceManager.GetGroundWeapon(unlockedWeapon.Name, out IWeaponTemplate weapon))
                Log.Warning(ConsoleColor.Red, $"Tech={tech} unlock ground weapon={unlockedWeapon.Name} missing");

            Type = UnlockType.GroundWeapon;
            groundWeapon = weapon;
            Title = weapon != null ? WeaponTemplate.GroundDisplayName(weapon) : unlockedWeapon.Name;
            Description = weapon != null ? GroundWeaponStats(weapon) : unlockedWeapon.Name;
            carrier = weapon != null && (weapon.GroundMount & GroundMount.Infantry) == 0
                ? VehicleOf(unlockedWeapon.Type, player) ?? SoldierOf(unlockedWeapon.Type, player)
                : SoldierOf(unlockedWeapon.Type, player);
            SubTexture picture = ArmoryScreen.PictureOf(weapon);
            IconIsPicture = picture != null;
            Icon = picture ?? (weapon != null ? carrier?.IconTexture ?? ResourceManager.InvalidTexture : ResourceManager.InvalidTexture);
        }

        public UnlockItem(string tech, Empire player, in Technology.UnlockedGroundGear unlockedGear)
        {
            if (!ResourceManager.GetGroundGear(unlockedGear.Name, out GroundGear piece))
                Log.Warning(ConsoleColor.Red, $"Tech={tech} unlock ground gear={unlockedGear.Name} missing");

            Type = UnlockType.GroundGear;
            groundGear = piece;
            Title = piece != null ? piece.DisplayName : unlockedGear.Name;
            Description = piece != null ? GroundGearStats(piece) : unlockedGear.Name;
            carrier = piece != null && (piece.GroundMount & GroundMount.Infantry) == 0
                ? VehicleOf(unlockedGear.Type, player) ?? SoldierOf(unlockedGear.Type, player)
                : SoldierOf(unlockedGear.Type, player);
            SubTexture picture = piece?.PictureTexture;
            IconIsPicture = picture != null;
            Icon = picture ?? (piece != null ? carrier?.IconTexture ?? ResourceManager.InvalidTexture : ResourceManager.InvalidTexture);
        }

        public RectF FitIcon(in RectF box)
        {
            if (!IconIsPicture)
                return box;
            float fit = Math.Min(box.W / Icon.Width, box.H / Icon.Height);
            float w = (float)Math.Floor(Icon.Width * fit);
            float h = (float)Math.Floor(Icon.Height * fit);
            return new RectF((float)Math.Floor(box.CenterX - w / 2f), (float)Math.Floor(box.CenterY - h / 2f), w, h);
        }

        public static string GroundGearStats(GroundGear piece)
        {
            string text = "";
            void Sentence(GameText format, params object[] values)
                => text += (text.Length > 0 ? " " : "") + string.Format(Localizer.Token(format), values);
            if (piece.Armor > 0)
                Sentence(GameText.GroundArmorStats, piece.Armor);
            if (piece.APResist > 0)
                Sentence(GameText.GroundResistStats, piece.APResist);
            if (piece.ShieldPowerMax > 0f)
            {
                Sentence(GameText.GroundGearShield, piece.ShieldPowerMax.String(1));
                if (piece.ShieldRechargeRate > 0f)
                    Sentence(GameText.GroundGearShieldRecharge, piece.ShieldRechargeRate.String(1), piece.ShieldRechargeDelay.String(1));
                if (piece.ShieldRechargeCombatRate > 0f)
                    Sentence(GameText.GroundGearShieldCombat, piece.ShieldRechargeCombatRate.String(1));
            }
            if (piece.HealPerSecond > 0f)
                Sentence(GameText.GroundGearHeals, piece.HealPerSecond.String(2));
            if (piece.HitChanceBonus > 0f)
                Sentence(GameText.GroundGearHitChance, (piece.HitChanceBonus * 100f).String(0));
            if (piece.Stabilized)
                Sentence(GameText.GroundGearStabilized);
            string speed = SpeedSentence(piece.GroundSpeed) + AirborneSpeedSentence(piece.GroundSpeed, piece.AirborneSpeed);
            if (speed.Length > 0)
                text += (text.Length > 0 ? " " : "") + speed.Trim();
            return text;
        }

        static string SpeedSentence(float speed)
        {
            if (speed < 0f)
                return string.Format(Localizer.Token(GameText.GroundGearSlows), (-speed).String(2));
            return speed > 0f ? string.Format(Localizer.Token(GameText.GroundGearSpeedsUp), speed.String(2)) : "";
        }

        static string AirborneSpeedSentence(float ground, float airborne)
        {
            if (float.IsNaN(airborne) || airborne == ground)
                return "";
            if (airborne < 0f)
                return " " + string.Format(Localizer.Token(GameText.GroundAirborneSlows), (-airborne).String(2));
            return " " + (airborne > 0f ? string.Format(Localizer.Token(GameText.GroundAirborneSpeedsUp), airborne.String(2))
                                         : Localizer.Token(GameText.GroundAirborneSameSpeed));
        }

        public static string GroundWeaponStats(IWeaponTemplate weapon)
        {
            int shots = WeaponTemplate.GroundShotsPerFiring(weapon);
            string every = WeaponTemplate.GroundFiringCycle(weapon).String(2);
            string stats = weapon.IsBeam
                ? string.Format(Localizer.Token(GameText.GroundWeaponBeamStats), WeaponTemplate.GroundDamageText(weapon),
                                weapon.BeamDuration.String(2), every, WeaponTemplate.GroundRangeText(weapon))
                : shots > 1
                ? string.Format(Localizer.Token(GameText.GroundWeaponSalvoStats), WeaponTemplate.GroundDamageText(weapon), shots,
                                every, WeaponTemplate.GroundRangeText(weapon))
                : string.Format(Localizer.Token(GameText.GroundWeaponStats), WeaponTemplate.GroundDamageText(weapon), every,
                                WeaponTemplate.GroundRangeText(weapon));
            GameText aims = weapon.GroundTarget switch
            {
                GroundTarget.Units     => GameText.GroundWeaponAimsAtTroopsFirst,
                GroundTarget.Buildings => GameText.GroundWeaponAimsAtBuildingsFirst,
                _                      => GameText.GroundWeaponAimsAtEither,
            };
            if (weapon.GroundArmorPiercing > 0)
                stats += " " + string.Format(Localizer.Token(GameText.GroundWeaponPiercesArmor), weapon.GroundArmorPiercing);
            if (weapon.ShieldPenChance > 0f)
                stats += " " + string.Format(Localizer.Token(GameText.GroundWeaponShieldPen), Math.Min(weapon.ShieldPenChance, 100f).String(0));
            if (GroundFight.Bursts(weapon))
                stats += " " + string.Format(Localizer.Token(GameText.GroundWeaponBursts), weapon.ExplosionRadius.String());
            string speed = SpeedSentence(weapon.GroundSpeed) + AirborneSpeedSentence(weapon.GroundSpeed, weapon.AirborneSpeed);
            if (speed.Length > 0)
                stats += " " + speed.Trim();
            if (weapon.Hits != GroundMount.Any)
                stats += " " + string.Format(Localizer.Token(GameText.GroundWeaponHits), ArmoryScreen.GroundKindsText(weapon.Hits));
            return stats + " " + Localizer.Token(aims);
        }

        public static Troop SoldierOf(string unlockType, Empire player) => CheapestTroopOf(unlockType, player, vehicle: false);
        public static Troop VehicleOf(string unlockType, Empire player) => CheapestTroopOf(unlockType, player, vehicle: true);

        static Troop CheapestTroopOf(string unlockType, Empire player, bool vehicle)
        {
            string race = unlockType == null || unlockType == "ALL" ? player.data.Traits.ShipType : unlockType;
            Troop soldier = null, anyRace = null;
            float soldierCost = float.MaxValue, anyRaceCost = float.MaxValue;
            foreach (Technology tech in ResourceManager.TechsList)
            {
                if (tech.Secret)
                    continue;
                for (int i = 0; i < tech.TroopsUnlocked.Count; ++i)
                {
                    string type = tech.TroopsUnlocked[i].Type;
                    bool ofRace = type == race;
                    bool forAll = type == null || type == "ALL";
                    if (ofRace ? tech.Cost >= soldierCost : !forAll || tech.Cost >= anyRaceCost)
                        continue;
                    if (!ResourceManager.GetTroopTemplate(tech.TroopsUnlocked[i].Name, out Troop troop) || troop.IsVehicle != vehicle)
                        continue;
                    if (ofRace)
                    {
                        soldier = troop;
                        soldierCost = tech.Cost;
                    }
                    else
                    {
                        anyRace = troop;
                        anyRaceCost = tech.Cost;
                    }
                }
            }
            return soldier ?? anyRace;
        }

        public UnlockItem(string tech, Empire player, in Technology.UnlockedHull unlockedHull)
        {
            // Allow NULL, so we can display error icon
            if (!ResourceManager.Hull(unlockedHull.Name, out ShipHull hullData))
                Log.Warning(ConsoleColor.Red, $"Tech={tech} unlock hull={unlockedHull.Name} missing");
            
            Type = UnlockType.Hull;
            hull = hullData;
            Title = hullData?.VisibleName ?? unlockedHull.Name;
            Description = Localizer.Token(GameText.UnlocksANewHullType) + " " +
                          (hullData != null ? Localizer.GetRole(hullData.Role, player) + $" ({hullData.HullSlots.Length} slots)"
                                            : "Hull: " + unlockedHull.Name);
            if (hullData.IsShipyard)
                Description += $"\n{Localizer.Token(GameText.ShipyardHullNotEditible)}";
            Icon = hullData?.Icon ?? ResourceManager.InvalidTexture;
        }

        public UnlockItem(string tech, in Technology.UnlockedBuilding unlockedBuilding)
        {
            // Allow NULL, so we can display error icon
            if (!ResourceManager.GetBuilding(unlockedBuilding.Name, out Building b))
                Log.Warning(ConsoleColor.Red, $"Tech={tech} unlock building={unlockedBuilding.Name} missing");

            Type = UnlockType.Building;
            building = b;
            Title = b?.TranslatedName.Text ?? unlockedBuilding.Name;
            Description = b?.DescriptionText.Text ?? "Building: " + unlockedBuilding.Name;
            Icon = b?.IconTex64 ?? ResourceManager.InvalidTexture;
        }

        public UnlockItem(string tech, in Technology.UnlockedBonus unlockedBonus)
        {
            Type = UnlockType.Advance;
            Title = unlockedBonus.Name;
            Description = Localizer.Token(unlockedBonus.BonusIndex);
            Icon = ResourceManager.Texture("TechIcons/star");
        }

        public int ModW => module?.XSize ?? 1;
        public int ModH => module?.YSize ?? 1;

        public RectF GetModuleRect(float x, float y, float fillW, float fillH)
        {
            float modW = ModW;
            float modH = ModH;
            float w = fillW;
            float h = fillH;

            if (modH > modW)
                w = (float)Math.Floor(modW / modH * fillH);
            else if (modW > modH)
                h = (float)Math.Floor(modH / modW * fillW);

            RectF r;
            r.X = (float)Math.Floor(x + (fillW / 2) - (w / 2));
            r.Y = (float)Math.Floor(y + (fillH / 2) - (h / 2));
            r.W = w;
            r.H = h;
            return r;
        }

        public static Array<UnlockItem> CreateUnlocksList(Technology tech, Empire player, int maxUnlocks = int.MaxValue)
        {
            bool IsValidTypeForPlayer(string type)
            {
                return type == null
                    || type == "ALL"
                    || type == player.data.Traits.ShipType
                    || player.GetTechEntry(tech.UID).WasAcquiredFrom.Contains(type);
            }

            var unlocks = new Array<UnlockItem>();
            
            // NOTE: The order here is important
            foreach (Technology.UnlockedHull hull in tech.HullsUnlocked)
            {
                if (unlocks.Count >= maxUnlocks) break;
                if (IsValidTypeForPlayer(hull.ShipType))
                    unlocks.Add(new UnlockItem(tech.UID, player, hull));
            }
            foreach (Technology.UnlockedMod module in tech.ModulesUnlocked)
            {
                if (unlocks.Count >= maxUnlocks) break;
                if (IsValidTypeForPlayer(module.Type))
                    unlocks.Add(new UnlockItem(tech.UID, module));
            }
            foreach (Technology.UnlockedTroop troop in tech.TroopsUnlocked)
            {
                if (unlocks.Count >= maxUnlocks) break;
                if (IsValidTypeForPlayer(troop.Type))
                    unlocks.Add(new UnlockItem(tech.UID, troop));
            }
            foreach (Technology.UnlockedBuilding building in tech.BuildingsUnlocked)
            {
                if (unlocks.Count >= maxUnlocks) break;
                if (IsValidTypeForPlayer(building.Type))
                    unlocks.Add(new UnlockItem(tech.UID, building));
            }
            foreach (Technology.UnlockedBonus bonus in tech.BonusUnlocked)
            {
                if (unlocks.Count >= maxUnlocks) break;
                if (IsValidTypeForPlayer(bonus.Type))
                    unlocks.Add(new UnlockItem(tech.UID, bonus));
            }
            foreach (Technology.UnlockedGroundWeapon weapon in tech.GroundWeaponsUnlocked)
            {
                if (unlocks.Count >= maxUnlocks) break;
                if (IsValidTypeForPlayer(weapon.Type))
                    unlocks.Add(new UnlockItem(tech.UID, player, weapon));
            }
            foreach (Technology.UnlockedGroundGear gear in tech.GroundGearUnlocked)
            {
                if (unlocks.Count >= maxUnlocks) break;
                if (IsValidTypeForPlayer(gear.Type))
                    unlocks.Add(new UnlockItem(tech.UID, player, gear));
            }

            return unlocks;
        }
    }

    /// <summary>
    /// This is the tiny grid right next to a technology
    /// to preview 
    /// </summary>
    public sealed class UnlocksGrid
    {
        public struct GridItem
        {
            public UnlockItem Item;
            public RectF Rect;
            public Vector2 Pos => Rect.Pos;
        }

        public Array<GridItem> GridOfUnlocks = new Array<GridItem>();

        public UnlocksGrid(IEnumerable<UnlockItem> unlocks, RectF r)
        {
            int x = 0;
            int y = 0;
            foreach (UnlockItem item in unlocks)
            {
                GridOfUnlocks.Add(new GridItem
                {
                    Item = item, Rect = new(r.X + 32 * x, r.Y + 32 * y, 32, 32),
                });
                if (++y == 2)
                {
                    y = 0;
                    x++;
                }
            }
        }

        public void Draw(SpriteBatch batch)
        {
            foreach (GridItem gi in GridOfUnlocks)
            {
                UnlockItem unlock = gi.Item;
                if (unlock.Type == UnlockType.ShipModule)
                    batch.Draw(unlock.Icon, unlock.GetModuleRect(gi.Rect.X, gi.Rect.Y, gi.Rect.W, gi.Rect.H), Color.White);
                else if (unlock.IconIsPicture)
                    batch.Draw(unlock.Icon, unlock.FitIcon(gi.Rect), Color.White);
                else
                    batch.Draw(unlock.Icon, (Rectangle)gi.Rect, Color.White);
            }
        }
    }
}