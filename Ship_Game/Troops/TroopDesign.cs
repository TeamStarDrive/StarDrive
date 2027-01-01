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
        public const int Version = 5;
        const int OldestVersion = 4;
        const char SlotSeparator = '+';
        const string ByteOrderMark = "\u00EF\u00BB\u00BF";
        const string NoItem = "-";
        const string CloseRange = "Close";
        public const string MaxRange = "Max";
        const string BacksAwayText = "Yes";
        public const string HoldsGroundText = "No";
        public const int DoctrineResolve = -1;

        public string Name;
        public string Troop;
        public string ModName = "";
        public string[] Weapons = Empty<string>.Array;
        public string[] Gear = Empty<string>.Array;
        public string[][] MoreWeapons = Empty<string[]>.Array;
        public string[][] MoreGear = Empty<string[]>.Array;
        public string[] Ranges = Empty<string>.Array;
        public string[] BackAway = Empty<string>.Array; // per team: empty backs away from a nearer enemy, HoldsGroundText does not (4107)
        public bool KeepFormation; // its teams walk at the slowest one's speed and keep together (4106)
        public int Resolve = DoctrineResolve; // its own fall back share in percent, or the Troop Doctrine's (4108)
        public Color? SquadColor;
        public static readonly Color OwnersColor = Color.Transparent;
        const string OwnersColorText = "Empire";
        public bool Obsolete;
        public bool IsDefault;
        public bool IsPremade;
        public bool IsPlayerDesign;
        public bool IsAIDesign;
        public bool IsFactionDesign;
        public bool IsAutomatic;
        public FileInfo Source;

        public TroopDesign Clone()
        {
            var copy = (TroopDesign)MemberwiseClone();
            copy.Weapons = (string[])Weapons.Clone();
            copy.Gear = (string[])Gear.Clone();
            copy.MoreWeapons = CloneSlots(MoreWeapons);
            copy.MoreGear = CloneSlots(MoreGear);
            copy.Ranges = (string[])Ranges.Clone();
            copy.BackAway = (string[])BackAway.Clone();
            return copy;
        }

        static string[][] CloneSlots(string[][] slots)
        {
            if (slots.Length == 0)
                return slots;
            var copy = new string[slots.Length][];
            for (int i = 0; i < slots.Length; ++i)
                copy[i] = (string[])slots[i]?.Clone();
            return copy;
        }

        public static string SlotOf(string[][] more, int figure, int slot)
        {
            if (slot < 1 || more.Length == 0)
                return null;
            string[] items = more[Math.Clamp(figure, 0, more.Length - 1)];
            if (items == null || slot - 1 >= items.Length)
                return null;
            string item = items[slot - 1];
            return item.IsEmpty() ? null : item;
        }

        public static string ItemOf(string[] items, int figure)
        {
            if (items.Length == 0)
                return null;
            string item = items[Math.Clamp(figure, 0, items.Length - 1)];
            return item.IsEmpty() ? null : item;
        }

        public string WeaponOf(int figure) => ItemOf(Weapons, figure);
        public string GearOf(int figure) => ItemOf(Gear, figure);
        public string WeaponAt(int figure, int slot) => slot == 0 ? WeaponOf(figure) : SlotOf(MoreWeapons, figure, slot);
        public string GearAt(int figure, int slot) => slot == 0 ? GearOf(figure) : SlotOf(MoreGear, figure, slot);
        public bool ClosesIn(int figure) => ItemOf(Ranges, figure) != MaxRange;
        public bool BacksAway(int figure) => ItemOf(BackAway, figure) != HoldsGroundText;
        public bool HasOwnResolve => Resolve != DoctrineResolve;

        public bool IsValidForCurrentMod
            => GlobalStats.IsShipValidForCurrentMod(ModName == FileText(GlobalStats.ModName) ? GlobalStats.ModName : ModName);

        public static string FileText(string text) => Encoding.Latin1.GetString(Encoding.Latin1.GetBytes(text ?? "")).Trim();

        public bool IsCreature => ResourceManager.GetTroopTemplate(Troop, out Troop body) && body.IsCreature;
        public static bool IsRange(string value) => value.IsEmpty() || value == MaxRange;
        public static bool IsBackAway(string value) => value.IsEmpty() || value == HoldsGroundText;

        public bool Carries(string weapon)
        {
            for (int i = 0; i < Weapons.Length; ++i)
                if (Weapons[i] == weapon)
                    return true;
            return InSlots(MoreWeapons, weapon);
        }

        static bool InSlots(string[][] slots, string item)
        {
            for (int i = 0; i < slots.Length; ++i)
                if (slots[i] != null && System.Array.IndexOf(slots[i], item) >= 0)
                    return true;
            return false;
        }

        public bool Uses(string item)
        {
            if (item.IsEmpty())
                return false;
            return Carries(item) || System.Array.IndexOf(Gear, item) >= 0
                || InSlots(MoreGear, item);
        }

        string WeaponsKey(int figure)
        {
            string key = WeaponOf(figure) ?? "";
            if (MoreWeapons.Length == 0)
                return key;
            string[] more = MoreWeapons[Math.Clamp(figure, 0, MoreWeapons.Length - 1)];
            if (more == null)
                return key;
            for (int s = 0; s < more.Length; ++s)
                if (more[s].NotEmpty())
                    key += SlotSeparator + more[s];
            return key;
        }

        public string LoadoutSummary(int figures, bool vehicles)
        {
            var weapons = new Array<string>();
            var counts = new Array<int>();
            for (int f = 0; f < figures; ++f)
            {
                string weapon = WeaponsKey(f);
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
                if (GearOf(f) is { } piece && !pieces.Contains(piece))
                    pieces.Add(piece);
            for (int f = 0; f < figures; ++f)
                for (int s = 1; s < Ship_Game.Troop.MostGearSlots; ++s)
                    if (SlotOf(MoreGear, f, s) is { } more && !pieces.Contains(more))
                        pieces.Add(more);
            for (int i = 0; i < pieces.Count; ++i)
            {
                text.Append(i == 0 ? "; " : ", ");
                text.Append(ResourceManager.GetGroundGear(pieces[i], out GroundGear g) ? g.DisplayName : pieces[i]);
            }
            return text.ToString();
        }

        static string WeaponName(string weapons)
        {
            if (weapons.IsEmpty())
                return Localizer.Token(GameText.TroopSlotEmpty);
            string[] slots = weapons.Split(SlotSeparator);
            var text = new StringBuilder();
            for (int i = 0; i < slots.Length; ++i)
            {
                if (i > 0)
                    text.Append(" + ");
                IWeaponTemplate w = ResourceManager.GetGroundWeaponOrNull(slots[i]);
                text.Append(slots[i].IsEmpty() ? Localizer.Token(GameText.TroopSlotEmpty)
                                               : w != null ? WeaponTemplate.GroundDisplayName(w) : slots[i]);
            }
            return text.ToString();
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
                else if (key == "Weapons")   ParseSlots(line.Text, out design.Weapons, out design.MoreWeapons);
                else if (key == "Gear")      ParseSlots(line.Text, out design.Gear, out design.MoreGear);
                else if (key == "Ranges")    design.Ranges = ParseRanges(line.Text);
                else if (key == "BackAway")  design.BackAway = ParseBackAway(line.Text);
                else if (key == "KeepFormation") design.KeepFormation = line.ToBool();
                else if (key == "Resolve")   design.Resolve = ParseResolve(line.Text, p.Name);
                else if (key == "Color")     design.SquadColor = ParseSquadColor(line.Text, p.Name);
                else if (key == "Obsolete")  design.Obsolete = line.ToBool();
                else if (key == "Default")   design.IsDefault = line.ToBool();
            }

            if (version < OldestVersion || version > Version)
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

        static void ParseSlots(string text, out string[] first, out string[][] more)
        {
            first = ParseItems(text);
            more = Empty<string[]>.Array;
            for (int i = 0; i < first.Length; ++i)
            {
                if (first[i].IndexOf(SlotSeparator) < 0)
                    continue;
                if (more.Length == 0)
                    more = new string[first.Length][];
                string[] parts = first[i].Split(SlotSeparator);
                first[i] = SlotItem(parts[0]);
                var rest = new string[parts.Length - 1];
                for (int s = 1; s < parts.Length; ++s)
                    rest[s - 1] = SlotItem(parts[s]);
                more[i] = rest;
            }
        }

        static string SlotItem(string part)
        {
            string item = part.Trim();
            return item == NoItem ? "" : string.Intern(item);
        }

        static string[] ParseRanges(string text)
        {
            string[] ranges = ParseItems(text);
            for (int i = 0; i < ranges.Length; ++i)
                if (ranges[i] == CloseRange)
                    ranges[i] = "";
            return ranges;
        }

        static string[] ParseBackAway(string text)
        {
            string[] teams = ParseItems(text);
            for (int i = 0; i < teams.Length; ++i)
                if (teams[i] == BacksAwayText)
                    teams[i] = "";
            return teams;
        }

        static int ParseResolve(string text, string source)
        {
            string value = text.Trim();
            if (value.IsEmpty() || value == NoItem)
                return DoctrineResolve;
            if (!int.TryParse(value, out int percent) || percent < 0 || percent > TroopDoctrine.MostResolvePercent)
            {
                Log.Warning($"Troop design {source}: Resolve={value} is no share from 0 to {TroopDoctrine.MostResolvePercent}; the squad follows the Troop Doctrine");
                return DoctrineResolve;
            }
            return percent;
        }

        public Color? PaintColor(Empire owner) => SquadColor == OwnersColor ? owner?.EmpireColor : SquadColor;

        public static Color? SquadColorOf(Empire owner, string body, string designName)
            => owner?.isPlayer == true && ResourceManager.GetTroopDesign(designName, out TroopDesign design)
               && design.IsPlayerDesign && design.Troop == body ? design.PaintColor(owner) : null;

        static Color? ParseSquadColor(string text, string source)
        {
            string value = text.Trim();
            if (value.IsEmpty() || value == NoItem)
                return null;
            Color? color = value == OwnersColorText ? OwnersColor : ParseColor(value);
            if (color == null)
                Log.Warning($"Troop design {source}: '{value}' is no color; the squad keeps its own colors");
            return color;
        }

        static string ColorText(Color color) => color == OwnersColor ? OwnersColorText : $"{color.R},{color.G},{color.B}";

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

        static bool AnySlot(string[][] slots)
        {
            for (int i = 0; i < slots.Length; ++i)
                if (slots[i] != null && AnyItem(slots[i]))
                    return true;
            return false;
        }

        static void AppendSlots(StringBuilder text, string key, string[] items, string[][] more)
        {
            if (!AnySlot(more))
            {
                AppendItems(text, key, items);
                return;
            }
            text.Append(key).Append('=');
            int count = Math.Max(items.Length, more.Length);
            for (int i = 0; i < count; ++i)
            {
                if (i > 0)
                    text.Append("; ");
                text.Append(ItemOf(items, i) ?? NoItem);
                string[] rest = more.Length == 0 ? null : more[Math.Clamp(i, 0, more.Length - 1)];
                int used = rest?.Length ?? 0;
                while (used > 0 && rest[used - 1].IsEmpty())
                    --used;
                for (int s = 0; s < used; ++s)
                    text.Append(' ').Append(SlotSeparator).Append(' ').Append(rest[s].IsEmpty() ? NoItem : rest[s]);
            }
            text.Append('\n');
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
            AppendSlots(text, "Weapons", Weapons, MoreWeapons);
            AppendSlots(text, "Gear", Gear, MoreGear);
            AppendItems(text, "Ranges", Ranges, CloseRange);
            AppendItems(text, "BackAway", BackAway, BacksAwayText);
            if (KeepFormation)
                text.Append("KeepFormation=true\n");
            if (HasOwnResolve)
                text.Append("Resolve=").Append(Resolve).Append('\n');
            if (SquadColor != null)
                text.Append("Color=").Append(ColorText(SquadColor.Value)).Append('\n');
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
                && SameLoadout(back) && SameItems(back.Ranges, Ranges) && SameItems(back.BackAway, BackAway)
                && back.KeepFormation == KeepFormation && back.Resolve == Resolve
                && back.SquadColor == SquadColor && back.Obsolete == Obsolete && back.IsDefault == IsDefault;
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

        int ListedFigures => Math.Max(Math.Max(Weapons.Length, Gear.Length), Math.Max(MoreWeapons.Length, MoreGear.Length));

        bool SameLoadout(TroopDesign back)
        {
            int figures = Math.Max(ListedFigures, back.ListedFigures);
            for (int f = 0; f < figures; ++f)
                for (int s = 0; s < Math.Max(Ship_Game.Troop.MostWeaponSlots, Ship_Game.Troop.MostGearSlots); ++s)
                    if (WeaponAt(f, s) != back.WeaponAt(f, s) || GearAt(f, s) != back.GearAt(f, s))
                        return false;
            return true;
        }
    }
}
