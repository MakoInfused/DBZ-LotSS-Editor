using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// The battle power of enemies is not always the same. The game takes the last digit of it as the number of an amount,
    /// which it adds or subtracts at random. The digits themselves are cut off before that.
    /// </summary>
    public static class RandomBattlePower
    {
        /// <summary>8 and 9 are the same as 0 and 1.</summary>
        public const int Count = 8;

        /// <summary>The game counts with 24 bits.</summary>
        private const long Limit = 0x1000000;

        /// <summary>The amounts for the last digits 0 to 7. All battlers share them.</summary>
        public static IReadOnlyList<int> ReadAmounts()
        {
            var rom = RomDocument.Current;
            int address = rom.HeaderSize + GameLayout.Get("Global.RandomBattlePower");
            return Enumerable.Range(0, Count).Select(i => rom.CanRead(address + i * 2, 2) ? rom.Data[address + i * 2] | rom.Data[address + i * 2 + 1] << 8 : 0).ToList();
        }

        public static int AmountOf(long battlePower) => (int)(battlePower % 10) & Count - 1;

        /// <summary>The game cuts off everything below this.</summary>
        public const int Step = 100;

        public static long WithAmount(long battlePower, int amount) => battlePower - battlePower % Step + amount;

        /// <summary>What is left without the last two digits. The game reads them as a hexadecimal number, so that it takes away too much when the second one is not 0.</summary>
        private static long Base(long battlePower) => battlePower - (battlePower % 100 / 10 * 16 + battlePower % 10);

        /// <summary>Tells what the enemy has in battle.</summary>
        public static string Describe(long battlePower, IReadOnlyList<int> amounts, out bool isWrong)
        {
            long middle = Base(battlePower);
            int amount = amounts[AmountOf(battlePower)];
            isWrong = middle - amount < 0;
            string text = amount == 0 ? "BP is always the same" : $"BP can be: {(isWrong ? middle - amount + Limit : middle - amount):N0} or {middle + amount:N0}";
            if (isWrong) text += " The lower value falls below 0, and the game makes a gigantic one of it. Use a smaller range or more battle power.";
            else if (battlePower % 100 >= 10) text += $" The ROM has {battlePower:N0} here. The game cuts off the last two digits, but takes away {battlePower - middle} instead of {battlePower % 100} because of a mistake. Changing the battle power or the random range makes it exact.";
            return text;
        }
    }
}
