using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// A small routine which the editor adds to the game, with data in front of it, and the places of the program which call it.
    /// It can be anywhere, because the settings say where it has addresses.
    /// </summary>
    internal sealed class RoutineBlock
    {
        internal sealed class Patch
        {
            public string Address { get; set; }
            public string Original { get; set; }
            public string Changed { get; set; }

            /// <summary>Where the address of the routine is in the changed bytes, and which part of the block it is. Without a target, only the bytes change.</summary>
            public int AddressAt { get; set; }
            public string Target { get; set; }
        }

        public int DataLength { get; set; }
        public string Code { get; set; }

        /// <summary>Places in the code with an address, which is stored as the distance from the start of the block.</summary>
        public List<int> AddressesAt { get; set; }
        public List<Patch> Patches { get; set; }

        public bool IsValid => Code != null && DataLength > 0 && AddressesAt != null && Patches != null && Patches.All(p => p.Original != null && p.Original.Length == p.Changed?.Length);

        private static byte[] Bytes(string hex) => Enumerable.Range(0, hex.Length / 2).Select(i => Convert.ToByte(hex.Substring(i * 2, 2), 16)).ToArray();

        #region In the original area

        // A routine can also be in space of the original ROM which the user has chosen. There is no table for that, so it has a mark in front of it:
        // four letters, the number of the module, and its length with 2 bytes. The calls in the program lead there.
        private static readonly byte[] Mark = { 0x4C, 0x6F, 0x54, 0x53 };
        public const int MarkLength = 8;
        private const byte MarkEnd = 0x5A, Empty = 0xFF;

        public int Size => DataLength + Code.Length / 2;

        /// <summary>Where the block of this routine is, no matter which area it is in, or -1.</summary>
        public int Find(byte[] data, int header, string module, bool isEverywhere)
        {
            int block = Find(data, header, module);
            return block >= 0 || !isEverywhere ? block : FindInOriginal(data, header, module);
        }

        private sealed class Call
        {
            public int At, AddressAt;
            public byte[] Changed;
        }

        private List<Call> _calls;

        private static bool IsCall(byte[] data, int at, byte[] changed, int addressAt)
        {
            for (int i = 0; i < changed.Length; i++)
                if ((i < addressAt || i > addressAt + 2) && data[at + i] != changed[i]) return false;
            return true;
        }

        private int FindInOriginal(byte[] data, int header, string module)
        {
            // This is asked very often, so everything is prepared once.
            if (_calls == null) _calls = Patches.Where(p => p.Target != null).Select(p => new Call { At = HexConvert.ToInt(p.Address), AddressAt = p.AddressAt, Changed = Bytes(p.Changed) }).ToList();
            foreach (var patch in _calls)
            {
                var changed = patch.Changed;
                int at = header + patch.At;
                if (at + changed.Length > data.Length || !IsCall(data, at, changed, patch.AddressAt)) continue;
                int target = GameAddress.ToOffset(data[at + patch.AddressAt] | data[at + patch.AddressAt + 1] << 8 | data[at + patch.AddressAt + 2] << 16);
                if (target <= 0 || target >= ExpandedStorage.NormalSize) continue;
                // Another version of the routine can have its entry at another place.
                for (int mark = target - MarkLength; mark >= Math.Max(0, target & ~0x7FFF); mark--)
                    if (ReadMark(data, header, mark, module) is int length && target < mark + MarkLength + length) return mark + MarkLength;
            }
            return -1;
        }

        /// <summary>The length of the block behind a mark, or null.</summary>
        private static int? ReadMark(byte[] data, int header, int mark, string module)
        {
            int at = header + mark;
            if (at + MarkLength > data.Length || data[at] != Mark[0] || data[at + 1] != Mark[1] || data[at + 2] != Mark[2] || data[at + 3] != Mark[3]) return null;
            return data[at + 4] == AddressBook.Id(module) && data[at + 7] == MarkEnd ? data[at + 5] | data[at + 6] << 8 : (int?)null;
        }

        /// <summary>Everything which belongs to a block in the original area, with its mark.</summary>
        public static MemoryChunk FindSpace(byte[] data, int header, int block) =>
            new MemoryChunk(block - MarkLength, MarkLength + (data[header + block - 3] | data[header + block - 2] << 8));

        /// <summary>How long a block is, with its settings.</summary>
        public static int FindSize(byte[] data, int header, int block) =>
            AddressBook.ReadTable(data, header)?.Find(block)?.Length ?? (block < ExpandedStorage.NormalSize ? FindSpace(data, header, block).Length - MarkLength : 0);

        #endregion

        /// <returns>Where the block of a module is in the table of the editor, or -1.</returns>
        public static int Find(byte[] data, int header, string module) =>
            AddressBook.ReadTable(data, header) is AddressTable table ? AddressBook.FindBlock(table, module) : -1;

        /// <param name="what">The subject of the messages, such as "The original game has no option for this".</param>
        /// <exception cref="InvalidOperationException">There is no space for the routine, or the program was changed there.</exception>
        /// <param name="place">Where the user wants to have it, or null for the first free place in the expanded storage.</param>
        public int Install(RomWorkspace work, string module, string what, int? place = null)
        {
            var rom = RomDocument.Current;
            if (place == null && !ExpandedStorage.CanStore(rom)) throw new InvalidOperationException($"{what}, so a small routine has to be added. {ExpandedStorage.Advice(rom)}");
            foreach (var patch in Patches)
                if (!work.Data.Skip(work.Header + HexConvert.ToInt(patch.Address)).Take(patch.Original.Length / 2).SequenceEqual(OriginalOf(work, patch)))
                    throw new InvalidOperationException($"The program is not the one of the original game there, probably because of a patch (at {patch.Address}). So this cannot be changed.");

            var code = GameTables.Retarget(work.Data, work.Header, Bytes(Code));
            int block, from = HexConvert.ToInt(Patches[0].Address);
            if (place == null) block = work.Reserve(module, from, Size);
            else if (place < ExpandedStorage.NormalSize || PlacePlan.IsTrial)
            {
                block = place.Value + MarkLength;
                work.Write(place.Value, Mark.Concat(new[] { (byte)AddressBook.Id(module), (byte)Size, (byte)(Size >> 8), MarkEnd }).ToArray());
            }
            else work.KeepPlace(module, from, block = place.Value, Size);
            if (block < 0) throw new InvalidOperationException("There is no space for the routine. " + ExpandedStorage.Advice(rom));
            int start = GameAddress.FromOffset(block);
            void Place(byte[] bytes, int position, int target) => HexConvert.WriteNumber(start + target, 3, Endian.Little).CopyTo(bytes, position);
            foreach (int at in AddressesAt) Place(code, at, (int)HexConvert.ReadNumber(code.Skip(at).Take(3).ToArray(), Endian.Little));
            work.Write(block, new byte[DataLength]);
            work.Write(block + DataLength, code);
            foreach (var patch in Patches)
            {
                var bytes = Bytes(patch.Changed);
                if (patch.Target != null) Place(bytes, patch.AddressAt, HexConvert.ToInt(patch.Target));
                work.Write(HexConvert.ToInt(patch.Address), bytes);
            }
            return block;
        }

        // The program can have the new address of a table there, see GameTables.
        private static byte[] OriginalOf(RomWorkspace work, Patch patch) => GameTables.Retarget(work.Data, work.Header, Bytes(patch.Original), HexConvert.ToInt(patch.Address));

        /// <summary>True when the routine has changed this byte of the program.</summary>
        public bool Covers(int address) => Patches.Any(p => address >= HexConvert.ToInt(p.Address) && address < HexConvert.ToInt(p.Address) + p.Changed.Length / 2);

        /// <summary>False when an older version of the editor has put another version of the routine there.</summary>
        public bool IsCurrent(byte[] data, int header, int block)
        {
            var code = GameTables.Retarget(data, header, Bytes(Code));
            int at = header + block + DataLength, start = GameAddress.FromOffset(block);
            if (at + code.Length > data.Length) return false;
            foreach (int place in AddressesAt)
                HexConvert.WriteNumber(start + HexConvert.ReadNumber(code.Skip(place).Take(3).ToArray(), Endian.Little), 3, Endian.Little).CopyTo(code, place);
            return data.Skip(at).Take(code.Length).SequenceEqual(code);
        }

        /// <summary>Gives the program its original bytes again and removes the block.</summary>
        public void Uninstall(RomWorkspace work, string module)
        {
            int block = Find(work.Data, work.Header, module, true);
            if (block < 0) return;
            foreach (var patch in Patches) work.Write(HexConvert.ToInt(patch.Address), OriginalOf(work, patch));
            if (work.IsAdded(block)) work.Free(block);
            else
            {
                var space = FindSpace(work.Data, work.Header, block);
                work.Write(space.Address, Enumerable.Repeat(Empty, space.Length).ToArray());
            }
        }
    }
}
