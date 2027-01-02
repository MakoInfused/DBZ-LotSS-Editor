using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// Items which can turn into another one when they are used. In the original game that is only Launch, and the numbers for it are in the program.
    /// They stay there as long as no other item does this. Otherwise there is a routine with a list for all items, see <see cref="CommandRoutine.Swaps"/>.
    /// </summary>
    internal static class ItemSwaps
    {
        public const int MostBits = 7;
        private const byte None = 0xFF;

        // The game compares some bits of a counter with 0. A branch behind it leaves the item as it is.
        private const byte BranchIfNotZero = 0xD0, BranchAlways = 0x80;

        /// <summary>One in 1, 2, 4... cases, so <see cref="Bits"/> is how many bits of a counter have to be 0.</summary>
        internal struct Swap
        {
            public int Bits, Item;
        }

        private static int At(string name) => GameLayout.Get("Items." + name);

        /// <summary>The only item which can do this in the original game.</summary>
        private static int Original(RomWorkspace work) => work.Data[work.Header + At("SwapItem")];

        /// <summary>What an item turns into at first, when somebody turns this on.</summary>
        public static int Usual => RomDocument.Current.Data[RomDocument.Current.HeaderSize + At("SwapTo")];

        private static bool IsMask(byte mask) => (mask & mask + 1) == 0 && mask < 1 << MostBits;
        private static byte Mask(int bits) => (byte)((1 << bits) - 1);
        private static int CountBits(byte mask) => Enumerable.Range(0, 8).Count(b => (mask >> b & 1) != 0);

        /// <summary>All items which turn into another one, or null when a patch has changed the program there.</summary>
        public static Dictionary<int, Swap> Read() => RomDocument.Current.IsOpen ? Read(new RomWorkspace()) : null;

        private static Dictionary<int, Swap> Read(RomWorkspace work)
        {
            var swaps = new Dictionary<int, Swap>();
            int block = CommandRoutine.Swaps.Find(work);
            if (block >= 0)
            {
                for (int i = 0; i < CommandRoutine.Swaps.Routine.DataLength / 2; i++)
                {
                    int at = work.Header + block + i * 2;
                    if (work.Data[at + 1] != None) swaps.Add(i, new Swap { Bits = CountBits(work.Data[at]), Item = work.Data[at + 1] });
                }
                return swaps;
            }
            byte Get(string name) => work.Data[work.Header + At(name)];
            byte branch = Get("SwapBranch"), mask = Get("SwapChance");
            if (branch != BranchIfNotZero && branch != BranchAlways || !IsMask(mask)) return null;
            if (branch == BranchIfNotZero) swaps.Add(Original(work), new Swap { Bits = CountBits(mask), Item = Get("SwapTo") });
            return swaps;
        }

        /// <param name="swap">Null when the item always stays what it is.</param>
        /// <exception cref="InvalidOperationException">There is no space for the routine, or the program was changed there.</exception>
        public static void Set(IChangeSource source, int item, Swap? swap) => PlacePlan.Run(() =>
        {
            var work = new RomWorkspace();
            var swaps = Read(work) ?? throw new InvalidOperationException("The program is not the one of the original game there, probably because of a patch.");
            if (swap == null) swaps.Remove(item);
            else swaps[item] = swap.Value;

            int block = CommandRoutine.Swaps.Find(work), original = Original(work);
            void Put(string name, byte value) => work.Write(At(name), new[] { value });
            if (swaps.Keys.All(i => i == original))
            {
                if (block >= 0) CommandRoutine.Swaps.Uninstall(work);
                bool isOn = swaps.TryGetValue(original, out var only);
                Put("SwapBranch", isOn ? BranchIfNotZero : BranchAlways);
                if (isOn)
                {
                    Put("SwapChance", Mask(only.Bits));
                    Put("SwapTo", (byte)only.Item);
                }
            }
            else
            {
                if (block < 0) block = CommandRoutine.Swaps.Install(work);
                Put("SwapBranch", BranchAlways);
                work.Write(block, Enumerable.Range(0, CommandRoutine.Swaps.Routine.DataLength / 2).SelectMany(i => swaps.TryGetValue(i, out var s) ? new[] { Mask(s.Bits), (byte)s.Item } : new[] { None, None }).ToArray());
            }
            work.Commit(source);
        });
    }
}
