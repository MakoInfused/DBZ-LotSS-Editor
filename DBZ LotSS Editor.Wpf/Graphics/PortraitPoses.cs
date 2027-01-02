using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>The two portraits which are stored together at one address.</summary>
    internal sealed class PortraitPoses : IPoseSource
    {
        private const int SheetTiles = 32;
        private const string Module = "SpriteEditor.Portraits";
        private static readonly IChangeSource Source = new ChangeSource("Spritesheet", "Portraits");
        private readonly List<Pose> _poses = new List<Pose>();
        private readonly List<Entry> _entries = new List<Entry>();
        private readonly Func<int, bool> _confirmMoves;

        private sealed class Entry
        {
            public int Address;
            public CompressedBlock Block;
        }

        /// <param name="address">The entry to show.</param>
        /// <param name="confirmMoves">Asks whether this many entries may be moved.</param>
        public PortraitPoses(int address, Func<int, bool> confirmMoves)
        {
            _confirmMoves = confirmMoves;
            var rom = RomDocument.Current;
            foreach (var item in Definitions.Portraits.List)
            {
                if (item.Address != address || _entries.Count > 0) continue;
                var block = Read(rom, item.Address);
                if (block == null) continue;
                _entries.Add(new Entry { Address = item.Address, Block = block });
                var names = (item.Name ?? "").Split('|');
                for (int half = 0; half < 2; half++)
                    _poses.Add(new Pose
                    {
                        Name = (half < names.Length ? names[half] : $"{item.Name} {half + 1}").Trim(),
                        Tiles = block.Data,
                        Pieces = Pieces(half == 1),
                        Large = true,
                        Palette = GameText.ReadPalette(rom, HexConvert.ToInt(half == 0 ? item.Palette1 : item.Palette2)),
                        PaletteSource = FindPalette(item, half)
                    });
            }
            if (_poses.Count == 0) Remark = "There are no portraits at this address.";
        }

        private static CompressedBlock Read(RomDocument rom, int address)
        {
            const int size = SheetTiles * SpriteAssembly.BytesPerTile;
            var block = address >= 0 && rom.CanRead(rom.HeaderSize + address, 2) ? Lz77Rle.Decompress(rom.Data, rom.HeaderSize + address, size, true).FirstOrDefault() : null;
            return block?.Data.Length >= size ? block : null;
        }

        /// <summary>The tiles of both portraits at an address, or null when there are none.</summary>
        public static byte[] ReadTiles(int address) => Read(RomDocument.Current, address)?.Data;

        private static PosePalette FindPalette(PortraitItem item, int half)
        {
            int address = HexConvert.ToInt(half == 0 ? item.Palette1 : item.Palette2);
            if (address == 0) return null;
            return new PosePalette("PaletteEditor.Portraits", GameLayout.Get("Portraits.PaletteBank"), address, Definitions.Portraits.List.SelectMany(i => new[] { i.Palette1, i.Palette2 }
                .Select((p, n) => new { Palette = HexConvert.ToInt(p), Item = i, Half = n })).Where(p => p.Palette == address && !(p.Item == item && p.Half == half))
                .Select(p => (p.Item.Name ?? "").Split('|').ElementAtOrDefault(p.Half)?.Trim()));
        }

        public IReadOnlyList<Pose> Poses => _poses;
        public string Remark { get; }
        public bool CanEditPieces => false;
        public ColorImage DrawScene(Pose pose) => null;
        public void SavePieces(Pose pose, IReadOnlyList<SpritePiece> pieces) => throw new NotSupportedException();

        /// <summary>Four sprites of 16 x 16 pixels: the upper half is stored before the lower one.</summary>
        public static List<SpritePiece> Pieces(bool second) => Enumerable.Range(0, 4)
            .Select(i => new SpritePiece { X = i % 2 * 16, Y = i / 2 * 16, Tile = (second ? 8 : 0) + i * 2 }).ToList();

        public static IndexedImage Assemble(byte[] tiles, bool second) =>
            SpriteAssembly.Render(Pieces(second), tiles, new SpriteBounds(0, 0, 32, 32), true);

        public void Import(PoseSheet sheet, IReadOnlyList<IndexedImage> pictures) => PlacePlan.Run(() =>
        {
            var rom = RomDocument.Current;
            var writes = new List<KeyValuePair<Entry, byte[]>>();
            for (int i = 0; i < _entries.Count; i++)
            {
                var tiles = _entries[i].Block.Data;
                for (int half = 0; half < 2; half++)
                {
                    var picture = pictures[i * 2 + half];
                    if (picture == null) continue;
                    var pose = _poses[i * 2 + half];
                    tiles = SpriteAssembly.Retile(pose.Pieces, tiles, picture, sheet.Cell, true)
                        ?? throw new InvalidOperationException($"{pose.Name} is larger than 32 x 32 pixels. The game has no room for that.");
                }
                if (tiles != _entries[i].Block.Data) writes.Add(new KeyValuePair<Entry, byte[]>(_entries[i], Lz77Rle.Compress(tiles)));
            }

            var work = new RomWorkspace();
            int Room(Entry entry) => work.Room(entry.Address, entry.Block.CompressedLength);
            var large = writes.Where(w => w.Value.Length > Room(w.Key)).ToList();
            // Without expanded storage, the user sees where they go anyway.
            if (large.Count > 0 && ExpandedStorage.IsEnabled(rom) && !_confirmMoves(large.Count)) throw new OperationCanceledException();
            foreach (var write in writes.Except(large))
            {
                var bytes = write.Value;
                Array.Resize(ref bytes, Room(write.Key));
                work.Write(write.Key.Address, bytes);
            }
            foreach (var write in large)
            {
                int target = work.Reserve(Module, write.Key.Address, write.Value.Length);
                if (target < 0) throw new InvalidOperationException("The new portraits do not fit in their place. " + ExpandedStorage.Advice(rom));
                Move(work, write.Key.Address, write.Key.Block.CompressedLength, write.Value, target);
            }
            work.Commit(Source);
        });

        public static IEnumerable<int> GraphicsPointers => Enumerable.Range(0, GameText.PortraitCount).Select(i => GameLayout.Get("Portraits.Pointers") + i * 3).Concat(NewBattler.GraphicsPointers).Concat(NewItem.GraphicsPointers);

        /// <summary>Moves a pair of portraits and updates the pointers of every battler and item. The new space has to be reserved already.</summary>
        private static void Move(RomWorkspace work, int address, int length, byte[] packed, int target)
        {
            var pointers = GraphicsPointers
                .Where(p => GameAddress.ToOffset((int)HexConvert.ReadNumber(work.Data.Skip(work.Header + p).Take(3).ToArray(), Endian.Little)) == address).ToArray();
            if (pointers.Length == 0) throw new InvalidOperationException("Nothing in the game points to this image, so it cannot be moved.");
            work.MoveGraphics(packed, pointers, target);
            // Nothing else uses these, so their place in the original area is free as well.
            if (address < ExpandedStorage.NormalSize && !work.IsAdded(address)) work.Write(address, new byte[length]);
        }

        /// <summary>Moves a pair of portraits to a place which the editor finds. Without expanded storage, the user is asked.</summary>
        /// <param name="name">Whose portraits they are.</param>
        public static void Move(IChangeSource source, ImageConflict conflict, string name) => PlacePlan.Run(() =>
        {
            var work = new RomWorkspace();
            int address = conflict.Address - work.Header, target = work.Reserve(Module, address, conflict.Data.Length, -1, $"Portraits ({name})");
            if (target < 0) throw new InvalidOperationException($"The new image needs {conflict.Data.Length:N0} bytes, but the original has only {conflict.OriginalLength:N0}. " + ExpandedStorage.Advice(RomDocument.Current));
            Move(work, address, conflict.OriginalLength, conflict.Data, target);
            work.Commit(source);
        });

        public static void Move(IChangeSource source, ImageConflict conflict, MemoryChunk target)
        {
            var work = new RomWorkspace();
            work.KeepPlace(Module, conflict.Address - work.Header, target.Address, conflict.Data.Length);
            Move(work, conflict.Address - work.Header, conflict.OriginalLength, conflict.Data, target.Address);
            work.Commit(source);
        }
    }

    /// <summary>
    /// The 16 layouts at $02:A144 which the game uses to place portraits. Each has a byte for the size of the pieces,
    /// then y, tile, attributes and x of every piece, and $80 at the end.
    /// </summary>
    internal sealed class PortraitLayouts : IPoseSource
    {
        private static int Start => GameLayout.Get("Portraits.LayoutsStart");
        private static int End => GameLayout.Get("Portraits.LayoutsEnd");
        private const int TilesPerEntry = 32;
        private readonly List<Layout> _layouts = new List<Layout>();

        private sealed class Layout : Pose
        {
            public int Address;
        }

        /// <param name="tiles">The tiles of the selected entry.</param>
        public PortraitLayouts(byte[] tiles, Rgb[] palette)
        {
            // Other layouts use the tiles of the second to the last portrait on the screen, so the same ones are repeated.
            var all = Enumerable.Range(0, 0x200 / TilesPerEntry).SelectMany(i => tiles).ToArray();
            var rom = RomDocument.Current;
            for (int at = Start; at < End;)
            {
                int size = rom.Data[rom.HeaderSize + at];
                int address = at++;
                var pieces = new List<SpritePiece>();
                while (at < End && rom.Data[rom.HeaderSize + at] != 0x80 && at + 4 <= End)
                {
                    var bytes = rom.Read(rom.HeaderSize + at, 4);
                    pieces.Add(new SpritePiece { Y = (sbyte)bytes[0], Tile = bytes[1] | (bytes[2] & 1) << 8, Attributes = bytes[2] & 0xFE, X = (sbyte)bytes[3] });
                    at += 4;
                }
                if (size > 1 || at >= End || rom.Data[rom.HeaderSize + at] != 0x80 || pieces.Count == 0) break;
                at++;
                _layouts.Add(new Layout { Name = $"Layout {_layouts.Count + 1}", Address = address, Large = size == 1, Pieces = pieces, Tiles = all, Palette = palette });
            }
            Remark = _layouts.Count == 0 ? "The portrait layouts were not found in this ROM."
                : "These layouts are shared by all portraits. Which one is used depends on the scene.";
        }

        public IReadOnlyList<Pose> Poses => _layouts;
        public string Remark { get; }
        public bool CanEditPieces => _layouts.Count > 0;
        public ColorImage DrawScene(Pose pose) => null;

        public void SavePieces(Pose pose, IReadOnlyList<SpritePiece> pieces)
        {
            if (pieces.Count != pose.Pieces.Count) throw new InvalidOperationException("The number of pieces of a portrait cannot be changed.");
            if (pieces.Any(p => p.Y == -128)) throw new InvalidOperationException("A piece cannot be at -128, because that marks the end of the layout.");
            var rom = RomDocument.Current;
            rom.Write(new ChangeSource(pose.Name, "Portraits"), rom.HeaderSize + ((Layout)pose).Address + 1,
                pieces.SelectMany(p => new[] { (byte)p.Y, (byte)p.Tile, (byte)(p.Attributes & 0xFE | p.Tile >> 8), (byte)p.X }).ToArray());
        }

        public void Import(PoseSheet sheet, IReadOnlyList<IndexedImage> pictures) => throw new NotSupportedException();
    }
}
