using System;
using System.IO;
using SDUtils;
using Ship_Game.Data;

namespace Ship_Game
{
    public sealed class TroopDesign
    {
        public const int Version = 1;
        const string ByteOrderMark = "\u00EF\u00BB\u00BF";

        public string Name;
        public string Troop;
        public string[] Weapons = Empty<string>.Array;

        public string WeaponOfUnit(int unitIndex) => Weapons[Math.Min(unitIndex, Weapons.Length - 1)];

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
                if      (key == "Version") version = line.ToInt();
                else if (key == "Name")    design.Name = line.Text;
                else if (key == "Troop")   design.Troop = line.Text;
                else if (key == "Weapons") design.Weapons = ParseWeapons(line);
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

        static string[] ParseWeapons(StringView value)
        {
            Array<StringView> parts = value.Split(';');
            Array<string> weapons = new(parts.Count);
            for (int i = 0; i < parts.Count; ++i)
            {
                StringView weapon = parts[i];
                weapon.Trim();
                if (weapon.Length > 0)
                    weapons.Add(string.Intern(weapon.Text));
            }
            return weapons.ToArray();
        }
    }
}
