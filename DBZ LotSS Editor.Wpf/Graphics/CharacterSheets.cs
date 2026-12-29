using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// The compressed sheets of the map characters. The table has the address in the bank and the place in the video memory of each.
    /// The bank itself is a fixed number in the program of the game, in two places. To move a sheet into the expanded storage,
    /// these two places are changed so that every sheet has a bank of its own.
    /// </summary>
    internal static class CharacterSheets
    {
        // LDA #bank, then STA $85 or STA $0085. A call has exactly the same size, with one byte left in the second case.
        private const byte LoadNumber = 0xA9, Call = 0x22, Return = 0x6B, NoOperation = 0xEA, LoadIndexed = 0xBF;
        private static readonly byte[] StoreShort = { 0x85, 0x85 }, StoreLong = { 0x8D, 0x85, 0x00 };
        private const int EntrySize = 4;

        // Both places have the number of the sheet * 4 + 2 in the X register.
        private const int IndexOffset = 2;

        private static int At(string name) => GameLayout.Get("MapCharacters." + name);

        public static int Count => At("SheetCount");

        /// <summary>The sheets from here on are parts of the ones before.</summary>
        public static int FirstWindow => At("FirstWindow");

        public static int U16(byte[] data, int offset) => offset >= 0 && offset + 1 < data.Length ? data[offset] | data[offset + 1] << 8 : 0;

        public static int Bank(int address) => address & ~0x7FFF;

        public static int Address(byte[] data, int header, int sheet) =>
            BankOf(data, header, sheet) | U16(data, header + At("Sheets") + sheet * EntrySize) & 0x7FFF;

        public static int TileBase(byte[] data, int header, int sheet) => U16(data, header + At("Sheets") + sheet * EntrySize + 2) / 16;

        /// <summary>The first tile of the part, and how many it has.</summary>
        public static void Window(byte[] data, int header, int sheet, out int first, out int count)
        {
            int at = header + At("Windows") + (sheet - FirstWindow) * 4;
            count = U16(data, at) / SpriteAssembly.BytesPerTile;
            first = U16(data, at + 2) / SpriteAssembly.BytesPerTile;
        }

        public static void SetWindow(RomWorkspace work, int sheet, int tileBase, int first, int count)
        {
            work.Write(At("Sheets") + sheet * EntrySize + 2, HexConvert.WriteNumber(tileBase * 16, 2, Endian.Little));
            work.Write(At("Windows") + (sheet - FirstWindow) * 4, HexConvert.WriteNumber(count * SpriteAssembly.BytesPerTile, 2, Endian.Little)
                .Concat(HexConvert.WriteNumber(first * SpriteAssembly.BytesPerTile, 2, Endian.Little)).ToArray());
        }

        public static List<int> Set(byte[] data, int header, int set)
        {
            var sheets = new List<int>();
            int at = header + (Bank(At("Sets")) | U16(data, header + At("Sets") + set * 2) & 0x7FFF);
            while (at < data.Length && data[at] != 0xFF && sheets.Count < 32) sheets.Add(data[at++]);
            return sheets;
        }

        public static CompressedBlock Block(byte[] data, int header, int address) =>
            header + address + 2 > data.Length ? null : Lz77Rle.Decompress(data, header + address, 1, true).FirstOrDefault();

        private static int BankOf(byte[] data, int header, int sheet)
        {
            int table = BankTable(data, header);
            int bank = table >= 0 ? data[header + table + sheet * EntrySize + IndexOffset] : data[header + At("LoaderBank1") + 1];
            return Bank(HexConvert.SnesToPc(bank << 16 | 0x8000));
        }

        /// <summary>Where the banks are when the game was changed by <see cref="AddBankTable"/>, otherwise -1.</summary>
        private static int BankTable(byte[] data, int header)
        {
            int code = header + At("LoaderBank1");
            if (data[code] != Call) return -1;
            int routine = Pointer(data, code + 1);
            if (routine < 0 || header + routine + 4 > data.Length || data[header + routine] != LoadIndexed) return -1;
            int table = Pointer(data, header + routine + 1);
            return table >= 0 && header + table + Count * EntrySize <= data.Length ? table : -1;
        }

        private static int Pointer(byte[] data, int offset) => U16(data, offset) < 0x8000 ? -1 : HexConvert.SnesToPc(data[offset + 2] << 16 | U16(data, offset));

        /// <summary>The number of the sheet for an address in the table of sheets, or -1.</summary>
        public static int FindSheet(int pointer)
        {
            int distance = pointer - At("Sheets");
            return distance >= 0 && distance < Count * EntrySize && distance % EntrySize == 0 ? distance / EntrySize : -1;
        }

        private static void Point(RomWorkspace work, IEnumerable<int> sheets, int target)
        {
            int pointer = HexConvert.PcToSnes(target), table = BankTable(work.Data, work.Header);
            foreach (int sheet in sheets)
            {
                work.Write(At("Sheets") + sheet * EntrySize, HexConvert.WriteNumber(pointer & 0xFFFF, 2, Endian.Little));
                work.Write(table + sheet * EntrySize, Enumerable.Repeat((byte)(pointer >> 16), EntrySize).ToArray());
            }
        }

        /// <summary>What <see cref="Store"/> has put into the expanded storage.</summary>
        public static IEnumerable<StoredBlock> FindStored(byte[] data, int header)
        {
            if (BankTable(data, header) < 0) return new StoredBlock[0];
            var blocks = Enumerable.Range(0, Count).GroupBy(i => Address(data, header, i)).Select(sheets => new StoredBlock
            {
                Module = "SpriteEditor.Characters",
                Address = sheets.Key,
                Length = sheets.Key < ExpandedStorage.NormalSize ? 0 : Block(data, header, sheets.Key)?.CompressedLength ?? 0,
                Repoint = (work, target) => Point(work, sheets, target)
            }).ToList();
            blocks.Add(new StoredBlock
            {
                Module = "Program",
                Address = Pointer(data, header + At("LoaderBank1") + 1),
                Original = At("LoaderBank1"),
                Length = RoutineLength + Count * EntrySize,
                Repoint = (work, target) => WriteRoutine(work, target, work.Data.Skip(work.Header + BankTable(work.Data, work.Header)).Take(Count * EntrySize).ToArray())
            });
            return blocks;
        }

        /// <summary>Stores new graphics for a sheet and returns where they are.</summary>
        public static int Store(RomWorkspace work, int address, int length, byte[] packed)
        {
            int room = work.Room(address, length);
            if (packed.Length <= room)
            {
                Array.Resize(ref packed, room);
                work.Write(address, packed);
                return address;
            }

            var rom = RomDocument.Current;
            var sheets = Enumerable.Range(0, Count).Where(i => Address(work.Data, work.Header, i) == address).ToList();
            bool isExpanded = ExpandedStorage.IsEnabled(rom);
            if (isExpanded && (BankTable(work.Data, work.Header) >= 0 || AddBankTable(work)))
            {
                int target = work.Reserve("SpriteEditor.Characters", address, packed.Length);
                if (target < 0) throw new InvalidOperationException($"The compressed graphics need {packed.Length:N0} bytes. " + ExpandedStorage.Advice(rom));
                work.Write(target, packed);
                Point(work, sheets, target);
                work.Release(address, length);
                return target;
            }

            if (!work.MoveInBank(Bank(address), packed, sheets.Select(i => At("Sheets") + i * EntrySize).ToArray()))
                throw new InvalidOperationException($"The compressed graphics need {packed.Length:N0} bytes, but there are only {length:N0} and their bank has no free space. "
                    + (isExpanded ? "They cannot go to the expanded storage, because another change to the game is where it loads them." : ExpandedStorage.Advice(rom)));
            return Address(work.Data, work.Header, sheets[0]);
        }

        /// <summary>Changes the two places of the program. Returns false when something else is there than expected.</summary>
        private static bool AddBankTable(RomWorkspace work)
        {
            int first = At("LoaderBank1"), second = At("LoaderBank2");
            byte bank = work.Data[work.Header + first + 1];
            bool Has(int address, byte[] store) => work.Data[work.Header + address] == LoadNumber && work.Data[work.Header + address + 1] == bank
                && work.Data.Skip(work.Header + address + 2).Take(store.Length).SequenceEqual(store);
            if (!Has(first, StoreShort) || !Has(second, StoreLong)) return false;

            int size = Count * EntrySize, total = RoutineLength + size;
            int target = work.Reserve("Program", first, total);
            if (target < 0) return false;
            WriteRoutine(work, target, Enumerable.Repeat(bank, size).ToArray());
            return true;
        }

        /// <summary>Both parts of the new code, without the table of the banks behind them.</summary>
        private static int RoutineLength => 4 + StoreShort.Length + 1 + 4 + StoreLong.Length + 1;

        private static void WriteRoutine(RomWorkspace work, int target, byte[] banks)
        {
            byte[] Long(int address) => HexConvert.WriteNumber(HexConvert.PcToSnes(address), 3, Endian.Little);

            int table = target + RoutineLength;
            var content = new List<byte>();
            foreach (var store in new[] { StoreShort, StoreLong })
            {
                content.Add(LoadIndexed);
                content.AddRange(Long(table));
                content.AddRange(store);
                content.Add(Return);
            }
            content.AddRange(banks);
            work.Write(target, content.ToArray());
            work.Write(At("LoaderBank1"), new[] { Call }.Concat(Long(target)).ToArray());
            work.Write(At("LoaderBank2"), new[] { Call }.Concat(Long(target + 4 + StoreShort.Length + 1)).Concat(new[] { NoOperation }).ToArray());
        }
    }
}
