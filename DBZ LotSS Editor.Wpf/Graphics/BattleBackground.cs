using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// One of the two pictures of a battle background, made of tiles with 4 colors. There are 8 palettes, and the first color of each is transparent.
    /// </summary>
    internal sealed class BattleBackgroundLayer
    {
        public const int Tile = 8, Columns = 64, Palettes = 8, PaletteColors = 4, Colors = Palettes * PaletteColors, TileBytes = 16;
        private const int NumberBits = 0x3FF, PaletteShift = 10, FlipX = 0x4000, FlipY = 0x8000;

        /// <summary>What the map says for every place, row by row.</summary>
        public ushort[] Cells { get; set; }
        public byte[] Tiles { get; set; }
        public Rgb[] Palette { get; set; }
        public int Width => Columns * Tile;
        public int Height => Cells.Length / Columns * Tile;
        /// <summary>The palette which most of the squares have, without the empty ones.</summary>
        public int UsualPalette() => Cells.Where(c => ReadTile(Tiles, c & NumberBits).Any(p => p != 0)).GroupBy(c => c >> PaletteShift & Palettes - 1).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
        public int CountTiles() => Cells.Select(c => c & NumberBits).Distinct().Count();

        private static int[] ReadTile(byte[] tiles, int number)
        {
            var pixels = new int[Tile * Tile];
            int start = number * TileBytes;
            if (start + TileBytes > tiles.Length) return pixels;
            for (int y = 0; y < Tile; y++)
                for (int x = 0; x < Tile; x++)
                    pixels[y * Tile + x] = tiles[start + y * 2] >> 7 - x & 1 | (tiles[start + y * 2 + 1] >> 7 - x & 1) << 1;
            return pixels;
        }

        private static int[] Flip(int[] tile, bool x, bool y) =>
            Enumerable.Range(0, tile.Length).Select(i => tile[(y ? Tile - 1 - i / Tile : i / Tile) * Tile + (x ? Tile - 1 - i % Tile : i % Tile)]).ToArray();

        /// <summary>Draws the picture. Transparent pixels have no color, unless there is something behind them.</summary>
        public ColorImage Render(Rgb? behind)
        {
            var image = new ColorImage(Width, Height, behind);
            var cache = new Dictionary<int, int[]>();
            var colors = Palette.Select(ColorImage.Pack).ToArray();
            for (int i = 0; i < Cells.Length; i++)
            {
                int cell = Cells[i], key = cell & ~(Palettes - 1 << PaletteShift);
                if (!cache.TryGetValue(key, out var tile)) cache.Add(key, tile = Flip(ReadTile(Tiles, cell & NumberBits), (cell & FlipX) != 0, (cell & FlipY) != 0));
                int palette = cell >> PaletteShift & Palettes - 1, start = i / Columns * Tile * Width + i % Columns * Tile;
                for (int p = 0; p < tile.Length; p++)
                    if (tile[p] != 0) image.Pixels[start + p / Tile * Width + p % Tile] = colors[palette * PaletteColors + tile[p]];
            }
            return image;
        }

        /// <summary>Creates tiles and a map for squares with a palette. Mirrored tiles are used again.</summary>
        /// <param name="squares">For every place the palette, and the number of the color in it for each pixel.</param>
        public static BattleBackgroundLayer Create(IReadOnlyList<KeyValuePair<int, int[]>> squares, Rgb[] palette)
        {
            var known = new Dictionary<string, int>();
            var tiles = new List<int[]>();
            void Add(int[] tile)
            {
                for (int flip = 0; flip < 4; flip++)
                {
                    string key = string.Concat(Flip(tile, (flip & 1) != 0, (flip & 2) != 0));
                    if (!known.ContainsKey(key)) known.Add(key, tiles.Count | ((flip & 1) != 0 ? FlipX : 0) | ((flip & 2) != 0 ? FlipY : 0));
                }
                tiles.Add(tile);
            }
            // The rest of the map in the console is empty, which is tile 0.
            Add(new int[Tile * Tile]);
            var cells = new ushort[squares.Count];
            for (int i = 0; i < squares.Count; i++)
            {
                string key = string.Concat(squares[i].Value);
                if (!known.ContainsKey(key)) Add(squares[i].Value);
                cells[i] = (ushort)(known[key] | squares[i].Key << PaletteShift);
            }
            var bytes = new byte[tiles.Count * TileBytes];
            for (int t = 0; t < tiles.Count; t++)
                for (int p = 0; p < Tile * Tile; p++)
                    for (int plane = 0; plane < 2; plane++)
                        if ((tiles[t][p] >> plane & 1) != 0) bytes[t * TileBytes + p / Tile * 2 + plane] |= (byte)(0x80 >> p % Tile);
            return new BattleBackgroundLayer { Cells = cells, Tiles = bytes, Palette = palette };
        }
    }

    /// <summary>Turns an edited picture into a layer.</summary>
    internal sealed class BattleBackgroundImport
    {
        private const int Tile = BattleBackgroundLayer.Tile, Palettes = BattleBackgroundLayer.Palettes, PaletteColors = BattleBackgroundLayer.PaletteColors;

        public BattleBackgroundLayer Layer { get; private set; }

        /// <summary>Squares whose colors are not exactly the ones of the picture.</summary>
        public int Inexact { get; private set; }
        public bool HasNewColors { get; private set; }

        /// <summary>What is behind everything. Only the picture in the back can change it.</summary>
        public Rgb Behind { get; private set; }

        private sealed class Square
        {
            /// <summary>-1 for transparent pixels.</summary>
            public int[] Pixels;
            public List<int> Colors;
        }

        /// <param name="behind">The color behind everything.</param>
        /// <param name="isBack">Pixels with the color behind everything are transparent. In the front, only pixels without a color are.</param>
        /// <param name="keepColors">Only uses the colors which are there already.</param>
        public static BattleBackgroundImport Create(BattleBackgroundLayer layer, ColorImage image, Rgb behind, bool isBack, bool keepColors)
        {
            var result = new BattleBackgroundImport { Behind = behind };
            // The console has 15 bits for a color.
            var pixels = image.Pixels.Select(p => (uint)p >> 24 < 0x80 ? -1 : ColorImage.Unpack(p).ToSnes()).ToArray();
            if (isBack)
            {
                int empty = behind.ToSnes();
                if (!keepColors && !pixels.Contains(empty) && pixels.Any(p => p >= 0)) empty = pixels.Where(p => p >= 0).GroupBy(p => p).OrderByDescending(g => g.Count()).First().Key;
                if (empty != behind.ToSnes())
                {
                    result.Behind = Rgb.FromSnes((ushort)empty);
                    result.HasNewColors = true;
                }
                for (int i = 0; i < pixels.Length; i++) if (pixels[i] == empty) pixels[i] = -1;
            }

            else if (pixels.All(p => p >= 0))
                // Programs and formats without transparency show the color behind it.
                for (int i = 0; i < pixels.Length; i++) if (pixels[i] == behind.ToSnes()) pixels[i] = -1;

            var squares = new List<Square>();
            for (int y = 0; y < image.Height; y += Tile)
                for (int x = 0; x < image.Width; x += Tile)
                {
                    int left = x, top = y;
                    var square = new Square { Pixels = Enumerable.Range(0, Tile * Tile).Select(i => pixels[(top + i / Tile) * image.Width + left + i % Tile]).ToArray() };
                    square.Colors = square.Pixels.Where(p => p >= 0).GroupBy(p => p).OrderByDescending(g => g.Count()).Select(g => g.Key).ToList();
                    squares.Add(square);
                }

            var palettes = Enumerable.Range(0, Palettes).Select(p => Enumerable.Range(1, PaletteColors - 1).Select(c => (int)layer.Palette[p * PaletteColors + c].ToSnes()).ToList()).ToList();
            var colors = (Rgb[])layer.Palette.Clone();
            if (!keepColors && squares.Any(s => !palettes.Any(p => s.Colors.All(p.Contains))))
            {
                palettes = FindPalettes(squares, palettes);
                result.HasNewColors = true;
                for (int p = 0; p < Palettes; p++)
                    for (int c = 0; c < palettes[p].Count; c++) colors[p * PaletteColors + 1 + c] = Rgb.FromSnes((ushort)palettes[p][c]);
            }
            if (isBack || result.HasNewColors)
                for (int p = 0; p < Palettes; p++) colors[p * PaletteColors] = result.Behind;

            var output = new List<KeyValuePair<int, int[]>>();
            foreach (var square in squares)
            {
                int best = 0;
                long least = long.MaxValue;
                // The place in the old map is preferred when several palettes have the colors, so that nothing changes without a reason.
                int before = output.Count < layer.Cells.Length ? layer.Cells[output.Count] >> 10 & Palettes - 1 : 0;
                foreach (int p in Enumerable.Range(0, Palettes).OrderBy(p => p != before))
                {
                    if (palettes[p].Count == 0 && square.Colors.Count > 0) continue;
                    long difference = square.Pixels.Where(c => c >= 0).Sum(c => palettes[p].Min(o => Difference(c, o)));
                    if (difference >= least) continue;
                    least = difference;
                    best = p;
                }
                if (least > 0) result.Inexact++;
                output.Add(new KeyValuePair<int, int[]>(square.Colors.Count == 0 ? 0 : best, square.Pixels.Select(c => c < 0 ? 0 : 1 + Closest(palettes[best], c)).ToArray()));
            }
            result.Layer = BattleBackgroundLayer.Create(output, colors);
            return result;
        }

        private static int Closest(List<int> palette, int color)
        {
            int best = 0;
            for (int i = 1; i < palette.Count; i++) if (Difference(palette[i], color) < Difference(palette[best], color)) best = i;
            return best;
        }

        private static long Difference(int first, int second)
        {
            if (first == second) return 0;
            Rgb a = Rgb.FromSnes((ushort)first), b = Rgb.FromSnes((ushort)second);
            // The eye sees green best and blue worst.
            return 1 + 2 * (a.R - b.R) * (a.R - b.R) + 4 * (a.G - b.G) * (a.G - b.G) + (a.B - b.B) * (a.B - b.B);
        }

        /// <summary>Puts the colors of all squares into 8 palettes with 3 colors. What is seen most comes first when there is not enough room.</summary>
        private static List<List<int>> FindPalettes(List<Square> squares, List<List<int>> old)
        {
            const int room = PaletteColors - 1;
            // Squares with more colors keep the ones they have most of.
            var sets = squares.Where(s => s.Colors.Count > 0).Select(s => s.Colors.Take(room).OrderBy(c => c).ToList())
                .GroupBy(s => string.Join(",", s)).Select(g => new { Colors = g.First(), Count = g.Count() }).ToList();
            var needed = sets.Where(s => !sets.Any(o => o.Colors.Count > s.Colors.Count && s.Colors.All(o.Colors.Contains)))
                .OrderByDescending(s => s.Colors.Count).ThenByDescending(s => s.Count).ToList();
            var bins = new List<Tuple<List<int>, int>>();
            foreach (var set in needed)
            {
                int place = -1, added = int.MaxValue;
                for (int i = 0; i < bins.Count; i++)
                {
                    int more = set.Colors.Count(c => !bins[i].Item1.Contains(c));
                    if (bins[i].Item1.Count + more > room || more >= added) continue;
                    place = i;
                    added = more;
                }
                if (place < 0) bins.Add(Tuple.Create(set.Colors.ToList(), set.Count));
                else bins[place] = Tuple.Create(bins[place].Item1.Union(set.Colors).ToList(), bins[place].Item2 + set.Count);
            }
            var chosen = Choose(squares, bins.OrderByDescending(b => b.Item2).Take(MostCandidates).Select(b => b.Item1).ToList());

            // Palettes which did not change stay at their place.
            var result = new List<int>[Palettes];
            foreach (var palette in chosen.ToList())
            {
                int same = Enumerable.Range(0, Palettes).Where(i => result[i] == null && palette.All(old[i].Contains)).DefaultIfEmpty(-1).First();
                if (same < 0) continue;
                result[same] = old[same];
                chosen.Remove(palette);
            }
            for (int i = 0; i < Palettes; i++)
            {
                if (result[i] != null) continue;
                result[i] = chosen.Count > 0 ? chosen[0] : new List<int>();
                if (chosen.Count > 0) chosen.RemoveAt(0);
            }
            return result.ToList();
        }

        /// <summary>More would take too long. Only pictures which are much too colorful have so many.</summary>
        private const int MostCandidates = 200;

        /// <summary>Leaves out the palettes which make the smallest difference in the picture, until there are 8.</summary>
        private static List<List<int>> Choose(List<Square> squares, List<List<int>> candidates)
        {
            if (candidates.Count <= Palettes) return candidates;
            var costs = new List<long[]>();
            foreach (var same in squares.Where(s => s.Colors.Count > 0).GroupBy(s => string.Join(",", s.Colors.OrderBy(c => c))))
            {
                var counts = same.SelectMany(s => s.Pixels).Where(p => p >= 0).GroupBy(p => p).ToList();
                costs.Add(candidates.Select(palette => counts.Sum(c => c.Count() * palette.Min(o => Difference(c.Key, o)))).ToArray());
            }
            var left = Enumerable.Range(0, candidates.Count).ToList();
            while (left.Count > Palettes)
            {
                // What each palette saves compared to the second best one of its squares.
                var saved = new long[candidates.Count];
                foreach (var cost in costs)
                {
                    int best = -1;
                    long first = long.MaxValue, second = long.MaxValue;
                    foreach (int c in left)
                    {
                        if (cost[c] < first)
                        {
                            second = first;
                            first = cost[c];
                            best = c;
                        }
                        else if (cost[c] < second) second = cost[c];
                    }
                    saved[best] += second - first;
                }
                left.Remove(left.OrderBy(c => saved[c]).First());
            }
            return left.Select(c => candidates[c]).ToList();
        }
    }
}
