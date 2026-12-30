using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using HexTools.Core;
using Newtonsoft.Json;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// The lists of pieces of the map characters, the flyers and the great apes have pointers without a bank, because the program has the bank as a number.
    /// The first list which needs more space moves all lists of its kind to a bank of the expanded storage, at the same place in the bank, and changes that number.
    /// The map characters are drawn from many places, but all of them end in two routines. So these look for the bank, and the pointers stay in the original one.
    /// The addresses in the lists of the editor stay the original ones. PieceBanks.json has the places, Documents/expanded-rom-format.md explains it.
    /// </summary>
    internal static class PieceBanks
    {
        public const string FileName = "PieceBanks.json", Characters = "Characters", Flyers = "Flyers", GreatApes = "GreatApes";
        private const int BankSize = 0x8000;
        private const byte Free = 0xFF;

        private sealed class Patch
        {
            public string Address { get; set; }
            public string Original { get; set; }

            /// <summary>The new bytes, or null when only the number of the bank changes.</summary>
            public string Changed { get; set; }

            /// <summary>Which of the bytes is the number of the bank.</summary>
            public int BankAt { get; set; }
        }

        /// <summary>A small routine in the free part of the new bank.</summary>
        private sealed class Routine
        {
            public string Address { get; set; }
            public string Code { get; set; }
            public int BankAt { get; set; }
        }

        private sealed class PieceBank
        {
            public string Name { get; set; }
            public string Module { get; set; }
            public string Bank { get; set; }

            /// <summary>What the program reads there: from, and the first address behind it. Everything else in the new bank is free.</summary>
            public List<string[]> Keep { get; set; }

            /// <summary>Instead of <see cref="Keep"/>: what the new bank does not need, because the program only reads it in the original one.</summary>
            public List<string[]> Free { get; set; }

            /// <summary>The program still reads the pointers in the original bank as well.</summary>
            public bool KeepsPointers { get; set; }
            public Routine Routine { get; set; }
            public List<Patch> Patches { get; set; }
        }

        private sealed class Settings
        {
            public List<PieceBank> Banks { get; set; }
        }

        private static Settings _settings;

        /// <returns>What is wrong with the file, or null.</returns>
        public static string Load(string path, byte[] builtIn)
        {
            string problem = null;
            try
            {
                if (File.Exists(path))
                {
                    _settings = Parse(File.ReadAllText(path));
                    return null;
                }
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException || ex is FormatException)
            {
                problem = $"{FileName}: {ex.Message}";
            }
            _settings = Parse(Encoding.UTF8.GetString(builtIn).TrimStart('\uFEFF'));
            return problem;
        }

        private static Settings Parse(string text)
        {
            var settings = JsonConvert.DeserializeObject<Settings>(text);
            foreach (string name in new[] { Characters, Flyers, GreatApes })
            {
                var bank = settings?.Banks?.FirstOrDefault(b => b.Name == name);
                if (bank?.Module == null || bank.Bank == null || (bank.Keep ?? bank.Free)?.All(k => k?.Length == 2) != true || !(bank.Patches?.Count > 0)
                    || bank.Patches.Any(p => p.Address == null || p.Original == null || p.BankAt < 0 || p.BankAt >= p.Original.Length / 2 || p.Changed != null && p.Changed.Length != p.Original.Length)) throw new FormatException($"The bank {name} is not complete.");
            }
            return settings;
        }

        private static PieceBank Find(string name) => _settings.Banks.First(b => b.Name == name);
        private static int At(string address) => HexConvert.ToInt(address);
        private static byte[] Bytes(string hex) => Enumerable.Range(0, hex.Length / 2).Select(i => Convert.ToByte(hex.Substring(i * 2, 2), 16)).ToArray();

        /// <summary>The bank which the program uses now, taken from the program itself.</summary>
        private static int Current(PieceBank bank, byte[] data, int header)
        {
            var patch = bank.Patches[0];
            int at = header + At(patch.Address);
            var bytes = Bytes(patch.Changed ?? patch.Original);
            if (at + bytes.Length > data.Length || Enumerable.Range(0, bytes.Length).Any(i => i != patch.BankAt && data[at + i] != bytes[i])) return At(bank.Bank);
            int address = HexConvert.SnesToPc(data[at + patch.BankAt] << 16 | BankSize) & -BankSize;
            return address >= ExpandedStorage.NormalSize && header + address + BankSize <= data.Length ? address : At(bank.Bank);
        }

        /// <summary>Where something of the original bank is now. Other addresses stay the same.</summary>
        public static int Locate(string name, byte[] data, int header, int address)
        {
            var bank = Find(name);
            return (address & -BankSize) == At(bank.Bank) ? Current(bank, data, header) | address & BankSize - 1 : address;
        }

        /// <summary>Lets a pointer lead to another list of the same bank.</summary>
        /// <param name="pointer">Its original place.</param>
        public static void Point(RomWorkspace work, string name, int pointer, int target)
        {
            var bytes = HexConvert.WriteNumber(HexConvert.PcToSnes(target) & 0xFFFF, 2, Endian.Little);
            work.Write(Locate(name, work.Data, work.Header, pointer), bytes);
            if (Find(name).KeepsPointers) work.Write(pointer, bytes);
        }

        /// <summary>Stores a list which is longer than the one before, and changes its pointers.</summary>
        /// <param name="old">The list which the pointers had until now, or null when something else still uses it.</param>
        /// <param name="pointers">Their original places.</param>
        /// <param name="used">All lists of this kind.</param>
        /// <exception cref="InvalidOperationException">There is no expanded storage, or a patch has changed the program.</exception>
        public static void Store(RomWorkspace work, string name, MemoryChunk old, byte[] bytes, int[] pointers, IEnumerable<MemoryChunk> used)
        {
            var bank = Find(name);
            var all = used.ToList();
            int address = Current(bank, work.Data, work.Header);
            if (address == At(bank.Bank)) address = Move(work, bank, bytes.Length, all);

            if (old != null)
            {
                // Lists can have parts in common.
                int Place(MemoryChunk chunk) => chunk.Address & BankSize - 1;
                var others = all.Where(u => Place(u) != Place(old)).Select(u => new MemoryChunk(Place(u), u.Length));
                foreach (var rest in SpaceRegister.Remove(new[] { new MemoryChunk(Place(old), old.Length) }, others)) work.Write(address | rest.Address, Enumerable.Repeat(Free, rest.Length).ToArray());
            }
            var target = Relocation.Candidates(work.Data, work.Header, bytes.Length, address).FirstOrDefault(c => (c.Address & -BankSize) == address && work.Data[work.Header + c.Address] == Free)
                ?? throw new InvalidOperationException($"This needs {bytes.Length:N0} bytes, but the bank for these assemblies is full. Use fewer pieces in some others.");
            work.Write(target.Address, bytes);
            foreach (int pointer in pointers) Point(work, name, pointer, target.Address);
        }

        /// <summary>The banks which the program uses now, for the table of the moved addresses.</summary>
        public static IEnumerable<StoredBlock> FindStored(byte[] data, int header) => _settings.Banks.Select(b => new StoredBlock
        {
            Module = b.Module,
            Address = Current(b, data, header),
            Length = BankSize,
            Original = At(b.Bank)
        });

        private static int Move(RomWorkspace work, PieceBank bank, int length, IEnumerable<MemoryChunk> used)
        {
            if (!ExpandedStorage.IsEnabled(RomDocument.Current))
                throw new InvalidOperationException($"This needs {length:N0} bytes, which is more than its place has. Longer assemblies go to the expanded storage. {ExpandedStorage.Advice(RomDocument.Current)}");
            foreach (var patch in bank.Patches)
                if (!work.Data.Skip(work.Header + At(patch.Address)).Take(patch.Original.Length / 2).SequenceEqual(Bytes(patch.Original)))
                    throw new InvalidOperationException($"The code which loads the assemblies is not the one of the original game, probably because of a patch (at {patch.Address}). So they cannot be moved.");

            int from = At(bank.Bank);
            MemoryChunk Chunk(string[] range) => new MemoryChunk(At(range[0]), At(range[1]) - At(range[0]));
            var keep = (bank.Keep?.Select(Chunk) ?? SpaceRegister.Remove(new[] { new MemoryChunk(from, BankSize) }, bank.Free.Select(Chunk))).Concat(used.Where(u => (u.Address & -BankSize) == from)).ToList();
            int target = work.ReserveBank(bank.Module, from);
            if (target < 0) throw new InvalidOperationException("There is no empty bank for the assemblies. " + ExpandedStorage.Advice(RomDocument.Current));
            work.Write(target, Enumerable.Repeat(Free, BankSize).ToArray());
            foreach (var chunk in keep) work.Write(target | chunk.Address & BankSize - 1, work.Data.Skip(work.Header + chunk.Address).Take(chunk.Length).ToArray());
            byte number = (byte)(HexConvert.PcToSnes(target) >> 16);
            byte[] Fill(string hex, int place)
            {
                var bytes = Bytes(hex);
                bytes[place] = number;
                return bytes;
            }
            if (bank.Routine != null) work.Write(target | At(bank.Routine.Address) & BankSize - 1, Fill(bank.Routine.Code, bank.Routine.BankAt));
            foreach (var patch in bank.Patches) work.Write(At(patch.Address), Fill(patch.Changed ?? patch.Original, patch.BankAt));
            return target;
        }
    }
}
