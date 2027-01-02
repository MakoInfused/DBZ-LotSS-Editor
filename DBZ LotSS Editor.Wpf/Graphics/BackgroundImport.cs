using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>Finds a palette for every tile of an edited map picture. When it has new colors, there are two ways to import it.</summary>
    internal sealed class BackgroundImport
    {
        private const int Tile = MapBackground.Tile, RowColors = MapBackground.RowColors;
        // An image which keeps this part of the numbers of the colors was made from an exported one.
        private const double SamePart = 0.3;

        /// <summary>The picture with the colors the map has already. New colors are replaced with the closest ones.</summary>
        public IndexedImage Closest { get; private set; }

        /// <summary>How many tiles of <see cref="Closest"/> do not have their exact colors.</summary>
        public int Inexact { get; private set; }

        /// <summary>The picture for <see cref="Colors"/>. Null when all colors are there already, or when there are too many new ones.</summary>
        public IndexedImage Recolored { get; private set; }

        /// <summary>All palettes with the new colors.</summary>
        public Rgb[] Colors { get; private set; }

        /// <param name="indexes">The image with its own numbers of colors, or null when it has no palette.</param>
        public static BackgroundImport Create(MapBackground background, ColorImage image, IndexedImage indexes, IReadOnlyList<Rgb> palette)
        {
            var import = new BackgroundImport();
            var now = background.Render();
            bool isOurs = import.UseIndexes(background, now, indexes, palette);
            if (isOurs && import.Colors == null) return import;
            import.UseColors(background, now, image, isOurs);
            return import;
        }

        private static ushort Snes(int pixel) => ColorImage.Unpack(pixel).ToSnes();

        /// <summary>Exported images have the numbers of the colors in the ROM. Most programs keep them, which is the best way to change only colors.</summary>
        private bool UseIndexes(MapBackground background, IndexedImage now, IndexedImage indexes, IReadOnlyList<Rgb> palette)
        {
            int first = MapBackgrounds.FirstRow * RowColors, end = first + MapBackgrounds.OwnRows * RowColors;
            if (indexes == null || palette.Count < end) return false;
            var used = new bool[end];
            int same = 0, count = 0;
            var result = new IndexedImage(now.Width, now.Height);
            for (int top = 0; top < now.Height; top += Tile)
                for (int left = 0; left < now.Width; left += Tile)
                {
                    var pixels = MapBackground.Cut(indexes, left, top);
                    int row = -1;
                    for (int i = 0; i < pixels.Length; i++)
                    {
                        if (pixels[i] % RowColors == 0) pixels[i] = 0;
                        if (pixels[i] == 0) continue;
                        if (pixels[i] < first || pixels[i] >= end || row >= 0 && row != pixels[i] / RowColors) return false;
                        row = pixels[i] / RowColors;
                        used[pixels[i]] = true;
                    }
                    count++;
                    if (pixels.SequenceEqual(MapBackground.Cut(now, left, top))) same++;
                    Paste(result, pixels, left, top);
                }
            var colors = (Rgb[])background.Palette.Clone();
            bool isNew = false;
            for (int i = first; i < end; i++)
                if (used[i] && palette[i].ToSnes() != colors[i].ToSnes())
                {
                    colors[i] = Rgb.FromSnes(palette[i].ToSnes());
                    isNew = true;
                }
            if (!isNew)
            {
                Closest = result;
                return true;
            }
            if (same < count * SamePart) return false;
            Recolored = result;
            Colors = colors;
            return true;
        }

        private static void Paste(IndexedImage image, byte[] pixels, int left, int top)
        {
            for (int y = 0; y < Tile; y++) Buffer.BlockCopy(pixels, y * Tile, image.Pixels, (top + y) * image.Width + left, Tile);
        }

        private sealed class Part
        {
            public int Left, Top;

            /// <summary>-1 for the color behind everything.</summary>
            public int[] Colors;
            public List<int> Different;
            public bool IsExact;
        }

        private void UseColors(MapBackground background, IndexedImage now, ColorImage image, bool onlyClosest)
        {
            int firstRow = MapBackgrounds.FirstRow, endRow = firstRow + MapBackgrounds.OwnRows;
            var rows = Enumerable.Range(0, endRow).Select(r => Enumerable.Range(0, RowColors).Select(c => (int)background.Palette[r * RowColors + c].ToSnes()).ToArray()).ToArray();
            int behind = background.Palette[0].ToSnes();
            Closest = new IndexedImage(now.Width, now.Height);
            var parts = new List<Part>();
            var used = new bool[endRow * RowColors];
            // Maps repeat the same squares very often.
            var known = new Dictionary<string, KeyValuePair<byte[], bool>>();
            for (int top = 0; top < now.Height; top += Tile)
                for (int left = 0; left < now.Width; left += Tile)
                {
                    var colors = new int[Tile * Tile];
                    var before = MapBackground.Cut(now, left, top);
                    bool isSame = true;
                    for (int i = 0; i < colors.Length; i++)
                    {
                        int pixel = image.Pixels[(top + i / Tile) * image.Width + left + i % Tile];
                        colors[i] = (pixel >> 24 & 0xFF) < 128 || Snes(pixel) == behind ? -1 : Snes(pixel);
                        if (colors[i] != (before[i] == 0 || background.Palette[before[i]].ToSnes() == behind ? -1 : background.Palette[before[i]].ToSnes())) isSame = false;
                    }
                    var part = new Part { Left = left, Top = top, Colors = colors, Different = colors.Where(c => c >= 0).Distinct().ToList() };
                    parts.Add(part);
                    byte[] pixels;
                    int oldRow = before.Max() / RowColors;
                    string key = new string(colors.Select(c => (char)(c + 1)).ToArray()) + (char)oldRow;
                    if (isSame)
                    {
                        pixels = before;
                        part.IsExact = true;
                    }
                    else if (known.TryGetValue(key, out var found))
                    {
                        pixels = found.Key;
                        part.IsExact = found.Value;
                        if (!part.IsExact) Inexact++;
                    }
                    else
                    {
                        var order = Enumerable.Range(firstRow, MapBackgrounds.OwnRows).OrderBy(r => r != oldRow).ToList();
                        int? exact = order.Cast<int?>().FirstOrDefault(r => part.Different.All(c => Array.IndexOf(rows[r.Value], c, 1) > 0));
                        part.IsExact = exact != null;
                        int row = exact ?? order.OrderBy(r => part.Colors.Where(c => c >= 0).Sum(c => Distance(rows[r][Nearest(rows[r], c)], c))).First();
                        pixels = part.Colors.Select(c => c < 0 ? (byte)0 : (byte)(row * RowColors + Nearest(rows[row], c))).ToArray();
                        if (!part.IsExact) Inexact++;
                        known.Add(key, new KeyValuePair<byte[], bool>(pixels, part.IsExact));
                    }
                    if (part.IsExact) foreach (byte pixel in pixels) used[pixel] = true;
                    Paste(Closest, pixels, left, top);
                }
            if (onlyClosest || Inexact == 0) return;

            // New colors take the places of those which this map does not show anymore. The game itself changes some colors of one palette, so nothing new goes there.
            var places = Enumerable.Range(firstRow, MapBackgrounds.OwnRows).Where(r => r != MapBackgrounds.ChangingRow).ToList();
            var taken = places.ToDictionary(r => r, r => Enumerable.Range(1, RowColors - 1).Where(c => used[r * RowColors + c]).Select(c => rows[r][c]).Distinct().ToList());
            var chosen = new Dictionary<Part, int>();
            foreach (var part in parts.Where(p => !p.IsExact).OrderByDescending(p => p.Different.Count))
            {
                int row = places.Select(r => new { Row = r, Added = part.Different.Count(c => !taken[r].Contains(c)) })
                    .Where(r => taken[r.Row].Count + r.Added < RowColors).OrderBy(r => r.Added).ThenBy(r => taken[r.Row].Count).Select(r => r.Row).DefaultIfEmpty(-1).First();
                if (row < 0) return;
                taken[row].AddRange(part.Different.Where(c => !taken[row].Contains(c)));
                chosen.Add(part, row);
            }
            foreach (int row in places)
            {
                var added = new Queue<int>(taken[row].Where(c => !Enumerable.Range(1, RowColors - 1).Any(i => used[row * RowColors + i] && rows[row][i] == c)));
                for (int i = 1; i < RowColors && added.Count > 0; i++)
                    if (!used[row * RowColors + i]) rows[row][i] = added.Dequeue();
                // Two places can have had the same color.
                if (added.Count > 0) return;
            }
            Recolored = Closest.Clone();
            foreach (var part in chosen)
                Paste(Recolored, part.Key.Colors.Select(c => c < 0 ? (byte)0 : (byte)(part.Value * RowColors + Array.IndexOf(rows[part.Value], c, 1))).ToArray(), part.Key.Left, part.Key.Top);
            Colors = (Rgb[])background.Palette.Clone();
            for (int r = firstRow; r < endRow; r++)
                for (int c = 1; c < RowColors; c++) Colors[r * RowColors + c] = Rgb.FromSnes((ushort)rows[r][c]);
        }

        private static int Nearest(int[] row, int color) => Enumerable.Range(1, RowColors - 1).OrderBy(i => Distance(row[i], color)).First();

        internal static int Distance(int one, int other)
        {
            int red = (one & 31) - (other & 31), green = (one >> 5 & 31) - (other >> 5 & 31), blue = (one >> 10 & 31) - (other >> 10 & 31);
            // Eyes see green best.
            return red * red * 3 + green * green * 6 + blue * blue;
        }
    }
}
