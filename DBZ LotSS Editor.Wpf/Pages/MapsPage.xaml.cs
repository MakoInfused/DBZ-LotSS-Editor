using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor.Pages
{
    /// <summary>The random battles of a map. It is divided into areas, and each of them has its own groups.</summary>
    public partial class MapsPage : UserControl
    {
        private const int End = 0xFF, EntrySize = 5, LargestMap = 32;

        public MapsPage()
        {
            InitializeComponent();
            MusicChoice.Attach(Music, Records, false);
            Records.RecordLoaded += (s, e) => ShowAreas();
            Records.SelectionChanged += (s, e) => ShowBackground();
            RomDocument.Current.Reset += (s, e) => ShowGroups();
            RomDocument.Current.Changed += (s, e) => ShowGroups();
            ShowGroups();
        }

        private bool _hasAllGroups;

        /// <summary>The original game only chooses every second group, so the others are hidden. The option “Use all 8 groups of an area” changes that, and then all of them are the same.</summary>
        private void ShowGroups()
        {
            bool hasAll = RandomBattles.HasAllGroups;
            if (hasAll == _hasAllGroups) return;
            _hasAllGroups = hasAll;
            foreach (var area in new (WrapPanel Chosen, WrapPanel Never, Expander Hidden)[] { (Area1Chosen, Area1Never, Area1Hidden), (Area2Chosen, Area2Never, Area2Hidden), (Area3Chosen, Area3Never, Area3Hidden) })
            {
                // In the order of their numbers, no matter which of the two lists they are in now.
                var fields = area.Chosen.Children.OfType<HexField>().Concat(area.Never.Children.OfType<HexField>()).OrderBy(f => (string)f.Header).ToList();
                area.Chosen.Children.Clear();
                area.Never.Children.Clear();
                for (int i = 0; i < fields.Count; i++)
                {
                    bool isChosen = hasAll || i % 2 == 0;
                    (isChosen ? area.Chosen : area.Never).Children.Add(fields[i]);
                    fields[i].ToolTip = hasAll ? "A battle in this area is with one of its 8 groups."
                        : isChosen ? "A battle in this area is with one of its groups 1, 3, 5 and 7. While walking without a stop, all four are equally likely."
                        : "The game never chooses this one, because of a mistake in its random number. “Use all 8 groups of an area” on the page Global fixes that.";
                }
                area.Hidden.Visibility = hasAll ? Visibility.Collapsed : Visibility.Visible;
            }
        }

        /// <summary>Every map has the background with its own number.</summary>
        private void ShowBackground()
        {
            var choice = Records.SelectedIndex < 0 ? null : new ChoiceItem(Records.SelectedIndex, Records.RecordName, 2) { List = MapBackgrounds.ListName, Index = Records.SelectedIndex };
            Picture.ItemsSource = new[] { choice };
            Picture.SelectedItem = choice;
        }

        private int ReadPointer(int map, string table)
        {
            var rom = RomDocument.Current;
            int start = GameLayout.Get(table), at = rom.HeaderSize + start + map * 2;
            return rom.CanRead(at, 2) ? start & ~0x7FFF | (rom.Data[at] | rom.Data[at + 1] << 8) & 0x7FFF : -1;
        }

        /// <summary>Rectangles of screens with the number of their area: left, right, top, bottom, area. The first one which fits counts.</summary>
        private static List<byte[]> ReadZones(int address)
        {
            var rom = RomDocument.Current;
            var zones = new List<byte[]>();
            for (int at = rom.HeaderSize + address; address >= 0 && zones.Count < 64 && rom.CanRead(at, EntrySize) && rom.Data[at] != End; at += EntrySize) zones.Add(rom.Read(at, EntrySize));
            return zones;
        }

        private void ShowAreas()
        {
            int map = Records.SelectedIndex;
            var zones = map < 0 || !RomDocument.Current.IsOpen ? new List<byte[]>() : ReadZones(ReadPointer(map, "Maps.Zones"));
            zones.RemoveAll(z => z[1] >= LargestMap || z[3] >= LargestMap);
            var numbers = new HashSet<int>(zones.Select(z => (int)z[4]));
            var areas = new[] { Area1, Area2, Area3 };
            for (int i = 0; i < areas.Length; i++) areas[i].Visibility = numbers.Contains(i + 1) ? Visibility.Visible : Visibility.Collapsed;
            numbers.Remove(0);
            AreaTabs.Visibility = numbers.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            if ((AreaTabs.SelectedItem as TabItem)?.Visibility != Visibility.Visible) AreaTabs.SelectedItem = areas.FirstOrDefault(a => a.Visibility == Visibility.Visible) ?? Area1;
            Areas.Child = numbers.Count == 0 ? null : CreateGrid(zones);
            Areas.Visibility = numbers.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            Hint.Text = numbers.Count == 0 ? "There are no random battles on this map." : DescribeOthers(map);
        }

        private string DescribeOthers(int map)
        {
            int groups = ReadPointer(map, "Maps.MapPointers");
            var maps = DefinitionCatalog.Find("Maps").Items;
            var others = maps.Where(m => m.Index != map && ReadPointer(m.Index, "Maps.MapPointers") == groups && ReadZones(ReadPointer(m.Index, "Maps.Zones")).Any(z => z[4] != 0)).Select(m => m.Name).ToList();
            string text = "The squares show which area every screen of the map belongs to, from above. Each area has its own groups. A click on a square shows them.";
            return others.Count == 0 ? text : text + $" {string.Join(" and ", others)} {(others.Count == 1 ? "uses" : "use")} the same list of groups, so changing them here changes them there as well. The frequency is not shared.";
        }

        private FrameworkElement CreateGrid(List<byte[]> zones)
        {
            int width = zones.Max(z => z[1]) + 1, height = zones.Max(z => z[3]) + 1;
            var grid = new UniformGrid { Columns = width, Rows = height };
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int area = zones.FirstOrDefault(z => x >= z[0] && x <= z[1] && y >= z[2] && y <= z[3])?[4] ?? 0;
                    var cell = new Border { Width = 22, Height = 20, Margin = new Thickness(1), CornerRadius = new CornerRadius(2), Child = new TextBlock { Text = area == 0 ? "" : area.ToString(), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontSize = 11 } };
                    cell.SetResourceReference(Border.BackgroundProperty, area == 0 ? "Hex.Border" : area == 1 ? "Hex.Selection" : area == 2 ? "Hex.InputBorder" : "Hex.Accent");
                    if (area == 3) ((TextBlock)cell.Child).SetResourceReference(TextBlock.ForegroundProperty, "Hex.AccentText");
                    if (area > 0)
                    {
                        cell.Cursor = System.Windows.Input.Cursors.Hand;
                        cell.MouseLeftButtonUp += (s, e) => AreaTabs.SelectedIndex = area - 1;
                    }
                    grid.Children.Add(cell);
                }
            return grid;
        }
    }
}
