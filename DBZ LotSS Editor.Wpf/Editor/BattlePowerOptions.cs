using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// How high the battle power can be, and how it is shown. The original game has 3 bytes for it and shows 7 digits.
    /// A fourth byte needs <see cref="GameOption.BigPower"/>, and other numbers on the screen <see cref="GameOption.PowerNumbers"/>. See Documents/game-options.md.
    /// </summary>
    internal sealed class BattlePowerOptions
    {
        /// <summary>The highest number with 3 bytes and with 4 bytes, and what the game stops at for items without the option.</summary>
        public const long Largest3 = 0xFFFFFF, Largest = 0xFFFFFFFF, OriginalLimit = 9999999, LowestMillions = 1000000;

        // The settings of the two routines.
        private const int LimitLength = 4, BattlerCount = 128, LevelRows = 100, LevelCharacters = 16, HasMillions = 0, DecimalCount = 1, FourBytes = 2, Narrow = 3, Letter = 4, Glyphs = 68, From = 228, GlyphRows = 8, Digits = 10;

        /// <summary>The highest battle power, or null for the one of the original game.</summary>
        public long? Limit { get; set; }

        /// <summary>Items can raise the battle power up to what the game can store, and not only to <see cref="OriginalLimit"/>.</summary>
        public bool IsUnlocked { get; set; }

        /// <summary>From which number on it is shown in millions. Null = only when there is no room for it.</summary>
        public long? MillionsFrom { get; set; }

        /// <summary>The number for <see cref="MillionsFrom"/> which was used last.</summary>
        public long LastMillionsFrom { get; private set; }

        /// <summary>Digits after the point of the millions. From 1,000 millions on, there is only room for one.</summary>
        public int Decimals { get; set; }
        public const int MostDecimals = 2;

        /// <summary>The tile of the letter for millions.</summary>
        public byte MillionsLetter { get; set; }

        /// <summary>Digits with less space between them, so that 9 fit where the game has room for 7.</summary>
        public bool IsNarrow { get; set; }

        /// <summary>The highest battle power which can be in the ROM.</summary>
        public static long Highest => GameOption.BigPower.IsOn ? GameOption.BigPower.Read(0, LimitLength) : Largest3;

        public static BattlePowerOptions Read()
        {
            var numbers = GameOption.PowerNumbers.Data;
            // The first version had the number of digits instead.
            long from = numbers[HasMillions] > 1 ? (long)Math.Pow(10, Math.Min((int)numbers[HasMillions], Digits) - 1) : HexConvert.ReadNumber(numbers.Skip(From).Take(4).ToArray(), Endian.Little);
            return new BattlePowerOptions
            {
                Limit = GameOption.BigPower.IsOn ? Highest : (long?)null,
                IsUnlocked = ReadUnlocked(),
                MillionsFrom = GameOption.PowerNumbers.IsOn && numbers[HasMillions] != 0 ? from : (long?)null,
                LastMillionsFrom = from,
                Decimals = Math.Min((int)numbers[DecimalCount], MostDecimals),
                IsNarrow = GameOption.PowerNumbers.IsOn && numbers[Narrow] != 0,
                MillionsLetter = numbers[Letter]
            };
        }

        /// <summary>The first versions of the higher limit unlocked the items as well.</summary>
        private static bool ReadUnlocked()
        {
            var rom = RomDocument.Current;
            if (!rom.IsOpen) return false;
            int block = GameOption.BigPower.FindBlock(rom.Data, rom.HeaderSize);
            return GameOption.PowerUnlock.IsOn(rom.Data, rom.HeaderSize) || block >= 0 && !GameOption.BigPower.Routine.IsCurrent(rom.Data, rom.HeaderSize, block);
        }

        /// <exception cref="InvalidOperationException">There is no space for the routines, or the program was changed there.</exception>
        public void Write(IChangeSource source) => PlacePlan.Run(() =>
        {
            var work = new RomWorkspace();
            bool wasUnlocked = GameOption.PowerUnlock.IsOn(work.Data, work.Header);
            GameOption.PowerUnlock.Set(work, IsUnlocked);
            if (Limit is long limit)
            {
                var data = GameOption.BigPower.ReadData(work);
                HexConvert.WriteNumber(limit, LimitLength, Endian.Little).CopyTo(data, 0);
                GameOption.BigPower.Write(work, data);
            }
            else
            {
                if (GameOption.BigPower.IsOn)
                    for (int i = 0; i < BattlerCount; i++)
                        if (ReadBattler(work, i) is long power && power > Largest3) WriteBattler(work, i, RandomBattlePower.WithAmount(Largest3, RandomBattlePower.AmountOf(power)));
                if (GameOption.BigPower.IsOn) LevelTables.LimitPower(work);
                GameOption.BigPower.Write(work, null);
            }

            Scouter.Update(work, Limit != null);

            // Older versions of these only know 3 bytes and the limit of the original game.
            if (Limit != null || IsUnlocked)
                foreach (var routine in CommandRoutine.All) routine.Update(work);

            NarrowTexts.Write(work, NarrowTexts.Read(), IsNarrow);

            // Higher numbers have to be shown somehow.
            if (MillionsFrom == null && !IsNarrow && Limit == null) GameOption.PowerNumbers.Write(work, null);
            else
            {
                var data = GameOption.PowerNumbers.ReadData(work);
                data[HasMillions] = (byte)(MillionsFrom == null ? 0 : 1);
                HexConvert.WriteNumber(Math.Max(LowestMillions, Math.Min(Largest, MillionsFrom ?? LastMillionsFrom)), 4, Endian.Little).CopyTo(data, From);
                data[DecimalCount] = (byte)Math.Max(0, Math.Min(Decimals, MostDecimals));
                data[FourBytes] = (byte)(Limit == null ? 0 : 1);
                data[Narrow] = (byte)(IsNarrow ? 1 : 0);
                data[Letter] = MillionsLetter;
                if (IsNarrow) CreateDigits().CopyTo(data, Glyphs);
                GameOption.PowerNumbers.Write(work, data);
            }
            RomDocument.Current.Group(source, rom =>
            {
                work.Commit(source);
                // Items have copies of their commands. Writing them again gives them the current code, which knows these options.
                if ((Limit != null || IsUnlocked || wasUnlocked) && ItemScripts.IsEnabled) ItemScripts.Library.Edit(source, p => { });
            });
        });

        #region Levels

        /// <summary>Where the fourth byte of the battle power in a row of the level tables is, without the header. -1 when there is none.</summary>
        public static int FindLevelByte(byte[] data, int header, int character, int row)
        {
            if (character < 0 || character >= LevelCharacters || row < 0 || row >= LevelRows) return -1;
            int block = GameOption.BigPower.FindBlock(data, header);
            return block < 0 || !GameOption.BigPower.Routine.IsCurrent(data, header, block) ? -1 : block + LimitLength + BattlerCount + character * LevelRows + row;
        }

        /// <summary>The highest battle power which one level can add.</summary>
        public static long HighestLevel(byte[] data, int header) => FindLevelByte(data, header, 0, 0) < 0 ? Largest3 : Largest;

        #endregion

        #region Battlers

        private static int AddressOf(int battler) => GameLayout.Get("Battlers.BattlePower") + battler * GameLayout.Get("Battlers.Length");

        private static long ReadBattler(byte[] rom, int header, byte[] option, bool isOn, int battler)
        {
            int at = header + AddressOf(battler);
            long low = at + 3 > rom.Length ? 0 : HexConvert.ReadNumber(rom.Skip(at).Take(3).ToArray(), Endian.Little);
            return isOn && LimitLength + battler < option.Length ? low | (long)option[LimitLength + battler] << 24 : low;
        }

        private static long ReadBattler(RomWorkspace work, int battler) => ReadBattler(work.Data, work.Header, GameOption.BigPower.ReadData(work), true, battler);

        /// <summary>The battle power of a battler with all of its bytes.</summary>
        public static long ReadBattler(int battler) => ReadBattler(RomDocument.Current.Data, RomDocument.Current.HeaderSize, GameOption.BigPower.Data, GameOption.BigPower.IsOn, battler);

        private static void WriteBattler(RomWorkspace work, int battler, long power)
        {
            work.Write(AddressOf(battler), HexConvert.WriteNumber(power & Largest3, 3, Endian.Little));
            var data = GameOption.BigPower.ReadData(work);
            data[LimitLength + battler] = (byte)(power >> 24);
            GameOption.BigPower.Write(work, data);
        }

        /// <summary>The first three bytes are in the table of the game, which copies them itself.</summary>
        public static void CopyBattler(RomWorkspace work, int battler, int like)
        {
            if (GameOption.BigPower.FindBlock(work.Data, work.Header) < 0) return;
            var data = GameOption.BigPower.ReadData(work);
            data[LimitLength + battler] = data[LimitLength + like];
            GameOption.BigPower.Write(work, data);
        }

        /// <summary>Only for ROMs with four bytes.</summary>
        public static void WriteBattler(IChangeSource source, int battler, long power) => PlacePlan.Run(() =>
        {
            var work = new RomWorkspace();
            WriteBattler(work, battler, power);
            work.Commit(source);
        });

        #endregion

        /// <summary>
        /// The digits of the font in this ROM, first for a distance of 7 dots and then for 6. Too wide ones lose a column in the middle, the one which looks most like its neighbor.
        /// </summary>
        private static byte[] CreateDigits()
        {
            var font = GameText.ReadFont(RomDocument.Current);
            int first = GameLayout.Get("Messages.Digits");
            var result = new List<byte>();
            foreach (int distance in new[] { 7, 6 })
                for (int digit = 0; digit < Digits; digit++)
                {
                    int tile = (first + digit) * GlyphRows * 2;
                    // One number for every column, with a bit for each row. The ink is the color with both bits.
                    var columns = Enumerable.Range(0, 8).Select(x => Enumerable.Range(0, GlyphRows)
                        .Sum(y => tile + y * 2 + 1 < font.Length && (font[tile + y * 2] & font[tile + y * 2 + 1] & 0x80 >> x) != 0 ? 1 << y : 0)).ToList();
                    while (columns.Count > 0 && columns[0] == 0) columns.RemoveAt(0);
                    while (columns.Count > 0 && columns.Last() == 0) columns.RemoveAt(columns.Count - 1);
                    while (columns.Count > distance - 1)
                        columns.RemoveAt(Enumerable.Range(1, columns.Count - 2).OrderBy(i => Bits(columns[i] ^ columns[i + 1])).ThenBy(i => Math.Abs(i - columns.Count / 2.0)).First());
                    int left = (distance - columns.Count) / 2;
                    for (int y = 0; y < GlyphRows; y++) result.Add((byte)columns.Select((c, x) => (c >> y & 1) != 0 ? 0x80 >> x + left : 0).Sum());
                }
            return result.ToArray();
        }

        private static int Bits(int number) => Enumerable.Range(0, GlyphRows).Count(i => (number >> i & 1) != 0);
    }
}
