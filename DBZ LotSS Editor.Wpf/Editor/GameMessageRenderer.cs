using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>A portrait to show next to a message.</summary>
    internal sealed class MessagePortrait
    {
        public IndexedImage Image { get; set; }
        public Rgb[] Palette { get; set; }
    }

    /// <summary>Where the game keeps what its message window is made of, and how the window is laid out. Sizes are in tiles.</summary>
    internal sealed class MessageStyle
    {
        /// <summary>Returns 2bpp tiles. The code of a character is the number of its tile.</summary>
        public Func<RomDocument, byte[]> Font { get; set; }
        public int FontPalette { get; set; }
        public int BorderPalette { get; set; }

        /// <summary>Top left, top, top right, left, right, bottom left, bottom, bottom right.</summary>
        public int[] Border { get; set; } = new int[8];

        /// <summary>The tile the window is filled with.</summary>
        public int Blank { get; set; } = 0x01;

        // Size of the window including its border.
        public int Width { get; set; }
        public int Height { get; set; }

        /// <summary>Position of the first character in the window.</summary>
        public int TextLeft { get; set; }
        public int TextTop { get; set; } = 2;
        public int LineSpacing { get; set; } = 2;

        /// <summary>Position of the portrait in the window.</summary>
        public int PortraitLeft { get; set; } = 2;
        public int PortraitTop { get; set; } = 2;

        /// <summary>Finds a portrait in the ROM. May return null, and is null itself for windows without portraits.</summary>
        public Func<RomDocument, int, MessagePortrait> Portrait { get; set; }

        public int Columns => Width - 1 - TextLeft;
        public int Lines => (Height - 1 - TextTop + LineSpacing - 1) / LineSpacing;
    }

    /// <summary>A tile, and the mark which some Japanese characters have above them.</summary>
    internal struct MessageTile
    {
        public int Tile;
        public int Mark;
    }

    internal sealed class GameMessagePage : MessagePage
    {
        public List<List<MessageTile>> Lines { get; } = new List<List<MessageTile>> { new List<MessageTile>() };
        public int? Portrait { get; set; }

        /// <summary>Codes which could not be drawn.</summary>
        public List<int> Unknown { get; } = new List<int>();
    }

    /// <summary>Draws the messages of the game with the graphics of the ROM, following the routine at $01:CFB4.</summary>
    internal sealed class GameMessageRenderer : MessageRenderer
    {
        private const int Tile = 8;

        private const int LineBreak = 0xFF;

        /// <summary>Waits for a button and clears the window. The byte after it is skipped.</summary>
        private const int PageBreak = 0xFE;
        private const int Close = 0xFD;

        /// <summary>Followed by the number of a portrait.</summary>
        private const int PortraitPrefix = 0xF4;

        // Shown in the place of names and numbers, which are only known while playing.
        private const int FirstInsert = 0xF6;
        private const int LastInsert = 0xFB;

        private readonly Func<RomDocument, MessageStyle> _findStyle;
        private MessageStyle _style;

        /// <param name="style">Reads the layout of the window from the ROM.</param>
        public GameMessageRenderer(Func<RomDocument, MessageStyle> style) => _findStyle = style;

        /// <summary>Splits text into what is shown at once.</summary>
        public override IReadOnlyList<MessagePage> Parse(byte[] text)
        {
            _style = _findStyle(RomDocument.Current);
            var pages = new List<GameMessagePage> { new GameMessagePage() };
            for (int i = 0; i < text.Length; i++)
            {
                var page = pages[pages.Count - 1];
                int code = text[i];
                if (code == LineBreak) page.Lines.Add(new List<MessageTile>());
                else if (code == PageBreak)
                {
                    pages.Add(page = new GameMessagePage { Portrait = page.Portrait });
                    i++;
                    // Nearly all texts have a line break there, so nothing is lost.
                    if (i < text.Length && text[i] != LineBreak)
                        page.Notes.Add("The game skips the first code after <NEW PAGE>"
                            + (text[i] == PortraitPrefix ? ". Here that is half of a portrait, and the other half is shown as a wrong character" : ", so it is missing here")
                            + ". Put a line break right after <NEW PAGE>. It is not shown.");
                }
                // A closed window comes back without the portrait.
                else if (code == Close) pages.Add(new GameMessagePage());
                else if (code == PortraitPrefix && i + 1 < text.Length) page.Portrait = text[++i];
                else if (code >= FirstInsert && code <= LastInsert || code >= 0xE0 && code <= 0xE7) page.Unknown.Add(code);
                else page.Lines[page.Lines.Count - 1].Add(FindTile(code));
            }
            // Text usually ends with a page break or by closing the window.
            pages.RemoveAll(p => p.Lines.All(l => l.Count == 0));
            foreach (var page in pages)
            {
                int wide = page.Lines.Max(l => l.Count) - _style.Columns, extra = LastLine(page) + 1 - _style.Lines;
                if (wide > 0) page.Notes.Add($"A line is {wide} character{(wide == 1 ? "" : "s")} too long for the window, which has room for {_style.Columns}.");
                if (extra > 0) page.Notes.Add($"There {(extra == 1 ? "is 1 line" : $"are {extra} lines")} too many, the window has room for {_style.Lines}.");
                if (page.Unknown.Count > 0)
                    page.Notes.Add("Not drawn: " + string.Join(", ", page.Unknown.Distinct().Select(c => "$" + c.ToString("X2"))) + ", which the game replaces with a name, word or number.");
            }
            return pages;
        }

        private static int LastLine(GameMessagePage page) => page.Lines.FindLastIndex(l => l.Count > 0);

        // Most codes are the number of a tile. These are the exceptions.
        private static MessageTile FindTile(int code)
        {
            const int marks = 0x40, circle = 0x41;
            if (code == 0xFC) return new MessageTile { Tile = 0x132 };
            if (code >= 0xC8 && code <= 0xCA) return new MessageTile { Tile = 0x10C + code - 0xC8 };
            if (code == 0xCB || code == 0xCC) return new MessageTile { Tile = 0x150 + code - 0xCB };
            if (code < 0xA0 || code >= 0xE0) return new MessageTile { Tile = code };
            if (code < 0xB9) return new MessageTile { Tile = code - 0x97 };
            if (code < 0xD2) return new MessageTile { Tile = code - 0x70, Mark = marks };
            if (code < 0xD7) return new MessageTile { Tile = code - 0xB5 };
            return new MessageTile { Tile = code - 0x7A, Mark = circle };
        }

        /// <summary>Everything from the font table which is not on a keyboard, with the pictures of this ROM. See <see cref="TextButtons"/>.</summary>
        public override IReadOnlyList<MessageSymbol> GetSymbols(RomDocument rom, TextTable table)
        {
            var style = _findStyle(rom);
            var draw = new Dictionary<string, Func<int, ColorImage>> { { "Tile", CreateTiles(rom, style) } };
            if (style.Portrait != null) draw.Add("Portrait", code => DrawPortrait(style.Portrait(rom, code & 0xFF)));

            var symbols = new List<MessageSymbol>();
            var left = table.Entries.Keys.Where(code => !IsTyped(table, code)).ToList();
            foreach (var group in TextButtons.Current.Groups.Concat(new[] { new TextButtons.Group { Name = "Other" } }))
            {
                var codes = group.Select(left, table).ToList();
                left = left.Except(codes).ToList();
                // Windows without portraits cannot show them.
                if (group.Picture == "Portrait" && style.Portrait == null) continue;
                foreach (int code in codes)
                {
                    var button = TextButtons.Current.Find(code);
                    int? next = button?.FollowedBy == null ? (int?)null : HexConvert.ToInt(button.FollowedBy);
                    var symbol = new MessageSymbol
                    {
                        Name = button?.Name ?? NameOf(table, code),
                        Group = group.Name,
                        Text = TextOf(table, code) + (next.HasValue ? TextOf(table, next.Value) : ""),
                        Length = Size(code) + (next.HasValue ? Size(next.Value) : 0),
                        Description = button?.Description
                    };
                    if (group.Picture != null && draw.TryGetValue(group.Picture, out var picture)) symbol.Picture = () => picture(code);
                    symbols.Add(symbol);
                }
            }
            return symbols;

            int Size(int code) => code > 0xFF ? 2 : 1;
        }

        private Func<int, ColorImage> CreateTiles(RomDocument rom, MessageStyle style)
        {
            byte[] font = null;
            Rgb[] text = null, border = null;
            return code =>
            {
                if (code > 0xFF) return null;
                font = font ?? style.Font(rom);
                text = text ?? ReadPalette(rom, style.FontPalette);
                border = border ?? ReadPalette(rom, style.BorderPalette);
                var tile = FindTile(code);
                int top = tile.Mark == 0 ? 0 : 1;
                var image = new ColorImage(Tile, Tile * (1 + top), border[1]);
                DrawTile(image, font, text, tile.Tile, 0, top);
                if (top > 0) DrawTile(image, font, text, tile.Mark, 0, 0);
                return image;
            };
        }

        private static ColorImage DrawPortrait(MessagePortrait portrait)
        {
            if (portrait == null) return null;
            var image = new ColorImage(portrait.Image.Width, portrait.Image.Height);
            image.Draw(portrait.Image, portrait.Palette, 0, 0);
            return image;
        }

        public override ColorImage Render(RomDocument rom, MessagePage shown)
        {
            var page = (GameMessagePage)shown;
            _style = _findStyle(rom);
            var font = _style.Font(rom);
            var textPalette = ReadPalette(rom, _style.FontPalette);
            var borderPalette = ReadPalette(rom, _style.BorderPalette);
            var portrait = page.Portrait.HasValue ? _style.Portrait?.Invoke(rom, page.Portrait.Value) : null;

            var image = new ColorImage(_style.Width * Tile, _style.Height * Tile, borderPalette[1]);
            DrawWindow(image, font, borderPalette);
            if (portrait != null) image.Draw(portrait.Image, portrait.Palette, _style.PortraitLeft * Tile, _style.PortraitTop * Tile);

            // What does not fit is cut off at the edge of the picture, and there is a note about it.
            for (int line = 0; line < page.Lines.Count; line++)
                for (int column = 0; column < page.Lines[line].Count; column++)
                {
                    var tile = page.Lines[line][column];
                    int x = _style.TextLeft + column, y = _style.TextTop + line * _style.LineSpacing;
                    DrawTile(image, font, textPalette, tile.Tile, x, y);
                    if (tile.Mark != 0) DrawTile(image, font, textPalette, tile.Mark, x, y - 1);
                }
            return image;
        }

        private static Rgb[] ReadPalette(RomDocument rom, int offset) => Enumerable.Range(0, 4)
            .Select(i => Rgb.FromSnes((ushort)HexConvert.ReadNumber(rom.Read(rom.HeaderSize + offset + i * 2, 2), Endian.Little))).ToArray();

        private void DrawWindow(ColorImage image, byte[] font, Rgb[] palette)
        {
            int right = _style.Width - 1, bottom = _style.Height - 1;
            for (int y = 0; y <= bottom; y++)
                for (int x = 0; x <= right; x++)
                {
                    int part = y == 0 ? x == 0 ? 0 : x == right ? 2 : 1
                        : y == bottom ? x == 0 ? 5 : x == right ? 7 : 6
                        : x == 0 ? 3 : x == right ? 4 : -1;
                    DrawTile(image, font, palette, part < 0 ? _style.Blank : _style.Border[part], x, y);
                }
        }

        private static void DrawTile(ColorImage image, byte[] font, Rgb[] palette, int tile, int column, int row)
        {
            if (column < 0 || row < 0 || (column + 1) * Tile > image.Width || (row + 1) * Tile > image.Height) return;
            for (int y = 0; y < Tile; y++)
            {
                int at = tile * 16 + y * 2;
                if (at + 1 >= font.Length) return;
                for (int x = 0; x < Tile; x++)
                {
                    int pixel = font[at] >> 7 - x & 1 | (font[at + 1] >> 7 - x & 1) << 1;
                    if (pixel != 0) image.Pixels[(row * Tile + y) * image.Width + column * Tile + x] = ColorImage.Pack(palette[pixel]);
                }
            }
        }
    }
}
