using System;
using System.Windows;
using System.Windows.Controls;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor.Pages
{
    public partial class ItemsPage : UserControl
    {
        // The entries after these only have a portrait.
        private const int ItemsWithData = 40;
        private const int ItemsWithScript = 32;

        public ItemsPage()
        {
            InitializeComponent();
            ScriptLink.Connect(ScriptPointer, Script, 0x01, 2);

            // Both edit the same byte: 0xFF is priceless, everything else is the price.
            Priceless.OffValue = () => Math.Min(Zenie.Value, Zenie.Maximum);
            Priceless.FieldChanged += (s, e) =>
            {
                Zenie.AllowEdit = Priceless.IsChecked != true;
                FieldHost.Load(Zenie, Zenie.Field);
            };

            Records.SelectionChanged += (s, e) =>
            {
                ItemCard.Visibility = Records.SelectedIndex < ItemsWithData ? Visibility.Visible : Visibility.Collapsed;
                ScriptCard.Visibility = Records.SelectedIndex < ItemsWithScript ? Visibility.Visible : Visibility.Collapsed;
            };
        }
    }
}
