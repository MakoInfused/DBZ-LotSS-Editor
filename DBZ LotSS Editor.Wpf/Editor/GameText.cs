using System;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>What is known about how the game draws its messages.</summary>
    internal static class GameText
    {
        private static int PortraitPointers => GameLayout.Get("Portraits.Pointers");
        private static int PortraitPalettes => GameLayout.Get("Portraits.Palettes");
        private static int PortraitPaletteBank => GameLayout.Get("Portraits.PaletteBank");
        private static int PortraitHalves => GameLayout.Get("Portraits.Halves");

        /// <summary>All battlers, followed by all items.</summary>
        public static int PortraitCount => DefinitionCatalog.Find("Battlers").Items.Count + DefinitionCatalog.Find("Items").Items.Count;

        /// <summary>The window of the dialogues, as it is in this ROM.</summary>
        public static MessageStyle Dialogue(RomDocument rom) => Window(rom, "Dialogue", ReadPortrait);

        /// <summary>The window below the item list.</summary>
        public static MessageStyle Description(RomDocument rom) => Window(rom, "Description", null);

        private static MessageStyle Window(RomDocument rom, string name, Func<RomDocument, int, MessagePortrait> portrait)
        {
            // Every window has a width, a height, and a position in the tile map. The first character has a position there too.
            var window = rom.Read(rom.HeaderSize + GameLayout.Get("Messages.Windows") + GameLayout.Get($"Messages.{name}Window") * 4, 4);
            int corner = (window[2] | window[3] << 8) / 2;
            int text = (int)HexConvert.ReadNumber(rom.Read(rom.HeaderSize + GameLayout.Get("Messages.TextPositions") + GameLayout.Get($"Messages.{name}Text") * 2, 2), Endian.Little) / 2;
            int left = text % MapWidth - corner % MapWidth, top = text / MapWidth - corner / MapWidth;
            bool valid = window[0] >= 3 && window[0] <= MapWidth && window[1] >= 3 && window[1] <= MapWidth && left > 0 && left < window[0] && top > 0 && top < window[1];
            return new MessageStyle
            {
                Font = ReadFont,
                FontPalette = GameLayout.Get("Messages.FontPalette"),
                BorderPalette = GameLayout.Get("Messages.BorderPalette"),
                Border = new[] { "TopLeft", "Top", "TopRight", "Left", "Right", "BottomLeft", "Bottom", "BottomRight" }.Select(part => GameLayout.Get("Messages.Border" + part)).ToArray(),
                Blank = GameLayout.Get("Messages.BlankTile"),
                // A whole screen when there is something else at these addresses.
                Width = valid ? window[0] : MapWidth,
                Height = valid ? window[1] : 28,
                TextLeft = valid ? left : 1,
                TextTop = valid ? top : 1,
                Portrait = portrait
            };
        }

        private const int MapWidth = 32;

        public const string PreviewRemark = "Drawn like the game does, with the font, colors, window and portraits of your ROM.";

        private static int Font => GameLayout.Get("Messages.Font");
        private const int FontTiles = 0x180;

        // The English translation lets the game unpack its Japanese font, and then copies its own over it:
        // $00:C704 jumps to $00:F400, which calls $10:A000, and that has LDA.L font,X / TXY / STA.B [$86],Y / INX / CPX.W #length.
        private static int FontPatchJump => GameLayout.Get("Messages.FontPatchJump");
        private static int FontPatchCopy => GameLayout.Get("Messages.FontPatchCopy");

        /// <summary>Headerless offset of the uncompressed font of the translation, or null when the game uses the original font.</summary>
        public static int? FindEnglishFont(RomDocument rom)
        {
            int header = rom.HeaderSize;
            if (!rom.CanRead(header + FontPatchCopy, 11) || rom.Data[header + FontPatchJump] != 0x4C) return null;
            var code = rom.Read(header + FontPatchCopy, 11);
            if (code[0] != 0xBF || code[4] != 0x9B || code[5] != 0x97 || code[8] != 0xE0) return null;
            return HexConvert.SnesToPc((int)HexConvert.ReadNumber(code.Skip(1).Take(3).ToArray(), Endian.Little));
        }

        /// <summary>
        /// True when the code which copies the English font is in this range. The patch put it into the graphics of a pose,
        /// and without it no text could be read anymore.
        /// </summary>
        public static bool HasPatchCode(RomDocument rom, int address, int length) =>
            address < FontPatchCopy + 16 && address + length > FontPatchCopy - 0x1C && FindEnglishFont(rom).HasValue;

        private static byte[] ReadFont(RomDocument rom)
        {
            int length = FontTiles * 16;
            // The list decides. Without an entry there, use what the game would.
            var entry = (DefinitionCatalog.Get("SpriteEditor.System") as DefinitionFile<SpriteItem>)?.List.FirstOrDefault(i => i.TextFont == true);
            int? english = entry == null ? FindEnglishFont(rom) : null;
            int address = rom.HeaderSize + (entry?.Address ?? english ?? Font);
            bool compressed = entry == null ? !english.HasValue : entry.Compressed != false;
            if (!rom.CanRead(address, 2)) return new byte[0];
            return compressed
                ? Lz77Rle.Decompress(rom.Data, address, length, true).SelectMany(b => b.Data).ToArray()
                : rom.Read(address, Math.Min(length, rom.Length - address));
        }

        /// <summary>Follows the tables which the game uses for the portrait codes.</summary>
        public static MessagePortrait ReadPortrait(RomDocument rom, int number)
        {
            if (number >= PortraitCount) return null;
            int header = rom.HeaderSize;
            int address = HexConvert.SnesToPc((int)HexConvert.ReadNumber(rom.Read(header + PortraitPointers + number * 3, 3), Endian.Little));
            int palette = PortraitPaletteBank + (int)HexConvert.ReadNumber(rom.Read(header + PortraitPalettes + number * 2, 2), Endian.Little);
            bool second = (rom.Read(header + PortraitHalves + number / 8, 1)[0] >> number % 8 & 1) != 0;
            if (!rom.CanRead(header + address, 2)) return null;
            var block = Lz77Rle.Decompress(rom.Data, header + address, 1024, true).FirstOrDefault();
            if (block == null) return null;
            return new MessagePortrait
            {
                Image = PortraitPoses.Assemble(block.Data, second),
                Palette = ReadPalette(rom, palette)
            };
        }

        /// <summary>Reads 16 colors. Address 0 stands for shades of grey.</summary>
        public static Rgb[] ReadPalette(RomDocument rom, int address) => Enumerable.Range(0, 16).Select(i =>
            address == 0 || !rom.CanRead(rom.HeaderSize + address + i * 2, 2) ? new Rgb((byte)(i * 17), (byte)(i * 17), (byte)(i * 17))
                : Rgb.FromSnes((ushort)HexConvert.ReadNumber(rom.Read(rom.HeaderSize + address + i * 2, 2), Endian.Little))).ToArray();
    }
}
