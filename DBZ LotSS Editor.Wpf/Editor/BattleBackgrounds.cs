using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using HexTools.Core;
using Newtonsoft.Json;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// The backgrounds of battles. Each has a picture in front and one with the sky behind it. The game stores the maps and the colors for every background,
    /// but nearly all share the same tiles. A background which was changed gets its own ones, which a small routine finds.
    /// BattleBackgrounds.json has the addresses and the routine, Documents/battle-backgrounds.md explains both.
    /// </summary>
    internal static class BattleBackgrounds
    {
        public const string FileName = "BattleBackgrounds.json", ListName = "BattleBackgrounds", Module = "BattleBackgroundRoutine", DataModule = "BattleBackgrounds";
        private const int PointerLength = 3, FrontMaps = 2, BackMaps = 4, Pointers = 2 + FrontMaps + BackMaps, Record = Pointers * PointerLength, MapColumns = 32, BackRows = 64, ColorBytes = BattleBackgroundLayer.Colors * 2;

        private sealed class Settings
        {
            public int Count { get; set; }
            public string Scenes { get; set; }

            /// <summary>Which row of pixels of the picture in the back is at the top of the screen when both battlers stand on the ground.</summary>
            public int Horizon { get; set; }
            public int FrontRows { get; set; }
            public int MaximumTiles { get; set; }
            public string FrontTiles { get; set; }
            public Dictionary<string, string> OtherFrontTiles { get; set; }
            public string BackTiles { get; set; }

            /// <summary>The picture in front covers everything.</summary>
            public List<string> WithoutBack { get; set; }

            /// <summary>Where the pointers to own tiles are in the block of the routine. In front of them are the original pointers of all backgrounds.</summary>
            public string OwnTiles { get; set; }
            public RoutineBlock Routine { get; set; }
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
            if (settings?.Scenes == null || settings.Count <= 0 || settings.FrontRows <= 0 || settings.FrontTiles == null || settings.BackTiles == null || settings.OwnTiles == null || settings.Routine?.IsValid != true)
                throw new FormatException("The addresses are missing.");
            return settings;
        }

        public static int Count => _settings.Count;
        public static int MaximumTiles => _settings.MaximumTiles;
        public static int Horizon => _settings.Horizon;
        public static bool HasBack(int scene) => _settings.WithoutBack?.Any(s => HexConvert.ToInt(s) == scene) != true;

        private static int RecordOf(int scene) => HexConvert.ToInt(_settings.Scenes) + scene * Record;
        private static int PaletteAt(int scene, bool isBack) => RecordOf(scene) + (isBack ? PointerLength : 0);
        private static int MapAt(int scene, bool isBack, int map) => RecordOf(scene) + (2 + (isBack ? FrontMaps : 0) + map) * PointerLength;
        private static int OwnTilesAt(int block, int scene, bool isBack) => block + HexConvert.ToInt(_settings.OwnTiles) + (scene * 2 + (isBack ? 1 : 0)) * PointerLength;
        private static int Pointer(byte[] data, int address) => address + PointerLength > data.Length ? -1 : GameAddress.ToOffset(data[address] | data[address + 1] << 8 | data[address + 2] << 16);

        private static int TilesOf(byte[] data, int header, int scene, bool isBack)
        {
            int block = RoutineBlock.Find(data, header, Module);
            if (block >= 0 && data[header + OwnTilesAt(block, scene, isBack) + PointerLength - 1] != 0) return Pointer(data, header + OwnTilesAt(block, scene, isBack));
            if (isBack) return HexConvert.ToInt(_settings.BackTiles);
            var other = _settings.OtherFrontTiles?.Where(t => HexConvert.ToInt(t.Key) == scene).Select(t => t.Value).FirstOrDefault();
            return HexConvert.ToInt(other ?? _settings.FrontTiles);
        }

        /// <summary>Where the 32 colors of a picture are.</summary>
        public static int PaletteAddress(byte[] data, int header, int scene, bool isBack) => Pointer(data, header + PaletteAt(scene, isBack));

        /// <summary>The other backgrounds with the same colors.</summary>
        public static List<int> FindUsers(byte[] data, int header, int scene, bool isBack)
        {
            int address = PaletteAddress(data, header, scene, isBack);
            return Enumerable.Range(0, Count).Where(s => s != scene && (PaletteAddress(data, header, s, false) == address || PaletteAddress(data, header, s, true) == address)).ToList();
        }

        /// <summary>Where the tiles of a picture are.</summary>
        public static int TilesAddress(byte[] data, int header, int scene, bool isBack) => TilesOf(data, header, scene, isBack);

        /// <summary>All backgrounds with the same tiles, this one as well.</summary>
        public static List<int> FindTileUsers(byte[] data, int header, int scene, bool isBack)
        {
            int address = TilesOf(data, header, scene, isBack);
            return Enumerable.Range(0, Count).Where(s => (!isBack || HasBack(s)) && TilesOf(data, header, s, isBack) == address).ToList();
        }

        /// <summary>Changes the tiles for all backgrounds which share them, as one undo step. The original ones stay, so that they can come back.</summary>
        /// <exception cref="InvalidOperationException">There is no space for them.</exception>
        public static void WriteTiles(IChangeSource source, int scene, bool isBack, byte[] tiles) => PlacePlan.Run(() =>
        {
            var work = new RomWorkspace();
            int block = Prepare(work), from = TilesOf(work.Data, work.Header, scene, isBack);
            var users = FindTileUsers(work.Data, work.Header, scene, isBack);
            work.MoveGraphics(DataModule, from, Lz77Rle.Compress(tiles), users.Select(s => OwnTilesAt(block, s, isBack)).ToArray(), "The tiles");
            work.Commit(source);
        });

        /// <summary>Null when the data cannot be read.</summary>
        public static BattleBackgroundLayer Read(byte[] data, int header, int scene, bool isBack)
        {
            if (scene < 0 || scene >= Count || header + RecordOf(scene) + Record > data.Length) return null;
            var tiles = CharacterSheets.Block(data, header, TilesOf(data, header, scene, isBack))?.Data;
            int palette = header + PaletteAddress(data, header, scene, isBack);
            if (tiles == null || palette < header || palette + ColorBytes > data.Length) return null;

            int count = isBack ? BackMaps : FrontMaps, across = BattleBackgroundLayer.Columns / MapColumns;
            var cells = new ushort[BattleBackgroundLayer.Columns * (isBack ? BackRows : _settings.FrontRows)];
            for (int m = 0; m < count; m++)
            {
                var map = Lz77Rle.DecompressData(data, header + Pointer(data, header + MapAt(scene, isBack, m)));
                if (map == null) return null;
                for (int i = 0; i * 2 + 1 < map.Length; i++)
                {
                    int place = (m / across * MapColumns + i / MapColumns) * BattleBackgroundLayer.Columns + m % across * MapColumns + i % MapColumns;
                    if (place < cells.Length) cells[place] = (ushort)(map[i * 2] | map[i * 2 + 1] << 8);
                }
            }
            return new BattleBackgroundLayer
            {
                Cells = cells,
                Tiles = tiles,
                Palette = Enumerable.Range(0, BattleBackgroundLayer.Colors).Select(i => Rgb.FromSnes((ushort)(data[palette + i * 2] | data[palette + i * 2 + 1] << 8))).ToArray()
            };
        }

        /// <summary>True when both halves of the front are the same picture.</summary>
        public static bool IsRepeated(byte[] data, int header, int scene) => Pointer(data, header + MapAt(scene, false, 0)) == Pointer(data, header + MapAt(scene, false, 1));

        /// <summary>True when the background has pictures of its own, and the original ones can come back.</summary>
        public static bool IsChanged(byte[] data, int header, int scene)
        {
            int block = RoutineBlock.Find(data, header, Module);
            return block >= 0 && (data.Skip(header + OwnTilesAt(block, scene, false)).Take(PointerLength * 2).Any(b => b != 0)
                || !data.Skip(header + block + scene * Record).Take(Record).SequenceEqual(data.Skip(header + RecordOf(scene)).Take(Record)));
        }

        private static int Prepare(RomWorkspace work)
        {
            int block = RoutineBlock.Find(work.Data, work.Header, Module);
            if (block >= 0) return block;
            block = _settings.Routine.Install(work, Module, "The backgrounds of the original game share their tiles");
            var records = new byte[Count * Record];
            Buffer.BlockCopy(work.Data, work.Header + RecordOf(0), records, 0, records.Length);
            work.Write(block, records);
            return block;
        }

        /// <summary>Stores a picture with its own tiles, as one undo step.</summary>
        /// <param name="behind">A new color behind everything, or null.</param>
        /// <exception cref="InvalidOperationException">There is no space for it.</exception>
        public static void Write(IChangeSource source, int scene, bool isBack, BattleBackgroundLayer layer, bool hasNewColors, Rgb? behind) => PlacePlan.Run(() =>
        {
            var work = new RomWorkspace();
            int block = Prepare(work);
            string name = "The background";
            void Store(int from, byte[] packed, params int[] pointers) => work.MoveGraphics(DataModule, from, packed, pointers, name);

            int tiles = OwnTilesAt(block, scene, isBack);
            Store(TilesOf(work.Data, work.Header, scene, isBack), Lz77Rle.Compress(layer.Tiles), tiles);

            int across = BattleBackgroundLayer.Columns / MapColumns, rows = isBack ? MapColumns : _settings.FrontRows;
            var maps = Enumerable.Range(0, isBack ? BackMaps : FrontMaps).Select(m =>
            {
                var bytes = new byte[MapColumns * rows * 2];
                for (int i = 0; i < MapColumns * rows; i++)
                {
                    int cell = layer.Cells[(m / across * MapColumns + i / MapColumns) * BattleBackgroundLayer.Columns + m % across * MapColumns + i % MapColumns];
                    bytes[i * 2] = (byte)cell;
                    bytes[i * 2 + 1] = (byte)(cell >> 8);
                }
                return Lz77Rle.CompressData(bytes);
            }).ToList();
            foreach (var same in maps.Select((map, number) => new { map, number }).GroupBy(m => Convert.ToBase64String(m.map)))
            {
                var pointers = same.Select(m => MapAt(scene, isBack, m.number)).ToArray();
                Store(Pointer(work.Data, work.Header + pointers[0]), same.First().map, pointers);
            }

            if (hasNewColors) WriteColors(work, scene, isBack, layer.Palette);
            // The console takes the color behind everything from the palettes of the picture in front.
            if (behind is Rgb color && isBack)
            {
                var front = Read(work.Data, work.Header, scene, false).Palette;
                for (int i = 0; i < front.Length; i += BattleBackgroundLayer.PaletteColors) front[i] = color;
                WriteColors(work, scene, false, front);
            }
            work.Commit(source);
        });

        private static void WriteColors(RomWorkspace work, int scene, bool isBack, Rgb[] colors)
        {
            // The original colors stay where they are, so that they can come back.
            int address = PaletteAddress(work.Data, work.Header, scene, isBack);
            if (!work.IsAdded(address) || FindUsers(work.Data, work.Header, scene, isBack).Count > 0 || PaletteAddress(work.Data, work.Header, scene, !isBack) == address) CopyColors(work, scene, isBack);
            work.Write(PaletteAddress(work.Data, work.Header, scene, isBack), colors.SelectMany(c => HexConvert.WriteNumber(c.ToSnes(), 2, Endian.Little)).ToArray());
        }

        /// <summary>Gives a picture its own copy of the colors.</summary>
        private static void CopyColors(RomWorkspace work, int scene, bool isBack)
        {
            int from = PaletteAddress(work.Data, work.Header, scene, isBack), target = work.Reserve(DataModule, from, ColorBytes);
            if (target < 0) throw new InvalidOperationException("There is no space for the colors. " + ExpandedStorage.Advice(RomDocument.Current));
            var bytes = new byte[ColorBytes];
            Buffer.BlockCopy(work.Data, work.Header + from, bytes, 0, ColorBytes);
            work.Write(target, bytes);
            work.Write(PaletteAt(scene, isBack), HexConvert.WriteNumber(GameAddress.FromOffset(target), PointerLength, Endian.Little));
        }

        /// <summary>Gives both pictures colors which no other background has.</summary>
        public static void SetOwnColors(IChangeSource source, int scene) => PlacePlan.Run(() =>
        {
            var work = new RomWorkspace();
            Prepare(work);
            foreach (bool isBack in new[] { false, true })
                if (FindUsers(work.Data, work.Header, scene, isBack).Count > 0) CopyColors(work, scene, isBack);
            work.Commit(source);
        });

        /// <summary>Shows the pictures and colors of the original game again.</summary>
        public static void Reset(IChangeSource source, int scene) => PlacePlan.Run(() =>
        {
            var work = new RomWorkspace();
            int block = RoutineBlock.Find(work.Data, work.Header, Module);
            if (block < 0) return;
            var places = Enumerable.Range(0, Pointers).Select(i => RecordOf(scene) + i * PointerLength).Concat(new[] { OwnTilesAt(block, scene, false), OwnTilesAt(block, scene, true) }).ToList();
            var old = places.Select(p => Pointer(work.Data, work.Header + p)).Distinct().ToList();
            var original = new byte[Record];
            Buffer.BlockCopy(work.Data, work.Header + block + scene * Record, original, 0, Record);
            work.Write(RecordOf(scene), original);
            work.Write(OwnTilesAt(block, scene, false), new byte[PointerLength * 2]);
            // Only the pointers of the backgrounds can lead there.
            var used = Enumerable.Range(0, Count * Pointers).Select(i => RecordOf(0) + i * PointerLength)
                .Concat(Enumerable.Range(0, Count * 2).Select(i => OwnTilesAt(block, 0, false) + i * PointerLength)).Select(p => Pointer(work.Data, work.Header + p)).ToList();
            foreach (int address in old.Except(used).Where(work.IsAdded)) work.Free(address);
            if (!Enumerable.Range(0, Count).Any(s => IsChanged(work.Data, work.Header, s))) _settings.Routine.Uninstall(work, Module);
            work.Commit(source);
        });
    }
}
