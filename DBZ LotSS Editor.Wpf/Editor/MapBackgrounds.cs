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
    /// Where the backgrounds of the maps are. The game has the same tiles and blocks for all maps, so a changed map gets its own ones in the expanded storage,
    /// with a small routine that finds them. MapBackgrounds.json has the addresses and the routine, Documents/map-backgrounds.md explains both.
    /// </summary>
    internal static class MapBackgrounds
    {
        public const string FileName = "MapBackgrounds.json", ListName = "Backgrounds", Module = "MapBackgroundRoutine", DataModule = "MapBackgrounds";
        private const int ScreenBlocks = 16, ScreenLength = ScreenBlocks * ScreenBlocks * 2, BlockBits = 0x3FDE, WordsPerBlock = 4, BankSize = 0x8000, LongLength = 3;

        #region Settings

        private sealed class Kind
        {
            public string Tiles { get; set; }
            public string Blocks { get; set; }
            public int BlockCount { get; set; }
            public string Collision { get; set; }
        }

        private sealed class Hook
        {
            public string Address { get; set; }

            /// <summary>The bytes which the game has there.</summary>
            public string Original { get; set; }

            /// <summary>The address in the bank of the routine which is called instead.</summary>
            public string Entry { get; set; }
        }

        private sealed class RoutineSettings
        {
            public string Code { get; set; }

            /// <summary>The bytes of the code which are its own bank.</summary>
            public List<int> BankAt { get; set; }

            /// <summary>Tables in the bank of the routine, with an address for every map. 0 for a map which was not changed.</summary>
            public string Tiles { get; set; }
            public string Blocks { get; set; }
            public string Collision { get; set; }
            public string Ground { get; set; }
            public string Cells { get; set; }

            /// <summary>Where the lists of the screens are, and the own palettes.</summary>
            public string CellData { get; set; }
            public string Colors { get; set; }
            public List<Hook> Hooks { get; set; }
        }

        /// <summary>The game replaces one palette of the outdoor maps all the time, for example to move the water.</summary>
        private sealed class AnimationSettings
        {
            /// <summary>The palettes with more steps, and where these are behind the start of the palettes.</summary>
            public List<string> Palettes { get; set; }
            public List<string> Steps { get; set; }

            /// <summary>Which maps have own steps, in the block of the routine. In front of it are the steps of all maps.</summary>
            public string Flags { get; set; }
            public RoutineBlock Routine { get; set; }
        }

        private sealed class Settings
        {
            public AnimationSettings Animation { get; set; }
            public Kind Outside { get; set; }
            public Kind Inside { get; set; }
            public string FirstInside { get; set; }
            public string Ground { get; set; }
            public string Layouts { get; set; }
            public string Screens { get; set; }
            public string Palettes { get; set; }
            public string CommonPalettes { get; set; }
            public int FirstRow { get; set; }
            public int ChangingRow { get; set; }
            public int MaximumTiles { get; set; }
            public RoutineSettings Routine { get; set; }
        }

        private static Settings _settings;

        /// <returns>What is wrong with the file, or null.</returns>
        public static string Load(string path, byte[] builtIn)
        {
            string problem = null;
            try
            {
                if (File.Exists(path))
                {
                    _settings = Parse(File.ReadAllText(path));
                    return null;
                }
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException || ex is FormatException)
            {
                problem = $"{FileName}: {ex.Message}";
            }
            _settings = Parse(Encoding.UTF8.GetString(builtIn).TrimStart('\uFEFF'));
            return problem;
        }

        private static Settings Parse(string text)
        {
            var settings = JsonConvert.DeserializeObject<Settings>(text);
            if (settings?.Outside == null || settings.Inside == null || settings.Routine?.Hooks == null || settings.Routine.BankAt == null) throw new FormatException("The addresses or the routine are missing.");
            foreach (var hook in settings.Routine.Hooks)
                if (Bytes(hook.Original).Length < 4) throw new FormatException("A place where the routine is called needs at least 4 bytes.");
            return settings;
        }

        private static byte[] Bytes(string hex) => Enumerable.Range(0, hex.Length / 2).Select(i => Convert.ToByte(hex.Substring(i * 2, 2), 16)).ToArray();

        private static int At(string address) => HexConvert.ToInt(address);
        private static int Slot(string address) => At(address) & 0x7FFF;

        #endregion

        public static int MaximumTiles => _settings.MaximumTiles;
        public static int FirstRow => _settings.FirstRow;
        public const int OwnRows = 4;

        /// <summary>The game changes some colors of this palette while playing.</summary>
        public static int ChangingRow => _settings.ChangingRow;
        public static int FirstInside => At(_settings.FirstInside);
        public static int Count => DefinitionCatalog.Find(ListName).Items.Count;

        private static Kind KindOf(int map) => map < FirstInside ? _settings.Outside : _settings.Inside;
        private static int U16(byte[] data, int at) => at >= 0 && at + 1 < data.Length ? data[at] | data[at + 1] << 8 : 0;
        private static int Long(byte[] data, int at) => at + 2 < data.Length ? GameAddress.ToOffset(data[at + 2] << 16 | U16(data, at)) : 0;

        /// <summary>The number of a block in the tile map of the blocks, which is 16 blocks wide.</summary>
        private static int ToNumber(int block) => (block & BlockBits) >> 1 & 0xF | (block & BlockBits) >> 2 & 0xFF0;
        private static int ToBlock(int number) => (number & 0xF) << 1 | number >> 4 << 6;

        #region Reading

        private static int FindRoutine(byte[] data, int header) => AddressBook.ReadTable(data, header) is AddressTable table ? AddressBook.FindBlock(table, Module) : -1;

        /// <summary>True when this map has its own tiles.</summary>
        public static bool IsOwn(byte[] data, int header, int map) => FindRoutine(data, header) is int bank && bank >= 0 && Long(data, header + bank + Slot(_settings.Routine.Tiles) + map * LongLength) != 0;

        public static int PaletteAddress(byte[] data, int header, int map) => Long(data, header + At(_settings.Palettes) + map * LongLength);

        public static bool HasOwnPalette(byte[] data, int header, int map) => FindRoutine(data, header) is int bank && bank >= 0 && PaletteAddress(data, header, map) == OwnPalette(bank, map);

        private static int OwnPalette(int bank, int map) => bank + Slot(_settings.Routine.Colors) + map * OwnRows * MapBackground.RowColors * 2;

        private const string ColorModule = "MapColorRoutine";
        private static int RowBytes => MapBackground.RowColors * 2;

        /// <summary>How many more steps the changing palette has.</summary>
        public static int Steps => _settings.Animation.Steps.Count;

        /// <summary>Which of the palettes of a map changes while the game runs, counted from 0.</summary>
        public static int ChangingPalette => ChangingRow - FirstRow;

        private static bool HasOwnSteps(byte[] data, int header, int map) =>
            RoutineBlock.Find(data, header, ColorModule) is int block && block >= 0 && data[header + block + At(_settings.Animation.Flags) + map] != 0;

        /// <summary>Where the colors are which the changing palette gets next. -1 for maps where nothing changes.</summary>
        public static int StepAddress(byte[] data, int header, int map, int step)
        {
            if (map < 0 || map >= FirstInside) return -1;
            bool isOwn = HasOwnPalette(data, header, map);
            int palette = isOwn ? Long(data, header + OriginalPalette(FindRoutine(data, header), map)) : PaletteAddress(data, header, map);
            if (!_settings.Animation.Palettes.Select(At).Contains(palette)) return -1;
            return isOwn && HasOwnSteps(data, header, map) ? RoutineBlock.Find(data, header, ColorModule) + (map * Steps + step) * RowBytes : palette + At(_settings.Animation.Steps[step]);
        }

        /// <summary>The other maps with the same palette.</summary>
        public static List<int> FindUsers(byte[] data, int header, int map) =>
            Enumerable.Range(0, Count).Where(i => i != map && PaletteAddress(data, header, i) == PaletteAddress(data, header, map)).ToList();

        private static int Layout(byte[] data, int header, int map) => At(_settings.Layouts) & ~0x7FFF | U16(data, header + At(_settings.Layouts) + map * 2) & 0x7FFF;

        /// <summary>The parts of the original area which only belong to some of the maps, with the names of these maps.</summary>
        public static IEnumerable<StorageRegion> FindParts(byte[] data, int header)
        {
            var maps = DefinitionCatalog.Find(ListName).Items;
            StorageRegion Create(int address, int length, string name, IReadOnlyList<int> users) => new StorageRegion
            {
                Address = address, Length = length, Kind = "Maps", Name = $"{name}: {(users.Count == 0 ? "no map uses it" : users.Count == 1 ? maps[users[0]].Name : $"{users.Count} maps")}",
                State = users.Count == 0 ? StorageState.MaybeFree : StorageState.Used,
                Description = users.Count == 0 ? "This is part of the original game, but it is not in the layout of any map." : users.Count == 1 ? null : "Used by " + string.Join(", ", users.Select(u => maps[u].Name)) + ".",
                Open = users.Count == 0 ? (Action)null : () => EditLink.Open(ListName, users[0])
            };
            var layouts = Enumerable.Range(0, Count).GroupBy(m => Layout(data, header, m)).ToList();
            var screens = new Dictionary<int, List<int>>();
            foreach (var layout in layouts)
            {
                if (header + layout.Key + 2 > data.Length) continue;
                int count = data[header + layout.Key] * data[header + layout.Key + 1], next = layouts.Select(l => l.Key).Where(l => l > layout.Key).DefaultIfEmpty(layout.Key).Min();
                if (next > layout.Key && data.Skip(header + layout.Key).Take(next - layout.Key).All(b => b == 0xFF))
                {
                    var removed = Create(layout.Key, next - layout.Key, "Layout", layout.ToList());
                    removed.State = StorageState.MaybeFree;
                    removed.Description = "There is only FF here, so these maps do not work anymore. " + removed.Description;
                    yield return removed;
                    continue;
                }
                if (count == 0 || count > 0x100 || header + layout.Key + 2 + count > data.Length) continue;
                yield return Create(layout.Key, 2 + count, "Layout", layout.ToList());
                foreach (int screen in data.Skip(header + layout.Key + 2).Take(count).Distinct())
                {
                    int address = ToScreen(U16(data, header + At(_settings.Screens) + screen * 2));
                    if (!screens.TryGetValue(address, out var users)) screens.Add(address, users = new List<int>());
                    users.AddRange(layout);
                }
            }
            var done = new HashSet<int>();
            for (int screen = 0; screen < (At(_settings.Layouts) - At(_settings.Screens)) / 2; screen++)
            {
                int address = ToScreen(U16(data, header + At(_settings.Screens) + screen * 2));
                if (address <= 0 || address >= ExpandedStorage.NormalSize || !done.Add(address)) continue;
                screens.TryGetValue(address, out var users);
                yield return Create(address, ScreenLength, "Screen", users?.Distinct().OrderBy(u => u).ToList() ?? new List<int>());
            }
        }

        /// <summary>Reads a map. Returns null when there is none.</summary>
        public static MapBackground Read(byte[] data, int header, int map)
        {
            if (map < 0 || map >= Count) return null;
            var kind = KindOf(map);
            int layout = header + Layout(data, header, map), bank = FindRoutine(data, header);
            if (layout + 2 > data.Length) return null;
            int columns = data[layout], rows = data[layout + 1];
            if (rows == 0 || columns == 0 || rows * columns > 0x100 || layout + 2 + rows * columns > data.Length) return null;

            int Own(string table) => bank < 0 ? 0 : Long(data, header + bank + Slot(table) + map * LongLength);
            var routine = _settings.Routine;
            bool isOwn = Own(routine.Tiles) != 0;
            int tiles = isOwn ? Own(routine.Tiles) : At(kind.Tiles), blocks = header + (isOwn ? Own(routine.Blocks) : At(kind.Blocks));
            int collision = header + (isOwn ? Own(routine.Collision) : At(kind.Collision)), ground = header + (isOwn ? Own(routine.Ground) : At(_settings.Ground));
            int cells = isOwn ? header + (bank | U16(data, header + bank + Slot(routine.Cells) + map * 2) & 0x7FFF) : 0;

            var packed = header + tiles + 2 <= data.Length ? CharacterSheets.Block(data, header, tiles) : null;
            if (packed == null || packed.Data.Length == 0) return null;
            var result = new MapBackground
            {
                Rows = rows, Columns = columns, Tiles = Unpack(packed.Data), Palette = ReadPalette(data, header, PaletteAddress(data, header, map)),
                Words = new int[rows * columns * MapBackground.ScreenTiles * MapBackground.ScreenTiles],
                Collision = new byte[rows * columns * MapBackground.ScreenTiles * MapBackground.ScreenTiles],
                Ground = new byte[rows * columns * ScreenBlocks * ScreenBlocks]
            };
            for (int cell = 0; cell < rows * columns; cell++)
            {
                int screen = header + ToScreen(isOwn ? U16(data, cells + cell * 2) : U16(data, header + At(_settings.Screens) + data[layout + 2 + cell] * 2));
                if (screen + ScreenLength > data.Length) return null;
                for (int i = 0; i < ScreenBlocks * ScreenBlocks; i++)
                {
                    int block = U16(data, screen + i * 2) & BlockBits;
                    int left = cell % columns * ScreenBlocks + i % ScreenBlocks, top = cell / columns * ScreenBlocks + i / ScreenBlocks;
                    if (ground + ToNumber(block) < data.Length) result.Ground[top * columns * ScreenBlocks + left] = data[ground + ToNumber(block)];
                    for (int t = 0; t < WordsPerBlock; t++)
                    {
                        int at = (top * 2 + t / 2) * result.Width + left * 2 + t % 2, word = blocks + block * 2 + t % 2 * 2 + t / 2 * 0x40, solid = collision + block + t % 2 + t / 2 * 0x20;
                        // The game has the upper half first here.
                        if (word + 1 < data.Length) result.Words[at] = data[word] << 8 | data[word + 1];
                        if (solid < data.Length) result.Collision[at] = data[solid];
                    }
                }
            }
            return result;
        }

        /// <summary>The upper two bytes of the address of a screen.</summary>
        private static int ToScreen(int value) => GameAddress.ToOffset(value << 8);

        public static Rgb[] ReadPalette(byte[] data, int header, int address)
        {
            Rgb Color(int at) => Rgb.FromSnes((ushort)U16(data, header + at));
            var colors = Enumerable.Repeat(new Rgb(0, 0, 0), MapBackground.ColorCount).ToArray();
            for (int i = 0; i < FirstRow * MapBackground.RowColors; i++) colors[i] = Color(At(_settings.CommonPalettes) + i * 2);
            for (int i = 0; i < OwnRows * MapBackground.RowColors; i++) colors[FirstRow * MapBackground.RowColors + i] = Color(address + i * 2);
            // Whatever is empty shows the first color of all.
            for (int i = 0; i < colors.Length; i += MapBackground.RowColors) colors[i] = colors[0];
            return colors;
        }

        #endregion

        #region Tiles

        private const int TileLength = SpriteAssembly.BytesPerTile;

        /// <summary>The byte of a tile with this row of one of its four planes.</summary>
        private static int PlaneByte(int plane, int pixel) => pixel / 8 * 2 + plane % 2 + plane / 2 * 16;

        private static List<byte[]> Unpack(byte[] data)
        {
            var tiles = new List<byte[]>();
            for (int at = 0; at + TileLength <= data.Length; at += TileLength)
            {
                var pixels = new byte[64];
                for (int p = 0; p < pixels.Length; p++)
                    for (int plane = 0; plane < 4; plane++)
                        pixels[p] |= (byte)((data[at + PlaneByte(plane, p)] >> 7 - p % 8 & 1) << plane);
                tiles.Add(pixels);
            }
            return tiles;
        }

        private static byte[] Pack(IReadOnlyList<byte[]> tiles)
        {
            var data = new byte[tiles.Count * TileLength];
            for (int t = 0; t < tiles.Count; t++)
                for (int p = 0; p < 64; p++)
                    for (int plane = 0; plane < 4; plane++)
                        data[t * TileLength + PlaneByte(plane, p)] |= (byte)((tiles[t][p] >> plane & 1) << 7 - p % 8);
            return data;
        }

        #endregion

        #region Writing

        /// <summary>Gives the map this background, with a place of its own.</summary>
        /// <param name="colors">New colors for this map, or null to keep the ones it has.</param>
        /// <exception cref="InvalidOperationException">There is no space, or a patch has changed the code of the game.</exception>
        public static void Write(IChangeSource source, int map, MapBackground background, Rgb[] colors)
        {
            var work = new RomWorkspace();
            int bank = Install(work);
            if (background != null) WriteTiles(work, bank, map, background);
            if (colors != null) WritePalette(work, bank, map, colors);
            work.Commit(source);
        }

        /// <summary>Lets the map use the shared background of the game again.</summary>
        public static void Reset(IChangeSource source, int map)
        {
            var work = new RomWorkspace();
            int bank = FindRoutine(work.Data, work.Header);
            if (bank < 0) return;
            Remove(work, bank, map);
            Uninstall(work, bank);
            work.Commit(source);
        }

        /// <summary>Gives the map a copy of its palette, or the one of the game again.</summary>
        public static void SetOwnPalette(IChangeSource source, int map, bool isOwn)
        {
            var work = new RomWorkspace();
            if (isOwn) WritePalette(work, Install(work), map, ReadPalette(work.Data, work.Header, PaletteAddress(work.Data, work.Header, map)), true);
            else
            {
                int bank = FindRoutine(work.Data, work.Header);
                if (bank < 0) return;
                int own = OwnPalette(bank, map), length = OwnRows * MapBackground.RowColors * 2;
                // Behind the colors of all maps are the addresses which these had before.
                int before = OriginalPalette(bank, map);
                work.Write(At(_settings.Palettes) + map * LongLength, work.Data.Skip(work.Header + before).Take(LongLength).ToArray());
                work.Write(own, new byte[length]);
                if (HasOwnSteps(work.Data, work.Header, map))
                {
                    int block = RoutineBlock.Find(work.Data, work.Header, ColorModule);
                    work.Write(block + map * Steps * RowBytes, new byte[Steps * RowBytes]);
                    work.Write(block + At(_settings.Animation.Flags) + map, new byte[] { 0 });
                    if (!Enumerable.Range(0, FirstInside).Any(m => HasOwnSteps(work.Data, work.Header, m))) _settings.Animation.Routine.Uninstall(work, ColorModule);
                }
                work.Write(before, new byte[LongLength]);
                Uninstall(work, bank);
            }
            work.Commit(source);
        }

        private static int OriginalPalette(int bank, int map) => OwnPalette(bank, 0x40) + map * LongLength;

        private static void WritePalette(RomWorkspace work, int bank, int map, Rgb[] colors, bool keepFirst = false)
        {
            int own = OwnPalette(bank, map), old = PaletteAddress(work.Data, work.Header, map), pointer = At(_settings.Palettes) + map * LongLength;
            if (old != own)
            {
                work.Write(OriginalPalette(bank, map), work.Data.Skip(work.Header + pointer).Take(LongLength).ToArray());
                work.Write(own, work.Data.Skip(work.Header + old).Take(OwnRows * MapBackground.RowColors * 2).ToArray());
                work.Write(pointer, Address(own));
            }
            // Without this, the game would replace the own colors with the shared ones after a moment.
            if (!HasOwnSteps(work.Data, work.Header, map) && StepAddress(work.Data, work.Header, map, 0) >= 0)
            {
                int block = RoutineBlock.Find(work.Data, work.Header, ColorModule);
                if (block < 0) block = _settings.Animation.Routine.Install(work, ColorModule, "The game always uses the shared colors for the water");
                for (int step = 0; step < Steps; step++)
                    work.Write(block + (map * Steps + step) * RowBytes, work.Data.Skip(work.Header + StepAddress(work.Data, work.Header, map, step)).Take(RowBytes).ToArray());
                work.Write(block + At(_settings.Animation.Flags) + map, new byte[] { 1 });
            }
            if (keepFirst) return;
            // Most colors are the same in all steps, so these change together.
            for (int color = 1; color < MapBackground.RowColors && StepAddress(work.Data, work.Header, map, 0) >= 0; color++)
                for (int step = 0; step < Steps; step++)
                {
                    int place = StepAddress(work.Data, work.Header, map, step) + color * 2, now = own + ChangingPalette * RowBytes + color * 2;
                    if (U16(work.Data, work.Header + place) == U16(work.Data, work.Header + now)) work.Write(place, HexConvert.WriteNumber(colors[ChangingRow * MapBackground.RowColors + color].ToSnes(), 2, Endian.Little));
                }
            for (int i = 0; i < OwnRows * MapBackground.RowColors; i++)
                if (i % MapBackground.RowColors != 0) work.Write(own + i * 2, HexConvert.WriteNumber(colors[FirstRow * MapBackground.RowColors + i].ToSnes(), 2, Endian.Little));
        }

        private static byte[] Address(int offset) => HexConvert.WriteNumber(GameAddress.FromOffset(offset), LongLength, Endian.Little);

        private static int Install(RomWorkspace work)
        {
            int bank = FindRoutine(work.Data, work.Header);
            if (bank >= 0) return bank;
            var rom = RomDocument.Current;
            if (!ExpandedStorage.IsEnabled(rom)) throw new InvalidOperationException(ExpandedStorage.NeedsBank(rom, "the routine for own backgrounds and its lists for all maps") + "The tiles and screens of the map come on top of that. " + ExpandedStorage.Advice(rom));
            var routine = _settings.Routine;
            foreach (var hook in routine.Hooks)
                if (!work.Data.Skip(work.Header + At(hook.Address)).Take(Bytes(hook.Original).Length).SequenceEqual(Bytes(hook.Original)))
                    throw new InvalidOperationException($"The code which loads the maps is not the one of the original game, probably because of a patch (at {hook.Address}). So the maps cannot get their own backgrounds.");
            bank = work.ReserveBank(Module, At(routine.Hooks[0].Address));
            if (bank < 0) throw new InvalidOperationException("There is no empty bank for the backgrounds. " + ExpandedStorage.Advice(rom));

            int snes = GameAddress.FromOffset(bank);
            var code = Bytes(routine.Code);
            foreach (int place in routine.BankAt) code[place] = (byte)(snes >> 16);
            work.Write(bank, code);
            foreach (var hook in routine.Hooks)
            {
                const byte call = 0x22, skip = 0x80, nothing = 0xEA;
                var bytes = Enumerable.Repeat(nothing, Bytes(hook.Original).Length).ToArray();
                bytes[0] = call;
                HexConvert.WriteNumber(snes & 0xFF0000 | At(hook.Entry), LongLength, Endian.Little).CopyTo(bytes, 1);
                if (bytes.Length >= 6)
                {
                    bytes[4] = skip;
                    bytes[5] = (byte)(bytes.Length - 6);
                }
                work.Write(At(hook.Address), bytes);
            }
            return bank;
        }

        /// <summary>Removes the routine when no map needs it anymore.</summary>
        private static void Uninstall(RomWorkspace work, int bank)
        {
            if (Enumerable.Range(0, Count).Any(i => IsOwn(work.Data, work.Header, i) || PaletteAddress(work.Data, work.Header, i) == OwnPalette(bank, i))) return;
            foreach (var hook in _settings.Routine.Hooks) work.Write(At(hook.Address), Bytes(hook.Original));
            work.Write(bank, new byte[BankSize]);
            var table = work.ReadTable(false);
            AddressBook.Remove(table, Module, bank);
            work.Save(table);
        }

        /// <summary>Clears everything which belongs to the background of a map.</summary>
        private static void Remove(RomWorkspace work, int bank, int map)
        {
            var routine = _settings.Routine;
            int tables = work.Header + bank, tiles = Long(work.Data, tables + Slot(routine.Tiles) + map * LongLength), blocks = Long(work.Data, tables + Slot(routine.Blocks) + map * LongLength);
            if (tiles == 0) return;
            int layout = work.Header + Layout(work.Data, work.Header, map), count = work.Data[layout] * work.Data[layout + 1];
            int cells = bank | U16(work.Data, tables + Slot(routine.Cells) + map * 2) & 0x7FFF;
            var screens = Enumerable.Range(0, count).Select(i => ToScreen(U16(work.Data, work.Header + cells + i * 2))).Where(a => a >= ExpandedStorage.NormalSize).Distinct().ToList();
            foreach (string name in new[] { routine.Tiles, routine.Blocks, routine.Collision, routine.Ground }) work.Write(bank + Slot(name) + map * LongLength, new byte[LongLength]);
            work.Write(bank + Slot(routine.Cells) + map * 2, new byte[2]);
            work.Write(cells, new byte[count * 2]);
            // The screens are in larger pieces.
            var pieces = work.ReadTable(false).Blocks.Where(b => screens.Any(s => s >= b.Address && s < b.Address + b.Length)).ToList();
            foreach (int address in new[] { tiles, blocks }.Concat(pieces.Select(p => p.Address))) work.Free(address);
        }

        private static int Reserve(RomWorkspace work, int from, int size)
        {
            int target = work.Reserve(DataModule, from, size);
            return target >= 0 ? target : throw new InvalidOperationException($"The background needs {size:N0} more bytes. " + ExpandedStorage.Advice(RomDocument.Current));
        }

        private static void WriteTiles(RomWorkspace work, int bank, int map, MapBackground background)
        {
            var kind = KindOf(map);
            var routine = _settings.Routine;
            Remove(work, bank, map);

            // The blocks of the game stay the first ones, so that screens which did not change can be used as they are.
            var words = new List<byte>();
            byte[] Take(int address, int length) => work.Data.Skip(work.Header + address).Take(length).ToArray();
            const int rowBlocks = 16;
            int Rows(int blocks) => (blocks + rowBlocks - 1) / rowBlocks;
            var wordTable = Take(At(kind.Blocks), Rows(kind.BlockCount) * rowBlocks * 8).ToList();
            var collisionTable = Take(At(kind.Collision), Rows(kind.BlockCount) * rowBlocks * 4).ToList();
            var groundTable = Take(At(_settings.Ground), kind.BlockCount).ToList();

            string KeyOf(int number)
            {
                int block = ToBlock(number);
                var key = new StringBuilder();
                for (int t = 0; t < WordsPerBlock; t++)
                {
                    int word = block * 2 + t % 2 * 2 + t / 2 * 0x40;
                    key.Append((char)(wordTable[word] << 8 | wordTable[word + 1])).Append((char)collisionTable[block + t % 2 + t / 2 * 0x20]);
                }
                return key.Append((char)groundTable[number]).ToString();
            }
            var keys = new List<string>();
            var numbers = new Dictionary<string, int>();
            for (int i = 0; i < kind.BlockCount; i++)
            {
                keys.Add(KeyOf(i));
                if (!numbers.ContainsKey(keys[i])) numbers.Add(keys[i], i);
            }

            int layout = Layout(work.Data, work.Header, map), count = background.Rows * background.Columns;
            var pointers = new int[count];
            var own = new List<KeyValuePair<int, byte[]>>();
            for (int cell = 0; cell < count; cell++)
            {
                int original = U16(work.Data, work.Header + At(_settings.Screens) + work.Data[work.Header + layout + 2 + cell] * 2);
                var screen = Take(ToScreen(original), ScreenLength);
                bool isSame = true;
                for (int i = 0; i < ScreenBlocks * ScreenBlocks; i++)
                {
                    int left = cell % background.Columns * ScreenBlocks + i % ScreenBlocks, top = cell / background.Columns * ScreenBlocks + i / ScreenBlocks;
                    var key = new StringBuilder();
                    for (int t = 0; t < WordsPerBlock; t++)
                    {
                        int at = (top * 2 + t / 2) * background.Width + left * 2 + t % 2;
                        key.Append((char)background.Words[at]).Append((char)background.Collision[at]);
                    }
                    string wanted = key.Append((char)background.Ground[top * background.Columns * ScreenBlocks + left]).ToString();
                    int old = ToNumber(U16(screen, i * 2));
                    if (old < keys.Count && keys[old] == wanted) continue;
                    isSame = false;
                    if (!numbers.TryGetValue(wanted, out int number))
                    {
                        number = keys.Count;
                        if (number >= 0x800) throw new InvalidOperationException("The picture has too many different squares of 16 x 16 pixels.");
                        while (wordTable.Count < Rows(number + 1) * rowBlocks * 8) wordTable.Add(0);
                        while (collisionTable.Count < Rows(number + 1) * rowBlocks * 4) collisionTable.Add(0);
                        int block = ToBlock(number);
                        for (int t = 0; t < WordsPerBlock; t++)
                        {
                            int word = block * 2 + t % 2 * 2 + t / 2 * 0x40;
                            wordTable[word] = (byte)(wanted[t * 2] >> 8);
                            wordTable[word + 1] = (byte)wanted[t * 2];
                            collisionTable[block + t % 2 + t / 2 * 0x20] = (byte)wanted[t * 2 + 1];
                        }
                        groundTable.Add((byte)wanted[WordsPerBlock * 2]);
                        keys.Add(wanted);
                        numbers.Add(wanted, number);
                    }
                    HexConvert.WriteNumber(ToBlock(number), 2, Endian.Little).CopyTo(screen, i * 2);
                }
                if (isSame) pointers[cell] = original;
                else own.Add(new KeyValuePair<int, byte[]>(cell, screen));
            }

            int from = At(kind.Tiles);
            var packed = Lz77Rle.Compress(Pack(background.Tiles));
            int tiles = Reserve(work, from, packed.Length);
            work.Write(tiles, packed);
            var tables = wordTable.Concat(collisionTable).Concat(groundTable).ToArray();
            int start = Reserve(work, At(kind.Blocks), tables.Length);
            work.Write(start, tables);

            // The address of a screen has no lowest byte.
            const int perPiece = 32, round = 0x100;
            foreach (var piece in own.GroupBy(s => Convert.ToBase64String(s.Value)).Select((s, i) => new { Cells = s.ToList(), Index = i }).GroupBy(s => s.Index / perPiece))
            {
                int address = Reserve(work, At(_settings.Screens), piece.Count() * ScreenLength + round - 1);
                address = (address + round - 1) / round * round;
                foreach (var screen in piece)
                {
                    work.Write(address, screen.Cells[0].Value);
                    foreach (var cell in screen.Cells) pointers[cell.Key] = GameAddress.FromOffset(address) >> 8;
                    address += ScreenLength;
                }
            }

            work.Write(bank + Slot(routine.Tiles) + map * LongLength, Address(tiles));
            work.Write(bank + Slot(routine.Blocks) + map * LongLength, Address(start));
            work.Write(bank + Slot(routine.Collision) + map * LongLength, Address(start + wordTable.Count));
            work.Write(bank + Slot(routine.Ground) + map * LongLength, Address(start + wordTable.Count + collisionTable.Count));
            // Every map has a fixed place for its list.
            int cells = Slot(routine.CellData) + Enumerable.Range(0, map).Sum(i => work.Data[work.Header + Layout(work.Data, work.Header, i)] * work.Data[work.Header + Layout(work.Data, work.Header, i) + 1]) * 2;
            if (cells + count * 2 > Slot(routine.Colors)) throw new InvalidOperationException("The maps are too large for the list of their screens.");
            work.Write(bank + cells, pointers.SelectMany(p => HexConvert.WriteNumber(p, 2, Endian.Little)).ToArray());
            work.Write(bank + Slot(routine.Cells) + map * 2, HexConvert.WriteNumber(cells | 0x8000, 2, Endian.Little));

            var check = Read(work.Data, work.Header, map);
            if (check == null || !check.Render().Pixels.SequenceEqual(background.Render().Pixels) || !check.Collision.SequenceEqual(background.Collision) || !check.Ground.SequenceEqual(background.Ground))
                throw new InvalidOperationException("The background could not be stored correctly. Nothing was changed.");
        }

        #endregion
    }
}
