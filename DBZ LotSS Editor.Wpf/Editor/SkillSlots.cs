using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using HexTools.Core;
using Newtonsoft.Json;

namespace DBZ_LotSS_Editor
{
    /// <summary>A slot in the skill list of a battler, with the addresses of its values in the file.</summary>
    internal sealed class SkillSlot
    {
        public const byte None = 0xFF;
        public int Battler, Number;
        public byte Skill, Accuracy, Strength;
        public int AccuracyOffset, StrengthOffset;
    }

    /// <summary>A version of a skill: when it is used, what the game runs then, and which slot has its values.</summary>
    internal sealed class SkillCase
    {
        public string When { get; set; }
        public string Skill { get; set; }

        /// <summary>For the middle of a sentence.</summary>
        [JsonIgnore] public string WhenInText => string.IsNullOrEmpty(When) ? "" : char.ToLower(When[0]) + When.Substring(1);
        [JsonIgnore] public int Number => HexConvert.ToInt(Skill);
    }

    /// <summary>
    /// The skill lists of the battlers. Every slot has a skill, an accuracy and a power. Some skills have several versions,
    /// for example for strong cards. These use the values of the slots behind them, which are empty in most lists for that reason.
    /// The versions are in DataEditor_Skills.json.
    /// </summary>
    internal static class SkillSlots
    {
        public const string FileName = "DataEditor_Skills.json";

        private sealed class Versions
        {
            public string Skill { get; set; }

            /// <summary>Tells the user how the versions work.</summary>
            public string Hint { get; set; }
            public List<SkillCase> Cases { get; set; }
        }

        private sealed class Settings
        {
            public List<string> WithoutStrength { get; set; }
            public List<Versions> Versions { get; set; }
            public List<SkillEffect> Effects { get; set; }
        }

        private static Dictionary<int, List<SkillCase>> _versions = new Dictionary<int, List<SkillCase>>();
        private static HashSet<int> _withoutStrength = new HashSet<int>();
        private static Dictionary<int, string> _hints = new Dictionary<int, string>();
        private static Dictionary<int, SkillEffect> _effects = new Dictionary<int, SkillEffect>();

        /// <returns>What is wrong with the file, or null.</returns>
        public static string Load(string path, byte[] builtIn)
        {
            string problem = null;
            try
            {
                if (File.Exists(path))
                {
                    Read(File.ReadAllBytes(path));
                    return null;
                }
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException || ex is FormatException || ex is ArgumentException)
            {
                problem = $"{FileName}: {ex.Message}";
            }
            Read(builtIn);
            return problem;
        }

        private static void Read(byte[] content)
        {
            var settings = JsonConvert.DeserializeObject<Settings>(Encoding.UTF8.GetString(content).TrimStart('\uFEFF'));
            if (settings?.Versions == null || settings.Versions.Any(v => v.Cases == null || v.Cases.Count == 0)) throw new FormatException("The versions are missing.");
            var effects = settings.Effects ?? new List<SkillEffect>();
            if (effects.Any(e => e.Values == null || e.Patch != null && (e.Patch.Original == null || e.Patch.Original.Length != e.Patch.Changed?.Length))) throw new FormatException("The effects are damaged.");
            _effects = effects.ToDictionary(e => HexConvert.ToInt(e.Skill));
            _versions = settings.Versions.ToDictionary(v => HexConvert.ToInt(v.Skill), v => v.Cases);
            _withoutStrength = new HashSet<int>((settings.WithoutStrength ?? new List<string>()).Select(HexConvert.ToInt));
            _hints = settings.Versions.ToDictionary(v => HexConvert.ToInt(v.Skill), v => v.Hint);
        }

        /// <summary>False for skills which do no damage of their own, so the game never looks at their power.</summary>
        public static bool HasStrength(int skill) => !_withoutStrength.Contains(NewSkill.BaseOf(skill));

        /// <summary>
        /// The original game has the values of two skills of some battlers the wrong way round: the one with damage has 255, and the one without has the values of the other.
        /// Returns the other slot, or null.
        /// </summary>
        public static SkillSlot FindSwapped(IReadOnlyList<SkillSlot> slots, SkillSlot slot)
        {
            if (slot == null || slot.Skill == SkillSlot.None) return null;
            bool IsWrong(SkillSlot s) => s.Skill != SkillSlot.None && HasStrength(s.Skill) == (s.Strength == 0xFF);
            if (!IsWrong(slot)) return null;
            var others = slots.Where(s => s != slot && IsWrong(s) && HasStrength(s.Skill) != HasStrength(slot.Skill)).ToList();
            return others.Count == 1 ? others[0] : null;
        }

        /// <summary>What the skill does besides damage, or null when nothing of that can be changed.</summary>
        public static SkillEffect FindEffect(int skill) => _effects.TryGetValue(NewSkill.BaseOf(skill), out var effect) ? effect : null;

        /// <summary>The effects of the game which other skills can have as well, one of each kind.</summary>
        public static IEnumerable<KeyValuePair<int, SkillEffect>> SharedEffects => _effects.Where(e => !e.Value.IsFixed && !e.Value.IsCopy);

        public static string FindHint(int skill) => _hints.TryGetValue(skill, out string hint) ? hint : null;

        /// <summary>The versions of a skill, or null when it has only one.</summary>
        public static IReadOnlyList<SkillCase> FindCases(int skill) => _versions.TryGetValue(skill, out var cases) ? cases : null;

        /// <summary>The skills which can turn into this one, with the place of the version.</summary>
        public static IEnumerable<KeyValuePair<int, int>> FindParents(int skill) =>
            _versions.Where(v => v.Key != skill).SelectMany(v => v.Value.Select((c, i) => new { c, i }).Where(c => c.c.Number == skill).Select(c => new KeyValuePair<int, int>(v.Key, c.i)));

        private static int Pointer(RomDocument rom, int battler) => rom.HeaderSize + GameLayout.Get("Battlers.SkillPointers") + battler * 2;
        private static int ListOf(RomDocument rom, int battler) => rom.HeaderSize + GameLayout.Get("Battlers.SkillBank") + (int)HexConvert.ReadNumber(rom.Read(Pointer(rom, battler), 2), Endian.Little) - 0x8000;

        /// <summary>The table of the pointers ends where the first list starts.</summary>
        public static int CountBattlers(RomDocument rom)
        {
            int names = DefinitionCatalog.Find("Battlers").Items.Count, first = int.MaxValue;
            if (!rom.IsOpen || !rom.CanRead(Pointer(rom, 0), names * 2)) return 0;
            for (int i = 0; i < names; i++)
            {
                if (Pointer(rom, i) >= first) return i;
                int list = ListOf(rom, i);
                if (list > Pointer(rom, i)) first = Math.Min(first, list);
            }
            return names;
        }

        public static List<SkillSlot> Read(RomDocument rom, int battler)
        {
            var slots = new List<SkillSlot>();
            int list = rom.CanRead(Pointer(rom, battler), 2) ? ListOf(rom, battler) : -1;
            if (list < rom.HeaderSize || !rom.CanRead(list, 1)) return slots;
            int count = rom.Data[list];
            if (!rom.CanRead(list, 1 + count * 4)) return slots;
            for (int i = 0; i < count; i++)
            {
                int accuracy = list + 1 + count + i, power = list + 1 + count * 2 + i * 2;
                slots.Add(new SkillSlot
                {
                    Battler = battler, Number = i, Skill = rom.Data[list + 1 + i],
                    Accuracy = rom.Data[accuracy], AccuracyOffset = accuracy,
                    Strength = rom.Data[power], StrengthOffset = power
                });
            }
            return slots;
        }

        /// <summary>The battlers whose pointers lead to the same list.</summary>
        public static List<int> FindSameList(RomDocument rom, int battler)
        {
            int list = ListOf(rom, battler);
            return Enumerable.Range(0, CountBattlers(rom)).Where(i => i != battler && ListOf(rom, i) == list).ToList();
        }

        /// <summary>The slot in front of this one which uses its values, and the version it does that for. Null when there is none.</summary>
        public static Tuple<SkillSlot, SkillCase> FindOwner(IReadOnlyList<SkillSlot> slots, int number)
        {
            for (int i = number - 1; i >= 0; i--)
                if (FindCases(slots[i].Skill) is IReadOnlyList<SkillCase> cases && number - i < cases.Count) return Tuple.Create(slots[i], cases[number - i]);
            return null;
        }

        public static string NameSkill(int skill)
        {
            var items = DefinitionCatalog.Find("Skills").Items;
            return skill < items.Count ? items[skill].Name : $"Skill {skill:X2}";
        }
    }
}
