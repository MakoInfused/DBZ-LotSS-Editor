using System;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>Colors for the flyers of single battlers. In the original game, the number of a flyer decides its graphics and its colors. See <see cref="GameOption.FlyerPalettes"/>.</summary>
    internal static class FlyerPalettes
    {
        /// <summary>The colors which belong to the flyer.</summary>
        public const int Usual = 0xFF;

        public static int Read(int battler)
        {
            var data = GameOption.FlyerPalettes.Data;
            return battler < 0 || battler >= data.Length ? Usual : data[battler];
        }

        /// <exception cref="InvalidOperationException">There is no space for the routine, or the program was changed there.</exception>
        public static void Write(IChangeSource source, int battler, int palette)
        {
            var data = GameOption.FlyerPalettes.Data;
            if (battler < 0 || battler >= data.Length || data[battler] == palette) return;
            data[battler] = (byte)palette;
            // The routine is only there while a battler needs it.
            GameOption.FlyerPalettes.Write(source, data.All(b => b == Usual) ? null : data);
        }
    }
}
