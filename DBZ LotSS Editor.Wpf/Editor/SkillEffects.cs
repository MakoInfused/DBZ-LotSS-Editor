using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>A number in the program which belongs to the effect of a skill.</summary>
    internal sealed class SkillEffectValue
    {
        public string Name { get; set; }
        public string Description { get; set; }
        public string Address { get; set; }
        public int Length { get; set; } = 1;

        /// <summary>How much of the stored number is one for the user.</summary>
        public double Unit { get; set; } = 1;
        public int Maximum { get; set; } = 0xFF;

        /// <summary>The number is an entry of this list.</summary>
        public string ItemSource { get; set; }

        /// <summary>Starts a new row. Values of the same row stay next to each other.</summary>
        public bool NewRow { get; set; }

        /// <summary>The value of the original program, which has no number for it.</summary>
        public int Original { get; set; }
    }

    /// <summary>Another version of a part of the program, which reads its numbers from places that can be changed. It is as long as the original one.</summary>
    internal sealed class SkillEffectPatch
    {
        public string Address { get; set; }
        public string Original { get; set; }
        public string Changed { get; set; }
    }

    /// <summary>What a skill does besides damage. The game has this in its program and not in the script, which only shows it. The places are in DataEditor_Skills.json.</summary>
    internal sealed class SkillEffect
    {
        public string Skill { get; set; }
        public string Name { get; set; }

        /// <summary>The skill is made for this effect, so it cannot be turned off.</summary>
        public bool IsFixed { get; set; }

        /// <summary>Another skill has the same effect, so it is not in the list for other skills.</summary>
        public bool IsCopy { get; set; }

        /// <summary>The skill does its damage as well. With the other effects, the game does none.</summary>
        public bool KeepsDamage { get; set; }
        public string Hint { get; set; }
        public SkillEffectPatch Patch { get; set; }
        public List<SkillEffectValue> Values { get; set; } = new List<SkillEffectValue>();

        private static byte[] Bytes(string hex) => Enumerable.Range(0, hex.Length / 2).Select(i => Convert.ToByte(hex.Substring(i * 2, 2), 16)).ToArray();
        private static int At(string address) => RomDocument.Current.HeaderSize + HexConvert.ToInt(address);

        private bool Matches(string hex, bool withoutValues)
        {
            var rom = RomDocument.Current;
            var bytes = Bytes(hex);
            int start = At(Patch.Address);
            if (!rom.CanRead(start, bytes.Length)) return false;
            var values = withoutValues ? new HashSet<int>(Values.SelectMany(v => Enumerable.Range(At(v.Address), v.Length))) : new HashSet<int>();
            return !Enumerable.Range(0, bytes.Length).Any(i => rom.Data[start + i] != bytes[i] && !values.Contains(start + i));
        }

        /// <summary>False when another patch has changed the program there.</summary>
        public bool IsAvailable => RomDocument.Current.IsOpen && (Patch == null ? Values.All(v => RomDocument.Current.CanRead(At(v.Address), v.Length)) : Matches(Patch.Original, false) || Matches(Patch.Changed, true));

        public long Read(SkillEffectValue value)
        {
            if (Patch != null && !Matches(Patch.Changed, true)) return value.Original;
            return (long)Math.Round(HexConvert.ReadNumber(RomDocument.Current.Read(At(value.Address), value.Length), Endian.Little) / value.Unit);
        }

        public void Write(IChangeSource source, SkillEffectValue value, long number)
        {
            if (!IsAvailable || Read(value) == number) return;
            var bytes = HexConvert.WriteNumber((long)Math.Round(number * value.Unit), value.Length, Endian.Little);
            RomDocument.Current.Group(source, rom =>
            {
                if (Patch != null && !Matches(Patch.Changed, true)) rom.Write(source, At(Patch.Address), Bytes(Patch.Changed));
                rom.Write(source, At(value.Address), bytes);
            });
        }
    }
}
