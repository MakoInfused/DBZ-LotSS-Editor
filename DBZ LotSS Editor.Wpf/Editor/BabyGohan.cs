using System;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// The colors of Gohan when he attacks with his head ("Leave my dad ALONE!"). The program takes another palette for battler 09 in animation 5C and in pose 1E: the one which SS Gohan has too.
    /// It only has two bytes of the address at 05:C0A6, and the bank is the one of his battle palette. So a palette in that bank only needs other numbers there, and every other one a small routine. See Documents/battler-forms.md.
    /// </summary>
    internal static class BabyGohan
    {
        public const int Battler = 0x09;

        /// <summary>The palette in the original game.</summary>
        public const int Usual = 0x0F4E4E;

        // LDY #address, STY 00
        private const int Program = 0x02C0A6;

        private static GameOption Routine => GameOption.BabyGohanPalette;

        private static int BankOfBattlePalette(byte[] data, int header) => data[header + GameLayout.Get("Battlers.Palette") + Battler * 4 + 2];

        /// <returns>Where the palette is, as the game finds it.</returns>
        public static int Read() => Read(RomDocument.Current.Data, RomDocument.Current.HeaderSize);

        private static int Read(byte[] data, int header)
        {
            int block = Routine.FindBlock(data, header), at = header + (block < 0 ? Program + 1 : block);
            return GameAddress.ToOffset(data[at] | data[at + 1] << 8 | (block < 0 ? BankOfBattlePalette(data, header) : data[at + 2]) << 16);
        }

        /// <exception cref="InvalidOperationException">There is no space for the routine, or the program was changed there.</exception>
        public static void Write(IChangeSource source, int address) => PlacePlan.Run(() =>
        {
            var work = new RomWorkspace();
            Write(work, address);
            work.Commit(source);
        });

        private static void Write(RomWorkspace work, int address)
        {
            var bytes = HexConvert.WriteNumber(GameAddress.FromOffset(address), 3, Endian.Little).ToArray();
            bool fits = GameAddress.ToOffset(BankOfBattlePalette(work.Data, work.Header) << 16 | 0x8000) == (address & ~0x7FFF);
            if (fits) Routine.Write(work, null);
            if (Routine.FindBlock(work.Data, work.Header) < 0)
            {
                int at = work.Header + Program;
                if (work.Data[at] != 0xA0 || work.Data[at + 3] != 0x84 || work.Data[at + 4] != 0x00)
                    throw new InvalidOperationException("The program is not the one of the original game there, probably because of a patch (at 0x02C0A6). So this cannot be changed.");
                // The routine can only be added to the original program.
                work.Write(Program + 1, fits ? bytes.Take(2).ToArray() : HexConvert.WriteNumber(GameAddress.FromOffset(Usual), 3, Endian.Little).Take(2).ToArray());
            }
            if (!fits) Routine.Write(work, bytes);
        }

        /// <summary>He gets the palette of the original game again when the one he uses is removed from the list.</summary>
        public static void Forget(RomWorkspace work, int address)
        {
            if (Read(work.Data, work.Header) == address) Write(work, Usual);
        }
    }
}
