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

        /// <summary>Where version 0.80.0 had its list of the used space. It is only read, to add the table to a ROM of that version.</summary>
        public static int Register => GameLayout.Get("Global.StorageRegister");
        public const int RegisterSize = 0x10000;

        /// <summary>Free space for data, without what belongs to something and only looks empty.</summary>
        public static IReadOnlyList<MemoryChunk> FindSpace(byte[] data, int header, int size)
        {
            var rom = RomDocument.Current;
            if (!IsEnabled(rom)) return Relocation.Candidates(data, header, size);
            // The start of the storage is for the table, even when there is none yet.
            var used = AddressBook.ReadTable(data, header)?.Blocks
                ?? AddressBook.FindStored(data, header).Select(b => new MemoryChunk(b.Address, b.Length)).Concat(SpaceRegister.Read(data, header, Register));
            return SpaceRegister.Remove(Relocation.Candidates(data, header, size, AddressBook.Layout.End), used).Where(c => c.Length >= size).ToList();
        }

        /// <summary>What to do when there is no free space.</summary>
        public static string Advice(RomDocument rom) => IsEnabled(rom)
            ? "The expanded storage is full."
            : "You can turn on “Expand storage to 4 MB” on the Global page to make room.";

        /// <summary>True when something was moved there.</summary>
        public static bool IsUsed(RomDocument rom)
        {
            var table = AddressBook.ReadTable(rom.Data, rom.HeaderSize);
            return table != null && table.Blocks.Any() || rom.Data.Skip(rom.HeaderSize + (table == null ? NormalSize : AddressBook.Layout.End)).Any(b => b != 0);
        }
    }
}
