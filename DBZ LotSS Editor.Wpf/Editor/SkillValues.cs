using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// What can be chosen for the poses and messages of the skill scripts. The names of the poses are in Scripts_Skills.json, the pictures and texts come from the ROM.
    /// </summary>
    internal static class SkillValues
    {
        private const string Poses = "Poses", Messages = "Messages", MessageNames = "MessageNames", Graphics = "Graphics";
        private const int LongestMessage = 200;

        // The battler sprite whose poses the user wants to see for a script.
        private static readonly Dictionary<string, int> _views = new Dictionary<string, int>();
        private static List<PickerItem> _messages;

        static SkillValues()
        {
            RomDocument.Current.Changed += (s, e) => Forget();
            RomDocument.Current.Reset += (s, e) => { Forget(); _views.Clear(); };
        }

        private static void Forget()
        {
            _messages = null;
        }

        /// <param name="view">The number of a sprite, or -1.</param>
        public static PickerList Find(ScriptFormat format, int skill, ScriptEntry entry, ScriptLine line, ScriptArgumentFormat argument, int view)
        {
            if (argument.Values == Messages) return new PickerList { Items = _messages ?? (_messages = ReadMessages()) };
            if (argument.Values == Graphics)
                return new PickerList
                {
                    Items = format.Values[Graphics].Select(v => new PickerItem { Number = v.Number, Name = v.Name, Description = v.Description, Picture = () => AttackGraphics.Draw(v.Number) }).ToList()
                };
            if (argument.Values != Poses) return null;
            string key = entry?.ToString() ?? "";
            var names = DefinitionCatalog.Get("SpriteEditor.Battlers").Items;
            int count = Math.Min(names.Count, BattlerPoses.BattlerCount);
            if (view >= 0) _views[key] = view;
            else if (FindSprite(line) is int own && own < count) view = own;
            else if (!_views.TryGetValue(key, out view)) view = Math.Max(0, FindUser(skill));
            if (view >= count) view = 0;
            var poses = ListPictures.ReadPoses(view);
            var known = format.Values[Poses];
            return new PickerList
            {
                ViewTitle = "Poses of",
                Views = names.Take(count).Select(n => n.Name).ToList(),
                View = view,
                Items = poses.SelectMany(p => p.Slots.Select(s => new { Pose = p, Slot = s })).OrderBy(p => p.Slot).Select(p =>
                {
                    var value = known.FirstOrDefault(v => v.Number == p.Slot);
                    return new PickerItem
                    {
                        Number = p.Slot,
                        Name = value?.Name ?? "Special pose",
                        Description = value?.Description ?? $"Only for {names[view].Name}. Other battlers have another picture with this number, or none.",
                        Picture = () => ListPictures.Draw(p.Pose)
                    };
                }).ToList()
            };
        }

        /// <summary>The sprite when the command is only for one.</summary>
        private static int? FindSprite(ScriptLine line)
        {
            foreach (var argument in line.Arguments)
            {
                if (argument.ItemSource == "SpriteEditor.Battlers") return (int)line.Get(argument);
                if (argument.ItemSource == "Battlers") return ListPictures.ReadSprite((int)line.Get(argument));
            }
            return null;
        }

        /// <summary>The sprite of the first battler who has the skill.</summary>
        private static int FindUser(int skill)
        {
            if (skill < 0) return 0;
            var rom = RomDocument.Current;
            var skills = new HashSet<int>(SkillSlots.FindParents(skill).Select(p => p.Key)) { skill };
            int battler = Enumerable.Range(0, SkillSlots.CountBattlers(rom)).Where(b => SkillSlots.Read(rom, b).Any(s => skills.Contains(s.Skill))).DefaultIfEmpty(-1).First();
            return battler < 0 ? 0 : ListPictures.ReadSprite(battler) ?? 0;
        }

        private static List<PickerItem> ReadMessages()
        {
            var rom = RomDocument.Current;
            var list = new List<PickerItem>();
            int table = rom.HeaderSize + GameLayout.Get("BattleMessages.TextPointers"), bank = rom.HeaderSize + GameLayout.Get("BattleMessages.TextBank");
            for (int i = 0, count = GameLayout.Get("BattleMessages.Count"); i < count && rom.CanRead(table + i * 2, 2); i++)
            {
                int address = rom.Data[table + i * 2] | rom.Data[table + i * 2 + 1] << 8;
                if (address < 0x8000) continue;
                // The number of a portrait and its side are behind it.
                list.Add(new PickerItem { Number = i, Name = ReadText(bank + address - 0x8000, 2) });
            }
            return list;
        }

        /// <summary>Reads a text as one line, with names for the codes of names and numbers.</summary>
        /// <param name="start">Where it is in the file.</param>
        /// <param name="portraitLength">Bytes behind the code of a portrait.</param>
        public static string ReadText(int start, int portraitLength)
        {
            var rom = RomDocument.Current;
            // Codes from here on are for the layout, such as line breaks. The last one twice is the end.
            int layout = GameLayout.Get("BattleMessages.LayoutCodes"), portrait = GameLayout.Get("BattleMessages.PortraitCode");
            SkillScripts.Library.Format.Values.TryGetValue(MessageNames, out var names);
            var text = new StringBuilder();
            for (int at = start; at < start + LongestMessage && rom.CanRead(at, 2); at++)
            {
                byte code = rom.Data[at];
                if (code == 0xFF && rom.Data[at + 1] == 0xFF) break;
                if (code == portrait) at += portraitLength;
                else text.Append(code >= layout ? " " : names?.FirstOrDefault(n => n.Number == code)?.Name ?? TextTable.Current.Decode(new[] { code }));
            }
            return string.Join(" ", text.ToString().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
        }
    }
}
