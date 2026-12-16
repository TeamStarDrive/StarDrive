using System;
using System.IO;
using System.Text;
using SDUtils;
using Ship_Game.Data;
using Ship_Game.Gameplay;
using Color = Microsoft.Xna.Framework.Color;

namespace Ship_Game
{
    public sealed class TroopDesign
    {
        public const int Version = 4;
        const string ByteOrderMark = "\u00EF\u00BB\u00BF";
        const string NoItem = "-";
        const string CloseRange = "Close";
        public const string MaxRange = "Max";

        public string Name;
        public string Troop;
        public string ModName = "";
        public string[] Weapons = Empty<string>.Array;
        public string[] Armor = Empty<string>.Array;
        public string[] Gear = Empty<string>.Array;
        public string[] Ranges = Empty<string>.Array;
        public Color?[] Colors = Empty<Color?>.Array;
        public static readonly Color OwnersColor = Color.Transparent;
        const string OwnersColorText = "Empire";
        public bool Obsolete;
        public bool IsDefault;
        public bool IsPremade;
        public bool IsPlayerDesign;
        public bool IsAIDesign;
        public bool IsAutomatic;
        public FileInfo Source;

        public TroopDesign Clone()
        {
            var copy = (TroopDesign)MemberwiseClone();
            copy.Weapons = (string[])Weapons.Clone();
            copy.Armor = (string[])Armor.Clone();
            copy.Gear = (string[])Gear.Clone();
            copy.Ranges = (string[])Ranges.Clone();
            copy.Colors = (Color?[])Colors.Clone();
            return copy;
        }

        public static string ItemOf(string[] items, int figure)
        {
            if (items.Length == 0)
                return null;
            string item = items[Math.Clamp(figure, 0, items.Length - 1)];
            return item.IsEmpty() ? null : item;
        }

        public string WeaponOf(int figure) => ItemOf(Weapons, figure);
        public string ArmorOf(int figure) => ItemOf(Armor, figure);
        public string GearOf(int figure) => ItemOf(Gear, figure);
        public bool ClosesIn(int figure) => ItemOf(Ranges, figure) != MaxRange;
        public Color? ColorOf(int figure) => Colors.Length == 0 ? null : Colors[Math.Clamp(figure, 0, Colors.Length - 1)];

        public bool IsValidForCurrentMod
            => GlobalStats.IsShipValidForCurrentMod(ModName == FileText(GlobalStats.ModName) ? GlobalStats.ModName : ModName);

        public static string FileText(string text) => Encoding.Latin1.GetString(Encoding.Latin1.GetBytes(text ?? "")).Trim();

        public bool IsCreature
            => ResourceManager.GetGroundWeapon(WeaponOf(0), out IWeaponTemplate w) && w.GroundMount == GroundMount.Creature;
        public static bool IsRange(string value) => value.IsEmpty() || value == MaxRange;

        public bool Carries(string weapon)
        {
            for (int i = 0; i < Weapons.Length; ++i)
                if (Weapons[i] == weapon)
                    return true;
            return false;
        }

        public bool Uses(string item)
        {
            if (item.IsEmpty())
                return false;
            return Carries(item) || System.Array.IndexOf(Armor, item) >= 0 || System.Array.IndexOf(Gear, item) >= 0;
        }

        public string LoadoutSummary(int figures, bool vehicles)
        {
            var weapons = new Array<string>();
            var counts = new Array<int>();
            for (int f = 0; f < figures; ++f)
            {
                string weapon = WeaponOf(f) ?? "";
                int index = weapons.IndexOf(weapon);
                if (index < 0)
                {
                    weapons.Add(weapon);
                    counts.Add(1);
                }
                else
                {
                    ++counts[index];
                }
            }

            var text = new StringBuilder();
            for (int i = 0; i < weapons.Count; ++i)
            {
                if (i > 0)
                    text.Append(", ");
                GameText format = vehicles ? counts[i] == 1 ? GameText.TroopVehicleWith : GameText.TroopVehiclesWith
                                           : counts[i] == 1 ? GameText.TroopTeamOf : GameText.TroopTeamsOf;
                text.Append(string.Format(Localizer.Token(format), counts[i], WeaponName(weapons[i])));
            }
            var pieces = new Array<string>();
            for (int f = 0; f < figures; ++f)
                if (ArmorOf(f) is { } piece && !pieces.Contains(piece))
                    pieces.Add(piece);
            for (int f = 0; f < figures; ++f)
                if (GearOf(f) is { } piece && !pieces.Contains(piece))
                    pieces.Add(piece);
            for (int i = 0; i < pieces.Count; ++i)
            {
                text.Append(i == 0 ? "; " : ", ");
                text.Append(ResourceManager.GetGroundGear(pieces[i], out GroundGear g) ? g.DisplayName : pieces[i]);
            }
            return text.ToString();
        }

        static string WeaponName(string weapon)
        {
            if (weapon.IsEmpty())
                return Localizer.Token(GameText.TroopSlotEmpty);
            IWeaponTemplate w = ResourceManager.GetGroundWeaponOrNull(weapon);
            return w != null ? WeaponTemplate.GroundDisplayName(w) : weapon;
        }

        public static TroopDesign Parse(FileInfo file)
        {
            using GenericStringViewParser p = new(file);
            return Parse(p, file.NameNoExt());
        }

        public static TroopDesign Parse(string name, string text)
        {
            using GenericStringViewParser p = new(name, text);
            return Parse(p, name);
        }

        static TroopDesign Parse(string name, byte[] bytes)
        {
            using GenericStringViewParser p = new(name, bytes);
            return Parse(p, name);
        }

        static TroopDesign Parse(GenericStringViewParser p, string defaultName)
        {
            TroopDesign design = new();
            int version = 0;
            while (p.ReadLine(out StringView line))
            {
                if (line.StartsWith(ByteOrderMark))
                    line.Skip(ByteOrderMark.Length);

                StringView key = line.Next('=');
                key.Trim();
                line.Trim();
                if      (key == "Version")   version = line.ToInt();
                else if (key == "Name")      design.Name = line.Text;
                else if (key == "Troop")     design.Troop = line.Text;
                else if (key == "ModName")   design.ModName = line.Text;
                else if (key == "Weapons")   design.Weapons = ParseItems(line.Text);
                else if (key == "Armor")     design.Armor = ParseItems(line.Text);
                else if (key == "Gear")      design.Gear = ParseItems(line.Text);
                else if (key == "Ranges")    design.Ranges = ParseRanges(line.Text);
                else if (key == "Colors")    design.Colors = ParseColors(line.Text, p.Name);
                else if (key == "Obsolete")  design.Obsolete = line.ToBool();
                else if (key == "Default")   design.IsDefault = line.ToBool();
            }

            if (version != Version)
            {
                Log.Warning($"Troop design '{p.Name}' has Version={version}, expected {Version}");
                return null;
            }

            if (design.Name.IsEmpty())
                design.Name = defaultName;
            return design;
        }

        static string[] ParseItems(string text)
        {
            if (text.IsEmpty())
                return Empty<string>.Array;
            string[] parts = text.Split(';');
            int count = parts.Length;
            while (count > 0 && parts[count - 1].Trim().Length == 0)
                --count;
            var items = new string[count];
            for (int i = 0; i < count; ++i)
            {
                string item = parts[i].Trim();
                items[i] = item == NoItem ? "" : string.Intern(item);
            }
            return items;
        }

        static string[] ParseRanges(string text)
        {
            string[] ranges = ParseItems(text);
            for (int i = 0; i < ranges.Length; ++i)
                if (ranges[i] == CloseRange)
                    ranges[i] = "";
            return ranges;
        }

        public Color? PaintColor(Empire owner, int figure)
        {
            Color? color = ColorOf(figure);
            return color == OwnersColor ? owner?.EmpireColor : color;
        }

        public static Color? TeamColor(Empire owner, string body, string designName, int figure)
            => owner?.isPlayer == true && ResourceManager.GetTroopDesign(designName, out TroopDesign design)
               && design.IsPlayerDesign && design.Troop == body ? design.PaintColor(owner, figure) : null;

        static Color?[] ParseColors(string text, string source)
        {
            if (text.IsEmpty())
                return Empty<Color?>.Array;
            string[] parts = text.Split(';');
            int count = parts.Length;
            while (count > 0 && parts[count - 1].Trim().Length == 0)
                --count;
            var colors = new Color?[count];
            for (int i = 0; i < count; ++i)
            {
                string part = parts[i].Trim();
                colors[i] = part == OwnersColorText ? OwnersColor : ParseColor(part);
                if (colors[i] == null && part != NoItem)
                    Log.Warning($"Troop design {source}: '{part}' is no color; the team keeps its own colors");
            }
            return colors;
        }

        static string ColorText(Color? color)
        {
            if (color == null)
                return NoItem;
            if (color == OwnersColor)
                return OwnersColorText;
            Color c = color.Value;
            return $"{c.R},{c.G},{c.B}";
        }

        static Color? ParseColor(string value)
        {
            string[] parts = value.Split(',');
            if (parts.Length != 3)
                return null;
            var channels = new int[3];
            for (int i = 0; i < 3; ++i)
            {
                if (!int.TryParse(parts[i].Trim(), out int channel))
                    return null;
                channels[i] = Math.Clamp(channel, 0, 255);
            }
            return new Color(channels[0], channels[1], channels[2]);
        }

        static bool AnyItem(string[] items)
        {
            for (int i = 0; i < items.Length; ++i)
                if (items[i].NotEmpty())
                    return true;
            return false;
        }

        static void AppendItems(StringBuilder text, string key, string[] items, string empty = NoItem)
        {
            if (!AnyItem(items))
                return;
            text.Append(key).Append('=');
            for (int i = 0; i < items.Length; ++i)
            {
                if (i > 0)
                    text.Append("; ");
                text.Append(items[i].IsEmpty() ? empty : items[i]);
            }
            text.Append('\n');
        }

        public string ToText()
        {
            var text = new StringBuilder();
            text.Append("Version=").Append(Version).Append('\n');
            text.Append("Name=").Append(Name).Append('\n');
            text.Append("Troop=").Append(Troop).Append('\n');
            if (ModName.NotEmpty())
                text.Append("ModName=").Append(ModName).Append('\n');
            AppendItems(text, "Weapons", Weapons);
            AppendItems(text, "Armor", Armor);
            AppendItems(text, "Gear", Gear);
            AppendItems(text, "Ranges", Ranges, CloseRange);
            if (HasColors)
            {
                text.Append("Colors=");
                for (int i = 0; i < Colors.Length; ++i)
                    text.Append(i > 0 ? "; " : "").Append(ColorText(Colors[i]));
                text.Append('\n');
            }
            if (Obsolete)
                text.Append("Obsolete=true\n");
            if (IsDefault)
                text.Append("Default=true\n");
            return text.ToString();
        }

        public void Save(FileInfo file)
        {
            file.Directory?.Create();
            File.WriteAllText(file.FullName, ToText(), Encoding.Latin1);
        }

        public bool SurvivesSave()
        {
            TroopDesign back;
            try
            {
                back = Parse(Name ?? "", Encoding.Latin1.GetBytes(ToText()));
            }
            catch (Exception)
            {
                return false;
            }
            return back != null && back.Name == Name && back.Troop == Troop && back.ModName == (ModName ?? "")
                && SameItems(back.Weapons, Weapons)
                && SameItems(back.Armor, Armor) && SameItems(back.Gear, Gear) && SameItems(back.Ranges, Ranges)
                && SameColors(back) && back.Obsolete == Obsolete && back.IsDefault == IsDefault;
        }

        bool HasColors
        {
            get
            {
                for (int i = 0; i < Colors.Length; ++i)
                    if (Colors[i] != null)
                        return true;
                return false;
            }
        }

        bool SameColors(TroopDesign other)
        {
            int count = Math.Max(Colors.Length, other.Colors.Length);
            for (int i = 0; i < count; ++i)
                if (ColorOf(i) != other.ColorOf(i))
                    return false;
            return true;
        }

        static bool SameItems(string[] a, string[] b)
        {
            if (!AnyItem(a) && !AnyItem(b))
                return true;
            if (a.Length != b.Length)
                return false;
            for (int i = 0; i < a.Length; ++i)
                if ((a[i] ?? "") != (b[i] ?? ""))
                    return false;
            return true;
        }
    }
}
