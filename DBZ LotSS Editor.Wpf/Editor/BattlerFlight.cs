using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// When an enemy runs away during a battle. The game has two reasons for every battler in one byte, and looks at one of them by chance every time before he acts. When it is true, he runs
    /// with the chance of that reason. This is not the same as <see cref="GroupFlight"/>, which is decided before the battle. See Documents/game-options.md.
    /// </summary>
    internal static class BattlerFlight
    {
        internal sealed class Reason
        {
            public Reason(string name, int chance, bool isBroken = false)
            {
                Name = name;
                Chance = chance;
                IsBroken = isBroken;
            }

            public string Name { get; }

            /// <summary>In percent, as soon as the reason is true.</summary>
            public int Chance { get; }

            /// <summary>It only works with <see cref="GameOption.FlightReasons"/>.</summary>
            public bool IsBroken { get; }
        }

        private const int Never = 8, ReasonBits = 4, ReasonMask = 0x0F;

        /// <summary>In the order of the numbers of the game. It has two for "never", 0 and 8.</summary>
        public static readonly Reason[] Reasons =
        {
            new Reason("Never", 0), new Reason("After three rounds", 100), new Reason("A quarter of the HP or less", 25, true), new Reason("A tenth of the HP or less", 25, true), new Reason("No KI left", 100, true),
            new Reason("Vegeta is there and stronger", 50, true), new Reason("Somebody of the party is stronger", 25, true), new Reason("One of the group was defeated", 50)
        };

        /// <param name="second">False for the first reason.</param>
        /// <returns>A number in <see cref="Reasons"/>.</returns>
        public static int Read(int battler, bool second)
        {
            int reason = ReadByte(battler) >> (second ? ReasonBits : 0) & ReasonMask;
            return reason < Reasons.Length ? reason : 0;
        }

        public static void Write(IChangeSource source, int battler, bool second, int reason)
        {
            int value = reason == 0 ? Never : reason, shift = second ? ReasonBits : 0;
            var work = new RomWorkspace();
            work.Write(GameLayout.Get("Battlers.Flight") + battler, new[] { (byte)(ReadByte(battler) & ~(ReasonMask << shift) | value << shift) });
            work.Commit(source);
        }

        private static int ReadByte(int battler)
        {
            var rom = RomDocument.Current;
            int at = rom.HeaderSize + GameLayout.Get("Battlers.Flight") + battler;
            return rom.IsOpen && battler >= 0 && rom.CanRead(at, 1) ? rom.Data[at] : Never | Never << ReasonBits;
        }
    }
}
