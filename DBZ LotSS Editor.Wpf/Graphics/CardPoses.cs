using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>The kinds of entries in the list of the cards, in its order.</summary>
    internal enum CardPart { None, Symbol, Attack, Defense, Empty, Back }

    /// <summary>
    /// The pictures of the cards. The game puts a card together from stamps, small maps of tiles: the empty card, the value for
    /// the attack, the symbol, and the value for the defense. The tiles are part of the menu graphics, together with the font.
    /// </summary>
    internal sealed class CardPoses : IPoseSource
    {
        public const string ListName = "Cards", Symbols = "CardSymbols";
        public const int Values = 8;

        private static readonly IChangeSource Source = new ChangeSource("Spritesheet", "Cards");
        private readonly List<Pose> _poses = new List<Pose>();

        /// <param name="number">A symbol, or behind these: the attack values, the defense values, the empty card, the back.</param>
        public CardPoses(int number, string name)
        {
            foreach (int stamp in StampsOf(number)) Add(stamp, number == SymbolCount || number == SymbolCount + 1 ? $"{name.TrimEnd('s')} {ValueName(_poses.Count)}" : name);
            Remark = _poses.Count == 0 ? "These pictures cannot be found in this ROM."
                : "These tiles are part of the menu graphics (Sprites, System). The game uses them wherever it shows cards.";
        }

        public static int SymbolCount => DefinitionCatalog.Find(Symbols).Items.Count;

        /// <summary>The highest card is a Z.</summary>
        public static string ValueName(int index) => index == Values - 1 ? "Z" : (index + 1).ToString();

        /// <summary>The numbers of the stamps of an entry of the list.</summary>
        public static IReadOnlyList<int> StampsOf(int number)
        {
            int symbols = SymbolCount;
            if (number < 0 || number > symbols + 3) return new int[0];
            // The last symbol was added later and is not behind the others.
            if (number < symbols) return new[] { number == symbols - 1 ? GameLayout.Get("Cards.LastSymbol") : GameLayout.Get("Cards.FirstSymbol") + number };
            if (number == symbols + 2) return new[] { GameLayout.Get("Cards.EmptyCard") };
            if (number == symbols + 3) return new[] { GameLayout.Get("Cards.CardBack") };
            return Enumerable.Range(GameLayout.Get(number == symbols ? "Cards.FirstAttack" : "Cards.FirstDefense"), Values).ToList();
        }

        /// <summary>What an entry of the list is a part of.</summary>
        public static CardPart PartOf(int number) => number < 0 ? CardPart.None : number < SymbolCount ? CardPart.Symbol : number - SymbolCount < 4 ? CardPart.Attack + (number - SymbolCount) : CardPart.None;

        /// <summary>Where the size of a stamp is, with the tiles behind it. Null when the ROM has something else there.</summary>
        private static int? FindStamp(int stamp)
        {
            var rom = RomDocument.Current;
            int table = GameLayout.Get("Cards.Stamps"), pointer = rom.HeaderSize + table + stamp * 2;
            if (!rom.CanRead(pointer, 2)) return null;
            int address = rom.HeaderSize + (table & ~0x7FFF | rom.Data[pointer] | (rom.Data[pointer + 1] & 0x7F) << 8);
            return rom.CanRead(address, 4) && rom.Data[address] < 8 && rom.Data[address + 1] < 8 ? address : (int?)null;
        }

        private static bool IsSymbol(int stamp) => stamp >= GameLayout.Get("Cards.FirstSymbol") && stamp != GameLayout.Get("Cards.EmptyCard");

        /// <summary>The tiles of a stamp. Only symbols have attributes of their own.</summary>
        public static List<SpritePiece> ReadStamp(int stamp, int left = 0, int top = 0)
        {
            var pieces = new List<SpritePiece>();
            if (!(FindStamp(stamp) is int address)) return pieces;
            var data = RomDocument.Current.Data;
            int columns = data[address] + 1, rows = data[address + 1] + 1, size = IsSymbol(stamp) ? 2 : 1;
            if (!RomDocument.Current.CanRead(address + 4, columns * rows * size)) return pieces;
            for (int i = 0; i < columns * rows; i++)
            {
                int at = address + 4 + i * size, attributes = size == 2 ? data[at + 1] : GameLayout.Get("Cards.Attributes");
                pieces.Add(new SpritePiece { X = (left + i % columns) * 8, Y = (top + i / columns) * 8, Tile = data[at] | (attributes & 3) << 8, Attributes = attributes & 0xFC });
            }
            return pieces;
        }

        /// <summary>The palette of a symbol, 0 to 7, or null.</summary>
        public static int? ReadPalette(int symbol) => symbol < SymbolCount ? ReadStamp(StampsOf(symbol)[0]).FirstOrDefault()?.Attributes >> 2 & 7 : null;

        public static void WritePalette(IChangeSource source, int symbol, int palette)
        {
            int stamp = StampsOf(symbol)[0];
            int count = ReadStamp(stamp).Count;
            if (count == 0 || ReadPalette(symbol) == palette) return;
            int first = FindStamp(stamp).Value + 4;
            var bytes = RomDocument.Current.Read(first, count * 2);
            for (int i = 1; i < bytes.Length; i += 2) bytes[i] = (byte)(bytes[i] & ~0x1C | palette << 2);
            RomDocument.Current.Write(source, first, bytes);
        }

        /// <summary>The colors of the menu: 8 palettes with 4 colors each.</summary>
        private static Rgb[] ReadColors() => GameText.ReadPalette(RomDocument.Current, GameLayout.Get("Cards.Palettes")).Concat(GameText.ReadPalette(RomDocument.Current, GameLayout.Get("Cards.Palettes") + 32)).ToArray();

        private void Add(int stamp, string name)
        {
            var pieces = ReadStamp(stamp);
            var tiles = GameText.ReadFont(RomDocument.Current);
            if (pieces.Count > 0 && tiles.Length > 0)
                _poses.Add(new Pose { Name = name, Tiles = tiles, Pieces = pieces, Palette = ReadColors(), Encoding = TileEncoding.Planar2Bpp, IsGrid = true });
        }

        /// <summary>A whole card like in the game, or null. Values are 0 to 7. Without a symbol, only the card with its values.</summary>
        public static ColorImage DrawCard(int symbol, int attack, int defense)
        {
            var tiles = GameText.ReadFont(RomDocument.Current);
            var cells = new Dictionary<Tuple<int, int>, SpritePiece>();
            var parts = ReadStamp(GameLayout.Get("Cards.EmptyCard"))
                .Concat(ReadStamp(GameLayout.Get("Cards.FirstAttack") + attack))
                .Concat(symbol < 0 ? new List<SpritePiece>() : ReadStamp(StampsOf(symbol)[0], GameLayout.Get("Cards.SymbolColumn"), GameLayout.Get("Cards.SymbolRow")))
                .Concat(ReadStamp(GameLayout.Get("Cards.FirstDefense") + defense, GameLayout.Get("Cards.DefenseColumn"), GameLayout.Get("Cards.DefenseRow")));
            // A tile takes the place of the one before.
            foreach (var piece in parts) cells[Tuple.Create(piece.X, piece.Y)] = piece;
            if (cells.Count == 0 || tiles.Length == 0) return null;
            return Draw(new Pose { Tiles = tiles, Pieces = cells.Values.ToList(), Palette = ReadColors(), Encoding = TileEncoding.Planar2Bpp });
        }

        /// <summary>The picture of an entry by itself, such as a symbol or the back of a card.</summary>
        public static ColorImage DrawSymbol(int number)
        {
            var pose = new CardPoses(number, "").Poses.FirstOrDefault();
            return pose == null ? null : Draw(pose);
        }

        private static ColorImage Draw(Pose pose)
        {
            var bounds = pose.Bounds;
            // What is transparent has the first color of all.
            var image = new ColorImage(bounds.Width, bounds.Height, pose.Palette[0]);
            image.Draw(pose.Render(bounds), pose.Palette, 0, 0);
            return image;
        }

        public IReadOnlyList<Pose> Poses => _poses;
        public string Remark { get; }
        public bool CanEditPieces => false;
        public ColorImage DrawScene(Pose pose) => null;
        public void SavePieces(Pose pose, IReadOnlyList<SpritePiece> pieces) => throw new NotSupportedException();

        public void Import(PoseSheet sheet, IReadOnlyList<IndexedImage> pictures)
        {
            var changes = _poses.Select((pose, i) => new TileMerge.Change { Pose = pose, Picture = pictures[i] }).Where(c => c.Picture != null).ToList();
            if (changes.Count > 0) GameText.WriteFont(Source, TileMerge.Apply(_poses[0].Tiles, changes, sheet.Cell));
        }
    }
}
