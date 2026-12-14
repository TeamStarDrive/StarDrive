using System;
using System.IO;
using System.Text;
using SDUtils;
using Ship_Game.Data;
using Color = Microsoft.Xna.Framework.Color;

namespace Ship_Game
{
    public struct LoadoutShare
    {
        public string Item;
        public int Percent;

        public LoadoutShare(string item, int percent)
        {
            Item = item;
            Percent = percent;
        }

        public override string ToString() => $"{Item}:{Percent}";
    }

    public sealed class TroopDesign
    {
        public const int Version = 3;
        public const int MaxPieces = 3;
        public const int ShareStep = 5;
        const string ByteOrderMark = "\u00EF\u00BB\u00BF";

        public string Name;
        public string Troop;
        public LoadoutShare[] Weapons = Empty<LoadoutShare>.Array;
        public LoadoutShare[] Armor = Empty<LoadoutShare>.Array;
        public LoadoutShare[] Gear = Empty<LoadoutShare>.Array;
        public Color? Color;
        public bool Obsolete;
        public bool IsDefault;
        public bool IsPremade;
        public bool IsPlayerDesign;
        public FileInfo Source;

        public TroopDesign Clone()
        {
            var copy = (TroopDesign)MemberwiseClone();
            copy.Weapons = (LoadoutShare[])Weapons.Clone();
            copy.Armor = (LoadoutShare[])Armor.Clone();
            copy.Gear = (LoadoutShare[])Gear.Clone();
            return copy;
        }

        public bool Carries(string weapon)
        {
            for (int i = 0; i < Weapons.Length; ++i)
                if (Weapons[i].Item == weapon)
                    return true;
            return false;
        }

        public string WeaponOfUnit(int unit, int units)
        {
            Span<int> counts = Weapons.Length <= MaxPieces ? stackalloc int[Weapons.Length] : new int[Weapons.Length];
            UnitsPerPiece(Weapons, units, counts);
            for (int i = 0; i < counts.Length; ++i)
            {
                if (unit < counts[i])
                    return Weapons[i].Item;
                unit -= counts[i];
            }
            return null;
        }

        public static int[] UnitsPerPiece(LoadoutShare[] pieces, int units)
        {
            var counts = new int[pieces.Length];
            UnitsPerPiece(pieces, units, counts);
            return counts;
        }

        static void UnitsPerPiece(LoadoutShare[] pieces, int units, Span<int> counts)
        {
            if (pieces.Length == 0)
                return;
            Span<float> remainders = pieces.Length <= MaxPieces ? stackalloc float[pieces.Length] : new float[pieces.Length];
            int total = 0;
            for (int i = 0; i < pieces.Length; ++i)
            {
                float exact = pieces[i].Percent * units / 100f;
                counts[i] = (int)exact;
                remainders[i] = exact - counts[i];
                total += counts[i];
            }
            while (total < units)
            {
                int best = 0;
                for (int i = 1; i < remainders.Length; ++i)
                    if (remainders[i] > remainders[best])
                        best = i;
                ++counts[best];
                remainders[best] -= 1f;
                ++total;
            }
        }

        public static int[] SnapShares(float[] weights)
        {
            var percents = new int[weights.Length];
            if (weights.Length == 0)
                return percents;
            var clean = new float[weights.Length];
            float sum = 0f;
            for (int i = 0; i < weights.Length; ++i)
            {
                clean[i] = float.IsFinite(weights[i]) ? Math.Max(weights[i], 0f) : 0f;
                sum += clean[i];
            }

            int steps = 100 / ShareStep;
            var remainders = new float[weights.Length];
            int total = 0;
            for (int i = 0; i < weights.Length; ++i)
            {
                float exact = sum > 0f && float.IsFinite(sum) ? clean[i] / sum * steps : (float)steps / weights.Length;
                percents[i] = (int)exact;
                remainders[i] = exact - percents[i];
                total += percents[i];
            }
            while (total < steps)
            {
                int best = 0;
                for (int i = 1; i < remainders.Length; ++i)
                    if (remainders[i] > remainders[best])
                        best = i;
                ++percents[best];
                remainders[best] -= 1f;
                ++total;
            }
            for (int i = 0; i < percents.Length; ++i)
            {
                if (percents[i] > 0)
                    continue;
                int largest = 0;
                for (int k = 1; k < percents.Length; ++k)
                    if (percents[k] > percents[largest])
                        largest = k;
                if (percents[largest] <= 1)
                    break;
                --percents[largest];
                ++percents[i];
            }
            for (int i = 0; i < percents.Length; ++i)
                percents[i] *= ShareStep;
            return percents;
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
            string weapons = null, armor = null, gear = null;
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
                else if (key == "Weapons")   weapons = line.Text;
                else if (key == "Armor")     armor = line.Text;
                else if (key == "Gear")      gear = line.Text;
                else if (key == "Color")     design.Color = ParseColor(line);
                else if (key == "Obsolete")  design.Obsolete = line.ToBool();
                else if (key == "Default")   design.IsDefault = line.ToBool();
            }

            if (version < 1 || version > Version)
            {
                Log.Warning($"Troop design '{p.Name}' has Version={version}, expected 1 to {Version}");
                return null;
            }

            if (version < 3)
            {
                design.Weapons = SharesOfUnits(weapons);
            }
            else
            {
                design.Weapons = ParseShares(weapons);
                design.Armor = ParseShares(armor);
                design.Gear = ParseShares(gear);
            }

            if (design.Name.IsEmpty())
                design.Name = defaultName;
            return design;
        }

        static LoadoutShare[] ParseShares(string text)
        {
            if (text.IsEmpty())
                return Empty<LoadoutShare>.Array;
            var pieces = new Array<LoadoutShare>();
            string[] parts = text.Split(',');
            bool anyShare = false;
            for (int i = 0; i < parts.Length; ++i)
            {
                string part = parts[i].Trim();
                if (part.Length == 0)
                    continue;
                int colon = part.LastIndexOf(':');
                int percent = 0;
                if (colon > 0 && int.TryParse(part.Substring(colon + 1).Trim(), out percent))
                {
                    part = part.Substring(0, colon).Trim();
                    anyShare = true;
                }
                pieces.Add(new LoadoutShare(string.Intern(part), percent));
            }
            if (!anyShare && pieces.Count > 0)
            {
                int[] equal = SnapShares(new float[pieces.Count]);
                for (int i = 0; i < pieces.Count; ++i)
                    pieces[i] = new LoadoutShare(pieces[i].Item, equal[i]);
            }
            return pieces.ToArray();
        }

        static LoadoutShare[] SharesOfUnits(string text)
        {
            if (text.IsEmpty())
                return Empty<LoadoutShare>.Array;
            var names = new Array<string>();
            var counts = new Array<float>();
            string[] units = text.Split(';');
            for (int i = 0; i < units.Length; ++i)
            {
                string first = units[i].Split(',')[0].Trim();
                if (first.Length == 0)
                    continue;
                int index = names.IndexOf(first);
                if (index < 0)
                {
                    names.Add(string.Intern(first));
                    counts.Add(1f);
                }
                else
                {
                    counts[index] += 1f;
                }
            }
            int[] percents = SnapShares(counts.ToArray());
            var shares = new LoadoutShare[names.Count];
            for (int i = 0; i < shares.Length; ++i)
                shares[i] = new LoadoutShare(names[i], percents[i]);
            return shares;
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

        static void AppendShares(StringBuilder text, string key, LoadoutShare[] pieces)
        {
            if (pieces.Length == 0)
                return;
            text.Append(key).Append('=');
            for (int i = 0; i < pieces.Length; ++i)
            {
                if (i > 0)
                    text.Append(", ");
                text.Append(pieces[i].Item).Append(':').Append(pieces[i].Percent);
            }
            text.Append('\n');
        }

        public string ToText()
        {
            var text = new StringBuilder();
            text.Append("Version=").Append(Version).Append('\n');
            text.Append("Name=").Append(Name).Append('\n');
            text.Append("Troop=").Append(Troop).Append('\n');
            AppendShares(text, "Weapons", Weapons);
            AppendShares(text, "Armor", Armor);
            AppendShares(text, "Gear", Gear);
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
            return back != null && back.Name == Name && back.Troop == Troop && SameShares(back.Weapons, Weapons)
                && SameShares(back.Armor, Armor) && SameShares(back.Gear, Gear)
                && back.Color == Color && back.Obsolete == Obsolete && back.IsDefault == IsDefault;
        }

        static bool SameShares(LoadoutShare[] a, LoadoutShare[] b)
        {
            if (a.Length != b.Length)
                return false;
            for (int i = 0; i < a.Length; ++i)
                if (a[i].Item != b[i].Item || a[i].Percent != b[i].Percent)
                    return false;
            return true;
        }
    }
}
