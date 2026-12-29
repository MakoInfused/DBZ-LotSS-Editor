using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// The compact list of pieces which is read by the routine at $85:BF70. Pieces are y, tile, (attributes,) x.
    /// $80 ends the list. $81 and $84 set the attributes for what follows, $83 stores them with every piece.
    /// $82 n starts a run of tiles from n down to 0, which leaves out the tile numbers.
    /// </summary>
    internal static class PlacementStream
    {
        private const int End = 0x80, Mirrored = 0x81, Run = 0x82, Explicit = 0x83, Normal = 0x84;
        private const int NormalAttributes = 0x30, MirroredAttributes = 0x70;

        /// <summary>Returns null when there is no valid list at this file offset.</summary>
        public static List<SpritePiece> Read(byte[] data, int offset, out int length)
        {
            var pieces = new List<SpritePiece>();
            int position = offset, attributes = NormalAttributes;
            length = 0;
            for (int safety = 0; safety < 0x100; safety++)
            {
                if (position >= data.Length) return null;
                int command = data[position];
                if (command == End)
                {
                    length = position + 1 - offset;
                    return pieces;
                }
                if (command == Mirrored || command == Normal || command == Explicit)
                {
                    attributes = command == Mirrored ? MirroredAttributes : command == Normal ? NormalAttributes : -1;
                    position++;
                    continue;
                }

                bool run = command == Run;
                int size = (run ? 2 : 3) + (attributes < 0 ? 1 : 0), first = run ? data[Math.Min(position + 1, data.Length - 1)] : 0;
                if (run) position += 2;
                for (int tile = first; tile >= 0; tile--, position += size)
                {
                    if (position + size > data.Length) return null;
                    int next = position + 1;
                    int number = run ? tile : data[next++];
                    int value = attributes < 0 ? data[next++] : attributes;
                    pieces.Add(new SpritePiece { Y = (sbyte)data[position], X = (sbyte)data[next], Tile = number | (value & 1) << 8, Attributes = value & 0xFE });
                }
            }
            return null;
        }

        /// <summary>Finds the shortest way to store the pieces.</summary>
        public static byte[] Write(IReadOnlyList<SpritePiece> pieces)
        {
            foreach (var piece in pieces)
                if (piece.X < -128 || piece.X > 127 || piece.Y < -128 || piece.Y > 127 || piece.Tile < 0 || piece.Tile > 0x1FF)
                    throw new InvalidOperationException("A piece is too far away from the origin.");

            int[] modes = { Normal, Mirrored, Explicit };
            int Value(int i) => pieces[i].Attributes & 0xFE | pieces[i].Tile >> 8;
            bool Fits(int i, int mode) => mode == Explicit || Value(i) == (mode == Normal ? NormalAttributes : MirroredAttributes);

            // From the back: the shortest list for the pieces from i on, when it starts in each mode.
            var best = new byte[pieces.Count + 1][][];
            best[pieces.Count] = modes.Select(m => new byte[] { End }).ToArray();
            for (int i = pieces.Count - 1; i >= 0; i--)
            {
                best[i] = new byte[modes.Length][];
                for (int m = 0; m < modes.Length; m++)
                {
                    if (!Fits(i, modes[m])) continue;
                    byte[] Body(int from, int count, bool numbers) => Enumerable.Range(from, count).SelectMany(p =>
                    {
                        var bytes = new List<byte> { (byte)pieces[p].Y };
                        if (numbers) bytes.Add((byte)pieces[p].Tile);
                        if (modes[m] == Explicit) bytes.Add((byte)Value(p));
                        bytes.Add((byte)pieces[p].X);
                        return bytes;
                    }).ToArray();

                    // These positions would be read as a command.
                    int y = pieces[i].Y & 0xFF;
                    if (y < End || y > Normal) best[i][m] = Body(i, 1, true).Concat(best[i + 1][m]).ToArray();

                    int count = (pieces[i].Tile & 0xFF) + 1;
                    if (i + count <= pieces.Count && Enumerable.Range(0, count).All(n => (pieces[i + n].Tile & 0xFF) == count - 1 - n && Fits(i + n, modes[m])))
                    {
                        var run = new[] { (byte)Run, (byte)(count - 1) }.Concat(Body(i, count, false)).Concat(best[i + count][m]).ToArray();
                        if (best[i][m] == null || run.Length < best[i][m].Length) best[i][m] = run;
                    }
                }
                var shortest = best[i].Where(b => b != null).OrderBy(b => b.Length).FirstOrDefault()
                    ?? throw new InvalidOperationException("A piece is at a height which the game cannot store. Move it by a few pixels.");
                int mode = Array.IndexOf(best[i], shortest);
                for (int m = 0; m < modes.Length; m++)
                    if (best[i][m] == null || best[i][m].Length > shortest.Length + 1)
                        best[i][m] = new[] { (byte)modes[mode] }.Concat(shortest).ToArray();
            }
            return best[0][0];
        }
    }
}
