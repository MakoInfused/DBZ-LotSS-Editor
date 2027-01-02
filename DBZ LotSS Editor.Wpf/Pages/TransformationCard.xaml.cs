using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor.Pages
{
    /// <summary>One transformation of a character: into whom, how far the levels go, and when it happens.</summary>
    public partial class TransformationCard : UserControl
    {
        /// <summary>The choices for the HP in 16ths, and how they are shown.</summary>
        private static readonly KeyValuePair<int, string>[] HealthChoices =
        {
            new KeyValuePair<int, string>(0, "Do not count"), new KeyValuePair<int, string>(12, "75 % or less"), new KeyValuePair<int, string>(8, "50 % or less"),
            new KeyValuePair<int, string>(4, "25 % or less"), new KeyValuePair<int, string>(2, "12 % or less"), new KeyValuePair<int, string>(1, "6 % or less")
        };

        private readonly int _character, _index;
        private readonly TransformationStep _step;
        private readonly Action<string, Action<IChangeSource>> _change;
        private readonly bool _isLoading = true;

        /// <param name="index">0 for the first transformation.</param>
        /// <param name="change">Does a change with this name, and shows the page again.</param>
        /// <param name="note">What to say while it does not start by itself.</param>
        public TransformationCard(int character, int index, Action<string, Action<IChangeSource>> change, string note)
        {
            InitializeComponent();
            _character = character;
            _index = index;
            _change = change;
            var steps = LevelTables.ReadSteps(character);
            _step = steps[index];
            // The number 0 means that there is no transformation.
            var battlers = Choices.Create("Battlers", AddressFormat.Index, 2, null).Where(b => b.Key != 0).ToList();
            string NameOf(int battler) => battlers.FirstOrDefault(b => b.Key == battler)?.Name ?? "nobody";
            Title.Text = index == 0 ? "Transformation" : $"Transformation {index + 1}, from {NameOf(steps[index - 1].Battler)}";
            Remove.ToolTip = index + 1 < steps.Count ? "This form is left out, and the next one starts from the form before it. Its row of the level table is removed." : "The character does not get this form anymore, and its row of the level table is removed.";
            Battler.ItemsSource = battlers;
            Battler.SelectedItem = battlers.FirstOrDefault(b => b.Key == _step.Battler);
            LevelField.Visibility = StartField.Visibility = _step.Row > 0 ? Visibility.Visible : Visibility.Collapsed;
            StartsAt.Minimum = index == 0 ? Math.Min(LevelTables.MaximumLevel, LevelTables.ReadLevels(character)) + 1 : 1;
            StartsAt.Maximum = UpToLevel.Maximum = LevelTables.MaximumLevel + 1;
            StartsAt.Value = _step.Row;
            StartsAt.IsEnabled = index == 0;
            StartField.ToolTip = index == 0 ? "The level of the character right after the transformation. The row with this number in the level table has the values. It has to be higher than the max level before the transformation, and is usually the one right behind it."
                : "The level of the character right after the transformation. It is always the one right behind the highest level of the form before it, so change “Can reach level” there.";
            int highest = Math.Max(_step.Row, LevelTables.ReadStages(character).FirstOrDefault(s => s.Battler == _step.Battler)?.MaxLevel ?? 0);
            UpToLevel.Value = highest;
            ShowTrigger(highest, index + 1 < steps.Count, note);
            _isLoading = false;

            Battler.SelectionChanged += (s, e) => { if (!_isLoading && Battler.SelectedItem is ChoiceItem item) _change("Transformation", source => LevelTables.SetStepBattler(source, _character, _index, (int)item.Key)); };
            UpToLevel.ValueEntered += (s, e) => SetHighest((int)UpToLevel.Value);
            StartsAt.ValueEntered += (s, e) => { int start = (int)StartsAt.Value; _change("Start level of a transformation", source => LevelTables.SetStart(source, _character, start, highest)); };
            Remove.Click += (s, e) => AskToRemove(steps.Count);
            StartsInBattle.Click += (s, e) => SetTrigger();
            HasScene.Click += (s, e) => SetTrigger();
            Level.ValueEntered += (s, e) => SetTrigger();
            foreach (var box in new System.Windows.Controls.Primitives.Selector[] { Place, Health, Loss }) box.SelectionChanged += (s, e) => { if (!_isLoading) SetTrigger(); };
            Group.SelectionChanged += (s, e) => { if (!_isLoading) SetTrigger(); };
        }

        private void ShowTrigger(int highest, bool hasNext, string note)
        {
            var trigger = _step.Trigger;
            var hints = new List<string>();
            if (_step.Row > 0)
            {
                int levels = LevelTables.ReadLevels(_character);
                hints.Add($"Row {_step.Row} of the level table has its values." + (highest == _step.Row ? $" The character stays on level {_step.Row} then, so raise “Can reach level” for more." : ""));
                if (_index == 0 && _step.Row > levels + 1) hints.Add($"The max level before it is {levels}, so the character jumps over the levels between them. Lower “Starts at level” to {levels + 1} to avoid that.");
            }
            StartsInBattle.IsChecked = trigger != null;
            TriggerFields.Visibility = trigger != null ? Visibility.Visible : Visibility.Collapsed;
            if (trigger == null) hints.Add(note);
            else
            {
                Place.SelectedIndex = trigger.IsAnywhere ? 0 : 1;
                GroupField.Visibility = trigger.IsAnywhere ? Visibility.Collapsed : Visibility.Visible;
                Group.ItemsSource = Choices.Create("Groups", AddressFormat.Index, 2, null);
                Group.SelectedItem = Group.Items.Cast<ChoiceItem>().FirstOrDefault(i => i.Key == trigger.Group);
                Level.Value = trigger.Level;
                Health.ItemsSource = HealthChoices.Select(c => c.Value).ToList();
                Health.SelectedIndex = Math.Max(0, Array.FindIndex(HealthChoices, c => c.Key == trigger.Health));
                ShowLoss(trigger, hints);
                int before = _index == 0 ? LevelTables.ReadLevels(_character) : HighestBefore();
                if (before > 0 && trigger.Level > before) hints.Add($"The form before it only reaches level {before}, so this never happens. Lower \"Needs level\", or raise the highest level of that form.");
            }
            Hint.Text = string.Join(" ", hints.Where(h => h != ""));
            Hint.Visibility = Hint.Text == "" ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>The highest level of the form before this one, or 0 without levels.</summary>
        private int HighestBefore()
        {
            if (_index == 0) return LevelTables.ReadLevels(_character);
            var before = LevelTables.ReadSteps(_character)[_index - 1];
            return before.Row == 0 ? 0 : Math.Max(before.Row, LevelTables.ReadStages(_character).FirstOrDefault(s => s.Battler == before.Battler)?.MaxLevel ?? 0);
        }

        private void ShowLoss(LevelTables.Trigger trigger, List<string> hints)
        {
            bool hasList = trigger.Loss == LevelTables.Loss.Listed || trigger.Loss == LevelTables.Loss.NotListed;
            Loss.SelectedIndex = (int)trigger.Loss;
            foreach (var character in Definitions.Characters.Items.Where(c => hasList && c.Index != _character))
            {
                var box = new CheckBox { Content = character.Name, Tag = character.Index, IsChecked = (trigger.Fallen >> character.Index & 1) != 0, MinWidth = 110, Margin = new Thickness(0, 4, 12, 4), ToolTip = $"{character.Name} is in the list" };
                box.Click += (s, e) => SetTrigger();
                LossList.Children.Add(box);
            }
            if (trigger.Loss != LevelTables.Loss.Nobody)
                hints.Add(trigger.Loss == LevelTables.Loss.Listed && trigger.Fallen == 0 ? "Nobody is chosen yet, so this never happens." : "It happens when this character attacks after the defeat. Only a defeat in the same battle counts.");
            HasScene.IsChecked = trigger.HasScene;
            HasScene.Visibility = trigger.Loss == LevelTables.Loss.Nobody ? Visibility.Collapsed : Visibility.Visible;
        }

        private void SetTrigger()
        {
            var before = _step.Trigger;
            LevelTables.Trigger trigger = null;
            if (StartsInBattle.IsChecked == true)
                trigger = before == null ? new LevelTables.Trigger { IsAnywhere = true, Level = Math.Max(1, Math.Min(LevelTables.MaximumLevel, HighestBefore())) } : new LevelTables.Trigger
                {
                    IsAnywhere = Place.SelectedIndex == 0, Group = (int)((Group.SelectedItem as ChoiceItem)?.Key ?? before.Group), Level = (int)Level.Value, Health = HealthChoices[Math.Max(0, Health.SelectedIndex)].Key,
                    Loss = (LevelTables.Loss)Math.Max(0, Loss.SelectedIndex), HasScene = HasScene.IsChecked == true,
                    // Without the list on the page, it stays for the next time.
                    Fallen = LossList.Children.Count == 0 ? before.Fallen : LossList.Children.Cast<CheckBox>().Where(b => b.IsChecked == true).Sum(b => 1 << (int)b.Tag)
                };
            _change("Start of the transformation", source => LevelTables.SetStepTrigger(source, _character, _index, trigger));
        }

        private void SetHighest(int level)
        {
            var stages = LevelTables.ReadStages(_character).Where(s => s.Battler != _step.Battler).ToList();
            // At the level of the transformation itself nothing has to be stored.
            if (level > _step.Row) stages.Add(new LevelStage { Character = _character, Battler = _step.Battler, MaxLevel = Math.Min(LevelTables.MaximumLevel, level) });
            _change("Levels of a transformation", source => LevelTables.SetStages(source, _character, stages));
        }

        private void AskToRemove(int count)
        {
            string name = (Battler.SelectedItem as ChoiceItem)?.Name ?? "this battler", effect = count == 1 ? "The character does not transform anymore, not even in the story." : _index + 1 < count ? "The next form starts from the one before then." : "The character stays in the form before it.";
            if (Dialog.Confirm(this, "Remove the transformation?", $"The character does not turn into {name} anymore, and the values and levels for it are removed. {effect} You can undo this.", "Remove"))
                _change("Transformation", source => LevelTables.RemoveStep(source, _character, _index));
        }
    }
}
