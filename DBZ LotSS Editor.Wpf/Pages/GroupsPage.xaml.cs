using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor.Pages
{
    public partial class GroupsPage : UserControl
    {
        public GroupsPage()
        {
            InitializeComponent();
            MusicChoice.Attach(Music, Records, true);
            Records.RecordLoaded += (s, e) => ShowFlight();
            // Never is what most people want who turn it on.
            HasFlight.Click += (s, e) => ChangeFlight(source => GroupFlight.Write(source, Records.SelectedIndex, HasFlight.IsChecked == true ? 0 : (int?)null));
            Flight.ValueEntered += (s, e) => ChangeFlight(source => GroupFlight.Write(source, Records.SelectedIndex, (int)Flight.Value));
            FlightForAll.Click += (s, e) => AskForAll();
            foreach (var chance in DropChances)
            {
                chance.ItemsSource = GroupDrops.ChanceNames.ToList();
                chance.SelectionChanged += (s, e) =>
                {
                    int item = Array.IndexOf(DropChances, chance);
                    if (!_isLoading && chance.SelectedIndex >= 0) GroupDrops.WriteChance(new ChangeSource($"Groups - {Records.RecordName} - Chance of item {item + 1}", "Groups"), Records.SelectedIndex, item, chance.SelectedIndex);
                };
            }
            Records.RecordLoaded += (s, e) => ShowDrops();
            RomDocument.Current.Changed += (s, e) => { if (IsVisible) DescribeDrops(); };
            IsVisibleChanged += (s, e) => { if (IsVisible) ShowDrops(); };
            SpecialDrop.SelectionChanged += (s, e) => { if (!_isLoading && SpecialDrop.SelectedItem is ChoiceItem item) WriteSpecial((int)item.Key); };
        }

        private ComboBox[] DropChances => new[] { DropChance1, DropChance2 };
        private bool _isLoading;
        private List<ChoiceItem> _items = new List<ChoiceItem>();

        /// <summary>Two groups have one more item, which is a number in the program.</summary>
        private string SpecialItem
        {
            get
            {
                var rom = RomDocument.Current;
                if (!rom.IsOpen) return null;
                foreach (string name in new[] { "LastChance", "Extra" })
                    if (rom.Data[rom.HeaderSize + GameLayout.Get($"Groups.{name}Group")] == Records.SelectedIndex) return name;
                return null;
            }
        }

        private void ShowDrops()
        {
            _items = Choices.Create("Items", AddressFormat.Index, 2, null).ToList();
            string special = SpecialItem;
            SpecialDropField.Visibility = special == null ? Visibility.Collapsed : Visibility.Visible;
            if (special != null)
            {
                _isLoading = true;
                SpecialDropField.Header = special == "Extra" ? "Item 3 (always)" : "Item when nothing else is found";
                SpecialDropField.ToolTip = special == "Extra" ? "The original game always gives this one after a battle against this group, besides the others." : "The original game always gives this one after a battle against this group when none of the others is found.";
                SpecialDrop.ItemsSource = _items;
                int item = RomDocument.Current.Data[RomDocument.Current.HeaderSize + GameLayout.Get($"Groups.{special}Item")];
                SpecialDrop.SelectedItem = _items.FirstOrDefault(i => i.Key == item);
                _isLoading = false;
            }
            DescribeDrops();
        }

        private void DescribeDrops()
        {
            _isLoading = true;
            for (int i = 0; i < DropChances.Length; i++) DropChances[i].SelectedIndex = GroupDrops.ReadChance(Records.SelectedIndex, i);
            _isLoading = false;
            DropHint.Text = (GroupDrops.Describe(Records.SelectedIndex, item => _items.FirstOrDefault(i => i.Key == item)?.Name ?? $"item {item:X2}")
            + (SpecialItem == "LastChance" ? " In the battles with nothing, it gets the item above instead." : SpecialItem == "Extra" ? " Item 3 is there every time as well." : "") + " A party which has 24 items already finds nothing.").Trim();
        }

        private void WriteSpecial(int item)
        {
            var work = new RomWorkspace();
            work.Write(GameLayout.Get($"Groups.{SpecialItem}Item"), new[] { (byte)item });
            work.Commit(new ChangeSource($"Groups - {Records.RecordName} - Item", "Groups"));
        }

        private void ShowFlight()
        {
            int? chance = RomDocument.Current.IsOpen ? GroupFlight.Read(Records.SelectedIndex) : null;
            HasFlight.IsChecked = chance != null;
            Flight.IsEnabled = chance != null;
            Flight.Value = chance ?? 0;
            FlightForAll.Content = chance == null ? "Original for all groups…" : "Use for all groups…";
            FlightForAll.ToolTip = chance == null ? "Takes the own chance away from every group" : "Gives every group the chance of this one";
            FlightForAll.Visibility = chance != null || GameOption.EnemyFlight.IsOn ? Visibility.Visible : Visibility.Collapsed;
            FlightHint.Text = (chance == null && GroupFlight.ReadUsual(GroupFlight.Strength.Weaker) >= 0 ? $"The game decides how often this group runs away: {GroupFlight.ReadUsual(GroupFlight.Strength.Weaker)} % when your party is weaker, {GroupFlight.ReadUsual(GroupFlight.Strength.Stronger)} % when it is stronger, and {GroupFlight.ReadUsual(GroupFlight.Strength.Twice)} % when it is at least twice as strong. You can change this under Global, on the tab Battles. " : "")
                + "Groups never run away in battles which the story or the debug menu starts. To see it, meet them on a map.";
        }

        private void ChangeFlight(Action<IChangeSource> change)
        {
            try { change(new ChangeSource($"Groups - {Records.RecordName} - Runs Away", "Groups")); }
            catch (InvalidOperationException ex) { Dialog.Error(this, "This was not changed", ex.Message); }
            ShowFlight();
        }

        private void AskForAll()
        {
            int? chance = GroupFlight.Read(Records.SelectedIndex);
            string text = chance == null ? "The game decides for every group how often it runs away, like in the original. The own chances of all groups are gone then."
                : $"Every group runs away in {chance} % of the battles which the story does not start. The own chances of all other groups are replaced.";
            if (Dialog.Confirm(this, "Change all groups?", text + " You can undo this.", "Change all")) ChangeFlight(source => GroupFlight.WriteAll(source, chance));
        }
    }
}
