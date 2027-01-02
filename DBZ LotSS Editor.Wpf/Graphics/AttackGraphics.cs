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
    /// The backgrounds, beams and effects of attacks. Several of them share the tiles of one compressed set.
    /// Backgrounds are tile maps which the game stores in different ways, effects are made of sprites. AttackGraphics.json says where everything is.
    /// </summary>
    internal static class AttackGraphics
    {
        public const string FileName = "AttackGraphics.json", ListName = "SpriteEditor.Attacks";
        public const int Columns = 32, LargestSet = 0x8000;

        /// <summary>How the game stores the tile map.</summary>
        public enum MapLayout
        {
            /// <summary>Nothing is known about it.</summary>
            None,
            /// <summary>Pieces: a position, then tiles. FFFE starts another piece, FFFF ends.</summary>
            Patches,
            /// <summary>A compressed map.</summary>
            Packed,
            /// <summary>Lists of rows which are the same on both sides: the empty tiles at the border, then the tiles of a quarter.</summary>
            Rows,
            /// <summary>A position, then tiles. Behind the right border it goes on in the next row, under the first tile.</summary>
            Block,
            /// <summary>Tile numbers of one byte with a fixed width.</summary>
            Bytes,
            /// <summary>The same tile in some rows.</summary>
            Fill
        }

        public sealed class Item
        {
            public string Id { get; set; }
            public MapLayout Layout { get; set; }

            /// <summary>Where the map is, or the place of a pointer to it with 2 or 3 bytes.</summary>
            public string Address { get; set; }
            public string Pointer { get; set; }
            public int PointerLength { get; set; } = 2;

            /// <summary>For fixed layouts, in tiles.</summary>
            public int Start { get; set; }
            public int Width { get; set; }
            public int Count { get; set; }

            /// <summary>Added to the tile numbers of rows, and the row from which on they are upside down.</summary>
            public int FirstTile { get; set; }
            public int FlipFrom { get; set; } = int.MaxValue;

            /// <summary>The pictures of an effect.</summary>
            public List<int> Frames { get; set; }

            /// <summary>Behind the name when there is more than one picture.</summary>
            public string Part { get; set; }
            public string Palette { get; set; }
            [JsonIgnore] public int Number => HexConvert.ToInt(Id);
        }

        private sealed class Settings
        {
            public string SetPointers { get; set; }
            public int SetCount { get; set; }
            public string SetNumbers { get; set; }

            /// <summary>Sets with the parts of battlers. The page of the battlers shows them put together.</summary>
            public List<string> BattlerSets { get; set; }

            /// <summary>Graphics from the first number on use the set of another one.</summary>
            public Dictionary<string, string> SameSet { get; set; }
            public string Frames { get; set; }
            public int Rows { get; set; }
            public List<Item> Items { get; set; }
        }

        private static Settings _settings;
        private static readonly Dictionary<int, System.Windows.Media.ImageSource> _pictures = new Dictionary<int, System.Windows.Media.ImageSource>();
        private static readonly Dictionary<int, byte[]> _tiles = new Dictionary<int, byte[]>();

        /// <summary>Reads the file. The built-in one is used when it is missing or damaged.</summary>
        /// <returns>What is wrong with the file, or null.</returns>
        public static string Load(string path, byte[] builtIn)
        {
            string problem = null;
            try
            {
                if (File.Exists(path))
                {
                    Read(File.ReadAllBytes(path));
                    return null;
                }
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException || ex is FormatException || ex is ArgumentException)
            {
                problem = $"{FileName}: {ex.Message}";
            }
            Read(builtIn);
            return problem;
        }

        private static void Read(byte[] content)
        {
            var settings = JsonConvert.DeserializeObject<Settings>(Encoding.UTF8.GetString(content).TrimStart('\uFEFF'));
            if (settings?.Items == null || settings.SetCount <= 0) throw new FormatException("The sets or the items are missing.");
            _settings = settings;
            Forget();
        }

        /// <summary>Has to be called when the ROM changes.</summary>
        public static void Forget()
        {
            _pictures.Clear();
            _tiles.Clear();
        }

        public static IEnumerable<int> GraphicsPointers => Enumerable.Range(0, _settings.SetCount).Select(i => HexConvert.ToInt(_settings.SetPointers) + i * 3);
        private static int U16(byte[] data, int at) => at >= 0 && at + 2 <= data.Length ? data[at] | data[at + 1] << 8 : 0;

        /// <summary>True for a set which is edited on the page of the battlers.</summary>
        public static bool IsBattler(int set) => _settings.BattlerSets?.Any(s => HexConvert.ToInt(s) == set) == true;

        /// <summary>The set of tiles which the game loads for a number.</summary>
        public static int SetOf(int id)
        {
            var rom = RomDocument.Current;
            if (_settings.SameSet != null && _settings.SameSet.TryGetValue("0x" + id.ToString("X2"), out string same)) id = HexConvert.ToInt(same);
            int at = rom.HeaderSize + HexConvert.ToInt(_settings.SetNumbers) + id;
            return rom.CanRead(at, 1) ? rom.Data[at] : -1;
        }

        /// <summary>The headerless address of a set.</summary>
        public static int AddressOf(int set)
        {
            var rom = RomDocument.Current;
            int at = rom.HeaderSize + HexConvert.ToInt(_settings.SetPointers) + set * 3;
            return set < 0 || !rom.CanRead(at, 3) ? -1 : GameAddress.ToOffset((int)HexConvert.ReadNumber(rom.Read(at, 3), Endian.Little));
        }

        public static byte[] TilesOf(int set)
        {
            if (_tiles.TryGetValue(set, out var tiles)) return tiles;
            var rom = RomDocument.Current;
            int address = AddressOf(set);
            var block = address < 0 || !rom.CanRead(rom.HeaderSize + address, 2) ? null : Lz77Rle.Decompress(rom.Data, rom.HeaderSize + address, LargestSet, true).FirstOrDefault();
            return _tiles[set] = block?.Data ?? new byte[0];
        }

        public static IEnumerable<Item> ItemsOf(int set) => _settings.Items.Where(i => i.Layout != MapLayout.None || i.Frames != null).Where(i => SetOf(i.Number) == set);

        /// <summary>True when the tiles of the set are for sprites, which have more colors.</summary>
        public static bool IsForSprites(int set) => ItemsOf(set).Any(i => i.Frames != null);

        public static Rgb[] PaletteOf(Item item) => GameText.ReadPalette(RomDocument.Current, HexConvert.ToInt(item.Palette));

        /// <summary>The usual name of a number, from the list for the scripts.</summary>
        public static string NameOf(int id) => SkillScripts.Library.Format.Values.TryGetValue("Graphics", out var list) ? list.FirstOrDefault(v => v.Number == id)?.Name : null;

        #region Maps

        /// <summary>The tiles of a background as pieces, without the empty ones. Null when it cannot be read.</summary>
        public static List<SpritePiece> ReadMap(Item item)
        {
            var rom = RomDocument.Current;
            var map = new int[Columns * Columns];
            int start = FindMap(item);
            if (start < 0) return null;
            switch (item.Layout)
            {
                case MapLayout.Patches: if (!ReadPatches(rom.Data, start, map)) return null; break;
                case MapLayout.Packed: if (!ReadPacked(rom.Data, start, map)) return null; break;
                case MapLayout.Rows: ReadRows(rom.Data, start, item, map); break;
                case MapLayout.Block: ReadBlock(rom.Data, start, map); break;
                case MapLayout.Bytes:
                    for (int row = item.Start, at = start; row < Columns * _settings.Rows; row += Columns)
                        for (int i = 0; i < item.Width && at < rom.Data.Length; i++) Set(map, row + i, rom.Data[at++]);
                    break;
                case MapLayout.Fill:
                    for (int i = 0; i < item.Count; i++) Set(map, item.Start + i, item.FirstTile);
                    break;
                default: return null;
            }

            var tiles = TilesOf(SetOf(item.Number));
            int size = TileCodec.BytesPerTile(TileEncoding.Planar2Bpp);
            bool IsEmpty(int tile) => (tile + 1) * size > tiles.Length || Enumerable.Range(tile * size, size).All(b => tiles[b] == 0);
            return Enumerable.Range(0, Columns * _settings.Rows).Where(i => !IsEmpty(map[i] & 0x3FF))
                .Select(i => new SpritePiece { X = i % Columns * 8, Y = i / Columns * 8, Tile = map[i] & 0x3FF, Attributes = map[i] >> 8 & 0xFC }).ToList();
        }

        private static int FindMap(Item item)
        {
            if (item.Layout == MapLayout.Fill) return 0;
            var rom = RomDocument.Current;
            if (item.Address != null) return rom.HeaderSize + HexConvert.ToInt(item.Address);
            if (item.Pointer == null) return -1;
            int pointer = HexConvert.ToInt(item.Pointer), at = rom.HeaderSize + pointer;
            if (!rom.CanRead(at, item.PointerLength)) return -1;
            return rom.HeaderSize + (item.PointerLength == 3 ? GameAddress.ToOffset((int)HexConvert.ReadNumber(rom.Read(at, 3), Endian.Little)) : pointer & ~0x7FFF | U16(rom.Data, at) & 0x7FFF);
        }

        private static void Set(int[] map, int at, int value)
        {
            if (at >= 0 && at < map.Length) map[at] = value;
        }

        private static bool ReadPatches(byte[] data, int at, int[] map)
        {
            const int more = 0xFFFE, end = 0xFFFF;
            for (int position = U16(data, at) / 2, safety = 0; safety < map.Length * 4; safety++)
            {
                int value = U16(data, at += 2);
                if (value == end) return true;
                if (value == more) position = U16(data, at += 2) / 2;
                else Set(map, position++, value);
            }
            return false;
        }

        private static bool ReadPacked(byte[] data, int at, int[] map)
        {
            var block = at + 2 > data.Length ? null : Lz77Rle.Decompress(data, at, map.Length * 2, true).FirstOrDefault();
            if (block == null) return false;
            for (int i = 0; i < map.Length && i * 2 + 1 < block.Data.Length; i++) map[i] = U16(block.Data, i * 2);
            return true;
        }

        private static void ReadBlock(byte[] data, int at, int[] map)
        {
            int position = U16(data, at) / 2, first = position;
            for (int safety = 0; safety < map.Length; safety++)
            {
                int value = U16(data, at += 2);
                if (value == 0xFFFF) return;
                Set(map, position++, value);
                if (position % Columns == 0) position = first += Columns;
            }
        }

        private static void ReadRows(byte[] data, int list, Item item, int[] map)
        {
            int bank = list & ~0x7FFF;
            // The header moves everything, but not the banks.
            int header = RomDocument.Current.HeaderSize;
            bank = header + (list - header & ~0x7FFF);
            for (int row = 0; row < (item.Count > 0 ? item.Count : _settings.Rows); row++)
            {
                int pointer = U16(data, list + row * 2);
                if (pointer == 0) return;
                int at = bank + (pointer & 0x7FFF);
                if (at >= data.Length) return;
                int empty = data[at++], attributes = row >= item.FlipFrom ? 0x8000 : 0;
                for (int column = 0; column < Columns; column++)
                {
                    if (column < empty || column >= Columns - empty) continue;
                    if (at >= 0 && at < data.Length) Set(map, row * Columns + column, data[at] + item.FirstTile | attributes);
                    int next = column + 1;
                    // To the middle and back again, with the tiles mirrored.
                    if (next % (Columns / 2) == 0) attributes |= 0x4000;
                    else at += next < Columns / 2 ? 1 : -1;
                }
            }
        }

        #endregion

        /// <summary>A picture of an effect. The first byte tells the size of the pieces, 80 ends the list.</summary>
        public static List<SpritePiece> ReadFrame(int frame, out bool isLarge)
        {
            var rom = RomDocument.Current;
            var pieces = new List<SpritePiece>();
            isLarge = false;
            int table = HexConvert.ToInt(_settings.Frames), pointer = rom.HeaderSize + table + frame * 2;
            if (!rom.CanRead(pointer, 2)) return pieces;
            int at = rom.HeaderSize + (table & ~0x7FFF | U16(rom.Data, pointer) & 0x7FFF);
            if (!rom.CanRead(at, 1)) return pieces;
            isLarge = (rom.Data[at] & 1) != 0;
            for (at++; rom.CanRead(at, 4) && rom.Data[at] != 0x80 && pieces.Count < 128; at += 4)
                pieces.Add(new SpritePiece { Y = (sbyte)rom.Data[at], Tile = rom.Data[at + 1] | (rom.Data[at + 2] & 1) << 8, Attributes = rom.Data[at + 2] & 0xFE, X = (sbyte)rom.Data[at + 3] });
            // The first piece is the one in front.
            pieces.Reverse();
            return pieces;
        }

        public static Pose CreatePose(Item item, int frame, Rgb[] palette = null)
        {
            var tiles = TilesOf(SetOf(item.Number));
            if (tiles.Length == 0) return null;
            bool isLarge = false;
            var pieces = item.Frames == null ? ReadMap(item) : ReadFrame(frame, out isLarge);
            if (pieces == null || pieces.Count == 0) return null;
            return new Pose
            {
                Tiles = tiles, Pieces = pieces, Large = isLarge, Palette = palette ?? PaletteOf(item), IsGrid = item.Frames == null,
                Encoding = item.Frames == null ? TileEncoding.Planar2Bpp : TileEncoding.Planar4Bpp
            };
        }

        /// <summary>The picture of a number for the scripts, or null.</summary>
        public static System.Windows.Media.ImageSource Draw(int id)
        {
            if (!RomDocument.Current.IsOpen) return null;
            if (_pictures.TryGetValue(id, out var picture)) return picture;
            // Of an animation, one from the middle shows most.
            var items = _settings.Items.Where(i => i.Number == id && (i.Layout != MapLayout.None || i.Frames != null)).ToList();
            var item = items.Count == 0 ? null : items[items.Count / 2];
            var pose = item == null ? null : CreatePose(item, item.Frames?[item.Frames.Count / 2] ?? 0);
            if (pose != null)
            {
                var bounds = pose.Bounds;
                var image = new ColorImage(bounds.Width, bounds.Height);
                image.Draw(pose.Render(bounds), pose.Palette, 0, 0);
                picture = ImageFile.ToBitmap(image);
            }
            return _pictures[id] = picture;
        }
    }

    /// <summary>All pictures which are made of the tiles of one set.</summary>
    internal sealed class AttackPoses : IPoseSource
    {
        private static readonly IChangeSource Source = new ChangeSource("Spritesheet", "Attacks");
        private readonly int _set;
        private readonly Func<string, bool> _confirm;
        private readonly Rgb[] _palette;
        private readonly List<Pose> _poses = new List<Pose>();

        /// <param name="palette">Another palette for all pictures. 0 or that of the first one for the usual colors.</param>
        /// <param name="confirm">Asks a question before the import goes on.</param>
        public AttackPoses(int set, int palette, Func<string, bool> confirm)
        {
            _set = set;
            _confirm = confirm;
            var frames = new HashSet<int>();
            var first = AttackGraphics.ItemsOf(set).FirstOrDefault();
            if (palette != 0 && first != null && palette != HexConvert.ToInt(first.Palette)) _palette = GameText.ReadPalette(RomDocument.Current, palette);
            foreach (var item in AttackGraphics.ItemsOf(set))
            {
                if (item.Frames == null) Add(item, 0, item.Id.Substring(2) + (item.Part == null ? "" : $" ({item.Part})"), AttackGraphics.NameOf(item.Number));
                else foreach (int frame in item.Frames.Where(frames.Add))
                    Add(item, frame, $"Picture {frame:X2}", $"in {string.Join(", ", AttackGraphics.ItemsOf(set).Where(i => i.Frames?.Contains(frame) == true).Select(i => i.Id.Substring(2)))}");
            }
            if (_poses.Count == 0) Remark = "No animation of the game uses these tiles, so there is no picture which they are put together to. The Tiles tab shows them.";
        }

        private void Add(AttackGraphics.Item item, int frame, string name, string userName)
        {
            var pose = AttackGraphics.CreatePose(item, frame, _palette);
            if (pose == null) return;
            pose.Name = name;
            pose.UserName = userName;
            _poses.Add(pose);
        }

        public IReadOnlyList<Pose> Poses => _poses;
        public string Remark { get; }
        public bool CanEditPieces => false;

        /// <summary>Backgrounds have a fixed place on the screen. The game moves some of them from there.</summary>
        public ColorImage DrawScene(Pose pose)
        {
            if (!pose.IsGrid) return null;
            var screen = new SpriteBounds(0, 0, 256, 224);
            var image = new ColorImage(screen.Width, screen.Height, new Rgb(32, 32, 40));
            image.Draw(pose.Render(screen), pose.Palette, 0, 0);
            return image;
        }

        public void SavePieces(Pose pose, IReadOnlyList<SpritePiece> pieces) => throw new NotSupportedException();

        public void Import(PoseSheet sheet, IReadOnlyList<IndexedImage> pictures) => PlacePlan.Run(() =>
        {
            var changed = Enumerable.Range(0, _poses.Count).Where(i => pictures[i] != null).ToList();
            if (changed.Count == 0) return;
            var tiles = TileMerge.Apply(_poses[0].Tiles, changed.Select(i => new TileMerge.Change { Pose = _poses[i], Picture = pictures[i] }).ToList(), sheet.Cell);

            // Tiles are shared, so others can look different now as well.
            var others = _poses.Where((p, i) => pictures[i] == null
                && !SpriteAssembly.Render(p.Pieces, tiles, p.Bounds, p.Large, p.Encoding).Pixels.SequenceEqual(p.Render(p.Bounds).Pixels)).ToList();
            if (others.Count > 0 && !_confirm($"These pictures use some of the same tiles, so they change as well: {string.Join(", ", others.Take(12).Select(p => p.ToString()))}{(others.Count > 12 ? $" and {others.Count - 12} more" : "")}."))
                throw new OperationCanceledException();

            var packed = Lz77Rle.Compress(tiles);
            var work = new RomWorkspace();
            int address = AttackGraphics.AddressOf(_set), length = CharacterSheets.Block(work.Data, work.Header, address)?.CompressedLength ?? 0;
            int room = work.Room(address, length);
            if (packed.Length <= room)
            {
                Array.Resize(ref packed, room);
                work.Write(address, packed);
            }
            else
            {
                var pointers = AttackGraphics.GraphicsPointers.Where(p => GameAddress.ToOffset((int)HexConvert.ReadNumber(work.Data.Skip(work.Header + p).Take(3).ToArray(), Endian.Little)) == address).ToArray();
                work.MoveGraphics(AttackGraphics.ListName, address, packed, pointers, "This set of tiles");
            }
            work.Commit(Source);
        });
    }

    /// <summary>Changes the tiles which several pictures share, so that all of the edited ones look as they should.</summary>
    internal static class TileMerge
    {
        public sealed class Change
        {
            public Pose Pose;
            public IndexedImage Picture;
        }

        public static byte[] Apply(byte[] tiles, IReadOnlyList<Change> changes, SpriteBounds cell)
        {
            var result = (byte[])tiles.Clone();
            // Pixels of tiles which somebody has changed, with the first who did.
            var decided = new Dictionary<int, Tuple<int, Pose>>();
            foreach (var change in changes)
            {
                var pose = change.Pose;
                var before = pose.Render(cell).Pixels;
                int size = pose.Large ? 16 : 8, colors = TileCodec.Colors(pose.Encoding);
                var seen = new HashSet<int>();
                for (int i = pose.Pieces.Count - 1; i >= 0; i--)
                {
                    var piece = pose.Pieces[i];
                    for (int y = 0; y < size; y++)
                        for (int x = 0; x < size; x++)
                        {
                            int left = piece.X + x - cell.Left, top = piece.Y + y - cell.Top, at = top * cell.Width + left;
                            if (left < 0 || top < 0 || left >= cell.Width || top >= cell.Height || seen.Contains(at)) continue;
                            int sourceX = piece.FlipX ? size - 1 - x : x, sourceY = piece.FlipY ? size - 1 - y : y;
                            int tile = piece.Tile + sourceX / 8 + sourceY / 8 * 16;
                            int old = SpriteAssembly.GetPixel(tiles, tile, sourceX % 8, sourceY % 8, pose.Encoding);
                            if (change.Picture.Pixels[at] == before[at])
                            {
                                if (old != 0) seen.Add(at);
                                continue;
                            }
                            // A new pixel goes to the piece in front.
                            seen.Add(at);
                            if ((tile + 1) * TileCodec.BytesPerTile(pose.Encoding) > result.Length) continue;
                            int value = change.Picture.Pixels[at] == 0 ? 0 : change.Picture.Pixels[at] - SpriteAssembly.FirstColor(piece, pose.Encoding) & colors - 1;
                            int key = tile << 6 | sourceY % 8 << 3 | sourceX % 8;
                            if (decided.TryGetValue(key, out var other) && other.Item1 != value)
                                throw new InvalidOperationException(other.Item2 == pose
                                    ? $"{pose}: the game shows the same tile in several places of this picture, also mirrored. They have to be changed in the same way."
                                    : $"{pose} and {other.Item2} use the same tiles, but were changed in different ways.");
                            decided[key] = Tuple.Create(value, pose);
                            SpriteAssembly.SetPixel(result, tile, sourceX % 8, sourceY % 8, value, pose.Encoding);
                        }
                }
            }
            foreach (var change in changes)
                if (!SpriteAssembly.Render(change.Pose.Pieces, result, cell, change.Pose.Large, change.Pose.Encoding).Pixels.SequenceEqual(change.Picture.Pixels))
                    throw new InvalidOperationException($"{change.Pose} cannot look like this. Either something was drawn where the game has no tile, "
                        + "or a tile which appears several times (also mirrored) was not changed in the same way everywhere.");
            return result;
        }
    }
}
