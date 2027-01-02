using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor.Pages
{
    public partial class SkillsPage : UserControl
    {
        /// <summary>A battler with this skill, and its slot for every version of it. A slot can be missing at the end of the list.</summary>
        private sealed class Row
        {
            public int Battler;
            public List<SkillSlot> Slots;
            public string Note;

            // The two slots which have the values of each other in the original game.
            public SkillSlot Wrong, Other;
        }

        private List<SkillCase> _cases = new List<SkillCase>();
        private List<Row> _rows = new List<Row>();

        public SkillsPage()
        {
            InitializeComponent();
            StrengthScroll.ScrollChanged += (s, e) => { if (e.ViewportWidthChange != 0) FitNotes(); };
            _page = this;
            SkillScripts.Connect(Script);
            Quote.SelectionChanged += (s, e) => WriteQuote();
            Base.SelectionChanged += (s, e) => WriteBase();
            NewQuote.Click += (s, e) => AddQuote();
            Records.RecordLoaded += (s, e) =>
            {
                ShowTexts();
                ShowEffects();
                ShowKaioken();
                ShowStrengths();
                Script.Show($"Skills - {Records.RecordName}", SkillScripts.ForSkill(Records.SelectedIndex));
            };
            AddEffect.Click += (s, e) => AskEffect();
            SetAll.Click += (s, e) => AskAll();
            HasKaiokenUsers.Click += (s, e) => ChangeUsers(source => GameOption.Kaioken.Set(source, HasKaiokenUsers.IsChecked == true));
            AddKaiokenUser.Click += (s, e) => ChooseUser();
            KaiokenNumber.ItemsSource = new[] { "None, like the original game", "Level: the percent divided by 50", "Power: how many times as strong, rounded down" };
            KaiokenNumber.SelectionChanged += (s, e) =>
            {
                if (_isShowingNumber || KaiokenNumber.SelectedIndex < 0) return;
                int kind = KaiokenNumber.SelectedIndex;
                try { GameOption.KaiokenNumber.Write(Source("Number in the Quote"), kind == 0 ? null : new[] { (byte)(kind - 1) }); }
                catch (InvalidOperationException ex) { Dialog.Error(this, "This was not changed", ex.Message); }
                // Not while the drop-down is still changing.
                Dispatcher.BeginInvoke(new Action(ShowKaiokenNumber));
            };
            // The table and the text of the quote can change too.
            RomDocument.Current.Changed += (s, e) => { if (IsVisible) Dispatcher.BeginInvoke(new Action(ShowKaiokenNumber)); };
            KaiokenLevels.Click += (s, e) =>
            {
                try
                {
                    var work = new RomWorkspace();
                    GameOption.KaiokenLevels.Set(work, KaiokenLevels.IsChecked == true);
                    work.Commit(Source("Levels above 48"));
                }
                catch (InvalidOperationException ex) { Dialog.Error(this, "This was not changed", ex.Message); }
                ShowKaioken();
            };
        }

        private static SkillsPage _page;

        /// <summary>Goes to an effect of a skill.</summary>
        /// <param name="name">The name of the effect, as it is on this page.</param>
        public static void OpenEffect(int skill, string name)
        {
            EditLink.Open("Skills", skill);
            _page?.Dispatcher.BeginInvoke(new Action(() => _page.ShowEffect(name)), System.Windows.Threading.DispatcherPriority.Background);
        }

        private void ShowEffect(string name)
        {
            Tabs.SelectedIndex = 0;
            var panel = Effects.Children.OfType<Panel>().FirstOrDefault(p => (string)p.Tag == name || ((string)p.Tag).StartsWith(name + ", as "));
            if (panel == null) return;
            // Stays until the page shows something else.
            panel.SetResourceReference(Panel.BackgroundProperty, "Hex.Selection");
            panel.BringIntoView();
        }

        // The value to go to when the page is opened by a link.
        private static int _wanted = -1;

        /// <summary>Goes to the power of a skill for one battler.</summary>
        /// <param name="offset">Where that power is in the file.</param>
        public static void Open(int skill, int offset)
        {
            _wanted = offset;
            EditLink.Open("Skills", skill);
            _wanted = -1;
        }

        /// <summary>Shows the power for a battler, or the script without one.</summary>
        public void ShowFor(int battler)
        {
            int wanted = _wanted;
            Tabs.SelectedItem = battler >= 0 ? StrengthTab : ScriptTab;
            var box = Strengths.Children.OfType<NumberBox>().Where(b => b.Tag is int row && _rows[row].Battler == battler)
                .OrderBy(b => !Equals(b.DataContext, wanted)).FirstOrDefault();
            if (box == null) return;
            Dispatcher.BeginInvoke(new System.Action(() =>
            {
                box.BringIntoView();
                box.Focus();
            }), System.Windows.Threading.DispatcherPriority.Background);
        }

        private bool _isLoading;

        /// <summary>The quote, and for a new skill the one of the game which it works like.</summary>
        private void ShowTexts()
        {
            int skill = Records.SelectedIndex;
            _isLoading = true;
            bool isNew = skill >= NewSkill.First;
            BaseField.Visibility = isNew ? Visibility.Visible : Visibility.Collapsed;
            if (isNew)
            {
                var bases = NewSkill.Bases.Select(b => new ChoiceItem(b.Index, b.Name, 2) { List = NewSkill.List, Index = b.Index }).ToList();
                Base.ItemsSource = bases;
                Base.SelectedItem = bases.FirstOrDefault(b => b.Key == NewSkill.BaseOf(skill));
            }
            // The first one is the normal attack, which has messages for every case.
            QuoteRow.Visibility = skill > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (skill > 0 && RomDocument.Current.IsOpen)
            {
                var quotes = new[] { MessageTexts.QuoteList, MessageTexts.MessageList }
                    .SelectMany(list => DefinitionCatalog.Find(list).Items.Where(i => i.Enabled).Select(i => new ChoiceItem(i.Index, ItemDetails.Describe(list, i), 3) { List = list, Index = i.Index })).ToList();
                quotes.Insert(0, new ChoiceItem(SkillQuotes.None, "None", 3));
                Quote.ItemsSource = quotes;
                Quote.SelectedItem = quotes.FirstOrDefault(q => q.Key == SkillQuotes.Read(skill) && (q.List != null || q.Key == SkillQuotes.None));
            }
            _isLoading = false;
        }

        private void Change(string name, Action<IChangeSource> change)
        {
            if (_isLoading) return;
            try { change(Source(name)); }
            catch (InvalidOperationException ex) { Dialog.Error(this, "This was not changed", ex.Message); }
            // Not while the drop-down is still changing.
            Dispatcher.BeginInvoke(new Action(() =>
            {
                ShowTexts();
                ShowEffects();
                ShowKaioken();
            }));
        }

        /// <summary>The game raises the battle power together with the quote of the Kaioken, and not because of the number of the skill.</summary>
        private const int Kaioken = 0x33, KaiokenQuote = 0x0E;

        private void ShowKaioken()
        {
            int skill = Records.SelectedIndex;
            var rom = RomDocument.Current;
            bool hasQuote = skill > 0 && rom.IsOpen && SkillQuotes.Read(skill) == KaiokenQuote, isKaioken = NewSkill.BaseOf(skill) == Kaioken;
            KaiokenCard.Visibility = hasQuote || isKaioken ? Visibility.Visible : Visibility.Collapsed;
            KaiokenUserCard.Visibility = skill == Kaioken ? Visibility.Visible : Visibility.Collapsed;
            if (skill == Kaioken) ShowUsers();
            if (!hasQuote && !isKaioken) return;
            KaiokenLevels.IsChecked = rom.IsOpen && GameOption.KaiokenLevels.IsOn(rom.Data, rom.HeaderSize);
            KaiokenProblem.Text = !hasQuote ? $"The game only raises the battle power together with the quote {KaiokenQuote:X3}. This skill has another one, so the table has no effect. To say something else, change the text of that quote with the pencil."
                : isKaioken ? "" : $"The game raises the battle power for every skill with the quote {KaiokenQuote:X3}, so this one does it as well. The table is the same for all of them.";
            KaiokenProblem.Visibility = KaiokenProblem.Text == "" ? Visibility.Collapsed : Visibility.Visible;
            ShowKaiokenNumber();
        }

        private bool _isShowingNumber;

        private void ShowKaiokenNumber()
        {
            var rom = RomDocument.Current;
            if (!rom.IsOpen || KaiokenCard.Visibility != Visibility.Visible) return;
            var option = GameOption.KaiokenNumber;
            _isShowingNumber = true;
            KaiokenNumber.SelectedIndex = option.IsOn ? option.Data[0] == 0 ? 1 : 2 : 0;
            _isShowingNumber = false;

            const int rows = 38, cards = 8;
            int table = rom.HeaderSize + GameLayout.Get("Skills.KaiokenPower");
            var levels = rom.CanRead(table, rows * cards) ? rom.Read(table, rows * cards) : new byte[1];
            int Number(int level) => option.Data[0] == 0 ? level : 1 + level / 2;
            bool hasCode = HasNumber(KaiokenQuote);
            KaiokenNumberHint.Text = option.IsOn
                ? $"With this table, the quote shows {Number(levels.Min())} to {Number(levels.Max())}." + (hasCode ? "" : " But its text has no place for the number yet. Open the quote with the pencil and write <$F8> there, for example “Kaioken x<$F8>!”.")
                : hasCode ? "The text of the quote has the code <$F8>. Without a choice here, it shows the number of an earlier message, such as the last damage." : "";
            KaiokenNumberHint.Visibility = KaiokenNumberHint.Text == "" ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>True when a message has a place for a number.</summary>
        private static bool HasNumber(int message)
        {
            const byte number = 0xF8, portrait = 0xF4, end = 0xFF;
            var rom = RomDocument.Current;
            int address = TextStorage.ReadRow(MessageTexts.Rows, message);
            if (address < 0) return false;
            for (int at = rom.HeaderSize + address + TextStorage.Distance(MessageTexts.MessageList, address); rom.CanRead(at, 2) && !(rom.Data[at] == end && rom.Data[at + 1] == end); at++)
            {
                if (rom.Data[at] == number) return true;
                if (rom.Data[at] == portrait) at += 2;
            }
            return false;
        }

        private static List<ChoiceItem> Battlers => Choices.Create("Battlers", AddressFormat.Index, 2, null).ToList();

        private void ShowUsers()
        {
            bool isOn = GameOption.Kaioken.IsOn;
            HasKaiokenUsers.IsChecked = isOn;
            KaiokenUserList.Children.Clear();
            KaiokenUserList.Visibility = AddKaiokenUser.Visibility = isOn ? Visibility.Visible : Visibility.Collapsed;
            var users = isOn ? KaiokenUsers.Read() : new List<KaiokenUser>();
            var battlers = Battlers;
            foreach (var user in users)
            {
                var battler = new ChoiceBox { ItemsSource = battlers, SelectedItem = battlers.FirstOrDefault(b => b.Key == user.Battler) };
                var form = new ChoiceBox { ItemsSource = battlers, SelectedItem = battlers.FirstOrDefault(b => b.Key == user.Form) };
                var remove = new Button { Content = "Remove", VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 12), ToolTip = "This battler cannot use the Kaioken anymore" };
                battler.SelectionChanged += (s, e) => { if (battler.SelectedItem is ChoiceItem item && item.Key != user.Battler) SetUser(user, (int)item.Key, user.Form == user.Battler ? (int)item.Key : user.Form); };
                form.SelectionChanged += (s, e) => { if (form.SelectedItem is ChoiceItem item && item.Key != user.Form) SetUser(user, user.Battler, (int)item.Key); };
                remove.Click += (s, e) => ChangeUsers(source => KaiokenUsers.Write(source, KaiokenUsers.Read().Where(u => u.Battler != user.Battler).ToList()));
                var row = new WrapPanel();
                row.Children.Add(new HexField { Header = "Battler", Width = 262, Content = battler, ToolTip = "Who can use the Kaioken. He also needs the skill under Database: Battlers." });
                row.Children.Add(new HexField { Header = "Becomes", Width = 262, Content = form, ToolTip = "Who he is while he has the Kaioken: his sprite, portrait, name and skills. Choose the same battler to keep all of that." });
                row.Children.Add(remove);
                KaiokenUserList.Children.Add(row);
            }
            string NameOf(int number) => battlers.FirstOrDefault(b => b.Key == number)?.Name ?? $"battler {number:X2}";
            var without = users.Where(u => !KaiokenUsers.HasSkill(u.Battler)).Select(u => NameOf(u.Battler)).ToList();
            KaiokenUserHint.Text = !isOn ? "In the original game, only Goku can use it. Anybody else becomes Goku, and stays him."
                : (without.Count == 0 ? "" : $"Still without this skill: {string.Join(", ", without)}. Add it under Database: Battlers, on the tab with the skills. ")
                + "Somebody who becomes himself keeps his own look. Everybody pays the extra KI, is asked every round whether he goes on, and has his own battle power back afterwards.";
        }

        private void SetUser(KaiokenUser user, int battler, int form) => ChangeUsers(source =>
            KaiokenUsers.Write(source, KaiokenUsers.Read().Where(u => u.Battler != user.Battler).Concat(new[] { new KaiokenUser { Battler = battler, Form = form } }).ToList()));

        private void ChooseUser()
        {
            var users = KaiokenUsers.Read();
            var items = Battlers.Where(b => users.All(u => u.Battler != b.Key)).ToList();
            long? battler = ItemPicker.Ask(this, "Can use the Kaioken", view => ItemPictures.CreateList(items), -1, key => items.FirstOrDefault(i => i.Key == key)?.KeyText);
            if (battler == null) return;
            users.Add(new KaiokenUser { Battler = (int)battler, Form = (int)battler });
            ChangeUsers(source => KaiokenUsers.Write(source, users));
        }

        private void ChangeUsers(Action<IChangeSource> change)
        {
            try { change(Source("Who can use the Kaioken")); }
            catch (InvalidOperationException ex) { Dialog.Error(this, "This was not changed", ex.Message); }
            // Not while the drop-down is still changing.
            Dispatcher.BeginInvoke(new Action(ShowUsers));
        }

        private void WriteQuote()
        {
            if (Quote.SelectedItem is ChoiceItem item && item.Key != SkillQuotes.Read(Records.SelectedIndex)) Change("Quote", source => SkillQuotes.Write(source, Records.SelectedIndex, (int)item.Key));
        }

        private void WriteBase()
        {
            int skill = Records.SelectedIndex;
            if (!(Base.SelectedItem is ChoiceItem item) || item.Key == NewSkill.BaseOf(skill)) return;
            Change("Works like", source => NewSkill.SetBase(source, skill, (int)item.Key));
            Script.Show($"Skills - {Records.RecordName}", SkillScripts.ForSkill(skill));
        }

        private void AddQuote() => Change("New quote", source => EditLink.Open(MessageTexts.QuoteList, SkillQuotes.Create(source, Records.SelectedIndex)));

        /// <summary>What the skill does besides damage: the effect of the game, and those which were added.</summary>
        private void ShowEffects()
        {
            int skill = Records.SelectedIndex;
            var cases = SkillSlots.FindCases(skill);
            // For some skills the game always runs another one.
            bool isRun = skill >= 0 && RomDocument.Current.IsOpen && (cases == null || cases.Any(c => c.Number == skill));
            EffectCard.Visibility = isRun ? Visibility.Visible : Visibility.Collapsed;
            Effects.Children.Clear();
            if (!isRun) return;
            var original = SkillSlots.FindEffect(skill);
            var added = SkillBoost.Read(skill);
            if (!added.IsWithoutOriginal)
            {
                if (original != null) Effects.Children.Add(CreateOriginal(original, original.Name, ""));
            }
            else if (added.OriginalOf is int other && SkillSlots.FindEffect(other) is SkillEffect shared)
                Effects.Children.Add(CreateOriginal(shared, NameOriginal(other, shared), $" It is the effect which the game has for {SkillSlots.NameSkill(other)}{(shared.Values.Count > 0 ? ", so the values are the same for both" : "")}.{DescribeDamage(shared)}"));
            foreach (var kind in EffectKind.All.Where(k => k.IsOn(added))) Effects.Children.Add(CreateAdded(kind));
            NoEffect.Visibility = Effects.Children.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ChangeEffects(Action<SkillBoost> change)
        {
            var added = SkillBoost.Read(Records.SelectedIndex);
            change(added);
            try { added.Write(Source("Effects"), Records.SelectedIndex); }
            catch (InvalidOperationException ex) { Dialog.Error(this, "This was not changed", ex.Message); }
        }

        private void AskEffect()
        {
            var added = SkillBoost.Read(Records.SelectedIndex);
            var menu = new ContextMenu { PlacementTarget = AddEffect };
            MenuItem Create(string name, string hint, Action<SkillBoost> change)
            {
                var item = new MenuItem { Header = name, ToolTip = hint };
                item.Click += (s, e) =>
                {
                    ChangeEffects(change);
                    ShowEffects();
                };
                return item;
            }

            // The ones of the game by the name of the effect. The game only looks for one of them.
            var originals = new List<KeyValuePair<string, MenuItem>>();
            var own = SkillSlots.FindEffect(Records.SelectedIndex);
            if (own == null || added.IsWithoutOriginal && added.OriginalOf == null)
            {
                void AddOriginal(SkillEffect effect, int skill, string hint, Action<SkillBoost> change) =>
                    originals.Add(new KeyValuePair<string, MenuItem>(effect.Name, Create($"{SkillSlots.NameSkill(skill)} (original)", hint, change)));
                if (own != null) AddOriginal(own, Records.SelectedIndex, own.Hint, a => { a.IsWithoutOriginal = false; a.OriginalOf = null; });
                if (added.OriginalOf == null)
                    foreach (var shared in SkillSlots.SharedEffects.Where(e => e.Key != Records.SelectedIndex))
                        AddOriginal(shared.Value, shared.Key, shared.Value.Hint + DescribeDamage(shared.Value), a => { a.IsWithoutOriginal = true; a.OriginalOf = shared.Key; });
            }

            foreach (string name in EffectKind.All.Select(k => k.Name).Concat(originals.Select(o => o.Key)).Distinct())
            {
                var kind = EffectKind.All.FirstOrDefault(k => k.Name == name && !k.IsOn(added));
                var same = originals.Where(o => o.Key == name).Select(o => o.Value).ToList();
                if (same.Count == 0)
                {
                    if (kind != null) menu.Items.Add(Create(name, kind.Hint, kind.Add));
                    continue;
                }
                var group = new MenuItem { Header = name };
                if (kind != null) group.Items.Add(Create("Custom", $"{kind.Hint} You choose the values, and the skill keeps its damage.", kind.Add));
                foreach (var item in same) group.Items.Add(item);
                menu.Items.Add(group);
            }
            if (menu.Items.Count == 0) menu.Items.Add(new MenuItem { Header = "The skill has all effects", IsEnabled = false });
            menu.IsOpen = true;
        }

        private string DescribeDamage(SkillEffect shared) => shared.KeepsDamage || !SkillSlots.HasStrength(Records.SelectedIndex) ? ""
            : " The skill does no damage with it, because the game only does one of both. To keep the damage, use “Custom”.";

        private static string NameOriginal(int skill, SkillEffect effect) => $"{effect.Name}, as {SkillSlots.NameSkill(skill)}";

        /// <param name="remove">Null when the effect cannot be removed.</param>
        private Panel CreateEffect(string name, string hint, Action<SkillBoost> remove, string removeHint)
        {
            var title = new TextBlock { Text = name, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            var header = new StackPanel { Orientation = Orientation.Horizontal, Children = { title } };
            if (remove != null)
            {
                var button = new Button { ToolTip = removeHint, Margin = new Thickness(6, 0, 0, 0) };
                button.SetResourceReference(StyleProperty, "Hex.IconButton");
                button.SetResourceReference(TagProperty, "Icon.Delete");
                button.Click += (s, e) =>
                {
                    ChangeEffects(remove);
                    ShowEffects();
                };
                header.Children.Add(button);
            }
            var text = new TextBlock { Text = hint, MaxWidth = 820, HorizontalAlignment = HorizontalAlignment.Left, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 10) };
            text.SetResourceReference(StyleProperty, "Hex.Hint");
            return new StackPanel { Tag = name.Replace(" (original)", ""), Margin = new Thickness(0, 0, 0, 14), Children = { header, text } };
        }

        private UIElement CreateOriginal(SkillEffect effect, string name, string more)
        {
            bool isAvailable = effect.IsAvailable;
            var panel = CreateEffect($"{name} (original)", effect.Hint + more + (effect.IsFixed ? " This skill is made for it, so it cannot be removed." : "")
                + (isAvailable ? "" : " The program is not the one of the original game there, probably because of a patch. So it cannot be changed here."),
                effect.IsFixed ? null : (Action<SkillBoost>)(a =>
                {
                    // Without anything else, a skill which has no effect in the game is like before.
                    a.IsWithoutOriginal = SkillSlots.FindEffect(Records.SelectedIndex) != null;
                    a.OriginalOf = null;
                }), "Turns off this effect of the game. “Add effect” brings it back.");
            if (!isAvailable) return panel;
            StackPanel row = null;
            foreach (var value in effect.Values)
            {
                if (row == null || value.NewRow) panel.Children.Add(row = new StackPanel { Orientation = Orientation.Horizontal });
                Control control;
                void Write(long number) => effect.Write(Source(value.Name), value, number);
                if (value.ItemSource != null)
                {
                    var choice = new ChoiceBox { ItemsSource = Choices.Create(value.ItemSource, AddressFormat.Index, 2, null) };
                    choice.SelectedItem = choice.Items.Cast<ChoiceItem>().FirstOrDefault(i => i.Key == effect.Read(value));
                    choice.SelectionChanged += (s, e) => { if (choice.SelectedItem is ChoiceItem item) Write(item.Key); };
                    control = choice;
                }
                else
                {
                    var box = new NumberBox { Maximum = value.Maximum, Value = effect.Read(value) };
                    box.ValueEntered += (s, e) => Write(box.Value);
                    control = box;
                }
                row.Children.Add(new HexField { Header = value.Name, ToolTip = value.Description, Content = control, Width = value.ItemSource == null ? 210 : 340 });
            }
            return panel;
        }

        private UIElement CreateAdded(EffectKind kind)
        {
            var panel = CreateEffect(kind.Name, kind.Hint, kind.Remove, "Removes this effect from the skill");
            if (kind.HasChanges) AddChanges(panel);
            var fields = new WrapPanel();
            panel.Children.Add(fields);
            foreach (var value in kind.Values)
            {
                Control control;
                long number = value.Get(SkillBoost.Read(Records.SelectedIndex));
                if (value.Choice != null)
                {
                    var check = new CheckBox { Content = value.Choice, IsChecked = number != 0, VerticalAlignment = VerticalAlignment.Center };
                    check.Click += (s, e) => ChangeEffects(a => value.Set(a, check.IsChecked == true ? 1 : 0));
                    control = check;
                }
                else
                {
                    var box = new NumberBox { Minimum = value.Minimum, Maximum = value.Maximum, Value = number };
                    box.ValueEntered += (s, e) => ChangeEffects(a => value.Set(a, (int)box.Value));
                    control = box;
                }
                fields.Children.Add(new HexField { Header = value.Name, ToolTip = value.Hint, Content = control, Width = 210 });
            }
            return panel;
        }

        /// <summary>A line for each battler: who he is, and what he becomes.</summary>
        private void AddChanges(Panel panel)
        {
            var changes = SkillBoost.Read(Records.SelectedIndex).Changes;
            for (int i = 0; i < changes.Count; i++)
            {
                int number = i;
                var change = changes[i];
                var line = new StackPanel { Orientation = Orientation.Horizontal };
                void Add(string header, string hint, double width, Control control) => line.Children.Add(new HexField { Header = number == 0 ? header : null, ToolTip = hint, Content = control, Width = width });
                ChoiceBox Choose(int selected, bool hasAny, Action<BattlerChange, int> set)
                {
                    var items = Choices.Create("Battlers", AddressFormat.Index, 2, null);
                    if (hasAny) items.Insert(0, new ChoiceItem(BattlerChange.Any, "Any battler", 2));
                    var box = new ChoiceBox { ItemsSource = items, SelectedItem = items.FirstOrDefault(c => c.Key == selected) };
                    box.SelectionChanged += (s, e) => { if (box.SelectedItem is ChoiceItem item) ChangeEffects(a => set(a.Changes[number], (int)item.Key)); };
                    return box;
                }
                Add("Battler", "Who has to use the skill", 300, Choose(change.From, true, (c, v) => c.From = v));
                Add("Becomes", "Who he is until the end of the battle", 300, Choose(change.To, false, (c, v) => c.To = v));
                var percent = new NumberBox { Maximum = SkillBoost.MostChangePercent, Value = change.Percent };
                percent.ValueEntered += (s, e) => ChangeEffects(a => a.Changes[number].Percent = (int)percent.Value);
                Add("More battle power (%)", "50 makes 150 % of the battle power at that time, 900 ten times as much. The battle power of the new battler does not count.", 180, percent);
                var delete = new Button { ToolTip = "Removes this line", VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 17) };
                delete.SetResourceReference(StyleProperty, "Hex.IconButton");
                delete.SetResourceReference(TagProperty, "Icon.Delete");
                delete.Click += (s, e) =>
                {
                    ChangeEffects(a => a.Changes.RemoveAt(number));
                    ShowEffects();
                };
                line.Children.Add(delete);
                panel.Children.Add(line);
            }
            var add = new Button { Content = "Add battler", ToolTip = "Another battler who can use this", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8) };
            add.Click += (s, e) =>
            {
                ChangeEffects(a => a.Changes.Add(new BattlerChange { From = a.Changes.Last().To, To = a.Changes.Last().To, Percent = a.Changes.Last().Percent }));
                ShowEffects();
            };
            panel.Children.Add(add);
        }

        private void FindRows()
        {
            var rom = RomDocument.Current;
            int skill = Records.SelectedIndex;
            var cases = SkillSlots.FindCases(skill);
            _cases = cases?.ToList() ?? new List<SkillCase> { new SkillCase { Skill = "0x" + skill.ToString("X2") } };
            _rows = new List<Row>();
            if (skill < 0) return;
            var parents = SkillSlots.FindParents(skill).ToList();
            var battlers = DefinitionCatalog.Find("Battlers").Items;
            for (int battler = 0, count = SkillSlots.CountBattlers(rom); battler < count; battler++)
            {
                var slots = SkillSlots.Read(rom, battler);
                foreach (var slot in slots)
                {
                    var notes = new List<string>();
                    List<SkillSlot> values = null;
                    if (slot.Skill == skill)
                    {
                        values = _cases.Select((c, i) => slot.Number + i < slots.Count ? slots[slot.Number + i] : null).ToList();
                        for (int i = 1; i < values.Count; i++)
                            if (values[i] != null && values[i].Skill != SkillSlot.None) notes.Add($"{_cases[i].When}: same values as {SkillSlots.NameSkill(values[i].Skill)}");
                        if (SkillSlots.FindOwner(slots, slot.Number) is var owner && owner != null) notes.Add($"Same values as {SkillSlots.NameSkill(owner.Item1.Skill)}, {owner.Item2.WhenInText}");
                    }
                    else if (cases == null && parents.Any(p => p.Key == slot.Skill))
                    {
                        int place = parents.First(p => p.Key == slot.Skill).Value;
                        values = new List<SkillSlot> { slot.Number + place < slots.Count ? slots[slot.Number + place] : null };
                        notes.Add($"As {SkillSlots.NameSkill(slot.Skill)}, {SkillSlots.FindCases(slot.Skill)[place].WhenInText}");
                    }
                    if (values == null) continue;
                    var same = SkillSlots.FindSameList(rom, battler);
                    if (same.Count > 0) notes.Add($"Has the same list of skills as {string.Join(", ", same.Take(4).Select(i => battlers[i].Name))}, so a change applies to both");
                    if (values.Contains(null)) notes.Add("There is no slot behind this one, so the game reads other data for the missing values");
                    var wrong = values.FirstOrDefault(v => SkillSlots.FindSwapped(slots, v) != null);
                    _rows.Add(new Row { Battler = battler, Slots = values, Note = string.Join(". ", notes), Wrong = wrong, Other = SkillSlots.FindSwapped(slots, wrong) });
                }
            }
        }

        private const string StrengthHelp = "The power of the skill when this battler uses it. Twice the power is about twice the damage; the battle power of both battlers changes it as well.";

        // See Documents/hit-chance.md.
        private const string AccuracyHint = "An attack hits when two of these three are true:\n"
            + "•  The attacker has at least as much battle power as the target.\n"
            + "•  The attack value of the attacker's card is at least as high as the one of the target.\n"
            + "•  The accuracy roll succeeds. Its chance is (accuracy - Speed of the target + 1) out of 16.\n\n"
            + "Accuracy 16 against Speed 4 is 13 out of 16. The value 255 always hits.\n"
            + "If the Speed is higher than the accuracy, the roll always succeeds. This looks like a mistake in the game.";

        private void ShowStrengths()
        {
            FindRows();
            _notes.Clear();
            Strengths.Children.Clear();
            Strengths.RowDefinitions.Clear();
            Strengths.ColumnDefinitions.Clear();
            bool hasVersions = _cases.Count > 1;
            SetAll.IsEnabled = _rows.Count > 0;
            StrengthHint.Text = _rows.Count == 0 ? "No battler has this skill in its list."
                : !HasStrength ? "This skill does no damage of its own, so its power has no effect. The accuracy of each battler still counts."
                : hasVersions ? (SkillSlots.FindHint(Records.SelectedIndex) + " Each version has its own power. Twice the power does twice the damage.").TrimStart()
                : "The game has no general power for a skill. Each battler who has it brings its own value. Twice the power does twice the damage.";
            if (_rows.Count == 0) return;

            Strengths.ColumnDefinitions.Add(new ColumnDefinition { MinWidth = 150, MaxWidth = 420 });
            for (int i = 0; i < _cases.Count * 2; i++) Strengths.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(i % 2 == 0 ? 96 : 136) });
            Strengths.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.001, GridUnitType.Star) });
            if (hasVersions)
            {
                AddRow();
                for (int i = 0; i < _cases.Count; i++)
                {
                    var title = new StackPanel { Margin = new Thickness(0, 0, 8, 6) };
                    title.Children.Add(new TextBlock { Text = _cases[i].When, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
                    title.Children.Add(Muted(SkillSlots.NameSkill(_cases[i].Number)));
                    Add(title, 1 + i * 2, 2);
                }
            }
            AddRow();
            Add(Muted("Battler"), 0);
            for (int i = 0; i < _cases.Count; i++)
            {
                Add(Muted("Power"), 1 + i * 2);
                var accuracy = Muted("Accuracy");
                accuracy.ToolTip = AccuracyHint;
                Add(accuracy, 2 + i * 2);
            }
            var battlers = DefinitionCatalog.Find("Battlers").Items;
            for (int r = 0; r < _rows.Count; r++)
            {
                var row = _rows[r];
                AddRow();
                var edit = new Button { ToolTip = "Show this battler", Margin = new Thickness(4, 0, 0, 0) };
                edit.SetResourceReference(StyleProperty, "Hex.IconButton");
                edit.SetResourceReference(TagProperty, "Icon.Edit");
                edit.Click += (s, e) => BattlersPage.OpenSkills(row.Battler);
                var number = Muted(row.Battler.ToString("X2"));
                number.FontSize = 13;
                number.Width = 26;
                number.VerticalAlignment = VerticalAlignment.Center;
                var name = new DockPanel { LastChildFill = false, Children = { number, new TextBlock { Text = battlers[row.Battler].Name, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 300 }, edit } };
                Add(name, 0);
                for (int i = 0; i < row.Slots.Count; i++)
                {
                    var slot = row.Slots[i];
                    if (slot == null)
                    {
                        var missing = Muted("No slot");
                        missing.VerticalAlignment = VerticalAlignment.Center;
                        Add(missing, 1 + i * 2, 2);
                        continue;
                    }
                    Add(CreateBox(r, slot.Strength, slot.StrengthOffset, HasStrength ? null : NoStrength, "Power", 4), 1 + i * 2);
                    var box = CreateBox(r, slot.Accuracy, slot.AccuracyOffset, AlwaysHits, "Accuracy", 16);
                    box.ToolTip = AccuracyHint;
                    Add(box, 2 + i * 2);
                }
                if (row.Wrong != null) AddSwap(row);
                if (string.IsNullOrEmpty(row.Note)) continue;
                AddRow();
                var note = Muted(row.Note + ".");
                note.TextWrapping = TextWrapping.Wrap;
                note.HorizontalAlignment = HorizontalAlignment.Left;
                note.Margin = new Thickness(26, 0, 0, 8);
                Add(note, 0, Strengths.ColumnDefinitions.Count);
                _notes.Add(note);
            }
            FitNotes();
        }

        /// <summary>Texts below the values. They stay as wide as the window, while a wide table can be scrolled.</summary>
        private readonly List<FrameworkElement> _notes = new List<FrameworkElement>();

        private void FitNotes()
        {
            // The margins and the border of the card.
            double width = Math.Max(200, StrengthScroll.ViewportWidth - 48);
            StrengthHint.MaxWidth = Math.Min(820, width);
            foreach (var note in _notes) note.MaxWidth = width - note.Margin.Left - note.Margin.Right;
        }

        private const string NoStrength = "None", AlwaysHits = "Always hits";
        private bool HasStrength => SkillSlots.HasStrength(Records.SelectedIndex);

        /// <summary>Explains values which are the wrong way round, with a button which puts them right.</summary>
        private void AddSwap(Row row)
        {
            string other = SkillSlots.NameSkill(row.Other.Skill);
            AddRow();
            var text = Muted($"Looks like a mistake in the original game: these values belong to {other} of this battler, and the other way round."
                + (row.Wrong.Strength == 0xFF ? " The game really uses the power 255 here, about ten times as much as usual." : ""));
            text.TextWrapping = TextWrapping.Wrap;
            text.VerticalAlignment = VerticalAlignment.Center;
            var button = new Button { Content = "Swap", Padding = new Thickness(12, 3, 12, 3), Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = $"Exchanges power and accuracy with {other}, as one undo step" };
            button.Click += (s, e) => Swap(row.Wrong, row.Other);
            DockPanel.SetDock(button, Dock.Right);
            var panel = new DockPanel { Margin = new Thickness(26, 0, 16, 10), HorizontalAlignment = HorizontalAlignment.Left, Children = { button, text } };
            Add(panel, 0, Strengths.ColumnDefinitions.Count - 1);
            _notes.Add(panel);
        }

        private void Swap(SkillSlot first, SkillSlot second)
        {
            var source = Source($"Swap values with {SkillSlots.NameSkill(second.Skill)}");
            RomDocument.Current.Group(source, rom =>
            {
                rom.Write(source, first.StrengthOffset, new[] { second.Strength });
                rom.Write(source, first.AccuracyOffset, new[] { second.Accuracy });
                rom.Write(source, second.StrengthOffset, new[] { first.Strength });
                rom.Write(source, second.AccuracyOffset, new[] { first.Accuracy });
            });
            ShowStrengths();
        }

        private void AddRow() => Strengths.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        private void Add(UIElement element, int column, int span = 1)
        {
            Grid.SetRow(element, Strengths.RowDefinitions.Count - 1);
            Grid.SetColumn(element, column);
            Grid.SetColumnSpan(element, span);
            Strengths.Children.Add(element);
        }

        private static TextBlock Muted(string text)
        {
            var block = new TextBlock { Text = text, FontSize = 12 };
            block.SetResourceReference(TextBlock.ForegroundProperty, "Hex.TextMuted");
            return block;
        }

        private IChangeSource Source(string name) => new ChangeSource(name, $"Skills - {Records.RecordName}");

        private NumberBox CreateBox(int row, byte value, int offset, string special, string name, double gap)
        {
            var box = new NumberBox { Maximum = 0xFF, SpecialValue = 0xFF, SpecialText = special, Value = value, Tag = row, Margin = new Thickness(0, 3, gap, 3), ToolTip = StrengthHelp + (special == null ? "" : $" 255 stands for “{special}”.") };
            box.ValueEntered += (s, e) =>
            {
                RomDocument.Current.Write(Source($"{name} for {DefinitionCatalog.Find("Battlers").Items[_rows[row].Battler].Name}"), offset, new[] { (byte)box.Value });
                // The same value can be shown in several rows.
                Dispatcher.BeginInvoke(new System.Action(ShowOthers), System.Windows.Threading.DispatcherPriority.Background);
            };
            box.DataContext = offset;
            return box;
        }

        private void ShowOthers()
        {
            foreach (var box in Strengths.Children.OfType<NumberBox>())
                if (box.DataContext is int offset && RomDocument.Current.CanRead(offset, 1) && !box.IsKeyboardFocused) box.Value = RomDocument.Current.Data[offset];
        }

        private void AskAll()
        {
            var window = new DialogWindow(this, "Set for all battlers");
            window.AddMessage($"This changes {_rows.Select(r => r.Battler).Distinct().Count()} battler(s) who have {Records.RecordName}, as one undo step.");
            var version = new ComboBox { ItemsSource = _cases.Select(c => c.When).ToList(), SelectedIndex = 0 };
            if (_cases.Count > 1) window.Add(new HexField { Header = "Version", Content = version, Margin = new Thickness(0, 14, 0, 0) });
            var power = new NumberBox { Maximum = 0xFF, SpecialValue = 0xFF, SpecialText = HasStrength ? null : NoStrength, Width = 140 };
            var accuracy = new NumberBox { Maximum = 0xFF, SpecialValue = 0xFF, SpecialText = AlwaysHits, Width = 140 };
            var useStrength = new CheckBox { Content = "Power", IsChecked = true, Width = 110 };
            var useAccuracy = new CheckBox { Content = "Accuracy", Width = 110 };
            void Start()
            {
                var slot = _rows.Select(r => r.Slots[version.SelectedIndex]).FirstOrDefault(s => s != null);
                power.Value = slot?.Strength ?? 0;
                accuracy.Value = slot?.Accuracy ?? 0;
            }
            version.SelectionChanged += (s, e) => Start();
            Start();
            foreach (var pair in new[] { new { Check = useStrength, Box = power }, new { Check = useAccuracy, Box = accuracy } })
            {
                pair.Box.IsEnabled = pair.Check.IsChecked == true;
                pair.Check.Click += (s, e) => pair.Box.IsEnabled = pair.Check.IsChecked == true;
                window.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0), Children = { pair.Check, pair.Box } });
            }
            window.AddButton("Set", true, false);
            window.AddButton("Cancel", false, true);
            if (window.ShowDialog() != true) return;
            power.Accept();
            accuracy.Accept();
            SetForAll(version.SelectedIndex, useStrength.IsChecked == true ? (byte?)power.Value : null, useAccuracy.IsChecked == true ? (byte?)accuracy.Value : null);
        }

        /// <summary>Writes the same values for every battler with this skill. Null leaves them as they are.</summary>
        public void SetForAll(int version, byte? power, byte? accuracy)
        {
            var source = Source("Power for all battlers");
            RomDocument.Current.Group(source, rom =>
            {
                foreach (var slot in _rows.Select(r => r.Slots[version]).Where(s => s != null))
                {
                    if (power != null) rom.Write(source, slot.StrengthOffset, new[] { power.Value });
                    if (accuracy != null) rom.Write(source, slot.AccuracyOffset, new[] { accuracy.Value });
                }
            });
            ShowStrengths();
        }
    }
}
