using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;
using Newtonsoft.Json.Linq;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// Skills which the original game does not have. It compares the numbers of skills and of their scripts in many places, so a new one works like one of the game:
    /// a routine gives the battle the number of that one. The name, the KI, the quote, the power for each battler and the added effects belong to the new skill.
    /// </summary>
    internal static class NewSkill
    {
        public const string List = "Skills", Names = "TextEditor.Skills";

        /// <summary>Skills of the original game.</summary>
        public static int First => GameTables.Find(List).Rows;

        /// <summary>The skill of the game which this one works like. That is itself for the ones of the game.</summary>
        public static int BaseOf(int skill)
        {
            var rom = RomDocument.Current;
            if (skill < First || !rom.IsOpen) return skill;
            var data = GameOption.NewSkills.Data;
            return skill < data.Length && data[skill] < First ? data[skill] : 0;
        }

        /// <summary>The skills which a new one can work like. Some skills of the game turn into others, depending on the card.</summary>
        public static IEnumerable<SourceItem> Bases => DefinitionCatalog.Find(List).Items.Where(s => s.Index > 0 && s.Index < First && CanBeBase(s.Index));
        private static bool CanBeBase(int skill) => SkillSlots.FindCases(skill) == null;

        public static void SetBase(IChangeSource source, int skill, int like)
        {
            var data = GameOption.NewSkills.Data;
            data[skill] = (byte)like;
            GameOption.NewSkills.Write(source, data);
        }

        public static void Create(RomWorkspace work, int skill, int like)
        {
            string name = ((GameList)DefinitionCatalog.Find(List)).NameNew(skill);
            int text = TextStorage.AddRow(work, List, skill, name);
            GameTables.WriteRow(work, List, skill, like);
            int from = BaseOf(like);
            var data = GameOption.NewSkills.ReadData(work);
            data[skill] = (byte)(from > 0 && CanBeBase(from) ? from : SkillSlots.FindCases(from)?.Select(c => c.Number).FirstOrDefault(CanBeBase) ?? Bases.First().Index);
            GameOption.NewSkills.Write(work, data);
            SkillQuotes.Write(work, skill, SkillQuotes.Read(like));
            SkillBoost.Copy(work, like, skill);

            var notes = RomNotes.Read(work.Data, work.Header);
            if (!notes.Items.TryGetValue(Names, out var items)) notes.Items[Names] = items = new JArray();
            items.Add(JObject.FromObject(new DefinitionItem { Name = name, Offset = HexConvert.ToAddress(text - DefinitionCatalog.Get(Names).TableOffset) }));
            notes.Write(work);
        }
    }
}
