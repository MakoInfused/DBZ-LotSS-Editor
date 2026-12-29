using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor.Tools
{
    /// <summary>Lists the changes which can be undone.</summary>
    public partial class HistoryWindow : Window
    {
        private readonly List<RomChange> _changes;

        public HistoryWindow()
        {
            InitializeComponent();
            ThemeManager.Register(this);
            // Grouped changes are shown one by one.
            _changes = RomDocument.Current.History.SelectMany(Flatten).ToList();
            Filter.TextChanged += (s, e) => ShowChanges();
            OldestFirst.Click += (s, e) => ShowChanges();
            CopyButton.Click += (s, e) => Copy();
            ShowChanges();
        }

        private static IEnumerable<RomChange> Flatten(RomChange change)
        {
            if (change.Before.Length > 0 || change.After.Length > 0) yield return change;
            foreach (var linked in change.Linked.SelectMany(Flatten)) yield return linked;
        }

        private static string Text(RomChange change) =>
            $"{change.Time:G}\t{change.Owner}\t{change.Name}\t{change.OffsetText}\t{change.BeforeText}\t{change.AfterText}";

        private void ShowChanges()
        {
            var changes = _changes.Where(c => Text(c).IndexOf(Filter.Text.Trim(), StringComparison.CurrentCultureIgnoreCase) >= 0);
            if (OldestFirst.IsChecked != true) changes = changes.Reverse();
            Changes.ItemsSource = changes.ToList();
            Empty.Visibility = _changes.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            CopyButton.IsEnabled = _changes.Count > 0;
        }

        private void Copy()
        {
            var selected = Changes.SelectedItems.OfType<RomChange>().OrderBy(c => c.Time).Select(Text).ToList();
            if (selected.Count == 0) return;
            try { Clipboard.SetText(string.Join(Environment.NewLine, selected)); }
            catch (ExternalException) { Dialog.Error(this, "Copying did not work", "Another program is using the clipboard. Please try again."); }
        }
    }
}
