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

        /// <summary>Puts data into free space of the bank it was in, behind the table of its pointers. These have no bank of their own.</summary>
        public bool MoveInBank(int table, byte[] bytes, int[] pointers)
        {
            int bank = table & ~0x7FFF;
            var target = Relocation.Candidates(Data, Header, bytes.Length, bank).FirstOrDefault(c => (c.Address & ~0x7FFF) == bank && c.Address > table);
            if (target == null) return false;
            Write(target.Address, bytes);
            foreach (int pointer in pointers) Write(pointer, HexConvert.WriteNumber(HexConvert.PcToSnes(target.Address) & 0xFFFF, 2, Endian.Little));
            return true;
        }

        /// <summary>Puts compressed graphics into free space, or the expanded storage, and changes their 24 bit pointers.</summary>
        public void MoveGraphics(byte[] packed, int[] pointers, string name)
        {
            int target = Reserve(packed.Length);
            if (target < 0) throw new InvalidOperationException($"{name} needs {packed.Length:N0} bytes of free space. " + ExpandedStorage.Advice(_rom));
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

        private List<MemoryChunk> Blocks => ExpandedStorage.IsEnabled(_rom) ? SpaceRegister.Read(Data, Header, ExpandedStorage.Register) : new List<MemoryChunk>();

        private void Save(IEnumerable<MemoryChunk> blocks) => SpaceRegister.Write(Data, Header, ExpandedStorage.Register, ExpandedStorage.RegisterSize, blocks);

        /// <summary>Finds free space and keeps it for this data. Returns -1 when there is none.</summary>
        public int Reserve(int size)
        {
            var target = ExpandedStorage.FindSpace(Data, Header, size).FirstOrDefault();
            if (target == null) return -1;
            Reserve(target.Address, size);
            return target.Address;
        }

        public void Reserve(int address, int size)
        {
            if (address >= ExpandedStorage.NormalSize && ExpandedStorage.IsEnabled(_rom)) Save(Blocks.Concat(new[] { new MemoryChunk(address, size) }));
        }

        /// <summary>Keeps an empty bank. The last ones are taken first, because everything else starts at the other end.</summary>
        public int ReserveBank()
        {
            const int size = 0x8000;
            if (!ExpandedStorage.IsEnabled(_rom)) return -1;
            var blocks = Blocks;
            // Battery RAM can be in front of the banks from $70 on.
            for (int bank = 0x380000 - size; bank >= ExpandedStorage.NormalSize; bank -= size)
            {
                byte fill = Data[Header + bank];
                if (fill != 0 && fill != 0xFF || blocks.Any(b => b.Address < bank + size && b.Address + b.Length > bank)) continue;
                int same = 0;
                while (same < size && Data[Header + bank + same] == fill) same++;
                if (same < size) continue;
                Write(bank, new byte[size]);
                Reserve(bank, size);
                return bank;
            }
            return -1;
        }

        /// <summary>How long data at this address can be. A block keeps its space when something shorter is stored in it.</summary>
        public int Room(int address, int length) => Math.Max(length, Blocks.FirstOrDefault(b => b.Address == address)?.Length ?? 0);

        /// <summary>Gives a block of the expanded storage back, unless something still points to it. The original area stays as it is.</summary>
        /// <param name="length">Used when the block was not reserved, 0 when it is not known.</param>
        public void Release(int address, int length)
        {
            if (address < ExpandedStorage.NormalSize || address >= ExpandedStorage.Register || !ExpandedStorage.IsEnabled(_rom)) return;
            var blocks = Blocks;
            var block = blocks.FirstOrDefault(b => b.Address == address);
            // A part of a larger block belongs to that one.
            if (block == null && blocks.Any(b => address < b.Address + b.Length && address + length > b.Address)) return;
            if (block != null) length = block.Length;
            if (length <= 0 || IsUsed(address, length)) return;
            Write(address, new byte[length]);
            if (block != null) Save(blocks.Where(b => b != block));
        }

        /// <summary>True when there is a pointer to the address outside of the block. Other data which looks like one only costs the space.</summary>
        private bool IsUsed(int address, int length)
        {
            int pointer = HexConvert.PcToSnes(address);
            byte low = (byte)pointer, high = (byte)(pointer >> 8), bank = (byte)(pointer >> 16 & 0x7F);
            int start = Header + address, last = Math.Min(Data.Length, Header + ExpandedStorage.Register) - 2;
            for (int i = Header; i < last; i++)
            {
                if (i == start) i += length;
                if (i < last && Data[i] == low && Data[i + 1] == high && (Data[i + 2] & 0x7F) == bank) return true;
            }
            return false;
        }

        #endregion

        public void Commit(IChangeSource source) => _rom.Group(source, rom =>
        {
            for (int i = 0; i < Data.Length; i++)
            {
                if (Data[i] == rom.Data[i]) continue;
                int start = i;
                while (i < Data.Length && Data[i] != rom.Data[i]) i++;
                rom.Write(source, start, Data.Skip(start).Take(i - start).ToArray());
            }
        });
    }
}
