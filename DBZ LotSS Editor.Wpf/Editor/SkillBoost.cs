using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>What the user of a skill becomes.</summary>
    internal sealed class BattlerChange
    {
        /// <summary>Stands for every battler.</summary>
        public const int Any = 0xFF;
        public int From = Any, To, Percent;
    }

    /// <summary>
    /// What a skill does besides its damage. In the original game, every effect is tied to the number of a skill. This adds the common ones to any skill,
    /// and turns off the one of the game. The routine for it has a row for each skill, see <see cref="CommandRoutine.Boosts"/>. It is in the ROM as long as a skill needs it.
    /// </summary>
    internal sealed class SkillBoost
    {
        public const int MostPercent = 999, MostPoints = 9999999, MostRounds = 9, MostDrained = 90, MostChanges = 60, MostChangePercent = 900;

        // The rows of all skills, and behind them the list of the changed battlers: skill, battler, new battler and percent.
        private const int Length = 16, ChangeLength = 5, None = 0xFF;

        /// <summary>The effect which the game has for this skill is turned off.</summary>
        public bool IsWithoutOriginal;

        /// <summary>A skill whose effect the game uses for this one instead, or null.</summary>
        public int? OriginalOf;

        /// <summary>More battle power for the one who uses the skill.</summary>
        public int Percent, Points;
        public bool IsOnce = true;

        /// <summary>More defense for him, or for anybody on his side.</summary>
        public int MoreDefense;
        public bool IsForAnybody;

        /// <summary>In percent of the defense of the target.</summary>
        public int LessDefense;

        /// <summary>The chance in percent, and for how many turns the target cannot act.</summary>
        public int StunChance, StunRounds = 1;

        /// <summary>In percent of what the target has, and of its highest KI.</summary>
        public int DrainedHealth, DrainedKi;

        /// <summary>The user has no KI left afterwards.</summary>
        public bool UsesAllKi;

        /// <summary>The user becomes another battler until the battle is over. The first entry which fits him counts.</summary>
        public List<BattlerChange> Changes = new List<BattlerChange>();

        private static int Count => (CommandRoutine.Boosts.Routine.DataLength - MostChanges * ChangeLength) / Length;
        private static int ListAt => Count * Length;

        // The game compares the numbers of the scripts.
        private static int FirstScript => GameLayout.Get("Skills.FirstScript");

        /// <summary>Gives a new skill the added effects of another one.</summary>
        public static void Copy(RomWorkspace work, int from, int to)
        {
            // An older version of the routine does not know new skills.
            if (FindRoutine(work) < 0) return;
            int block = FindRoutine(work);
            work.Write(block + to * Length, from < Count ? work.Data.Skip(work.Header + block + from * Length).Take(Length).ToArray() : new byte[Length]);
            var changes = ReadChanges(work, block).Where(c => c.Key != to).ToList();
            changes.AddRange(changes.Where(c => c.Key == from).Select(c => new KeyValuePair<int, BattlerChange>(to, c.Value)).ToList());
            WriteChanges(work, block, changes);
        }

        /// <summary>The routine in its current version, or -1 when it is not in the ROM.</summary>
        private static int FindRoutine(RomWorkspace work)
        {
            int block = CommandRoutine.Boosts.Find(work);
            if (block < 0) return -1;
            if (FindVersion(work, block) != LastVersion) return Convert(work, block);
            CommandRoutine.Boosts.Update(work);
            return CommandRoutine.Boosts.Find(work);
        }

        public static SkillBoost Read(int skill)
        {
            if (!RomDocument.Current.IsOpen || skill < 0 || skill >= Count) return new SkillBoost();
            var work = new RomWorkspace();
            int block = CommandRoutine.Boosts.Find(work);
            if (block < 0) return new SkillBoost();
            return Read(work, block, skill);
        }

        private static SkillBoost Read(RomWorkspace work, int block, int skill)
        {
            int version = FindVersion(work, block);
            if (version < LastVersion) return ReadOldVersion(work, block, skill, version == 1 ? FirstLength : SecondLength);
            var boost = FromBytes(work.Data.Skip(work.Header + block + skill * Length).Take(Length).ToArray());
            boost.Changes = ReadChanges(work, block).Where(c => c.Key == skill).Select(c => c.Value).ToList();
            return boost;
        }

        private static List<KeyValuePair<int, BattlerChange>> ReadChanges(RomWorkspace work, int block) =>
            Enumerable.Range(0, MostChanges).Select(i => work.Header + block + ListAt + i * ChangeLength).Where(at => work.Data[at] != None)
                .Select(at => new KeyValuePair<int, BattlerChange>(work.Data[at], new BattlerChange { From = work.Data[at + 1], To = work.Data[at + 2], Percent = work.Data[at + 3] | work.Data[at + 4] << 8 })).ToList();

        private static void WriteChanges(RomWorkspace work, int block, IReadOnlyList<KeyValuePair<int, BattlerChange>> changes)
        {
            if (changes.Count > MostChanges) throw new InvalidOperationException($"All skills together can only change {MostChanges} battlers.");
            var bytes = Enumerable.Repeat((byte)None, MostChanges * ChangeLength).ToArray();
            for (int i = 0; i < changes.Count; i++)
                new[] { (byte)changes[i].Key, (byte)changes[i].Value.From, (byte)changes[i].Value.To, (byte)changes[i].Value.Percent, (byte)(changes[i].Value.Percent >> 8) }.CopyTo(bytes, i * ChangeLength);
            work.Write(block + ListAt, bytes);
        }

        private static SkillBoost FromBytes(byte[] b) => new SkillBoost
        {
            IsWithoutOriginal = (b[0] & 0x01) != 0,
            Percent = b[1] | b[2] << 8,
            Points = b[3] | b[4] << 8 | b[5] << 16,
            IsOnce = (b[0] & 0x02) != 0 || b.Skip(1).Take(5).All(v => v == 0),
            MoreDefense = b[6],
            IsForAnybody = (b[0] & 0x04) != 0,
            LessDefense = b[7],
            StunChance = b[8],
            StunRounds = Math.Max(1, (int)b[9]),
            UsesAllKi = (b[0] & 0x08) != 0,
            DrainedHealth = b[10],
            DrainedKi = b[11],
            OriginalOf = b[12] == 0 ? (int?)null : b[12] - FirstScript
        };

        private byte[] ToBytes(int skill)
        {
            bool boosts = Percent > 0 || Points > 0;
            var bytes = new[]
            {
                (byte)0, (byte)Percent, (byte)(Percent >> 8), (byte)Points, (byte)(Points >> 8), (byte)(Points >> 16), (byte)MoreDefense,
                (byte)LessDefense, (byte)StunChance, (byte)(StunChance > 0 ? StunRounds : 0), (byte)DrainedHealth, (byte)DrainedKi,
                (byte)(IsWithoutOriginal && OriginalOf.HasValue ? OriginalOf.Value + FirstScript : 0), (byte)0, (byte)0, (byte)0
            };
            if (IsWithoutOriginal || UsesAllKi || Changes.Count > 0 || bytes.Any(b => b != 0))
                bytes[0] = (byte)((IsWithoutOriginal ? 0x01 : 0) | (UsesAllKi ? 0x08 : 0) | (Changes.Count > 0 ? 0x20 : 0) | (boosts && IsOnce ? 0x02 : 0) | (MoreDefense > 0 && IsForAnybody ? 0x04 : 0) | (SkillSlots.HasStrength(skill) ? 0 : 0x10));
            return bytes;
        }

        /// <exception cref="InvalidOperationException">There is no space for the routine, or the program was changed there.</exception>
        public void Write(IChangeSource source, int skill) => PlacePlan.Run(() =>
        {
            if (skill < 0 || skill >= Count) return;
            var work = new RomWorkspace();
            var bytes = ToBytes(skill);
            int block = FindRoutine(work);
            if (block < 0)
            {
                if (bytes.All(b => b == 0)) return;
                block = CommandRoutine.Boosts.Install(work);
                WriteChanges(work, block, new KeyValuePair<int, BattlerChange>[0]);
            }
            work.Write(block + skill * Length, bytes);
            WriteChanges(work, block, ReadChanges(work, block).Where(c => c.Key != skill).Concat(Changes.Select(c => new KeyValuePair<int, BattlerChange>(skill, c))).ToList());
            if (work.Data.Skip(work.Header + block).Take(Count * Length).All(b => b == 0)) CommandRoutine.Boosts.Uninstall(work);
            work.Commit(source);
        });

        #region Older versions

        // The first one could only raise the battle power, with 6 bytes for each skill. The second one had 12 bytes, and no list behind the rows.
        // The place which calls the routine tells them apart, because the code is behind the data.
        private const int FirstLength = 6, SecondLength = 12, LastVersion = 3;

        private static int FindVersion(RomWorkspace work, int block)
        {
            int call = work.Header + HexConvert.ToInt(CommandRoutine.Boosts.Routine.Patches[0].Address) + 1;
            int code = GameAddress.ToOffset(work.Data[call] | work.Data[call + 1] << 8 | work.Data[call + 2] << 16) - block;
            return code < Count * SecondLength ? 1 : code < CommandRoutine.Boosts.Routine.DataLength ? 2 : LastVersion;
        }

        private static SkillBoost ReadOldVersion(RomWorkspace work, int block, int skill, int length)
        {
            var bytes = new byte[Length];
            Array.Copy(work.Data, work.Header + block + skill * length, bytes, 0, length);
            if (length == FirstLength) bytes[0] = (byte)(bytes[0] != 0 ? 0x02 : 0);
            return FromBytes(bytes);
        }

        private static int Convert(RomWorkspace work, int block)
        {
            var rows = Enumerable.Range(0, Count).Select(i => Read(work, block, i).ToBytes(i)).ToList();
            CommandRoutine.Boosts.Uninstall(work);
            int target = CommandRoutine.Boosts.Install(work);
            for (int i = 0; i < rows.Count; i++) work.Write(target + i * Length, rows[i]);
            WriteChanges(work, target, new KeyValuePair<int, BattlerChange>[0]);
            return target;
        }

        #endregion
    }
}
