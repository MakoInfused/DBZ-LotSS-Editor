using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// The picture of a map. It is made of screens with 16 x 16 blocks, these are made of 2 x 2 tiles, and all outdoor maps share the blocks, the tiles
    /// and most of the screens. Here it is taken apart into tiles, with everything the game knows about each place.
    /// </summary>
    internal sealed class MapBackground
    {
        public const int ScreenTiles = 32, Tile = 8, ColorCount = 128, RowColors = 16;
        private const int FlipX = 0x4000, FlipY = 0x8000, TileBits = 0x3FF, RowShift = 10, RowBits = 7;

        /// <summary>Size in screens of 256 x 256 pixels.</summary>
        public int Columns, Rows;

        /// <summary>The tiles as 64 colors each.</summary>
        public List<byte[]> Tiles;

        /// <summary>For every place of 8 x 8 pixels: which tile, how it is turned, and its colors.</summary>
        public int[] Words;

        /// <summary>For every place of 8 x 8 pixels: whether somebody can walk there.</summary>
        public byte[] Collision;

        /// <summary>For every place of 16 x 16 pixels: how it is to walk there.</summary>
        public byte[] Ground;

        /// <summary>The eight palettes. The first color of each is the one behind everything.</summary>
        public Rgb[] Palette;

        public int Width => Columns * ScreenTiles;
        public int Height => Rows * ScreenTiles;

        /// <summary>The tile at a place, turned the way it is shown, with the palette in the upper bits.</summary>
        public byte[] Pixels(int word)
        {
            var tile = (word & TileBits) < Tiles.Count ? Tiles[word & TileBits] : new byte[Tile * Tile];
            int turn = Turn(word), row = (word >> RowShift & RowBits) * RowColors;
            var pixels = new byte[tile.Length];
            for (int i = 0; i < pixels.Length; i++)
                if (tile[i ^ turn] is byte color && color != 0) pixels[i] = (byte)(row + color);
            return pixels;
        }

        private static int Turn(int word) => ((word & FlipX) != 0 ? Tile - 1 : 0) ^ ((word & FlipY) != 0 ? Tile * (Tile - 1) : 0);

        public IndexedImage Render()
        {
            var image = new IndexedImage(Width * Tile, Height * Tile);
            var known = new Dictionary<int, byte[]>();
            for (int i = 0; i < Words.Length; i++)
            {
                if (!known.TryGetValue(Words[i], out var pixels)) known.Add(Words[i], pixels = Pixels(Words[i]));
                for (int y = 0; y < Tile; y++) Buffer.BlockCopy(pixels, y * Tile, image.Pixels, (i / Width * Tile + y) * image.Width + i % Width * Tile, Tile);
            }
            return image;
        }

        public static byte[] Cut(IndexedImage image, int left, int top)
        {
            var pixels = new byte[Tile * Tile];
            for (int y = 0; y < Tile; y++) Buffer.BlockCopy(image.Pixels, (top + y) * image.Width + left, pixels, y * Tile, Tile);
            return pixels;
        }

        /// <summary>How many different tiles are on this map.</summary>
        public int CountTiles() => Words.Select(w => w & TileBits).Distinct().Count();

        #region Tiles and blocks

        /// <summary>How many tiles are next to each other on the picture of all tiles.</summary>
        private const int SheetTiles = 16;

        /// <summary>Tiles in a block, in one direction.</summary>
        public const int BlockTiles = 2;
        public const int Block = BlockTiles * Tile;

        /// <summary>The palette of each tile, which is the one it has most often on this map. Tiles which are not on it get the first one of the map.</summary>
        private int[] FindRows()
        {
            var rows = Enumerable.Repeat(MapBackgrounds.FirstRow, Tiles.Count).ToArray();
            foreach (var tile in Words.GroupBy(w => w & TileBits).Where(t => t.Key < rows.Length))
                rows[tile.Key] = tile.GroupBy(w => w >> RowShift & RowBits).OrderByDescending(r => r.Count()).First().Key;
            return rows;
        }

        /// <summary>All tiles, as they are stored.</summary>
        public IndexedImage RenderTiles()
        {
            var image = new IndexedImage(SheetTiles * Tile, (Tiles.Count + SheetTiles - 1) / SheetTiles * Tile);
            var rows = FindRows();
            for (int i = 0; i < Tiles.Count * Tile * Tile; i++)
            {
                byte color = Tiles[i / (Tile * Tile)][i % (Tile * Tile)];
                if (color != 0) image.Pixels[ToSheet(i)] = (byte)(rows[i / (Tile * Tile)] * RowColors + color);
            }
            return image;
        }

        /// <summary>Where a pixel of a tile is on the picture of all tiles.</summary>
        private static int ToSheet(int pixel)
        {
            int tile = pixel / (Tile * Tile), place = pixel % (Tile * Tile);
            return (tile / SheetTiles * Tile + place / Tile) * SheetTiles * Tile + tile % SheetTiles * Tile + place % Tile;
        }

        /// <summary>Takes the tiles from an edited picture of all tiles. Each one keeps its palette.</summary>
        /// <param name="inexact">How many tiles have a color which is not in their palette. They get the closest one.</param>
        /// <returns>How many tiles are different.</returns>
        public int ReadTiles(ColorImage image, out int inexact)
        {
            var rows = FindRows();
            var tiles = Tiles.Select(t => (byte[])t.Clone()).ToList();
            var wrong = new HashSet<int>();
            int behind = Palette[0].ToSnes();
            for (int i = 0; i < tiles.Count * Tile * Tile; i++)
            {
                int tile = i / (Tile * Tile), place = i % (Tile * Tile), first = rows[tile] * RowColors, pixel = image.Pixels[ToSheet(i)];
                int color = (pixel >> 24 & 0xFF) < 128 ? behind : ColorImage.Unpack(pixel).ToSnes(), before = tiles[tile][place];
                // Two places of a palette can have the same color.
                if (color == (before == 0 ? behind : Palette[first + before].ToSnes())) continue;
                int found = color == behind ? 0 : Enumerable.Range(1, RowColors - 1).FirstOrDefault(c => Palette[first + c].ToSnes() == color);
                if (found == 0 && color != behind)
                {
                    found = Enumerable.Range(1, RowColors - 1).OrderBy(c => BackgroundImport.Distance(Palette[first + c].ToSnes(), color)).First();
                    wrong.Add(tile);
                }
                tiles[tile][place] = (byte)found;
            }
            inexact = wrong.Count;
            int changed = tiles.Where((t, i) => !t.SequenceEqual(Tiles[i])).Count();
            Tiles = tiles;
            return changed;
        }

        private int At(int block, int part) => (block / (Width / BlockTiles) * BlockTiles + part / BlockTiles) * Width + block % (Width / BlockTiles) * BlockTiles + part % BlockTiles;

        /// <summary>How many places for blocks the map has. They are counted from left to right and then down.</summary>
        public int BlockCount => Words.Length / (BlockTiles * BlockTiles);
        public int BlocksPerRow => Width / BlockTiles;

        /// <summary>The four tiles at a place.</summary>
        public int[] ReadBlock(int place) => Enumerable.Range(0, BlockTiles * BlockTiles).Select(i => Words[At(place, i)]).ToArray();

        /// <summary>All places with a block which looks like this.</summary>
        public List<int> FindBlocks(int[] block) => Enumerable.Range(0, BlockCount).Where(p => !block.Where((w, i) => Words[At(p, i)] != w).Any()).ToList();

        /// <summary>The different blocks of this map, the most common ones first.</summary>
        public List<int[]> ListBlocks() => Enumerable.Range(0, BlockCount).Select(ReadBlock).GroupBy(b => (long)b[0] << 48 | (long)b[1] << 32 | (long)b[2] << 16 | (long)b[3])
            .OrderByDescending(b => b.Count()).Select(b => b.First()).ToList();

        public void WriteBlock(IEnumerable<int> places, int[] block)
        {
            foreach (int place in places)
                for (int i = 0; i < block.Length; i++) Words[At(place, i)] = block[i];
        }

        public IndexedImage RenderBlock(int[] block)
        {
            var image = new IndexedImage(Block, Block);
            for (int i = 0; i < block.Length; i++)
            {
                var pixels = Pixels(block[i]);
                for (int y = 0; y < Tile; y++) Buffer.BlockCopy(pixels, y * Tile, image.Pixels, (i / BlockTiles * Tile + y) * Block + i % BlockTiles * Tile, Tile);
            }
            return image;
        }

        /// <summary>What is stored for one tile of a block.</summary>
        public static int TileOf(int word) => word & TileBits;
        public static int RowOf(int word) => word >> RowShift & RowBits;
        public static bool IsFlippedX(int word) => (word & FlipX) != 0;
        public static bool IsFlippedY(int word) => (word & FlipY) != 0;
        public static int WithTile(int word, int tile) => word & ~TileBits | tile;
        public static int WithRow(int word, int row) => word & ~(RowBits << RowShift) | row << RowShift;
        public static int WithFlip(int word, bool x, bool y) => word & ~(FlipX | FlipY) | (x ? FlipX : 0) | (y ? FlipY : 0);

        #endregion

        /// <summary>Changes the picture. Places which look the same keep their tiles, and tiles which are not on this map anymore are used for the new ones.</summary>
        /// <param name="image">Colors with the palette in the upper bits. A tile can only have one palette.</param>
        /// <returns>How many tiles it needs. When there are more than the maximum, nothing was changed.</returns>
        public int Draw(IndexedImage image, int maximum)
        {
            var words = (int[])Words.Clone();
            var changed = new List<int>();
            var known = new Dictionary<int, byte[]>();
            for (int i = 0; i < words.Length; i++)
            {
                if (!known.TryGetValue(words[i], out var old)) known.Add(words[i], old = Pixels(words[i]));
                if (!old.SequenceEqual(Cut(image, i % Width * Tile, i / Width * Tile))) changed.Add(i);
            }

            var tiles = Tiles.Select(t => t).ToList();
            var isUsed = new bool[Math.Max(maximum, tiles.Count)];
            var isChanged = new HashSet<int>(changed);
            for (int i = 0; i < words.Length; i++)
                if (!isChanged.Contains(i)) isUsed[words[i] & TileBits] = true;

            // Used tiles go first, so that the others stay free for new ones.
            var places = new Dictionary<string, int>();
            void Remember(int tile)
            {
                foreach (int flip in new[] { 0, FlipX, FlipY, FlipX | FlipY })
                {
                    int turn = Turn(flip);
                    string key = Key(Enumerable.Range(0, Tile * Tile).Select(p => tiles[tile][p ^ turn]));
                    if (!places.ContainsKey(key)) places.Add(key, tile | flip);
                }
            }
            foreach (int i in Enumerable.Range(0, tiles.Count).OrderByDescending(i => isUsed[i])) Remember(i);

            var missing = new List<KeyValuePair<int, byte[]>>();
            foreach (int i in changed)
            {
                var pixels = Cut(image, i % Width * Tile, i / Width * Tile);
                int row = pixels.Where(p => p % RowColors != 0).Select(p => p / RowColors).DefaultIfEmpty(words[i] >> RowShift & RowBits).First();
                var colors = pixels.Select(p => (byte)(p % RowColors)).ToArray();
                // Without the bits for the tile, how it is turned, and the palette.
                words[i] = words[i] & 0x2000 | row << RowShift;
                if (!places.TryGetValue(Key(colors), out int found))
                {
                    missing.Add(new KeyValuePair<int, byte[]>(i, colors));
                    continue;
                }
                isUsed[found & TileBits] = true;
                words[i] |= found;
            }

            places.Clear();
            int next = 0, count = isUsed.Count(u => u);
            foreach (var place in missing)
            {
                if (!places.TryGetValue(Key(place.Value), out int tile))
                {
                    while (next < maximum && isUsed[next]) next++;
                    count++;
                    if (next < maximum)
                    {
                        while (tiles.Count <= next) tiles.Add(new byte[Tile * Tile]);
                        tiles[next] = place.Value;
                        isUsed[next] = true;
                        Remember(next);
                        tile = next;
                    }
                    else
                    {
                        // Only to count them.
                        tiles.Add(place.Value);
                        Remember(tiles.Count - 1);
                        tile = 0;
                    }
                }
                words[place.Key] |= tile;
            }
            if (count > maximum) return count;
            Tiles = tiles;
            Words = words;
            return count;
        }

        private static string Key(IEnumerable<byte> colors) => new string(colors.Select(c => (char)('A' + c)).ToArray());
    }
}
