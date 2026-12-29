using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>The option to make the ROM larger, and what that means for data which has to be moved.</summary>
    internal static class ExpandedStorage
    {
        public const int NormalSize = 0x100000;
        public const int ExpandedSize = 0x400000;
        private static int SizeOffset => GameLayout.Get("Global.RomSize");
        private const byte ExpandedValue = 0x0C;

        public static bool IsEnabled(RomDocument rom) =>
            rom.Length >= rom.HeaderSize + ExpandedSize && rom.Data[rom.HeaderSize + SizeOffset] == ExpandedValue;

        /// <summary>
        /// Data is only moved to addresses from here on. With expanded storage that is the new area, which is certain to be unused.
        /// What looks like free space in the original area may not be.
        /// </summary>
        public static int FirstAddress(RomDocument rom) => IsEnabled(rom) ? NormalSize : 0;

        /// <summary>The list of everything the editor stored there. It is in the last banks, where nothing else is stored because the RAM of the console is in front of them.</summary>
        public static int Register => GameLayout.Get("Global.StorageRegister");
        public const int RegisterSize = 0x10000;

        /// <summary>Free space for data, without what belongs to something and only looks empty.</summary>
        public static IReadOnlyList<MemoryChunk> FindSpace(byte[] data, int header, int size)
        {
            var rom = RomDocument.Current;
            var free = Relocation.Candidates(data, header, size, FirstAddress(rom));
            return !IsEnabled(rom) ? free : SpaceRegister.Remove(free, SpaceRegister.Read(data, header, Register)).Where(c => c.Length >= size).ToList();
        }

        /// <summary>What to do when there is no free space.</summary>
        public static string Advice(RomDocument rom) => IsEnabled(rom)
            ? "The expanded storage is full."
            : "You can turn on “Expand storage to 4 MB” on the Global page to make room.";

        /// <summary>True when something was moved there.</summary>
        public static bool IsUsed(RomDocument rom) => rom.Data.Skip(rom.HeaderSize + NormalSize).Any(b => b != 0);
    }
}
