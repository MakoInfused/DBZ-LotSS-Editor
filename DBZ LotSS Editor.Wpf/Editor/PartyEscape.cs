using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// How often the party gets away with Run in the menu of a battle ("You ran!"). The game decides it at 03:80BA by the average battle power of both sides.
    /// See Documents/game-options.md.
    /// </summary>
    internal static class PartyEscape
    {
        public enum Strength { Weaker, Stronger, Twice, FourTimes }

        /// <returns>In percent, or -1 when the program is different there.</returns>
        public static int Read(Strength party) => GroupFlight.ReadNumber(AddressOf(party));

        public static void Write(IChangeSource source, Strength party, int percent)
        {
            var work = new RomWorkspace();
            work.Write(AddressOf(party), new[] { GroupFlight.ToByte(percent) });
            work.Commit(source);
        }

        private static int AddressOf(Strength party) => GameLayout.Get("Global.Escape" + party);
    }
}
