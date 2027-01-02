using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// The characters which fly over the map. The game shows them as one large picture in mode 7, which it can turn and scale.
    /// The picture is made of 8 x 8 tiles on a grid, without mirroring. Its map is a list of runs:
    /// a position (two bytes, only where the run does not follow the last one), a count, $80 for single tiles, $81 for one repeated tile
    /// or $82 for tiles which count up, and the tile or tiles. $FFFF is the end.
    /// </summary>
    internal sealed class FlyerPoses : IPoseSource
    {
        // The map has 128 x 128 places. The game turns the picture around the middle of the screen.
        private const int MapWidth = 128, Origin = 128;

        /// <summary>A second flyer has the other half of the 256 tiles.</summary>
        private const int MaximumTiles = 128;
        private const int Bytes = SpriteAssembly.BytesPerTile;

        private readonly DefinitionFile<SpriteItem> _file;
        private readonly SpriteItem _item;
        private readonly string _owner;
        private readonly CompressedBlock _block;
        private readonly int _map, _mapLength;
        private readonly Pose _pose;

        /// <summary>Returns null when the game has no flyer with the graphics of this entry.</summary>
        public static FlyerPoses Find(DefinitionFile<SpriteItem> file, SpriteItem item, Rgb[] palette, PosePalette paletteSource = null)
        {
            var source = new FlyerPoses(file, item, palette, paletteSource);
            return source._pose == null ? null : source;
        }

        public static PosePalette FindPalette(DefinitionFile<SpriteItem> file, SpriteItem item, int address) => new PosePalette("PaletteEditor.Flyers", 0, address,
            file.List.Where(i => i != item && HexConvert.ToInt(i.Palette) == address).Select(i => i.Name));

        private FlyerPoses(DefinitionFile<SpriteItem> file, SpriteItem item, Rgb[] palette, PosePalette paletteSource)
        {
            _file = file;
            _item = item;
            _owner = "Flyer Sprites - " + item.Name;
            var rom = RomDocument.Current;
            byte[] data = rom.Data;
            int header = rom.HeaderSize;
            int index = Enumerable.Range(0, Count).Cast<int?>().FirstOrDefault(i => Graphics(data, header, GraphicsPointer(data, header, i.Value)) == item.Address) ?? -1;
            if (index < 0) return;
            _block = header + item.Address + 2 > data.Length ? null : Lz77Rle.Decompress(data, header + item.Address, 1, true).FirstOrDefault();
            _map = Map(data, header, index);
            var pieces = _block == null ? null : Decode(data, header + _map, out _mapLength);
            if (pieces == null) return;
            _pose = new Pose { Name = "Flyer", Tiles = _block.Data, Pieces = pieces, Palette = palette, PaletteSource = paletteSource, IsGrid = true };
        }

        /// <summary>The picture of a flyer by its number in the game, or null. Several numbers can have the same picture with other colors.</summary>
        public static Pose Read(int index, Rgb[] palette)
        {
            var rom = RomDocument.Current;
            byte[] data = rom.Data;
            int header = rom.HeaderSize, address = index < 0 || index >= Count ? -1 : Graphics(data, header, GraphicsPointer(data, header, index));
            if (address < 0 || !rom.CanRead(header + address, 2)) return null;
            var block = Lz77Rle.Decompress(data, header + address, 1, true).FirstOrDefault();
            var pieces = block == null ? null : Decode(data, header + Map(data, header, index), out _);
            return pieces == null ? null : new Pose { Name = "Flyer", Tiles = block.Data, Pieces = pieces, Palette = palette, IsGrid = true };
        }

        public IReadOnlyList<Pose> Poses => new[] { _pose };
        public string Remark => "The game shows this as one large picture, which it turns and scales while flying.";
        public bool CanEditPieces => true;
        public ColorImage DrawScene(Pose pose) => null;

        private static int GraphicsTable => GameLayout.Get("Flyers.Graphics");
        private static int Maps => GameLayout.Get("Flyers.Maps");
        private const string Numbers = "PaletteEditor.Flyers", Sprites = "SpriteEditor.Flyers";

        /// <summary>Flyers of the original game. There can be more of them, see <see cref="Create"/>.</summary>
        private static int OriginalCount => GameLayout.Get("Flyers.Count");
        private static int Count => Math.Max(OriginalCount, DefinitionCatalog.Get(Numbers).Items.Count);

        #region New flyers

        /// <summary>The number of the first flyer with these graphics, or -1.</summary>
        public static int FindNumber(int graphics)
        {
            var rom = RomDocument.Current;
            return Enumerable.Range(0, Count).Cast<int?>().FirstOrDefault(i => Graphics(rom.Data, rom.HeaderSize, GraphicsPointer(rom.Data, rom.HeaderSize, i.Value)) == graphics) ?? -1;
        }

        /// <summary>The first flyer with the same graphics as this one.</summary>
        public static int FirstWithGraphicsOf(int number)
        {
            var rom = RomDocument.Current;
            return FindNumber(Graphics(rom.Data, rom.HeaderSize, GraphicsPointer(rom.Data, rom.HeaderSize, number)));
        }

        /// <summary>Makes a flyer like another one, with graphics, an assembly and colors of its own.</summary>
        /// <returns>The address of its graphics and the one of its colors.</returns>
        public static KeyValuePair<int, int> Create(RomWorkspace work, int number, int like)
        {
            const int palette = 32;
            var owner = GameTables.Find(Numbers);
            if (number >= owner.Maximum) throw new InvalidOperationException($"The game cannot use more than {owner.Maximum} flyers.");
            byte[] Bytes(int address, int length) => work.Data.Skip(work.Header + address).Take(length).ToArray();
            var map = Decode(work.Data, work.Header + Map(work.Data, work.Header, like), out int mapLength) == null
                ? throw new InvalidOperationException("The assembly of the selected flyer cannot be read. Select another one.") : Bytes(Map(work.Data, work.Header, like), mapLength);
            var used = FindMaps(work);
            // The addresses of the assemblies stay in their bank, where the old place of the addresses of the colors is behind them.
            int maps = GameLayout.Get("Flyers.Maps");
            PieceBanks.Reserve(work, PieceBanks.Flyers, new MemoryChunk(maps + OriginalCount * 2, (owner.Maximum - OriginalCount) * 2), used);
            // Everything can be somewhere else now.
            used = FindMaps(work);
            PieceBanks.Store(work, PieceBanks.Flyers, null, map, new[] { maps + number * 2 }, used);

            GameTables.WriteRow(work, Numbers, number, like);
            int Copy(GameTables.Table table, int place, string module, Func<int, int> measure)
            {
                int cell = GameTables.ContentsAt(work, table, place, number), from = GameAddress.ToOffset((int)HexConvert.ReadNumber(Bytes(cell, 3), Endian.Little)), length = measure(from);
                int target = work.Reserve(module, AddressEntry.Unknown, length);
                if (target < 0) throw new InvalidOperationException($"A new flyer needs {length:N0} bytes. " + ExpandedStorage.Advice(RomDocument.Current));
                work.Write(target, Bytes(from, length));
                work.Write(cell, HexConvert.WriteNumber(GameAddress.FromOffset(target), 3, Endian.Little));
                return target;
            }
            var places = GameTables.Move(work, owner);
            return new KeyValuePair<int, int>(
                Copy(owner.Tables[0], places[owner.Tables[0]], Sprites, from => CharacterSheets.Block(work.Data, work.Header, from)?.CompressedLength ?? throw new InvalidOperationException("The graphics of the selected flyer cannot be read. Select another one.")),
                Copy(owner.Tables[1], places[owner.Tables[1]], Numbers, from => palette));
        }

        /// <summary>Takes the last flyer away again. The addresses lead to the first one then.</summary>
        public static void Delete(RomWorkspace work, int number)
        {
            var owner = GameTables.Find(Numbers);
            foreach (var place in GameTables.Move(work, owner))
            {
                int cell = GameTables.ContentsAt(work, place.Key, place.Value, number), first = GameTables.ContentsAt(work, place.Key, place.Value, 0);
                int old = GameAddress.ToOffset((int)HexConvert.ReadNumber(work.Data.Skip(work.Header + cell).Take(3).ToArray(), Endian.Little));
                work.Write(cell, work.Data.Skip(work.Header + first).Take(3).ToArray());
                if (work.IsAdded(old)) work.Release(old, 0);
            }
            int maps = GameLayout.Get("Flyers.Maps");
            PieceBanks.Point(work, PieceBanks.Flyers, maps + number * 2, Map(work.Data, work.Header, 0));
        }

        #endregion


        /// <summary>The assemblies of all flyers.</summary>
        private static List<MemoryChunk> FindMaps(RomWorkspace work) => Enumerable.Range(0, Count).Select(i => Map(work.Data, work.Header, i)).Distinct()
            .Select(a => Decode(work.Data, work.Header + a, out int length) == null ? null : new MemoryChunk(a, length)).Where(c => c != null).ToList();

        /// <summary>The maps can be in a bank of the expanded storage.</summary>
        private static int Locate(byte[] data, int header, int address) => PieceBanks.Locate(PieceBanks.Flyers, data, header, address);
        private static int Map(byte[] data, int header, int index) => Locate(data, header, Maps) & ~0x7FFF | U16(data, header + Locate(data, header, Maps) + index * 2) & 0x7FFF;

        private static int U16(byte[] data, int offset) => offset >= 0 && offset + 1 < data.Length ? data[offset] | data[offset + 1] << 8 : 0;

        // The table has the places of the 24 bit pointers, in the same bank.
        private static int GraphicsPointer(byte[] data, int header, int index) => GraphicsTable & ~0x7FFF | U16(data, header + GraphicsTable + index * 2) & 0x7FFF;
        public static IEnumerable<int> GraphicsPointers(byte[] data, int header) => Enumerable.Range(0, Count).Select(i => GraphicsPointer(data, header, i)).Distinct();

        private static int Graphics(byte[] data, int header, int pointer) =>
            header + pointer + 3 > data.Length ? -1 : GameAddress.ToOffset(data[header + pointer + 2] << 16 | U16(data, header + pointer));

        internal static List<SpritePiece> Decode(byte[] data, int start, out int length)
        {
            var pieces = new List<SpritePiece>();
            int at = start, position = 0;
            length = 0;
            while (at + 4 < data.Length && pieces.Count <= MapWidth * MapWidth)
            {
                int word = U16(data, at);
                if (word < 0x8000)
                {
                    position = word / 2;
                    at += 2;
                    word = U16(data, at);
                }
                at += 2;
                int mode = word >> 8 & 3, count = word & 0xFF;
                if (mode == 3)
                {
                    length = at - start;
                    return pieces.Count == 0 ? null : pieces;
                }
                if (word < 0x8000 || count == 0 || at + count > data.Length) return null;
                for (int i = 0; i < count; i++, position++)
                    pieces.Add(new SpritePiece
                    {
                        X = position % MapWidth * 8 - Origin,
                        Y = position / MapWidth * 8 - Origin,
                        Tile = mode == 0 ? data[at + i] : mode == 1 ? data[at] : data[at] + i & 0xFF,
                        Attributes = 0
                    });
                at += mode == 0 ? count : 1;
            }
            return null;
        }

        internal static byte[] Encode(IReadOnlyList<SpritePiece> pieces)
        {
            var map = new SortedDictionary<int, int>();
            foreach (var piece in pieces)
            {
                int x = (piece.X + Origin) / 8, y = (piece.Y + Origin) / 8;
                if (piece.X < -Origin || piece.Y < -Origin || x >= MapWidth || y >= MapWidth) throw new InvalidOperationException("A piece is outside of the picture.");
                map[y * MapWidth + x] = piece.Tile;
            }
            var places = map.ToList();
            var bytes = new List<byte>();
            for (int first = 0; first < places.Count;)
            {
                int last = first;
                while (last + 1 < places.Count && places[last + 1].Key == places[last].Key + 1) last++;
                bytes.Add((byte)(places[first].Key * 2));
                bytes.Add((byte)(places[first].Key * 2 >> 8));
                bytes.AddRange(EncodeRun(places.Skip(first).Take(last - first + 1).Select(p => p.Value).ToList()));
                first = last + 1;
            }
            bytes.Add(0xFF);
            bytes.Add(0xFF);
            return bytes.ToArray();
        }

        /// <summary>Finds the shortest way to write tiles which are next to each other.</summary>
        private static byte[] EncodeRun(List<int> tiles)
        {
            var best = new byte[tiles.Count + 1][];
            best[tiles.Count] = new byte[0];
            for (int i = tiles.Count - 1; i >= 0; i--)
                for (int mode = 0; mode < 3; mode++)
                    for (int count = 1; count <= 255 && i + count <= tiles.Count; count++)
                    {
                        int step = mode == 1 ? 0 : 1;
                        if (mode > 0 && count > 1 && tiles[i + count - 1] != tiles[i] + (count - 1) * step) break;
                        var data = mode == 0 ? tiles.Skip(i).Take(count) : tiles.Skip(i).Take(1);
                        var run = new[] { (byte)count, (byte)(0x80 | mode) }.Concat(data.Select(t => (byte)t)).Concat(best[i + count]).ToArray();
                        if (best[i] == null || run.Length < best[i].Length) best[i] = run;
                    }
            return best[0];
        }

        private void WriteMap(RomWorkspace work, IReadOnlyList<SpritePiece> pieces)
        {
            var bytes = Encode(pieces);
            if (bytes.Length <= _mapLength)
            {
                work.Write(_map, bytes);
                return;
            }
            int old = 0x8000 | _map & 0x7FFF;
            var pointers = Enumerable.Range(0, Count).Select(i => Maps + i * 2).Where(at => U16(work.Data, work.Header + Locate(work.Data, work.Header, at)) == old).ToArray();
            PieceBanks.Store(work, PieceBanks.Flyers, new MemoryChunk(_map, _mapLength), bytes, pointers, FindMaps(work));
        }

        public void SavePieces(Pose pose, IReadOnlyList<SpritePiece> pieces) => PlacePlan.Run(() =>
        {
            if (pieces.Any(p => p.FlipX || p.FlipY)) throw new InvalidOperationException("The console cannot mirror single tiles of this kind of picture.");
            var list = pieces.Select(p => new SpritePiece { X = Snap(p.X), Y = Snap(p.Y), Tile = p.Tile, Attributes = 0 }).ToList();
            var work = new RomWorkspace();
            WriteMap(work, list);
            work.Commit(new ChangeSource(pose.Name, _owner));
        });

        private static int Snap(int position) => (int)Math.Round((position + Origin) / 8.0) * 8 - Origin;

        private static List<SpritePiece> Cut(IndexedImage picture, SpriteBounds cell, bool share, out byte[] tiles)
        {
            var known = new Dictionary<string, int>();
            var data = new List<byte>();
            var pieces = new List<SpritePiece>();
            for (int y = Snap(cell.Top); y < cell.Bottom; y += 8)
                for (int x = Snap(cell.Left); x < cell.Right; x += 8)
                {
                    var tile = new byte[Bytes];
                    for (int i = 0; i < 64; i++)
                    {
                        int left = x + i % 8 - cell.Left, top = y + i / 8 - cell.Top;
                        if (left >= 0 && top >= 0 && left < picture.Width && top < picture.Height)
                            SpriteAssembly.SetPixel(tile, 0, i % 8, i / 8, picture.Pixels[top * picture.Width + left]);
                    }
                    if (tile.All(b => b == 0)) continue;
                    string key = Convert.ToBase64String(tile);
                    if (!share || !known.TryGetValue(key, out int number))
                    {
                        known[key] = number = data.Count / Bytes;
                        data.AddRange(tile);
                    }
                    pieces.Add(new SpritePiece { X = x, Y = y, Tile = number, Attributes = 0 });
                }
            tiles = data.ToArray();
            return pieces;
        }

        public void Import(PoseSheet sheet, IReadOnlyList<IndexedImage> pictures) => PlacePlan.Run(() =>
        {
            var picture = pictures[0];
            var work = new RomWorkspace();
            var tiles = SpriteAssembly.Retile(_pose.Pieces, _block.Data, picture, sheet.Cell);
            if (tiles == null)
            {
                // Cut it again. A tile which is used more than once saves graphics, but it can make the assembly longer.
                var pieces = Cut(picture, sheet.Cell, true, out tiles);
                if (pieces.Count == 0) throw new InvalidOperationException("The picture is empty.");
                int needed = tiles.Length / Bytes;
                if (needed > MaximumTiles) throw new InvalidOperationException($"The picture needs {needed} different tiles, but the game only has room for {MaximumTiles}. Make it smaller, or repeat more.");
                if (pieces.Count <= MaximumTiles && Encode(pieces).Length > _mapLength) pieces = Cut(picture, sheet.Cell, false, out tiles);
                WriteMap(work, pieces);
            }

            if (!tiles.SequenceEqual(_block.Data))
            {
                var packed = Lz77Rle.Compress(tiles);
                int room = work.Room(_item.Address, _block.CompressedLength);
                if (packed.Length <= room)
                {
                    Array.Resize(ref packed, room);
                    work.Write(_item.Address, packed);
                }
                else
                {
                    var pointers = Enumerable.Range(0, Count).Select(i => GraphicsPointer(work.Data, work.Header, i)).Distinct()
                        .Where(p => Graphics(work.Data, work.Header, p) == _item.Address).ToArray();
                    work.MoveGraphics("SpriteEditor.Flyers", _item.Address, packed, pointers, _item.Name);
                }
            }
            work.Commit(new ChangeSource("Spritesheet", _owner));
        });
    }
}
