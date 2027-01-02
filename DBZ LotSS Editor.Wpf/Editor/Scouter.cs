using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// The limits of the two scouters: the highest battle power they can measure, and how many battles they last. They are numbers in the program, and for high battle power also in the settings of a routine.
    /// See Documents/game-options.md.
    /// </summary>
    internal sealed class Scouter
    {
        /// <summary>The two items. New items which work like one of them share its limits.</summary>
        public const int ItemA = 0x10, ItemB = 0x11;
        public const int MostBattles = 126;

        /// <summary>The highest limit which fits into the program, and the highest number with 6 digits. For more than one of these, and for enemies with 4 bytes, there is <see cref="GameOption.ScouterPower"/>.</summary>
        private const long MostInProgram = BattlePowerOptions.Largest3, MostDigits = 999999;

        /// <summary>A part of the program with numbers in it, which have a name instead of two digits.</summary>
        private sealed class Form
        {
            private readonly string[] _parts;
            public Form(string text) => _parts = text.Split(' ');
            public int Length => _parts.Length;

            /// <returns>The numbers, or null when the program is another one.</returns>
            public Dictionary<string, int> Read(byte[] bytes)
            {
                var numbers = new Dictionary<string, int>();
                for (int i = 0; i < _parts.Length; i++)
                    if (!byte.TryParse(_parts[i], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte fixedByte)) numbers[_parts[i]] = bytes[i];
                    else if (bytes[i] != fixedByte) return null;
                return numbers;
            }

            public byte[] Create(Dictionary<string, int> numbers) =>
                _parts.Select(p => numbers.TryGetValue(p, out int number) ? (byte)number : byte.Parse(p, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToArray();
        }

        // x is the first scouter and y the second one, from the lowest byte on. The original program only has 2 bytes for the first one.
        // The other version has 3 bytes for both, and is just as long.
        private static readonly Form ShortPower = new Form("AD AF 01 C9 10 F0 0B A9 y2 85 02 C2 20 A9 y0 y1 80 07 64 02 C2 20 A9 x0 x1");
        private static readonly Form LongPower = new Form("AD AF 01 C9 10 F0 07 F4 y0 y1 A9 y2 80 05 F4 x0 x1 A9 x2 85 02 C2 20 68 EA");
        private static readonly Form Count = new Form("29 mask 85 00 AD AF 01 C9 10 D0 08 A5 00 C9 x B0 08 80 09 A5 00 C9 y 90 03");
        private static readonly Form FirstUse = new Form("29 mask D0 06");

        // The original program counts in the lowest 3 bits.
        private const int ShortMask = 0x07, LongMask = 0x7F;

        private readonly long[] _power = new long[2];
        private readonly int[] _uses = new int[2];

        /// <summary>The highest limit which the scouters can have.</summary>
        public static long MostPower => GameOption.BigPower.IsOn ? BattlePowerOptions.Largest : MostInProgram;

        private static int PowerAt => GameLayout.Get("Items.ScouterPower");
        private static int CountAt => GameLayout.Get("Items.ScouterUses");
        private static int FirstUseAt => GameLayout.Get("Items.ScouterFirstUse");

        /// <returns>Null when the program is not the one of the original game there.</returns>
        public static Scouter Read()
        {
            return RomDocument.Current.IsOpen ? Read(new RomWorkspace()) : null;
        }

        private static Scouter Read(RomWorkspace work)
        {
            Dictionary<string, int> Find(Form form, int address) => form.Read(work.Data.Skip(work.Header + address).Take(form.Length).ToArray());
            var power = Find(ShortPower, PowerAt) ?? Find(LongPower, PowerAt);
            var count = Find(Count, CountAt);
            if (power == null || count == null || Find(FirstUse, FirstUseAt) == null) return null;
            int Number(string name) => power[name + 0] | power[name + 1] << 8 | (power.TryGetValue(name + 2, out int high) ? high << 16 : 0);
            var result = new Scouter();
            result._power[0] = Number("x");
            result._power[1] = Number("y");
            if (GameOption.ScouterPower.FindBlock(work.Data, work.Header) >= 0)
            {
                var data = GameOption.ScouterPower.ReadData(work);
                for (int i = 0; i < 2; i++) result._power[i] = HexConvert.ReadNumber(data.Skip(1 + i * 4).Take(4).ToArray(), Endian.Little);
            }
            result._uses[0] = count["x"];
            result._uses[1] = count["y"];
            return result;
        }

        public long PowerOf(int item) => _power[item - ItemA];
        public void SetPower(int item, long power) => _power[item - ItemA] = power;

        // The first use counts too, so the number in the program is one higher.
        public int BattlesOf(int item) => _uses[item - ItemA] - 1;
        public void SetBattles(int item, int battles) => _uses[item - ItemA] = battles + 1;

        /// <exception cref="InvalidOperationException">There is no space for the routine, or the program was changed there.</exception>
        public void Write(IChangeSource source) => PlacePlan.Run(() =>
        {
            var work = new RomWorkspace();
            Write(work, GameOption.BigPower.IsOn);
            work.Commit(source);
        });

        /// <summary>Call this when the highest battle power changes: enemies with 4 bytes need the routine, and without them the limits have to fit into 3 bytes.</summary>
        public static void Update(RomWorkspace work, bool hasFourBytes)
        {
            // Without it, the scouter is not the one of the original game. The battle power can be changed anyway.
            Read(work)?.Write(work, hasFourBytes);
        }

        private void Write(RomWorkspace work, bool hasFourBytes)
        {
            var power = new Dictionary<string, int>();
            var limits = _power.Select(p => hasFourBytes ? p : Math.Min(p, MostInProgram)).ToArray();
            for (int i = 0; i < 2; i++)
            {
                int limit = (int)Math.Min(limits[i], MostInProgram);
                // The display shows the limit minus 1 when it explodes, and only subtracts from the lowest 2 bytes. Those cannot be 0.
                for (int part = 0, value = (limit & 0xFFFF) == 0 && limit > 0 ? limit - 1 : limit; part < 3; part++) power["xy"[i] + part.ToString()] = value >> part * 8 & 0xFF;
            }
            int mask = _uses.Max() > ShortMask ? LongMask : ShortMask;
            work.Write(PowerAt, (power["x2"] == 0 ? ShortPower : LongPower).Create(power));
            work.Write(CountAt, Count.Create(new Dictionary<string, int> { { "mask", mask }, { "x", _uses[0] }, { "y", _uses[1] } }));
            work.Write(FirstUseAt, FirstUse.Create(new Dictionary<string, int> { { "mask", mask } }));

            byte[] data = null;
            if (hasFourBytes || limits.Max() > MostDigits)
            {
                data = HexConvert.FromHexString(GameOption.ScouterPower.Default);
                data[0] = (byte)(hasFourBytes ? 1 : 0);
                for (int i = 0; i < 2; i++) HexConvert.WriteNumber(limits[i], 4, Endian.Little).CopyTo(data, 1 + i * 4);
            }
            GameOption.ScouterPower.Write(work, data);
        }
    }
}
