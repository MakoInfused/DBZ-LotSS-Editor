using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>A character who is this battler can reach a higher level than usual.</summary>
    public sealed class LevelStage
    {
        /// <summary>No battler has this number, so the entry only makes the table longer. The game never finds it.</summary>
        internal const int Nobody = 0xFF;

        public int Character { get; set; }
        public int Battler { get; set; }
        public int MaxLevel { get; set; }
    }

    /// <summary>
    /// More levels for characters who have become another battler, such as Goku up to 47, as a Super Saiyan up to 60, and as the next one up to 80. The game asks for the highest level
    /// in two places. The routine looks into its list there, and the usual highest level counts for everybody who is not in it. The list is right behind the code and ends with FF, so it can
    /// be as long as needed. It is only in the ROM while there is an entry. <see cref="LevelTables"/> makes the level tables long enough.
    /// </summary>
    internal static class LevelStages
    {
        internal sealed class Patch
        {
            public string Address { get; set; }
            public string Original { get; set; }

            /// <summary>The address of the routine comes behind the first byte.</summary>
            public string Changed { get; set; }

            /// <summary>Where the game enters the code.</summary>
            public int Entry { get; set; }
        }

        internal sealed class Settings
        {
            public string Code { get; set; }

            /// <summary>Addresses in the code, which are stored as the distance from its start.</summary>
            public List<int> AddressesAt { get; set; }
            public List<Patch> Patches { get; set; }
            public bool IsValid => Code != null && AddressesAt != null && Patches?.Count > 0 && Patches.All(p => p.Original != null && p.Original.Length == p.Changed?.Length);
        }

        private const string Module = "LevelStages";
        private const int EntryLength = 3, Spare = 8;
        private const byte End = 0xFF;

        public static Settings Current { get; set; }

        private static byte[] Bytes(string hex) => HexConvert.FromHexString(hex);

        private static int FindBlock(byte[] data, int header) => AddressBook.ReadTable(data, header) is AddressTable table ? AddressBook.FindBlock(table, Module) : -1;

        /// <summary>All entries. The first one for a battler counts.</summary>
        public static List<LevelStage> Read(byte[] data, int header)
        {
            var stages = new List<LevelStage>();
            int block = FindBlock(data, header);
            if (block < 0) return stages;
            int end = header + block + AddressBook.ReadTable(data, header).Find(block).Length;
            for (int at = header + block + Current.Code.Length / 2; at + EntryLength <= end && data[at] != End; at += EntryLength)
                stages.Add(new LevelStage { Character = data[at], Battler = data[at + 1], MaxLevel = data[at + 2] });
            return stages;
        }

        /// <summary>Changes the list. Without entries, the program is the original one again.</summary>
        /// <exception cref="InvalidOperationException">There is no space, or the program was changed there.</exception>
        public static void Write(RomWorkspace work, IReadOnlyCollection<LevelStage> stages)
        {
            int block = FindBlock(work.Data, work.Header), code = Current.Code.Length / 2, size = code + stages.Count * EntryLength + 1;
            if (stages.Count == 0)
            {
                if (block < 0) return;
                foreach (var patch in Current.Patches) work.Write(HexConvert.ToInt(patch.Address), Bytes(patch.Original));
                work.Free(block);
                return;
            }
            if (block < 0)
                foreach (var patch in Current.Patches)
                    if (!work.Data.Skip(work.Header + HexConvert.ToInt(patch.Address)).Take(patch.Original.Length / 2).SequenceEqual(Bytes(patch.Original)))
                        throw new InvalidOperationException($"The program is not the one of the original game where it asks for the highest level, probably because of a patch (at {patch.Address}). So this cannot be changed.");
            int length = block < 0 ? 0 : work.ReadTable(false).Find(block).Length;
            if (size > length)
            {
                if (block >= 0) work.Free(block);
                length = size + Spare * EntryLength;
                block = work.Reserve(Module, AddressEntry.Unknown, length);
                if (block < 0) throw new InvalidOperationException($"The list of the levels needs {length:N0} bytes. " + ExpandedStorage.Advice(RomDocument.Current));
            }
            var bytes = Bytes(Current.Code);
            byte[] Long(int place) => HexConvert.WriteNumber(GameAddress.FromOffset(block) + place, 3, Endian.Little);
            foreach (int at in Current.AddressesAt) Long((int)HexConvert.ReadNumber(bytes.Skip(at).Take(3).ToArray(), Endian.Little)).CopyTo(bytes, at);
            var list = stages.SelectMany(s => new[] { (byte)s.Character, (byte)s.Battler, (byte)s.MaxLevel });
            work.Write(block, bytes.Concat(list).Concat(Enumerable.Repeat(End, length - size + 1)).ToArray());
            foreach (var patch in Current.Patches)
            {
                var changed = Bytes(patch.Changed);
                Long(patch.Entry).CopyTo(changed, 1);
                work.Write(HexConvert.ToInt(patch.Address), changed);
            }
        }
    }
}
