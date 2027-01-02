using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor.Tools
{
    /// <summary>Shows what every part of the ROM is used for, and moves the routines of the options.</summary>
    public partial class StorageWindow : Window
    {
        private const int BankSize = 0x8000, ZoomRow = 0x1000, SaveRow = 0x200, SlotRow = 0x80, SmallestSaveRows = 16;
        private static int _smallest = 256;
        private static readonly Dictionary<string, Brush> Brushes = new Dictionary<string, Brush>();
        private List<StorageRegion> _regions = new List<StorageRegion>();

        private sealed class FreeRow
        {
            public StorageRegion Region;
            public string Address { get; set; }
            public string Console { get; set; }
            public int Size { get; set; }
            public string State { get; set; }
            public string Why { get; set; }
        }

        private sealed class RoutineRow
        {
            public GameOption Option;
            public int Block;
            public string Name { get; set; }
            public int Size { get; set; }
            public string Address { get; set; }
            public string Area { get; set; }
        }

        public StorageWindow()
        {
            InitializeComponent();
            ThemeManager.Register(this);
            SmallestSize.Value = _smallest;
            foreach (var graph in new[] { Graph, BankGraph })
            {
                graph.BrushOf = r => FindBrush(this, r);
                graph.Describe = Describe;
                graph.Picked += (s, address) => Select(address);
            }
            foreach (var graph in new[] { SaveGraph, SlotGraph })
            {
                graph.BrushOf = r => FindBrush(this, r);
                graph.Describe = DescribeSave;
                graph.NameRow = address => address.ToString("X4");
                graph.Picked += (s, address) => { _isInSlot = s == SlotGraph; SelectSave(address); };
            }
            SaveOpenButton.Click += (s, e) => { var open = SlotGraph.Selected?.Open; if (open == null) return; Close(); open(); };
            Tabs.SelectionChanged += (s, e) => { if (e.Source == Tabs) ShowSummary(); };
            Graph.NameRow = address => "Bank " + (GameAddress.FromOffset(address) >> 16).ToString("X2");
            OpenButton.Click += (s, e) =>
            {
                var open = Graph.Selected?.Open;
                if (open == null) return;
                Close();
                open();
            };
            CopyButton.Click += (s, e) => { if (Graph.Selected != null) Clipboard.SetDataObject(HexConvert.ToAddress(Graph.Selected.Address)); };
            ClearButton.Click += (s, e) => ClearSelected();
            SmallestSize.ValueEntered += (s, e) =>
            {
                _smallest = (int)SmallestSize.Value;
                ShowFree();
            };
            FreeList.MouseDoubleClick += (s, e) => { if (FreeList.SelectedItem is FreeRow row) ShowOnMap(row.Region.Address); };
            RoutineList.SelectionChanged += (s, e) => ShowRoutineButtons();
            RoutineList.MouseDoubleClick += (s, e) => { if (RoutineList.SelectedItem is RoutineRow row && row.Block >= 0) ShowOnMap(row.Block); };
            ShowButton.Click += (s, e) => { if (RoutineList.SelectedItem is RoutineRow row) ShowOnMap(row.Block); };
            MoveButton.Click += (s, e) => Move(false);
            ExpandButton.Click += (s, e) => Move(true);
            Refresh();
        }

        #region Colors and texts

        internal const string FreeColor = "#41D17A", MaybeColor = "#CDE66A";

        /// <summary>The colors of the kinds are the same in both themes. What nobody knows is as pale as the window.</summary>
        internal static Brush FindBrush(FrameworkElement owner, StorageRegion region) =>
            region.State == StorageState.Free ? Get(FreeColor) : region.State == StorageState.MaybeFree ? Get(MaybeColor)
            : FindKind(region)?.Color is string color ? Get(color) : (Brush)owner.FindResource("Hex.InputBorder");

        private static Brush Get(string color)
        {
            if (Brushes.TryGetValue(color, out var brush)) return brush;
            brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            brush.Freeze();
            Brushes.Add(color, brush);
            return brush;
        }

        private static string NameOf(StorageRegion region) => region.State == StorageState.Free ? "Free" : region.State == StorageState.MaybeFree ? "Maybe free"
            : FindKind(region)?.Name ?? "Used, not identified";

        private static StoragePlaces.Kind FindKind(StorageRegion region) => StoragePlaces.Kinds.Concat(SavedGames.Kinds).FirstOrDefault(k => k.Key == region.Kind);

        internal static string DescribePlace(StorageRegion region) =>
            $"0x{region.Address:X6} to 0x{region.End - 1:X6}\n{region.Length:N0} bytes\nIn the game: {Console(region.Address)}";

        private static string Console(int address)
        {
            int number = GameAddress.FromOffset(address);
            return $"{number >> 16:X2}:{number & 0xFFFF:X4}";
        }

        internal static string Describe(StorageRegion region)
        {
            string kind = NameOf(region);
            return (kind == region.Name ? kind : $"{region.Name}\n{kind}") + "\n" + DescribePlace(region) + (region.Description == null ? "" : "\n\n" + region.Description);
        }

        #endregion

        /// <summary>Reads everything again, after a change.</summary>
        private void Refresh()
        {
            var rom = RomDocument.Current;
            int address = Graph.Selected?.Address ?? -1;
            _regions = StoragePlaces.Read(rom.Data, rom.HeaderSize);
            Graph.Show(_regions, 0, rom.Length - rom.HeaderSize, BankSize);
            if (address >= 0) Select(address);
            else ShowBank(0);
            ShowSelected();
            ShowLegend();
            ShowFree();
            ShowRoutines();
            ShowSaves();
            ShowSummary();
        }

        #region Map

        private void Select(int address)
        {
            int index = StorageMap.Find(_regions, address);
            Graph.Selected = index < 0 ? null : _regions[index];
            ShowBank(address / BankSize);
            BankGraph.Selected = Graph.Selected;
            ShowSelected();
        }

        private void ShowOnMap(int address)
        {
            Tabs.SelectedIndex = 0;
            Select(address);
        }

        private void ShowBank(int bank)
        {
            int start = bank * BankSize;
            BankTitle.Text = $"Bank {GameAddress.FromOffset(start) >> 16:X2}, from 0x{start:X6} on";
            BankGraph.Show(_regions, start, Math.Min(BankSize, RomDocument.Current.Length - RomDocument.Current.HeaderSize - start), ZoomRow);
        }

        private void ShowSelected()
        {
            var region = Graph.Selected;
            SelectedName.Text = region?.Name ?? "Click a place to see more";
            SelectedPlace.Text = region == null ? "" : DescribePlace(region);
            SelectedText.Text = region == null ? "The arrow keys go to the next place." : NameOf(region) == region.Name ? region.Description ?? "" : $"{NameOf(region)}. {region.Description}";
            SelectedScroll.ScrollToTop();
            OpenButton.Visibility = region?.Open != null ? Visibility.Visible : Visibility.Collapsed;
            CopyButton.Visibility = region != null ? Visibility.Visible : Visibility.Collapsed;
            ClearButton.Visibility = region != null && StoragePlaces.CanClear(region) ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ClearSelected()
        {
            var region = Graph.Selected;
            if (region == null || !Dialog.Confirm(this, "Remove this data?",
                $"“{region.Name}” has {region.Length:N0} bytes, which will be filled with FF. {region.Description}\n\nThe game still has the addresses which lead here. Whatever shows this data will be broken, and the game can stop there. You can undo this.", "Make free")) return;
            StoragePlaces.Clear(new ChangeSource(region.Name, "Storage Monitor"), region);
            Refresh();
        }

        /// <summary>All kinds with their size. The one under the mouse stands out on the map.</summary>
        private void ShowLegend()
        {
            FillLegend(Legend, _regions, StoragePlaces.Kinds, new[] { Graph, BankGraph }, size => $"{size / 1024.0:N1} KB", "The unused end of a bank, or a part of the expanded storage which is not in the table of the editor",
                "It looks empty, or nothing known uses it. Test the game after you have put something there.");
            long all = RomDocument.Current.Length - RomDocument.Current.HeaderSize;
            long Sum(StorageState state) => _regions.Where(r => r.State == state).Sum(r => (long)r.Length);
            _summary = $"{all / 1024:N0} KB: {Sum(StorageState.Used) / 1024.0:N1} KB used, {Sum(StorageState.MaybeFree) / 1024.0:N1} KB maybe free, {Sum(StorageState.Free) / 1024.0:N1} KB free.";
        }

        private void FillLegend(StackPanel legend, IReadOnlyList<StorageRegion> regions, IEnumerable<StoragePlaces.Kind> kinds, IReadOnlyList<StorageGraph> graphs, Func<long, string> format, string freeText, string maybeText)
        {
            legend.Children.Clear();
            double all = regions.Sum(r => (long)r.Length);
            void Add(string name, Func<StorageRegion, bool> isPart, string toolTip)
            {
                var parts = regions.Where(isPart).ToList();
                if (parts.Count == 0) return;
                long size = parts.Sum(p => (long)p.Length);
                var row = new DockPanel { Background = System.Windows.Media.Brushes.Transparent, ToolTip = toolTip, Margin = new Thickness(0, 0, 0, 7) };
                var box = new Rectangle { Width = 14, Height = 14, RadiusX = 3, RadiusY = 3, Fill = FindBrush(this, parts[0]), Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
                var amount = new TextBlock { Text = $"{format(size)}  {(size / all < 0.001 ? "<0.1" : (size / all * 100).ToString("0.0"))}%", VerticalAlignment = VerticalAlignment.Center };
                amount.SetResourceReference(TextBlock.ForegroundProperty, "Hex.TextMuted");
                DockPanel.SetDock(amount, Dock.Right);
                row.Children.Add(amount);
                row.Children.Add(box);
                row.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
                row.MouseEnter += (s, e) => { foreach (var graph in graphs) graph.Highlight = isPart; };
                row.MouseLeave += (s, e) => { foreach (var graph in graphs) graph.Highlight = null; };
                legend.Children.Add(row);
            }
            void AddTitle(string text)
            {
                var title = new TextBlock { Text = text, Margin = new Thickness(0, legend.Children.Count == 0 ? 0 : 10, 0, 10) };
                title.SetResourceReference(StyleProperty, "Hex.Section");
                legend.Children.Add(title);
            }
            AddTitle("Free");
            Add("Free", r => r.State == StorageState.Free, freeText);
            Add("Maybe free", r => r.State == StorageState.MaybeFree, maybeText);
            AddTitle("Used");
            foreach (var kind in kinds) Add(kind.Name, r => r.State == StorageState.Used && r.Kind == kind.Key, "Put the mouse here to see only this on the map");
            Add("Not identified", r => r.State == StorageState.Used && kinds.All(k => k.Key != r.Kind), "There is something, but the editor does not know what");
        }

        #endregion

        #region Saved games

        private List<StorageRegion> _saves = new List<StorageRegion>();
        private List<SavedGames.Slot> _slots = new List<SavedGames.Slot>();
        private bool _isInSlot;
        private string _summary = "", _saveSummary = "";

        private void ShowSummary() => Summary.Text = Tabs.SelectedIndex == Tabs.Items.Count - 1 ? _saveSummary : _summary;

        private static string DescribeSavePlace(StorageRegion region) => $"0x{region.Address:X4} to 0x{region.End - 1:X4}\n{region.Length:N0} bytes";

        private string DescribeSave(StorageRegion region)
        {
            string slot = FindSlot(region.Address)?.Name, kind = NameOf(region);
            return region.Name + (slot == null || slot == region.Name ? "" : $"\n{slot}") + (kind == region.Name ? "" : $"\n{kind}") + "\n" + DescribeSavePlace(region) + "\n\n" + region.Description;
        }

        private SavedGames.Slot FindSlot(int address) => _slots.FirstOrDefault(s => address >= s.Address && address < s.Address + s.Length);

        private void ShowSaves()
        {
            int size = SavedGames.Size, address = SaveGraph.Selected?.Address ?? -1;
            _slots = SavedGames.FindSlots();
            _saves = size == 0 ? new List<StorageRegion>() : SavedGames.Read();
            SaveGraph.Show(_saves, 0, size, Math.Max(SaveRow, size / SmallestSaveRows));
            FillLegend(SaveLegend, _saves, SavedGames.Kinds, new[] { SaveGraph, SlotGraph }, bytes => $"{bytes:N0} bytes", "No saved game is here, and the game does not use it for anything else",
                "It is a part of every saved game, but nothing known uses it");
            var first = _slots[0];
            int count = _slots.Count(s => !s.IsCopy), character = SavedGames.ReadSlot(first).First(r => r.Kind == SavedGames.Kinds[0].Key).Length;
            SaveHint.Text = size == 0 ? "The header of this ROM says that the cartridge cannot save anything."
                : $"The cartridge has {size / 1024:N0} KB of memory with a battery. The game saves {count} times {first.Length:N0} bytes there, and everything a second time as a copy. So every character takes {character} bytes in {_slots.Count} places, {character * _slots.Count} bytes in all.";
            long Sum(StorageState state) => _saves.Where(r => r.State == state).Sum(r => (long)r.Length);
            _saveSummary = $"{size:N0} bytes: {Sum(StorageState.Used):N0} used, {Sum(StorageState.MaybeFree):N0} maybe free within the {count} saved games, {Sum(StorageState.Free):N0} free.";
            SelectSave(address >= 0 && address < size ? address : first.Address);
        }

        private void SelectSave(int address)
        {
            int index = StorageMap.Find(_saves, address);
            var region = index < 0 || index >= _saves.Count ? null : _saves[index];
            SaveGraph.Selected = region;
            var slot = FindSlot(address) ?? _slots[0];
            // The copies have the same parts.
            SlotTitle.Text = slot.Name;
            SlotGraph.Show(SavedGames.ReadSlot(slot), slot.Address, slot.Length, SlotRow);
            int part = StorageMap.Find(SlotGraph.Regions, address);
            var inSlot = FindSlot(address) == null || part < 0 ? null : SlotGraph.Regions[part];
            SlotGraph.Selected = inSlot;
            var shown = region?.Kind == SavedGames.CopyKind && inSlot != null && _isInSlot ? inSlot : region;
            SaveName.Text = shown?.Name ?? "";
            SavePlace.Text = shown == null ? "" : DescribeSavePlace(shown);
            SaveText.Text = shown == null ? "" : NameOf(shown) == shown.Name ? shown.Description : $"{NameOf(shown)}. {shown.Description}";
            SaveScroll.ScrollToTop();
            SaveOpenButton.Visibility = shown?.Open != null ? Visibility.Visible : Visibility.Collapsed;
        }

        #endregion

        private void ShowFree() => FreeList.ItemsSource = _regions.Where(r => r.State != StorageState.Used && r.Length >= SmallestSize.Value)
            .OrderBy(r => r.State == StorageState.Free ? 0 : 1).ThenByDescending(r => r.Length).Select(r => new FreeRow
            {
                Region = r, Address = HexConvert.ToAddress(r.Address), Console = Console(r.Address), Size = r.Length, State = NameOf(r), Why = r.Name == NameOf(r) ? r.Description : $"{r.Name}. {r.Description}"
            }).ToList();

        #region Routines

        private void ShowRoutines()
        {
            var rom = RomDocument.Current;
            string selected = (RoutineList.SelectedItem as RoutineRow)?.Option.Name;
            var rows = GameOption.Movable.Select(o =>
            {
                int block = o.FindBlock(rom.Data, rom.HeaderSize);
                return new RoutineRow
                {
                    Option = o, Block = block, Name = o.Title, Size = o.Size, Address = block < 0 ? "Off" : HexConvert.ToAddress(block),
                    Area = block < 0 ? "" : block < ExpandedStorage.NormalSize ? "Original ROM" : "Expanded storage"
                };
            }).ToList();
            RoutineList.ItemsSource = rows;
            RoutineList.SelectedItem = rows.FirstOrDefault(r => r.Option.Name == selected);
            ShowRoutineButtons();
        }

        private void ShowRoutineButtons()
        {
            var row = RoutineList.SelectedItem as RoutineRow;
            MoveButton.IsEnabled = ShowButton.IsEnabled = row?.Block >= 0;
            ExpandButton.IsEnabled = row?.Block >= 0 && row.Block < ExpandedStorage.NormalSize && ExpandedStorage.IsEnabled(RomDocument.Current);
        }

        private void Move(bool toExpanded)
        {
            if (!(RoutineList.SelectedItem is RoutineRow row)) return;
            int? place = null;
            if (!toExpanded)
            {
                place = PlanWindow.Choose(this, row.Option.CreateRequest(new RomWorkspace()));
                if (place == null) return;
            }
            try { row.Option.Move(new ChangeSource(row.Name, "Storage Monitor"), place); }
            catch (InvalidOperationException ex) { Dialog.Error(this, "This routine cannot be moved", ex.Message); }
            Refresh();
        }

        #endregion
    }
}
