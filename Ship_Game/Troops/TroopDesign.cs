using System;
using System.IO;
using System.Text;
using SDUtils;
using Ship_Game.Data;
using Color = Microsoft.Xna.Framework.Color;

namespace Ship_Game
{
    public sealed class TroopDesign
    {
        public const int Version = 2;
        const string ByteOrderMark = "\u00EF\u00BB\u00BF";
        const string NoPiece = "-";

        public string Name;
        public string Troop;
        public string[][] Weapons = Empty<string[]>.Array;
        public string[] Armor = Empty<string>.Array;
        public string[] Equipment = Empty<string>.Array;
        public Color? Color;
        public bool Obsolete;
        public bool IsDefault;
        public bool IsPremade;
        public bool IsPlayerDesign;
        public FileInfo Source;

        public TroopDesign Clone()
        {
            var copy = (TroopDesign)MemberwiseClone();
            copy.Weapons = new string[Weapons.Length][];
            for (int i = 0; i < Weapons.Length; ++i)
                copy.Weapons[i] = (string[])Weapons[i].Clone();
            copy.Armor = (string[])Armor.Clone();
            copy.Equipment = (string[])Equipment.Clone();
            return copy;
        }

        public string[] WeaponsOfUnit(int unitIndex)
            => Weapons.Length == 0 ? Empty<string>.Array : Weapons[Math.Min(unitIndex, Weapons.Length - 1)];

        public string WeaponOfUnit(int unitIndex) => WeaponOn(unitIndex, 0);

        public string WeaponOn(int unitIndex, int mount)
        {
            string[] weapons = WeaponsOfUnit(unitIndex);
            return mount < weapons.Length ? weapons[mount] : null;
        }

        public bool Carries(string weapon)
        {
            for (int unit = 0; unit < Weapons.Length; ++unit)
                if (Array.IndexOf(Weapons[unit], weapon) >= 0)
                    return true;
            return false;
        }

        public string ArmorOfUnit(int unitIndex) => PieceOfUnit(Armor, unitIndex);
        public string EquipmentOfUnit(int unitIndex) => PieceOfUnit(Equipment, unitIndex);

        static string PieceOfUnit(string[] pieces, int unitIndex)
            => pieces.Length == 0 ? null : pieces[Math.Min(unitIndex, pieces.Length - 1)];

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
                else if (key == "Weapons")   design.Weapons = ParseUnits(line);
                else if (key == "Armor")     design.Armor = ParsePieces(line);
                else if (key == "Equipment") design.Equipment = ParsePieces(line);
                else if (key == "Color")     design.Color = ParseColor(line);
                else if (key == "Obsolete")  design.Obsolete = line.ToBool();
                else if (key == "Default")   design.IsDefault = line.ToBool();
            }

            if (version < 1 || version > Version)
            {
                Log.Warning($"Troop design '{p.Name}' has Version={version}, expected 1 to {Version}");
                return null;
            }

            if (version == 1)
                design.Weapons = WithoutEmptyUnits(design.Weapons);

            if (design.Name.IsEmpty())
                design.Name = defaultName;
            return design;
        }

        static string[][] ParseUnits(StringView value)
        {
            Array<StringView> units = value.Split(';');
            int count = WithoutTrailingEmpty(units);
            var parsed = new string[count][];
            for (int i = 0; i < count; ++i)
                parsed[i] = ParseList(units[i], ',');
            return parsed;
        }

        static string[][] WithoutEmptyUnits(string[][] units)
        {
            var kept = new Array<string[]>();
            for (int i = 0; i < units.Length; ++i)
                if (units[i].Length > 0)
                    kept.Add(units[i]);
            return kept.ToArray();
        }

        static string[] ParsePieces(StringView value)
        {
            string[] pieces = ParseList(value, ';');
            for (int i = 0; i < pieces.Length; ++i)
                if (pieces[i] == NoPiece)
                    pieces[i] = null;
            return pieces;
        }

        static string[] ParseList(StringView value, char delimiter)
        {
            Array<StringView> parts = value.Split(delimiter);
            int count = WithoutTrailingEmpty(parts);
            var names = new string[count];
            for (int i = 0; i < count; ++i)
            {
                StringView part = parts[i];
                part.Trim();
                names[i] = part.Length > 0 ? string.Intern(part.Text) : null;
            }
            return names;
        }

        static int WithoutTrailingEmpty(Array<StringView> parts)
        {
            int count = parts.Count;
            while (count > 0)
            {
                StringView last = parts[count - 1];
                last.Trim();
                if (last.Length > 0)
                    break;
                --count;
            }
            return count;
        }

        static Color? ParseColor(StringView value)
        {
            Array<StringView> parts = value.Split(',');
            if (parts.Count != 3)
                return null;
            var channels = new int[3];
            for (int i = 0; i < 3; ++i)
            {
                StringView part = parts[i];
                part.Trim();
                channels[i] = Math.Clamp(part.ToInt(), 0, 255);
            }
            return new Color(channels[0], channels[1], channels[2]);
        }

        static void AppendList(StringBuilder text, string[] names, char delimiter, string none = null)
        {
            for (int i = 0; i < names.Length; ++i)
            {
                if (i > 0)
                    text.Append(delimiter);
                text.Append(names[i] ?? none);
            }
        }

        public string ToText()
        {
            var text = new StringBuilder();
            text.Append("Version=").Append(Version).Append('\n');
            text.Append("Name=").Append(Name).Append('\n');
            text.Append("Troop=").Append(Troop).Append('\n');
            text.Append("Weapons=");
            for (int i = 0; i < Weapons.Length; ++i)
            {
                if (i > 0)
                    text.Append(';');
                AppendList(text, Weapons[i], ',');
            }
            text.Append('\n');
            if (Armor.Length > 0)
            {
                text.Append("Armor=");
                AppendList(text, Armor, ';', NoPiece);
                text.Append('\n');
            }
            if (Equipment.Length > 0)
            {
                text.Append("Equipment=");
                AppendList(text, Equipment, ';', NoPiece);
                text.Append('\n');
            }
            if (Color is Color color)
                text.Append("Color=").Append(color.R).Append(',').Append(color.G).Append(',').Append(color.B).Append('\n');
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
            return back != null && back.Name == Name && back.Troop == Troop && SameUnits(back.Weapons, Weapons)
                && SameList(back.Armor, Armor) && SameList(back.Equipment, Equipment)
                && back.Color == Color && back.Obsolete == Obsolete && back.IsDefault == IsDefault;
        }

        static bool SameUnits(string[][] a, string[][] b)
        {
            if (a.Length != b.Length)
                return false;
            for (int i = 0; i < a.Length; ++i)
                if (!SameList(a[i], b[i]))
                    return false;
            return true;
        }

        static bool SameList(string[] a, string[] b)
        {
            if (a.Length != b.Length)
                return false;
            for (int i = 0; i < a.Length; ++i)
                if (a[i] != b[i])
                    return false;
            return true;
        }
    }
}
