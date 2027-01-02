using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// What the party finds after a won battle ("You found the item ..."). Every group has two items, each with a chance in parts of 16. The game decides it at 05:B131 with one random number:
    /// the second item only counts when the first one is not found, unless its chance is 16. See Documents/battle-data.md.
    /// </summary>
    internal static class GroupDrops
    {
        private const int Parts = 16, Stride = 4;

        public static IEnumerable<string> ChanceNames => Enumerable.Range(0, Parts + 1).Select(i => i == 0 ? "Never" : i == Parts ? "Always" : Percent(i));

        private static string Percent(int parts) => $"{Math.Round(parts * 100m / Parts, 1, MidpointRounding.AwayFromZero)} %";

        private static int AddressOf(int group, int item) => GameTables.Locate("Groups.Drops", GameLayout.Get("Groups.Drops")) + group * Stride + item * 2;

        /// <param name="item">0 for the first one, 1 for the second one.</param>
        /// <returns>The place in <see cref="ChanceNames"/>, or -1.</returns>
        public static int ReadChance(int group, int item)
        {
            var rom = RomDocument.Current;
            int at = rom.HeaderSize + AddressOf(group, item);
            return rom.IsOpen && group >= 0 && rom.CanRead(at, 1) ? Math.Min(Parts, (int)rom.Data[at]) : -1;
        }

        public static void WriteChance(IChangeSource source, int group, int item, int chance)
        {
            var work = new RomWorkspace();
            work.Write(AddressOf(group, item), new[] { (byte)chance });
            work.Commit(source);
        }

        /// <summary>How likely everything is in the end.</summary>
        public static string Describe(int group, Func<int, string> nameOf)
        {
            var rom = RomDocument.Current;
            int at = rom.HeaderSize + AddressOf(group, 0);
            if (!rom.IsOpen || group < 0 || !rom.CanRead(at, Stride)) return "";
            int first = Math.Min(Parts, (int)rom.Data[at]), second = Math.Min(Parts, (int)rom.Data[at + 2]);
            string one = nameOf(rom.Data[at + 1]), two = nameOf(rom.Data[at + 3]);
            if (first == 0 && second == 0) return "This group drops nothing.";
            if (first > 0 && second == Parts) return first == Parts ? $"Your party always finds both: {one} and {two}." : $"Your party always finds {two}, and {one} as well in {Percent(first)} of the battles.";
            int rest = Math.Min(second, Parts - first), none = Parts - first - rest;
            var parts = new List<string>();
            if (first > 0) parts.Add($"{one} in {Percent(first)}");
            if (rest > 0) parts.Add($"{two} in {Percent(rest)}");
            if (none > 0) parts.Add($"nothing in {Percent(none)}");
            string all = first == Parts ? $"Your party always finds {one}." : rest == Parts ? $"Your party always finds {two}." : $"Your party finds {string.Join(", ", parts.Take(parts.Count - 1))} and {parts.Last()} of the won battles.";
            return all + (rest == 0 && second > 0 ? $" So it never finds {two}: that is only possible without item 1, or with “Always”." : rest < second ? $" Both chances together are more than 100 %, so {two} is found less often than chosen." : "");
        }
    }
}
