using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// The great apes are too large for sprites. The game draws the torso and the punching arm as backgrounds with 2bpp tiles,
    /// and one of five heads as sprites behind the torso. Every part is a pose here. All positions are relative to the head.
    /// See Documents/sprite-decoding-078.md for where this comes from.
    /// </summary>
    internal sealed class GreatApePoses : IPoseSource
    {
        // $85:FEAF puts the head here on the screen.
        private const int OriginX = 0x74, OriginY = 0x40;
        private const int ScreenWidth = 256, ScreenHeight = 224;

        // Heads: two blocks of tiles, and a list of pointers to pieces at $17:BA09 which starts with profile $28.
        private const int HeadCount = 5, LastProfile = 0x7F;
        private static int FirstProfile => GameLayout.Get("GreatApes.FirstHeadPieces");
        private static int ProfileTable => GameLayout.Get("GreatApes.HeadPieces");
        private static int HeadPalette => GameLayout.Get("GreatApes.HeadPalette");

        // Backgrounds: action $91 is the armored torso, followed by its arm, the other torso and its arm.
        private static int FirstAction => GameLayout.Get("GreatApes.FirstAction");
        private static int ActionTable => GameLayout.Get("GreatApes.Actions");
        private static int GraphicsTable => GameLayout.Get("GreatApes.BodyGraphics");
        private static int MapTable => GameLayout.Get("GreatApes.BodyMaps");
        private static int BodyPalette => GameLayout.Get("GreatApes.BodyPalette");
        private const int EndOfRun = 0xFFFE, EndOfMap = 0xFFFF;

        private readonly bool _armored;
        private readonly List<Part> _parts = new List<Part>();
        private readonly string _owner;

        private sealed class Part : Pose
        {
            /// <summary>Where the pointer to the pieces is, where the pieces are, and how many bytes they have.</summary>
            public int Pointer, Address, Length;

            /// <summary>Where the compressed tiles are.</summary>
            public CompressedBlock Block;

            /// <summary>Where the pointers to the tiles of a background are.</summary>
            public int[] GraphicsPointers;
        }

        public GreatApePoses(bool armored, string name)
        {
            _armored = armored;
            _owner = "Battler Sprites - " + name;
            var rom = RomDocument.Current;
            _parts = ReadParts(rom.Data, rom.HeaderSize, armored);
            Remark = _parts.Count == 0 ? "The parts of the great apes were not found in this ROM."
                : "Both great apes share the heads. The game always uses these fixed colors for the great apes, whatever battle palette is set. The preview palette only affects the Tiles tab.";
        }

        public IReadOnlyList<Pose> Poses => _parts;
        public string Remark { get; }
        public bool CanEditPieces => _parts.Count > 0;

        /// <summary>The places of the great apes in the list of battler sprites. Their own pose lists only point to other battlers and are not used here.</summary>
        public const int GreatApe = 31, ArmoredGreatApe = 32;
        public static bool IsGreatApe(int index) => index == GreatApe || index == ArmoredGreatApe;

        /// <summary>The tiles of the heads. The torso and the arm have another format, so they are not on the same sheet.</summary>
        public static IReadOnlyList<int> HeadGraphics => new[] { GameLayout.Get("GreatApes.HeadGraphics1"), GameLayout.Get("GreatApes.HeadGraphics2") };

        /// <summary>The whole ape. The torso covers the lower part of the head.</summary>
        public ColorImage DrawScene(Pose pose)
        {
            var screen = new ColorImage(ScreenWidth, ScreenHeight, new Rgb(32, 32, 40));
            var area = new SpriteBounds(-OriginX, -OriginY, ScreenWidth - OriginX, ScreenHeight - OriginY);
            void Draw(Pose part) => screen.Draw(part.Render(area), part.Palette, 0, 0);
            // The arm is shown by itself, because where the game puts it during a punch is not known.
            if (pose != _parts[HeadCount + 1])
            {
                Draw(pose.IsBackground ? _parts[0] : pose);
                Draw(_parts[HeadCount]);
            }
            else Draw(pose);
            return screen;
        }

        /// <summary>The ape without a background, or null when its parts were not found.</summary>
        public ColorImage Draw()
        {
            if (_parts.Count == 0) return null;
            Part head = _parts[0], torso = _parts[HeadCount];
            var bounds = head.Bounds.Union(torso.Bounds);
            var image = new ColorImage(bounds.Width, bounds.Height);
            foreach (var part in new[] { head, torso }) image.Draw(part.Render(bounds), part.Palette, 0, 0);
            return image;
        }

        #region Reading

        private static int U16(byte[] data, int offset) => offset >= 0 && offset + 1 < data.Length ? data[offset] | data[offset + 1] << 8 : 0;

        /// <summary>The pieces can be in a bank of the expanded storage. The pointers always have their original place here.</summary>
        private static int Locate(byte[] data, int header, int address) => PieceBanks.Locate(PieceBanks.GreatApes, data, header, address);

        /// <summary>Returns an empty list when a part is missing.</summary>
        private static List<Part> ReadParts(byte[] data, int header, bool armored)
        {
            var parts = new List<Part>();
            for (int i = 0; i < HeadCount; i++) parts.Add(ReadHead(data, header, i));
            for (int i = 0; i < 2; i++) parts.Add(ReadBackground(data, header, (armored ? 0 : 2) + i));
            return parts.Contains(null) ? new List<Part>() : parts;
        }

        private static CompressedBlock ReadBlock(byte[] data, int header, int address) =>
            address < 0 || header + address + 2 > data.Length ? null : Lz77Rle.Decompress(data, header + address, 1, true).FirstOrDefault()?.MovedTo(address);

        private static Rgb[] ReadPalette(byte[] data, int header, int address, int colors) =>
            Enumerable.Range(0, colors).Select(i => Rgb.FromSnes((ushort)U16(data, header + address + i * 2))).ToArray();

        /// <summary>The pointers to the graphics of the backgrounds, which can be moved.</summary>
        public static IEnumerable<int> BackgroundPointers(byte[] data, int header) =>
            new[] { false, true }.SelectMany(a => ReadParts(data, header, a)).Where(p => p.IsBackground).SelectMany(p => p.GraphicsPointers).Distinct();

        /// <summary>Entries of the table at $05:E0B1 which point to these graphics. The numbers in the action table are bytes.</summary>
        private static int[] FindPointers(byte[] data, int header, int address)
        {
            int pointer = GameAddress.FromOffset(address);
            return Enumerable.Range(0, 0x100).Select(i => GraphicsTable + i * 3)
                .Where(at => header + at + 3 <= data.Length && (U16(data, header + at) | data[header + at + 2] << 16) == pointer).ToArray();
        }

        private static Part ReadHead(byte[] data, int header, int index)
        {
            var block = ReadBlock(data, header, GameLayout.Get(index < 3 ? "GreatApes.HeadGraphics1" : "GreatApes.HeadGraphics2"));
            int pointer = ProfileTable + (FirstProfile + index) * 2, address = U16(data, header + Locate(data, header, pointer));
            if (block == null || address < 0x8000) return null;
            address = Locate(data, header, ProfileTable) & ~0x7FFF | address & 0x7FFF;
            int at = header + address + 1;
            var pieces = new List<SpritePiece>();
            while (pieces.Count < 128 && at + 4 < data.Length && data[at] != 0x80)
            {
                pieces.Add(new SpritePiece { Y = (sbyte)data[at], Tile = data[at + 1] | (data[at + 2] & 1) << 8, Attributes = data[at + 2] & 0xFE, X = (sbyte)data[at + 3] });
                at += 4;
            }
            if (pieces.Count == 0 || data[at] != 0x80) return null;
            return new Part
            {
                Name = $"Head {index + 1}",
                Pointer = pointer,
                Address = address,
                Length = at + 1 - header - address,
                Large = (data[header + address] & 1) != 0,
                Pieces = pieces,
                Block = block,
                Tiles = block.Data,
                Palette = ReadPalette(data, header, HeadPalette, 16),
                PaletteSource = new PosePalette("PaletteEditor.GreatApes", 0, HeadPalette, new[] { "both great apes" })
            };
        }

        private static Part ReadBackground(byte[] data, int header, int variant)
        {
            int graphicsPointer = GraphicsTable + data[header + ActionTable + FirstAction + variant] * 3;
            int graphics = U16(data, header + graphicsPointer), pointer = MapTable + variant * 2, address = U16(data, header + Locate(data, header, pointer));
            if (graphics < 0x8000 || address < 0x8000) return null;
            var block = ReadBlock(data, header, GameAddress.ToOffset(data[header + graphicsPointer + 2] << 16 | graphics));
            if (block == null) return null;

            address = Locate(data, header, MapTable) & ~0x7FFF | address & 0x7FFF;
            int at = header + address, position = U16(data, at);
            var pieces = new List<SpritePiece>();
            for (at += 2; ; at += 2)
            {
                int entry = U16(data, at);
                if (at + 2 > data.Length || pieces.Count > 2048) return null;
                if (entry == EndOfMap) break;
                if (entry == EndOfRun)
                {
                    at += 2;
                    position = U16(data, at);
                    continue;
                }
                if (position % 2 != 0 || position / 64 * 8 >= ScreenHeight) return null;
                pieces.Add(new SpritePiece
                {
                    X = position / 2 % 32 * 8 - OriginX,
                    Y = position / 64 * 8 - OriginY,
                    Tile = entry & 0x3FF,
                    Attributes = entry >> 8 & 0xFC
                });
                position += 2;
            }
            if (pieces.Count == 0) return null;
            return new Part
            {
                Name = variant % 2 == 0 ? "Torso" : "Punching arm",
                Pointer = pointer,
                Address = address,
                Length = at + 2 - header - address,
                Encoding = TileEncoding.Planar2Bpp,
                Pieces = pieces,
                Block = block,
                Tiles = block.Data,
                GraphicsPointers = FindPointers(data, header, block.Offset),
                Palette = ReadPalette(data, header, BodyPalette + variant / 2 * 64, 32)
            };
        }

        #endregion

        #region Writing

        private static byte[] Encode(Part part, IReadOnlyList<SpritePiece> pieces, bool large)
        {
            var bytes = new List<byte>();
            if (!part.IsBackground)
            {
                bytes.Add((byte)(large ? 1 : 0));
                foreach (var piece in pieces)
                {
                    if (piece.X < -128 || piece.X > 127 || piece.Y < -127 || piece.Y > 127) throw new InvalidOperationException($"A piece of {part.Name} is too far away from the origin.");
                    bytes.AddRange(new[] { (byte)piece.Y, (byte)piece.Tile, (byte)(piece.Attributes & 0xFE | piece.Tile >> 8 & 1), (byte)piece.X });
                }
                bytes.Add(0x80);
                return bytes.ToArray();
            }

            void Add(int word)
            {
                bytes.Add((byte)word);
                bytes.Add((byte)(word >> 8));
            }
            int next = -1;
            foreach (var piece in pieces)
            {
                int x = piece.X + OriginX, y = piece.Y + OriginY;
                if (x < 0 || y < 0 || x >= ScreenWidth || y >= ScreenHeight) throw new InvalidOperationException($"A part of {part.Name} is outside of the screen.");
                int position = y / 8 * 64 + x / 8 * 2, entry = (piece.Attributes & 0xFC) << 8 | piece.Tile & 0x3FF;
                if (entry >= EndOfRun) throw new InvalidOperationException("The last two tiles cannot be used with both flips and the last palette.");
                if (position != next)
                {
                    if (next >= 0) Add(EndOfRun);
                    Add(position);
                }
                Add(entry);
                next = position + 2;
            }
            Add(EndOfMap);
            return bytes.ToArray();
        }

        private static void WritePieces(RomWorkspace work, Part part, IReadOnlyList<SpritePiece> pieces, bool large)
        {
            var bytes = Encode(part, pieces, large);
            if (bytes.Length <= part.Length)
            {
                work.Write(Locate(work.Data, work.Header, part.Address), bytes);
                return;
            }
            // Whatever has the same pieces keeps having them.
            int table = part.IsBackground ? MapTable : ProfileTable + FirstProfile * 2, count = part.IsBackground ? 4 : LastProfile - FirstProfile + 1;
            var pointers = Enumerable.Range(0, count).Select(i => table + i * 2)
                .Where(at => U16(work.Data, work.Header + Locate(work.Data, work.Header, at)) == U16(work.Data, work.Header + Locate(work.Data, work.Header, part.Pointer))).ToArray();
            var used = new[] { false, true }.SelectMany(a => ReadParts(work.Data, work.Header, a)).Cast<Part>().Select(p => new MemoryChunk(p.Address, p.Length)).ToList();
            PieceBanks.Store(work, PieceBanks.GreatApes, new MemoryChunk(part.Address, part.Length), bytes, pointers, used);
        }

        public void SavePieces(Pose pose, IReadOnlyList<SpritePiece> pieces) => PlacePlan.Run(() =>
        {
            var part = (Part)pose;
            var list = pieces.Select(p => p.Clone()).ToList();
            if (part.IsBackground)
                foreach (var piece in list)
                {
                    // Backgrounds only have places every 8 pixels.
                    piece.X = (int)Math.Round((piece.X + OriginX) / 8.0) * 8 - OriginX;
                    piece.Y = (int)Math.Round((piece.Y + OriginY) / 8.0) * 8 - OriginY;
                }
            var work = new RomWorkspace();
            WritePieces(work, part, list, part.Large);
            work.Commit(new ChangeSource(pose.Name, _owner));
        });

        public void Import(PoseSheet sheet, IReadOnlyList<IndexedImage> pictures) => PlacePlan.Run(() =>
        {
            var wanted = pictures.Select((p, i) => p == null ? null : _parts[i].IsBackground ? UseOnePalettePerTile(_parts[i], p, sheet.Cell) : p).ToList();
            var work = new RomWorkspace();
            for (int first = 0; first < _parts.Count; first++)
            {
                // Heads with the same graphics have to agree on them.
                var group = Enumerable.Range(0, _parts.Count).Where(i => _parts[i].Block.Offset == _parts[first].Block.Offset).ToList();
                if (group[0] == first && group.Any(i => wanted[i] != null)) ImportGroup(work, sheet.Cell, group, wanted);
            }

            // Read everything back, the other ape included, before anything is changed for real.
            Check(ReadParts(work.Data, work.Header, _armored), _parts, wanted, sheet.Cell);
            var rom = RomDocument.Current;
            Check(ReadParts(work.Data, work.Header, !_armored), ReadParts(rom.Data, rom.HeaderSize, !_armored), wanted.Take(HeadCount).Concat(new IndexedImage[2]).ToList(), sheet.Cell);
            work.Commit(new ChangeSource("Spritesheet", _owner));
        });

        private static void Check(List<Part> after, List<Part> before, IReadOnlyList<IndexedImage> wanted, SpriteBounds cell)
        {
            for (int i = 0; i < before.Count; i++)
            {
                var area = wanted[i] == null ? before[i].Bounds : cell;
                if (i >= after.Count || !after[i].Render(area).Pixels.SequenceEqual((wanted[i] ?? before[i].Render(area)).Pixels))
                    throw new InvalidOperationException($"Nothing was imported, because {before[i].Name} would not look right afterwards.");
            }
        }

        private void ImportGroup(RomWorkspace work, SpriteBounds cell, List<int> group, IReadOnlyList<IndexedImage> wanted)
        {
            var parts = group.Select(i => _parts[i]).ToList();
            var targets = group.Select(i => wanted[i] ?? _parts[i].Render(cell)).ToList();

            // Other tiles in the same places are the smallest change.
            var tiles = parts[0].Tiles;
            for (int i = 0; i < parts.Count && tiles != null; i++)
                if (wanted[group[i]] != null) tiles = SpriteAssembly.Retile(parts[i].Pieces, tiles, targets[i], cell, parts[i].Large, parts[i].Encoding);
            if (tiles == null || Enumerable.Range(0, parts.Count).Any(i =>
                !SpriteAssembly.Render(parts[i].Pieces, tiles, cell, parts[i].Large, parts[i].Encoding).Pixels.SequenceEqual(targets[i].Pixels)))
            {
                var set = new TileSet(parts[0].Encoding);
                for (int i = 0; i < parts.Count; i++)
                {
                    int attributes = parts[i].Pieces[0].Attributes;
                    var pieces = parts[i].IsBackground
                        ? SpriteAssembly.BuildBackground(targets[i], cell, Grid(-OriginX - cell.Left), Grid(-OriginY - cell.Top), attributes, set)
                        : SpriteAssembly.Build(targets[i], cell, attributes, set);
                    if (pieces.Count == 0) throw new InvalidOperationException($"{parts[i].Name} is empty.");
                    if (!parts[i].IsBackground && pieces.Count > 128) throw new InvalidOperationException($"{parts[i].Name} needs {pieces.Count} pieces, but the console can only show 128.");
                    WritePieces(work, parts[i], pieces, false);
                }
                // Both apes are loaded to the same place, so there is room for the larger one.
                var rom = RomDocument.Current;
                int room = Math.Max(parts[0].TileCount, ReadParts(rom.Data, rom.HeaderSize, !_armored).Skip(group[0]).Take(1).Sum(p => p.TileCount));
                if (set.Count > room)
                    throw new InvalidOperationException($"{string.Join(", ", parts.Select(p => p.Name))} would need {set.Count} different tiles, but the game only has room for {room}. Change less, or repeat more.");
                tiles = set.Data;
                Array.Resize(ref tiles, Math.Max(tiles.Length, parts[0].Tiles.Length));
            }
            if (tiles.SequenceEqual(parts[0].Tiles)) return;

            var block = parts[0].Block;
            var packed = Lz77Rle.Compress(tiles);
            int length = work.Room(block.Offset, block.CompressedLength);
            if (packed.Length <= length)
            {
                Array.Resize(ref packed, length);
                work.Write(block.Offset, packed);
                return;
            }
            if (!parts[0].IsBackground)
                throw new InvalidOperationException($"The heads need {packed.Length:N0} bytes, but there are only {block.CompressedLength:N0}. They cannot be moved, because it is not known what else in the game points to them.");
            work.MoveGraphics("GreatApes", block.Offset, packed, parts[0].GraphicsPointers, parts[0].Name);
        }

        private static int Grid(int position) => (position % 8 + 8) % 8;

        /// <summary>
        /// The same color can be in several palettes. Finds a palette for every square which has all of its colors,
        /// and prefers the one which is used now.
        /// </summary>
        private static IndexedImage UseOnePalettePerTile(Part part, IndexedImage picture, SpriteBounds cell)
        {
            var result = new IndexedImage(picture.Width, picture.Height);
            var current = part.Pieces.GroupBy(p => Tuple.Create(p.X, p.Y)).ToDictionary(g => g.Key, g => g.Last().Attributes >> 2 & 7);
            for (int top = Grid(-OriginY - cell.Top) - 8; top < picture.Height; top += 8)
                for (int left = Grid(-OriginX - cell.Left) - 8; left < picture.Width; left += 8)
                {
                    var pixels = Enumerable.Range(0, 64).Select(i => new { X = left + i % 8, Y = top + i / 8 })
                        .Where(p => p.X >= 0 && p.Y >= 0 && p.X < picture.Width && p.Y < picture.Height)
                        .Select(p => p.Y * picture.Width + p.X).Where(at => picture.Pixels[at] != 0).ToList();
                    if (pixels.Count == 0) continue;
                    int Find(int palette, int at) => Enumerable.Range(palette * 4 + 1, 3).FirstOrDefault(c => part.Palette[c].ToSnes() == part.Palette[picture.Pixels[at]].ToSnes());
                    var order = Enumerable.Range(0, 8);
                    if (current.TryGetValue(Tuple.Create(left + cell.Left, top + cell.Top), out int used)) order = new[] { used }.Concat(order);
                    int found = order.Select(p => (int?)p).FirstOrDefault(p => pixels.All(at => Find(p.Value, at) != 0))
                        ?? throw new InvalidOperationException($"{part.Name}: the square of 8 x 8 pixels at {left + cell.Left + OriginX}, {top + cell.Top + OriginY} mixes colors which are not together in one of its palettes. Backgrounds can only have three colors per square.");
                    foreach (int at in pixels) result.Pixels[at] = (byte)(picture.Pixels[at] / 4 == found && picture.Pixels[at] % 4 != 0 ? picture.Pixels[at] : Find(found, at));
                }
            return result;
        }

        #endregion
    }
}
