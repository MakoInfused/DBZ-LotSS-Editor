using System;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// Battlers of the party with a will of their own: who refuses to fight, who attacks before everybody else, and who stops an enemy who runs away.
    /// In the original game, only Vegeta does this, and his numbers are fixed in the program. The routine has the chances of every battler.
    /// See <see cref="GameOption.Refusals"/> and Documents/game-options.md.
    /// </summary>
    internal static class Refusals
    {
        /// <summary>The value is where the list with the chances is in the settings.</summary>
        public enum Trait { Refuses = 0, AttacksFirst = Battlers, StopsFleeing = Battlers * 2 }

        private const int Battlers = 128;

        // The chance is stored in steps of 1/256. The highest number stands for always.
        private const int Always = 0xFF, Half = 0x80;
        private const double Unit = 2.56;

        private static int ToPercent(byte chance) => chance == Always ? 100 : (int)Math.Round(chance / Unit, MidpointRounding.AwayFromZero);

        /// <summary>The chances of the original game. There, every form of Vegeta stops fleeing enemies, also battlers which were added.</summary>
        private static byte[] Original
        {
            get
            {
                var data = HexConvert.FromHexString(GameOption.Refusals.Default);
                var rom = RomDocument.Current;
                if (rom.IsOpen)
                    for (int i = 0; i < Battlers; i++) data[(int)Trait.StopsFleeing + i] = (byte)(BattlerForms.IsVegeta(rom, i) ? Half : 0);
                return data;
            }
        }

        private static byte[] Current => GameOption.Refusals.IsOn ? GameOption.Refusals.Data : Original;

        /// <summary>How often the battler does it, in percent.</summary>
        public static int Read(Trait trait, int battler) => battler < 0 || battler >= Battlers ? 0 : ToPercent(Current[(int)trait + battler]);

        /// <summary>The chance in the original game.</summary>
        public static int ReadOriginal(Trait trait, int battler) => battler < 0 || battler >= Battlers ? 0 : ToPercent(Original[(int)trait + battler]);

        /// <exception cref="InvalidOperationException">There is no space for the routine, or the program was changed there.</exception>
        public static void Write(IChangeSource source, Trait trait, int battler, int percent)
        {
            if (battler < 0 || battler >= Battlers || Read(trait, battler) == percent) return;
            byte[] data = Current, original = Original;
            int at = (int)trait + battler;
            // The original chance is not a whole number.
            data[at] = percent == ToPercent(original[at]) ? original[at] : percent >= 100 ? (byte)Always : (byte)Math.Min(Always - 1, Math.Round(percent * Unit));
            // The routine is only there while something is different.
            GameOption.Refusals.Write(source, data.SequenceEqual(original) ? null : data);
        }

        /// <summary>A battler which was added does the same as the one he is a copy of. Without the routine, the game decides by his kind.</summary>
        public static void CopyBattler(RomWorkspace work, int battler, int like)
        {
            if (!GameOption.Refusals.IsOn || battler >= Battlers) return;
            var data = GameOption.Refusals.ReadData(work);
            foreach (Trait trait in Enum.GetValues(typeof(Trait))) data[(int)trait + battler] = data[(int)trait + like];
            GameOption.Refusals.Write(work, data);
        }
    }
}
