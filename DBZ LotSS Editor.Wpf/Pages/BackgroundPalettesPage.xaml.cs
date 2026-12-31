using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor.Pages
{
    /// <summary>The four palettes of every map. Many maps share them.</summary>
    public partial class BackgroundPalettesPage : UserControl
    {
        public const string ListName = "BackgroundPalettes";

        public BackgroundPalettesPage()
        {
            InitializeComponent();
            for (int i = 0; i < MapBackgrounds.OwnRows; i++)
            {
                int number = i + 1;
                var title = new TextBlock { Text = $"Palette {number}" };
                title.SetResourceReference(StyleProperty, "Hex.Section");
                var palette = new HexPalette { ExportName = () => ExportNames.Create(ListName, Records) + $"_{number}", HorizontalAlignment = HorizontalAlignment.Left };
                Palettes.Children.Add(new HexScope { Offset = i * MapBackground.RowColors * 2, Child = new StackPanel { Margin = new Thickness(0, 0, 32, 16), Children = { title, palette } } });
            }
            string changing = $"palette {MapBackgrounds.ChangingPalette + 1}";
            StepsTitle.Text = $"Changes of Palette {MapBackgrounds.ChangingPalette + 1}";
            StepsHint.Text = $"While you play, the game shows {changing}, then step 2, step 3 and step 2 again, and starts over. Each is shown for 8 frames, about an eighth of a second. This moves the water. "
                + $"When you change a color of {changing}, the steps with the same color change with it.";
            for (int i = 0; i < MapBackgrounds.Steps; i++)
            {
                int number = i + 2;
                var title = new TextBlock { Text = $"Step {number}" };
                title.SetResourceReference(StyleProperty, "Hex.Section");
                var palette = new HexPalette { ExportName = () => ExportNames.Create(ListName, Records) + $"_{MapBackgrounds.ChangingPalette + 1}_step{number}", HorizontalAlignment = HorizontalAlignment.Left };
                var scope = new HexScope { Child = new StackPanel { Margin = new Thickness(0, 0, 32, 16), Children = { title, palette } } };
                _steps.Add(scope);
                StepPalettes.Children.Add(scope);
            }
            RomDocument.Current.Editing += (s, change) => ChangeSteps(change);
            Own.Click += (s, e) => SetOwn();
            Records.SelectionChanged += (s, e) => FindPlace();
            Records.RecordLoaded += (s, e) => Show();
            // Own colors are at another address. The page lives as long as the program.
            RomDocument.Current.Changed += (s, e) => { if (IsVisible) Reload(); };
            IsVisibleChanged += (s, e) => { if (IsVisible && RomDocument.Current.IsOpen) Reload(); };
        }

        private readonly List<HexScope> _steps = new List<HexScope>();

        /// <summary>The steps have a copy of all colors. The ones which do not move should not start to.</summary>
        private void ChangeSteps(RomChange change)
        {
            var rom = RomDocument.Current;
            if (!IsReady || !IsVisible) return;
            int start = rom.HeaderSize + MapBackgrounds.PaletteAddress(rom.Data, rom.HeaderSize, Records.SelectedIndex) + MapBackgrounds.ChangingPalette * MapBackground.RowColors * 2;
            foreach (var write in new[] { change }.Concat(change.Linked).ToList())
            {
                int color = write.Offset - start;
                if (color < 2 || color >= MapBackground.RowColors * 2 || write.After.Length != 2) continue;
                for (int i = 0; i < _steps.Count; i++)
                {
                    int step = MapBackgrounds.StepAddress(rom.Data, rom.HeaderSize, Records.SelectedIndex, i);
                    if (step >= 0 && rom.Read(rom.HeaderSize + step + color, 2).SequenceEqual(write.Before)) change.AlsoWrite(rom.HeaderSize + step + color, write.After);
                }
            }
        }

        private bool IsReady => RomDocument.Current.IsOpen && Records.SelectedIndex >= 0;

        private void Reload()
        {
            FindPlace();
            FieldHost.Reload(Records);
        }

        private void FindPlace()
        {
            var rom = RomDocument.Current;
            if (!IsReady) return;
            Place.Offset = MapBackgrounds.PaletteAddress(rom.Data, rom.HeaderSize, Records.SelectedIndex);
            for (int i = 0; i < _steps.Count; i++)
            {
                int step = MapBackgrounds.StepAddress(rom.Data, rom.HeaderSize, Records.SelectedIndex, i);
                StepsCard.Visibility = step < 0 ? Visibility.Collapsed : Visibility.Visible;
                if (step < 0 && StepsCard.IsSelected) Tabs.SelectedIndex = 0;
                // Something which can be read is needed even when it is not shown.
                _steps[i].Offset = step < 0 ? Place.Offset : step;
            }
        }

        private void Show()
        {
            if (!IsReady) return;
            var rom = RomDocument.Current;
            Own.IsChecked = MapBackgrounds.HasOwnPalette(rom.Data, rom.HeaderSize, Records.SelectedIndex);
            var names = DefinitionCatalog.Find(ListName).Items;
            var users = MapBackgrounds.FindUsers(rom.Data, rom.HeaderSize, Records.SelectedIndex).Select(i => new Reference { Name = $"{i:X2}: {names[i].Name}", Open = () => EditLink.Open(ListName, i) }).ToList();
            Users.Content = users.Count == 0 ? null : ReferenceList.CreateLink("These maps have the same colors. Changing a color changes it there as well.", users);
        }

        private void SetOwn()
        {
            bool own = Own.IsChecked == true;
            try
            {
                if (!own && !Dialog.Confirm(this, "Share the colors again?", $"{Records.RecordName} gets the colors it had in the game, and its own ones are removed. You can undo this.", "Share"))
                {
                    Own.IsChecked = true;
                    return;
                }
                MapBackgrounds.SetOwnPalette(new ChangeSource("Own colors", $"Map Palettes - {Records.RecordName}"), Records.SelectedIndex, own);
            }
            catch (InvalidOperationException ex)
            {
                Own.IsChecked = !own;
                Dialog.Error(this, "The colors were not changed", ex.Message);
            }
        }
    }
}
