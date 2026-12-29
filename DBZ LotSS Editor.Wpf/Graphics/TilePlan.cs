using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// Puts several pictures together from one small set of tiles. Pictures which stay the same keep their tiles.
    /// The others are cut again, in the way which needs the fewest new tiles.
    /// </summary>
    internal sealed class TilePlan
    {
        private const int Size = SpriteAssembly.Tile, Pixels = Size * Size;
        private const byte Hidden = 0xFF;
        private static readonly int[] Flips = { 0, 0x40, 0x80, 0xC0 };

        /// <summary>A piece whose tile is not decided yet. What other pieces cover does not matter and is marked as hidden.</summary>
        private sealed class Part
        {
            public SpritePiece Piece;
            public byte[] Pixels;
            public int OldTile = -1;
        }

        private readonly List<byte[]> _tiles = new List<byte[]>();
        private readonly bool[] _used;
        private readonly int _limit;
        private int _missing;

        /// <param name="tiles">The graphics as they are. Tiles behind the limit belong to something else and are never changed.</param>
        /// <param name="limit">How many tiles there can be.</param>
        /// <param name="isFree">True for the tiles which can get other graphics.</param>
        public TilePlan(byte[] tiles, int limit, Func<int, bool> isFree)
        {
            _limit = limit;
            int count = Math.Max(limit, tiles.Length / SpriteAssembly.BytesPerTile);
            _used = new bool[count];
            for (int i = 0; i < count; i++)
            {
                bool exists = (i + 1) * SpriteAssembly.BytesPerTile <= tiles.Length;
                _used[i] = exists && (i >= limit || !isFree(i));
                var pixels = new byte[Pixels];
                if (_used[i])
                    for (int p = 0; p < Pixels; p++) pixels[p] = SpriteAssembly.GetPixel(tiles, i, p % Size, p / Size);
                _tiles.Add(pixels);
            }
        }

        /// <summary>How many tiles do not fit.</summary>
        public int Missing => _missing;

        /// <summary>Adds a picture whose pieces and tile numbers stay. Returns false when it cannot be shown with them.</summary>
        public bool Pin(IndexedImage picture, SpriteBounds cell, IReadOnlyList<SpritePiece> pieces)
        {
            var parts = AtPieces(picture, cell, pieces, out bool isComplete, true);
            if (!isComplete) return false;
            foreach (var part in parts)
            {
                int tile = part.OldTile, flip = part.Piece.Attributes & 0xC0;
                if (tile >= _limit || _used[tile])
                {
                    if (!Matches(part.Pixels, _tiles[tile], flip)) return false;
                    continue;
                }
                _used[tile] = true;
                _tiles[tile] = Enumerable.Range(0, Pixels).Select(p => Value(part.Pixels[Flip(p, flip)])).ToArray();
            }
            return true;
        }

        /// <summary>Adds a picture. The result is only right when no tiles are missing.</summary>
        /// <param name="pieces">How a similar picture was put together. These places are used again if possible.</param>
        /// <param name="first">The first tile which this picture can use.</param>
        /// <param name="end">The one behind the last.</param>
        /// <param name="save">Always look for the way with the fewest tiles, even if the pieces would do.</param>
        public List<SpritePiece> Add(IndexedImage picture, SpriteBounds cell, IReadOnlyList<SpritePiece> pieces, int first, int end, bool save)
        {
            var best = AtPieces(picture, cell, pieces, out bool isComplete);
            if (save || !isComplete)
            {
                int attributes = pieces[0].Attributes & 0x3E;
                int Cost(List<Part> parts) => CountNew(parts, first, end) * 1000 + parts.Count;
                int cost = Cost(best);
                for (int offset = 0; offset < Pixels; offset++)
                    foreach (bool rows in new[] { true, false })
                    {
                        var parts = AtGrid(picture, cell, offset % Size, offset / Size, rows, attributes);
                        int other = Cost(parts);
                        if (other >= cost) continue;
                        best = parts;
                        cost = other;
                    }
            }
            if (best.Count == 0)
                // The game does not expect a picture without pieces, so an empty one stays.
                best.Add(new Part { Piece = new SpritePiece { Attributes = pieces[0].Attributes & 0x3E }, Pixels = new byte[Pixels] });

            var result = new List<SpritePiece>();
            foreach (var part in best)
            {
                var piece = part.Piece;
                int flip = piece.Attributes & 0xC0;
                if (!Find(part, first, end, out int tile, out int found))
                {
                    tile = part.OldTile >= first && part.OldTile < Math.Min(end, _limit) && !_used[part.OldTile] ? part.OldTile
                        : Enumerable.Range(first, Math.Max(0, Math.Min(end, _limit) - first)).Cast<int?>().FirstOrDefault(i => !_used[i.Value]) ?? -1;
                    if (tile < 0)
                    {
                        // Only to count them.
                        _missing++;
                        tile = _tiles.Count;
                        _tiles.Add(null);
                    }
                    else _used[tile] = true;
                    _tiles[tile] = Enumerable.Range(0, Pixels).Select(p => Value(part.Pixels[Flip(p, flip)])).ToArray();
                    found = flip;
                }
                result.Add(new SpritePiece { X = piece.X, Y = piece.Y, Tile = tile, Attributes = piece.Attributes & 0x3E | found });
            }
            return result;
        }

        /// <param name="minimum">The result has at least this many tiles.</param>
        public byte[] ToTiles(int minimum)
        {
            int last = Enumerable.Range(0, _limit).Where(i => _used[i]).DefaultIfEmpty(0).Max();
            var result = new byte[Math.Max(minimum, last + 1) * SpriteAssembly.BytesPerTile];
            for (int i = 0; i < result.Length / SpriteAssembly.BytesPerTile; i++)
                for (int p = 0; p < Pixels; p++) SpriteAssembly.SetPixel(result, i, p % Size, p / Size, _tiles[i][p]);
            return result;
        }

        private static byte Value(byte pixel) => pixel == Hidden ? (byte)0 : pixel;

        private static int Flip(int pixel, int flip) => pixel ^ ((flip & 0x40) != 0 ? Size - 1 : 0) ^ ((flip & 0x80) != 0 ? Pixels - Size : 0);

        private bool Find(Part part, int first, int end, out int tile, out int flip)
        {
            // The tile it had before is the best one, so that less is changed.
            var order = Enumerable.Range(0, _tiles.Count).Where(i => i >= _used.Length || _used[i] && (i == part.OldTile || i >= first && i < Math.Min(end, _limit)));
            if (part.OldTile >= 0) order = order.OrderBy(i => i != part.OldTile);
            foreach (int i in order)
                foreach (int f in Flips.OrderBy(f => f != (part.Piece.Attributes & 0xC0)))
                    if (Matches(part.Pixels, _tiles[i], f))
                    {
                        tile = i;
                        flip = f;
                        return true;
                    }
            tile = flip = 0;
            return false;
        }

        private static bool Matches(byte[] wanted, byte[] tile, int flip)
        {
            for (int p = 0; p < Pixels; p++)
                if (wanted[p] != Hidden && wanted[p] != tile[Flip(p, flip)]) return false;
            return true;
        }

        private int CountNew(List<Part> parts, int first, int end)
        {
            var added = new List<byte[]>();
            foreach (var part in parts)
            {
                if (Find(part, first, end, out _, out _) || added.Any(a => Flips.Any(f => Matches(part.Pixels, a, f)))) continue;
                added.Add(part.Pixels.Select(Value).ToArray());
            }
            return added.Count;
        }

        /// <summary>Uses the places of the given pieces, and more pieces for whatever is outside of them.</summary>
        private static List<Part> AtPieces(IndexedImage picture, SpriteBounds cell, IReadOnlyList<SpritePiece> pieces, out bool isComplete, bool keepEmpty = false)
        {
            var rest = picture.Clone();
            var parts = new List<Part>();
            // From the top down: a pixel belongs to the first piece which can show it.
            for (int i = pieces.Count - 1; i >= 0; i--)
            {
                var pixels = new byte[Pixels];
                bool isEmpty = true;
                for (int p = 0; p < Pixels; p++)
                {
                    int x = pieces[i].X - cell.Left + p % Size, y = pieces[i].Y - cell.Top + p / Size;
                    if (x < 0 || y < 0 || x >= picture.Width || y >= picture.Height) continue;
                    int at = y * picture.Width + x;
                    if (picture.Pixels[at] == 0) continue;
                    if (rest.Pixels[at] == 0)
                    {
                        pixels[p] = Hidden;
                        continue;
                    }
                    pixels[p] = rest.Pixels[at];
                    rest.Pixels[at] = 0;
                    isEmpty = false;
                }
                if (!isEmpty || keepEmpty) parts.Add(new Part { Piece = pieces[i], Pixels = pixels, OldTile = pieces[i].Tile });
            }
            parts.Reverse();
            var more = AtGrid(rest, cell, 0, 0, true, pieces[0].Attributes & 0x3E);
            isComplete = more.Count == 0;
            // Behind the others, whose hidden pixels may not really be empty.
            parts.InsertRange(0, more);
            return parts;
        }

        /// <param name="rows">Every row starts where something is drawn. Otherwise the pieces are on a fixed grid.</param>
        private static List<Part> AtGrid(IndexedImage picture, SpriteBounds cell, int offsetX, int offsetY, bool rows, int attributes)
        {
            var parts = new List<Part>();
            for (int top = -offsetY; top < picture.Height; top += Size)
                for (int left = -offsetX; left < picture.Width;)
                {
                    var pixels = new byte[Pixels];
                    bool isEmpty = true, isColumnEmpty = true;
                    for (int p = 0; p < Pixels; p++)
                    {
                        int x = left + p % Size, y = top + p / Size;
                        if (x < 0 || y < 0 || x >= picture.Width || y >= picture.Height) continue;
                        pixels[p] = picture.Pixels[y * picture.Width + x];
                        if (pixels[p] == 0) continue;
                        isEmpty = false;
                        if (p % Size == 0) isColumnEmpty = false;
                    }
                    if (rows && isColumnEmpty && (isEmpty || left >= 0))
                    {
                        left++;
                        continue;
                    }
                    if (!isEmpty) parts.Add(new Part { Piece = new SpritePiece { X = left + cell.Left, Y = top + cell.Top, Attributes = attributes }, Pixels = pixels });
                    left += Size;
                }
            return parts;
        }
    }
}
