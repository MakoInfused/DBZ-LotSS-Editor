using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>Adds to the names of some lists what is in the ROM: the beginning of a dialogue, and who is in a group.</summary>
    internal static class ListDetails
    {
        private const string Dialogues = "Dialogues", Texts = "TextEditor.Dialogues", Groups = "Groups";
        private const int Longest = 60, GroupSize = 5, NoBattler = 0xFF;

        private static readonly Dictionary<string, List<string>> _details = new Dictionary<string, List<string>>();

        public static void Connect()
        {
            ItemDetails.Find = list => list == Dialogues || list == Texts || list == Groups ? i => Get(list).ElementAtOrDefault(i) : (Func<int, string>)null;
            RomDocument.Current.Changed += (s, e) => Refresh();
            RomDocument.Current.Reset += (s, e) => Refresh();
        }

        /// <summary>Most changes have nothing to do with these lists, and filling them again takes time.</summary>
        private static void Refresh()
        {
            bool changed = false;
            foreach (string list in _details.Keys.ToList())
            {
                var before = _details[list];
                _details.Remove(list);
                changed |= !Get(list).SequenceEqual(before);
            }
            if (changed) ItemDetails.Update();
        }

        private static List<string> Get(string list)
        {
            if (_details.TryGetValue(list, out var details)) return details;
            var items = DefinitionCatalog.Find(list).Items;
            var rom = RomDocument.Current;
            return _details[list] = !rom.IsOpen ? new List<string>()
                : items.Select(i => list == Groups ? DescribeGroup(rom, i.Index) : ReadText(rom, list == Texts ? FindText(i.Address ?? 0) : FindDialogue(rom, i.Index))).ToList();
        }

        // The texts can have been moved to the expanded storage, with their whole bank.
        private static int FindText(int address)
        {
            address += DefinitionCatalog.Get(Texts).TableOffset;
            return address + TextStorage.Distance(Texts, address);
        }

        private static int FindDialogue(RomDocument rom, int number)
        {
            int table = TextStorage.Locate(GameLayout.Get("Dialogues.TextPointers") + number * 2), at = rom.HeaderSize + table;
            return rom.CanRead(at, 2) ? table & ~0x7FFF | (rom.Data[at] | rom.Data[at + 1] << 8) & 0x7FFF : -1;
        }

        private static string ReadText(RomDocument rom, int address)
        {
            if (address < 0) return null;
            string text = SkillValues.ReadText(rom.HeaderSize + address, 1);
            return text.Length <= Longest ? text : text.Substring(0, Longest).TrimEnd() + "\u2026";
        }

        private static string DescribeGroup(RomDocument rom, int number)
        {
            int at = rom.HeaderSize + GameLayout.Get("Groups.First") + number * GroupSize;
            if (!rom.CanRead(at, GroupSize)) return null;
            var names = DefinitionCatalog.Find("Battlers").Items;
            return string.Join(", ", rom.Read(at, GroupSize).Where(b => b != NoBattler).GroupBy(b => b)
                .Select(g => (g.Key < names.Count ? names[g.Key].Name : g.Key.ToString("X2")) + (g.Count() > 1 ? $" \u00D7{g.Count()}" : "")));
        }
    }
}
