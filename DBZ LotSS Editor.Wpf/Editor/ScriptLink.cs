using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor
{
    /// <summary>Shows the script a pointer leads to.</summary>
    internal static class ScriptLink
    {
        /// <param name="skip">Bytes to skip at the start of the script.</param>
        public static void Connect(HexNumberBox pointer, HexTextBox script, int bank, int skip)
        {
            pointer.FieldChanged += (s, e) =>
            {
                int address = HexConvert.SnesToPc(bank << 16 | (int)pointer.Value);
                // Pointers to RAM do not lead to a script. An address outside of the ROM disables the box.
                script.Offset = pointer.IsAvailable && address != 0 ? address + skip : -0x1000000;
                FieldHost.Load(script, script.Field);
            };
        }
    }
}
