using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor.Pages
{
    public partial class BattlersPage : UserControl
    {
        private readonly BattlerActions _actions = new BattlerActions(RomDocument.Current, Definitions.BattlerActions);
        private bool _loading;

        // The battler and the index of the slots which the user has unlocked.
        private readonly HashSet<Tuple<int, int>> _unlocked = new HashSet<Tuple<int, int>>();

        private const int SkillsTab = 1;
        private static BattlersPage _current;

        /// <summary>Shows the skills of a battler.</summary>
        public static void OpenSkills(int battler)
        {
            EditLink.Open("Battlers", battler);
            // The page is created when it is shown for the first time.
            if (_current != null) _current.Tabs.SelectedIndex = SkillsTab;
        }

        public BattlersPage()
        {
            InitializeComponent();
            _current = this;
            ListPictures.ShowPortrait(PortraitPreview, PortraitPalette, PortraitSpriteIndex, Records);
            ListPictures.ShowBattler(BattlerPreview, Records);
            Skills.DescribeRow = DescribeSlot;
            BattlePower.FieldChanged += (s, e) => ShowPower();
            // The amounts can be changed on the Global page.
            IsVisibleChanged += (s, e) => { if (IsVisible) ShowPower(); };
            PowerRange.SelectionChanged += (s, e) =>
            {
                if (_loading || PowerRange.SelectedIndex < 0 || !BattlePower.IsAvailable) return;
                RomDocument.Current.Write(Source("Random Range"), BattlePower.Field.Address, HexConvert.WriteNumber(RandomBattlePower.WithAmount(BattlePower.StoredValue, PowerRange.SelectedIndex), BattlePower.Length, Endian.Little));
                FieldHost.Reload(BattlePower);
            };
            Skills.Unlocked += slot => _unlocked.Add(Tuple.Create(Records.SelectedIndex, slot));
            Skills.Entering += (s, e) => e.Cancel = !ConfirmSkill(e.Row, (int)e.Value);
            RomDocument.Current.Reset += (s, e) => _unlocked.Clear();
            TurnProfile.ItemsSource = _actions.TurnProfiles;
            SelectorProfile.ItemsSource = BattlerActions.SelectorProfiles;
            StrategyField.ToolTip = $"Which cards this battler gets when the game draws them for him: more low or more high attack values.\nSkills which change with the card, such as {BattlerActions.NameSelector(0x39)} (number 39 in the list of skills), have more or fewer attacks because of that.";
            HideSprite.Click += (s, e) =>
            {
                try { HiddenSprites.Set(Source("No Sprite in Battle"), Records.SelectedIndex, HideSprite.IsChecked == true); }
                catch (InvalidOperationException ex) { Dialog.Error(this, "This was not changed", ex.Message); }
                ShowHidden();
            };
            Records.RecordLoaded += (s, e) => ShowHidden();
            TurnProfile.SelectionChanged += (s, e) =>
            {
                if (!_loading) _actions.WriteTurnProfile(Source("Actions per Turn"), Records.SelectedIndex, TurnProfile.SelectedIndex);
            };
            SelectorProfile.SelectionChanged += (s, e) =>
            {
                if (_loading) return;
                _actions.WriteSelectorProfile(Source("Autobattle Strategy"), Records.SelectedIndex, SelectorProfile.SelectedIndex);
                ActionSummary.Text = _actions.Describe(Records.SelectedIndex);
            };
            Records.RecordLoaded += (s, e) => ShowActions();
            BattlersSprite.FieldChanged += (s, e) => ShowForm();
            // The page lives as long as the program, so there is no need to unsubscribe.
            RomDocument.Current.Editing += (s, change) =>
            {
                if (change.Source != BattlersSprite.Field) return;
                var rom = RomDocument.Current;
                foreach (var write in BattlerForms.Changes(rom, Records.SelectedIndex, rom.Data[BattlersSprite.Field.Address])) change.AlsoWrite(write.Key, write.Value);
            };
            FixForm.Click += (s, e) =>
            {
                var source = Source("Battle Sprite");
                RomDocument.Current.Group(source, rom =>
                {
                    foreach (var write in BattlerForms.Changes(rom, Records.SelectedIndex, (int)BattlersSprite.Key)) rom.Write(source, write.Key, write.Value);
                });
                ShowForm();
            };
            Skills.Field.Loaded += (s, e) => ActionSummary.Text = _actions.Describe(Records.SelectedIndex);
        }

        /// <summary>Some skills use the strength and accuracy of the slots behind them.</summary>
        private HexRowNote DescribeSlot(int number)
        {
            var slots = SkillSlots.Read(RomDocument.Current, Records.SelectedIndex);
            if (number >= slots.Count || !(SkillSlots.FindOwner(slots, number) is var owner) || owner == null) return null;
            string name = SkillSlots.NameSkill(owner.Item1.Skill), when = owner.Item2.WhenInText;
            string slot = $"slot {owner.Item1.Number + 1}";
            var note = new HexRowNote
            {
                LinkHint = $"Edit “{name}” in {slot}, which this strength and accuracy belong to",
                OpenLink = () => SkillsPage.Open(owner.Item1.Skill, slots[number].StrengthOffset)
            };
            if (slots[number].Skill != SkillSlot.None)
            {
                note.Text = $"Same strength and accuracy as {slot} with {when}";
                return note;
            }
            note.Text = $"Strength and accuracy of {slot} with {when}";
            note.IsLocked = !_unlocked.Contains(Tuple.Create(Records.SelectedIndex, number));
            note.UnlockHint = $"{name} in {slot} reads its strength and accuracy for {when} from this slot.\n\n"
                + "If you unlock it, you can add another skill here. Both then share the same strength and accuracy, so changing one also changes the other.";
            return note;
        }

        private bool ConfirmSkill(int number, int skill)
        {
            var slots = SkillSlots.Read(RomDocument.Current, Records.SelectedIndex);
            var cases = SkillSlots.FindCases(skill);
            if (cases == null || number >= slots.Count) return true;
            string name = SkillSlots.NameSkill(skill);
            if (number + cases.Count > slots.Count)
                return Dialog.Confirm(this, $"{name} needs more slots", $"It uses the strength and accuracy of the next {cases.Count - 1} slot(s) as well, but there are not enough behind this one. "
                    + "The game would read other data for them, so the damage of its stronger versions is not predictable.", "Use it anyway");
            var others = slots.Skip(number + 1).Take(cases.Count - 1).Where(s => s.Skill != SkillSlot.None && s.Skill != skill).ToList();
            return others.Count == 0 || Dialog.Confirm(this, "Share the strength?", $"{name} also uses the strength and accuracy of the next {cases.Count - 1} slot(s). "
                + $"{string.Join(" and ", others.Select(s => SkillSlots.NameSkill(s.Skill)))} will have the same values, so changing one also changes the other.", "Share them");
        }

        private IChangeSource Source(string name) => new ChangeSource(name, $"Battlers - {Records.RecordName}");

        /// <summary>Some sprites have colors of their own, which cannot be chosen. The list of sprites says which.</summary>
        private void ShowForm()
        {
            var rom = RomDocument.Current;
            var sprites = ((DefinitionFile<SpriteItem>)DefinitionCatalog.Get("SpriteEditor.Battlers")).List;
            int index = BattlersSprite.Field.IsAvailable ? (int)BattlersSprite.Key : -1;
            var sprite = index >= 0 && index < sprites.Count ? sprites[index] : null;

            BattlePaletteField.Visibility = sprite?.FixedPalettes == null ? Visibility.Visible : Visibility.Collapsed;
            FixedPalettes.Children.Clear();
            if (sprite?.FixedPalettes != null)
            {
                string list = "PaletteEditor." + (sprite.PaletteList ?? "Battlers");
                var items = DefinitionCatalog.Find(list)?.Items;
                int number = 1;
                foreach (int address in sprite.FixedPalettes.Select(HexConvert.ToInt))
                {
                    var item = items?.FirstOrDefault(i => i.Address == address);
                    var choice = new ChoiceItem(address, item?.Name ?? "(not in the list)", 6) { List = item == null ? null : list, Index = item?.Index ?? 0 };
                    FixedPalettes.Children.Add(new HexField
                    {
                        Header = $"Battle palette {number++}",
                        Width = 340,
                        ToolTip = sprite.FixedPalette,
                        Content = new ChoiceBox { IsFixed = true, ItemsSource = new[] { choice }, SelectedItem = choice }
                    });
                }
            }

            bool isBlocked = index >= 0 && BattlerForms.IsBlocked(rom, Records.SelectedIndex, index);
            bool isComplete = index < 0 || BattlerForms.IsComplete(rom, Records.SelectedIndex);
            bool isApe = index >= 0 && BattlerForms.IsApe(rom, Records.SelectedIndex);
            var groups = isApe ? BattlerForms.FindGroupsWithOthers(rom, Records.SelectedIndex) : null;
            FixForm.Visibility = isComplete || isBlocked ? Visibility.Collapsed : Visibility.Visible;
            FormHint.Text = isBlocked ? "The game decides in another way than expected who is a great ape, probably because of another patch. So only the sprite was changed, and the battler is drawn wrong."
                : !isComplete ? "Other data of this battler does not match its sprite, so the game draws it wrong in some places."
                : groups?.Count > 0 ? $"The game can only draw great apes correctly when they fight alone. This one is with others in group {string.Join(", ", groups.Take(8).Select(g => g.ToString("X2")))}{(groups.Count > 8 ? " and more" : "")}."
                : "";
            FormProblem.Visibility = FormHint.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ShowHidden()
        {
            int battler = Records.SelectedIndex;
            bool isHidden = HiddenSprites.IsHidden(battler);
            HideSprite.IsChecked = isHidden;
            HideSprite.IsEnabled = RomDocument.Current.IsOpen && battler >= 0;
            HideHint.Visibility = HiddenSprites.IsForTraining(battler) ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ShowPower()
        {
            bool loading = _loading;
            _loading = true;
            PowerRange.IsEnabled = BattlePower.IsAvailable;
            var amounts = RandomBattlePower.ReadAmounts();
            PowerRange.ItemsSource = amounts.Select(a => a == 0 ? "None" : $"± {a:N0}").ToList();
            PowerRange.SelectedIndex = BattlePower.IsAvailable ? RandomBattlePower.AmountOf(BattlePower.StoredValue) : -1;
            bool isWrong = false;
            PowerHint.Text = BattlePower.IsAvailable ? RandomBattlePower.Describe(BattlePower.StoredValue, amounts, out isWrong) : "";
            if (isWrong) PowerHint.SetResourceReference(TextBlock.ForegroundProperty, "Hex.Error");
            else PowerHint.ClearValue(TextBlock.ForegroundProperty);
            _loading = loading;
        }

        private void ShowActions()
        {
            _loading = true;
            TurnProfile.SelectedIndex = _actions.ReadTurnProfile(Records.SelectedIndex);
            TurnProfile.IsEnabled = TurnProfile.SelectedIndex >= 0;
            SelectorProfile.SelectedIndex = _actions.ReadSelectorProfile(Records.SelectedIndex);
            SelectorProfile.IsEnabled = SelectorProfile.SelectedIndex >= 0;
            ActionSummary.Text = _actions.Describe(Records.SelectedIndex);
            _loading = false;
        }
    }
}
