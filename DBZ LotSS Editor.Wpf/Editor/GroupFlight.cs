using System;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// How often a group of enemies runs away before a battle ("The enemy runs away!"). The original game decides it by the battle power of both sides, and only in battles which the story does not start.
    /// The routine has a byte for every group: the chance, or FF for the one of the game. It is only in the ROM while a group has its own chance. See Documents/game-options.md.
    /// </summary>
    internal static class GroupFlight
    {
        private const byte Usual = 0xFF;

        // The game compares with a random number from 0 to 100, so 100 would not be always.
        private const int Always = 101;

        /// <returns>The chance in percent, or null when the game decides it.</returns>
        public static int? Read(int group)
        {
            var data = GameOption.EnemyFlight.Data;
            return group < 0 || group >= data.Length || data[group] == Usual ? (int?)null : Math.Min(100, (int)data[group]);
        }

        /// <param name="percent">Null for the chance of the original game.</param>
        /// <exception cref="InvalidOperationException">There is no space for the routine, or the program was changed there.</exception>
        public static void Write(IChangeSource source, int group, int? percent)
        {
            var data = GameOption.EnemyFlight.Data;
            data[group] = ToByte(percent);
            Write(source, data);
        }

        /// <summary>Gives all groups the same chance, also the ones which are added later.</summary>
        /// <exception cref="InvalidOperationException">There is no space for the routine, or the program was changed there.</exception>
        public static void WriteAll(IChangeSource source, int? percent) => Write(source, Enumerable.Repeat(ToByte(percent), GameOption.EnemyFlight.Data.Length).ToArray());

        /// <summary>The chances of the game for groups without their own, by the average battle power of both sides.</summary>
        public enum Strength { Weaker, Stronger, Twice }

        /// <returns>In percent, or -1 when the program is different there.</returns>
        public static int ReadUsual(Strength party) => ReadNumber(AddressOf(party));

        /// <summary>A chance in the program, which compares with a random number from 0 to 100.</summary>
        /// <returns>In percent, or -1 when the program is different there.</returns>
        internal static int ReadNumber(int address)
        {
            var rom = RomDocument.Current;
            int at = rom.HeaderSize + address;
            return rom.IsOpen && rom.CanRead(at - 1, 3) && rom.Data[at - 1] == LoadWord && rom.Data[at + 1] == 0 ? Math.Min(100, (int)rom.Data[at]) : -1;
        }

        public static void WriteUsual(IChangeSource source, Strength party, int percent)
        {
            var work = new RomWorkspace();
            work.Write(AddressOf(party), new[] { ToByte(percent) });
            // The program has a fourth number for a party which is even stronger. It asks for that too late, so it never gets there.
            if (party == Strength.Stronger) work.Write(GameLayout.Get("Global.FlightUnused"), new[] { ToByte(percent >= 100 ? percent : percent * 3 / 4) });
            work.Commit(source);
        }

        private const byte LoadWord = 0xA9;

        private static int AddressOf(Strength party) => GameLayout.Get("Global.Flight" + party);

        internal static byte ToByte(int? percent) => percent is int value ? (byte)(value >= 100 ? Always : Math.Max(0, value)) : Usual;

        private static void Write(IChangeSource source, byte[] data) => GameOption.EnemyFlight.Write(source, data.All(b => b == Usual) ? null : data);
    }
}
