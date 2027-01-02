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
    /// Where the texts of the game are and how to give them more room, from TextStorage.json.
    /// The pointers to the texts have no bank. The game takes the one of their table, so the tables of a bank move together with all of their texts.
    /// They keep their place inside of the bank, and what is left of the new bank is for longer texts.
    /// </summary>
    internal sealed class TextStorage
    {
        public const string FileName = "TextStorage.json";
        public const int BankSize = 0x8000;

        public sealed class Table
        {
            public string Offset { get; set; }
            public int Count { get; set; }

            /// <summary>Where the program has the address of the table in its bank. The table can move there to get more rows.</summary>
            public string Pointer { get; set; }

            /// <summary>More places with the same address.</summary>
            public List<string> MorePointers { get; set; }

            /// <summary>The most rows. Not needed when there cannot be more of them.</summary>
            public int Maximum { get; set; }

            /// <summary>The list with the names of the rows, when it can get more of them.</summary>
            public string RowNames { get; set; }

            /// <summary>The list which has the texts of this table directly, without a file of its own, and what they are called there.</summary>
            public string List { get; set; }
            public string Title { get; set; }

            /// <summary>Which setting for variable-width text belongs to these texts.</summary>
            public NarrowTextKinds Kind { get; set; }

            /// <summary>Every place where the game has the number of the bank.</summary>
            public List<string> BankNumbers { get; set; }

            internal int Address => HexConvert.ToInt(Offset);
        }

        public sealed class TextBank
        {
            /// <summary>The lists of the text editor for this bank.</summary>
            public List<string> Lists { get; set; }

            /// <summary>Lists with texts of this bank which have no file for them, because the tables of the game know where they are.</summary>
            public List<string> AlsoIn { get; set; } = new List<string>();

            /// <summary>The first byte of a text is its length. Otherwise there is a code at the end.</summary>
            public bool HasLength { get; set; }

            /// <summary>The longest text a moved one can have, because the game copies it to its RAM. 0 when it does not matter.</summary>
            public int MaximumLength { get; set; }
            public List<Table> Tables { get; set; }

            internal int Original => Tables[0].Address & -BankSize;
        }

        public List<TextBank> Banks { get; set; } = new List<TextBank>();

        private static TextStorage _current = new TextStorage();
        private static readonly byte[] End = { 0xFF, 0xFF };

        /// <param name="builtIn">Used when the file is missing or damaged.</param>
        /// <returns>What is wrong with the file, or null.</returns>
        public static string Load(string path, byte[] builtIn)
        {
            string problem = null;
            try
            {
                if (File.Exists(path))
                {
                    _current = Parse(File.ReadAllBytes(path));
                    return null;
                }
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException || ex is FormatException)
            {
                problem = $"{FileName}: {ex.Message}";
            }
            _current = Parse(builtIn);
            return problem;
        }

        private static TextStorage Parse(byte[] content)
        {
            var file = JsonConvert.DeserializeObject<TextStorage>(Encoding.UTF8.GetString(content).TrimStart('\uFEFF')) ?? new TextStorage();
            file.Banks = file.Banks ?? new List<TextBank>();
            foreach (var bank in file.Banks)
            {
                bank.Lists = bank.Lists ?? new List<string>();
                if (bank.Tables == null || bank.Tables.Count == 0 || bank.Tables.Any(t => t.BankNumbers == null || t.BankNumbers.Count == 0 || (t.Address & -BankSize) != bank.Original))
                    throw new FormatException("Every bank needs tables which are in the same bank, with the places of its number.");
                // Reports wrong numbers now and not when they are needed.
                foreach (string number in bank.Tables.SelectMany(t => t.BankNumbers)) HexConvert.ToInt(number);
            }
            return file;
        }

        private static IEnumerable<TextBank> FindAll(string list) => _current.Banks.Where(b => b.Lists.Concat(b.AlsoIn).Any(l => "TextEditor." + l == list)).OrderBy(b => b.Lists.Any(l => "TextEditor." + l == list) ? 0 : 1);

        /// <summary>The bank for new texts of a list.</summary>
        private static TextBank Find(string list) => FindAll(list).FirstOrDefault();

        /// <summary>The bank of a text of the list.</summary>
        /// <param name="address">Its place in the original bank.</param>
        private static TextBank Find(string list, int address) => FindAll(list).FirstOrDefault(b => b.Original == (address & -BankSize));

        /// <summary>The bank which is at this place now.</summary>
        private static TextBank FindCurrent(byte[] data, int header, string list, int address) => FindAll(list).FirstOrDefault(b => CurrentBank(data, header, b) == (address & -BankSize));

        /// <summary>Where a table is now, for its original bank. Only the ones with a pointer can be somewhere else.</summary>
        private static int Place(byte[] data, int header, Table table)
        {
            if (table.Pointer == null) return table.Address;
            int at = header + HexConvert.ToInt(table.Pointer);
            return at + 2 > data.Length || CharacterSheets.U16(data, at) < BankSize ? table.Address : table.Address & -BankSize | CharacterSheets.U16(data, at) & BankSize - 1;
        }

        private static int Rows(byte[] data, int header, Table table) => table.RowNames == null || Place(data, header, table) == table.Address ? table.Count : table.Maximum;

        /// <summary>The most bytes a text of this list can have when it is moved.</summary>
        public static int MaximumLength(string list)
        {
            var bank = Find(list);
            int most = bank != null && bank.HasLength ? 0xFF : BankSize;
            return bank == null || bank.MaximumLength <= 0 ? most : Math.Min(most, bank.MaximumLength);
        }

        private static DefinitionFile<DefinitionItem> ListFile(string list) => (DefinitionFile<DefinitionItem>)DefinitionCatalog.Get("TextEditor." + list);

        /// <summary>Headerless offset of the bank in which the game looks for the texts.</summary>
        private static int CurrentBank(byte[] data, int header, TextBank bank)
        {
            int at = header + HexConvert.ToInt(bank.Tables[0].BankNumbers[0]);
            int address = at < data.Length ? GameAddress.ToOffset(data[at] << 16 | 0x8000) & -BankSize : bank.Original;
            // Something else is there in a changed ROM.
            return address >= ExpandedStorage.NormalSize && header + address + BankSize <= data.Length ? address : bank.Original;
        }

        /// <summary>How far a text of a list was moved together with its bank.</summary>
        /// <param name="address">Headerless offset for the original bank.</param>
        public static int Distance(string list, int address)
        {
            var bank = Find(list, address);
            var rom = RomDocument.Current;
            return bank == null || !rom.IsOpen ? 0 : CurrentBank(rom.Data, rom.HeaderSize, bank) - bank.Original;
        }

        /// <summary>The kind of a text, from the first table which points to it. The first one of its bank when no table does.</summary>
        /// <param name="address">Headerless offset where the text is now.</param>
        public static NarrowTextKinds FindKind(string list, int address)
        {
            var rom = RomDocument.Current;
            var bank = !rom.IsOpen ? null : FindCurrent(rom.Data, rom.HeaderSize, list, address) ?? Find(list);
            if (bank == null) return NarrowTextKinds.None;
            int move = CurrentBank(rom.Data, rom.HeaderSize, bank) - bank.Original, value = address & BankSize - 1 | 0x8000;
            return (bank.Tables.FirstOrDefault(t => Enumerable.Range(0, Rows(rom.Data, rom.HeaderSize, t)).Any(i => CharacterSheets.U16(rom.Data, rom.HeaderSize + Place(rom.Data, rom.HeaderSize, t) + move + i * 2) == value)) ?? bank.Tables[0]).Kind;
        }

        /// <summary>Where a table with pointers to texts is now. Returns any other address as it is.</summary>
        public static int Locate(int address)
        {
            var rom = RomDocument.Current;
            var bank = _current.Banks.FirstOrDefault(b => b.Tables.Any(t => address >= t.Address && address < t.Address + Math.Max(t.Count, t.Maximum) * 2));
            if (bank == null || !rom.IsOpen) return address;
            var table = bank.Tables.First(t => address >= t.Address && address < t.Address + Math.Max(t.Count, t.Maximum) * 2);
            return address + CurrentBank(rom.Data, rom.HeaderSize, bank) - bank.Original + Place(rom.Data, rom.HeaderSize, table) - table.Address;
        }

        /// <summary>Stores a text which is too long for its place somewhere else, with everything which points to it.</summary>
        /// <param name="address">Headerless offset where it is now.</param>
        /// <param name="text">Without the length or the end.</param>
        public static void Move(string list, int address, byte[] text, IChangeSource source) => PlacePlan.Run(() =>
        {
            if (text.Length > MaximumLength(list)) throw new InvalidOperationException($"This needs {text.Length} bytes, but the game only has room for {MaximumLength(list)}.");
            var rom = RomDocument.Current;
            var work = new RomWorkspace();
            var bank = FindCurrent(work.Data, work.Header, list, address) ?? throw new InvalidOperationException("This text is not in the bank where the game looks for the texts of this list, so it cannot be moved.");
            var bytes = bank.HasLength ? new[] { (byte)text.Length }.Concat(text).ToArray() : text.Concat(End).ToArray();
            int current = address & -BankSize, place = address & BankSize - 1;

            if (!ExpandedStorage.CanStore(rom)) throw new InvalidOperationException($"This needs {bytes.Length:N0} bytes, which is more than its place has. {ExpandedStorage.Advice(rom)}");
            current = PrepareBank(work, bank);
            int target = FindPlace(work, bank, current, place, bytes.Length);
            if (target < 0) throw new InvalidOperationException($"This needs {bytes.Length:N0} bytes, but the bank for these texts is full. Make other texts of it shorter.");
            // The old place is empty now, except for what belongs to other texts.
            Clear(work, bank, current, place, place);
            work.Write(current + target, bytes);
            foreach (int pointer in Pointers(work, bank, current, place)) work.Write(pointer, HexConvert.WriteNumber(target | 0x8000, 2, Endian.Little));
            Record(work, bank, list, current, place, target, bytes.Length);
            if (DefinitionCatalog.Find(list) is IDefinitionFile file) RomNotes.Follow(work, list, bank.Original + place - file.TableOffset, bank.Original + target - file.TableOffset);
            work.Commit(source);
        });

        /// <summary>Writes the new place into the table. Names which several lists have are only there once.</summary>
        private static void Record(RomWorkspace work, TextBank bank, string list, int current, int place, int target, int length)
        {
            var table = work.ReadTable(false);
            if (table == null || target == place) return;
            var lists = bank.Lists.Select(l => "TextEditor." + l).ToList();
            // Only the lists with a file need the table to find their texts. For all others the game knows where they are.
            string module = lists.FirstOrDefault(m => AddressBook.Has(table, m, current + place))
                ?? new[] { list }.Concat(lists).FirstOrDefault(m => DefinitionCatalog.Find(m) is DefinitionFile<DefinitionItem> file
                    && file.List.Take(file.FileCount).Any(i => file.TableOffset + HexConvert.ToInt(i.Offset) == bank.Original + place && i.MovedTo == null));
            if (module == null) return;
            AddressBook.Add(table, module, current + place, bank.Original + place, new MemoryChunk(current + target, length));
            AddressBook.Remove(table, module, current + place);
            AddressBook.Remove(table, Module, current + target);
            work.Save(table);
        }

        /// <summary>The texts of the tables which are a list of their own, by their places in the original bank. Several rows can have the same one.</summary>
        public static List<KeyValuePair<int, string>> ReadTexts(string name)
        {
            var rom = RomDocument.Current;
            var texts = new List<KeyValuePair<int, string>>();
            if (!rom.IsOpen) return texts;
            foreach (var group in _current.Banks.SelectMany(b => b.Tables).Where(t => t.List == name).GroupBy(t => t.Title))
            {
                // The descriptions of the items are not a part of these texts, although a table can lead to one.
                var addresses = group.SelectMany(t => Enumerable.Range(0, t.Count).Select(i => ReadPointer(rom.Data, rom.HeaderSize, t.Address + i * 2))).Where(a => a >= 0 && texts.All(t => t.Key != a)).Distinct().ToList();
                texts.AddRange(addresses.Select((a, i) => new KeyValuePair<int, string>(a, $"{group.Key} {i + 1}")));
            }
            return texts;
        }

        /// <summary>Lets the game look for a text somewhere else. Everything which leads to the old place changes.</summary>
        /// <param name="from">The place in the original bank until now.</param>
        /// <exception cref="InvalidOperationException">The new address is not in the same bank.</exception>
        public static void PointTexts(RomWorkspace work, string name, int from, int to)
        {
            var bank = _current.Banks.First(b => b.Tables.Any(t => t.List == name));
            CheckBank(bank, to);
            int current = CurrentBank(work.Data, work.Header, bank);
            foreach (int pointer in Pointers(work, bank, current, from & BankSize - 1)) work.Write(pointer, HexConvert.WriteNumber(to & BankSize - 1 | BankSize, 2, Endian.Little));
        }

        /// <summary>The same for a row of a table.</summary>
        public static void PointRow(RomWorkspace work, string rowNames, int row, int to)
        {
            var bank = _current.Banks.First(b => b.Tables.Any(t => t.RowNames == rowNames));
            var table = bank.Tables.First(t => t.RowNames == rowNames);
            CheckBank(bank, to);
            work.Write(CurrentBank(work.Data, work.Header, bank) + Place(work.Data, work.Header, table) - bank.Original + row * 2, HexConvert.WriteNumber(to & BankSize - 1 | BankSize, 2, Endian.Little));
        }

        private static void CheckBank(TextBank bank, int address)
        {
            if ((address & -BankSize) != bank.Original) throw new InvalidOperationException($"The game only finds this text in its bank, from {HexConvert.ToAddress(bank.Original)} to {HexConvert.ToAddress(bank.Original + BankSize - 1)}.");
        }

        /// <summary>Which place in the original bank a row of a list has its text, for rows which can be new. -1 when there is none.</summary>
        public static int ReadRow(string rowNames, int row)
        {
            var rom = RomDocument.Current;
            var bank = _current.Banks.First(b => b.Tables.Any(t => t.RowNames == rowNames));
            var table = bank.Tables.First(t => t.RowNames == rowNames);
            if (!rom.IsOpen || row >= Rows(rom.Data, rom.HeaderSize, table)) return -1;
            int value = CharacterSheets.U16(rom.Data, rom.HeaderSize + CurrentBank(rom.Data, rom.HeaderSize, bank) - bank.Original + Place(rom.Data, rom.HeaderSize, table) + row * 2);
            return value < BankSize ? -1 : bank.Original | value & BankSize - 1;
        }

        /// <summary>How many rows the table has in the original game.</summary>
        public static int OriginalRows(string rowNames) => _current.Banks.SelectMany(b => b.Tables).First(t => t.RowNames == rowNames).Count;

        public static int MaximumRows(string rowNames) => _current.Banks.SelectMany(b => b.Tables).First(t => t.RowNames == rowNames).Maximum;

        /// <summary>Gives a new row a copy of the text of another one, with all of its codes.</summary>
        public static int CopyRow(RomWorkspace work, string rowNames, int row, int like)
        {
            var bank = _current.Banks.First(b => b.Tables.Any(t => t.RowNames == rowNames));
            var table = bank.Tables.First(t => t.RowNames == rowNames);
            int current = CurrentBank(work.Data, work.Header, bank), place = Value(work, current + Place(work.Data, work.Header, table) - bank.Original + like * 2) & BankSize - 1;
            var bytes = work.Data.Skip(work.Header + current + place).Take(Length(work, bank, current + place)).ToArray();
            return AddRow(work, rowNames, row, bytes);
        }

        /// <summary>Gives a new row a text of its own.</summary>
        /// <returns>The place of the text in the original bank.</returns>
        public static int AddRow(RomWorkspace work, string rowNames, int row, string content = "") =>
            AddRow(work, rowNames, row, ToBytes(_current.Banks.First(b => b.Tables.Any(t => t.RowNames == rowNames)), content));

        private static byte[] ToBytes(TextBank bank, string content)
        {
            var text = TextTable.Current.Encode(content);
            return bank.HasLength ? new[] { (byte)text.Length }.Concat(text).ToArray() : text.Concat(End).ToArray();
        }

        private static int AddRow(RomWorkspace work, string rowNames, int row, byte[] content)
        {
            var bank = _current.Banks.First(b => b.Tables.Any(t => t.RowNames == rowNames));
            var table = bank.Tables.First(t => t.RowNames == rowNames);
            int current = PrepareBank(work, bank);
            if (Place(work.Data, work.Header, table) == table.Address)
            {
                int target = FindPlace(work, bank, current, -1, table.Maximum * 2);
                if (target < 0) throw new InvalidOperationException($"More texts need {table.Maximum * 2:N0} bytes for their addresses, but the bank for these texts is full. Make some texts of it shorter.");
                work.Write(current + target, work.Data.Skip(work.Header + current + table.Address - bank.Original).Take(table.Count * 2).Concat(new byte[(table.Maximum - table.Count) * 2]).ToArray());
                work.Fill(current + table.Address - bank.Original, table.Count * 2, EmptyIn(bank, current));
                foreach (string pointer in new[] { table.Pointer }.Concat(table.MorePointers ?? new List<string>())) work.Write(HexConvert.ToInt(pointer), HexConvert.WriteNumber(target | BankSize, 2, Endian.Little));
            }
            int text = Store(work, bank, current, content);
            work.Write(current + Place(work.Data, work.Header, table) - bank.Original + row * 2, HexConvert.WriteNumber(text | BankSize, 2, Endian.Little));
            return bank.Original + text;
        }

        private static int Store(RomWorkspace work, TextBank bank, int current, byte[] bytes)
        {
            int target = FindPlace(work, bank, current, -1, bytes.Length);
            if (target < 0) throw new InvalidOperationException("The bank for these texts is full. Make some texts of it shorter.");
            work.Write(current + target, bytes);
            return target;
        }

        /// <summary>Gives the texts of a list room to grow: with expanded storage, everything in their bank moves there.</summary>
        public static void MoveAway(RomWorkspace work, string list)
        {
            PrepareBank(work, Find(list));
        }

        /// <summary>True when the texts of a list are in the expanded storage, so that their old place is not used anymore.</summary>
        public static bool IsMoved(RomWorkspace work, string list) => Find(list) is TextBank bank && CurrentBank(work.Data, work.Header, bank) != bank.Original;

        /// <summary>Makes a new text for a list, which nothing points to yet.</summary>
        /// <returns>Its place in the original bank.</returns>
        public static int AddText(RomWorkspace work, string list)
        {
            var bank = Find(list);
            int current = PrepareBank(work, bank);
            return bank.Original + Store(work, bank, current, ToBytes(bank, "New"));
        }

        /// <summary>Gives the place of a text back when nothing points to it.</summary>
        /// <param name="address">Its place in the original bank.</param>
        public static void RemoveText(RomWorkspace work, string list, int address)
        {
            var bank = Find(list);
            int current = CurrentBank(work.Data, work.Header, bank), place = address & BankSize - 1;
            if (!work.IsAdded(current + place) || Pointers(work, bank, current, place).Count > 0) return;
            Clear(work, bank, current, place, place);
        }

        /// <summary>Empties the row of a text which was removed.</summary>
        public static void RemoveRow(RomWorkspace work, string rowNames, int row)
        {
            var bank = _current.Banks.First(b => b.Tables.Any(t => t.RowNames == rowNames));
            var table = bank.Tables.First(t => t.RowNames == rowNames);
            int current = CurrentBank(work.Data, work.Header, bank), pointer = current + Place(work.Data, work.Header, table) - bank.Original + row * 2;
            int place = Value(work, pointer) & BankSize - 1;
            // The first text stands in for it, in case something still shows this number.
            work.Write(pointer, HexConvert.WriteNumber(Value(work, current + Place(work.Data, work.Header, table) - bank.Original), 2, Endian.Little));
            if (Pointers(work, bank, current, place).Count == 0) Clear(work, bank, current, place, -1);
        }

        #region Address book

        /// <summary>Where a pointer goes, as an address in the original bank. -1 when it is not one.</summary>
        /// <param name="pointer">Its place in the original bank.</param>
        public static int ReadPointer(byte[] data, int header, int pointer)
        {
            var bank = _current.Banks.FirstOrDefault(b => b.Tables.Any(t => pointer >= t.Address && pointer < t.Address + t.Count * 2));
            if (bank == null) return -1;
            var table = bank.Tables.First(t => pointer >= t.Address && pointer < t.Address + t.Count * 2);
            int value = CharacterSheets.U16(data, header + pointer + CurrentBank(data, header, bank) - bank.Original + Place(data, header, table) - table.Address);
            return value < 0x8000 ? -1 : bank.Original | value & BankSize - 1;
        }

        public static int ToOriginalBank(int original, int address) => original & -BankSize | address & BankSize - 1;

        public static IEnumerable<StoredBlock> FindStored(byte[] data, int header) => _current.Banks
            .Select(b => new StoredBlock { Module = "TextBanks", Address = CurrentBank(data, header, b), Length = BankSize, Original = b.Original }).Where(b => b.Address != b.Original);

        /// <summary>Adds the texts which are not at their first place to a new table.</summary>
        /// <param name="moved">Original and current addresses, both for the original bank.</param>
        public static void AddMoved(RomWorkspace work, AddressTable table, IReadOnlyDictionary<int, int> moved)
        {
            foreach (var bank in _current.Banks)
            {
                int current = CurrentBank(work.Data, work.Header, bank);
                if (current == bank.Original) continue;
                var done = new HashSet<int>();
                foreach (string list in bank.Lists)
                    foreach (var item in ListFile(list).List.Take(ListFile(list).FileCount))
                    {
                        int original = ListFile(list).TableOffset + HexConvert.ToInt(item.Offset);
                        if (!moved.TryGetValue(original, out int address) || !done.Add(original)) continue;
                        address += current - bank.Original;
                        AddressBook.Add(table, "TextEditor." + list, address, original, new MemoryChunk(address, Length(work, bank, address)));
                    }
            }
        }

        #endregion

        /// <summary>True when the game takes texts from the bank of this address.</summary>
        public static bool HasTexts(int address) => _current.Banks.Any(b => b.Original == (address & -BankSize));

        /// <summary>What the texts are in the table of the editor while they are in the original area.</summary>
        private const string Module = "Texts";

        /// <summary>The bank for texts which are new or longer. Without expanded storage, they stay in the one of the game, where the free places at its end are.</summary>
        private static int PrepareBank(RomWorkspace work, TextBank bank)
        {
            int current = CurrentBank(work.Data, work.Header, bank);
            if (current != bank.Original) return current;
            if (!ExpandedStorage.IsEnabled(RomDocument.Current))
                return ExpandedStorage.CanStore(RomDocument.Current) ? current : throw new InvalidOperationException("New and longer texts need space. " + ExpandedStorage.Advice(RomDocument.Current));
            // Without the table nothing would know about the new place. This also refuses the one of a newer version.
            work.ReadTable(true);
            return MoveBank(work, bank);
        }

        private static byte EmptyIn(TextBank bank, int current) => (byte)(current == bank.Original ? 0xFF : 0);

        /// <summary>Empties the place of a text, except for what belongs to others.</summary>
        /// <param name="without">The place of a text which does not count as used, or -1.</param>
        private static void Clear(RomWorkspace work, TextBank bank, int current, int place, int without)
        {
            foreach (var chunk in SpaceRegister.Remove(new[] { new MemoryChunk(place, Length(work, bank, current + place)) }, Used(work, bank, current, without)))
                work.Fill(current + chunk.Address, chunk.Length, EmptyIn(bank, current));
            var table = work.ReadTable(false);
            if (table == null || !AddressBook.Has(table, Module, current + place)) return;
            AddressBook.Remove(table, Module, current + place);
            work.Save(table);
        }

        /// <summary>Copies the tables and their texts to a bank of their own, and lets the game use it.</summary>
        private static int MoveBank(RomWorkspace work, TextBank bank)
        {
            var numbers = bank.Tables.SelectMany(t => t.BankNumbers).Select(HexConvert.ToInt).ToList();
            if (numbers.Any(n => (GameAddress.ToOffset(work.Data[work.Header + n] << 16 | 0x8000) & -BankSize) != bank.Original))
                throw new InvalidOperationException("The texts cannot be moved, because another change to the game is where it looks for them.");

            int target = work.ReserveBank("TextBanks", bank.Original);
            if (target < 0) throw new InvalidOperationException("Longer texts need an empty bank of 32 KB. " + ExpandedStorage.Advice(RomDocument.Current));
            foreach (var chunk in Used(work, bank, bank.Original, -1))
                work.Write(target + chunk.Address, work.Data.Skip(work.Header + bank.Original + chunk.Address).Take(chunk.Length).ToArray());
            byte number = (byte)(GameAddress.FromOffset(target) >> 16);
            foreach (int at in numbers) work.Write(at, new[] { number });
            FollowBank(work, bank, target);
            return target;
        }

        /// <summary>The table knows texts which were moved inside of the original bank. They are in the new bank now, at the same place there.</summary>
        private static void FollowBank(RomWorkspace work, TextBank bank, int target)
        {
            var table = work.ReadTable(false);
            if (table == null) return;
            var lists = bank.Lists.Select(l => "TextEditor." + l).Concat(new[] { Module }).ToList();
            foreach (string module in lists)
                foreach (var entry in table.Modules.Where(m => m.Key == AddressBook.Id(module)).SelectMany(m => m.Value).ToList())
                    foreach (var block in entry.Blocks.Where(b => (b.Address & -BankSize) == bank.Original).ToList())
                    {
                        if (module != Module) AddressBook.Add(table, module, block.Address, entry.Original, new MemoryChunk(target | block.Address & BankSize - 1, block.Length));
                        AddressBook.Remove(table, module, block.Address);
                        work.Fill(block.Address, block.Length, 0xFF);
                    }
            work.Save(table);
        }

        private static IEnumerable<int> Pointers(RomWorkspace work, TextBank bank, int current) =>
            bank.Tables.SelectMany(t => Enumerable.Range(0, Rows(work.Data, work.Header, t)).Select(i => current + Place(work.Data, work.Header, t) - bank.Original + i * 2));

        private static List<int> Pointers(RomWorkspace work, TextBank bank, int current, int place) =>
            Pointers(work, bank, current).Where(p => Value(work, p) == (place | 0x8000)).ToList();

        private static int Value(RomWorkspace work, int pointer) => work.Data[work.Header + pointer] | work.Data[work.Header + pointer + 1] << 8;

        /// <summary>The length of a text with everything that belongs to it.</summary>
        private static int Length(RomWorkspace work, TextBank bank, int address)
        {
            int at = work.Header + address, limit = work.Header + (address & -BankSize) + BankSize;
            if (bank.HasLength) return Math.Min(work.Data[at] + 1, limit - at);
            for (int i = at; i + 1 < limit; i++)
                if (work.Data[i] == End[0] && work.Data[i + 1] == End[1]) return i + 2 - at;
            return limit - at;
        }

        /// <summary>What is used in the bank: the tables, all texts they point to, and the ones which are only in the lists.</summary>
        /// <param name="without">The place of a text which does not count, or -1.</param>
        private static List<MemoryChunk> Used(RomWorkspace work, TextBank bank, int current, int without)
        {
            var places = Pointers(work, bank, current).Select(p => Value(work, p)).Where(v => v >= 0x8000).Select(v => v & BankSize - 1)
                .Concat(bank.Lists.Select(ListFile).SelectMany(f => f.List.Select(i => f.TableOffset + i.Address)).Where(a => (a & -BankSize) == bank.Original).Select(a => a - bank.Original));
            return places.Distinct().Where(p => p != without).Select(p => new MemoryChunk(p, Length(work, bank, current + p)))
                .Concat(bank.Tables.Select(t => new MemoryChunk(Place(work.Data, work.Header, t) - bank.Original, Rows(work.Data, work.Header, t) * 2))).OrderBy(c => c.Address).ToList();
        }

        /// <summary>A place in a bank which is only for these texts. It stays where it is when there is room behind it. In the bank of the game, it is one of the free places there.</summary>
        private static int FindPlace(RomWorkspace work, TextBank bank, int current, int place, int length)
        {
            if (current == bank.Original)
            {
                int target = work.Reserve(Module, AddressEntry.Unknown, length, current, $"Texts ({string.Join(", ", bank.Lists.Select(l => l.Split('.').Last()))})", "New or longer texts, and room for their addresses.");
                return target < 0 ? -1 : target - current;
            }
            var free = SpaceRegister.Remove(new[] { new MemoryChunk(0, BankSize) }, Used(work, bank, current, place)).Where(c => c.Length >= length).ToList();
            if (free.Any(c => c.Address <= place && c.Address + c.Length >= place + length)) return place;
            return free.OrderBy(c => c.Length).FirstOrDefault()?.Address ?? -1;
        }
    }

    /// <summary>A scope for a table with pointers to texts, which can be in another bank.</summary>
    public sealed class TextTableScope : HexScope
    {
        protected override int FindOffset() => TextStorage.Locate(Offset);
    }
}
