using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// The colors on the maps. There are eight palettes. The first four belong to the map. The others belong to the playable character
    /// who leads the party, but other characters use them too: each has a copy of its own.
    /// </summary>
    internal static class CharacterPalettes
    {
        public const string List = "PaletteEditor.Characters";
        private const int FirstPlayerRow = 4, Colors = 16, Size = Colors * 2;

        private static int At(string name) => GameLayout.Get("MapCharacters." + name);
        private static int PlayerSets => At("PlayerSets");
        public static DefinitionFile<PlayerPaletteItem> Players => (DefinitionFile<PlayerPaletteItem>)DefinitionCatalog.Get("PaletteEditor.Players");
        private static DefinitionFile<SpriteItem> File => (DefinitionFile<SpriteItem>)DefinitionCatalog.Get("SpriteEditor.Characters");

        public static int Address(byte[] data, int header, int set, int row)
        {
            int at = header + At("SetPalettes") + set * 3;
            return (at + 2 < data.Length ? HexConvert.SnesToPc(data[at + 2] << 16 | CharacterSheets.U16(data, at)) : 0) + row * Size;
        }

        private static int SheetOf(byte[] data, int header, SpriteItem item) =>
            Enumerable.Range(0, CharacterSheets.Count).Cast<int?>().FirstOrDefault(i => CharacterSheets.Address(data, header, i.Value) == item.Address) ?? -1;

        /// <summary>The sets of the playable characters with an entry: one for each of them, but all for the aura.</summary>
        private static List<int> PlayerSetsWith(byte[] data, int header, SpriteItem item)
        {
            int sheet = SheetOf(data, header, item);
            return Enumerable.Range(0, PlayerSets).Where(s => CharacterSheets.Set(data, header, s).Contains(sheet)).ToList();
        }

        /// <summary>The set of the playable character, or -1.</summary>
        private static int PlayerOf(byte[] data, int header, SpriteItem item)
        {
            var sets = PlayerSetsWith(data, header, item);
            return sets.Count == 1 ? sets[0] : -1;
        }

        private static List<int> SetsWith(byte[] data, int header, int sheet) =>
            Enumerable.Range(PlayerSets, At("SetCount") - PlayerSets).Where(s => CharacterSheets.Set(data, header, s).Contains(sheet)).ToList();

        /// <summary>All copies of a palette of an entry.</summary>
        public static List<int> Addresses(byte[] data, int header, SpriteItem item, int row)
        {
            int player = PlayerOf(data, header, item);
            var sets = player >= 0 ? new List<int> { player }
                : row >= FirstPlayerRow ? Enumerable.Range(0, PlayerSets).ToList() : SetsWith(data, header, SheetOf(data, header, item));
            return sets.Select(s => Address(data, header, s, row)).Distinct().ToList();
        }

        /// <summary>The frames of an entry with the palettes of their pieces.</summary>
        private static IEnumerable<KeyValuePair<int, int>> Frames(byte[] data, int header, SpriteItem item) =>
            (item.Frames ?? new List<FrameList>()).SelectMany(l => Enumerable.Range(0, l.Count).Select(i => HexConvert.ToInt(l.Offset) + i * 2))
                .Select(p => CharacterPoses.FrameAddress(data, header, p)).Distinct()
                .Select(a => new KeyValuePair<int, int>(a, CharacterPoses.ReadPieces(data, header, a, out _, out _)?[0].Attributes >> 1 & 7 ?? -1)).Where(f => f.Value >= 0);

        private static bool IsAura(byte[] data, int header, SpriteItem item) => PlayerSetsWith(data, header, item).Count > 1;

        public static PosePalette Find(SpriteItem item, int row)
        {
            var rom = RomDocument.Current;
            byte[] data = rom.Data;
            int header = rom.HeaderSize, player = PlayerOf(data, header, item);
            var addresses = Addresses(data, header, item, row);
            if (addresses.Count == 0) return null;
            var others = File.List.Where(i => i != item && Frames(data, header, i).Select(f => f.Value).Distinct().Any(r => Addresses(data, header, i, r).Intersect(addresses).Any())).ToList();
            var entry = player < 0 ? null : Players.List.FirstOrDefault(p => p.OwnPalette != null && AddressOf(p.Offset) == addresses[0]);
            var aura = others.FirstOrDefault(i => IsAura(data, header, i));
            return new PosePalette(List, At("PaletteBank"), addresses, others.Select(o => o.Name))
            {
                Users = Enumerable.Range(0, File.List.Count).Where(i => others.Contains(File.List[i])).ToList(),
                When = player >= 0 ? $"while {item.Name} leads the party" : null,
                Keep = aura == null ? new int[0] : ColorsOf(aura, row),
                Own = entry != null && CanHaveOwn(entry) && !HasOwn(entry) ? new OwnPalette
                {
                    Text = $"Give {item.Name} his own palette",
                    Hint = "Then the others keep their colors. It can be switched off again under Palettes, Players.",
                    Create = () => { SetOwn(entry, true, item); return new[] { AddressOf(entry.OwnPalette.Offset) }; }
                } : null
            };
        }

        private static IReadOnlyList<int> ColorsOf(SpriteItem item, int row) =>
            new CharacterPoses(File, item, false).Poses.Where(p => (p.Pieces[0].Attributes >> 1 & 7) == row).SelectMany(p => p.Render(p.Bounds).Pixels).Where(p => p != 0).Select(p => (int)p).Distinct().ToList();

        /// <summary>The palette for the preview. The lists of the editor may have another copy of it, or the one from before a change.</summary>
        public static string Preview(SpriteItem item, string stored)
        {
            var rom = RomDocument.Current;
            if (item == null || !rom.IsOpen) return stored;
            byte[] data = rom.Data;
            int header = rom.HeaderSize;
            var rows = Frames(data, header, item).Select(f => f.Value).Distinct().ToList();
            if (rows.Count == 0) return stored;
            int address = HexConvert.ToInt(stored), start = Address(data, header, 0, 0);
            if (address != 0) address = At("PaletteBank") | address & 0xFFFF;
            int row = address >= start ? RowOf(address) : -1;
            var entry = Players.List.FirstOrDefault(p => p.OwnPalette != null && AddressOf(p.Offset) == address && SpriteOf(p) == item);
            if (entry != null && HasOwn(entry)) row = RowOf(AddressOf(entry.OwnPalette.Offset));
            // Any other palette was chosen by the user.
            if (address != 0 && !rows.Contains(row) || row >= 0 && row < FirstPlayerRow) return stored;
            var found = Addresses(data, header, item, rows.Contains(row) ? row : rows[0]);
            return found.Count == 0 ? stored : HexConvert.ToAddress(found[0]);
        }

        #region The list of the playable characters

        /// <summary>The addresses in the lists are without their bank.</summary>
        private static int AddressOf(string offset) => At("PaletteBank") | HexConvert.ToInt(offset) & 0xFFFF;

        // Every set starts at a new page.
        private static int RowOf(int address) => (address & 0xFF) / Size;

        private static int SetOf(int address)
        {
            var rom = RomDocument.Current;
            return Enumerable.Range(0, PlayerSets).Cast<int?>().FirstOrDefault(s => Address(rom.Data, rom.HeaderSize, s.Value, RowOf(address)) == address) ?? -1;
        }

        /// <summary>The character who leads the party while the game uses the palette, or null.</summary>
        private static SpriteItem SpriteOf(PlayerPaletteItem player)
        {
            var rom = RomDocument.Current;
            int set = SetOf(AddressOf(player.Offset));
            return set < 0 ? null : File.List.FirstOrDefault(i => PlayerOf(rom.Data, rom.HeaderSize, i) == set);
        }

        /// <summary>Returns null when the address is not one of the palettes of the playable characters.</summary>
        public static PosePalette Find(PlayerPaletteItem player)
        {
            var item = SpriteOf(player);
            int address = CurrentAddress(player);
            if (item == null) return null;
            int row = RowOf(address);
            var palette = Find(item, row);
            var rom = RomDocument.Current;
            // The list can have palettes which the character himself does not use, such as the one of the aura.
            if (palette == null || Frames(rom.Data, rom.HeaderSize, item).Any(f => f.Value == row)) return palette;
            return new PosePalette(List, At("PaletteBank"), address, palette.Others) { Users = palette.Users, When = palette.When };
        }

        public static int CurrentAddress(PlayerPaletteItem player) => AddressOf(HasOwn(player) ? player.OwnPalette.Offset : player.Offset);

        public static bool CanHaveOwn(PlayerPaletteItem player)
        {
            if (player.OwnPalette == null || SpriteOf(player) == null) return false;
            return SetOf(AddressOf(player.OwnPalette.Offset)) == SetOf(AddressOf(player.Offset));
        }

        /// <summary>
        /// The playable character shares his palette with many others. The one in the list is used by very few, which then get one of the palettes
        /// of their maps instead.
        /// </summary>
        public static bool HasOwn(PlayerPaletteItem player) => CanHaveOwn(player) && HasOwn(player, SpriteOf(player));

        private static bool HasOwn(PlayerPaletteItem player, SpriteItem item)
        {
            var rom = RomDocument.Current;
            return Frames(rom.Data, rom.HeaderSize, item).Select(f => (int?)f.Value).FirstOrDefault() == RowOf(AddressOf(player.OwnPalette.Offset));
        }

        private static byte[] Read(RomWorkspace work, int address) => work.Data.Skip(work.Header + address).Take(Size).ToArray();

        /// <param name="item">The sprite. Its address is not up to date while its graphics are moved in the same step.</param>
        public static void SetOwn(PlayerPaletteItem player, bool own, SpriteItem item = null)
        {
            item = item ?? SpriteOf(player);
            if (item == null || player.OwnPalette == null || own == HasOwn(player, item)) return;
            var work = new RomWorkspace();
            int sharedPalette = AddressOf(player.Offset), ownPalette = AddressOf(player.OwnPalette.Offset), copy = AddressOf(player.OwnPalette.SharedCopy);
            int shared = RowOf(sharedPalette), free = RowOf(ownPalette);

            if (own)
            {
                MoveOthers(work, player.OwnPalette, free, true, Read(work, ownPalette));
                work.Write(ownPalette, Read(work, sharedPalette));
                // The new colors of the character may have been stored for everyone before.
                work.Write(sharedPalette, Read(work, copy));
            }
            else work.Write(ownPalette, MoveOthers(work, player.OwnPalette, free, false, null) ?? Read(work, copy + ownPalette - sharedPalette));
            ChangeRow(work, item, own ? shared : free, own ? free : shared);
            work.Commit(new ChangeSource(own ? $"Own palette for {item.Name}" : $"Shared palette for {item.Name}", "Player Palettes"));
        }

        /// <summary>Moves the others away from the palette, or back to it. Then the colors which they had are returned.</summary>
        private static byte[] MoveOthers(RomWorkspace work, OwnPaletteItem own, int free, bool away, byte[] colors)
        {
            byte[] found = null;
            int sceneSet = HexConvert.ToInt(own.SceneSet), scenePalettes = HexConvert.ToInt(own.ScenePalettes), sceneLoad = HexConvert.ToInt(own.SceneLoad);
            foreach (var moved in own.Moved ?? new List<MovedPalette>())
            {
                int sheet = HexConvert.ToInt(moved.Sheet), row = HexConvert.ToInt(moved.Row);
                var item = File.List.FirstOrDefault(i => i.Address == CharacterSheets.Address(work.Data, work.Header, sheet));
                if (item == null) continue;
                bool isInScene = sceneLoad != 0 && CharacterSheets.Set(work.Data, work.Header, sceneSet).Contains(sheet);
                var palettes = SetsWith(work.Data, work.Header, sheet).Concat(isInScene ? new[] { scenePalettes } : new int[0])
                    .Select(s => Address(work.Data, work.Header, s, row)).Distinct().ToList();
                // Something else is there in a changed ROM, so it stays as it is.
                if (away && palettes.Any(p => Read(work, p).Any(b => b != 0) && !Read(work, p).SequenceEqual(colors))) continue;
                if (!away && Frames(work.Data, work.Header, item).All(f => f.Value != row)) continue;

                if (!away) found = found ?? Read(work, palettes[0]);
                foreach (int palette in palettes) work.Write(palette, away ? colors : new byte[Size]);
                ChangeRow(work, item, away ? free : row, away ? row : free);
                if (!isInScene) continue;
                // One scene loads this palette by itself.
                if (CharacterSheets.U16(work.Data, work.Header + sceneLoad) == (away ? free : row) * Size)
                    work.Write(sceneLoad, HexConvert.WriteNumber((away ? row : free) * Size, 2, Endian.Little));
            }
            return found;
        }

        /// <summary>Changes the palette of all frames of an entry which have the old one.</summary>
        private static void ChangeRow(RomWorkspace work, SpriteItem item, int from, int to)
        {
            foreach (var frame in Frames(work.Data, work.Header, item).Where(f => f.Value == from).ToList())
            {
                // The frame before can have moved all of them.
                int place = CharacterPoses.Locate(work.Data, work.Header, frame.Key);
                CharacterPoses.ReadPieces(work.Data, work.Header, place, out int length, out _);
                var bytes = work.Data.Skip(work.Header + place).Take(length).ToArray();
                for (int at = 3; at < length; at += 4) bytes[at] = (byte)(bytes[at] & ~0x0E | to << 1);

                // Another entry can have the same frame, which has to stay.
                var pointers = CharacterPoses.Pointers(work.Data, work.Header, place);
                var mine = pointers.Where(p => CharacterPoses.Contains(item, p)).ToArray();
                bool isShared = pointers.Any(p => File.List.Any(i => i != item && CharacterPoses.Contains(i, p)));
                int same = CharacterPoses.FramePointers().Where(p => File.List.Any(i => i != item && CharacterPoses.Contains(i, p)))
                    .Select(p => CharacterPoses.FrameAddress(work.Data, work.Header, p)).FirstOrDefault(a => work.Data.Skip(work.Header + a).Take(length).SequenceEqual(bytes));
                if (same > 0 && mine.Length == pointers.Length)
                {
                    // Back to the frame which was shared before.
                    foreach (int pointer in mine) PieceBanks.Point(work, PieceBanks.Characters, pointer, same);
                    work.Write(place, Enumerable.Repeat(work.Data[work.Header + place + length], length).ToArray());
                }
                else if (!isShared) work.Write(place, bytes);
                else CharacterPoses.StoreFrame(work, null, bytes, mine);
            }
        }

        #endregion
    }
}
