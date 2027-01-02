using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using HexTools.Core;
using Newtonsoft.Json;

namespace DBZ_LotSS_Editor
{
    /// <summary>Data in the expanded storage, with everything that is needed to move it.</summary>
    internal sealed class StoredBlock
    {
        /// <summary>The key of the module in AddressTable.json.</summary>
        public string Module;
        public int Address, Length;

        /// <summary>Where it was at first, when that does not depend on the lists.</summary>
        public int Original = AddressEntry.Unknown;

        /// <summary>Lets the game use a copy at another address. Null when it has to stay.</summary>
        public Action<RomWorkspace, int> Repoint;
    }

    /// <summary>
    /// Knows where everything is which was moved. The lists only have the addresses of the original game. The new ones are in the ROM:
    /// in the table at the start of the expanded storage, which is described in Documents/expanded-rom-format.md.
    /// What is not in the table is found with the pointers of the game, for ROMs without expanded storage or from other versions.
    /// </summary>
    internal static class AddressBook
    {
        public const string FileName = "AddressTable.json", OriginalsFileName = "OriginalAddresses.json";

        private sealed class Module
        {
            public int Id { get; set; }
            public string Key { get; set; }
            public string Name { get; set; }

            /// <summary>What it is for, when the user is asked about a place. Null for what never needs one.</summary>
            public string Why { get; set; }
        }

        private sealed class Settings
        {
            public string Signature { get; set; }
            public string Header { get; set; }
            public string ModuleList { get; set; }
            public string Content { get; set; }
            public string End { get; set; }
            public Small SmallTable { get; set; }
            public List<Module> Modules { get; set; }
        }

        /// <summary>The table for a ROM without expanded storage. It is somewhere in the original area, and a pointer says where.</summary>
        private sealed class Small
        {
            /// <summary>4 bytes: a mark and the offset of the table.</summary>
            public string Pointer { get; set; }
            public string ModuleList { get; set; }
            public string Content { get; set; }
            public string Size { get; set; }
        }

        private sealed class Original
        {
            public bool IsText;
            public int[] Pointers;
        }

        private static List<Module> _modules;
        private static Dictionary<int, Original> _originals;
        private static Dictionary<int, int> _moved = new Dictionary<int, int>();

        public static AddressTableLayout Layout { get; private set; }

        #region Settings

        /// <summary>Reads both files. The built-in ones are used when a file is missing or damaged.</summary>
        /// <returns>What is wrong with the files.</returns>
        public static IEnumerable<string> Load(string folder, Func<string, byte[]> builtIn)
        {
            foreach (var file in new Dictionary<string, Action<string>> { { FileName, ParseSettings }, { OriginalsFileName, ParseOriginals } })
            {
                string problem = null, path = Path.Combine(folder, file.Key);
                try
                {
                    if (File.Exists(path))
                    {
                        file.Value(File.ReadAllText(path));
                        continue;
                    }
                }
                catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException || ex is FormatException)
                {
                    problem = $"{file.Key}: {ex.Message}";
                }
                file.Value(Encoding.UTF8.GetString(builtIn(file.Key)).TrimStart('\uFEFF'));
                if (problem != null) yield return problem;
            }
        }

        private static void ParseSettings(string text)
        {
            var file = JsonConvert.DeserializeObject<Settings>(text);
            if (file?.Modules == null || string.IsNullOrEmpty(file.Signature)) throw new FormatException("The signature or the modules are missing.");
            var layout = new AddressTableLayout
            {
                Signature = file.Signature,
                Header = HexConvert.ToInt(file.Header),
                ModuleList = HexConvert.ToInt(file.ModuleList),
                Content = HexConvert.ToInt(file.Content),
                End = HexConvert.ToInt(file.End)
            };
            if (layout.Header < ExpandedStorage.NormalSize || layout.ModuleList <= layout.Header + layout.Signature.Length || layout.Content <= layout.ModuleList || layout.End <= layout.Content)
                throw new FormatException("The parts of the table have to follow each other.");
            var small = file.SmallTable;
            if (small?.Pointer == null || HexConvert.ToInt(small.ModuleList) <= layout.Signature.Length || HexConvert.ToInt(small.Content) <= HexConvert.ToInt(small.ModuleList) || HexConvert.ToInt(small.Size) <= HexConvert.ToInt(small.Content))
                throw new FormatException("The settings of the small table are missing.");
            _small = small;
            _modules = file.Modules;
            Layout = layout;
        }

        private static void ParseOriginals(string text)
        {
            var file = JsonConvert.DeserializeObject<Dictionary<string, Dictionary<string, List<string>>>>(text) ?? throw new FormatException("The file is empty.");
            var originals = new Dictionary<int, Original>();
            foreach (var list in file)
                foreach (var item in list.Value)
                    originals[HexConvert.ToInt(item.Key)] = new Original { IsText = IsText(list.Key), Pointers = item.Value.Select(HexConvert.ToInt).ToArray() };
            _originals = originals;
        }

        public static string NameOf(int id) => _modules.FirstOrDefault(m => m.Id == id)?.Name;
        public static string ReasonOf(string key) => _modules.FirstOrDefault(m => m.Key == key)?.Why;
        public static string KeyOf(int id) => _modules.FirstOrDefault(m => m.Id == id)?.Key;

        private static bool IsText(string key) => key.StartsWith("TextEditor.");
        public static int Id(string key) => _modules.FirstOrDefault(m => m.Key == key)?.Id ?? 0;

        #endregion

        /// <summary>Lets the lists follow the ROM. Call this once, before anything else listens to the ROM.</summary>
        public static void Attach(RomDocument rom)
        {
            foreach (var key in Lists)
            {
                var file = DefinitionCatalog.Get(key);
                file.FindMoved = address => _moved.TryGetValue(file.TableOffset + address, out int moved) ? moved - file.TableOffset : (int?)null;
                file.IsOutdated = (original, address) => IsOutdated(file.TableOffset + original, file.TableOffset + address);
            }
            rom.Reset += (s, e) => Update(rom);
            rom.Changed += (s, e) => Update(rom);
        }

        /// <summary>
        /// Version 0.80.0 wrote new addresses into the lists. They are wrong when the data was moved again, for example out of the way of the table,
        /// and in every other ROM. Texts were also moved inside their bank. The game has pointers to the original addresses, so these always lead to the right place.
        /// </summary>
        private static bool IsOutdated(int original, int address) =>
            _originals.TryGetValue(original, out var known) && (address >= ExpandedStorage.NormalSize || known.IsText && _moved.ContainsKey(original));

        private static IEnumerable<string> Lists => _modules.Select(m => m.Key).Where(k => DefinitionCatalog.Find(k) is IDefinitionFile);

        private static void Update(RomDocument rom)
        {
            var moved = rom.IsOpen ? FindMoved(rom.Data, rom.HeaderSize) : new Dictionary<int, int>();
            if (moved.Count == _moved.Count && moved.All(m => _moved.TryGetValue(m.Key, out int address) && address == m.Value)) return;
            _moved = moved;
            foreach (var key in Lists) DefinitionCatalog.Get(key).RefreshMoved();
        }

        /// <summary>The current address for every original one which is not used anymore. Texts always have the address for their original bank.</summary>
        private static Dictionary<int, int> FindMoved(byte[] data, int header)
        {
            var moved = new Dictionary<int, int>();
            bool IsAt(int address) => _originals.TryGetValue(address, out var other) && other.Pointers.Any(p => Target(data, header, p, other.IsText) == address);
            foreach (var original in _originals)
            {
                var targets = original.Value.Pointers.Select(p => Target(data, header, p, original.Value.IsText)).Where(t => t >= 0).ToList();
                if (targets.Count == 0 || targets.Contains(original.Key)) continue;
                // It was not moved when it only shows something else from the lists now. The pointers of another version of the game can be somewhere else.
                bool IsData(int address) => !IsAt(address) && header + address + 2 <= data.Length
                    && (original.Value.IsText || CharacterSheets.Block(data, header, address)?.Data.Length > 0);
                var target = targets.GroupBy(t => t).OrderByDescending(g => g.Count()).FirstOrDefault(g => IsData(g.Key));
                if (target != null) moved.Add(original.Key, target.Key);
            }
            var table = ReadTable(data, header);
            if (table == null) return moved;
            foreach (var module in table.Modules)
            {
                string key = _modules.FirstOrDefault(m => m.Id == module.Key)?.Key;
                if (key == null || !(DefinitionCatalog.Find(key) is IDefinitionFile)) continue;
                foreach (var entry in module.Value.Where(e => e.Original != AddressEntry.Unknown && e.Blocks.Count > 0))
                    moved[entry.Original] = IsText(key) ? TextStorage.ToOriginalBank(entry.Original, entry.Blocks[0].Address) : entry.Blocks[0].Address;
            }
            return moved;
        }

        private static int Target(byte[] data, int header, int pointer, bool isText)
        {
            if (isText) return TextStorage.ReadPointer(data, header, pointer);
            int sheet = CharacterSheets.FindSheet(pointer);
            if (sheet >= 0) return CharacterSheets.Address(data, header, sheet);
            int address = ReadLong(data, header, pointer);
            // Some battlers have a list of 16 bit pointers there. The first one counts, like in the list of the editor.
            int first = address < 0 ? 0 : CharacterSheets.U16(data, header + address);
            return first < 0x8000 ? address : address & ~0x7FFF | first & 0x7FFF;
        }

        private static int ReadLong(byte[] data, int header, int pointer)
        {
            int address = CharacterSheets.U16(data, header + pointer);
            return address < 0x8000 || header + pointer + 3 > data.Length ? -1 : GameAddress.ToOffset(data[header + pointer + 2] << 16 | address);
        }

        #region Table

        private static Small _small;
        private const byte SmallMark = 0x5A;

        /// <summary>Where the table of this ROM is, or null when it has none.</summary>
        public static AddressTableLayout FindLayout(byte[] data, int header)
        {
            if (AddressTable.FindVersion(data, header, Layout) != 0) return Layout;
            int pointer = header + HexConvert.ToInt(_small.Pointer);
            if (pointer + 4 > data.Length || data[pointer] != SmallMark) return null;
            var layout = CreateSmallLayout(data[pointer + 1] | data[pointer + 2] << 8 | data[pointer + 3] << 16);
            return AddressTable.FindVersion(data, header, layout) == 0 ? null : layout;
        }

        private static AddressTableLayout CreateSmallLayout(int address) => new AddressTableLayout
        {
            Signature = Layout.Signature, Header = address, ModuleList = address + HexConvert.ToInt(_small.ModuleList), Content = address + HexConvert.ToInt(_small.Content), End = address + HexConvert.ToInt(_small.Size)
        };

        /// <summary>Adds an empty table to the original area.</summary>
        /// <returns>False when there is no place for it.</returns>
        public static bool CreateSmallTable(RomWorkspace work)
        {
            int address = work.FindOriginalPlace("Table of the editor", HexConvert.ToInt(_small.Size), -1, "Here the editor keeps track of everything it adds to this ROM. It is only needed once.");
            if (address < 0) return false;
            var layout = CreateSmallLayout(address);
            new AddressTable().Write(work.Data, work.Header, layout);
            work.Write(HexConvert.ToInt(_small.Pointer), new[] { SmallMark, (byte)address, (byte)(address >> 8), (byte)(address >> 16) });
            return true;
        }

        /// <summary>What has to change when a ROM gets its expanded storage: the table there takes over everything from the small one.</summary>
        /// <returns>Addresses without the header, and their new bytes.</returns>
        public static Dictionary<int, byte[]> Expand(byte[] data, int header)
        {
            var layout = FindLayout(data, header);
            if (layout == null) return new Dictionary<int, byte[]> { { Layout.Header, EmptyTable } };
            return new Dictionary<int, byte[]>
            {
                { Layout.Header, (ReadTable(data, header) ?? new AddressTable()).ToBytes(Layout) },
                { layout.Header, Enumerable.Repeat((byte)0xFF, layout.End - layout.Header).ToArray() },
                { HexConvert.ToInt(_small.Pointer), new byte[] { 0xFF, 0xFF, 0xFF, 0xFF } }
            };
        }

        /// <summary>The opposite of <see cref="Expand"/>, when something of the table is in the original area. Null when there is no room for the small table.</summary>
        public static Dictionary<int, byte[]> Shrink(byte[] data, int header)
        {
            var table = ReadTable(data, header);
            var blocks = table?.Blocks.Where(b => b.Address < ExpandedStorage.NormalSize).ToList();
            if (blocks == null || blocks.Count == 0) return new Dictionary<int, byte[]>();
            foreach (var block in table.Blocks.Where(b => b.Address >= ExpandedStorage.NormalSize).ToList()) table.Remove(block.Address);
            int size = HexConvert.ToInt(_small.Size);
            var place = StoragePlaces.FindPlaces(new RomWorkspace(), StoragePlaces.Read(data, header), size).Where(p => p.State == StorageState.Free && p.Address < ExpandedStorage.NormalSize).OrderBy(p => p.Length).FirstOrDefault();
            if (place == null) return null;
            int address = place.Address;
            return new Dictionary<int, byte[]>
            {
                { address, table.ToBytes(CreateSmallLayout(address)) },
                { HexConvert.ToInt(_small.Pointer), new[] { SmallMark, (byte)address, (byte)(address >> 8), (byte)(address >> 16) } }
            };
        }

        /// <summary>The table of the ROM, or null.</summary>
        public static AddressTable ReadTable(byte[] data, int header) => FindLayout(data, header) is AddressTableLayout layout ? AddressTable.Read(data, header, layout) : null;

        /// <exception cref="InvalidOperationException">It has no room for more.</exception>
        public static void WriteTable(byte[] data, int header, AddressTable table)
        {
            var layout = FindLayout(data, header) ?? Layout;
            try { table.Write(data, header, layout); }
            catch (InvalidOperationException ex) when (layout != Layout)
            {
                throw new InvalidOperationException("The table in which the editor keeps track of what it adds is full. Without expanded storage, it only has room for a few sprites. " + ExpandedStorage.Advice(RomDocument.Current), ex);
            }
        }

        /// <summary>For a storage where nothing is yet.</summary>
        public static byte[] EmptyTable => new AddressTable().ToBytes(Layout);

        public static void Add(AddressTable table, string module, int from, int original, MemoryChunk block) => table.Add(Id(module), from, original, block);

        /// <summary>The address of the only block of a module, or -1.</summary>
        public static int FindBlock(AddressTable table, string module) => table.Modules.Where(m => m.Key == Id(module)).SelectMany(m => m.Value).SelectMany(e => e.Blocks).Select(b => b.Address).DefaultIfEmpty(-1).First();

        /// <summary>Where the only entry of a module was in the original game, or -1.</summary>
        public static int FindOriginal(AddressTable table, string module) => table.Modules.Where(m => m.Key == Id(module)).SelectMany(m => m.Value).Select(e => e.Original).Where(o => o != AddressEntry.Unknown).DefaultIfEmpty(-1).First();

        /// <summary>The current places of the blocks of a module by their original ones.</summary>
        public static Dictionary<int, int> FindMoved(AddressTable table, string module) => table.Modules.Where(m => m.Key == Id(module)).SelectMany(m => m.Value)
            .Where(e => e.Original != AddressEntry.Unknown && e.Blocks.Count > 0).GroupBy(e => e.Original).ToDictionary(g => g.Key, g => g.First().Blocks[0].Address);

        public static bool Has(AddressTable table, string module, int address) => table.Modules.Any(m => m.Key == Id(module) && m.Value.Any(e => e.Blocks.Any(b => b.Address == address)));
        public static void Remove(AddressTable table, string module, int address) => table.Remove(address, Id(module));

        /// <summary>True when something was moved in this ROM, but it has no table yet.</summary>
        public static bool NeedsTable(RomDocument rom) => rom.IsOpen && ExpandedStorage.IsEnabled(rom)
            && AddressTable.FindVersion(rom.Data, rom.HeaderSize, Layout) == 0 && FindStored(rom.Data, rom.HeaderSize).Count > 0;

        /// <summary>Adds the table to a ROM of another version, as one undo step.</summary>
        /// <returns>False when the place of the table is used by something the editor does not know.</returns>
        public static bool Upgrade(IChangeSource source)
        {
            var work = new RomWorkspace();
            if (!CreateTable(work, true)) return false;
            work.Commit(source);
            return true;
        }

        /// <param name="canMove">True to move what is in the place of the table. Addresses which somebody still has are wrong then.</param>
        public static bool CreateTable(RomWorkspace work, bool canMove)
        {
            int version = AddressTable.FindVersion(work.Data, work.Header, Layout);
            if (version > AddressTable.Version)
                throw new InvalidOperationException("The table of the moved data in this ROM is from a newer version of the editor. Nothing can be moved with this one.");

            // Version 0.80.0 had only a list of the used space.
            var register = SpaceRegister.Read(work.Data, work.Header, ExpandedStorage.Register);
            bool IsInTheWay(int address, int length) => address < Layout.End && address + length > Layout.Header;
            var stored = FindStored(work.Data, work.Header);
            var first = stored.Where(b => IsInTheWay(b.Address, b.Length)).ToList();
            if (first.Count > 0 && !canMove || first.Any(b => b.Repoint == null)) return false;
            if (version == 0)
            {
                var known = stored.Select(b => new MemoryChunk(b.Address, b.Length)).Concat(register).ToList();
                foreach (var rest in SpaceRegister.Remove(new[] { new MemoryChunk(Layout.Header, Layout.End - Layout.Header) }, known))
                    for (int i = 0; i < rest.Length; i++)
                        if (work.Data[work.Header + rest.Address + i] is byte value && value != 0 && value != 0xFF) return false;
            }

            foreach (var block in first)
            {
                var space = SpaceRegister.Remove(Relocation.Candidates(work.Data, work.Header, GameAddress.Layout, block.Length, Layout.End),
                    FindStored(work.Data, work.Header).Select(b => new MemoryChunk(b.Address, b.Length)).Concat(register)).FirstOrDefault(c => c.Length >= block.Length);
                if (space == null) throw new InvalidOperationException("The table of the moved data needs space. " + ExpandedStorage.Advice(RomDocument.Current));
                work.Write(space.Address, work.Data.Skip(work.Header + block.Address).Take(block.Length).ToArray());
                block.Repoint(work, space.Address);
            }

            var table = new AddressTable();
            var moved = FindMoved(work.Data, work.Header);
            var originals = moved.Where(m => !_originals.TryGetValue(m.Key, out var o) || !o.IsText).GroupBy(m => m.Value).ToDictionary(g => g.Key, g => g.First().Key);
            foreach (var block in FindStored(work.Data, work.Header))
            {
                int original = block.Original != AddressEntry.Unknown ? block.Original : originals.TryGetValue(block.Address, out int found) ? found : AddressEntry.Unknown;
                Add(table, block.Module, block.Address, original, new MemoryChunk(block.Address, block.Length));
            }
            foreach (var chunk in register.Where(r => !IsInTheWay(r.Address, r.Length) && table.Find(r.Address) == null))
                Add(table, "Unknown", chunk.Address, AddressEntry.Unknown, chunk);
            TextStorage.AddMoved(work, table, moved);
            SpaceRegister.Write(work.Data, work.Header, ExpandedStorage.Register, ExpandedStorage.RegisterSize, new MemoryChunk[0]);
            WriteTable(work.Data, work.Header, table);
            return true;
        }

        /// <summary>Everything in the expanded storage which the game uses, found with its own pointers.</summary>
        public static List<StoredBlock> FindStored(byte[] data, int header)
        {
            var register = SpaceRegister.Read(data, header, ExpandedStorage.Register);
            var blocks = CharacterSheets.FindStored(data, header)
                .Concat(FindStored(data, header, "SpriteEditor.Portraits", PortraitPoses.GraphicsPointers))
                .Concat(FindStored(data, header, AttackGraphics.ListName, AttackGraphics.GraphicsPointers))
                .Concat(FindStored(data, header, "SpriteEditor.Flyers", FlyerPoses.GraphicsPointers(data, header)))
                .Concat(FindStored(data, header, "SpriteEditor.Battlers", BattlerPoses.GraphicsPointers(data, header)))
                .Concat(BattlerPoses.FindStoredLists(data, header))
                .Concat(FindStored(data, header, "GreatApes", GreatApePoses.BackgroundPointers(data, header)))
                .Concat(TextStorage.FindStored(data, header))
                .Concat(SkillScripts.FindStored(data, header))
                .Concat(PieceBanks.FindStored(data, header))
                .Where(b => b.Address >= ExpandedStorage.NormalSize && b.Length > 0).GroupBy(b => b.Address).Select(g => g.First()).ToList();
            // A block can have more space than it needs.
            foreach (var block in blocks) block.Length = Math.Max(block.Length, register.FirstOrDefault(r => r.Address == block.Address)?.Length ?? 0);
            return blocks;
        }

        private static IEnumerable<StoredBlock> FindStored(byte[] data, int header, string module, IEnumerable<int> pointers) =>
            pointers.GroupBy(p => ReadLong(data, header, p)).Where(g => g.Key >= ExpandedStorage.NormalSize).Select(g => new StoredBlock
            {
                Module = module,
                Address = g.Key,
                Length = CharacterSheets.Block(data, header, g.Key)?.CompressedLength ?? 0,
                Repoint = (work, target) => { foreach (int pointer in g) work.Write(pointer, HexConvert.WriteNumber(GameAddress.FromOffset(target), 3, Endian.Little)); }
            }).ToList();

        #endregion
    }
}
