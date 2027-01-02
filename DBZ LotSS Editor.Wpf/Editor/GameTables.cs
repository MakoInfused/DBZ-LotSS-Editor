using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using HexTools.Core;
using HexTools.Wpf;
using Newtonsoft.Json;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// Tables of the game which can have more rows than the original. There is no room behind them, so they move to the expanded storage with room for as many
    /// rows as the game can use, and the program gets the new address. GameTables.json has the tables and every place of the program which uses them.
    /// </summary>
    internal static class GameTables
    {
        public const string FileName = "GameTables.json", Module = "GameTables";
        public const int BankSize = 0x8000;

        /// <summary>A place in the program with an address of the table.</summary>
        public sealed class Reference
        {
            /// <summary>Where the number is, without the instruction in front of it.</summary>
            [JsonConverter(typeof(HexNumberConverter))] public int At { get; set; }

            /// <summary>What it points to in the original game, when that is not the first byte of the table.</summary>
            [JsonConverter(typeof(HexNumberConverter))] public int? Target { get; set; }

            /// <summary>Where the program has the number of the bank, when it is not behind the address.</summary>
            [JsonConverter(typeof(HexNumberConverter))] public int? Bank { get; set; }
        }

        /// <summary>What the rows of a table point to: lists in the same bank as the table. They have a code at their end, or their length in front of them.</summary>
        public sealed class Contents
        {
            /// <summary>The most entries a list can have.</summary>
            public int Room { get; set; }
            [JsonConverter(typeof(HexNumberConverter))] public int End { get; set; }

            /// <summary>The list of a new row, without its end. Without it a new row gets a copy.</summary>
            public string New { get; set; }

            /// <summary>For lists with their length in front: the bytes of each value. All first values come first, then all second ones. Without it an entry is one byte.</summary>
            public List<int> Columns { get; set; }

            /// <summary>True when all lists have the same length and nothing else. The room is in bytes then.</summary>
            public bool IsFixed { get; set; }

            internal int Size => IsFixed ? Room : 1 + Room * (Columns?.Sum() ?? 1);
        }

        public sealed class Table
        {
            [JsonConverter(typeof(HexNumberConverter))] public int Offset { get; set; }
            public int Stride { get; set; }

            /// <summary>The bytes of a new row. Without them it is a copy.</summary>
            public string New { get; set; }

            /// <summary>For a table which older versions of the editor did not know: the bytes for the entries which they have added.</summary>
            public string Missing { get; set; }
            public Contents Contents { get; set; }
            public List<Reference> References { get; set; }

            /// <summary>How many rows share a byte. The first of them has the upper bits.</summary>
            public int PerByte { get; set; } = 1;

            /// <summary>The first of them has the lower bits instead.</summary>
            public bool IsLowFirst { get; set; }

            /// <summary>The row which is at the start of this table. It has nothing for the ones before.</summary>
            public int FirstRow { get; set; }

            /// <summary>Places of the program which older versions of the editor took for this table, although they have another one.</summary>
            public List<Reference> Former { get; set; } = new List<Reference>();

            /// <summary>For a table which has to stay in its bank: a place which is not used anymore when the names of these entries were moved.</summary>
            [JsonConverter(typeof(HexNumberConverter))] public int? Place { get; set; }

            /// <summary>The name of an address in GameLayout.json which stands for the bank of the table.</summary>
            public string BankName { get; set; }

            internal GrowingTable Owner;
            internal int Rows => Owner.Rows;
            internal int Length => (Rows - FirstRow + PerByte - 1) / PerByte * Stride;
            internal int Size => (Owner.Maximum - FirstRow + PerByte - 1) / PerByte * Stride + (Contents == null ? 0 : Owner.Maximum * Contents.Size);
        }

        public sealed class GrowingTable
        {
            /// <summary>The list with the names of the rows.</summary>
            public string List { get; set; }

            /// <summary>Rows of the original game.</summary>
            public int Rows { get; set; }

            /// <summary>The most rows the game can use, because of the size of its numbers.</summary>
            public int Maximum { get; set; }
            public List<Table> Tables { get; set; }
        }

        private static List<GrowingTable> _tables = new List<GrowingTable>();

        /// <summary>The routines of the editor which use one of the tables.</summary>
        private static List<string> _routines = new List<string>();
        private static Dictionary<Table, int> _moved = new Dictionary<Table, int>();
        private static bool _isCurrent;

        /// <summary>Raised when a table is at another place than before.</summary>
        public static event EventHandler Moved;

        /// <returns>What is wrong with the file, or null.</returns>
        public static string Load(string path, byte[] builtIn)
        {
            string problem = null;
            try
            {
                if (File.Exists(path))
                {
                    _tables = Parse(File.ReadAllBytes(path));
                    return null;
                }
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException || ex is FormatException)
            {
                problem = $"{FileName}: {ex.Message}";
            }
            _tables = Parse(builtIn);
            return problem;
        }

        private static List<GrowingTable> Parse(byte[] content)
        {
            var file = JsonConvert.DeserializeAnonymousType(Encoding.UTF8.GetString(content).TrimStart('\uFEFF'), new { Routines = new List<string>(), Lists = new List<GrowingTable>() });
            var tables = file?.Lists ?? new List<GrowingTable>();
            _routines = file?.Routines ?? new List<string>();
            foreach (var owner in tables)
                foreach (var table in owner.Tables ?? throw new FormatException($"{owner.List} has no tables."))
                {
                    if (table.Stride <= 0 || table.References == null || table.References.Count == 0 || owner.Maximum < owner.Rows) throw new FormatException($"A table of {owner.List} is not complete.");
                    table.Owner = owner;
                }
            return tables;
        }

        public static GrowingTable Find(string list) => _tables.FirstOrDefault(t => t.List == list);

        /// <summary>Lets the addresses follow the ROM. Call this before anything else listens to it.</summary>
        public static void Attach(RomDocument rom)
        {
            rom.Reset += (s, e) => Update(rom);
            rom.Changed += (s, e) => Update(rom);
        }

        private static void Update(RomDocument rom)
        {
            _isCurrent = false;
            var moved = rom.IsOpen ? FindMoved(rom.Data, rom.HeaderSize) : new Dictionary<Table, int>();
            _isCurrent = true;
            if (moved.Count == _moved.Count && moved.All(m => _moved.TryGetValue(m.Key, out int at) && at == m.Value)) return;
            _moved = moved;
            Moved?.Invoke(null, EventArgs.Empty);
        }

        private static Dictionary<Table, int> FindMoved(byte[] data, int header)
        {
            if (data == RomDocument.Current.Data && _isCurrent) return _moved;
            var result = new Dictionary<Table, int>();
            // The program has the addresses as well, but routines of the editor can be in their place.
            var places = AddressBook.ReadTable(data, header) is AddressTable list ? AddressBook.FindMoved(list, Module) : new Dictionary<int, int>();
            foreach (var table in _tables.SelectMany(t => t.Tables))
            {
                if (table.Place is int place && IsAt(data, header, table, place) || places.TryGetValue(table.Offset, out place)) result.Add(table, place);
            }
            return result;
        }

        private static bool IsAt(byte[] data, int header, Table table, int place)
        {
            var reference = table.References[0];
            int bank = reference.Bank ?? reference.At + 2;
            return header + Math.Max(bank, reference.At + 1) < data.Length
                && GameAddress.ToOffset(data[header + bank] << 16 | CharacterSheets.U16(data, header + reference.At)) == (reference.Target ?? table.Offset) - table.Offset + place;
        }

        /// <summary>Where something is now which is in one of the tables in the original game. Returns any other address as it is.</summary>
        public static int Locate(string name, int address)
        {
            foreach (var moved in _moved)
            {
                var table = moved.Key;
                if (address >= table.Offset && address < table.Offset + table.Length) return address - table.Offset + moved.Value;
                if (table.BankName == name) return address + (moved.Value & -BankSize) - (table.Offset & -BankSize);
            }
            return address;
        }

        /// <summary>True when an older version of the editor has added entries to this list, but did not know all of its tables.</summary>
        public static bool IsIncomplete(RomDocument rom, string list)
        {
            if (!rom.IsOpen) return false;
            var tables = Find(list).Tables;
            int moved = tables.Count(_moved.ContainsKey);
            return moved > 0 && moved < tables.Count && tables.Any(t => t.Missing != null && !_moved.ContainsKey(t) || FindFormer(rom.Data, rom.HeaderSize, t).Count > 0);
        }

        /// <summary>Gives the list the tables which are missing.</summary>
        public static void Complete(IChangeSource source, string list) => PlacePlan.Run(() =>
        {
            var work = new RomWorkspace();
            // These go back to the tables of the game, which are still there.
            foreach (var reference in Find(list).Tables.SelectMany(t => FindFormer(work.Data, work.Header, t)).ToList())
                work.Write(reference.At, HexConvert.WriteNumber(GameAddress.FromOffset(reference.Target.Value), 3, Endian.Little));
            Move(work, Find(list));
            work.Commit(source);
        });

        private static List<Reference> FindFormer(byte[] data, int header, Table table) => FindMoved(data, header).TryGetValue(table, out int place)
            ? table.Former.Where(r => GameAddress.ToOffset(data[header + r.At + 2] << 16 | CharacterSheets.U16(data, header + r.At)) == place + r.Target - table.Offset).ToList() : new List<Reference>();

        /// <summary>Moves the tables of a list when they are still at their original place.</summary>
        /// <returns>Where they are now.</returns>
        public static Dictionary<Table, int> Move(RomWorkspace work, GrowingTable owner)
        {
            var places = FindMoved(work.Data, work.Header).Where(m => m.Key.Owner == owner).ToDictionary(m => m.Key, m => m.Value);
            bool hasMoved = false;
            foreach (var table in owner.Tables.Where(t => !places.ContainsKey(t)))
            {
                foreach (var reference in table.References)
                {
                    int target = reference.Target ?? table.Offset, bank = reference.Bank ?? reference.At + 2;
                    // The options of the editor give the program back what was there, with the new address then.
                    if (GameOption.Covers(work, reference.At)) continue;
                    if (GameAddress.ToOffset(work.Data[work.Header + bank] << 16 | CharacterSheets.U16(work.Data, work.Header + reference.At)) != target)
                        throw new InvalidOperationException($"The program was changed at 0x{reference.At:X6}, where it uses this table. So the table cannot get more entries in this ROM.");
                }
                // The old place of the names is only empty when they are in a bank of their own.
                bool hasPlace = table.Place != null && TextStorage.IsMoved(work, "TextEditor." + owner.List);
                int place = hasPlace ? table.Place.Value : work.Reserve(Module, table.Offset, table.Size, table.Place == null ? -1 : table.Offset & -BankSize,
                    $"Larger tables ({StoragePlaces.TitleOf(owner.List)})", $"The tables of the game have no room for more. They are copied once, and then there is room for {owner.Maximum} entries.");
                if (place < 0) throw new InvalidOperationException($"More entries need {table.Size:N0} bytes. " + ExpandedStorage.Advice(RomDocument.Current));
                work.Write(place, new byte[table.Size]);
                // Entries which were added before the editor knew this table.
                for (int row = table.Rows; table.Missing != null && row < owner.Maximum; row++) work.Write(place + row * table.Stride, HexConvert.FromHexString(table.Missing));
                work.Write(place, Bytes(work, table.Offset, table.Length));
                if (table.Contents != null) MoveContents(work, table, place);
                foreach (var reference in table.References.Where(r => !GameOption.Covers(work, r.At)))
                {
                    int address = GameAddress.FromOffset((reference.Target ?? table.Offset) - table.Offset + place);
                    work.Write(reference.At, HexConvert.WriteNumber(address & 0xFFFF, 2, Endian.Little));
                    work.Write(reference.Bank ?? reference.At + 2, new[] { (byte)(address >> 16) });
                }
                places.Add(table, place);
                hasMoved = true;
            }
            if (hasMoved) RetargetRoutines(work);
            return places;
        }

        /// <summary>LDA with a whole address and X, which is how the routines of the editor read the tables of the game.</summary>
        private const byte LoadLong = 0xBF;

        /// <summary>Changes the addresses of tables in program code to the ones where they are in this ROM.</summary>
        /// <param name="address">Where the bytes are in the program, for the places in <see cref="Table.References"/>. -1 for a routine.</param>
        public static byte[] Retarget(byte[] data, int header, byte[] code, int address = -1)
        {
            code = (byte[])code.Clone();
            foreach (var moved in FindMoved(data, header))
            {
                int first = moved.Key.Offset, last = first + moved.Key.Stride, distance = moved.Value - first;
                void Change(int at)
                {
                    int target = GameAddress.ToOffset(code[at + 2] << 16 | code[at + 1] << 8 | code[at]);
                    if (target >= first && target < last) HexConvert.WriteNumber(GameAddress.FromOffset(target + distance), 3, Endian.Little).CopyTo(code, at);
                }
                for (int i = 0; address < 0 && i + 3 < code.Length; i++)
                    if (code[i] == LoadLong) Change(i + 1);
                foreach (var reference in moved.Key.References.Where(r => address >= 0 && r.At >= address && r.At + (r.Bank == null ? 3 : 2) <= address + code.Length))
                {
                    int number = reference.Bank ?? reference.At + 2;
                    if (number >= address && number < address + code.Length)
                    {
                        // The number of the bank can be somewhere else.
                        int target = GameAddress.FromOffset((reference.Target ?? first) + distance);
                        code[reference.At - address] = (byte)target;
                        code[reference.At - address + 1] = (byte)(target >> 8);
                        code[number - address] = (byte)(target >> 16);
                    }
                }
            }
            return code;
        }

        /// <summary>Routines which are in the ROM already look into the tables too.</summary>
        private static void RetargetRoutines(RomWorkspace work)
        {
            var table = work.ReadTable(false);
            var blocks = _routines.Select(name => AddressBook.FindBlock(table, name)).Where(at => at >= 0).Select(at => new MemoryChunk(at, table.Find(at).Length)).Concat(new[] { BattlerForms.Check })
                // The user can also have them in the original area, which the table does not know.
                .Concat(GameOption.Movable.Select(o => o.FindBlock(work.Data, work.Header)).Where(at => at >= 0 && at < ExpandedStorage.NormalSize).Select(at => RoutineBlock.FindSpace(work.Data, work.Header, at))).ToList();
            foreach (var block in blocks) work.Write(block.Address, Retarget(work.Data, work.Header, Bytes(work, block.Address, block.Length)));
        }

        private static byte[] Bytes(RomWorkspace work, int address, int length) => work.Data.Skip(work.Header + address).Take(length).ToArray();

        // Every row has its own room behind the table. Rows which share a list in the original game go on with that.
        private static int Slot(Table table, int place, int row) => place + table.Owner.Maximum * table.Stride + row * table.Contents.Size;

        private static void MoveContents(RomWorkspace work, Table table, int place)
        {
            var done = new Dictionary<int, int>();
            for (int row = 0; row < table.Rows; row++)
            {
                int pointer = CharacterSheets.U16(work.Data, work.Header + table.Offset + row * table.Stride);
                if (!done.TryGetValue(pointer, out int first))
                {
                    done.Add(pointer, first = row);
                    WriteContents(work, table, place, row, ReadContents(work, table, (table.Offset & -BankSize) + (pointer & BankSize - 1)));
                }
                Point(work, table, place, row, first);
            }
        }

        // Lists with a length have it as their first byte here too.
        private static byte[] ReadContents(RomWorkspace work, Table table, int at)
        {
            var contents = table.Contents;
            if (contents.IsFixed) return Bytes(work, at, contents.Room);
            if (contents.Columns == null) return Bytes(work, at, contents.Room).TakeWhile(b => b != contents.End).ToArray();
            int count = work.Data[work.Header + at];
            if (count > contents.Room) throw new InvalidOperationException($"The list at 0x{at:X6} has {count} entries, but there is only room for {contents.Room}.");
            return Bytes(work, at, 1 + count * contents.Columns.Sum());
        }

        private static void WriteContents(RomWorkspace work, Table table, int place, int slot, byte[] list) => Fill(work, table, Slot(table, place, slot), list);

        private static void Fill(RomWorkspace work, Table table, int at, byte[] list) =>
            work.Write(at, list.Concat(Enumerable.Repeat((byte)table.Contents.End, table.Contents.Size - list.Length)).ToArray());

        private static void Point(RomWorkspace work, Table table, int place, int row, int slot) =>
            work.Write(place + row * table.Stride, HexConvert.WriteNumber(GameAddress.FromOffset(Slot(table, place, slot)) & 0xFFFF, 2, Endian.Little));

        /// <summary>Fills a new row of all tables of a list.</summary>
        /// <param name="like">The row to copy where the file has no bytes for a new one.</param>
        public static void WriteRow(RomWorkspace work, string list, int row, int like)
        {
            var owner = Find(list);
            foreach (var place in Move(work, owner))
            {
                var table = place.Key;
                if (table.Contents != null)
                {
                    WriteContents(work, table, place.Value, row, table.Contents.New != null ? HexConvert.FromHexString(table.Contents.New) : ReadContents(work, table, ContentsAt(work, table, place.Value, like)));
                    Point(work, table, place.Value, row, row);
                }
                else if (table.PerByte > 1)
                {
                    int bits = 8 / table.PerByte, mask = (1 << bits) - 1;
                    int Shift(int n) => table.IsLowFirst ? bits * (n % table.PerByte) : 8 - bits * (n % table.PerByte + 1);
                    int number = row - table.FirstRow, from = like - table.FirstRow;
                    if (number < 0 || from < 0) continue;
                    int to = place.Value + number / table.PerByte, value = Bytes(work, place.Value + from / table.PerByte, 1)[0] >> Shift(from) & mask;
                    work.Write(to, new[] { (byte)(Bytes(work, to, 1)[0] & ~(mask << Shift(number)) | value << Shift(number)) });
                }
                else work.Write(place.Value + row * table.Stride, table.New != null ? HexConvert.FromHexString(table.New) : Bytes(work, place.Value + like * table.Stride, table.Stride));
            }
        }

        public static int ContentsAt(RomWorkspace work, Table table, int place, int row) => place & -BankSize | CharacterSheets.U16(work.Data, work.Header + place + row * table.Stride) & BankSize - 1;

        /// <summary>Changes the number of entries in the list of a row. All rows which share it change.</summary>
        public static void ResizeContents(IChangeSource source, string list, int row, int count, Action<RomWorkspace> prepare = null) => PlacePlan.Run(() =>
        {
            var work = new RomWorkspace();
            prepare?.Invoke(work);
            var place = Move(work, Find(list)).First(p => p.Key.Contents != null);
            var table = place.Key;
            int at = ContentsAt(work, table, place.Value, row);
            var now = ReadContents(work, table, at);
            var columns = table.Contents.Columns;
            int before = columns == null ? now.Length : now[0], start = columns == null ? 0 : 1;
            count = Math.Max(1, Math.Min(count, table.Contents.Room));
            if (before == count) return;
            var changed = new List<byte>();
            if (columns != null) changed.Add((byte)count);
            foreach (int length in columns ?? new List<int> { 1 })
            {
                // More entries begin like the last one.
                for (int i = 0; i < count; i++) changed.AddRange(now.Skip(start + Math.Min(i, before - 1) * length).Take(length));
                start += before * length;
            }
            Fill(work, table, at, changed.ToArray());
            work.Commit(source);
        });
    }

    /// <summary>A list of the game with the names from its file, and more entries which are in the ROM.</summary>
    internal sealed class GameList : IGrowingList
    {
        private readonly string _name, _title;
        private readonly List<string> _original;
        private SortedDictionary<int, string> _names = new SortedDictionary<int, string>();

        /// <summary>The most entries. The same number as in the file when there cannot be more.</summary>
        public Func<int> Maximum { get; set; }

        /// <summary>A part of the names from the file which is only true in the original game, and when it is not.</summary>
        public string Remark { get; set; }
        public Func<bool> HidesRemark { get; set; } = () => false;
        private bool _hidesRemark;

        /// <summary>The first number for a new entry, when it is not the one behind the last entry of the game.</summary>
        public int FirstNew { get; set; }

        /// <summary>Writes the data of a new entry. Gets its number and the one of the entry which is selected.</summary>
        public Action<RomWorkspace, int, int> Create { get; set; }

        /// <summary>Cleans up after an entry which was removed. Without it the data stays where it is, for everything which still uses the number.</summary>
        public Action<RomWorkspace, int> Delete { get; set; }

        /// <param name="title">What an entry is, for the names of new ones.</param>
        public GameList(string name, string title, IEnumerable<string> names)
        {
            _name = name;
            _title = title;
            _original = names.ToList();
            Maximum = () => GameTables.Find(name)?.Maximum ?? _original.Count;
            Create = (work, index, like) => GameTables.WriteRow(work, name, index, like);
            Fill();
            RomDocument.Current.Reset += (s, e) => Update();
            RomDocument.Current.Changed += (s, e) => Update();
        }

        public IReadOnlyList<SourceItem> Items { get; private set; }
        public event EventHandler Changed;

        private void Update()
        {
            var names = RomNotes.Read(RomDocument.Current).NamesOf(_name);
            bool hidesRemark = HidesRemark();
            if (names.SequenceEqual(_names) && hidesRemark == _hidesRemark) return;
            _hidesRemark = hidesRemark;
            _names = names;
            Fill();
            Changed?.Invoke(this, EventArgs.Empty);
        }

        private void Fill()
        {
            int count = Math.Max(_original.Count, _names.Count == 0 ? 0 : _names.Keys.Last() + 1);
            Items = Enumerable.Range(0, count).Select(i => _names.TryGetValue(i, out string name) ? new SourceItem(i, name, null)
                : i < _original.Count ? new SourceItem(i, _hidesRemark ? _original[i].Replace(Remark, "") : _original[i], null) : new SourceItem(i, "", null, false)).ToList();
        }

        /// <param name="before">What can write notes of its own.</param>
        private void Change(string what, Action<RomWorkspace, SortedDictionary<int, string>> change, Action<RomWorkspace> before = null) => PlacePlan.Run(() =>
        {
            var work = new RomWorkspace();
            before?.Invoke(work);
            var notes = RomNotes.Read(work.Data, work.Header);
            change(work, notes.NamesOf(_name));
            notes.Write(work);
            work.Commit(new ChangeSource(what, _name));
        });

        public int Add(int like)
        {
            var rom = RomDocument.Current;
            if (!rom.IsOpen) throw new InvalidOperationException("Open a ROM first. New entries are stored in it.");
            if (!ExpandedStorage.CanStore(rom)) throw new InvalidOperationException("New entries need space in the ROM. " + ExpandedStorage.Advice(rom));
            int index = Enumerable.Range(Math.Max(_original.Count, FirstNew), 0x10000).First(i => !_names.ContainsKey(i));
            if (index >= Maximum()) throw new InvalidOperationException($"The game cannot use more than {Maximum()} entries of this list.");
            Change("Add", (work, names) => names[index] = NameNew(index), work => Create(work, index, Math.Max(0, like)));
            return index;
        }

        public string NameNew(int index) => $"New {_title} {index - Math.Max(_original.Count, FirstNew) + 1}";

        public bool CanRemove(int index) => index >= _original.Count && _names.ContainsKey(index);

        public void Remove(int index)
        {
            if (CanRemove(index)) Change("Remove", (work, names) =>
            {
                Delete?.Invoke(work, index);
                names.Remove(index);
            });
        }

        public bool Rename(int index, string name)
        {
            if (string.IsNullOrWhiteSpace(name) || Items[index].Name == name) return false;
            if (!ExpandedStorage.CanStore(RomDocument.Current)) throw new InvalidOperationException("Names are stored in the ROM, which needs space. " + ExpandedStorage.Advice(RomDocument.Current));
            Change("Rename", (work, names) =>
            {
                if (index < _original.Count && _original[index] == name) names.Remove(index);
                else names[index] = name;
            });
            return true;
        }
    }
}
