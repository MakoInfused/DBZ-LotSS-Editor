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

        /// <summary>Where version 0.80.0 had its list of the used space. It is only read, to add the table to a ROM of that version.</summary>
        public static int Register => GameLayout.Get("Global.StorageRegister");
        public const int RegisterSize = 0x10000;

        /// <summary>Free space in the expanded storage. Without it there is none: nothing new goes to the original area, where free space is only a guess.</summary>
        public static IReadOnlyList<MemoryChunk> FindSpace(byte[] data, int header, int size)
        {
            var rom = RomDocument.Current;
            if (!IsEnabled(rom)) return new MemoryChunk[0];
            // The start of the storage is for the table, even when there is none yet.
            var used = AddressBook.ReadTable(data, header)?.Blocks
                ?? AddressBook.FindStored(data, header).Select(b => new MemoryChunk(b.Address, b.Length)).Concat(SpaceRegister.Read(data, header, Register));
            return SpaceRegister.Remove(Relocation.Candidates(data, header, size, AddressBook.Layout.End), used).Where(c => c.Length >= size).ToList();
        }

        /// <summary>
        /// What is left at the end of the banks in the original area. Only for data which the game cannot load from another bank, and for places which the user chooses. The game fills what it does not use with FF, up to the end of a bank or the header of the cartridge.
        /// Everything else which looks empty belongs to something: the rows for Vegeta's first levels, maps, or graphics.
        /// </summary>
        public static IReadOnlyList<MemoryChunk> FindOriginal(byte[] data, int header, int size, int minimumAddress = 0)
        {
            const int cartridgeHeader = 0x7FC0;
            return Relocation.Candidates(data, header, size, minimumAddress).Where(c =>
            {
                int end = c.Address + c.Length;
                return c.Address >= NormalSize || data[header + c.Address] == 0xFF && ((end & 0x7FFF) == 0 || end == cartridgeHeader);
            }).ToList();
        }

        /// <summary>What to do when there is no free space.</summary>
        public static string Advice(RomDocument rom) => IsEnabled(rom)
            ? "The expanded storage is full."
            // Some ROMs only say that they are larger.
            : rom.CanRead(rom.HeaderSize + SizeOffset, 1) && rom.Data[rom.HeaderSize + SizeOffset] == ExpandedValue
            ? "This ROM is marked as expanded, but its file is too short for that. Turn “Expand storage to 4 MB” on the Global page off and on again to make room."
            : "You can turn on “Expand storage to 4 MB” on the Global page to make room.";

        /// <summary>True when something was moved there.</summary>
        public static bool IsUsed(RomDocument rom)
        {
            var table = AddressBook.ReadTable(rom.Data, rom.HeaderSize);
            return table != null && table.Blocks.Any() || rom.Data.Skip(rom.HeaderSize + (table == null ? NormalSize : AddressBook.Layout.End)).Any(b => b != 0);
        }
    }
}
