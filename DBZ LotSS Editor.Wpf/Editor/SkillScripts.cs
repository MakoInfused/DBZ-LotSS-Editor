using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// The scripts of the skills and of everything else in battles. Each has two: one for the battler who acts, and one for the target.
    /// The commands and addresses are in Scripts_Skills.json.
    /// </summary>
    internal static class SkillScripts
    {
        public const string FileName = "Scripts_Skills.json", Module = "SkillScripts", ActionsList = "BattleActions", AllList = "Scripts";

        public static ScriptLibrary Library { get; private set; }

        /// <summary>True when the game would not find its scripts without the expanded storage.</summary>
        public static bool AreExpanded => Library.Program?.IsComplete == true && Library.Format.Banks.ToOffset(Library.Bank) >= ExpandedStorage.NormalSize;

        private static int FirstSkill => GameLayout.Get("Skills.FirstScript");
        private static int SkillCount => NewSkill.First;
        private static int ScriptCount => Library.Format.Tables[0].Count;
        private static ScriptTableFormat Table(bool target) => Library.Format.Tables[target ? 1 : 0];

        public static string Load(string path, byte[] builtIn)
        {
            string problem = null;
            ScriptFormat format = null;
            if (System.IO.File.Exists(path))
            {
                try { format = Parse(System.IO.File.ReadAllBytes(path)); }
                catch (Exception ex) when (ex is Newtonsoft.Json.JsonException || ex is System.IO.IOException || ex is UnauthorizedAccessException || ex is FormatException)
                {
                    problem = $"{FileName}: {ex.Message}";
                }
            }
            Library = new ScriptLibrary(RomDocument.Current, format ?? Parse(builtIn)) { FindBank = FindBank, Prepare = (source, needs) => CommandRoutine.Skills.Set(source, needs.Contains(CommandRoutine.Skills.Module)) };
            DefinitionCatalog.Register(AllList, new StaticItemSource(Enumerable.Range(0, ScriptCount).Select(i => NameScript(i, false))));
            DefinitionCatalog.Register(ActionsList, new BattleActionSource());
            DefinitionCatalog.Find(SoundSets.SoundList).Changed += (s, e) => AddNewSounds();
            return problem;
        }

        private static readonly List<ScriptValueFormat> NewSounds = new List<ScriptValueFormat>();

        /// <summary>The commands can play sounds which were added to the open ROM.</summary>
        private static void AddNewSounds()
        {
            if (!Library.Format.Values.TryGetValue("Sounds", out var sounds)) return;
            sounds.RemoveAll(NewSounds.Contains);
            NewSounds.Clear();
            NewSounds.AddRange(SoundSets.ReadNew(true).Select(s => new ScriptValueFormat { Number = s.Key, Name = s.Value, Description = "A new sound of this ROM." }));
            sounds.AddRange(NewSounds);
        }

        private static ScriptFormat Parse(byte[] content)
        {
            var format = ScriptFormat.Parse(Encoding.UTF8.GetString(content).TrimStart('\uFEFF'));
            return format.Tables.Count == 2 && format.Tables[0].Count == format.Tables[1].Count ? format : throw new FormatException("There have to be two tables of the same size.");
        }

        private static int FindBank(IChangeSource source, int from)
        {
            if (!ExpandedStorage.IsEnabled(RomDocument.Current)) return -1;
            var work = new RomWorkspace();
            int bank = work.ReserveBank(Module, from);
            if (bank >= 0) work.Commit(source);
            return bank;
        }

        /// <summary>The bank with the scripts, when it is in the expanded storage. For the table of the moved addresses.</summary>
        public static IEnumerable<StoredBlock> FindStored(byte[] data, int header)
        {
            var format = Library.Format;
            var places = format.BankBytes.Select(HexConvert.ToInt).ToList();
            if (places.Count == 0 || places.Any(p => header + p >= data.Length)) yield break;
            int address = format.Banks.ToOffset(data[header + places[0]]);
            if (address < ExpandedStorage.NormalSize) yield break;
            yield return new StoredBlock
            {
                Module = Module,
                Address = address,
                Length = format.Banks.Size,
                Original = format.Banks.ToOffset(format.Bank),
                Repoint = (work, target) => { foreach (int place in places) work.Write(place, new[] { (byte)format.Banks.ToBank(target) }); }
            };
        }

        #region Names

        private static bool IsSkill(int script) => script >= FirstSkill && script < FirstSkill + SkillCount;

        /// <param name="withNumber">Some skills have the same name.</param>
        /// <summary>What is known about a script which does not belong to a skill, or null.</summary>
        private static ScriptValueFormat FindAction(int script) => Library.Format.Values.TryGetValue("Actions", out var actions) ? actions.FirstOrDefault(a => a.Number == script) : null;

        private static string NameScript(int script, bool withNumber)
        {
            if (!IsSkill(script)) return FindAction(script)?.Name ?? $"Action {script:X2}";
            string name = DefinitionCatalog.Find("Skills").Items[script - FirstSkill].Name;
            return withNumber ? $"{script - FirstSkill:X2}: {name}" : name;
        }

        public static string Name(ScriptEntry entry) => entry.Table == null ? entry.Name : NameScript(entry.Index, true) + (entry.Table == Table(true) ? " (target)" : "");

        #endregion

        #region Showing

        /// <summary>Prepares a control for these scripts.</summary>
        public static void Connect(ScriptEditor editor)
        {
            editor.Library = Library;
            editor.NameEntry = Name;
            editor.OpenHome = Open;
            editor.OpenEntry = OpenEntry;
            _editors.Add(editor);
            editor.FindValues = (entry, line, argument, view) =>
                SkillValues.Find(Library.Format, entry?.Table != null && entry.Table == Table(false) && IsSkill(entry.Index) ? entry.Index - FirstSkill : -1, entry, line, argument, view);
            editor.SpaceAdvice = () => Library.IsMoved ? "The new place for the scripts is full." : ExpandedStorage.NeedsBank(RomDocument.Current, "the scripts of all skills and actions") + ExpandedStorage.Advice(RomDocument.Current);
        }

        private static ScriptChoice[] Pair(int script)
        {
            return new[] { new ScriptChoice { Title = "User", Hint = "What the battler does who uses the skill. Both scripts run at the same time.", Entry = script }, new ScriptChoice { Title = "Target", Hint = "What the battler does who is attacked. Both scripts run at the same time.", Entry = ScriptCount + script } };
        }

        public static ScriptChoice[] ForSkill(int skill) => Pair(FirstSkill + NewSkill.BaseOf(skill));

        private static readonly List<ScriptEditor> _editors = new List<ScriptEditor>();

        /// <summary>Goes to a script, with the user or the target, and selects a command.</summary>
        private static void OpenEntry(ScriptEntry entry, int address)
        {
            if (entry.Table != null && IsSkill(entry.Index)) EditLink.Open("Skills", entry.Index - FirstSkill);
            else EditLink.Open(ActionsList, ((BattleActionSource)DefinitionCatalog.Find(ActionsList)).FindEntry(entry));
            ShowScript(entry, address);
        }

        /// <summary>Selects the script of the user or the target on the page which was opened, and a command of it.</summary>
        private static void ShowScript(ScriptEntry entry, int address)
        {
            // The page shows its script first.
            int number = Library.Program.Entries.ToList().IndexOf(entry);
            System.Windows.Application.Current.Dispatcher.BeginInvoke(new Action(() => _editors.Any(e => e.IsVisible && e.ShowEntry(number, address))), System.Windows.Threading.DispatcherPriority.Background);
        }

        private static void Open(ScriptHome home)
        {
            var entry = home.Entries.OrderBy(e => e.Table == null || !IsSkill(e.Index)).FirstOrDefault();
            if (entry?.Table != null && IsSkill(entry.Index)) EditLink.Open("Skills", entry.Index - FirstSkill);
            else EditLink.Open(ActionsList, ((BattleActionSource)DefinitionCatalog.Find(ActionsList)).Find(home));
            if (entry != null) ShowScript(entry, home.Start.Address);
        }

        /// <summary>
        /// Everything which is not a skill: the scripts for normal attacks and other things in battles, those which the program starts by itself,
        /// and the parts which only belong to other scripts.
        /// </summary>
        public sealed class BattleActionSource : IItemSource
        {
            private sealed class Item
            {
                public string Name, Description;
                public ScriptChoice[] Choices;
            }

            private List<Item> _content;
            private IReadOnlyList<SourceItem> _items;
            private ScriptProgram _program;

            public event EventHandler Changed;

            public IReadOnlyList<SourceItem> Items
            {
                get
                {
                    if (_items == null) Update();
                    return _items;
                }
            }

            /// <summary>Follows the ROM. The parts can be others after a change.</summary>
            public void Update()
            {
                if (_items != null && _program == Library.Program) return;
                _program = Library.Program;
                _content = Enumerable.Range(0, ScriptCount).Where(i => !IsSkill(i)).Select(i => new Item { Name = NameScript(i, false), Description = FindAction(i)?.Description, Choices = Pair(i) }).ToList();
                if (_program != null)
                {
                    for (int i = ScriptCount * 2; i < _program.Entries.Count; i++) _content.Add(new Item { Name = _program.Entries[i].Name, Choices = new[] { new ScriptChoice { Entry = i } } });
                    foreach (var part in _program.Homes.Where(h => h.IsPart && !h.IsPrivate))
                        _content.Add(new Item { Name = part.Name, Choices = new[] { new ScriptChoice { Address = part.Start.Address } } });
                }
                bool isSame = _items != null && _items.Select(i => i.Name).SequenceEqual(_content.Select(c => c.Name));
                if (isSame) return;
                _items = _content.Select((c, i) => new SourceItem(i, c.Name, null)).ToList();
                Changed?.Invoke(this, EventArgs.Empty);
            }

            public ScriptChoice[] Choices(int index)
            {
                Update();
                return index >= 0 && index < _content.Count ? _content[index].Choices : new ScriptChoice[0];
            }

            /// <summary>When this happens in the game, or null.</summary>
            public string Describe(int index)
            {
                Update();
                return index >= 0 && index < _content.Count ? _content[index].Description : null;
            }

            public int FindEntry(ScriptEntry entry)
            {
                Update();
                return Math.Max(0, _content.FindIndex(c => c.Choices.Any(x => x.Entry >= 0 && _program.Entries[x.Entry] == entry)));
            }

            public int Find(ScriptHome home)
            {
                Update();
                return Math.Max(0, _content.FindIndex(c => home.IsPart ? c.Choices[0].Entry < 0 && c.Choices[0].Address == home.Start.Address
                    : c.Choices.Any(x => x.Entry >= 0 && _program.Entries[x.Entry].Start?.Address == home.Start.Address)));
            }
        }

        #endregion
    }
}
