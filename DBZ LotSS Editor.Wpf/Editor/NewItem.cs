using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;
using HexTools.Wpf;
using Newtonsoft.Json.Linq;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// Items which the original game does not have. A new one works like one of the game: a routine gives the program the number of that one as soon as the item runs.
    /// The name, the description, the price, the settings and the portrait belong to the new item. The portraits of all items are in the settings of the routine then,
    /// because in the tables of the game other portraits follow them.
    /// </summary>
    internal static class NewItem
    {
        public const string List = "Items", Names = "TextEditor.Items", Descriptions = "TextEditor.Descriptions";

        // The settings of the routine: which item each one works like, and three tables for the portraits.
        private const int Count = 96, Pointers = Count, Palettes = Pointers + Count * 3, Halves = Palettes + Count * 2;

        /// <summary>Items of the original game. The two numbers behind them have descriptions which belong to something else.</summary>
        public static int First => GameTables.Find(List).Rows;
        public const int FirstNew = 42;

        /// <summary>The item of the game which this one works like. That is itself for the ones of the game.</summary>
        public static int BaseOf(int item)
        {
            if (item < First || !RomDocument.Current.IsOpen) return item;
            var data = GameOption.NewItems.Data;
            return item < Count && data[item] < First ? data[item] : 0;
        }

        /// <summary>The items which have code of their own.</summary>
        public static IEnumerable<SourceItem> Bases => DefinitionCatalog.Find(List).Items.Where(i => i.Index < Math.Min(First, ItemScripts.Count));

        public static void SetBase(IChangeSource source, int item, int like)
        {
            var data = GameOption.NewItems.Data;
            data[item] = (byte)like;
            GameOption.NewItems.Write(source, data);
        }

        public static void Create(RomWorkspace work, int item, int like)
        {
            string name = ((GameList)DefinitionCatalog.Find(List)).NameNew(item);
            int text = TextStorage.AddRow(work, List, item, name), description = TextStorage.CopyRow(work, "Descriptions", item, like);
            GameTables.WriteRow(work, List, item, like);

            bool isFirst = RoutineBlock.Find(work.Data, work.Header, GameOption.NewItems.Name) < 0;
            var data = GameOption.NewItems.ReadData(work);
            if (isFirst)
                for (int i = 0; i < First; i++)
                {
                    Read(work, "Portrait", i, 3).CopyTo(data, Pointers + i * 3);
                    Read(work, "PortraitPalette", i, 2).CopyTo(data, Palettes + i * 2);
                    SetBit(data, Halves, i, (work.Data[work.Header + GameLayout.Get("Items.HalfCopy") + i / 8] >> i % 8 & 1) != 0);
                }
            Array.Copy(data, Pointers + like * 3, data, Pointers + item * 3, 3);
            Array.Copy(data, Palettes + like * 2, data, Palettes + item * 2, 2);
            SetBit(data, Halves, item, (data[Halves + like / 8] >> like % 8 & 1) != 0);
            data[item] = (byte)(BaseOf(like) < ItemScripts.Count ? BaseOf(like) : 0);
            GameOption.NewItems.Write(work, data);

            var notes = RomNotes.Read(work.Data, work.Header);
            void Note(string list, int address)
            {
                if (!notes.Items.TryGetValue(list, out var items)) notes.Items[list] = items = new JArray();
                items.Add(JObject.FromObject(new DefinitionItem { Name = name, Offset = HexConvert.ToAddress(address - DefinitionCatalog.Get(list).TableOffset) }));
            }
            Note(Names, text);
            Note(Descriptions, description);
            notes.Write(work);
        }

        private static byte[] Read(RomWorkspace work, string name, int item, int length) => work.Data.Skip(work.Header + GameLayout.Get("Items." + name) + item * length).Take(length).ToArray();

        private static void SetBit(byte[] data, int start, int number, bool isOn)
        {
            int at = start + number / 8;
            data[at] = (byte)(data[at] & ~(1 << number % 8) | (isOn ? 1 : 0) << number % 8);
        }

        #region Portraits

        private static int FindRoutine(RomDocument rom) => rom.IsOpen ? RoutineBlock.Find(rom.Data, rom.HeaderSize, GameOption.NewItems.Name) : -1;

        /// <summary>Where the first pointer or palette of the items is, without the header.</summary>
        public static int FindPortraits(string name)
        {
            int block = FindRoutine(RomDocument.Current);
            return block < 0 ? GameLayout.Get("Items." + name) : block + (name == "Portrait" ? Pointers : Palettes);
        }

        /// <summary>The places of the pointers to the portraits, when the items have their own.</summary>
        public static IEnumerable<int> GraphicsPointers => FindRoutine(RomDocument.Current) < 0 ? new int[0]
            : DefinitionCatalog.Find(List).Items.Where(i => i.Enabled).Select(i => FindPortraits("Portrait") + i.Index * 3);

        /// <summary>Which of the two portraits of an entry an item has. The game has this twice for its own items, and only looks at the second one.</summary>
        public static bool IsSecond(int item)
        {
            var rom = RomDocument.Current;
            int block = FindRoutine(rom), at = rom.HeaderSize + (block < 0 ? GameLayout.Get("Items.HalfCopy") : block + Halves) + item / 8;
            return item >= 0 && rom.CanRead(at, 1) && (rom.Data[at] >> item % 8 & 1) != 0;
        }

        public static void SetSecond(IChangeSource source, int item, bool isSecond) => PlacePlan.Run(() =>
        {
            var work = new RomWorkspace();
            int block = RoutineBlock.Find(work.Data, work.Header, GameOption.NewItems.Name);
            if (block >= 0) SetBit(work.Data, work.Header + block + Halves, item, isSecond);
            if (item < First)
            {
                SetBit(work.Data, work.Header + GameLayout.Get("Items.HalfCopy"), item, isSecond);
                SetBit(work.Data, work.Header + GameLayout.Get("Portraits.Halves"), NewBattler.First + item, isSecond);
            }
            work.Commit(source);
        });

        #endregion
    }

    /// <summary>A scope for the portraits or the palettes of the items. The name is the one in GameLayout.json, without its section.</summary>
    public sealed class ItemPortraitScope : HexScope
    {
        public string Table { get; set; }
        protected override int FindOffset() => NewItem.FindPortraits(Table);
    }
}
