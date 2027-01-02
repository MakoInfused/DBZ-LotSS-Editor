using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor.Pages
{
    public partial class ItemsPage : UserControl
    {
        private bool _loading;
        private static ItemsPage _page;

        /// <summary>Goes to a command in the script of an item.</summary>
        /// <param name="address">Where the command is in its bank.</param>
        public static void OpenCommand(int item, int address)
        {
            EditLink.Open("Items", item);
            _page?.Dispatcher.BeginInvoke(new Action(() =>
            {
                _page.Tabs.SelectedItem = _page.ScriptTab;
                _page.Script.ShowEntry(item, address);
            }), System.Windows.Threading.DispatcherPriority.Background);
        }

        public ItemsPage()
        {
            InitializeComponent();
            _page = this;
            ItemScripts.Connect(Script);
            ListPictures.ShowPortrait(PortraitPreview, PortraitPalette, PortraitSpriteIndex, Records);

            PortraitSpriteIndex.Click += (s, e) => NewItem.SetSecond(new ChangeSource("Index", $"Items - {Records.RecordName}"), Records.SelectedIndex, PortraitSpriteIndex.IsChecked == true);
            RomDocument.Current.Changed += (s, e) => PortraitSpriteIndex.IsChecked = NewItem.IsSecond(Records.SelectedIndex);
            Base.SelectionChanged += (s, e) => WriteBase();
            Records.RecordLoaded += (s, e) =>
            {
                PortraitSpriteIndex.IsChecked = NewItem.IsSecond(Records.SelectedIndex);
                PortraitPreview.Refresh();
                ShowBase();
            };

            // Both edit the same byte: 0xFF is priceless, everything else is the price.
            Priceless.OffValue = () => Math.Min(Zenie.Value, Zenie.Maximum);
            Priceless.FieldChanged += (s, e) =>
            {
                Zenie.AllowEdit = Priceless.IsChecked != true;
                FieldHost.Load(Zenie, Zenie.Field);
            };

            SwapChance.ItemsSource = new[] { "Never", "Always" }.Concat(Enumerable.Range(1, ItemSwaps.MostBits).Select(bits => $"1 in {1 << bits}")).ToList();
            SwapChance.SelectionChanged += (s, e) => WriteSwap();
            SwapTo.SelectionChanged += (s, e) => WriteSwap();
            Records.RecordLoaded += (s, e) => ShowSwap();
            ScouterPower.ValueEntered += (s, e) => WriteScouter("Highest Battle Power", (scouter, item) => scouter.SetPower(item, ScouterPower.Value));
            ScouterBattles.ValueEntered += (s, e) => WriteScouter("Battles", (scouter, item) => scouter.SetBattles(item, (int)ScouterBattles.Value));
            Records.RecordLoaded += (s, e) => ShowScouter();
            Records.RecordLoaded += (s, e) =>
            {
                int item = NewItem.BaseOf(Records.SelectedIndex);
                bool hasScript = item >= 0 && item < ItemScripts.Count;
                Script.Visibility = hasScript ? Visibility.Visible : Visibility.Collapsed;
                NoScript.Visibility = hasScript ? Visibility.Collapsed : Visibility.Visible;
                if (hasScript) Script.Show($"Items - {Records.RecordName}", ItemScripts.ForItem(item));
                else
                    NoScript.Text = $"The game has no code for this item, so there are no commands to show. The list with the code of the items ends at number {ItemScripts.Count - 1:X2}, "
                        + "and the ones after it are not made to be used from the menu. That is why their effects on the General tab say “Never Usable”.\n\n"
                        + "Please leave “Usable in Battle” and “Usable on Field” off for this item. The game would look for its code behind the end of the list and most likely crash.";
            };
        }

        /// <summary>The item of the game which a new one works like.</summary>
        private void ShowBase()
        {
            int item = Records.SelectedIndex;
            bool isNew = item >= NewItem.First;
            BaseField.Visibility = isNew ? Visibility.Visible : Visibility.Collapsed;
            if (!isNew) return;
            _loading = true;
            var bases = NewItem.Bases.Select(b => new ChoiceItem(b.Index, b.Name, 2) { List = NewItem.List, Index = b.Index }).ToList();
            Base.ItemsSource = bases;
            Base.SelectedItem = bases.FirstOrDefault(b => b.Key == NewItem.BaseOf(item));
            _loading = false;
        }

        private void WriteBase()
        {
            int item = Records.SelectedIndex;
            if (_loading || !(Base.SelectedItem is ChoiceItem choice) || choice.Key == NewItem.BaseOf(item)) return;
            try { NewItem.SetBase(new ChangeSource("Works like", $"Items - {Records.RecordName}"), item, (int)choice.Key); }
            catch (InvalidOperationException ex) { Dialog.Error(this, "This was not changed", ex.Message); }
            Dispatcher.BeginInvoke(new Action(() => FieldHost.Reload(Records)));
        }

        /// <summary>The scouter which the item is, or which it works like.</summary>
        private int? FindScouter() => NewItem.BaseOf(Records.SelectedIndex) is int item && (item == Scouter.ItemA || item == Scouter.ItemB) ? item : (int?)null;

        private void ShowScouter()
        {
            int? item = RomDocument.Current.IsOpen ? FindScouter() : null;
            ScouterCard.Visibility = item != null ? Visibility.Visible : Visibility.Collapsed;
            if (item == null) return;
            var scouter = Scouter.Read();
            ScouterPower.IsEnabled = ScouterBattles.IsEnabled = scouter != null;
            ScouterHint.Text = scouter == null ? "The program is not the one of the original game there, probably because of a patch. So this cannot be changed."
                : Records.SelectedIndex >= NewItem.First ? "This item shares these values with the scouter which it works like. A change counts for both."
                : "With a checkbox under Global > Battles, the scouter stays with the party which used it.";
            if (scouter == null) return;
            ScouterPower.Maximum = Scouter.MostPower;
            ScouterPower.Value = scouter.PowerOf(item.Value);
            ScouterBattles.Value = scouter.BattlesOf(item.Value);
        }

        private void WriteScouter(string field, Action<Scouter, int> change)
        {
            if (!(FindScouter() is int item) || !(Scouter.Read() is Scouter scouter)) return;
            change(scouter, item);
            try { scouter.Write(new ChangeSource(field, $"Items - {Records.RecordName}")); }
            catch (InvalidOperationException ex) { Dialog.Error(this, "This was not changed", ex.Message); }
            catch (OperationCanceledException) { }
            ShowScouter();
        }

        private void ShowSwap()
        {
            int item = Records.SelectedIndex;
            var swaps = ItemSwaps.Read();
            SwapCard.Visibility = swaps != null && item >= 0 && item < ItemScripts.Count ? Visibility.Visible : Visibility.Collapsed;
            if (SwapCard.Visibility != Visibility.Visible) return;
            bool isOn = swaps.TryGetValue(item, out var swap);
            _loading = true;
            SwapChance.SelectedIndex = isOn ? swap.Bits + 1 : 0;
            // The items behind the list have no code.
            var items = Choices.Create("Items", AddressFormat.Index, 2, null).Take(ItemScripts.Count).ToList();
            SwapTo.ItemsSource = items;
            SwapTo.SelectedItem = isOn ? items.FirstOrDefault(i => i.Key == swap.Item) : null;
            SwapTo.IsEnabled = isOn;
            _loading = false;
        }

        private void WriteSwap()
        {
            if (_loading || SwapChance.SelectedIndex < 0) return;
            var swap = SwapChance.SelectedIndex == 0 ? (ItemSwaps.Swap?)null
                : new ItemSwaps.Swap { Bits = SwapChance.SelectedIndex - 1, Item = SwapTo.SelectedItem is ChoiceItem choice ? (int)choice.Key : ItemSwaps.Usual };
            try { ItemSwaps.Set(new ChangeSource("Turns Into Another Item", $"Items - {Records.RecordName}"), Records.SelectedIndex, swap); }
            catch (InvalidOperationException ex) { Dialog.Error(this, "This was not changed", ex.Message); }
            // Not while the drop-down is still changing.
            Dispatcher.BeginInvoke(new Action(ShowSwap));
        }
    }
}
