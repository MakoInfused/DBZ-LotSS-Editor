using System;
using System.Collections.Generic;
using System.IO;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// The compression of DBZ - Super Saiya Densetsu, based on the LUA scripts by BahaBulle/Hiei.
    /// A block starts with its uncompressed size. Every control byte describes 8 entries, lowest bit first:
    /// 1 is a literal byte, 0 is a 12 bit distance and a 4 bit length - 3.
    /// </summary>
    public sealed class Lz77Rle : ITileCompression
    {
        /// <summary>For the controls of the toolkit.</summary>
        public static readonly Lz77Rle Format = new Lz77Rle();

        /// <summary>The same without the order of the bytes for tiles, as the game has it for maps and other data.</summary>
        public static readonly Lz77Rle Data = new Lz77Rle(true);

        private readonly bool _isData;

        private Lz77Rle(bool isData = false) => _isData = isData;

        List<CompressedBlock> ITileCompression.Decompress(byte[] data, int offset, int maximumOutput, bool single) => !_isData ? Decompress(data, offset, maximumOutput, single)
            : Decompress(data, offset, maximumOutput, single).ConvertAll(b => new CompressedBlock(b.Offset, b.CompressedLength, Deinterleave(b.Data)));

        byte[] ITileCompression.Compress(byte[] tiles) => _isData ? CompressData(tiles) : Compress(tiles);

        private const int MinimumMatch = 3;
        private const int MaximumMatch = 18;
        private const int MaximumDistance = 0xFFF;

        /// <summary>Decompresses the blocks which follow each other from <paramref name="offset"/> on.</summary>
        public static List<CompressedBlock> Decompress(byte[] data, int offset, int maximumOutput, bool single)
        {
            var blocks = new List<CompressedBlock>();
            int position = offset, output = 0;
            while (position + 2 <= data.Length && output < maximumOutput)
            {
                int size = data[position] | data[position + 1] << 8;
                if (size == 0x0000 || size == 0xFFFF)
                {
                    position += 2;
                    continue;
                }

                var tiles = TryDecompressBlock(data, position + 2, size, out int end);
                if (tiles == null) break;
                blocks.Add(new CompressedBlock(position - offset, end - position, Interleave(tiles)));
                position = end;
                output += size;
                if (single) break;
            }
            return blocks;
        }

        private static byte[] TryDecompressBlock(byte[] data, int position, int size, out int end)
        {
            var output = new byte[size];
            int write = 0;
            end = position;
            while (write < size)
            {
                if (position >= data.Length) return null;
                int control = data[position++];
                for (int i = 0; i < 8 && write < size; i++, control >>= 1)
                {
                    if ((control & 1) != 0)
                    {
                        if (position >= data.Length) return null;
                        output[write++] = data[position++];
                        continue;
                    }

                    if (position + 2 > data.Length) return null;
                    int entry = data[position] | data[position + 1] << 8;
                    position += 2;
                    int length = (entry & 0xF) + MinimumMatch;
                    int source = write - (entry >> 4);
                    if (write + length > size) return null;
                    // Everything before the start of the block reads as zero.
                    for (; length > 0; length--, source++)
                        output[write++] = source < 0 ? (byte)0 : output[source];
                }
            }
            end = position;
            return output;
        }

        /// <summary>Decompresses data which is not made of tiles, such as a map.</summary>
        public static byte[] DecompressData(byte[] data, int offset)
        {
            if (offset < 0 || offset + 2 > data.Length) return null;
            int size = data[offset] | data[offset + 1] << 8;
            return TryDecompressBlock(data, offset + 2, size, out _);
        }

        /// <summary>Compresses data which is not made of tiles. The length has to be a multiple of 16.</summary>
        public static byte[] CompressData(byte[] data) => Compress(Interleave(data));

        public static byte[] Compress(byte[] tiles)
        {
            if (tiles.Length > 0x7FFF) throw new ArgumentException("A block cannot be larger than 32 KB.");
            var data = Deinterleave(tiles);
            var output = new MemoryStream();
            output.WriteByte((byte)data.Length);
            output.WriteByte((byte)(data.Length >> 8));

            // Positions by the three bytes found there, newest last.
            var index = new Dictionary<int, List<int>>();
            var lengths = new int[data.Length];
            var distances = new int[data.Length];
            for (int i = 0; i + MinimumMatch <= data.Length; i++)
            {
                lengths[i] = FindMatch(data, i, index, out distances[i]);
                int key = Key(data, i);
                if (!index.TryGetValue(key, out var positions)) index[key] = positions = new List<int>();
                positions.Add(i);
            }

            // Taking the longest match is not always the best, so every way to go on is compared, from the end to the start.
            // With its control bit a literal has 9 bits, a match has 17.
            var bits = new int[data.Length + 1];
            var steps = new int[data.Length];
            for (int i = data.Length - 1; i >= 0; i--)
            {
                bits[i] = bits[i + 1] + 9;
                steps[i] = 1;
                for (int length = MinimumMatch; length <= lengths[i]; length++)
                {
                    if (bits[i + length] + 17 > bits[i]) continue;
                    bits[i] = bits[i + length] + 17;
                    steps[i] = length;
                }
            }

            var entries = new List<byte>();
            int control = 0, count = 0, position = 0;
            while (position < data.Length)
            {
                int length = steps[position];
                if (length >= MinimumMatch)
                {
                    int entry = distances[position] << 4 | length - MinimumMatch;
                    entries.Add((byte)entry);
                    entries.Add((byte)(entry >> 8));
                }
                else
                {
                    control |= 1 << count;
                    entries.Add(data[position]);
                }
                position += length;

                if (++count == 8 || position >= data.Length)
                {
                    output.WriteByte((byte)control);
                    output.Write(entries.ToArray(), 0, entries.Count);
                    entries.Clear();
                    control = count = 0;
                }
            }
            return output.ToArray();
        }

        private static int Key(byte[] data, int position) => data[position] | data[position + 1] << 8 | data[position + 2] << 16;

        private static int FindMatch(byte[] data, int position, Dictionary<int, List<int>> index, out int distance)
        {
            distance = 0;
            int best = 0, limit = Math.Min(MaximumMatch, data.Length - position);
            // Zeros can be taken from in front of the block. The game does this too, with up to 18 bytes.
            if (position + MaximumMatch <= MaximumDistance)
            {
                while (best < limit && data[position + best] == 0) best++;
                if (best < MinimumMatch) best = 0;
                else distance = position + best;
            }
            if (best == limit || position + MinimumMatch > data.Length || !index.TryGetValue(Key(data, position), out var positions)) return best;
            for (int i = positions.Count - 1; i >= 0 && position - positions[i] <= MaximumDistance; i--)
            {
                int length = MinimumMatch;
                while (length < limit && data[positions[i] + length] == data[position + length]) length++;
                if (length <= best) continue;
                best = length;
                distance = position - positions[i];
                if (best == limit) break;
            }
            return best;
        }

        // The game stores the two halves of every 16 bytes separately.
        private static byte[] Interleave(byte[] data)
        {
            var output = new byte[data.Length];
            for (int block = 0; block + 16 <= data.Length; block += 16)
                for (int i = 0; i < 8; i++)
                {
                    output[block + i * 2] = data[block + i];
                    output[block + i * 2 + 1] = data[block + i + 8];
                }
            return output;
        }

        private static byte[] Deinterleave(byte[] data)
        {
            var output = new byte[data.Length];
            for (int block = 0; block + 16 <= data.Length; block += 16)
                for (int i = 0; i < 8; i++)
                {
                    output[block + i] = data[block + i * 2];
                    output[block + i + 8] = data[block + i * 2 + 1];
                }
            return output;
        }
    }
}
