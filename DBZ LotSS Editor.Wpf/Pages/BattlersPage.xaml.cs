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
            // The amounts and the fix for the reasons to run away can be changed on the Global page.
            IsVisibleChanged += (s, e) =>
            {
                if (!IsVisible) return;
                ShowPower();
                ShowFlight();
            };
            PowerRange.SelectionChanged += (s, e) =>
            {
                if (_loading || PowerRange.SelectedIndex < 0 || !BattlePower.IsAvailable) return;
                if (GameOption.BigPower.IsOn) WriteFullPower("Random Range", RandomBattlePower.WithAmount(BattlePowerOptions.ReadBattler(Records.SelectedIndex), PowerRange.SelectedIndex));
                else RomDocument.Current.Write(Source("Random Range"), BattlePower.Field.Address, HexConvert.WriteNumber(RandomBattlePower.WithAmount(BattlePower.StoredValue, PowerRange.SelectedIndex), BattlePower.Length, Endian.Little));
                FieldHost.Reload(BattlePower);
            };
            FullPower.ValueEntered += (s, e) => WriteFullPower("Battle Power", FullPower.Value + RandomBattlePower.AmountOf(BattlePowerOptions.ReadBattler(Records.SelectedIndex)));
            Records.RecordLoaded += (s, e) => ShowPower();
            RomDocument.Current.Changed += (s, e) => { if (IsVisible && GameOption.BigPower.IsOn) Dispatcher.BeginInvoke(new Action(ShowPower)); };
            Skills.Unlocked += slot => _unlocked.Add(Tuple.Create(Records.SelectedIndex, slot));
            Skills.Entering += (s, e) => e.Cancel = !ConfirmSkill(e.Row, (int)e.Value);
            RomDocument.Current.Reset += (s, e) => _unlocked.Clear();
            TurnProfile.ItemsSource = _actions.TurnProfiles;
            SelectorProfile.ItemsSource = BattlerActions.SelectorProfiles;
            StrategyField.ToolTip = $"Which cards this battler gets when the game draws them: more low or more high attack values.\nSkills which change with the card, such as {BattlerActions.NameSelector(0x39)} (number 39 in the list of skills), have more or fewer attacks because of that.";
            HideSprite.Click += (s, e) =>
            {
                try { HiddenSprites.Set(Source("No Sprite in Battle"), Records.SelectedIndex, HideSprite.IsChecked == true); }
                catch (InvalidOperationException ex) { Dialog.Error(this, "This was not changed", ex.Message); }
                ShowHidden();
            };
            Records.RecordLoaded += (s, e) => ShowHidden();
            HideInfo.Click += (s, e) =>
            {
                try { EnemyInfo.SetHidden(Source("Hides the Enemy Info"), Records.SelectedIndex, HideInfo.IsChecked == true); }
                catch (InvalidOperationException ex) { Dialog.Error(this, "This was not changed", ex.Message); }
                ShowInfo();
            };
            Records.RecordLoaded += (s, e) => ShowInfo();
            void AddTrait(NumberBox box, string name, Refusals.Trait trait) => box.ValueEntered += (s, e) =>
            {
                try { Refusals.Write(Source(name), trait, Records.SelectedIndex, (int)box.Value); }
                catch (InvalidOperationException ex) { Dialog.Error(this, "This was not changed", ex.Message); }
                catch (OperationCanceledException) { }
                ShowRefusal();
            };
            AddTrait(Refusal, "Refuses to Fight", Refusals.Trait.Refuses);
            AddTrait(AttacksFirst, "Attacks First", Refusals.Trait.AttacksFirst);
            AddTrait(StopsFleeing, "Stops Fleeing Enemies", Refusals.Trait.StopsFleeing);
            Records.RecordLoaded += (s, e) => ShowRefusal();
            Flight1.ItemsSource = Flight2.ItemsSource = BattlerFlight.Reasons.Select(r => r.Name).ToList();
            void AddReason(ComboBox box, bool second) => box.SelectionChanged += (s, e) =>
            {
                if (_loading || box.SelectedIndex < 0 || Records.SelectedIndex < 0) return;
                try { BattlerFlight.Write(Source("Runs Away"), Records.SelectedIndex, second, box.SelectedIndex); }
                catch (InvalidOperationException ex) { Dialog.Error(this, "This was not changed", ex.Message); }
                ShowFlight();
            };
            AddReason(Flight1, false);
            AddReason(Flight2, true);
            Records.RecordLoaded += (s, e) => ShowFlight();
            FlyerPreview.DrawItem = item => ListPictures.DrawFlyer(item.Index, FlyerPalette.SelectedItem is ChoiceItem palette && palette.List != null ? palette.Index : item.Index);
            FlyerPalette.SelectionChanged += (s, e) =>
            {
                if (_loading || !(FlyerPalette.SelectedItem is ChoiceItem palette) || Records.SelectedIndex < 0) return;
                try { FlyerPalettes.Write(Source("Flyer Palette"), Records.SelectedIndex, palette.List == null ? FlyerPalettes.Usual : palette.Index); }
                catch (InvalidOperationException ex) { Dialog.Error(this, "This was not changed", ex.Message); }
                catch (OperationCanceledException) { }
                ShowFlyerPalette();
            };
            FlyerSpritePalette.SelectionChanged += (s, e) => ShowFlyerPalette();
            BabyPreview.DrawItem = item => Records.SelectedIndex == BabyGohan.Battler ? ListPictures.DrawBabyGohan(BabyGohan.Read()) : null;
            BabyPalette.SelectionChanged += (s, e) =>
            {
                if (_loading || !(BabyPalette.SelectedItem is ChoiceItem palette) || palette.List == null) return;
                ChangeBaby(() => BabyGohan.Write(Source("Baby Gohan Palette"), DefinitionCatalog.Get(palette.List).Items[palette.Index].Address ?? 0));
            };
            SeparateBaby.Click += (s, e) =>
            {
                bool isSeparate = BabyPalette.IsEnabled;
                _isBabyUnlocked = !isSeparate;
                ChangeBaby(() => { if (isSeparate && BabyGohan.Read() != BabyGohan.Usual) BabyGohan.Write(Source("Baby Gohan Palette"), BabyGohan.Usual); });
            };
            RomDocument.Current.Reset += (s, e) => _isBabyUnlocked = false;
            // The program can take the bank from the battle palette of Gohan. Baby Gohan keeps his palette when that one changes.
            RomDocument.Current.Editing += (s, change) =>
            {
                if (change.Source != BattlersPalette.Field || Records.SelectedIndex != BabyGohan.Battler || BabyGohan.Read() == _babyPalette) return;
                int before = _babyPalette;
                Dispatcher.BeginInvoke(new Action(() => ChangeBaby(() => BabyGohan.Write(Source("Baby Gohan Palette"), before))));
            };
            Records.RecordLoaded += (s, e) => ShowBabyPalette();
            IsVisibleChanged += (s, e) => { if (IsVisible) ShowBabyPalette(); };
            // The list of palettes is only up to date after the change.
            RomDocument.Current.Changed += (s, e) => Dispatcher.BeginInvoke(new Action(() => { if (IsVisible) ShowBabyPalette(); }));
            Records.RecordLoaded += (s, e) => ShowFlyerPalette();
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
            AddSkill.Click += (s, e) => ResizeSkills(1);
            RemoveSkill.Click += (s, e) => ResizeSkills(-1);
            Skills.Field.Loaded += (s, e) => ActionSummary.Text = _actions.Describe(Records.SelectedIndex);
        }

        private void ResizeSkills(int change)
        {
            if (!RomDocument.Current.IsOpen || Records.SelectedIndex < 0) return;
            int count = SkillSlots.Read(RomDocument.Current, Records.SelectedIndex).Count, most = GameTables.Find(NewBattler.List).Tables.Max(t => t.Contents?.Room ?? 0);
            if (count + change < 1 || count + change > most)
            {
                FieldHost.Report("Skills", change > 0 ? $"A battler has room for {most} skills." : "A battler needs at least one slot.");
                return;
            }
            // One of the tables of the battlers can only move after their names.
            try { NewBattler.ResizeSkills(Source("Skills"), Records.SelectedIndex, count + change); }
            catch (InvalidOperationException ex) { Dialog.Error(this, "This was not changed", ex.Message); }
            FieldHost.Reload(Records);
        }

        /// <summary>Some skills use the power and accuracy of the slots behind them.</summary>
        private HexRowNote DescribeSlot(int number)
        {
            var slots = SkillSlots.Read(RomDocument.Current, Records.SelectedIndex);
            if (number >= slots.Count || !(SkillSlots.FindOwner(slots, number) is var owner) || owner == null) return null;
            string name = SkillSlots.NameSkill(owner.Item1.Skill), when = owner.Item2.WhenInText;
            string slot = $"slot {owner.Item1.Number + 1}";
            var note = new HexRowNote
            {
                LinkHint = $"Edit “{name}” in {slot}, which this power and accuracy belong to",
                OpenLink = () => SkillsPage.Open(owner.Item1.Skill, slots[number].StrengthOffset)
            };
            if (slots[number].Skill != SkillSlot.None)
            {
                note.Text = $"Same power and accuracy as {slot} with {when}";
                return note;
            }
            note.Text = $"Power and accuracy of {slot} with {when}";
            note.IsLocked = !_unlocked.Contains(Tuple.Create(Records.SelectedIndex, number));
            note.UnlockHint = $"{name} in {slot} reads its power and accuracy for {when} from this slot.\n\n"
                + "If you unlock it, you can add another skill here. Both then share the same power and accuracy, so changing one also changes the other.";
            return note;
        }

        private bool ConfirmSkill(int number, int skill)
        {
            var slots = SkillSlots.Read(RomDocument.Current, Records.SelectedIndex);
            var cases = SkillSlots.FindCases(skill);
            if (cases == null || number >= slots.Count) return true;
            string name = SkillSlots.NameSkill(skill);
            if (number + cases.Count > slots.Count)
                return Dialog.Confirm(this, $"{name} needs more slots", $"It uses the power and accuracy of the next {cases.Count - 1} slot(s) as well, but there are not enough behind this one. "
                    + "The game would read other data for them, so the damage of its stronger versions is not predictable.", "Use it anyway");
            var others = slots.Skip(number + 1).Take(cases.Count - 1).Where(s => s.Skill != SkillSlot.None && s.Skill != skill).ToList();
            return others.Count == 0 || Dialog.Confirm(this, "Share the power?", $"{name} also uses the power and accuracy of the next {cases.Count - 1} slot(s). "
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

        private bool _isBabyUnlocked;
        private int _babyPalette;

        private void ChangeBaby(Action change)
        {
            try { change(); }
            catch (InvalidOperationException ex) { Dialog.Error(this, "This was not changed", ex.Message); }
            catch (OperationCanceledException) { }
            ShowBabyPalette();
        }

        private void ShowBabyPalette()
        {
            bool isGohan = RomDocument.Current.IsOpen && Records.SelectedIndex == BabyGohan.Battler;
            BabyPreview.Visibility = BabyPalettePanel.Visibility = isGohan ? Visibility.Visible : Visibility.Collapsed;
            if (!isGohan) return;
            bool loading = _loading;
            _loading = true;
            const string list = "PaletteEditor.Battlers";
            var choices = DefinitionCatalog.Get(list).Items.Where(i => i.Address != null).Select(i => new ChoiceItem(GameAddress.FromOffset(i.Address.Value), i.Name, 6) { List = list, Index = i.Index }).ToList();
            int address = _babyPalette = BabyGohan.Read();
            bool isSeparate = _isBabyUnlocked || address != BabyGohan.Usual;
            var choice = choices.FirstOrDefault(c => c.Key == GameAddress.FromOffset(address));
            if (choice == null) choices.Insert(0, choice = new ChoiceItem(GameAddress.FromOffset(address), "(not in the list)", 6));
            BabyPalette.ItemsSource = choices;
            BabyPalette.SelectedItem = choice;
            BabyPalette.IsEnabled = isSeparate;
            BabyPreview.Refresh();
            SeparateBaby.Content = isSeparate ? "Use the palette of SS Gohan again" : "Separate from SS Gohan";
            SeparateBaby.ToolTip = isSeparate ? "Baby Gohan has the same colors as SS Gohan then, like in the original game."
                : "Lets you choose another palette for Baby Gohan. Nothing else changes, and no palette is added. Only a palette in another bank than the battle palette of Gohan needs a short routine.";
            _loading = loading;
        }

        private void ShowFlyerPalette()
        {
            bool loading = _loading;
            _loading = true;
            const string list = "PaletteEditor.Flyers";
            var choices = new List<ChoiceItem> { new ChoiceItem(FlyerPalettes.Usual, "The colors of the sprite", 2) };
            choices.AddRange(DefinitionCatalog.Get(list).Items.Select(i => new ChoiceItem(i.Index, i.Name, 2) { List = list, Index = i.Index }));
            int number = FlyerPalettes.Read(Records.SelectedIndex);
            FlyerPalette.ItemsSource = choices;
            FlyerPalette.SelectedItem = choices.FirstOrDefault(c => c.Key == number);
            FlyerPalette.IsEnabled = RomDocument.Current.IsOpen && FlyerSpritePalette.SelectedItem is ChoiceItem flyer && flyer.List != null;
            FlyerPreview.Refresh();
            _loading = loading;
        }

        private void ShowInfo()
        {
            HideInfo.IsEnabled = EnemyInfo.CanChange && Records.SelectedIndex >= 0;
            HideInfo.IsChecked = EnemyInfo.IsHidden(Records.SelectedIndex);
        }

        private const int Dende = 0x61;

        private void ShowRefusal()
        {
            int battler = Records.SelectedIndex;
            Refusal.Value = Refusals.Read(Refusals.Trait.Refuses, battler);
            AttacksFirst.Value = Refusals.Read(Refusals.Trait.AttacksFirst, battler);
            StopsFleeing.Value = Refusals.Read(Refusals.Trait.StopsFleeing, battler);
            bool isOpen = RomDocument.Current.IsOpen && battler >= 0;
            // The game shows him standing while he refuses, and flying when he goes after an enemy.
            bool hasPictures = isOpen && battler != Dende && !BattlerForms.IsApe(RomDocument.Current, battler);
            Refusal.IsEnabled = StopsFleeing.IsEnabled = hasPictures;
            AttacksFirst.IsEnabled = isOpen;
            int refuses = Refusals.ReadOriginal(Refusals.Trait.Refuses, battler), first = Refusals.ReadOriginal(Refusals.Trait.AttacksFirst, battler), stops = Refusals.ReadOriginal(Refusals.Trait.StopsFleeing, battler);
            RefusalHint.Text = isOpen && !hasPictures ? "This battler cannot refuse or stop fleeing enemies, because the game has no pictures of him for that."
                : refuses + first + stops > 0 ? $"In the original game: {refuses} %, {first} % and {stops} %." : "";
            RefusalHint.Visibility = RefusalHint.Text != "" ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ShowFlight()
        {
            bool loading = _loading;
            _loading = true;
            var rom = RomDocument.Current;
            int battler = Records.SelectedIndex;
            bool isOpen = rom.IsOpen && battler >= 0, isFixed = rom.IsOpen && GameOption.FlightReasons.IsOn(rom.Data, rom.HeaderSize);
            Flight1.SelectedIndex = BattlerFlight.Read(battler, false);
            Flight2.SelectedIndex = BattlerFlight.Read(battler, true);
            Flight1.IsEnabled = Flight2.IsEnabled = isOpen;
            BattlerFlight.Reason first = BattlerFlight.Reasons[Flight1.SelectedIndex], second = BattlerFlight.Reasons[Flight2.SelectedIndex];
            string text = first.Chance + second.Chance == 0 ? "" : first == second ? $"As soon as this is true, he runs in {first.Chance} % of his turns."
                : $"As soon as it is true, he runs in {string.Join(" or ", new[] { first, second }.Where(r => r.Chance > 0).Select(r => $"{r.Chance / 2.0:0.#} % of his turns (“{r.Name}”)"))}.";
            if (!isFixed && (first.IsBroken || second.IsBroken)) text += " The original game has mistakes in the reasons with HP, KI and somebody stronger, so they only work properly with “Fix the reasons to run away during a battle” on Database: Global, tab Battles.";
            FlightHint.Text = text.Trim();
            FlightHint.Visibility = text != "" ? Visibility.Visible : Visibility.Collapsed;
            _loading = loading;
        }

        private void ShowHidden()
        {
            int battler = Records.SelectedIndex;
            bool isHidden = HiddenSprites.IsHidden(battler);
            HideSprite.IsChecked = isHidden;
            HideSprite.IsEnabled = RomDocument.Current.IsOpen && battler >= 0;
            HideHint.Visibility = HiddenSprites.IsForTraining(battler) ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>With the option for a higher limit, the battle power has a fourth byte in another place.</summary>
        private void WriteFullPower(string name, long power)
        {
            if (_loading || Records.SelectedIndex < 0) return;
            BattlePowerOptions.WriteBattler(Source(name), Records.SelectedIndex, power);
            FieldHost.Reload(BattlePower);
            ShowPower();
        }

        private void ShowPower()
        {
            bool loading = _loading;
            _loading = true;
            bool isBig = GameOption.BigPower.IsOn && Records.SelectedIndex >= 0;
            long power = isBig ? BattlePowerOptions.ReadBattler(Records.SelectedIndex) : BattlePower.StoredValue;
            ((UIElement)BattlePower.Parent).Visibility = isBig ? Visibility.Collapsed : Visibility.Visible;
            FullPowerField.Visibility = isBig ? Visibility.Visible : Visibility.Collapsed;
            FullPower.Maximum = BattlePowerOptions.Highest - BattlePowerOptions.Highest % RandomBattlePower.Step;
            FullPower.Value = power - power % RandomBattlePower.Step;
            PowerRange.IsEnabled = BattlePower.IsAvailable;
            var amounts = RandomBattlePower.ReadAmounts();
            PowerRange.ItemsSource = amounts.Select(a => a == 0 ? "None" : $"± {a:N0}").ToList();
            PowerRange.SelectedIndex = BattlePower.IsAvailable ? RandomBattlePower.AmountOf(power) : -1;
            bool isWrong = false;
            PowerHint.Text = BattlePower.IsAvailable ? RandomBattlePower.Describe(power, amounts, out isWrong) : "";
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
