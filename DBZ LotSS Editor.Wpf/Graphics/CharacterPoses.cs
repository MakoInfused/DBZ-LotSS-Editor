using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// The frames of the characters and objects on the maps. A frame has a byte for the size of its pieces,
    /// then y, tile, attributes and x of every piece, and $80 at the end. The first piece is in front.
    /// Several sheets are loaded together as a set, which also decides about the colors.
    /// </summary>
    internal sealed class CharacterPoses : IPoseSource, INamedPoses
    {
        private const int MemoryTiles = 0x200;
        private const int Bytes = SpriteAssembly.BytesPerTile;

        private static int At(string name) => GameLayout.Get("MapCharacters." + name);

        private readonly DefinitionFile<SpriteItem> _file;
        private readonly SpriteItem _item;
        private readonly string _owner;
        private readonly List<Frame> _frames = new List<Frame>();
        private readonly CompressedBlock _block;
        private readonly int _base;

        private sealed class Frame : Pose
        {
            /// <summary>Where the frame is and how many bytes it has.</summary>
            public int Address, Length;

            /// <summary>The ninth bit of the tile numbers, as it is in the ROM. The game sets it for all but the playable characters.</summary>
            public int StoredPage;

            /// <summary>Where the name is in the list.</summary>
            public FrameList List;
            public int Index;
            public string DefaultName;
        }

        /// <param name="findPalettes">False when nobody asks what else is shown with the same colors.</param>
        public CharacterPoses(DefinitionFile<SpriteItem> file, SpriteItem item, bool findPalettes = true)
        {
            _file = file;
            _item = item;
            _owner = "Character Sprites - " + item.Name;
            var rom = RomDocument.Current;
            byte[] data = rom.Data;
            int header = rom.HeaderSize;

            int sheet = Enumerable.Range(0, CharacterSheets.Count).Cast<int?>().FirstOrDefault(i => CharacterSheets.Address(data, header, i.Value) == item.Address) ?? -1;
            _block = CharacterSheets.Block(data, header, item.Address);
            if (sheet < 0 || _block == null)
            {
                Remark = "The game does not load these graphics for its maps, so it is not known how it puts them together.";
                return;
            }
            _base = CharacterSheets.TileBase(data, header, sheet);
            int set = Enumerable.Range(0, At("SetCount")).Cast<int?>().FirstOrDefault(i => CharacterSheets.Set(data, header, i.Value).Contains(sheet)) ?? 0;
            // The first sets are for the playable characters. They are always there together with another one.
            int player = _base < 0x100 ? set : 0;

            var palettes = new Dictionary<int, PosePalette>();
            foreach (var list in item.Frames ?? new List<FrameList>())
            {
                var added = new List<Frame>();
                for (int i = 0; i < list.Count; i++)
                {
                    var frame = ReadFrame(data, header, HexConvert.ToInt(list.Offset) + i * 2);
                    // Animations use some frames more than once.
                    if (frame == null || _frames.Any(f => f.Address == frame.Address)) continue;
                    frame.List = list;
                    frame.Index = i;
                    int row = frame.Pieces[0].Attributes >> 1 & 7;
                    frame.Palette = ReadPalette(data, header, CharacterPalettes.Address(data, header, row < 4 ? set : player, row));
                    if (findPalettes)
                    {
                        if (!palettes.TryGetValue(row, out var source)) palettes.Add(row, source = CharacterPalettes.Find(item, row));
                        frame.PaletteSource = source;
                    }
                    _frames.Add(frame);
                    added.Add(frame);
                }
                for (int i = 0; i < added.Count; i++)
                {
                    added[i].DefaultName = added.Count > 1 ? $"{list.Name} {i + 1}" : list.Name;
                    added[i].Name = list.Names != null && list.Names.TryGetValue(added[i].Index, out string name) ? name : added[i].DefaultName;
                }
            }

            var memory = new byte[MemoryTiles * Bytes];
            foreach (int other in CharacterSheets.Set(data, header, FindCompleteSet(data, header, sheet, set)).Where(s => s != sheet).Concat(new[] { sheet }))
            {
                var block = CharacterSheets.Block(data, header, CharacterSheets.Address(data, header, other));
                int to = CharacterSheets.TileBase(data, header, other) * Bytes;
                if (block != null && to < memory.Length) Buffer.BlockCopy(block.Data, 0, memory, to, Math.Min(block.Data.Length, memory.Length - to));
            }

            // A few frames use tiles of the sheet behind this one, which are shown but cannot be changed here.
            int size = frameLast() + 1;
            var tiles = new byte[Math.Max(size * Bytes, _block.Data.Length)];
            Buffer.BlockCopy(memory, _base * Bytes, tiles, 0, Math.Min(tiles.Length, memory.Length - _base * Bytes));
            Buffer.BlockCopy(_block.Data, 0, tiles, 0, _block.Data.Length);
            foreach (var frame in _frames) frame.Tiles = tiles;
            Remark = _frames.Count == 0 ? "No frames are listed for this entry. They are set with \"Frames\" in SpriteEditor_Characters.json."
                : "The frames and their colors are those of the game, so the preview palette is only for the Tiles tab.";

            int frameLast() => _frames.SelectMany(f => f.Pieces.Select(p => p.Tile + (f.Large ? 17 : 0))).DefaultIfEmpty(0).Max();
        }

        public IReadOnlyList<Pose> Poses => _frames;
        public string Remark { get; }
        public bool CanEditPieces => _frames.Count > 0;
        public ColorImage DrawScene(Pose pose) => null;

        public string EditableName(Pose pose) => pose.Name;

        public string RenameHint(Pose pose)
        {
            string standard = ((Frame)pose).DefaultName;
            return pose.Name == standard ? $"New name for: {pose.Name}" : $"New name for: {pose.Name}. Leave it empty to go back to: {standard}";
        }

        public void Rename(Pose pose, string name)
        {
            var frame = (Frame)pose;
            name = name.Trim();
            var names = new SortedDictionary<int, string>(frame.List.Names ?? new SortedDictionary<int, string>());
            if (name.Length == 0 || name == frame.DefaultName) names.Remove(frame.Index);
            else names[frame.Index] = name;
            var before = frame.List.Names;
            frame.List.Names = names.Count > 0 ? names : null;
            try { _file.Commit(); }
            catch
            {
                frame.List.Names = before;
                throw;
            }
        }

        #region Reading

        /// <summary>
        /// Some frames use tiles of the sheet behind this one, which is not the same in every set. It is the one where nothing else uses these tiles.
        /// </summary>
        private int FindCompleteSet(byte[] data, int header, int sheet, int standard)
        {
            var missing = _frames.SelectMany(f => f.Pieces.Select(p => p.Tile + _base)).Where(t => t >= _base + _block.Data.Length / Bytes).Distinct().ToList();
            if (missing.Count == 0) return standard;
            bool IsUnused(int other)
            {
                int first = CharacterSheets.TileBase(data, header, other), address = CharacterSheets.Address(data, header, other);
                int count = (CharacterSheets.Block(data, header, address)?.Data.Length ?? 0) / Bytes;
                var here = missing.Where(t => t >= first && t < first + count).ToList();
                if (other == sheet || here.Count == 0) return false;
                var frames = _file.List.Where(i => i.Address == address).SelectMany(i => i.Frames ?? new List<FrameList>())
                    .SelectMany(l => Enumerable.Range(0, l.Count).Select(n => HexConvert.ToInt(l.Offset) + n * 2));
                return !frames.Select(p => ReadPieces(data, header, FrameAddress(data, header, p), out _, out _)).Where(p => p != null)
                    .Any(pieces => pieces.Any(p => here.Contains(p.Tile | first & 0x100)));
            }
            return Enumerable.Range(0, At("SetCount")).Where(s => CharacterSheets.Set(data, header, s).Contains(sheet))
                .Cast<int?>().FirstOrDefault(s => CharacterSheets.Set(data, header, s.Value).Any(IsUnused)) ?? standard;
        }

        private static int U16(byte[] data, int offset) => CharacterSheets.U16(data, offset);
        private static int Bank(int address) => CharacterSheets.Bank(address);

        private static Rgb[] ReadPalette(byte[] data, int header, int address) =>
            Enumerable.Range(0, 16).Select(i => Rgb.FromSnes((ushort)U16(data, header + address + i * 2))).ToArray();

        private Frame ReadFrame(byte[] data, int header, int pointer)
        {
            int address = FrameAddress(data, header, pointer);
            var pieces = ReadPieces(data, header, address, out int length, out int page);
            if (pieces == null) return null;
            foreach (var piece in pieces) piece.Tile = (piece.Tile | page << 8 | _base & 0x100) - _base;
            // Everything before the sheet belongs to another one.
            return pieces.Any(p => p.Tile < 0) ? null
                : new Frame { Address = address, Length = length, Large = data[header + address] == 1, Pieces = pieces, StoredPage = page };
        }

        /// <summary>Reads the pieces with the tile numbers of the ROM, which have 8 bits.</summary>
        internal static List<SpritePiece> ReadPieces(byte[] data, int header, int address, out int length, out int page)
        {
            int at = header + address + 1;
            length = 0;
            page = -1;
            if (at >= data.Length || data[at - 1] > 1) return null;
            var pieces = new List<SpritePiece>();
            while (pieces.Count < 128 && at + 4 < data.Length && data[at] != 0x80)
            {
                if (page < 0) page = data[at + 2] & 1;
                // The first piece is in front, and is drawn last here.
                pieces.Insert(0, new SpritePiece { Y = (sbyte)data[at], Tile = data[at + 1], Attributes = data[at + 2] & 0xFE, X = (sbyte)data[at + 3] });
                at += 4;
            }
            length = at + 1 - header - address;
            return pieces.Count == 0 || data[at] != 0x80 ? null : pieces;
        }

        #endregion

        #region Writing

        private static byte[] ToBytes(IEnumerable<SpritePiece> pieces, int tileOffset, int page, bool large = false)
        {
            var bytes = new List<byte> { (byte)(large ? 1 : 0) };
            foreach (var piece in pieces.Reverse())
            {
                // $80 is the end of the list.
                if (piece.X < -128 || piece.X > 127 || piece.Y < -127 || piece.Y > 127) throw new InvalidOperationException("A piece is too far away from the origin.");
                bytes.AddRange(new[] { (byte)piece.Y, (byte)(piece.Tile + tileOffset), (byte)(piece.Attributes & 0xFE | page), (byte)piece.X });
            }
            bytes.Add(0x80);
            return bytes.ToArray();
        }

        public void SavePieces(Pose pose, IReadOnlyList<SpritePiece> pieces) => PlacePlan.Run(() =>
        {
            var frame = (Frame)pose;
            var bytes = ToBytes(pieces, _base, frame.StoredPage, frame.Large);

            var work = new RomWorkspace();
            if (bytes.Length <= frame.Length) work.Write(frame.Address, bytes);
            else
            {
                StoreFrame(work, new MemoryChunk(frame.Address, frame.Length), bytes, Pointers(work.Data, work.Header, frame.Address));
            }
            work.Commit(new ChangeSource(pose.Name, _owner));
        });

        public void Import(PoseSheet sheet, IReadOnlyList<IndexedImage> pictures) => PlacePlan.Run(() =>
        {
            var work = new RomWorkspace();
            var tiles = Retile(sheet, pictures) ?? Rebuild(work, sheet, pictures);

            if (!tiles.SequenceEqual(_block.Data)) CharacterSheets.Store(work, _item.Address, _block.CompressedLength, Lz77Rle.Compress(tiles));
            work.Commit(new ChangeSource("Spritesheet", _owner));
        });

        /// <summary>Changes only the tiles. Returns null when the pictures need other pieces.</summary>
        private byte[] Retile(PoseSheet sheet, IReadOnlyList<IndexedImage> pictures)
        {
            var before = _frames[0].Tiles;
            var tiles = before;
            for (int i = 0; i < _frames.Count && tiles != null; i++)
                if (pictures[i] != null) tiles = SpriteAssembly.Retile(_frames[i].Pieces, tiles, pictures[i], sheet.Cell, _frames[i].Large);
            // Frames share parts of their graphics, such as the head, and some use tiles of the sheet behind this one.
            if (tiles == null || !tiles.Skip(_block.Data.Length).SequenceEqual(before.Skip(_block.Data.Length))) return null;
            for (int i = 0; i < _frames.Count; i++)
                if (!SpriteAssembly.Render(_frames[i].Pieces, tiles, sheet.Cell, _frames[i].Large).Pixels.SequenceEqual((pictures[i] ?? _frames[i].Render(sheet.Cell)).Pixels)) return null;
            return tiles.Take(_block.Data.Length).ToArray();
        }

        #endregion

        #region Other pieces

        /// <summary>A frame of the game which is the same as another one, for tiles at another place in the video memory.</summary>
        private sealed class Copy
        {
            public Frame Original;
            public List<SpritePiece> Pieces;
            public int Address, Length, X, Y, Page;
        }

        /// <summary>Which tiles a frame can use.</summary>
        private struct TileRange
        {
            public int First, End;
        }

        /// <summary>
        /// Puts the frames together again. Frames whose picture is the same stay as they are.
        /// Writes the pieces, and returns the new tiles of the sheet.
        /// </summary>
        private byte[] Rebuild(RomWorkspace work, PoseSheet sheet, IReadOnlyList<IndexedImage> pictures)
        {
            var large = _frames.FirstOrDefault(f => f.Large);
            if (large != null) throw new InvalidOperationException($"{large.Name} is made of large pieces, which can only be changed on the Assembly tab.");

            var wanted = _frames.Select((f, i) => pictures[i] ?? f.Render(sheet.Cell)).ToList();
            var changed = _frames.Where((f, i) => !wanted[i].Pixels.SequenceEqual(f.Render(sheet.Cell).Pixels)).ToList();
            int count = _block.Data.Length / Bytes, room = FindRoom(work.Data, work.Header, count);
            var windows = FindWindows(work.Data, work.Header);
            var own = new HashSet<int>(_frames.SelectMany(f => f.Pieces.Select(p => p.Tile)));
            HashSet<int> TilesOf(IEnumerable<Frame> frames) => new HashSet<int>(frames.SelectMany(f => f.Pieces.Select(p => p.Tile)));

            // Two entries can have the very same frame in their lists, each with its own graphics. Its pieces are for both.
            var pinned = _frames.Where(f => Pointers(work.Data, work.Header, f.Address).Any(p => IsMine(p) && _file.List.Any(i => i != _item && i.Address != _item.Address && Contains(i, p)))).ToList();
            var pinnedTiles = TilesOf(pinned.Intersect(changed));

            TilePlan plan = null;
            Dictionary<Frame, List<SpritePiece>> pieces = null;
            string limited = null;
            // The places of the pieces stay if possible. If that needs too many tiles, whatever needs fewer is better.
            // Then the frames which stay the same can get other tiles too, and at last the parts for special scenes become larger.
            for (int attempt = 0; attempt < 8 && (plan == null || plan.Missing > 0); attempt++)
            {
                bool save = (attempt & 1) != 0, moveAll = (attempt & 2) != 0;
                if (attempt == 4 && !Widen(work.Data, work.Header, windows)) break;

                var moving = _frames.Except(pinned).Where(f => moveAll || changed.Contains(f) || f.Pieces.Any(p => pinnedTiles.Contains(p.Tile))).ToList();
                var kept = TilesOf(_frames.Except(moving).Except(pinned.Intersect(changed)));
                // What no known frame shows may be used by something else.
                plan = new TilePlan(_frames[0].Tiles, room, i => i >= count || own.Contains(i) && !kept.Contains(i));
                pieces = new Dictionary<Frame, List<SpritePiece>>();
                limited = null;
                foreach (var frame in pinned.Intersect(changed))
                    if (!plan.Pin(wanted[_frames.IndexOf(frame)], sheet.Cell, frame.Pieces))
                        throw new InvalidOperationException($"{frame.Name} is also in {string.Join(", ", _file.List.Where(i => i != _item && Pointers(work.Data, work.Header, frame.Address).Any(p => Contains(i, p))).Select(i => i.Name))}, "
                            + "which has its own graphics for it. So its pieces have to stay as they are: only draw where something was before.");
                foreach (var frame in moving.Select(f => new { Frame = f, Range = FindRange(f, windows, room) }).OrderBy(f => f.Range.End - f.Range.First).ThenBy(f => !changed.Contains(f.Frame)))
                {
                    int missing = plan.Missing;
                    pieces[frame.Frame] = plan.Add(wanted[_frames.IndexOf(frame.Frame)], sheet.Cell, frame.Frame.Pieces, frame.Range.First, frame.Range.End, save && changed.Contains(frame.Frame));
                    if (plan.Missing > missing && limited == null && frame.Range.End - frame.Range.First < room)
                        limited = $"{frame.Frame.Name} is also shown in scenes which only load {frame.Range.End - frame.Range.First} tiles of this sheet. ";
                }
            }
            if (plan.Missing > 0)
                throw new InvalidOperationException($"Nothing was imported, because these pictures need {plan.Missing} more tiles of 8 x 8 pixels than there is room for. {limited}"
                    + $"The game keeps {room} tiles for this sheet, and other graphics are loaded right behind it. "
                    + "Parts which are the same in several frames, also mirrored, are only stored once. So use the same head or body in more frames.");

            int most = Math.Max(MostPieces, _frames.Max(f => f.Pieces.Count));
            foreach (var frame in pieces)
            {
                if (frame.Value.Count > most)
                    throw new InvalidOperationException($"{frame.Key.Name} needs {frame.Value.Count} pieces, but the largest frame of the game has {most}.");
                if (!SpriteAssembly.Render(frame.Value, Combine(plan.ToTiles(count)), sheet.Cell).Pixels.SequenceEqual(wanted[_frames.IndexOf(frame.Key)].Pixels))
                    throw new InvalidOperationException($"{frame.Key.Name} could not be put together.");
            }
            foreach (var window in windows.Where(w => w.IsMoved))
                CharacterSheets.SetWindow(work, window.Sheet, window.Base, window.First, Math.Min(window.Count, plan.ToTiles(count).Length / Bytes - window.First));
            WriteFrames(work, pieces, windows);
            return plan.ToTiles(count);

            byte[] Combine(byte[] tiles) => tiles.Concat(_frames[0].Tiles.Skip(tiles.Length)).ToArray();
        }

        /// <summary>The part of the attributes with the palette.</summary>
        private const int PaletteBits = 0x0E;

        /// <summary>The most pieces of a frame in the game.</summary>
        private const int MostPieces = 60;

        /// <summary>How many tiles the sheet can have until the next one comes, in every set.</summary>
        private int FindRoom(byte[] data, int header, int count)
        {
            var sheets = Enumerable.Range(0, CharacterSheets.FirstWindow).ToList();
            int Size(int sheet) => (CharacterSheets.Block(data, header, CharacterSheets.Address(data, header, sheet))?.Data.Length ?? 0) / Bytes;
            // Nothing is known about the memory behind the last tile which the game uses.
            int end = sheets.Where(s => CharacterSheets.TileBase(data, header, s) >> 8 == _base >> 8).Max(s => CharacterSheets.TileBase(data, header, s) + Size(s));
            foreach (int set in Enumerable.Range(0, At("SetCount")))
            {
                var bases = CharacterSheets.Set(data, header, set);
                if (!bases.Any(s => s < CharacterSheets.FirstWindow && CharacterSheets.Address(data, header, s) == _item.Address)) continue;
                foreach (int other in bases.Select(s => CharacterSheets.TileBase(data, header, s)))
                    if (other > _base) end = Math.Min(end, other);
            }
            return Math.Min(0x100, Math.Max(count, end - _base));
        }

        /// <summary>The tiles which are there wherever the game shows the frame.</summary>
        private static TileRange FindRange(Frame frame, List<Window> windows, int room)
        {
            var range = new TileRange { First = 0, End = room };
            foreach (var window in windows.Where(w => w.Frames.Contains(frame)))
            {
                range.First = Math.Max(range.First, window.First);
                range.End = Math.Min(range.End, window.First + window.Count);
            }
            return range;
        }

        /// <summary>Parts of some sheets are loaded to another place for certain scenes.</summary>
        private sealed class Window
        {
            /// <summary>The number of the part in the table of sheets, and its place in the video memory.</summary>
            public int Sheet, Base;

            /// <summary>The tiles of the whole sheet which are loaded.</summary>
            public int First, Count;
            public bool IsMoved;

            /// <summary>The frames which are shown with it.</summary>
            public List<Frame> Frames = new List<Frame>();

            /// <summary>
            /// The frames of the game for the other tile numbers. They are not in any list of the editor.
            /// They are recognized by their pieces, which are the same as those of a frame here.
            /// </summary>
            public List<Copy> Copies = new List<Copy>();

            /// <summary>What to add to a tile number of the sheet for the one in the ROM.</summary>
            public int TileOffset => Base - First & 0xFF;
        }

        private List<Window> FindWindows(byte[] data, int header)
        {
            var windows = new List<Window>();
            var listed = new HashSet<int>(FramePointers().Where(IsListed).Select(p => FrameAddress(data, header, p)));
            var others = FramePointers().Select(p => FrameAddress(data, header, p)).Distinct().Where(a => !listed.Contains(a) && data[header + a] == 0).ToList();
            for (int sheet = CharacterSheets.FirstWindow; sheet < CharacterSheets.Count; sheet++)
            {
                if (CharacterSheets.Address(data, header, sheet) != _item.Address) continue;
                var window = new Window { Sheet = sheet, Base = CharacterSheets.TileBase(data, header, sheet) };
                CharacterSheets.Window(data, header, sheet, out window.First, out window.Count);
                // The next sheet can overwrite the end.
                foreach (int next in Neighbours(data, header, sheet).Select(s => CharacterSheets.TileBase(data, header, s)))
                    if (next > window.Base) window.Count = Math.Min(window.Count, next - window.Base);

                foreach (int address in others.Where(a => windows.All(w => w.Copies.All(c => c.Address != a))))
                {
                    var pieces = ReadPieces(data, header, address, out int length, out int page);
                    if (pieces == null) continue;
                    foreach (var frame in _frames.Where(f => f.Pieces.Count == pieces.Count))
                    {
                        var mine = frame.Pieces.OrderBy(p => p.Tile).ToList();
                        var same = pieces.OrderBy(p => p.Tile).ToList();
                        if (Enumerable.Range(0, mine.Count).Any(i => same[i].Tile != (mine[i].Tile + window.TileOffset & 0xFF) || ((same[i].Attributes ^ mine[i].Attributes) & ~PaletteBits) != 0
                            || Math.Abs(same[i].X - mine[i].X) > 2 || Math.Abs(same[i].Y - mine[i].Y) > 2)) continue;
                        int Usual(Func<int, int> distance) => Enumerable.Range(0, mine.Count).GroupBy(distance).OrderByDescending(g => g.Count()).First().Key;
                        window.Copies.Add(new Copy
                        {
                            Original = frame, Address = address, Length = length, Pieces = pieces, Page = page,
                            X = Usual(i => same[i].X - mine[i].X), Y = Usual(i => same[i].Y - mine[i].Y)
                        });
                        break;
                    }
                }
                window.Frames.AddRange(window.Copies.Select(c => c.Original).Distinct());
                // At a place with the same tile numbers no copies are needed.
                if (window.TileOffset == (_base & 0xFF))
                    window.Frames.AddRange(_frames.Except(window.Frames).Where(f => f.Pieces.All(p => p.Tile >= window.First && p.Tile < window.First + window.Count)
                        && Pointers(data, header, f.Address).Any(p => !IsListed(p))));
                if (window.Frames.Count > 0) windows.Add(window);
            }
            return windows;
        }

        /// <summary>The sheets which are loaded together with another one.</summary>
        private static List<int> Neighbours(byte[] data, int header, int sheet) => Enumerable.Range(0, At("SetCount")).Select(s => CharacterSheets.Set(data, header, s))
            .Where(s => s.Contains(sheet)).SelectMany(s => s).Distinct().Where(s => s != sheet).ToList();

        /// <summary>Looks for a larger place for the parts, which is free in all of their sets. Returns false when there is none.</summary>
        private static bool Widen(byte[] data, int header, List<Window> windows)
        {
            int Size(int sheet)
            {
                if (sheet < CharacterSheets.FirstWindow) return (CharacterSheets.Block(data, header, CharacterSheets.Address(data, header, sheet))?.Data.Length ?? 0) / Bytes;
                CharacterSheets.Window(data, header, sheet, out _, out int count);
                return count;
            }
            // Only the copies can have other tile numbers.
            foreach (var window in windows.Where(w => w.Copies.Count > 0 && w.Frames.All(f => w.Copies.Any(c => c.Original == f))))
            {
                int page = window.Base & ~0xFF;
                var used = new bool[0x100];
                int end = Enumerable.Range(0, CharacterSheets.FirstWindow).Where(s => (CharacterSheets.TileBase(data, header, s) & ~0xFF) == page)
                    .Max(s => CharacterSheets.TileBase(data, header, s) + Size(s)) - page;
                foreach (int other in Neighbours(data, header, window.Sheet))
                    for (int i = 0, first = CharacterSheets.TileBase(data, header, other) - page; i < Size(other); i++)
                        if (first + i >= 0 && first + i < used.Length) used[first + i] = true;
                int best = 0, length = window.First + window.Count;
                for (int i = 0, start = 0; i < Math.Min(end, used.Length); i++)
                {
                    if (used[i]) start = i + 1;
                    else if (i + 1 - start > length)
                    {
                        best = start;
                        length = i + 1 - start;
                    }
                }
                if (length == window.First + window.Count) continue;
                window.Base = page + best;
                window.First = 0;
                window.Count = length;
                window.IsMoved = true;
            }
            return windows.Any(w => w.IsMoved);
        }

        /// <summary>Writes the frames into the space of the old ones, and into free space.</summary>
        private void WriteFrames(RomWorkspace work, Dictionary<Frame, List<SpritePiece>> pieces, List<Window> windows)
        {
            var writes = new List<KeyValuePair<byte[], int[]>>();
            var space = new List<MemoryChunk>();
            foreach (var frame in pieces)
            {
                // Another entry can show the same frame with its own graphics, so that one stays.
                var pointers = Pointers(work.Data, work.Header, frame.Key.Address);
                bool isShared = pointers.Any(p => IsListed(p) && !IsMine(p));
                Add(frame.Key.Address, frame.Key.Length, ToBytes(frame.Value, _base, frame.Key.StoredPage), isShared ? pointers.Where(IsMine).ToArray() : pointers, isShared);
            }
            foreach (var window in windows)
                foreach (var copy in window.Copies)
                {
                    if (!pieces.TryGetValue(copy.Original, out var changed)) changed = copy.Original.Pieces;
                    // The distance of its pieces is not always exactly the same, so the places are only changed when there is a reason.
                    bool isSame = IsSame(copy.Original.Pieces, changed);
                    if (isSame && !window.IsMoved) continue;
                    int palette = copy.Pieces[0].Attributes & PaletteBits;
                    var before = copy.Pieces.OrderBy(p => p.Tile).ToList();
                    int first = before[0].Tile - copy.Original.Pieces.Min(p => p.Tile);
                    var moved = isSame
                        ? copy.Pieces.Select(p => new SpritePiece { X = p.X, Y = p.Y, Tile = p.Tile - first, Attributes = p.Attributes })
                        : changed.Select(p => new SpritePiece { X = p.X + copy.X, Y = p.Y + copy.Y, Tile = p.Tile, Attributes = p.Attributes & ~PaletteBits | palette });
                    Add(copy.Address, copy.Length, ToBytes(moved.ToList(), window.TileOffset, copy.Page), Pointers(work.Data, work.Header, copy.Address), false);
                }

            foreach (var chunk in space) work.Write(chunk.Address, Enumerable.Repeat((byte)0xFF, chunk.Length).ToArray());
            // Large ones first, because they are harder to place. The bank in the expanded storage is only used when this one is given away.
            var rest = new List<KeyValuePair<byte[], int[]>>();
            foreach (var write in writes.OrderByDescending(w => w.Key.Length))
            {
                var chunk = space.Where(c => c.Length >= write.Key.Length).OrderBy(c => c.Length).FirstOrDefault();
                if (chunk != null)
                {
                    work.Write(chunk.Address, write.Key);
                    foreach (int pointer in write.Value) PieceBanks.Point(work, PieceBanks.Characters, pointer, chunk.Address);
                    space.Remove(chunk);
                    if (chunk.Length > write.Key.Length) space.Add(new MemoryChunk(chunk.Address + write.Key.Length, chunk.Length - write.Key.Length));
                }
                else rest.Add(write);
            }
            foreach (var write in rest)
                StoreFrame(work, null, write.Key, write.Value);

            void Add(int address, int length, byte[] bytes, int[] pointers, bool isShared)
            {
                if (work.Data.Skip(work.Header + address).Take(bytes.Length).SequenceEqual(bytes)) return;
                writes.Add(new KeyValuePair<byte[], int[]>(bytes, pointers));
                if (isShared) return;
                // Frames follow each other, so their space can be put together.
                var before = space.FirstOrDefault(c => c.Address + c.Length == address);
                var behind = space.FirstOrDefault(c => c.Address == address + length);
                space.RemoveAll(c => c == before || c == behind);
                int start = before?.Address ?? address;
                space.Add(new MemoryChunk(start, address + length + (behind?.Length ?? 0) - start));
            }
        }

        private static bool IsSame(IReadOnlyList<SpritePiece> a, IReadOnlyList<SpritePiece> b) =>
            a.Count == b.Count && a.Zip(b, (p, q) => p.X == q.X && p.Y == q.Y && p.Tile == q.Tile && p.Attributes == q.Attributes).All(same => same);

        internal static IEnumerable<int> FramePointers() =>
            Enumerable.Range(0, (At("FramePointersEnd") - At("FramePointers")) / 2).Select(i => At("FramePointers") + i * 2);

        /// <summary>The frames can be in a bank of the expanded storage. Pointers always have their original place here.</summary>
        internal static int Locate(byte[] data, int header, int address) => PieceBanks.Locate(PieceBanks.Characters, data, header, address);

        internal static int FrameAddress(byte[] data, int header, int pointer) => Bank(Locate(data, header, pointer)) | U16(data, header + Locate(data, header, pointer)) & 0x7FFF;

        internal static void StoreFrame(RomWorkspace work, MemoryChunk old, byte[] bytes, int[] pointers)
        {
            IEnumerable<MemoryChunk> All() => FramePointers().Select(p => FrameAddress(work.Data, work.Header, p)).Distinct()
                .Select(a => ReadPieces(work.Data, work.Header, a, out int length, out _) == null ? null : new MemoryChunk(a, length)).Where(c => c != null).ToList();
            PieceBanks.Store(work, PieceBanks.Characters, old, bytes, pointers, All());
        }

        internal static int[] Pointers(byte[] data, int header, int address) => FramePointers().Where(p => FrameAddress(data, header, p) == address && U16(data, header + Locate(data, header, p)) >= 0x8000).ToArray();

        internal static bool Contains(SpriteItem item, int pointer) =>
            item.Frames?.Any(l => pointer >= HexConvert.ToInt(l.Offset) && pointer < HexConvert.ToInt(l.Offset) + l.Count * 2) == true;

        private bool IsMine(int pointer) => Contains(_item, pointer);
        private bool IsListed(int pointer) => _file.List.Any(i => Contains(i, pointer));

        #endregion
    }
}
