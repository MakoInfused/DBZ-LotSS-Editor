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
            Header = _rom.HeaderSize;
            // A trial can need more room than there is.
            Data = new byte[PlacePlan.IsTrial ? Math.Max(_rom.Length, Header + ExpandedStorage.ExpandedSize) : _rom.Length];
            Buffer.BlockCopy(_rom.Data, 0, Data, 0, _rom.Length);
        }

        public byte[] Data { get; }
        public int Header { get; }

        public void Write(int address, byte[] bytes) => Buffer.BlockCopy(bytes, 0, Data, Header + address, bytes.Length);

        /// <summary>Puts compressed graphics into the expanded storage and changes their 24 bit pointers.</summary>
        /// <param name="module">What it is, for the table of the moved addresses.</param>
        /// <param name="from">Where the graphics are until now.</param>
        public void MoveGraphics(string module, int from, byte[] packed, int[] pointers, string name)
        {
            int target = Reserve(module, from, packed.Length, -1, $"{AddressBook.NameOf(AddressBook.Id(module))} ({name})");
            if (target < 0) throw new InvalidOperationException($"{name} needs {packed.Length:N0} bytes. " + ExpandedStorage.Advice(_rom));
            MoveGraphics(packed, pointers, target);
        }

        /// <param name="target">Free space, which was reserved before.</param>
        public void MoveGraphics(byte[] packed, int[] pointers, int target)
        {
            var old = pointers.Select(p => GameAddress.ToOffset((int)HexConvert.ReadNumber(Data.Skip(Header + p).Take(3).ToArray(), Endian.Little))).Distinct()
                .Select(a => new MemoryChunk(a, CharacterSheets.Block(Data, Header, a)?.CompressedLength ?? 0)).ToList();
            Write(target, packed);
            foreach (int pointer in pointers) Write(pointer, HexConvert.WriteNumber(GameAddress.FromOffset(target), 3, Endian.Little));
            foreach (var block in old) Release(block.Address, block.Length);
        }

        /// <summary>True for everything which the editor has added.</summary>
        public bool IsAdded(int address) => ExpandedStorage.IsAdded(Data, Header, address);

        #region Expanded storage

        /// <summary>The table of the moved addresses. Null without expanded storage, or when its place is used by something else.</summary>
        public AddressTable ReadTable(bool create)
        {
            var table = AddressBook.ReadTable(Data, Header);
            if (table != null || !create) return table;
            return (ExpandedStorage.IsEnabled(_rom) ? AddressBook.CreateTable(this, false) : AddressBook.CreateSmallTable(this)) ? AddressBook.ReadTable(Data, Header) : null;
        }

        public void Save(AddressTable table) => AddressBook.WriteTable(Data, Header, table);

        /// <summary>Finds free space and keeps it for this data. Returns -1 when there is none.</summary>
        /// <param name="bank">Without expanded storage: the start of the only bank where the game can use it, or -1.</param>
        /// <param name="title">What the user is asked about, or null for the name of the module.</param>
        /// <param name="reason">What it is for, or null for what AddressTable.json says about the module.</param>
        /// <exception cref="NoPlaceException">The user did not choose a place in the original area.</exception>
        public int Reserve(string module, int from, int size, int bank = -1, string title = null, string reason = null)
        {
            if (!ExpandedStorage.IsEnabled(_rom))
            {
                int place = FindOriginalPlace(title ?? AddressBook.NameOf(AddressBook.Id(module)) ?? module, size, bank, reason ?? AddressBook.ReasonOf(module));
                if (place < 0) return -1;
                if (!PlacePlan.IsTrial && StoragePlaces.IsAdded(Data, Header, place, size)) throw new InvalidOperationException("Two parts of this change would be at the same place, so nothing was changed. Choose another place for one of them.");
                // The table comes second, so that it does not take the place which was chosen.
                Fill(place, size, 0);
                var small = ReadTable(true);
                if (small == null) throw new InvalidOperationException("There is no free place for the table in which the editor keeps track of what it adds to the ROM. " + ExpandedStorage.Advice(_rom));
                Keep(small, module, from, place, size);
                return place;
            }
            var table = ReadTable(true);
            var target = ExpandedStorage.FindSpace(Data, Header, size).FirstOrDefault();
            if (target == null) return -1;
            Keep(table, module, from, target.Address, size);
            return target.Address;
        }

        /// <summary>Keeps space which the user has chosen.</summary>
        public void KeepPlace(string module, int from, int address, int size)
        {
            // The table does not go to the same place then.
            if (address < ExpandedStorage.NormalSize) Fill(address, size, 0);
            Keep(ReadTable(true), module, from, address, size);
        }

        private void Keep(AddressTable table, string module, int from, int address, int size)
        {
            if (table == null) return;
            bool wasMoved = from >= ExpandedStorage.NormalSize || table.Find(from) != null;
            AddressBook.Add(table, module, from, wasMoved ? AddressEntry.Unknown : from, new MemoryChunk(address, size));
            Save(table);
            if (wasMoved && from != AddressEntry.Unknown) RomNotes.Follow(this, module, from, address);
        }

        /// <summary>A free place of the original area, chosen by the user or by itself. -1 when he does not want to use that area, or when there is none.</summary>
        public int FindOriginalPlace(string title, int size, int bank = -1, string reason = null)
        {
            if (PlacePlan.Next(title, reason, size, bank) is int planned) return planned;
            var use = ExpandedStorage.Use();
            if (use == OriginalSpace.Never || ExpandedStorage.Choose == null) return -1;
            if (use == OriginalSpace.Automatic)
            {
                var places = StoragePlaces.FindPlaces(this, StoragePlaces.Read(Data, Header), size, bank);
                // By itself, the editor only takes what is free for sure. The smallest one leaves the large ones for something else, and texts cannot go to other banks.
                var place = places.Where(p => p.State == StorageState.Free).OrderBy(p => bank < 0 && StoragePlaces.IsNeeded(p.Address) ? 1 : 0).ThenBy(p => p.Length).FirstOrDefault();
                if (place != null) return place.Address;
            }
            return ExpandedStorage.Choose(new PlaceRequest { Work = this, Title = title, Reason = reason, Size = size, Bank = bank }) ?? throw new NoPlaceException();
        }

        public void Fill(int address, int length, byte value) => Write(address, Enumerable.Repeat(value, length).ToArray());

        /// <summary>What empty space of an area has. The game itself uses FF.</summary>
        private static byte EmptyAt(int address) => (byte)(address < ExpandedStorage.NormalSize ? 0xFF : 0);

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
            var table = ReadTable(false);
            var block = table?.Find(address);
            // What the game has there itself stays.
            if (block == null && (address < ExpandedStorage.NormalSize || address >= ExpandedStorage.Register || !ExpandedStorage.IsEnabled(_rom))) return;
            // A part of a larger block belongs to that one.
            if (block == null && table != null && table.Blocks.Any(b => address < b.Address + b.Length && address + length > b.Address)) return;
            if (block != null) length = block.Length;
            if (length <= 0 || IsUsed(address, length) || RomNotes.HasItem(this, address)) return;
            // Several poses of a battler can be in one block, and only the first of them leads to its start.
            if (block != null && BattlerPoses.IsUsed(Data, Header, address, length)) return;
            Fill(address, length, EmptyAt(address));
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
            Fill(address, block.Length, EmptyAt(address));
            table.Remove(address);
            Save(table);
        }

        /// <summary>True when there is a pointer to the address outside of the block. Other data which looks like one only costs the space.</summary>
        private bool IsUsed(int address, int length)
        {
            int pointer = GameAddress.FromOffset(address);
            byte low = (byte)pointer, high = (byte)(pointer >> 8), bank = (byte)(pointer >> 16 & 0x7F);
            int start = Header + address, last = Math.Min(Data.Length, Header + ExpandedStorage.Register) - 2;
            var layout = AddressBook.FindLayout(Data, Header);
            int table = layout == null ? -1 : Header + layout.Header;
            for (int i = Header; i < last; i++)
            {
                if (i == start) i += length;
                if (i == table) i = Header + layout.End;
                if (i < last && Data[i] == low && Data[i + 1] == high && (Data[i + 2] & 0x7F) == bank) return true;
            }
            return false;
        }

        #endregion

        public void Commit(IChangeSource source)
        {
            PlacePlan.Commit(source);
            _rom.Group(source, rom => Write(source, rom));
        }

        private void Write(IChangeSource source, RomDocument rom)
        {
            // Many small changes take much longer than a few larger ones.
            const int gap = 32;
            int length = Math.Min(Data.Length, rom.Length);
            for (int i = 0; i < length; i++)
            {
                if (Data[i] == rom.Data[i]) continue;
                int start = i, end = i + 1;
                for (i++; i < length && i < end + gap; i++)
                    if (Data[i] != rom.Data[i]) end = i + 1;
                var bytes = new byte[end - start];
                Buffer.BlockCopy(Data, start, bytes, 0, bytes.Length);
                rom.Write(source, start, bytes);
                i = end;
            }
        }
    }
}
