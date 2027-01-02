using System.Collections.Generic;
using System.Linq;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// What the game shows when a dialogue is started by its number: one or more texts. Each number is a list of words with 2 bytes.
    /// Dxxx chooses one of several lists of texts, numbers below 1000 are texts of it, other words are commands, and FFFF is the end.
    /// </summary>
    internal static class Conversations
    {
        public const string ListName = "Conversations";
        private const int End = 0xFFFF, Longest = 64, FirstCommand = 0x1000, ChooseList = 0xD;
        private static List<PickerItem> _items;

        static Conversations()
        {
            RomDocument.Current.Changed += (s, e) => _items = null;
            RomDocument.Current.Reset += (s, e) => _items = null;
        }

        /// <summary>All of them with their texts, from the ROM.</summary>
        public static PickerList List => new PickerList { Items = _items ?? (_items = Read()) };

        private static int Word(int at) => RomDocument.Current.CanRead(at, 2) ? RomDocument.Current.Data[at] | RomDocument.Current.Data[at + 1] << 8 : End;

        private static List<PickerItem> Read()
        {
            var rom = RomDocument.Current;
            int table = rom.HeaderSize + GameLayout.Get("Conversations.Pointers"), dialogues = GameLayout.Get("Conversations.KindOfDialogues");
            return Enumerable.Range(0, rom.IsOpen ? GameLayout.Get("Conversations.Count") : 0).Select(number =>
            {
                int kind = 0, at = (table - rom.HeaderSize & ~0x7FFF) + rom.HeaderSize + (Word(table + number * 2) & 0x7FFF);
                var texts = new List<string>();
                bool canEdit = false;
                for (int i = 0; i < Longest && Word(at) is int word && word != End; i++, at += 2)
                {
                    if (word >> 12 == ChooseList) kind = word & 0xFF;
                    else if (word < FirstCommand && ReadText(kind, word) is string text && text.Length > 0)
                    {
                        texts.Add(text);
                        canEdit |= kind == dialogues;
                    }
                }
                return new PickerItem
                {
                    Number = number,
                    Name = texts.Count == 0 ? "(No text)" : string.Join(" / ", texts),
                    Description = texts.Count == 0 ? null : canEdit ? "This text can be changed on the page Text: Dialogues." : "This text can be changed on the pages Text: Dialogues and Text: Messages."
                };
            }).ToList();
        }

        /// <summary>The game has a list of the lists of texts, with 3 bytes for each.</summary>
        private static string ReadText(int kind, int number)
        {
            var rom = RomDocument.Current;
            int entry = rom.HeaderSize + GameLayout.Get("Conversations.TextTables") + kind * 3;
            if (!rom.CanRead(entry, 3)) return null;
            int list = GameAddress.ToOffset((int)HexConvert.ReadNumber(rom.Read(entry, 3), Endian.Little));
            int start = rom.HeaderSize + (list & ~0x7FFF) + (Word(rom.HeaderSize + list + number * 2) & 0x7FFF);
            return SkillValues.ReadText(start, kind == GameLayout.Get("Conversations.KindOfBattle") ? 2 : 1);
        }
    }
}
