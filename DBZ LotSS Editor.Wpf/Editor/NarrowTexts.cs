using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>The texts which can have letters of different widths. The numbers are the bits in the ROM.</summary>
    [Flags]
    internal enum NarrowTextKinds : byte { None = 0, Stats = 1, Menus = 2, Dialogues = 4, Battles = 8, Descriptions = 0x10, Story = 0x20, All = 0x3F }

    /// <summary>The letters of the font with the width of each of them.</summary>
    internal sealed class NarrowLetters
    {
        public const int Space = 1, Quote = 0x7E;

        /// <summary>8 rows of 8 dots for every character.</summary>
        public byte[] Ink { get; set; }

        /// <summary>In dots with the space behind it. 0 for everything which is not a letter and stays a whole tile.</summary>
        public byte[] Widths { get; set; }
    }

    /// <summary>
    /// Texts with letters of different widths. The routine draws them with the font of the ROM. For that it has a list with the ink and the width of
    /// every character, which is made here and has to follow when the font is changed.
    /// </summary>
    internal static class NarrowTexts
    {
        // The settings of the routine: the kinds of text, 256 characters with 8 rows of ink, how far the pen moves for each of them, and the pictures
        // of the cards, which it puts back after it has used their place. What comes after that is always the same.
        private const int Kinds = 0, Ink = 1, Characters = 256, Rows = 8, TileLength = 16, Widths = Ink + Characters * Rows, Cards = Widths + Characters, CardCount = 96;
        private const int Fixed = Cards + CardCount * TileLength, FirstCard = Fixed + 8 + 63, Space = 1, SpaceWidth = 4, DigitWidth = 7;

        /// <summary>Some of the places on the screen are kept free for narrow numbers.</summary>
        private const byte WithNumbers = 0x40;

        private static GameOption Option => GameOption.NarrowText;

        public static NarrowTextKinds Read() => Option.IsOn ? (NarrowTextKinds)Option.Data[Kinds] & NarrowTextKinds.All : NarrowTextKinds.None;

        /// <exception cref="InvalidOperationException">There is no space for the routine, or the program was changed there.</exception>
        public static void Write(IChangeSource source, NarrowTextKinds kinds) => PlacePlan.Run(() =>
        {
            var work = new RomWorkspace();
            Write(work, kinds, BattlePowerOptions.Read().IsNarrow);
            work.Commit(source);
        });

        /// <summary>The narrow numbers of the battle power use the same routine to get to the screen, so it stays as long as they are there.</summary>
        public static void Write(RomWorkspace work, NarrowTextKinds kinds, bool hasNumbers)
        {
            if (kinds == NarrowTextKinds.None && !hasNumbers)
            {
                Option.Write(work, null);
                return;
            }
            var data = Option.ReadData(work);
            data[Kinds] = (byte)((byte)kinds | (hasNumbers ? WithNumbers : 0));
            ReadLetters(data);
            Option.Write(work, data);
        }

        /// <summary>Uses the letters which are in the ROM now. Does nothing when they are the same.</summary>
        public static void Refresh() => PlacePlan.Run(() =>
        {
            if (!RomDocument.Current.IsOpen || !Option.IsOn) return;
            var data = Option.Data;
            var letters = (byte[])data.Clone();
            ReadLetters(letters);
            if (letters.SequenceEqual(data)) return;
            var work = new RomWorkspace();
            Option.Write(work, letters);
            work.Commit(new ChangeSource("Narrow Texts", "Global"));
        });

        /// <summary>For previews. Null when this kind of text has letters which are all as wide as a tile.</summary>
        public static NarrowLetters FindLetters(NarrowTextKinds kind)
        {
            if ((Read() & kind) == 0) return null;
            var data = Option.Data;
            ReadLetters(data);
            return new NarrowLetters { Ink = data.Skip(Ink).Take(Characters * Rows).ToArray(), Widths = data.Skip(Widths).Take(Characters).ToArray() };
        }

        private static void ReadLetters(byte[] data)
        {
            var font = GameText.ReadFont(RomDocument.Current);
            if (font.Length < Characters * TileLength) throw new InvalidOperationException("The font of the game was not found in this ROM.");
            int digits = GameLayout.Get("Messages.Digits");
            for (int c = 0; c < Characters; c++)
            {
                int width = 0;
                var rows = new byte[Rows];
                // Letters have two colors. Everything else is a picture, which stays as it is.
                bool isLetter = c > Space && Enumerable.Range(0, Rows).All(y => font[c * TileLength + y * 2] == 0xFF);
                int columns = isLetter ? Enumerable.Range(0, Rows).Aggregate(0, (all, y) => all | font[c * TileLength + y * 2 + 1]) : 0;
                if (columns != 0)
                {
                    int first = Enumerable.Range(0, 8).First(x => (columns & 0x80 >> x) != 0), last = Enumerable.Range(0, 8).Last(x => (columns & 0x80 >> x) != 0);
                    width = Math.Min(8, last - first + 2);
                    // All digits are as wide as the others, so that numbers below each other fit.
                    if (c >= digits && c < digits + 10)
                    {
                        first = Math.Max(0, first - (DigitWidth - 1 - (last - first + 1)) / 2);
                        width = Math.Max(width, DigitWidth);
                    }
                    for (int y = 0; y < Rows; y++) rows[y] = (byte)(font[c * TileLength + y * 2 + 1] << first);
                }
                rows.CopyTo(data, Ink + c * Rows);
                data[Widths + c] = (byte)(c == Space ? SpaceWidth : width);
            }
            for (int i = 0; i < CardCount; i++) Array.Copy(font, data[FirstCard + i] * TileLength, data, Cards + i * TileLength, TileLength);
        }
    }
}
