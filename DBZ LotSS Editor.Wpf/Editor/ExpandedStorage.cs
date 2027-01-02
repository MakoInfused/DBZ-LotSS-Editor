using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>The user was asked where something goes and did not choose a place, so nothing changes.</summary>
    internal sealed class NoPlaceException : InvalidOperationException
    {
        public NoPlaceException() : base("Nothing was changed, because no place was chosen for it.") { }
    }

    /// <summary>Something which needs a place in the original area, for the user to choose.</summary>
    internal sealed class PlaceRequest
    {
        public RomWorkspace Work;
        public string Title;

        /// <summary>What it is for.</summary>
        public string Reason;
        public int Size;

        /// <summary>The start of the only bank where the game can use it, or -1 for any bank.</summary>
        public int Bank = -1;
    }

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
            return SpaceRegister.Remove(Relocation.Candidates(data, header, GameAddress.Layout, size, AddressBook.Layout.End), used).Where(c => c.Length >= size).ToList();
        }

        /// <summary>
        /// What is left at the end of the banks in the original area. Only for data which the game cannot load from another bank, and for places which the user chooses. The game fills what it does not use with FF, up to the end of a bank or the header of the cartridge.
        /// Everything else which looks empty belongs to something: the rows for Vegeta's first levels, maps, or graphics.
        /// </summary>
        public static IReadOnlyList<MemoryChunk> FindOriginal(byte[] data, int header, int size, int minimumAddress = 0)
        {
            const int cartridgeHeader = 0x7FC0;
            return Relocation.Candidates(data, header, GameAddress.Layout, size, minimumAddress).Where(c =>
            {
                int end = c.Address + c.Length;
                return c.Address >= NormalSize || data[header + c.Address] == 0xFF && ((end & 0x7FFF) == 0 || end == cartridgeHeader);
            }).ToList();
        }

        /// <summary>What the user wants without expanded storage.</summary>
        public static Func<OriginalSpace> Use { get; set; } = () => OriginalSpace.Never;

        /// <summary>Asks for a place. Returns null when the user does not want any.</summary>
        public static Func<PlaceRequest, int?> Choose { get; set; }

        /// <summary>True when new data can go somewhere: to the expanded storage, or to free places of the original area when the user allows that.</summary>
        public static bool CanStore(RomDocument rom) => IsEnabled(rom) || Use() != OriginalSpace.Never && Choose != null;

        /// <summary>What to do when there is no free space.</summary>
        public static string Advice(RomDocument rom) => IsEnabled(rom)
            ? "The expanded storage is full."
            // Some ROMs only say that they are larger.
            : rom.CanRead(rom.HeaderSize + SizeOffset, 1) && rom.Data[rom.HeaderSize + SizeOffset] == ExpandedValue
            ? "This ROM is marked as expanded, but its file is too short for that. Turn “Expand storage to 4 MB” on the Global page off and on again to make room."
            : "You can turn on “Expand storage to 4 MB” on the Global page to make room" + (Use() == OriginalSpace.Never ? ", or allow the use of free places of the original ROM in the preferences, in the tab Files." : ".");

        /// <summary>For what the game can only use from a bank of its own.</summary>
        /// <param name="content">What goes there, such as "the commands of all items".</param>
        /// <param name="count">How many banks.</param>
        public static string NeedsBank(RomDocument rom, string content, int count = 1)
        {
            if (IsEnabled(rom)) return "";
            int largest = StoragePlaces.Read(rom.Data, rom.HeaderSize).Where(r => r.State == StorageState.Free).Select(r => r.Length).DefaultIfEmpty(0).Max();
            return $"This needs {(count == 1 ? "a whole empty bank of 32 KB" : $"{count} whole empty banks, which are {count * 32} KB,")} for {content}. {(count == 1 ? "The game finds all of that with addresses of two bytes, which only work inside of one bank. " : "")}"
                + $"The original ROM has no empty bank: its largest free place has {largest:N0} bytes. ";
        }

        /// <summary>True for everything which the editor has added, no matter which area it is in. The rest belongs to the game and stays where it is.</summary>
        public static bool IsAdded(byte[] data, int header, int address) => address >= NormalSize || AddressBook.ReadTable(data, header)?.Find(address) != null;

        /// <summary>True when something was moved there.</summary>
        public static bool IsUsed(RomDocument rom)
        {
            var table = AddressBook.ReadTable(rom.Data, rom.HeaderSize);
            return table != null && table.Blocks.Any(b => b.Address >= NormalSize) || rom.Data.Skip(rom.HeaderSize + (table == null ? NormalSize : AddressBook.Layout.End)).Any(b => b != 0);
        }
    }
}
