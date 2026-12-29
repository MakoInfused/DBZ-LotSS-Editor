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
        private const int BankSize = 0x8000;

        public sealed class Table
        {
            public string Offset { get; set; }
            public int Count { get; set; }

            /// <summary>Every place where the game has the number of the bank.</summary>
            public List<string> BankNumbers { get; set; }

            internal int Address => HexConvert.ToInt(Offset);
        }

        public sealed class TextBank
        {
            /// <summary>The lists of the text editor for this bank.</summary>
            public List<string> Lists { get; set; }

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

        private static TextBank Find(string list) => _current.Banks.FirstOrDefault(b => b.Lists.Any(l => "TextEditor." + l == list));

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
            int address = at < data.Length ? HexConvert.SnesToPc(data[at] << 16 | 0x8000) & -BankSize : bank.Original;
            // Something else is there in a changed ROM.
            return address >= ExpandedStorage.NormalSize && header + address + BankSize <= data.Length ? address : bank.Original;
        }

        /// <summary>How far a text of a list was moved together with its bank.</summary>
        /// <param name="address">Headerless offset for the original bank.</param>
        public static int Distance(string list, int address)
        {
            var bank = Find(list);
            var rom = RomDocument.Current;
            return bank == null || !rom.IsOpen || (address & -BankSize) != bank.Original ? 0 : CurrentBank(rom.Data, rom.HeaderSize, bank) - bank.Original;
        }

        /// <summary>Where a table with pointers to texts is now. Returns any other address as it is.</summary>
        public static int Locate(int address)
        {
            var rom = RomDocument.Current;
            var bank = _current.Banks.FirstOrDefault(b => b.Tables.Any(t => address >= t.Address && address < t.Address + t.Count * 2));
            return bank == null || !rom.IsOpen ? address : address + CurrentBank(rom.Data, rom.HeaderSize, bank) - bank.Original;
        }

        /// <summary>Stores a text which is too long for its place somewhere else, with everything which points to it.</summary>
        /// <param name="address">Headerless offset where it is now.</param>
        /// <param name="text">Without the length or the end.</param>
        public static void Move(string list, int address, byte[] text, IChangeSource source)
        {
            var bank = Find(list) ?? throw new InvalidOperationException($"{FileName} has nothing about this list, so the text cannot be moved.");
            if (text.Length > MaximumLength(list)) throw new InvalidOperationException($"This needs {text.Length} bytes, but the game only has room for {MaximumLength(list)}.");
            var bytes = bank.HasLength ? new[] { (byte)text.Length }.Concat(text).ToArray() : text.Concat(End).ToArray();
            var rom = RomDocument.Current;
            var work = new RomWorkspace();
            int current = CurrentBank(work.Data, work.Header, bank), place = address & BankSize - 1;
            if ((address & -BankSize) != current)
                throw new InvalidOperationException("This text is not in the bank where the game looks for the texts of this list, so it cannot be moved.");

            int target;
            if (ExpandedStorage.IsEnabled(rom))
            {
                // Without the table nothing would know about the new place. This also refuses the one of a newer version.
                work.ReadTable(true);
                if (current == bank.Original) current = MoveBank(work, bank);
                target = FindPlace(work, bank, current, place, bytes.Length);
                if (target < 0) throw new InvalidOperationException($"This needs {bytes.Length:N0} bytes, but the bank for these texts is full. Make other texts of it shorter.");
                // The old place is empty now, except for what belongs to other texts.
                foreach (var chunk in SpaceRegister.Remove(new[] { new MemoryChunk(place, Length(work, bank, current + place)) }, Used(work, bank, current, place)))
                    work.Write(current + chunk.Address, new byte[chunk.Length]);
                work.Write(current + target, bytes);
                foreach (int pointer in Pointers(work, bank, current, place)) work.Write(pointer, HexConvert.WriteNumber(target | 0x8000, 2, Endian.Little));
                Record(work, bank, list, current, place, target, bytes.Length);
            }
            else
            {
                int last = bank.Tables.Max(t => t.Address + t.Count * 2);
                var free = Relocation.Candidates(work.Data, work.Header, bytes.Length, last).FirstOrDefault(c => (c.Address & -BankSize) == current)
                    ?? throw new InvalidOperationException($"This needs {bytes.Length:N0} bytes. There is no free space in the bank of these texts. " + ExpandedStorage.Advice(rom));
                target = free.Address - current;
                work.Write(free.Address, bytes);
                foreach (int pointer in Pointers(work, bank, current, place)) work.Write(pointer, HexConvert.WriteNumber(target | 0x8000, 2, Endian.Little));
            }

            work.Commit(source);
        }

        /// <summary>Writes the new place into the table. Names which several lists have are only there once.</summary>
        private static void Record(RomWorkspace work, TextBank bank, string list, int current, int place, int target, int length)
        {
            var table = work.ReadTable(false);
            if (table == null || target == place) return;
            string module = bank.Lists.Select(l => "TextEditor." + l).FirstOrDefault(m => AddressBook.Has(table, m, current + place)) ?? list;
            AddressBook.Add(table, module, current + place, bank.Original + place, new MemoryChunk(current + target, length));
            AddressBook.Remove(table, module, current + place);
            work.Save(table);
        }

        #region Address book

        /// <summary>Where a pointer goes, as an address in the original bank. -1 when it is not one.</summary>
        /// <param name="pointer">Its place in the original bank.</param>
        public static int ReadPointer(byte[] data, int header, int pointer)
        {
            var bank = _current.Banks.FirstOrDefault(b => b.Tables.Any(t => pointer >= t.Address && pointer < t.Address + t.Count * 2));
            if (bank == null) return -1;
            int value = CharacterSheets.U16(data, header + pointer + CurrentBank(data, header, bank) - bank.Original);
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
                    foreach (var item in ListFile(list).List)
                    {
                        int original = ListFile(list).TableOffset + HexConvert.ToInt(item.Offset);
                        if (!moved.TryGetValue(original, out int address) || !done.Add(original)) continue;
                        address += current - bank.Original;
                        AddressBook.Add(table, "TextEditor." + list, address, original, new MemoryChunk(address, Length(work, bank, address)));
                    }
            }
        }

        #endregion

        /// <summary>Copies the tables and their texts to a bank of their own, and lets the game use it.</summary>
        private static int MoveBank(RomWorkspace work, TextBank bank)
        {
            var numbers = bank.Tables.SelectMany(t => t.BankNumbers).Select(HexConvert.ToInt).ToList();
            if (numbers.Any(n => (HexConvert.SnesToPc(work.Data[work.Header + n] << 16 | 0x8000) & -BankSize) != bank.Original))
                throw new InvalidOperationException("The texts cannot be moved, because another change to the game is where it looks for them.");

            int target = work.ReserveBank("TextBanks", bank.Original);
            if (target < 0) throw new InvalidOperationException("Longer texts need an empty bank of 32 KB. " + ExpandedStorage.Advice(RomDocument.Current));
            foreach (var chunk in Used(work, bank, bank.Original, -1))
                work.Write(target + chunk.Address, work.Data.Skip(work.Header + bank.Original + chunk.Address).Take(chunk.Length).ToArray());
            byte number = (byte)(HexConvert.PcToSnes(target) >> 16);
            foreach (int at in numbers) work.Write(at, new[] { number });
            return target;
        }

        private static IEnumerable<int> Pointers(RomWorkspace work, TextBank bank, int current) =>
            bank.Tables.SelectMany(t => Enumerable.Range(0, t.Count).Select(i => current + t.Address - bank.Original + i * 2));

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
                .Concat(bank.Tables.Select(t => new MemoryChunk(t.Address - bank.Original, t.Count * 2))).OrderBy(c => c.Address).ToList();
        }

        /// <summary>A place in a bank which is only for these texts. It stays where it is when there is room behind it.</summary>
        private static int FindPlace(RomWorkspace work, TextBank bank, int current, int place, int length)
        {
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
