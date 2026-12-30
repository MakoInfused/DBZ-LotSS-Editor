using System;
using System.Linq;
using System.Windows.Controls;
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
                else if (ExpandedStorage.IsEnabled(rom) && ExpandedStorage.IsUsed(rom))
                    e.Cancel = !Dialog.Confirm(this, "Remove the expanded storage?",
                        "There is data in it, for example graphics which were moved there. It will be cut off, and whatever uses it will be broken in the game.", "Remove");
            };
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
                if (expand ? rom.Length < size : rom.Length == rom.HeaderSize + ExpandedStorage.ExpandedSize) change.AlsoResize(size);
                // The mark of the editor, and an empty table for what will be moved.
                if (isNew) change.AlsoWrite(rom.HeaderSize + AddressBook.Layout.Header, AddressBook.EmptyTable);
            }
            else if (change.Source == Character1.Field || change.Source == Character2.Field)
            {
                int count = new[] { "Global.Party1", "Global.Party2" }.Count(name => rom.Data[rom.HeaderSize + GameLayout.Get(name)] != NoCharacter);
                change.AlsoWrite(rom.HeaderSize + GameLayout.Get("Global.PartySize"), new[] { (byte)count });
            }
        }
    }
}
