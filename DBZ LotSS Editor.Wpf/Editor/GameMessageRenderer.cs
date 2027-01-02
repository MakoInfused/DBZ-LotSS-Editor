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

        /// <summary>True when the portraits are beside the window, and the side is another byte of their code.</summary>
        public bool HasSides { get; set; }

        /// <summary>The bytes behind the code of a portrait.</summary>
        public int PortraitLength => HasSides ? 2 : 1;

        /// <summary>False when the portraits are shown, but there should be no new ones.</summary>
        public bool OffersPortraits { get; set; } = true;

        /// <summary>How the letters are drawn when they have different widths. May be null, or return null when all of them are as wide as a tile.</summary>
        public Func<RomDocument, NarrowLetters> Letters { get; set; }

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

        /// <summary>For windows with the portrait beside them.</summary>
        public bool IsRight { get; set; }

        /// <summary>How many portraits this part of the text has.</summary>
        public int PortraitCodes { get; set; }

        /// <summary>True after the window was closed by the text.</summary>
        public bool IsReopened { get; set; }

        /// <summary>Codes which could not be drawn.</summary>
        public List<int> Unknown { get; } = new List<int>();
    }

    /// <summary>Draws the messages of the game with the graphics of the ROM, following the routine at $01:CFB4.</summary>
    internal sealed class GameMessageRenderer : MessageRenderer
    {
        private const int Tile = 8;

        private const int LineBreak = 0xFF;

        /// <summary>An empty tile, through which the screen behind the window can be seen. Unused space at the end of a text is filled with it.</summary>
        private const int Clear = 0x00;
        private const int Space = 0x01;

        /// <summary>Waits for a button and clears the window. The byte after it is skipped.</summary>
        private const int PageBreak = 0xFE;
        private const int Close = 0xFD;

        /// <summary>Followed by the number of a portrait.</summary>
        private const int PortraitPrefix = 0xF4;

        // Shown in the place of names and numbers, which are only known while playing.
        private const int FirstInsert = 0xF6;
        private const int LastInsert = 0xFB;

        // The names in the messages of a battle.
        private const int Attacker = 0xFB, Target = 0xFA;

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
                    pages.Add(page = new GameMessagePage { Portrait = page.Portrait, IsRight = page.IsRight });
                    i++;
                    // Nearly all texts have a line break there, so nothing is lost.
                    if (i < text.Length && text[i] != LineBreak)
                        page.Notes.Add("The game skips the first code after <NEW PAGE>"
                            + (text[i] == PortraitPrefix ? ". Here that is half of a portrait, and the other half is shown as a wrong character" : ", so it is missing here")
                            + ". Put a line break right after <NEW PAGE>. It is not shown.");
                }
                // A closed window comes back without the portrait.
                else if (code == Close) pages.Add(new GameMessagePage { IsReopened = true });
                else if (code == PortraitPrefix && i + _style.PortraitLength < text.Length)
                {
                    page.Portrait = text[++i];
                    page.IsRight = _style.HasSides && text[++i] >= BattleText.Right;
                    page.PortraitCodes++;
                }
                else if (code >= FirstInsert && code <= LastInsert || code >= 0xE0 && code <= 0xE7) page.Unknown.Add(code);
                else page.Lines[page.Lines.Count - 1].Add(FindTile(code));
            }
            // Text usually ends with a page break or by closing the window.
            pages.RemoveAll(p => p.Lines.All(l => l.Count == 0));
            // The game is done with a text which closes the window. Unused space after that is never shown.
            pages.RemoveAll(p => p.IsReopened && p.Lines.All(l => l.All(IsUnused)));
            var letters = _style.Letters?.Invoke(RomDocument.Current);
            foreach (var page in pages)
            {
                int dots = letters == null ? 0 : page.Lines.Max(l => WidthOf(l, letters)) - _style.Columns * Tile;
                if (dots > 0) page.Notes.Add($"A line is {dots} dot{(dots == 1 ? "" : "s")} too long for the window, which has room for {_style.Columns * Tile}.");
                int wide = letters != null ? 0 : page.Lines.Max(l => l.Count) - _style.Columns, extra = LastLine(page) + 1 - _style.Lines;
                if (wide > 0) page.Notes.Add($"A line is {wide} character{(wide == 1 ? "" : "s")} too long for the window, which has room for {_style.Columns}.");
                if (extra > 0) page.Notes.Add($"There {(extra == 1 ? "is 1 line" : $"are {extra} lines")} too many, the window has room for {_style.Lines}.");
                if (page != pages[0] && page.Lines.All(l => l.All(IsUnused)))
                    page.Notes.Add("This window is empty. It only opens because there is unused space behind the last <NEW PAGE>.");
                if (_style.HasSides && page.PortraitCodes > 1) page.Notes.Add("The game only has room for one portrait of a message, so it shows the last one.");
                if (_style.HasSides && page.Portrait.HasValue && page.Unknown.Any(c => c == Attacker || c == Target))
                    page.Notes.Add("This seems to be a message of an attack. There the game already shows the portraits of the fighters. Another one leaves a gap, and the next portrait gets wrong colors.");
                int clear = page.Lines.Sum(l => l.Count(IsClear));
                if (clear > 0)
                    page.Notes.Add((clear == 1 ? "1 character is" : $"{clear} characters are") + " transparent, drawn as a checkerboard here. The game shows the screen behind the window there. "
                        + "This happens when a text is shorter than its place in the ROM. Type a space at its end and save it: the editor fills the unused space then.");
                if (page.Unknown.Count > 0)
                    page.Notes.Add("Not drawn: " + string.Join(", ", page.Unknown.Distinct().Select(c => "$" + c.ToString("X2"))) + ", which the game replaces with a name, word or number.");
            }
            // Only one window is shown at a time, so the others say where to look.
            var clearPages = Enumerable.Range(0, pages.Count).Where(i => pages[i].Lines.Any(l => l.Any(IsClear))).ToList();
            foreach (var page in pages.Where((p, i) => clearPages.Count > 0 && !clearPages.Contains(i)))
                page.Notes.Add($"Window {string.Join(", ", clearPages.Select(i => i + 1))} has transparent characters.");
            return pages;
        }

        private static bool IsClear(MessageTile tile) => tile.Tile == Clear && tile.Mark == 0;
        private static bool IsUnused(MessageTile tile) => (tile.Tile == Clear || tile.Tile == Space) && tile.Mark == 0;

        #region Unused space

        // A name or number which is only known while playing.
        private const int InsertLength = 8;

        /// <summary>
        /// Fills the unused space behind a text with spaces, which the game does not draw. They move the red arrow at the end, so there are line breaks
        /// between them which keep it in the window.
        /// </summary>
        public byte[] Fill(byte[] text, int length)
        {
            var style = _findStyle(RomDocument.Current);
            // Where the arrow is now.
            int line = 0, column = 0;
            bool isClosed = false;
            for (int i = 0; i < text.Length; i++)
            {
                int code = text[i];
                isClosed = code == Close;
                if (code == LineBreak) { line++; column = 0; }
                else if (code == PageBreak) { line = column = 0; i++; }
                else if (code == Close) line = column = 0;
                else if (code == PortraitPrefix) i += style.PortraitLength;
                else column += code >= FirstInsert && code <= LastInsert ? InsertLength : 1;
            }

            var result = new List<byte>(text);
            int left = length - text.Length, last = style.Columns - 1, room = Math.Max(0, last - column), below = Math.Max(0, style.Lines - 1 - line);
            // A text with too many lines, or with more unused space than the window has places, can only have spaces.
            if (isClosed || left <= room || last < 1 || left > room + below * (last + 1)) return AddSpaces(left);
            while (left > 0)
            {
                int count = Math.Min(left, room);
                // A line break cannot be the last one, because two of them are the end of the text.
                if (left - count == 1) count--;
                if (count < 0) return AddSpaces(left);
                AddSpaces(count);
                left -= count;
                if (left == 0) break;
                result.Add(LineBreak);
                left--;
                room = last;
            }
            return result.ToArray();

            byte[] AddSpaces(int count)
            {
                result.AddRange(Enumerable.Repeat((byte)Space, count));
                return result.ToArray();
            }
        }

        /// <summary>How long a text is without the unused space: spaces, zeros, and line breaks with nothing but them behind.</summary>
        public int FindEnd(byte[] text)
        {
            int end = 0, portrait = _findStyle(RomDocument.Current).PortraitLength;
            for (int i = 0; i < text.Length; i++)
            {
                // The number of a portrait can be the one of a space.
                if (text[i] == PortraitPrefix) end = Math.Min(text.Length, (i += portrait) + 1);
                else if (text[i] != Clear && text[i] != Space && text[i] != LineBreak) end = i + 1;
            }
            // Without unused space behind it, a line break belongs to the text.
            return text.Length > 0 && text[text.Length - 1] == LineBreak ? text.Length : end;
        }

        /// <summary>The same for names, which the original game fills with spaces as well.</summary>
        public static byte[] FillName(byte[] text, int length) => text.Concat(Enumerable.Repeat((byte)Space, length - text.Length)).ToArray();

        public static int FindNameEnd(byte[] text)
        {
            int end = text.Length;
            while (end > 0 && (text[end - 1] == Clear || text[end - 1] == Space)) end--;
            return end;
        }

        #endregion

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
            if (style.Portrait != null) draw.Add("Portrait", code => DrawPortrait(style.Portrait(rom, (style.HasSides ? code >> 8 : code) & 0xFF)));

            var symbols = new List<MessageSymbol>();
            var left = table.Entries.Keys.Where(code => !IsTyped(table, code)).ToList();
            foreach (var group in TextButtons.Current.Groups.Concat(new[] { new TextButtons.Group { Name = "Other" } }))
            {
                // The groups only know the codes with two bytes.
                var codes = style.HasSides && group.Picture == "Portrait" ? left.Where(c => c > 0xFFFF && group.Select(new[] { c >> 8 }, TextTable.Current).Any()).OrderBy(c => c & 0xFF).ThenBy(c => c).ToList()
                    : group.Select(left, table).ToList();
                left = left.Except(codes).ToList();
                // Windows without portraits cannot show them.
                if (group.Picture == "Portrait" && (style.Portrait == null || !style.OffersPortraits)) continue;
                foreach (int code in codes)
                {
                    string side = code <= 0xFFFF ? "" : (code & 0xFF) >= BattleText.Right ? " on the right" : " on the left";
                    var button = TextButtons.Current.Find(code);
                    int? next = button?.FollowedBy == null ? (int?)null : HexConvert.ToInt(button.FollowedBy);
                    var symbol = new MessageSymbol
                    {
                        // The heading says the side.
                        Name = button?.Name ?? NameOf(side.Length > 0 ? TextTable.Current : table, side.Length > 0 ? code >> 8 : code),
                        Group = group.Name + side,
                        Text = TextOf(table, code) + (next.HasValue ? TextOf(table, next.Value) : ""),
                        Length = Size(code) + (next.HasValue ? Size(next.Value) : 0),
                        Description = button?.Description
                    };
                    if (group.Picture != null && draw.TryGetValue(group.Picture, out var picture)) symbol.Picture = () => picture(code);
                    symbols.Add(symbol);
                }
            }
            return symbols;

            int Size(int code) => TextTable.LengthOf(code);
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
                DrawCharacter(image, font, text, tile.Tile, 0, top);
                if (top > 0) DrawCharacter(image, font, text, tile.Mark, 0, 0);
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
            var window = RenderWindow(rom, page);
            if (!_style.HasSides) return window;
            // Room for a portrait on both sides, so that the window stays in its place.
            const int side = 4 * Tile;
            var image = new ColorImage(window.Width + 2 * side, window.Height);
            for (int y = 0; y < window.Height; y++) Array.Copy(window.Pixels, y * window.Width, image.Pixels, y * image.Width + side, window.Width);
            if (page.Portrait is int number && _style.Portrait?.Invoke(rom, number) is MessagePortrait portrait)
                image.Draw(portrait.Image, portrait.Palette, page.IsRight ? side + window.Width : 0, _style.PortraitTop * Tile);
            return image;
        }

        private ColorImage RenderWindow(RomDocument rom, GameMessagePage page)
        {
            var font = _style.Font(rom);
            var textPalette = ReadPalette(rom, _style.FontPalette);
            var borderPalette = ReadPalette(rom, _style.BorderPalette);
            var portrait = page.Portrait.HasValue && !_style.HasSides ? _style.Portrait?.Invoke(rom, page.Portrait.Value) : null;

            var image = new ColorImage(_style.Width * Tile, _style.Height * Tile, borderPalette[1]);
            DrawWindow(image, font, borderPalette);
            if (portrait != null) image.Draw(portrait.Image, portrait.Palette, _style.PortraitLeft * Tile, _style.PortraitTop * Tile);

            // What does not fit is cut off at the edge of the picture, and there is a note about it.
            var letters = _style.Letters?.Invoke(rom);
            if (letters != null)
            {
                for (int line = 0; line < page.Lines.Count; line++)
                    foreach (var place in Arrange(page.Lines[line], letters))
                    {
                        var tile = place.Tile;
                        int x = _style.TextLeft * Tile + place.Left, y = _style.TextTop + line * _style.LineSpacing;
                        if (place.IsLetter) DrawLetter(image, letters, textPalette[3], tile.Tile, x, y * Tile);
                        else DrawCharacter(image, font, textPalette, tile.Tile, x / Tile, y);
                        if (tile.Mark != 0) DrawCharacter(image, font, textPalette, tile.Mark, x / Tile, y - 1);
                    }
                return image;
            }
            for (int line = 0; line < page.Lines.Count; line++)
                for (int column = 0; column < page.Lines[line].Count; column++)
                {
                    var tile = page.Lines[line][column];
                    int x = _style.TextLeft + column, y = _style.TextTop + line * _style.LineSpacing;
                    DrawCharacter(image, font, textPalette, tile.Tile, x, y);
                    if (tile.Mark != 0) DrawCharacter(image, font, textPalette, tile.Mark, x, y - 1);
                }
            return image;
        }

        private struct Place
        {
            public MessageTile Tile;
            public int Left;
            public int Width;
            public bool IsLetter;
        }

        private static int WidthOf(List<MessageTile> line, NarrowLetters letters)
        {
            // The last column of a letter is the space behind it.
            var places = Arrange(line, letters).ToList();
            return places.Count == 0 ? 0 : places.Max(p => p.Left + (p.IsLetter ? p.Width - 1 : p.Width));
        }

        /// <summary>Where the game draws the characters of a line, in dots. This follows the routine of the option.</summary>
        private static IEnumerable<Place> Arrange(List<MessageTile> line, NarrowLetters letters)
        {
            int pen = 0;
            // Only a single space between words is narrow. More of them, or spaces in front, keep the column which the text has with wide letters.
            bool isAfterLetter = false;
            for (int i = 0; i < line.Count; i++)
            {
                var tile = line[i];
                int width = tile.Mark == 0 && tile.Tile < letters.Widths.Length ? letters.Widths[tile.Tile] : 0;
                if (tile.Tile == NarrowLetters.Space && tile.Mark == 0)
                {
                    if (isAfterLetter) pen += width;
                    // One space in front is as wide as a quotation mark, so that both begin at the same place.
                    else if (i == 0) pen = letters.Widths[NarrowLetters.Quote];
                    else pen = Math.Max(pen, (i + 1) * Tile);
                    isAfterLetter = false;
                    continue;
                }
                if (width == 0)
                {
                    pen = (pen + Tile - 1) / Tile * Tile;
                    yield return new Place { Tile = tile, Left = pen, Width = Tile };
                    pen += Tile;
                }
                else
                {
                    yield return new Place { Tile = tile, Left = pen, Width = width, IsLetter = true };
                    pen += width;
                }
                isAfterLetter = true;
            }
        }

        private static void DrawLetter(ColorImage image, NarrowLetters letters, Rgb color, int letter, int left, int top)
        {
            for (int y = 0; y < Tile; y++)
                for (int x = 0; x < Tile; x++)
                    if ((letters.Ink[letter * Tile + y] & 0x80 >> x) != 0 && left + x < image.Width && top + y < image.Height)
                        image.Pixels[(top + y) * image.Width + left + x] = ColorImage.Pack(color);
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

        // Two shades of grey, as in programs for pictures.
        private static readonly int[] Checkers = { ColorImage.Pack(new Rgb(0x66, 0x66, 0x66)), ColorImage.Pack(new Rgb(0x99, 0x99, 0x99)) };

        /// <summary>A character takes the place of the tile of the window, so nothing of the window is left where it is transparent.</summary>
        private static void DrawCharacter(ColorImage image, byte[] font, Rgb[] palette, int tile, int column, int row)
        {
            const int checker = Tile / 2;
            if (column < 0 || row < 0 || (column + 1) * Tile > image.Width || (row + 1) * Tile > image.Height) return;
            for (int y = 0; y < Tile; y++)
                for (int x = 0; x < Tile; x++)
                    image.Pixels[(row * Tile + y) * image.Width + column * Tile + x] = Checkers[(x / checker + y / checker) % 2];
            DrawTile(image, font, palette, tile, column, row);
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
