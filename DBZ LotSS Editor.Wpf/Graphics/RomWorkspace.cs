using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>A copy of the ROM to try changes on, before they are made for real as one undo step. Addresses are headerless.</summary>
    internal class RomWorkspace
    {
        private readonly RomDocument _rom = RomDocument.Current;

        public RomWorkspace()
        {
            Data = (byte[])_rom.Data.Clone();
            Header = _rom.HeaderSize;
        }

        public byte[] Data { get; }
        public int Header { get; }

        public void Write(int address, byte[] bytes) => Buffer.BlockCopy(bytes, 0, Data, Header + address, bytes.Length);

        /// <summary>Puts compressed graphics into the expanded storage and changes their 24 bit pointers.</summary>
        /// <param name="module">What it is, for the table of the moved addresses.</param>
        /// <param name="from">Where the graphics are until now.</param>
        public void MoveGraphics(string module, int from, byte[] packed, int[] pointers, string name)
        {
            int target = Reserve(module, from, packed.Length);
            if (target < 0) throw new InvalidOperationException($"{name} needs {packed.Length:N0} bytes in the expanded storage. " + ExpandedStorage.Advice(_rom));
            MoveGraphics(packed, pointers, target);
        }

        /// <param name="target">Free space, which was reserved before.</param>
        public void MoveGraphics(byte[] packed, int[] pointers, int target)
        {
            var old = pointers.Select(p => HexConvert.SnesToPc((int)HexConvert.ReadNumber(Data.Skip(Header + p).Take(3).ToArray(), Endian.Little))).Distinct()
                .Select(a => new MemoryChunk(a, CharacterSheets.Block(Data, Header, a)?.CompressedLength ?? 0)).ToList();
            Write(target, packed);
            foreach (int pointer in pointers) Write(pointer, HexConvert.WriteNumber(HexConvert.PcToSnes(target), 3, Endian.Little));
            foreach (var block in old) Release(block.Address, block.Length);
        }

        #region Expanded storage

        /// <summary>The table of the moved addresses. Null without expanded storage, or when its place is used by something else.</summary>
        public AddressTable ReadTable(bool create)
        {
            if (!ExpandedStorage.IsEnabled(_rom)) return null;
            var table = AddressBook.ReadTable(Data, Header);
            return table == null && create && AddressBook.CreateTable(this, false) ? AddressBook.ReadTable(Data, Header) : table;
        }

        public void Save(AddressTable table) => AddressBook.WriteTable(Data, Header, table);

        /// <summary>Finds free space and keeps it for this data. Returns -1 when there is none.</summary>
        public int Reserve(string module, int from, int size)
        {
            var table = ReadTable(true);
            var target = ExpandedStorage.FindSpace(Data, Header, size).FirstOrDefault();
            if (target == null) return -1;
            Keep(table, module, from, target.Address, size);
            return target.Address;
        }

        /// <summary>Keeps space which the user has chosen.</summary>
        public void Reserve(string module, int from, int address, int size) => Keep(ReadTable(true), module, from, address, size);

        private void Keep(AddressTable table, string module, int from, int address, int size)
        {
            if (table == null || address < ExpandedStorage.NormalSize) return;
            AddressBook.Add(table, module, from, from < ExpandedStorage.NormalSize ? from : AddressEntry.Unknown, new MemoryChunk(address, size));
            Save(table);
        }

        /// <summary>Keeps an empty bank. The last ones are taken first, because everything else starts at the other end.</summary>
        public int ReserveBank(string module, int from)
        {
            const int size = 0x8000;
            if (!ExpandedStorage.IsEnabled(_rom)) return -1;
            var table = ReadTable(true);
            var space = ExpandedStorage.FindSpace(Data, Header, size - 0x100);
            // Battery RAM can be in front of the banks from $70 on.
            for (int bank = 0x380000 - size; bank >= AddressBook.Layout.End; bank -= size)
            {
                byte fill = Data[Header + bank];
                // The search leaves out the first bytes, so all of them are checked.
                if (fill != 0 && fill != 0xFF || !space.Any(c => c.Address >= bank && c.Address < bank + size && c.Address + c.Length == bank + size)) continue;
                int same = 0;
                while (same < size && Data[Header + bank + same] == fill) same++;
                if (same < size) continue;
                Write(bank, new byte[size]);
                Keep(table, module, from, bank, size);
                return bank;
            }
            return -1;
        }

        /// <summary>Keeps empty banks which follow each other. What is left of the last one stays free.</summary>
        /// <param name="limit">Everything has to be in front of this address.</param>
        public int ReserveBanks(string module, int from, int length, int limit)
        {
            const int size = 0x8000;
            if (!ExpandedStorage.IsEnabled(_rom)) return -1;
            var table = ReadTable(true);
            if (table == null) return -1;
            var used = table.Blocks.ToList();
            for (int start = limit - (length + size - 1) / size * size; start >= AddressBook.Layout.End; start -= size)
            {
                if (used.Any(b => b.Address < start + length && b.Address + b.Length > start)) continue;
                int same = 0;
                while (same < length && (Data[Header + start + same] == 0 || Data[Header + start + same] == 0xFF)) same++;
                if (same < length) continue;
                Write(start, new byte[length]);
                Keep(table, module, from, start, length);
                return start;
            }
            return -1;
        }

        /// <summary>How long data at this address can be. A block keeps its space when something shorter is stored in it.</summary>
        public int Room(int address, int length) => Math.Max(length, ReadTable(false)?.Find(address)?.Length ?? 0);

        /// <summary>Gives a block of the expanded storage back, unless something still points to it. The original area stays as it is.</summary>
        /// <param name="length">Used when the block is not in the table, 0 when it is not known.</param>
        public void Release(int address, int length)
        {
            if (address < ExpandedStorage.NormalSize || address >= ExpandedStorage.Register || !ExpandedStorage.IsEnabled(_rom)) return;
            var table = ReadTable(false);
            var block = table?.Find(address);
            // A part of a larger block belongs to that one.
            if (block == null && table != null && table.Blocks.Any(b => address < b.Address + b.Length && address + length > b.Address)) return;
            if (block != null) length = block.Length;
            if (length <= 0 || IsUsed(address, length)) return;
            Write(address, new byte[length]);
            if (block == null) return;
            table.Remove(address);
            Save(table);
        }

        /// <summary>Gives a block back which only one thing had, so nobody has to look for other pointers to it.</summary>
        public void Free(int address)
        {
            var table = ReadTable(false);
            var block = table?.Find(address);
            if (block == null) return;
            Write(address, new byte[block.Length]);
            table.Remove(address);
            Save(table);
        }

        /// <summary>True when there is a pointer to the address outside of the block. Other data which looks like one only costs the space.</summary>
        private bool IsUsed(int address, int length)
        {
            int pointer = HexConvert.PcToSnes(address);
            byte low = (byte)pointer, high = (byte)(pointer >> 8), bank = (byte)(pointer >> 16 & 0x7F);
            int start = Header + address, last = Math.Min(Data.Length, Header + ExpandedStorage.Register) - 2;
            int table = AddressBook.ReadTable(Data, Header) == null ? -1 : Header + AddressBook.Layout.Header;
            for (int i = Header; i < last; i++)
            {
                if (i == start) i += length;
                if (i == table) i = Header + AddressBook.Layout.End;
                if (i < last && Data[i] == low && Data[i + 1] == high && (Data[i + 2] & 0x7F) == bank) return true;
            }
            return false;
        }

        #endregion

        public void Commit(IChangeSource source) => _rom.Group(source, rom =>
        {
            // Many small changes take much longer than a few larger ones.
            const int gap = 32;
            for (int i = 0; i < Data.Length; i++)
            {
                if (Data[i] == rom.Data[i]) continue;
                int start = i, end = i + 1;
                for (i++; i < Data.Length && i < end + gap; i++)
                    if (Data[i] != rom.Data[i]) end = i + 1;
                var bytes = new byte[end - start];
                Buffer.BlockCopy(Data, start, bytes, 0, bytes.Length);
                rom.Write(source, start, bytes);
                i = end;
            }
        });
    }
}
