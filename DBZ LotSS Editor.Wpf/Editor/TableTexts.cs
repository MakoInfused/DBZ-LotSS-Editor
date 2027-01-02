using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// The messages of the battles by their numbers. Those which a skill has as its quote are a list of their own, with the same numbers. They have no names,
    /// so the lists show how the texts begin.
    /// </summary>
    internal sealed class MessageTexts : IGrowingList
    {
        public const string Rows = "Messages", MessageList = "TextEditor.Messages", QuoteList = "TextEditor.Quotes";
        private readonly bool _hasQuotes;

        /// <param name="hasQuotes">True for the quotes, false for everything else.</param>
        public MessageTexts(bool hasQuotes)
        {
            _hasQuotes = hasQuotes;
            Numbers.Changed += (s, e) => Update();
            RomDocument.Current.Reset += (s, e) => Update();
            RomDocument.Current.Changed += (s, e) => Update();
        }

        /// <summary>All of them, without a difference.</summary>
        public static GameList Numbers => (GameList)DefinitionCatalog.Find(Rows);

        public IReadOnlyList<SourceItem> Items { get; private set; } = new SourceItem[0];
        public event EventHandler Changed;

        private void Update()
        {
            var rom = RomDocument.Current;
            var quotes = new HashSet<int>(SkillQuotes.ReadAll());
            var items = !rom.IsOpen ? new List<SourceItem>() : Numbers.Items.Select(i =>
            {
                int address = i.Enabled ? TextStorage.ReadRow(Rows, i.Index) : -1;
                return new SourceItem(i.Index, i.Name, address < 0 ? (int?)null : address, address >= 0 && quotes.Contains(i.Index) == _hasQuotes);
            }).ToList();
            if (items.Count == Items.Count && items.Zip(Items, (a, b) => a.Name == b.Name && a.Address == b.Address && a.Enabled == b.Enabled).All(same => same)) return;
            Items = items;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        public int Add(int like) => Numbers.Add(like);
        public bool CanRemove(int index) => !_hasQuotes && Numbers.CanRemove(index);
        public void Remove(int index) => Numbers.Remove(index);
        public bool Rename(int index, string name) => Numbers.Rename(index, name);
    }

    /// <summary>
    /// The texts of the story, which have tables of their own, and behind them the ones of dialogues which were added to the ROM. A new text is a new dialogue,
    /// because the game can only show it by its number.
    /// </summary>
    internal sealed class DialogueTexts : IListAddition
    {
        /// <summary>The list for drop-downs with the text of a dialogue: only the ones which are in the same bank.</summary>
        public const string Choices = "DialogueTexts";
        public const string List = "TextEditor.Dialogues", Dialogues = "Dialogues", Story = "Story";
        private static GameList Numbers => (GameList)DefinitionCatalog.Find(Dialogues);

        public DialogueTexts()
        {
            Numbers.Changed += (s, e) => Update();
            RomDocument.Current.Reset += (s, e) => Update();
            RomDocument.Current.Changed += (s, e) => Update();
        }

        public IReadOnlyList<DefinitionItem> Items { get; private set; } = new DefinitionItem[0];
        public event EventHandler Changed;

        // The entries themselves change before they are saved.
        private List<int> _addresses = new List<int>();

        private int _story;

        private static List<int> Rows => Numbers.Items.Where(i => Numbers.CanRemove(i.Index)).Select(i => i.Index).ToList();

        private void Update()
        {
            int offset = DefinitionCatalog.Get(List).TableOffset;
            var items = TextStorage.ReadTexts(Story).Select(t => new DefinitionItem { Name = t.Value, Offset = HexConvert.ToAddress(t.Key - offset) }).ToList();
            _story = items.Count;
            items.AddRange(Rows.Select(r => new DefinitionItem { Name = Numbers.Items[r].Name, Offset = HexConvert.ToAddress(Math.Max(0, TextStorage.ReadRow(Dialogues, r) - offset)) }));
            if (items.Count == Items.Count && items.Zip(Items, (a, b) => a.Name == b.Name && a.Offset == b.Offset).All(same => same)) return;
            Items = items;
            _addresses = items.Select(i => i.Address).ToList();
            Changed?.Invoke(this, EventArgs.Empty);
        }

        public void Add(DefinitionItem like) => Numbers.Add(0);

        public void Remove(int number)
        {
            if (number < _story) throw new InvalidOperationException("The game shows this text in its story, a menu or a scene. Only texts which were added can be removed.");
            Numbers.Remove(Rows[number - _story]);
        }

        /// <summary>Another address is another place where the game looks for the text, so the pointers change.</summary>
        public void Save(IReadOnlyList<DefinitionItem> items)
        {
            var before = _addresses.ToList();
            if (items.Count != before.Count) return;
            var rows = Rows;
            int story = _story;
            int offset = DefinitionCatalog.Get(List).TableOffset;
            var moved = Enumerable.Range(0, items.Count).Where(i => items[i].Address != before[i]).ToList();
            if (moved.Count > 0)
            {
                var work = new RomWorkspace();
                foreach (int i in moved)
                    if (i >= story) TextStorage.PointRow(work, Dialogues, rows[i - story], offset + items[i].Address);
                    else TextStorage.PointTexts(work, Story, offset + before[i], offset + items[i].Address);
                work.Commit(new ChangeSource("Address", "Dialogues"));
            }
            for (int i = story; i < Math.Min(story + rows.Count, items.Count); i++) Numbers.Rename(rows[i - story], items[i].Name);
        }
    }

    /// <summary>The entries of a list which belong together. They keep their numbers.</summary>
    internal sealed class ListPart : IItemSource
    {
        private readonly Func<SourceItem, bool> _belongs;
        private readonly IItemSource _list;

        public ListPart(IItemSource list, Func<SourceItem, bool> belongs)
        {
            _list = list;
            _belongs = belongs;
            Fill();
            list.Changed += (s, e) =>
            {
                Fill();
                Changed?.Invoke(this, EventArgs.Empty);
            };
        }

        private void Fill() => Items = _list.Items.Where(_belongs).ToList();
        public IReadOnlyList<SourceItem> Items { get; private set; }
        public event EventHandler Changed;
    }
}
