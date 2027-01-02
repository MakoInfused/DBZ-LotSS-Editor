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

        /// <summary>All battlers of the original game, followed by all items.</summary>
        public static int PortraitCount => NewBattler.First + NewItem.First + DefinitionCatalog.Find("OtherPortraits").Items.Count;

        /// <summary>The window of the dialogues, as it is in this ROM.</summary>
        public static MessageStyle Dialogue(RomDocument rom) => Window(rom, "Dialogue", ReadPortrait, NarrowTextKinds.Dialogues);

        /// <summary>The usual window for a kind of text: the one of the dialogues, below the item list, of the messages in battles, or at the bottom of a map.</summary>
        public static MessageStyle Find(RomDocument rom, NarrowTextKinds kind) => kind == NarrowTextKinds.Dialogues ? Dialogue(rom)
            : Window(rom, kind == NarrowTextKinds.Battles || kind == NarrowTextKinds.Story ? kind.ToString() : "Description", kind == NarrowTextKinds.Battles ? ReadPortrait : (Func<RomDocument, int, MessagePortrait>)null, kind);

        private static MessageStyle Window(RomDocument rom, string name, Func<RomDocument, int, MessagePortrait> portrait, NarrowTextKinds kind)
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
                Letters = r => NarrowTexts.FindLetters(kind),
                Portrait = portrait,
                HasSides = kind == NarrowTextKinds.Battles,
                PortraitTop = kind == NarrowTextKinds.Battles ? 1 : 2
            };
        }

        private const int MapWidth = 32;

        public const string PreviewRemark = "Drawn like the game does, with the font, colors, window and portraits of your ROM.";

        private static int Font => GameLayout.Get("Messages.Font");
        private const int FontTiles = 0x180;

        /// <summary>Without compression.</summary>
        public const int FontLength = FontTiles * 16;

        // The English translation lets the game unpack its Japanese font, and then copies its own over it:
        // $00:C704 jumps to $00:F400, which calls $10:A000, and that has LDA.L font,X / TXY / STA.B [$86],Y / INX / CPX.W #length.
        private static int FontPatchJump => GameLayout.Get("Messages.FontPatchJump");
        private static int FontPatchCopy => GameLayout.Get("Messages.FontPatchCopy");

        /// <summary>Headerless offset of the uncompressed font of the translation, or null when the game uses the original font.</summary>
        public static int? FindEnglishFont(RomDocument rom) => SystemGraphics.IsCopyOff(rom) ? null : FindPatchFont(rom);

        /// <summary>What the translation would copy, also when that is turned off. Null when the ROM does not have its code.</summary>
        public static int? FindPatchFont(RomDocument rom)
        {
            int header = rom.HeaderSize;
            if (!rom.CanRead(header + FontPatchCopy, 11) || rom.Data[header + FontPatchJump] != 0x4C) return null;
            var code = rom.Read(header + FontPatchCopy, 11);
            if (code[0] != 0xBF || code[4] != 0x9B || code[5] != 0x97 || code[8] != 0xE0) return null;
            return GameAddress.ToOffset((int)HexConvert.ReadNumber(code.Skip(1).Take(3).ToArray(), Endian.Little));
        }

        /// <summary>
        /// True when the code which copies the English font is in this range. The patch put it into the graphics of a pose,
        /// and without it no text could be read anymore.
        /// </summary>
        public static bool HasPatchCode(RomDocument rom, int address, int length) =>
            address < FontPatchCopy + 16 && address + length > FontPatchCopy - 0x1C && FindPatchFont(rom).HasValue;

        public static int FindFont(RomDocument rom, out bool compressed)
        {
            // What the game does. For ROMs with other code, an entry of the list can say that it is the font.
            bool isKnown = FindPatchFont(rom).HasValue;
            var entry = isKnown ? null : (DefinitionCatalog.Get("SpriteEditor.System") as DefinitionFile<SpriteItem>)?.List.FirstOrDefault(i => i.TextFont == true);
            int? english = entry == null ? FindEnglishFont(rom) : null;
            compressed = entry == null ? !english.HasValue : entry.Compressed != false;
            return rom.HeaderSize + (entry?.Address ?? english ?? Font);
        }

        /// <summary>The tiles of the menu: the font, the borders and the cards.</summary>
        public static byte[] ReadFont(RomDocument rom)
        {
            int length = FontLength, address = FindFont(rom, out bool compressed);
            if (!rom.CanRead(address, 2)) return new byte[0];
            return compressed
                ? Lz77Rle.Decompress(rom.Data, address, length, true).SelectMany(b => b.Data).ToArray()
                : rom.Read(address, Math.Min(length, rom.Length - address));
        }

        /// <summary>Saves changed tiles of the menu. Throws <see cref="InvalidOperationException"/> when there is no room for them.</summary>
        public static void WriteFont(IChangeSource source, byte[] tiles)
        {
            var rom = RomDocument.Current;
            int address = FindFont(rom, out bool compressed);
            if (!compressed)
            {
                rom.Write(source, address, tiles);
                return;
            }
            var packed = Lz77Rle.Compress(tiles);
            int room = CharacterSheets.Block(rom.Data, rom.HeaderSize, address - rom.HeaderSize)?.CompressedLength ?? 0;
            // Behind the block is some space which nothing uses.
            while (rom.CanRead(address + room, 1) && rom.Data[address + room] == 0xFF) room++;
            if (packed.Length > room)
                throw new InvalidOperationException($"The menu graphics are compressed, and with this picture they need {packed.Length:N0} bytes. There is only room for {room:N0}. Pictures with larger areas of one color need less.");
            rom.Write(source, address, packed);
        }

        /// <summary>Follows the tables which the game uses for the portrait codes.</summary>
        public static MessagePortrait ReadPortrait(RomDocument rom, int number)
        {
            if (number >= PortraitCount) return null;
            int header = rom.HeaderSize;
            int address = GameAddress.ToOffset((int)HexConvert.ReadNumber(rom.Read(header + PortraitPointers + number * 3, 3), Endian.Little));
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
