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

            /// <summary>Where the address of the routine is in the changed bytes, and which part of the block it is.</summary>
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

        /// <returns>Where the block of a module is, or -1.</returns>
        public static int Find(byte[] data, int header, string module) =>
            ExpandedStorage.IsEnabled(RomDocument.Current) && AddressBook.ReadTable(data, header) is AddressTable table ? AddressBook.FindBlock(table, module) : -1;

        /// <param name="what">The subject of the messages, such as "The original game has no option for this".</param>
        /// <exception cref="InvalidOperationException">There is no space for the routine, or the program was changed there.</exception>
        public int Install(RomWorkspace work, string module, string what)
        {
            var rom = RomDocument.Current;
            if (!ExpandedStorage.IsEnabled(rom)) throw new InvalidOperationException($"{what}, so a small routine has to be added in the expanded storage. {ExpandedStorage.Advice(rom)}");
            foreach (var patch in Patches)
                if (!work.Data.Skip(work.Header + HexConvert.ToInt(patch.Address)).Take(patch.Original.Length / 2).SequenceEqual(Bytes(patch.Original)))
                    throw new InvalidOperationException($"The program is not the one of the original game there, probably because of a patch (at {patch.Address}). So this cannot be changed.");

            var code = Bytes(Code);
            int block = work.Reserve(module, HexConvert.ToInt(Patches[0].Address), DataLength + code.Length);
            if (block < 0) throw new InvalidOperationException("There is no space for the routine. " + ExpandedStorage.Advice(rom));
            int start = HexConvert.PcToSnes(block);
            void Place(byte[] bytes, int at, int target) => HexConvert.WriteNumber(start + target, 3, Endian.Little).CopyTo(bytes, at);
            foreach (int place in AddressesAt) Place(code, place, (int)HexConvert.ReadNumber(code.Skip(place).Take(3).ToArray(), Endian.Little));
            work.Write(block, new byte[DataLength]);
            work.Write(block + DataLength, code);
            foreach (var patch in Patches)
            {
                var bytes = Bytes(patch.Changed);
                Place(bytes, patch.AddressAt, HexConvert.ToInt(patch.Target));
                work.Write(HexConvert.ToInt(patch.Address), bytes);
            }
            return block;
        }

        /// <summary>Gives the program its original bytes again and removes the block.</summary>
        public void Uninstall(RomWorkspace work, string module)
        {
            int block = Find(work.Data, work.Header, module);
            if (block < 0) return;
            foreach (var patch in Patches) work.Write(HexConvert.ToInt(patch.Address), Bytes(patch.Original));
            work.Free(block);
        }
    }
}
