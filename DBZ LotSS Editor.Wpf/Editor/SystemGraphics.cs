using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media.Imaging;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// Which entry of the system sprites the game uses for its menus: the font, the borders, the cards and the icons. The game unpacks its own graphics, and
    /// the English translation copies others over them. A byte of that copy turns it off, and it has the address of what it copies.
    /// </summary>
    internal static class SystemGraphics
    {
        public const string List = "SpriteEditor.System";
        private const byte Always = 0x80, WhenDifferent = 0xD0;
        private static int Switch => GameLayout.Get("Messages.FontPatchSwitch");
        private static int Pointer => GameLayout.Get("Messages.FontPatchCopy") + 1;

        /// <summary>False when the ROM does not have the copy, so there is only one set of graphics.</summary>
        public static bool CanChoose => RomDocument.Current.IsOpen && GameText.FindPatchFont(RomDocument.Current) != null && IsKnown(RomDocument.Current);

        private static bool IsKnown(RomDocument rom) => rom.Data[rom.HeaderSize + Switch] is byte code && (code == Always || code == WhenDifferent);

        /// <summary>True when the translation has its copy, but does not use it.</summary>
        public static bool IsCopyOff(RomDocument rom) => rom.CanRead(rom.HeaderSize + Switch, 1) && rom.Data[rom.HeaderSize + Switch] == Always;

        /// <summary>The graphics of the original game have Japanese characters where the letters of narrow texts are drawn.</summary>
        public static bool HasRoomForLetters => !RomDocument.Current.IsOpen || !IsOriginal(Selected);

        private static bool IsOriginal(SourceItem item) => item?.Address == GameLayout.Get("Messages.Font");

        /// <summary>The entry which the game uses now. Null when it is not in the list.</summary>
        public static SourceItem Selected
        {
            get
            {
                var rom = RomDocument.Current;
                if (!rom.IsOpen) return null;
                int address = GameText.FindFont(rom, out _) - rom.HeaderSize;
                return DefinitionCatalog.Find(List).Items.FirstOrDefault(i => i.Address == address);
            }
        }

        /// <summary>The original graphics, and everything which the copy can read: without compression, and in one bank.</summary>
        public static IEnumerable<SourceItem> Items
        {
            get
            {
                var file = (DefinitionFile<SpriteItem>)DefinitionCatalog.Get(List);
                return file.Items.Where(i => i.Address is int address && (IsOriginal(i)
                    || (file.ItemAt(i.Index) as SpriteItem)?.Compressed == false && address % GameTables.BankSize + GameText.FontLength <= GameTables.BankSize));
            }
        }

        /// <summary>The characters of the font as the game has them now, 32 in a row.</summary>
        public static BitmapSource Draw()
        {
            const int Tiles = 256, Half = TileCodec.SheetWidth;
            var rom = RomDocument.Current;
            var font = rom.IsOpen ? GameText.ReadFont(rom) : new byte[0];
            if (font.Length < Tiles * 16) return null;
            var sheet = TileCodec.Decode(font.Take(Tiles * 16).ToArray(), Half, TileEncoding.Planar2Bpp);
            var image = new IndexedImage(Half * 2, Half / 2);
            for (int row = 0; row < Half / 8; row++) sheet.CopyTo(image, 0, row * 8, Half, 8, row % 2 * Half, row / 2 * 8);
            return ImageFile.ToBitmap(image, GameText.ReadPalette(rom, GameLayout.Get("Messages.FontPalette")));
        }

        public static void Set(IChangeSource source, SourceItem item)
        {
            if (!CanChoose) throw new InvalidOperationException("This ROM does not have the code of the English translation which copies other graphics over the original ones, so there is nothing to choose.");
            RomDocument.Current.Group(source, rom =>
            {
                if (IsOriginal(item))
                {
                    var power = BattlePowerOptions.Read();
                    if (power.IsNarrow)
                    {
                        power.IsNarrow = false;
                        power.Write(source);
                    }
                    if (NarrowTexts.Read() != NarrowTextKinds.None) NarrowTexts.Write(source, NarrowTextKinds.None);
                    rom.Write(source, rom.HeaderSize + Switch, new[] { Always });
                    return;
                }
                rom.Write(source, rom.HeaderSize + Pointer, HexConvert.WriteNumber(GameAddress.FromOffset(item.Address.Value), 3, Endian.Little));
                rom.Write(source, rom.HeaderSize + Switch, new[] { WhenDifferent });
                NarrowTexts.Refresh();
            });
        }
    }
}
