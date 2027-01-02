using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor.Pages
{
    /// <summary>The icons and rules of the statuses in battle.</summary>
    public partial class StatusPage : UserControl
    {
        private const string Sheets = "SpriteEditor.System", Palettes = "PaletteEditor.System";
        private bool _loading;

        public StatusPage()
        {
            InitializeComponent();
            Palette.ItemsSource = DefinitionCatalog.Find(Palettes).Items.Take(Statuses.PaletteCount).Select(p => new ChoiceItem(p.Index, p.Name, 2) { List = Palettes, Index = p.Index }).ToList();
            Tile.ValueEntered += (s, e) => WriteIcon();
            Palette.SelectionChanged += (s, e) => WriteIcon();
            Records.RecordLoaded += (s, e) => Load();
            RomDocument.Current.Changed += (s, e) => { if (IsVisible) Load(); };
            IsVisibleChanged += (s, e) => { if (IsVisible) Load(); };
        }

        private Status Selected => Records.SelectedIndex >= 0 && Records.SelectedIndex < Statuses.All.Count ? Statuses.All[Records.SelectedIndex] : null;
        private ChangeSource Source(string field) => new ChangeSource(field, $"Status - {Records.RecordName}");

        private void WriteIcon()
        {
            if (_loading || Selected == null || !RomDocument.Current.IsOpen) return;
            Statuses.WriteIcon(Source("Icon"), Selected, (int)Tile.Value, Math.Max(0, Palette.SelectedIndex));
            Load();
        }

        private void Load()
        {
            var status = Selected;
            if (status == null) return;
            _loading = true;
            IsEnabled = RomDocument.Current.IsOpen;
            int tile = Statuses.ReadTile(status), palette = Statuses.ReadPalette(status);
            Tile.Value = tile;
            Palette.SelectedIndex = palette;
            ShowSheet();
            if (RomDocument.Current.IsOpen) Statuses.Show(Icon, tile, palette);
            Description.Text = status.Description;

            Values.Children.Clear();
            foreach (var value in status.Values)
            {
                int? number = value.Read();
                var box = new NumberBox { Minimum = value.Minimum, Maximum = value.Maximum, Value = number ?? value.Minimum, IsEnabled = number != null };
                box.ValueEntered += (s, e) => value.Write(Source(value.Name), (int)box.Value);
                Values.Children.Add(new HexField { Header = value.Name, ToolTip = number == null ? value.ToolTip + " The program is not the one of the game there, so it cannot be changed." : value.ToolTip, Width = 200, Content = box });
            }

            var sources = Statuses.FindSources(status);
            Sources.Content = sources.Count == 0 ? null : ReferenceList.CreateLink("These cause the status. Click one to go to the effect or the command which does it.", sources);
            SourceHint.Text = status.Cause ?? (sources.Count == 0 ? "Nothing in this ROM causes the status." : "The chance and the length of the status belong to the effect of the skill, or to the command of the item.");
            _loading = false;
        }

        /// <summary>The entry of the graphics which the game uses for its menus. That is not the same one in every ROM.</summary>
        private void ShowSheet()
        {
            var rom = RomDocument.Current;
            int font = rom.IsOpen ? GameText.FindFont(rom, out _) - rom.HeaderSize : -1;
            var sheet = DefinitionCatalog.Find(Sheets).Items.FirstOrDefault(i => i.Address == font);
            var choice = sheet == null ? null : new ChoiceItem(sheet.Index, sheet.Name, 2) { List = Sheets, Index = sheet.Index };
            Sheet.ItemsSource = new[] { choice };
            Sheet.SelectedItem = choice;
        }
    }
}
