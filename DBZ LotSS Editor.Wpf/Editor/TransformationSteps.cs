using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>One transformation of a character. The first one starts from the base form, and every other one from the battler of the one before.</summary>
    internal sealed class TransformationStep
    {
        public int Battler { get; set; }

        /// <summary>The row of the level table with the values, which is also the level after it. 0 for somebody without levels.</summary>
        public int Row { get; set; }

        /// <summary>Null when it does not start by itself.</summary>
        public LevelTables.Trigger Trigger { get; set; }
    }

    /// <summary>
    /// The transformations after the first one. The list ends with FF, so it can be as long as needed, and it is only in the ROM while there is an entry.
    /// The tables of <see cref="LevelTables"/> have its address.
    /// </summary>
    internal static class TransformationSteps
    {
        internal sealed class Entry
        {
            public int Character { get; set; }

            /// <summary>Who the character is before it.</summary>
            public int From { get; set; }
            public TransformationStep Step { get; set; }
        }

        private const string Module = "TransformationSteps";
        private const int EntryLength = 10, Spare = 3;
        private const byte End = 0xFF;

        private static int FindBlock(byte[] data, int header) => AddressBook.ReadTable(data, header) is AddressTable table ? AddressBook.FindBlock(table, Module) : -1;

        /// <summary>All entries. The ones of a character are in the order in which they happen.</summary>
        public static List<Entry> Read(byte[] data, int header)
        {
            var entries = new List<Entry>();
            int block = FindBlock(data, header);
            if (block < 0) return entries;
            int end = header + block + AddressBook.ReadTable(data, header).Find(block).Length;
            for (int at = header + block; at + EntryLength <= end && data[at] != End; at += EntryLength)
                entries.Add(new Entry
                {
                    Character = data[at], From = data[at + 1],
                    Step = new TransformationStep { Battler = data[at + 2], Row = data[at + 3], Trigger = LevelTables.Trigger.Read(data[at + 4], data[at + 5], data[at + 6], data[at + 7], data[at + 8] | data[at + 9] << 8) }
                });
            return entries;
        }

        /// <returns>Where the list is now, or -1 without entries.</returns>
        /// <exception cref="InvalidOperationException">There is no space.</exception>
        public static int Write(RomWorkspace work, IReadOnlyCollection<Entry> entries)
        {
            int block = FindBlock(work.Data, work.Header), size = entries.Count * EntryLength + 1;
            if (entries.Count == 0)
            {
                if (block >= 0) work.Free(block);
                return -1;
            }
            int length = block < 0 ? 0 : work.ReadTable(false).Find(block).Length;
            if (size > length)
            {
                if (block >= 0) work.Free(block);
                length = size + Spare * EntryLength;
                block = work.Reserve(Module, AddressEntry.Unknown, length);
                if (block < 0) throw new InvalidOperationException($"The list of the transformations needs {length:N0} bytes. " + ExpandedStorage.Advice(RomDocument.Current));
            }
            var list = entries.SelectMany(e => new[] { (byte)e.Character, (byte)e.From, (byte)e.Step.Battler, (byte)e.Step.Row }.Concat(LevelTables.Trigger.ToBytes(e.Step.Trigger)));
            work.Write(block, list.Concat(Enumerable.Repeat(End, length - size + 1)).ToArray());
            return block;
        }
    }
}
