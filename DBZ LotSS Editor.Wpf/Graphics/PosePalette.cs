using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>The palette of a pose in the ROM, and what else is shown with it.</summary>
    public sealed class PosePalette
    {
        /// <param name="list">The list with the names of the palettes.</param>
        /// <param name="bank">Added to the addresses in the list.</param>
        /// <param name="others">The names of everything else which is shown with these colors.</param>
        public PosePalette(string list, int bank, int address, IEnumerable<string> others) : this(list, bank, new[] { address }, others) { }

        public PosePalette(string list, int bank, IReadOnlyList<int> addresses, IEnumerable<string> others)
        {
            Addresses = addresses;
            Others = others.Where(o => !string.IsNullOrEmpty(o)).Distinct().ToList();
            var all = DefinitionCatalog.Get(list).Items.Where(i => i.Address.HasValue).Select(i => new { Address = i.Address.Value + bank, i.Name }).ToList();
            Name = all.FirstOrDefault(i => i.Address == addresses[0])?.Name ?? HexConvert.ToAddress(addresses[0]);
            // Some palettes are shorter, and the next one starts right behind them.
            int next = all.Select(i => i.Address).Where(a => a > addresses[0]).DefaultIfEmpty(int.MaxValue).Min();
            Length = (int)Math.Min(16L, ((long)next - addresses[0]) / 2);
        }

        public string Name { get; }

        /// <summary>Headerless offsets. The game can have several copies of the same palette.</summary>
        public IReadOnlyList<int> Addresses { get; }
        public int Length { get; }
        public IReadOnlyList<string> Others { get; }

        /// <summary>Where the others are in the list of their sprites. Empty when they are not in a single list.</summary>
        public IReadOnlyList<int> Users { get; set; } = new int[0];

        /// <summary>When the others are shown with it, for example "while Goku leads the party". Null for always.</summary>
        public string When { get; set; }

        /// <summary>Colors which should stay if possible.</summary>
        public IReadOnlyList<int> Keep { get; set; } = new int[0];

        /// <summary>Set when the sprite can get a palette which it does not share.</summary>
        public OwnPalette Own { get; set; }
    }

    /// <summary>A way to give a sprite its own palette.</summary>
    public sealed class OwnPalette
    {
        public string Text { get; set; }
        public string Hint { get; set; }

        /// <summary>Changes the ROM, and returns where the palette is then.</summary>
        public Func<IReadOnlyList<int>> Create { get; set; }
    }

    /// <summary>
    /// The colors of an edited spritesheet which are not in the palettes yet. New colors get the places of others which the pictures do not use.
    /// What was there already keeps its place, so that everything else with the same palette changes as little as possible.
    /// </summary>
    public sealed class PaletteImport
    {
        public sealed class NewPalette
        {
            public PosePalette Source { get; internal set; }
            public Rgb[] Before { get; internal set; }
            public Rgb[] Colors { get; internal set; }

            /// <summary>How many colors of the image are new.</summary>
            public int Added { get; internal set; }
        }

        private const int Transparent = 0;

        /// <summary>The palettes which change.</summary>
        public IReadOnlyList<NewPalette> Palettes { get; private set; }

        /// <summary>The poses for the new palettes. Null for the ones which stay the same.</summary>
        public IReadOnlyList<IndexedImage> Pictures { get; private set; }

        /// <summary>The poses for the old palettes, with the closest colors.</summary>
        public IReadOnlyList<IndexedImage> ClosestPictures { get; private set; }

        /// <summary>Returns null when all colors are there already. Throws <see cref="FormatException"/> when there are too many.</summary>
        /// <param name="image">The spritesheet. Transparent pixels have no alpha.</param>
        /// <param name="indexes">The place of every pixel in the palette of the image, or null when it had none.</param>
        /// <param name="isOwn">The palette will not be shared, so that no color has to stay for others.</param>
        public static PaletteImport Create(PoseSheet sheet, IReadOnlyList<Pose> poses, ColorImage image, byte[] indexes, bool isOwn = false)
        {
            sheet.CheckSize(image.Width, image.Height);
            var pixels = new List<Pixel[]>();
            for (int i = 0; i < poses.Count; i++)
            {
                // In an image without a palette, a color which changed is where the old one is now.
                var now = indexes == null ? poses[i].Render(sheet.Cell).Pixels : null;
                int left = i % sheet.Columns * sheet.Cell.Width, top = i / sheet.Columns * sheet.Cell.Height;
                pixels.Add(Enumerable.Range(0, sheet.Cell.Width * sheet.Cell.Height).Select(p =>
                {
                    int at = (top + p / sheet.Cell.Width) * image.Width + left + p % sheet.Cell.Width;
                    return (image.Pixels[at] >> 24 & 0xFF) < 128 ? new Pixel { Color = -1 }
                        : new Pixel { Color = ColorImage.Unpack(image.Pixels[at]).ToSnes(), Index = indexes == null ? now[p] : indexes[at] };
                }).ToArray());
            }

            var palettes = new List<NewPalette>();
            var colors = poses.Select(p => p.Palette).ToArray();
            foreach (var group in Enumerable.Range(0, poses.Count).Where(i => poses[i].PaletteSource != null).GroupBy(i => poses[i].PaletteSource.Addresses[0]))
            {
                var palette = CreatePalette(poses[group.First()], group.SelectMany(i => pixels[i]).Where(p => p.Color >= 0).ToList(), isOwn);
                if (palette == null) continue;
                palettes.Add(palette);
                foreach (int i in group) colors[i] = palette.Colors;
            }
            if (palettes.Count == 0) return null;
            return new PaletteImport
            {
                Palettes = palettes,
                Pictures = poses.Select((p, i) => Convert(p, sheet.Cell, pixels[i], colors[i], false)).ToList(),
                ClosestPictures = poses.Select((p, i) => Convert(p, sheet.Cell, pixels[i], p.Palette, true)).ToList()
            };
        }

        private struct Pixel
        {
            /// <summary>As the console stores it, or -1.</summary>
            public int Color;
            public int Index;
        }

        private static NewPalette CreatePalette(Pose pose, List<Pixel> pixels, bool isOwn)
        {
            var source = pose.PaletteSource;
            var keep = isOwn && source.Own != null ? new int[0] : source.Keep;
            var before = pose.Palette;
            var places = Enumerable.Range(1, before.Length - 1).ToList();
            var used = pixels.GroupBy(p => p.Color).OrderByDescending(g => g.Count()).ToList();
            var known = new HashSet<int>(places.Select(p => (int)before[p].ToSnes()));
            var added = used.Where(g => !known.Contains(g.Key)).ToList();
            if (added.Count == 0) return null;

            // One place is enough for a color which is there twice.
            var taken = new HashSet<int>(used.Where(g => known.Contains(g.Key)).Select(g => places.First(p => before[p].ToSnes() == g.Key)));
            var free = places.Where(p => p < source.Length && !taken.Contains(p)).ToList();
            if (added.Count > free.Count)
                throw new FormatException($"The image uses {used.Count} colors for “{source.Name}”, but there is only room for {taken.Count + free.Count}, besides the transparent one. Use fewer colors.");

            var colors = (Rgb[])before.Clone();
            // Colors which only changed stay where they were, if the image still tells where that was.
            var rest = new List<Rgb>();
            foreach (var color in added)
            {
                var value = Rgb.FromSnes((ushort)color.Key);
                int index = color.GroupBy(p => p.Index).OrderBy(g => g.Key == Transparent).ThenByDescending(g => g.Count()).First().Key;
                if (index != Transparent && free.Contains(index) && !keep.Contains(index))
                {
                    colors[index] = value;
                    free.Remove(index);
                }
                else rest.Add(value);
            }
            foreach (var value in rest)
            {
                int place = free.OrderBy(p => keep.Contains(p)).ThenBy(p => Distance(before[p], value)).First();
                colors[place] = value;
                free.Remove(place);
            }
            return new NewPalette { Source = source, Before = before, Colors = colors, Added = added.Count };
        }

        private static int Distance(Rgb a, Rgb b) => (a.R - b.R) * (a.R - b.R) * 3 + (a.G - b.G) * (a.G - b.G) * 6 + (a.B - b.B) * (a.B - b.B);

        private static IndexedImage Convert(Pose pose, SpriteBounds cell, Pixel[] pixels, Rgb[] palette, bool closest)
        {
            var current = pose.Render(cell);
            var picture = new IndexedImage(cell.Width, cell.Height);
            int perPalette = TileCodec.Colors(pose.Encoding);
            // The first color of every palette is transparent.
            var places = Enumerable.Range(1, palette.Length - 1).Where(p => p % perPalette != 0).ToList();
            var found = new Dictionary<int, byte>();
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].Color < 0) continue;
                byte now = current.Pixels[i];
                if (now != Transparent && palette[now].ToSnes() == pixels[i].Color)
                {
                    picture.Pixels[i] = now;
                    continue;
                }
                if (!found.TryGetValue(pixels[i].Color, out byte place))
                {
                    var color = Rgb.FromSnes((ushort)pixels[i].Color);
                    place = (byte)places.FirstOrDefault(p => palette[p].ToSnes() == pixels[i].Color);
                    if (place == 0 && closest) place = (byte)places.OrderBy(p => Distance(palette[p], color)).First();
                    if (place == 0) throw new FormatException($"{pose.Name} uses the color {color}, which is not in its palette.");
                    found.Add(pixels[i].Color, place);
                }
                picture.Pixels[i] = place;
            }
            return picture.Pixels.SequenceEqual(current.Pixels) ? null : picture;
        }

        /// <summary>
        /// Makes the background of an image transparent, which image tools store in different ways.
        /// </summary>
        /// <param name="palette">The palette of the image, or null.</param>
        /// <param name="current">The palette of the sprite. Its first color is the background of exported images.</param>
        public static void ClearBackground(ColorImage image, byte[] indexes, IReadOnlyList<Rgb> palette, Rgb[] current)
        {
            if (indexes != null)
            {
                // The first color, but some tools sort the palette when they save.
                int background = Enumerable.Range(0, palette.Count).Where(i => indexes.Contains((byte)i) && palette[i].ToSnes() == current[0].ToSnes()).DefaultIfEmpty(0).First();
                for (int i = 0; i < indexes.Length; i++)
                    if (indexes[i] == background) image.Pixels[i] = 0;
                return;
            }
            if (image.Pixels.Any(p => (p >> 24 & 0xFF) < 128)) return;
            // Without transparency: the color in all corners.
            int corner = image.Pixels[0];
            if (image.Pixels[image.Width - 1] != corner || image.Pixels[image.Pixels.Length - 1] != corner || image.Pixels[image.Pixels.Length - image.Width] != corner) return;
            for (int i = 0; i < image.Pixels.Length; i++)
                if (image.Pixels[i] == corner) image.Pixels[i] = 0;
        }
    }
}
