using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>Somebody who can use the Kaioken, and the battler he is meanwhile. Both are the same for somebody who keeps his own look.</summary>
    internal sealed class KaiokenUser
    {
        public int Battler { get; set; }
        public int Form { get; set; }
    }

    /// <summary>
    /// Who can use the Kaioken. In the original game it is made for Goku: he always becomes battler 3A, and the game keeps only one battle power from before. The routine keeps everything for each
    /// character by himself, and its settings have a byte for every battler: the one he becomes, or FF when he cannot use it. See <see cref="GameOption.Kaioken"/> and Documents/battle-data.md.
    /// </summary>
    internal static class KaiokenUsers
    {
        private const byte Nobody = 0xFF;

        public const int Skill = 0x33;

        /// <summary>The battlers in the order of their numbers. While the option is off, this is Goku.</summary>
        public static List<KaiokenUser> Read() => GameOption.Kaioken.Data.Select((form, battler) => new KaiokenUser { Battler = battler, Form = form }).Where(u => u.Form < Nobody).ToList();

        /// <summary>Changes the list, and turns the option on for that when it is off.</summary>
        /// <exception cref="InvalidOperationException">There is no space for the routine, or the program was changed there.</exception>
        public static void Write(IChangeSource source, IReadOnlyCollection<KaiokenUser> users)
        {
            if (users.GroupBy(u => u.Battler).Any(g => g.Count() > 1)) throw new InvalidOperationException("This battler is in the list already.");
            var data = Enumerable.Repeat(Nobody, GameOption.Kaioken.Data.Length).ToArray();
            if (users.Any(u => u.Battler >= data.Length || u.Form >= data.Length)) throw new InvalidOperationException($"Only the first {data.Length} battlers can be here.");
            foreach (var user in users) data[user.Battler] = (byte)user.Form;
            GameOption.Kaioken.Write(source, data);
        }

        /// <summary>A battler which was added can use it when the one he is a copy of can.</summary>
        public static void CopyBattler(RomWorkspace work, int battler, int like)
        {
            if (!GameOption.Kaioken.IsOn) return;
            var data = GameOption.Kaioken.ReadData(work);
            if (battler >= data.Length || like >= data.Length) return;
            data[battler] = data[like] == like ? (byte)battler : data[like];
            GameOption.Kaioken.Write(work, data);
        }

        /// <summary>False when the battler does not have the skill, so the list alone does not help him.</summary>
        public static bool HasSkill(int battler) => SkillSlots.Read(RomDocument.Current, battler).Any(s => s.Skill == Skill);
    }
}
