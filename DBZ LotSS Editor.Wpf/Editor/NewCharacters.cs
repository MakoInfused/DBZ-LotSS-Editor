using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;
using HexTools.Wpf;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// Characters of the party which the original game does not have. It only has room for 13 in its tables, its memory and its saved games, so a routine gives new ones
    /// places of their own. It is in the ROM as long as there is one of them. Three fit into the free part of the memory in which the game saves.
    /// Their names are more rows in the table of the game, and a level table is a block for each of them. See Documents/characters.md.
    /// </summary>
    internal sealed class NewCharacters : IListAddition, IGrowingList
    {
        public const string List = LevelTables.ListName, NameRows = "CharacterNames", Names = "TextEditor.Characters";

        /// <summary>The module of the level tables.</summary>
        private const string Levels = "CharacterLevels";
        private const int Most = 3, PointerLength = 3, RowLength = 11;
        private const byte Nobody = 0xFF;

        /// <summary>Where the values of the first new character are in the settings of the routine. Each value has a table with one entry for every character.</summary>
        public enum Value { Battler = 0, MaxLevel = 3, Rows = 6, Table = 9, StandsIn = 18 }

        /// <summary>Characters of the original game.</summary>
        public static int First => LevelTables.OriginalCount;
        public static int Maximum => First + Most;
        public static bool IsNew(int character) => character >= First && character < Maximum;

        #region Values

        /// <summary>Where a value is, without the header. -1 for characters of the game, and when there is no new one.</summary>
        public static int Find(byte[] data, int header, int character, Value value)
        {
            int block = IsNew(character) ? GameOption.NewCharacters.FindBlock(data, header) : -1;
            return block < 0 ? -1 : block + (int)value + (character - First) * (value == Value.Table ? PointerLength : 1);
        }

        /// <summary>Where the level table is, or -1 when there is none.</summary>
        public static int FindTable(byte[] data, int header, int character)
        {
            int at = Find(data, header, character, Value.Table);
            if (at < 0) return -1;
            int address = (int)HexConvert.ReadNumber(data.Skip(header + at).Take(PointerLength).ToArray(), Endian.Little);
            return address == 0 ? -1 : GameAddress.ToOffset(address);
        }

        public static void Set(RomWorkspace work, int character, Value value, int number)
        {
            int at = Find(work.Data, work.Header, character, value);
            if (at >= 0) work.Write(at, new[] { (byte)number });
        }

        /// <summary>Makes room for this many rows in a level table. The ones which it has already stay. 0 removes it.</summary>
        /// <exception cref="InvalidOperationException">There is no space.</exception>
        public static void SetRoom(RomWorkspace work, int character, int rows)
        {
            int old = FindTable(work.Data, work.Header, character), before = old < 0 ? 0 : work.ReadTable(false)?.Find(old)?.Length ?? 0, size = rows * RowLength;
            // A shorter table keeps its block, so nobody has to choose a place again.
            if (size > 0 && size <= before || size == before) return;
            var content = old < 0 ? new byte[0] : work.Data.Skip(work.Header + old).Take(size == 0 ? 0 : before).ToArray();
            if (old >= 0) work.Free(old);
            int table = size == 0 ? -1 : work.Reserve(Levels, AddressEntry.Unknown, size);
            if (size > 0 && table < 0) throw new InvalidOperationException($"The level table needs {size:N0} bytes. " + ExpandedStorage.Advice(RomDocument.Current));
            if (table >= 0) work.Write(table, content.Concat(new byte[size - content.Length]).ToArray());
            work.Write(Find(work.Data, work.Header, character, Value.Table), HexConvert.WriteNumber(table < 0 ? 0 : GameAddress.FromOffset(table), PointerLength, Endian.Little));
        }

        #endregion

        /// <summary>The characters of the open ROM which were added.</summary>
        public static int Count => ReadCount(RomDocument.Current.Data, RomDocument.Current.HeaderSize);

        public static int ReadCount(byte[] data, int header)
        {
            if (!RomDocument.Current.IsOpen || GameOption.NewCharacters.FindBlock(data, header) < 0) return 0;
            return RomNotes.Read(data, header).Items.TryGetValue(List, out var items) ? Math.Min(Most, items.Count) : 0;
        }

        /// <summary>The place of a name in the table of the game, where other words follow the characters.</summary>
        public static int NameRow(int character) => IsNew(character) ? TextStorage.OriginalRows(NameRows) + character - First : character;

        #region The list

        public NewCharacters()
        {
            RomDocument.Current.Reset += (s, e) => Update();
            RomDocument.Current.Changed += (s, e) => Update();
        }

        private List<CharacterItem> _items = new List<CharacterItem>();
        private string _content = "";
        public event EventHandler Changed;

        IReadOnlyList<DefinitionItem> IListAddition.Items => _items;
        IReadOnlyList<SourceItem> IItemSource.Items => Definitions.Characters.Items;

        private static string Serialize(IEnumerable<CharacterItem> items) => JsonConvert.SerializeObject(items);

        private void Update()
        {
            var rom = RomDocument.Current;
            int count = Count;
            var items = count == 0 ? new List<CharacterItem>() : RomNotes.Read(rom).Items[List].Take(count).Select(i => i.ToObject<CharacterItem>()).ToList();
            // Everything about an entry is at its level table, or at its values while it has none.
            for (int i = 0; i < items.Count; i++)
                items[i].Offset = HexConvert.ToAddress(FindTable(rom.Data, rom.HeaderSize, First + i) is int table && table >= 0 ? table : Find(rom.Data, rom.HeaderSize, First + i, Value.Battler));
            string content = Serialize(items);
            if (content == _content) return;
            _content = content;
            _items = items;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        private static void Change(string what, Action<RomWorkspace, JArray> change, Action<IChangeSource> after = null) => PlacePlan.Run(() =>
        {
            var work = new RomWorkspace();
            var notes = RomNotes.Read(work.Data, work.Header);
            var items = notes.Items.TryGetValue(List, out var list) ? list : new JArray();
            change(work, items);
            // The change can have written notes too.
            notes = RomNotes.Read(work.Data, work.Header);
            notes.Items[List] = items;
            notes.Write(work);
            var source = new ChangeSource(what, "Characters");
            RomDocument.Current.Group(source, rom =>
            {
                work.Commit(source);
                after?.Invoke(source);
            });
        });

        void IListAddition.Save(IReadOnlyList<DefinitionItem> items)
        {
            var own = items.Cast<CharacterItem>().ToList();
            if (own.Count == 0 || own.Count != Count || Serialize(own) == _content) return;
            Change("Characters", (work, notes) =>
            {
                notes.Clear();
                foreach (var item in own) notes.Add(Note(item.Name, item.MapSprites));
            });
        }

        /// <summary>The address is in the ROM anyway.</summary>
        private static JObject Note(string name, List<string> sprites) => JObject.FromObject(new CharacterItem { Name = name, Offset = "0x000000", MapSprites = sprites });

        void IListAddition.Add(DefinitionItem like) => Add(Definitions.Characters.List.ToList().IndexOf(like as CharacterItem));
        void IListAddition.Remove(int number) => Remove(First + number);

        public int Add(int like)
        {
            var rom = RomDocument.Current;
            if (!rom.IsOpen) throw new InvalidOperationException("Open a ROM first. New characters are stored in it.");
            if (!ExpandedStorage.CanStore(rom)) throw new InvalidOperationException("A new character needs a routine and some values in the ROM. " + ExpandedStorage.Advice(rom));
            int character = First + Count;
            if (character >= Maximum) throw new InvalidOperationException($"There cannot be more than {Maximum} characters. The memory in which the game saves has no room for more.");
            Change("Add", (work, items) =>
            {
                Create(work, character, Math.Max(0, like));
                items.Add(Note($"New character {character - First + 1}", null));
            }, source =>
            {
                // Items have copies of their commands. Writing them again gives them the current code, which knows about new characters.
                if (ItemScripts.IsEnabled) ItemScripts.Library.Edit(source, p => { });
            });
            return character;
        }

        private static void Create(RomWorkspace work, int character, int like)
        {
            var option = GameOption.NewCharacters;
            var data = option.ReadData(work);
            option.Write(work, data);
            string name = "New " + (character - First + 1);
            int text = TextStorage.AddRow(work, NameRows, NameRow(character), name);
            var notes = RomNotes.Read(work.Data, work.Header);
            if (!notes.Items.TryGetValue(Names, out var names)) notes.Items[Names] = names = new JArray();
            names.Add(JObject.FromObject(new DefinitionItem { Name = name, Offset = HexConvert.ToAddress(text - DefinitionCatalog.Get(Names).TableOffset) }));
            notes.Write(work);

            // These were made for 13 characters in older versions.
            if (GameOption.BigPower.FindBlock(work.Data, work.Header) >= 0) GameOption.BigPower.Write(work, GameOption.BigPower.ReadData(work));
            foreach (var routine in CommandRoutine.All) routine.Update(work);
            LevelTables.Create(work, character, like);
        }

        public bool CanRemove(int index) => Count > 0 && index == First + Count - 1;

        public void Remove(int index)
        {
            if (!CanRemove(index)) throw new InvalidOperationException("Only the last one can be removed, because the others would get another number.");
            Change("Remove", (work, items) =>
            {
                LevelTables.Clear(work, index);
                int text = TextStorage.ReadRow(NameRows, NameRow(index));
                TextStorage.RemoveRow(work, NameRows, NameRow(index));
                int offset = DefinitionCatalog.Get(Names).TableOffset;
                var notes = RomNotes.Read(work.Data, work.Header);
                var name = notes.Items.TryGetValue(Names, out var names) ? names.FirstOrDefault(n => offset + HexConvert.ToInt((string)n["Offset"]) == text) : null;
                if (name != null)
                {
                    name.Remove();
                    notes.Write(work);
                    TextStorage.RemoveText(work, Names, text);
                }
                Leave(work, index);
                items.Last.Remove();
                if (items.Count == 0) GameOption.NewCharacters.Write(work, null);
            });
        }

        /// <summary>Nobody can start with a character who is gone.</summary>
        private static void Leave(RomWorkspace work, int character)
        {
            int first = GameLayout.Get("Global.Party1"), second = GameLayout.Get("Global.Party2");
            foreach (int place in new[] { first, second })
                if (work.Data[work.Header + place] == character) work.Write(place, new[] { (byte)(work.Data[work.Header + first + second - place] == 0 ? 2 : 0) });
            var party = GameOption.StartingParty;
            if (party.FindBlock(work.Data, work.Header) < 0) return;
            var data = party.ReadData(work);
            var members = Enumerable.Range(0, data.Length / 2).Where(m => data[m * 2] != character && data[m * 2] != Nobody).SelectMany(m => new[] { data[m * 2], data[m * 2 + 1] }).ToList();
            bool isEmpty = members.Count == 0;
            while (members.Count < data.Length) members.AddRange(new byte[] { Nobody, 1 });
            party.Write(work, isEmpty ? null : members.ToArray());
        }

        public bool Rename(int index, string name) => !string.IsNullOrWhiteSpace(name) && Definitions.Characters.Rename(index, name);

        #endregion
    }

    /// <summary>A scope for the names of the characters. New ones are behind the other words in the table.</summary>
    public sealed class CharacterNameScope : HexScope
    {
        protected override int FindOffset()
        {
            int character = LevelTables.SelectedBy(this);
            return TextStorage.Locate(Offset + (NewCharacters.NameRow(character) - character) * Stride);
        }
    }
}
