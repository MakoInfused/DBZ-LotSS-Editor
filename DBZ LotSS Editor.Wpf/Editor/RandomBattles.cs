using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// Every area of a map has 8 groups, but the original game only chooses the first, third, fifth and seventh one. An option on the page Global fixes that.
    /// </summary>
    internal static class RandomBattles
    {
        private const int Fixed = 0x30;

        /// <summary>What the names of the groups have which only appear with the fix.</summary>
        public const string NeverChosen = " (Never Chosen)";

        public static bool HasAllGroups
        {
            get
            {
                var rom = RomDocument.Current;
                int at = rom.HeaderSize + GameLayout.Get("Global.EncounterSlot");
                return rom.IsOpen && rom.CanRead(at, 1) && rom.Data[at] == Fixed;
            }
        }
    }
}
