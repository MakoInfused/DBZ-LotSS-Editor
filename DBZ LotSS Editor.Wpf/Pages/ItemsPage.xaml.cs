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

        public ItemsPage()
        {
            InitializeComponent();
            ItemScripts.Connect(Script);
            ListPictures.ShowPortrait(PortraitPreview, PortraitPalette, PortraitSpriteIndex, Records);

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
            Records.RecordLoaded += (s, e) =>
            {
                bool hasScript = Records.SelectedIndex >= 0 && Records.SelectedIndex < ItemScripts.Count;
                Script.Visibility = hasScript ? Visibility.Visible : Visibility.Collapsed;
                NoScript.Visibility = hasScript ? Visibility.Collapsed : Visibility.Visible;
                if (hasScript) Script.Show($"Items - {Records.RecordName}", ItemScripts.ForItem(Records.SelectedIndex));
                else
                    NoScript.Text = $"The game has no code for this item, so there are no commands to show. The list with the code of the items ends at number {ItemScripts.Count - 1:X2}, "
                        + "and the ones after it are not made to be used from the menu. That is why their effects on the General tab say “Never Usable”.\n\n"
                        + "Please leave “Usable in Battle” and “Usable on Field” off for this item. The game would look for its code behind the end of the list and most likely crash.";
            };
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
