using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>A battle pose. Several slots of the pose list can show the same picture.</summary>
    internal sealed class BattlerPose : Pose
    {
        public List<int> Slots { get; } = new List<int>();
        public BattlerSlot Slot { get; set; }
    }

    /// <summary>One entry of the pose list of a battler. All addresses are headerless. The graphics are read when they are needed.</summary>
    internal sealed class BattlerSlot
    {
        private readonly byte[] _data;
        private readonly int _header;
        private List<CompressedBlock> _blocks;
        private byte[] _tiles;

        public BattlerSlot(byte[] data, int header)
        {
            _data = data;
            _header = header;
        }

        public int Group, Index;

        /// <summary>Where the 24 bit pointer to the graphics is, and where it points.</summary>
        public int GraphicsPointer, Graphics;

        /// <summary>Where the 16 bit pointer to the pieces is, and where it points.</summary>
        public int PiecesPointer, PiecesAddress, PiecesLength;
        public List<SpritePiece> Pieces;

        /// <summary>Where the compressed blocks start.</summary>
        public List<int> BlockAddresses;

        public List<CompressedBlock> Blocks => _blocks ?? (_blocks = BlockAddresses
            .Select(a => Lz77Rle.Decompress(_data, _header + a, 1, true).FirstOrDefault()?.MovedTo(a)).Where(b => b != null).ToList());

        /// <summary>The English patch has code in the graphics, so they look broken and must not be overwritten.</summary>
        public bool HasPatchCode => Blocks.Any(b => GameText.HasPatchCode(RomDocument.Current, b.Offset, b.CompressedLength));
        public byte[] Tiles => _tiles ?? (_tiles = Blocks.SelectMany(b => b.Data).ToArray());

        /// <summary>True when these bytes are the same in another copy of the ROM.</summary>
        public bool IsUntouched(byte[] other)
        {
            bool Same(int address, int length)
            {
                for (int i = _header + address; i < Math.Min(_header + address + length, Math.Min(_data.Length, other.Length)); i++)
                    if (_data[i] != other[i]) return false;
                return true;
            }
            return Same(PiecesAddress, PiecesLength) && BlockAddresses.All(a =>
            {
                // A control byte for every 8 entries is the worst case.
                int size = _data[_header + a] | _data[_header + a + 1] << 8;
                return Same(a, size + size / 8 + 3);
            });
        }
    }

    /// <summary>Reads and writes the battle poses. The table at $15:8060 has a list of graphics and a list of pieces for every battler.</summary>
    internal sealed class BattlerPoses : IPoseSource
    {
        private static int GroupTable => GameLayout.Get("BattlerPoses.Groups");
        private const int GroupCount = 0x40;
        private const int BattlerCount = 0x21;

        // This pose of all battlers is loaded at the start of a battle, to a place with half of the size.
        private const int SmallSlot = 0x17, SmallSlotTiles = 64;

        private readonly int _group;
        private readonly List<BattlerPose> _poses;
        private readonly IChangeSource _source;

        public BattlerPoses(int index, string name, Rgb[] palette, PosePalette paletteSource = null)
        {
            _group = index;
            _source = new ChangeSource("Poses", "Battler Sprites - " + name);
            _poses = new List<BattlerPose>();
            if (index >= BattlerCount)
            {
                Remark = "The game has no list of poses for this entry.";
                return;
            }

            var rom = RomDocument.Current;
            var damaged = new List<string>();
            foreach (var slot in ReadSlots(rom.Data, rom.HeaderSize, index))
            {
                if (slot.Blocks.Count < slot.BlockAddresses.Count) damaged.Add(slot.Index.ToString("D2"));
                if (!IsComplete(slot)) continue;
                var pose = new BattlerPose { Slot = slot, Tiles = slot.Tiles, Pieces = slot.Pieces, Palette = palette, PaletteSource = paletteSource };
                var known = _poses.FirstOrDefault(p => SamePicture(p.Slot, slot));
                if (known == null) _poses.Add(known = pose);
                known.Slots.Add(slot.Index);
            }

            var users = AllSlots(rom.Data, rom.HeaderSize);
            foreach (var pose in _poses)
            {
                pose.Name = "Pose " + string.Join(", ", pose.Slots.Select(s => s.ToString("D2")));
                var others = users.Where(s => s.PiecesAddress == pose.Slot.PiecesAddress && !(s.Group == index && pose.Slots.Contains(s.Index)))
                    .Select(s => s.Group == index ? $"pose {s.Index:D2}" : $"{BattlerName(s.Group)} {s.Index:D2}").ToList();
                if (others.Count > 0) pose.Note = "The same assembly is used by " + string.Join(", ", others.Take(6)) + (others.Count > 6 ? " and more." : ".");
                if (pose.Slot.HasPatchCode) pose.Note = "The English patch has its own code in these graphics, so this pose is broken in the game too. A new picture from the Spritesheet tab is stored in another place. " + pose.Note;
            }
            if (damaged.Count > 0) Remark = $"Not shown: pose {string.Join(", ", damaged)}. Its graphics cannot be read in this ROM, for example because a patch put something else there.";
            if (_poses.Count == 0) Remark = "There are no poses for this battler in this ROM.";
        }

        public IReadOnlyList<Pose> Poses => _poses;
        public string Remark { get; }
        public bool CanEditPieces => _poses.Count > 0;
        public ColorImage DrawScene(Pose pose) => null;

        private static string BattlerName(int group)
        {
            var items = DefinitionCatalog.Get("SpriteEditor.Battlers").Items;
            return group < items.Count ? items[group].Name : $"group {group:X2}";
        }

        /// <summary>
        /// Every block of graphics which the poses of a battler use: first the ones from its own address on, then the ones from somewhere else.
        /// Returns null when the game has no poses for it.
        /// </summary>
        /// <param name="shared">The other battlers which use some of them.</param>
        public static IReadOnlyList<int> FindGraphics(int index, int address, out IReadOnlyList<string> shared)
        {
            shared = new string[0];
            if (index < 0 || index >= BattlerCount) return null;
            var rom = RomDocument.Current;
            var all = AllSlots(rom.Data, rom.HeaderSize);
            var blocks = new HashSet<int>(all.Where(s => s.Group == index).SelectMany(s => s.BlockAddresses));
            if (blocks.Count == 0) return null;
            shared = all.Where(s => s.Group != index && !GreatApePoses.IsGreatApe(s.Group) && s.BlockAddresses.Any(blocks.Contains)).Select(s => BattlerName(s.Group)).Distinct().ToList();
            return blocks.OrderBy(b => b < address).ThenBy(b => b).ToList();
        }

        /// <summary>What else is shown with a battle palette: battlers with another sprite, and other sprites in the list.</summary>
        public static PosePalette FindPalette(int sprite, int address)
        {
            var rom = RomDocument.Current;
            var names = DefinitionCatalog.Find("Battlers").Items.ToList();
            int table = rom.HeaderSize + GameLayout.Get("Battlers.Palette");
            var battlers = Enumerable.Range(0, names.Count).Where(i => rom.CanRead(table + i * 4, 4) && Pointer(rom.Data, table + i * 4) == address && rom.Data[table + i * 4 + 3] != sprite)
                .Select(i => names[i].Name);
            var sprites = ((DefinitionFile<SpriteItem>)DefinitionCatalog.Get("SpriteEditor.Battlers")).List
                .Where((s, i) => i != sprite && (HexConvert.ToInt(s.Palette) == address || s.FixedPalettes?.Any(p => HexConvert.ToInt(p) == address) == true)).Select(s => s.Name);
            return new PosePalette("PaletteEditor.Battlers", 0, address, battlers.Concat(sprites));
        }

        #region Reading

        private static int U16(byte[] data, int offset) => offset >= 0 && offset + 1 < data.Length ? data[offset] | data[offset + 1] << 8 : 0;

        private static int Pointer(byte[] data, int offset)
        {
            int address = U16(data, offset);
            return address < 0x8000 || offset + 2 >= data.Length ? -1 : HexConvert.SnesToPc(data[offset + 2] << 16 | address);
        }

        /// <summary>Reads the lists of a group. Returns false when the entry is not used.</summary>
        private static bool ReadGroup(byte[] data, int header, int group, out int graphics, out int pieces)
        {
            int entry = header + GroupTable + group * 6;
            graphics = Pointer(data, entry);
            pieces = Pointer(data, entry + 3);
            return graphics >= 0 && pieces >= 0;
        }

        private static int CountSlots(byte[] data, int header, int group, int graphics, int pieces)
        {
            int count = CountPointers(data, header, pieces);
            for (int other = 0; other < BattlerCount; other++)
                if (ReadGroup(data, header, other, out int next, out _) && next >> 15 == graphics >> 15 && next > graphics && (next - graphics) % 3 == 0)
                    count = Math.Min(count, (next - graphics) / 3);
            return count;
        }

        /// <summary>The pieces of the poses follow their list, so the lowest pointer is the end of the list.</summary>
        private static int CountPointers(byte[] data, int header, int pieces)
        {
            int start = 0x8000 | pieces & 0x7FFF, end = Math.Min(0x10000, start + 64 * 2);
            for (int i = 0; start + i * 2 < end; i++)
            {
                int target = U16(data, header + pieces + i * 2);
                if (target < start + (i + 1) * 2)
                {
                    // Lists can be moved away, but the entry itself is still in range.
                    return 0;
                }
                end = Math.Min(end, target);
            }
            return (end - start) % 2 != 0 ? 0 : (end - start) / 2;
        }

        private static IEnumerable<BattlerSlot> ReadSlots(byte[] data, int header, int group)
        {
            if (!ReadGroup(data, header, group, out int graphics, out int pieces)) yield break;
            int count = CountSlots(data, header, group, graphics, pieces);
            for (int i = 0; i < count; i++)
            {
                var slot = ReadSlot(data, header, group, graphics, pieces, i);
                if (slot != null) yield return slot;
            }
        }

        private static BattlerSlot ReadSlot(byte[] data, int header, int group, int graphics, int pieces, int index)
        {
            var slot = new BattlerSlot(data, header) { Group = group, Index = index, GraphicsPointer = graphics + index * 3 };
            slot.Graphics = Pointer(data, header + slot.GraphicsPointer);
            if (slot.Graphics < 0) return null;
            slot.BlockAddresses = FindBlocks(data, header, slot.Graphics);
            if (slot.BlockAddresses.Count == 0) return null;

            slot.PiecesPointer = pieces + LayoutIndex(data, header, group, graphics, index) * 2;
            int address = U16(data, header + slot.PiecesPointer);
            if (address < 0x8000) return null;
            slot.PiecesAddress = pieces & ~0x7FFF | address & 0x7FFF;
            slot.Pieces = PlacementStream.Read(data, header + slot.PiecesAddress, out slot.PiecesLength);
            return slot.Pieces == null || slot.Pieces.Count == 0 ? null : slot;
        }

        // Some slots are placeholders with the graphics of a normal pose, but the pieces of another one.
        private static int LayoutIndex(byte[] data, int header, int group, int graphics, int index)
        {
            int At(int i) => Pointer(data, header + graphics + i * 3);
            if (index == 1 && At(1) == At(2)) return 2;
            if (group < 0x1C && index >= 19)
                foreach (int canonical in new[] { 0, 5, 6 })
                    if (At(index) == At(canonical)) return canonical;
            return index;
        }

        /// <summary>The graphics are one block, or a list of 16 bit pointers to blocks in the same bank.</summary>
        private static List<int> FindBlocks(byte[] data, int header, int address)
        {
            var addresses = new List<int>();
            int first = U16(data, header + address);
            if (first > 0 && first < 0x8000) addresses.Add(address);
            else if (first >= 0x8000)
                for (int i = 0; i < 64; i++)
                {
                    int next = U16(data, header + address + i * 2);
                    if (next < 0x8000) break;
                    addresses.Add(address & ~0x7FFF | next & 0x7FFF);
                }
            return addresses.FindAll(a =>
            {
                int size = U16(data, header + a);
                return size > 0 && size < 0x8000 && size % SpriteAssembly.BytesPerTile == 0;
            });
        }

        // The entries behind the last battler are not pointers, but some look like one.
        public static IEnumerable<int> GraphicsPointers(byte[] data, int header) => Enumerable.Range(0, BattlerCount).SelectMany(g => ReadSlots(data, header, g)).Select(s => s.GraphicsPointer).Distinct();

        /// <summary>The lists of pieces which were moved, each with all of the pieces behind it.</summary>
        public static IEnumerable<StoredBlock> FindStoredLists(byte[] data, int header)
        {
            foreach (var groups in Enumerable.Range(0, BattlerCount).Where(g => ReadGroup(data, header, g, out _, out _)).GroupBy(g => { ReadGroup(data, header, g, out _, out int p); return p; }))
            {
                int start = groups.Key, count = start < ExpandedStorage.NormalSize ? 0 : CountPointers(data, header, start), end = start + count * 2;
                for (int i = 0; i < count; i++)
                {
                    int address = start & ~0x7FFF | U16(data, header + start + i * 2) & 0x7FFF;
                    if (PlacementStream.Read(data, header + address, out int length) != null) end = Math.Max(end, address + length);
                }
                if (count > 0)
                    yield return new StoredBlock
                    {
                        Module = "Assembly", Address = start, Length = end - start,
                        Repoint = (work, target) =>
                        {
                            // The copy still has the pointers for the old place.
                            for (int i = 0; i < count; i++)
                                work.Write(target + i * 2, HexConvert.WriteNumber(U16(work.Data, work.Header + target + i * 2) - (start & 0x7FFF) + (target & 0x7FFF), 2, Endian.Little));
                            foreach (int group in groups) work.Write(GroupTable + group * 6 + 3, HexConvert.WriteNumber(HexConvert.PcToSnes(target), 3, Endian.Little));
                        }
                    };
            }
        }

        private static List<BattlerSlot> AllSlots(byte[] data, int header) =>
            Enumerable.Range(0, GroupCount).SelectMany(g => ReadSlots(data, header, g)).ToList();

        /// <summary>Some entries only hold a part of another pose. The game never shows those by themselves.</summary>
        private static bool IsComplete(BattlerSlot slot) => slot.Pieces.All(p => (p.Tile + 1) * SpriteAssembly.BytesPerTile <= slot.Tiles.Length);

        private static bool SamePicture(BattlerSlot a, BattlerSlot b)
        {
            var bounds = SpriteBounds.Of(a.Pieces, 8);
            var other = SpriteBounds.Of(b.Pieces, 8);
            return bounds.Equals(other)
                && SpriteAssembly.Render(a.Pieces, a.Tiles, bounds).Pixels.SequenceEqual(SpriteAssembly.Render(b.Pieces, b.Tiles, bounds).Pixels);
        }

        #endregion

        #region Writing

        public void SavePieces(Pose pose, IReadOnlyList<SpritePiece> pieces)
        {
            var slot = ((BattlerPose)pose).Slot;
            var work = new Workspace();
            // Whatever uses the same assembly stays the same as this pose.
            var users = AllSlots(work.Data, work.Header).Where(s => s.PiecesAddress == slot.PiecesAddress).ToList();
            work.WritePieces(slot, pieces, users.Select(s => s.PiecesPointer).Distinct().ToArray(), users.Select(s => s.Group).Distinct().ToArray());
            work.Commit(new ChangeSource(pose.Name, _source.ChangeOwner));
        }

        public void Import(PoseSheet sheet, IReadOnlyList<IndexedImage> pictures)
        {
            var work = new Workspace();
            int header = work.Header;
            var before = AllSlots(RomDocument.Current.Data, header);
            // The great apes have the same lists as their normal forms, so whatever is done to one is done to the other.
            var twins = Twins(work.Data, header);
            // The game loads every pose to a place of the same size, whoever it belongs to.
            int largest = before.Where(s => !GreatApePoses.IsGreatApe(s.Group) && IsComplete(s)).Max(s => s.Tiles.Length);
            var wanted = new Dictionary<int, IndexedImage>();
            for (int i = 0; i < _poses.Count; i++)
                if (pictures[i] != null)
                    foreach (int slot in _poses[i].Slots) wanted[slot] = pictures[i];

            foreach (int index in wanted.Keys.OrderBy(i => i))
            {
                // Earlier poses can have changed what this one is made of.
                var slot = ReadSlots(work.Data, header, _group).First(s => s.Index == index);
                var picture = wanted[index];
                if (SpriteAssembly.Render(slot.Pieces, slot.Tiles, sheet.Cell).Pixels.SequenceEqual(picture.Pixels) && Bounds(slot, sheet.Cell)) continue;

                var tiles = SpriteAssembly.Retile(slot.Pieces, slot.Tiles, picture, sheet.Cell);
                if (tiles == null)
                {
                    // The picture needs other pieces.
                    var pieces = SpriteAssembly.Build(picture, sheet.Cell, slot.Pieces[0].Attributes, out tiles);
                    if (pieces.Count == 0) throw new InvalidOperationException($"Pose {index:D2} is empty.");
                    if (pieces.Count > 128) throw new InvalidOperationException($"Pose {index:D2} needs {pieces.Count} pieces, but the console can only show 128.");
                    int room = index == SmallSlot ? Math.Max(slot.Tiles.Length, SmallSlotTiles * SpriteAssembly.BytesPerTile) : largest;
                    if (tiles.Length > room)
                        throw new InvalidOperationException($"Pose {index:D2} needs {tiles.Length / SpriteAssembly.BytesPerTile} different tiles of 8 x 8 pixels. "
                            + (index == SmallSlot ? "The game loads this pose for all battlers at once, so it can only have " : "The largest pose of the game has ")
                            + $"{room / SpriteAssembly.BytesPerTile}. Make it smaller, or draw some parts exactly the same or mirrored.");
                    Array.Resize(ref tiles, Math.Max(tiles.Length, slot.Tiles.Length));
                    // Other poses with the same pointer and the same new picture move along.
                    var pointers = ReadSlots(work.Data, header, _group)
                        .Where(s => s.PiecesPointer == slot.PiecesPointer || s.PiecesAddress == slot.PiecesAddress && wanted.TryGetValue(s.Index, out var same) && same == picture)
                        .Select(s => s.PiecesPointer).Distinct().ToArray();
                    work.WritePieces(slot, pieces, pointers, twins);
                }
                work.WriteTiles(slot, tiles, ReadSlots(work.Data, header, _group)
                    .Where(s => s.Graphics == slot.Graphics && wanted.TryGetValue(s.Index, out var same) && same == picture)
                    .Select(s => s.GraphicsPointer).Distinct().ToArray());
            }

            Verify(work, before, wanted, sheet.Cell, twins);
            work.Commit(new ChangeSource("Spritesheet", _source.ChangeOwner));
        }

        /// <summary>All groups with the same graphics and the same pieces as this one, which is one of them.</summary>
        private int[] Twins(byte[] data, int header)
        {
            ReadGroup(data, header, _group, out int graphics, out int pieces);
            return Enumerable.Range(0, GroupCount).Where(g => ReadGroup(data, header, g, out int otherGraphics, out int otherPieces) && otherGraphics == graphics && otherPieces == pieces).ToArray();
        }

        private static bool Bounds(BattlerSlot slot, SpriteBounds cell) => SpriteBounds.Of(slot.Pieces, 8).Union(cell).Equals(cell);

        /// <summary>Graphics are shared all over the place, so everything is read back before anything is changed for real.</summary>
        private void Verify(Workspace work, List<BattlerSlot> before, Dictionary<int, IndexedImage> wanted, SpriteBounds cell, int[] twins)
        {
            var after = AllSlots(work.Data, work.Header).ToDictionary(s => s.Group << 8 | s.Index);
            var broken = new List<string>();
            foreach (var old in before)
            {
                bool ok = after.TryGetValue(old.Group << 8 | old.Index, out var now);
                bool isWanted = twins.Contains(old.Group) && wanted.ContainsKey(old.Index);
                if (ok && !isWanted && now.PiecesAddress == old.PiecesAddress && now.BlockAddresses.SequenceEqual(old.BlockAddresses) && old.IsUntouched(work.Data)) continue;
                if (ok && twins.Contains(old.Group) && wanted.TryGetValue(old.Index, out var picture))
                    ok = IsComplete(now) && Bounds(now, cell) && SpriteAssembly.Render(now.Pieces, now.Tiles, cell).Pixels.SequenceEqual(picture.Pixels);
                else if (ok) ok = !IsComplete(old) || SamePicture(old, now);
                if (!ok) broken.Add(old.Group == _group ? $"pose {old.Index:D2}" : $"{BattlerName(old.Group)} {old.Index:D2}");
            }
            // Lists have no length of their own, it follows from where the first pieces are.
            foreach (var slot in after.Values)
                if (!before.Any(s => s.Group == slot.Group && s.Index == slot.Index)) broken.Add($"{BattlerName(slot.Group)} {slot.Index:D2}");
            if (broken.Count > 0)
                throw new InvalidOperationException("Nothing was imported, because these poses would not look right afterwards: "
                    + string.Join(", ", broken.Take(8)) + (broken.Count > 8 ? " and more." : "."));
        }

        /// <summary>Tries the changes on a copy of the ROM.</summary>
        private sealed class Workspace : RomWorkspace
        {
            private bool IsShared(Func<BattlerSlot, bool> uses, Func<BattlerSlot, int> pointer, int[] own) =>
                AllSlots(Data, Header).Any(s => uses(s) && !own.Contains(pointer(s)));

            /// <param name="pointers">The poses which get the new pieces. Others keep the old ones.</param>
            /// <param name="groups">The battlers these belong to. Some battlers use the same list, so the pointers alone do not tell.</param>
            public void WritePieces(BattlerSlot slot, IReadOnlyList<SpritePiece> pieces, int[] pointers, int[] groups)
            {
                var bytes = PlacementStream.Write(pieces);
                var all = AllSlots(Data, Header);
                bool IsOwn(BattlerSlot s) => groups.Contains(s.Group) && pointers.Contains(s.PiecesPointer);
                if (bytes.Length <= slot.PiecesLength && all.All(s => s.PiecesAddress != slot.PiecesAddress || IsOwn(s)))
                {
                    Write(slot.PiecesAddress, bytes);
                    return;
                }

                // With expanded storage nothing is put into the original area, where free space may only look like it. There the whole list moves.
                if (!ExpandedStorage.IsEnabled(RomDocument.Current) && all.All(s => !pointers.Contains(s.PiecesPointer) || IsOwn(s)))
                {
                    var before = (byte[])Data.Clone();
                    int count = ReadSlots(Data, Header, slot.Group).Count();
                    // The end of a list is where its first pieces are, so those cannot go away.
                    if (MoveInBank(slot.PiecesPointer, bytes, pointers) && ReadSlots(Data, Header, slot.Group).Count() == count) return;
                    Buffer.BlockCopy(before, 0, Data, 0, before.Length);
                }
                MoveLists(slot, bytes, pointers, groups);
            }

            /// <summary>
            /// The pointers to the pieces have no bank, but the one to the list has. So the list goes to another bank with everything in it.
            /// Battlers which are not in the groups keep the old list.
            /// </summary>
            private void MoveLists(BattlerSlot slot, byte[] changed, int[] pointers, int[] groups)
            {
                var lists = groups.Where(g => ReadGroup(Data, Header, g, out _, out _))
                    .GroupBy(g => { ReadGroup(Data, Header, g, out _, out int pieces); return pieces; }).ToList();
                foreach (var list in lists)
                {
                    int count = CountPointers(Data, Header, list.Key);
                    if (count == 0) throw new InvalidOperationException($"The list with the assembly of pose {slot.Index:D2} cannot be read, so it was not moved.");

                    var content = new List<byte>();
                    var places = new Dictionary<int, int>();
                    var offsets = new int[count];
                    for (int i = 0; i < count; i++)
                    {
                        int pointer = list.Key + i * 2;
                        // The new pieces have a key which is not an address.
                        int address = pointers.Contains(pointer) ? -1 : list.Key & ~0x7FFF | U16(Data, Header + pointer) & 0x7FFF;
                        if (!places.TryGetValue(address, out offsets[i]))
                        {
                            places.Add(address, offsets[i] = count * 2 + content.Count);
                            int length = 0;
                            if (address >= 0 && PlacementStream.Read(Data, Header + address, out length) == null)
                                throw new InvalidOperationException($"The assembly of pose {i:D2} cannot be read, so the list was not moved.");
                            content.AddRange(address < 0 ? changed : Data.Skip(Header + address).Take(length));
                        }
                    }

                    int size = count * 2 + content.Count;
                    int target = Reserve("Assembly", list.Key, size);
                    if (target < 0) throw new InvalidOperationException($"The new assembly of pose {slot.Index:D2} does not fit in its place, and moving the list needs {size:N0} bytes of free space. "
                            + ExpandedStorage.Advice(RomDocument.Current));
                    int start = HexConvert.PcToSnes(target);
                    Write(target, offsets.SelectMany(o => HexConvert.WriteNumber(start + o & 0xFFFF, 2, Endian.Little)).Concat(content).ToArray());
                    foreach (int group in list) Write(GroupTable + group * 6 + 3, HexConvert.WriteNumber(start, 3, Endian.Little));
                    Release(list.Key, 0);
                }
            }

            public void WriteTiles(BattlerSlot slot, byte[] tiles, int[] pointers)
            {
                if (tiles.Length == slot.Tiles.Length && !slot.HasPatchCode && WriteBlocks(slot, tiles, pointers)) return;

                // As one block of its own. The old blocks stay, because other poses may use them.
                MoveGraphics("SpriteEditor.Battlers", slot.BlockAddresses[0], Lz77Rle.Compress(tiles), pointers, $"Pose {slot.Index:D2}");
            }

            private bool WriteBlocks(BattlerSlot slot, byte[] tiles, int[] pointers)
            {
                var writes = new List<KeyValuePair<int, byte[]>>();
                int position = 0;
                foreach (var block in slot.Blocks)
                {
                    var data = tiles.Skip(position).Take(block.Data.Length).ToArray();
                    position += block.Data.Length;
                    if (data.SequenceEqual(block.Data)) continue;
                    var packed = Lz77Rle.Compress(data);
                    int room = Room(block.Offset, block.CompressedLength);
                    if (packed.Length > room) return false;
                    if (IsShared(s => s.BlockAddresses.Contains(block.Offset), s => s.GraphicsPointer, pointers)) return false;
                    Array.Resize(ref packed, room);
                    writes.Add(new KeyValuePair<int, byte[]>(block.Offset, packed));
                }
                foreach (var write in writes) Write(write.Key, write.Value);
                return true;
            }
        }

        #endregion
    }
}
