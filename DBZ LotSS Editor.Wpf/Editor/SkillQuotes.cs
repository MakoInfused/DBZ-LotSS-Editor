using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// What somebody says who uses a skill: the number of a message for each skill. The game has one byte for it, so a small routine takes its place
    /// as soon as a new skill or a new message needs more.
    /// </summary>
    internal static class SkillQuotes
    {
        public const int None = 0xFF;
        private const int LargestByte = 0xFE, EntrySize = 2;
        private static int Count => GameTables.Find(NewSkill.List).Rows;

        private static int FindRoutine(RomDocument rom) => rom.IsOpen ? RoutineBlock.Find(rom.Data, rom.HeaderSize, GameOption.SkillQuotes.Name) : -1;

        public static int Read(int skill)
        {
            var rom = RomDocument.Current;
            int routine = FindRoutine(rom), at = rom.HeaderSize + (routine >= 0 ? routine + skill * EntrySize : GameLayout.Get("Skills.Quote") + skill);
            if (skill < 0 || routine < 0 && skill >= Count || !rom.IsOpen || !rom.CanRead(at, EntrySize)) return None;
            return routine >= 0 ? rom.Data[at] | rom.Data[at + 1] << 8 : rom.Data[at];
        }

        /// <summary>The messages which are the quote of any skill.</summary>
        public static IEnumerable<int> ReadAll() => !RomDocument.Current.IsOpen ? new int[0]
            // The first skill is the normal attack, which has other messages.
            : DefinitionCatalog.Find(NewSkill.List).Items.Where(s => s.Index > 0 && s.Enabled).Select(s => Read(s.Index)).Where(q => q != None).Distinct();

        /// <exception cref="InvalidOperationException">There is no space for the routine.</exception>
        public static void Write(IChangeSource source, int skill, int message) => PlacePlan.Run(() =>
        {
            var work = new RomWorkspace();
            Write(work, skill, message);
            work.Commit(source);
        });

        public static void Write(RomWorkspace work, int skill, int message)
        {
            int routine = RoutineBlock.Find(work.Data, work.Header, GameOption.SkillQuotes.Name), table = GameLayout.Get("Skills.Quote");
            if (routine < 0 && message <= None && skill < Count)
            {
                work.Write(table + skill, new[] { (byte)message });
                return;
            }
            if (routine < 0)
            {
                var data = GameOption.SkillQuotes.ReadData(work);
                for (int i = 0; i < data.Length / EntrySize; i++) data[i * EntrySize] = i < Count ? work.Data[work.Header + table + i] : (byte)None;
                GameOption.SkillQuotes.Write(work, data);
                routine = RoutineBlock.Find(work.Data, work.Header, GameOption.SkillQuotes.Name);
            }
            work.Write(routine + skill * EntrySize, HexConvert.WriteNumber(message, EntrySize, Endian.Little));
        }

        /// <summary>Gives a skill a text of its own, which starts as a copy of the one from before. The codes at the end of a quote decide how long it is shown.</summary>
        /// <returns>The number of the message.</returns>
        public static int Create(IChangeSource source, int skill)
        {
            int message = 0;
            RomDocument.Current.Group(source, rom =>
            {
                int like = Read(skill);
                message = MessageTexts.Numbers.Add(like == None ? DefinitionCatalog.Find(MessageTexts.QuoteList).Items.First(q => q.Enabled && q.Index > 0).Index : like);
                Write(source, skill, message);
            });
            return message;
        }
    }
}
