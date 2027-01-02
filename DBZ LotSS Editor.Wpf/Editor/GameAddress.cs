using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>Addresses of the console for the open ROM, and back.</summary>
    internal static class GameAddress
    {
        /// <summary>From the information in the ROM. A patch can have damaged it, and then it is the one of the game, from GameLayout.json.</summary>
        public static BankLayout Find(byte[] data)
        {
            return SnesCartridge.FindLayout(data, data.Length % 0x400) ?? Default;
        }

        /// <summary>What the ROM should have.</summary>
        public static BankLayout Default => new BankLayout
        {
            Size = GameLayout.Get("Banks.Size"), Window = GameLayout.Get("Banks.Window"), First = GameLayout.Get("Banks.First"), Mask = GameLayout.Get("Banks.Mask"), Limit = GameLayout.Get("Banks.Limit")
        };

        public static BankLayout Layout => RomDocument.Current.Layout;

        /// <summary>A place in the ROM without the header of the file. 0 when the address is not in the ROM.</summary>
        public static int ToOffset(int address) => Layout.FromAddress(address);

        /// <summary>The address with its bank.</summary>
        /// <param name="offset">Without the header of the file.</param>
        public static int FromOffset(int offset) => Layout.ToAddress(offset);
    }
}
