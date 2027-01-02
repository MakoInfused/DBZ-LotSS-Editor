using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor.Pages
{
    public partial class GlobalPage : UserControl
    {
        private const byte NoCharacter = 0xFF;

        public GlobalPage()
        {
            InitializeComponent();
            // The page lives as long as the program, so there is no need to unsubscribe.
            RomDocument.Current.Editing += OnEditing;
            RomDocument.Current.Changed += (s, e) => { if (IsVisible) ShowItemCommands(); };
            Loaded += (s, e) => ShowItemCommands();
            ItemCommands.Click += (s, e) => SwitchItemCommands();
            foreach (var place in MusicChoice.Places) AddSong(place);
            AddOptions();
            ExpandStorage.Changing += (s, e) =>
            {
                var rom = RomDocument.Current;
                if (ExpandedStorage.IsEnabled(rom) && SkillScripts.AreExpanded)
                {
                    e.Cancel = true;
                    Dialog.Message(this, "The expanded storage is needed", "The scripts of the skills were moved there, because they got longer. Without them, the game would stop in every battle. "
                        + "To go back, undo the changes to the scripts, or use a copy of the ROM from before.");
                }
                else if (ItemScripts.IsEnabled)
                {
                    e.Cancel = true;
                    Dialog.Message(this, "The expanded storage is needed", "Item commands are turned on, and their routine is there. Turn them off first.");
                }
                else if (ExpandedStorage.IsEnabled(rom) && AddressBook.Shrink(rom.Data, rom.HeaderSize) == null)
                {
                    e.Cancel = true;
                    Dialog.Message(this, "The expanded storage is needed", "Some things which were added are in the original part of the ROM, and there is no free place left for the table which says where they are.");
                }
                else if (ExpandedStorage.IsEnabled(rom) && ExpandedStorage.IsUsed(rom))
                    e.Cancel = !Dialog.Confirm(this, "Remove the expanded storage?",
                        "There is data in it, for example graphics which were moved there. It will be cut off, and whatever uses it will be broken in the game.", "Remove");
            };
        }

        private bool _isShowing;
        private readonly List<Action> _showOptions = new List<Action>();

        /// <summary>The options which add a routine to the game. The other switches only change some bytes.</summary>
        private void AddOptions()
        {
            var debug = GameOption.DebugMenu;
            AddOption(DebugMenu, debug, DebugButtonsField);
            AddChoice(DebugButtons, debug, debug.Choices);
            UpdateDebugMenu.Click += (s, e) => Change("Debug menu", source => debug.Write(source, debug.Data));
            _showOptions.Add(() => UpdateDebugMenu.Visibility = debug.IsOld ? Visibility.Visible : Visibility.Collapsed);
            AddOption(DamageFormula, GameOption.Damage, DamageFields);
            AddChoice(DamagePower, GameOption.Damage, new[]
            {
                CreateChoice("In full, like in the original game", 0), CreateChoice("Less: only the square root", 1), CreateChoice("Not at all", 2)
            });
            AddNumber(DamagePercent, GameOption.Damage, 1, 2);
            AddNumber(DamageRandom, GameOption.Damage, 3, 1);
            AddTexts(debug);
            AddBattlePower();
            AddMenuGraphics();
            AddNarrowTexts();
            AddOption(ScouterParty, GameOption.ScouterParty);
            AddOption(EncounterTrick, GameOption.EncounterTrick);
            AddOption(EncounterPause, GameOption.EncounterPause, EncounterPauseField);
            AddNumber(EncounterPauseCount, GameOption.EncounterPause, 0, 1);
            AddMembers();
            FlightReasons.Click += (s, e) => Change("Reasons to run away", source =>
            {
                var work = new RomWorkspace();
                GameOption.FlightReasons.Set(work, FlightReasons.IsChecked == true);
                work.Commit(source);
            });
            _showOptions.Add(() =>
            {
                var rom = RomDocument.Current;
                FlightReasons.IsEnabled = rom.IsOpen;
                FlightReasons.IsChecked = rom.IsOpen && GameOption.FlightReasons.IsOn(rom.Data, rom.HeaderSize);
            });
            foreach (var flight in new[] { (Box: FlightWeaker, Party: GroupFlight.Strength.Weaker), (Box: FlightStronger, Party: GroupFlight.Strength.Stronger), (Box: FlightTwice, Party: GroupFlight.Strength.Twice) })
            {
                flight.Box.ValueEntered += (s, e) => Change("Enemies who run away", source => GroupFlight.WriteUsual(source, flight.Party, (int)flight.Box.Value));
                _showOptions.Add(() =>
                {
                    int chance = GroupFlight.ReadUsual(flight.Party);
                    flight.Box.IsEnabled = chance >= 0;
                    flight.Box.Value = Math.Max(0, chance);
                });
            }
            foreach (var escape in new[] { (Box: EscapeWeaker, Party: PartyEscape.Strength.Weaker), (Box: EscapeStronger, Party: PartyEscape.Strength.Stronger), (Box: EscapeTwice, Party: PartyEscape.Strength.Twice), (Box: EscapeFourTimes, Party: PartyEscape.Strength.FourTimes) })
            {
                escape.Box.ValueEntered += (s, e) => Change("Party runs away", source => PartyEscape.Write(source, escape.Party, (int)escape.Box.Value));
                _showOptions.Add(() =>
                {
                    int chance = PartyEscape.Read(escape.Party);
                    escape.Box.IsEnabled = chance >= 0;
                    escape.Box.Value = Math.Max(0, chance);
                });
            }
            _showOptions.Add(() =>
            {
                string attacker = "battle power of the attacker", target = "battle power of the target";
                switch (GameOption.Damage.IsOn ? GameOption.Damage.Read(0, 1) : 0)
                {
                    case 1: attacker = "root of the " + attacker; target = "root of the " + target; break;
                    case 2: attacker = target = null; break;
                }
                string Card(HexNumberBox box, string name) => box.StoredValue == 0 ? name : $"({name} + {box.StoredValue})";
                DamageText.Text = $"Damage = {(attacker == null ? "" : attacker + " × ")}{Card(AttackCard, "attack card")} × skill power × 160 ÷ ({(target == null ? "" : target + " × ")}{Card(DefenseCard, "defense card")} × Defense). "
                    + "Z counts as 10. Counterattacks do half of that.";
                EncounterSeconds.Text = EncounterTime.IsAvailable ? $"= {(EncounterTime.StoredValue + 1) / 30.0:0.0} seconds" : "";
            });
            Loaded += (s, e) => ShowOptions();
            RomDocument.Current.Changed += (s, e) => { if (IsVisible) Dispatcher.BeginInvoke(new Action(ShowOptions)); };
            RomDocument.Current.Reset += (s, e) => { if (IsVisible) Dispatcher.BeginInvoke(new Action(ShowOptions)); };
        }

        /// <summary>Fields for the words which a routine shows. They belong to the ROM, so that a translation stays in it.</summary>
        private void AddTexts(GameOption option)
        {
            _showOptions.Add(() => DebugTexts.Visibility = option.IsOn ? Visibility.Visible : Visibility.Collapsed);
            foreach (var text in option.Texts ?? new List<GameOption.Text>())
            {
                var box = new TextBox();
                DebugTextFields.Children.Add(new HexField { Header = text.Name, ToolTip = $"Up to {text.Length} characters", Width = text.Length > 10 ? 300 : 110, Content = box });
                AddText(box, text.Length, () => option.Data.Skip(text.Offset).Take(text.Length).ToArray(), (source, bytes) => option.Write(source, text.Offset, bytes));
            }
        }

        private static byte Blank => (byte)GameLayout.Get("Messages.BlankTile");

        /// <summary>A field for characters of the font, which has the bytes of the ROM and not the text itself.</summary>
        private void AddText(TextBox box, int length, Func<byte[]> read, Action<IChangeSource, byte[]> write)
        {
            string shown = null;
            void Enter()
            {
                if (_isShowing || box.Text == shown) return;
                Change(NameOf(box), source =>
                {
                    byte[] bytes;
                    try { bytes = TextTable.Current.Encode(box.Text); }
                    catch (Exception ex) when (ex is FormatException || ex is ArgumentException) { throw new InvalidOperationException(ex.Message); }
                    if (bytes.Length > length) throw new InvalidOperationException($"There is only room for {length} characters, and this has {bytes.Length}.");
                    write(source, bytes.Concat(Enumerable.Repeat(Blank, length - bytes.Length)).ToArray());
                });
            }
            box.LostKeyboardFocus += (s, e) => Enter();
            box.KeyDown += (s, e) => { if (e.Key == Key.Enter) Enter(); };
            _showOptions.Add(() =>
            {
                // Not read().Reverse(): newer compilers take the method for spans then, which returns nothing.
                var bytes = Enumerable.Reverse(read()).SkipWhile(b => b == Blank).Reverse().ToArray();
                box.Text = shown = TextTable.Current.Decode(bytes);
                box.IsEnabled = RomDocument.Current.IsOpen;
            });
        }

        /// <summary>The limit of the battle power and how it is shown. They depend on each other, see <see cref="BattlePowerOptions"/>.</summary>
        private void AddBattlePower()
        {
            void Edit(string name, Action<BattlePowerOptions> edit) => Change(name, source =>
            {
                var options = BattlePowerOptions.Read();
                edit(options);
                options.Write(source);
            });
            PowerUnlock.Click += (s, e) => Edit("Item and Training Limit", o => o.IsUnlocked = PowerUnlock.IsChecked == true);
            BigPower.Click += (s, e) => Edit("Higher Limit", o => o.Limit = BigPower.IsChecked == true ? PowerLimit.Value : (long?)null);
            PowerLimit.ValueEntered += (s, e) => Edit("Highest Battle Power", o => o.Limit = PowerLimit.Value);
            NarrowPower.Click += (s, e) => Edit("Narrow Digits", o => o.IsNarrow = NarrowPower.IsChecked == true);
            ShortPower.Click += (s, e) => Edit("Millions", o => o.MillionsFrom = ShortPower.IsChecked == true ? o.LastMillionsFrom : (long?)null);
            ShortPowerFrom.ValueEntered += (s, e) => Edit("Millions", o => o.MillionsFrom = ShortPowerFrom.Value);
            ShortPowerDigits.ItemsSource = new[] { "None", "One", "Two" };
            ShortPowerDigits.SelectionChanged += (s, e) => { if (ShortPowerDigits.SelectedIndex >= 0) Edit("Millions", o => o.Decimals = ShortPowerDigits.SelectedIndex); };
            AddText(ShortPowerLetter, 1, () => new[] { BattlePowerOptions.Read().MillionsLetter }, (source, bytes) =>
            {
                var options = BattlePowerOptions.Read();
                options.MillionsLetter = bytes[0];
                options.Write(source);
            });
            _showOptions.Add(() =>
            {
                var options = BattlePowerOptions.Read();
                PowerUnlock.IsChecked = options.IsUnlocked;
                PowerUnlock.IsEnabled = BigPower.IsEnabled = ShortPower.IsEnabled = RomDocument.Current.IsOpen;
                BigPower.IsChecked = options.Limit != null;
                PowerLimit.Value = options.Limit ?? HexConvert.ReadNumber(HexConvert.FromHexString(GameOption.BigPower.Default).Take(4).ToArray(), Endian.Little);
                PowerLimitField.Visibility = options.Limit != null ? Visibility.Visible : Visibility.Collapsed;
                NarrowPower.IsChecked = options.IsNarrow;
                ShortPower.IsChecked = options.MillionsFrom != null;
                ShortPowerFields.Visibility = GameOption.PowerNumbers.IsOn ? Visibility.Visible : Visibility.Collapsed;
                ShortPowerFrom.IsEnabled = options.MillionsFrom != null;
                ShortPowerFrom.Value = options.LastMillionsFrom;
                ShortPowerDigits.SelectedIndex = options.Decimals;
                PowerExample.Text = !GameOption.PowerNumbers.IsOn ? options.IsUnlocked ? "The game only shows 7 digits, so 12,345,678 looks like 2,345,678. “Show millions” changes that, and so do narrow digits on the tab Menus." : "" : $"Numbers with more than {(options.IsNarrow ? 9 : 7)} digits are always shown in millions, because there is no room for them.";
            });
        }

        /// <summary>The system sprites which the game uses, see <see cref="SystemGraphics"/>.</summary>
        private void AddMenuGraphics()
        {
            MenuGraphics.SelectionChanged += (s, e) =>
            {
                if (_isShowing || !(MenuGraphics.SelectedItem is ChoiceItem choice) || choice.Index == SystemGraphics.Selected?.Index) return;
                Change("Menu Graphics", source => SystemGraphics.Set(source, DefinitionCatalog.Find(SystemGraphics.List).Items[choice.Index]));
            };
            _showOptions.Add(() =>
            {
                var rom = RomDocument.Current;
                var selected = SystemGraphics.Selected;
                var choices = SystemGraphics.Items.Select(i => new ChoiceItem(i.Index, i.Name, 2) { List = SystemGraphics.List, Index = i.Index }).ToList();
                MenuGraphics.ItemsSource = choices;
                MenuGraphics.SelectedItem = choices.FirstOrDefault(c => c.Index == selected?.Index);
                MenuGraphics.IsFixed = !SystemGraphics.CanChoose;
                MenuPicture.Source = SystemGraphics.Draw();
                bool hasRoom = SystemGraphics.HasRoomForLetters;
                NarrowCard.IsEnabled = rom.IsOpen && hasRoom;
                NarrowPower.IsEnabled = rom.IsOpen && hasRoom;
                MenuGraphicsHint.Text = !rom.IsOpen ? "" : !SystemGraphics.CanChoose ? "This ROM only has one set of menu graphics. Another one can be chosen in ROMs with the English translation, which has its own next to the original ones."
                    : hasRoom ? "The texts of the ROM do not change with the graphics. The original graphics have Japanese characters for the same numbers, so they are only useful for Japanese texts."
                    : "These have Japanese characters where narrow letters and digits are drawn, so both are turned off below. Choose other graphics to use them.";
            });
        }

        /// <summary>Where letters have different widths, see <see cref="NarrowTexts"/>.</summary>
        private void AddNarrowTexts()
        {
            var boxes = new Dictionary<CheckBox, NarrowTextKinds>
            {
                { NarrowStats, NarrowTextKinds.Stats }, { NarrowMenus, NarrowTextKinds.Menus }, { NarrowDialogues, NarrowTextKinds.Dialogues },
                { NarrowBattles, NarrowTextKinds.Battles }, { NarrowDescriptions, NarrowTextKinds.Descriptions }, { NarrowStory, NarrowTextKinds.Story }
            };
            foreach (var box in boxes)
                box.Key.Click += (s, e) => Change($"Variable-Width Text: {box.Key.Content}", source =>
                    NarrowTexts.Write(source, box.Key.IsChecked == true ? NarrowTexts.Read() | box.Value : NarrowTexts.Read() & ~box.Value));
            _showOptions.Add(() =>
            {
                var kinds = NarrowTexts.Read();
                foreach (var box in boxes)
                {
                    box.Key.IsEnabled = RomDocument.Current.IsOpen;
                    box.Key.IsChecked = (kinds & box.Value) != 0;
                }
            });
        }

        private static GameOption.Choice CreateChoice(string name, byte value) => new GameOption.Choice { Name = name, Value = value.ToString("X2") };

        private void ShowOptions()
        {
            _isShowing = true;
            foreach (var show in _showOptions) show();
            _isShowing = false;
        }

        /// <summary>Runs a change of the user, and shows what is in the ROM afterwards.</summary>
        private void Change(string name, Action<IChangeSource> change)
        {
            if (_isShowing) return;
            try { change(new ChangeSource(name, "Global")); }
            // The user did not want to choose a place for the routine.
            catch (NoPlaceException) { }
            catch (InvalidOperationException ex) { Dialog.Error(this, "This change is not possible", ex.Message); }
            ShowOptions();
        }

        private static string NameOf(FrameworkElement box) => (box.Parent as HexField)?.Header?.ToString() ?? "Setting";

        /// <param name="settings">Only shown while the option is on.</param>
        private void AddOption(CheckBox box, GameOption option, FrameworkElement settings = null)
        {
            box.Click += (s, e) => Change(box.Content.ToString(), source => option.Set(source, box.IsChecked == true));
            _showOptions.Add(() =>
            {
                box.IsEnabled = RomDocument.Current.IsOpen;
                box.IsChecked = option.IsOn;
                if (settings != null) settings.Visibility = option.IsOn ? Visibility.Visible : Visibility.Collapsed;
            });
        }

        private void AddNumber(NumberBox box, GameOption option, int offset, int length)
        {
            box.ValueEntered += (s, e) => Change(NameOf(box), source => option.Write(source, offset, HexConvert.WriteNumber(box.Value, length, Endian.Little)));
            _showOptions.Add(() => box.Value = option.Read(offset, length));
        }

        private void AddChoice(ComboBox box, GameOption option, IReadOnlyList<GameOption.Choice> choices, int offset = 0)
        {
            box.ItemsSource = choices.Select(c => c.Name).ToList();
            box.SelectionChanged += (s, e) => { if (box.SelectedIndex >= 0) Change(NameOf(box), source => option.Write(source, offset, choices[box.SelectedIndex].Bytes)); };
            _showOptions.Add(() =>
            {
                var data = option.Data;
                box.SelectedIndex = choices.ToList().FindIndex(c => data.Skip(offset).Take(c.Bytes.Length).SequenceEqual(c.Bytes));
            });
        }

        /// <summary>The members of the party behind the first two, which the original game does not have room for.</summary>
        private void AddMembers()
        {
            var option = GameOption.StartingParty;
            int count = option.Routine.DataLength / 2;
            for (int i = 0; i < count; i++)
            {
                int row = i;
                var box = new ChoiceBox();
                var level = new NumberBox { Minimum = 1, Maximum = 48 };
                var panel = new WrapPanel
                {
                    Children =
                    {
                        new HexField { Header = $"Member {i + 3}", Width = 340, ToolTip = "Who is in the party when a new game starts", Content = box },
                        new HexField { Header = "Level", ToolTip = "The level of this character when a new game starts. See the remark below about high levels.", Content = level }
                    }
                };
                void Write() => Change($"Member {row + 3}", source =>
                {
                    var data = option.Data;
                    data[row * 2] = (byte)((box.SelectedItem as ChoiceItem)?.Key ?? NoCharacter);
                    data[row * 2 + 1] = (byte)level.Value;
                    // No gaps between them.
                    var members = Enumerable.Range(0, count).Where(m => data[m * 2] != NoCharacter).SelectMany(m => new[] { data[m * 2], data[m * 2 + 1] }).ToList();
                    while (members.Count < data.Length) members.AddRange(new byte[] { NoCharacter, 1 });
                    option.Write(source, members[0] == NoCharacter ? null : members.ToArray());
                });
                box.SelectionChanged += (s, e) => { if (!_isShowing) Write(); };
                level.ValueEntered += (s, e) => Write();
                MoreMembers.Children.Add(panel);
                _showOptions.Add(() =>
                {
                    var data = option.Data;
                    // There can be new ones.
                    var characters = Choices.Create("DataEditor.Characters", AddressFormat.Index, 2, NoCharacter);
                    box.ItemsSource = characters;
                    box.SelectedItem = characters.FirstOrDefault(c => c.Key == data[row * 2]);
                    level.Value = data[row * 2 + 1];
                    level.IsEnabled = data[row * 2] != NoCharacter;
                    box.IsEnabled = RomDocument.Current.IsOpen;
                    panel.Visibility = row == 0 || data[row * 2 - 2] != NoCharacter ? Visibility.Visible : Visibility.Collapsed;
                });
            }
            PartyHint.Text = $"Up to {count + 2} members. The original game only has room for two, so the others need a small routine. The story still decides who joins and leaves later.";
        }

        /// <summary>A field for the song of one kind of map or battle.</summary>
        private void AddSong(MusicChoice.Place place)
        {
            var box = new ChoiceBox();
            bool isLoading = false;
            void ShowSong()
            {
                if (isLoading) return;
                isLoading = true;
                var choices = MusicChoice.CreateChoices(place.IsBattle);
                var selected = MusicChoice.Select(choices, MusicChoice.Read(place), place.IsBattle);
                box.ItemsSource = choices;
                box.SelectedItem = selected;
                box.IsEnabled = RomDocument.Current.IsOpen;
                isLoading = false;
            }
            box.SelectionChanged += (s, e) =>
            {
                if (isLoading || !(box.SelectedItem is ChoiceItem item) || item.List == null) return;
                isLoading = true;
                try { MusicChoice.Set(new ChangeSource(place.Name, "Global - Music"), place, MusicChoice.ToNumber(item)); }
                finally { isLoading = false; }
            };
            box.IsVisibleChanged += (s, e) => { if (box.IsVisible) ShowSong(); };
            RomDocument.Current.Changed += (s, e) => { if (box.IsVisible) box.Dispatcher.BeginInvoke(new Action(ShowSong)); };
            RomDocument.Current.Reset += (s, e) => { if (box.IsVisible) ShowSong(); };
            AudioList.Find(false).Changed += (s, e) => { if (box.IsVisible) box.Dispatcher.BeginInvoke(new Action(ShowSong)); };
            Music.Children.Add(new HexField { Header = place.Name, Width = 360, ToolTip = place.IsBattle ? "One of the songs for battles" : "One of the songs for maps", Content = box });
        }

        private void ShowItemCommands()
        {
            ItemCommands.IsEnabled = RomDocument.Current.IsOpen && (ExpandedStorage.IsEnabled(RomDocument.Current) || ItemScripts.IsEnabled);
            ItemCommands.IsChecked = ItemScripts.IsEnabled;
        }

        private void SwitchItemCommands()
        {
            var source = new ChangeSource("Item commands", "Global");
            try
            {
                var converted = ItemScripts.ConvertedNames;
                if (!ItemScripts.IsEnabled) ItemScripts.Enable(source);
                else if (converted.Count == 0 || Dialog.Confirm(this, "Turn off item commands?",
                    $"These items get their original code back, and their commands are lost: {string.Join(", ", converted)}. You can undo this.", "Turn off")) ItemScripts.Disable(source);
            }
            catch (InvalidOperationException ex)
            {
                Dialog.Error(this, "This change is not possible", ex.Message);
            }
            ShowItemCommands();
        }

        private void OnEditing(object sender, RomChange change)
        {
            var rom = RomDocument.Current;
            if (change.Source == ExpandStorage.Field)
            {
                bool expand = ((SwitchField)ExpandStorage.Field).Value;
                // Never cut off a ROM which was larger to begin with.
                int size = rom.HeaderSize + (expand ? ExpandedStorage.ExpandedSize : ExpandedStorage.NormalSize);
                bool isNew = expand && rom.Length <= rom.HeaderSize + ExpandedStorage.NormalSize;
                var parts = isNew ? AddressBook.Expand(rom.Data, rom.HeaderSize) : expand ? null : AddressBook.Shrink(rom.Data, rom.HeaderSize);
                if (expand ? rom.Length < size : rom.Length == rom.HeaderSize + ExpandedStorage.ExpandedSize) change.AlsoResize(size);
                // The mark of the editor, and the table for what was and will be moved.
                foreach (var part in parts ?? new Dictionary<int, byte[]>()) change.AlsoWrite(rom.HeaderSize + part.Key, part.Value);
            }
            else if (change.Source == Character1.Field || change.Source == Character2.Field)
            {
                int count = new[] { "Global.Party1", "Global.Party2" }.Count(name => rom.Data[rom.HeaderSize + GameLayout.Get(name)] != NoCharacter);
                change.AlsoWrite(rom.HeaderSize + GameLayout.Get("Global.PartySize"), new[] { (byte)count });
            }
        }
    }
}
