using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using HexTools.Core;
using HexTools.Wpf;
using Microsoft.Win32;

namespace DBZ_LotSS_Editor.Tools
{
    /// <summary>Edits which bytes stand for which text.</summary>
    public partial class FontTableWindow : Window
    {
        private const string FileFilter = "Font table|*.tbl";

        public sealed class Entry
        {
            public string Code { get; set; }
            public string Text { get; set; }
        }

        private ObservableCollection<Entry> _entries;

        public FontTableWindow()
        {
            InitializeComponent();
            ThemeManager.Register(this);
            ShowEntries(TextTable.Current.FileEntries);
            AddButton.Click += (s, e) => Add();
            RemoveButton.Click += (s, e) =>
            {
                foreach (var entry in Entries.SelectedItems.OfType<Entry>().ToList()) _entries.Remove(entry);
            };
            ImportButton.Click += (s, e) => Import();
            ExportButton.Click += (s, e) => Export();
            ResetButton.Click += (s, e) => ShowEntries(Definitions.DefaultFontTable());
            AcceptButton.Click += (s, e) => Accept();
        }

        private void ShowEntries(IEnumerable<KeyValuePair<int, string>> entries)
        {
            _entries = new ObservableCollection<Entry>(entries.Select(e => new Entry { Code = e.Key.ToString("X2"), Text = e.Value }));
            Entries.ItemsSource = _entries;
            Problem.Text = "";
        }

        private void Add()
        {
            Entries.CommitEdit(DataGridEditingUnit.Row, true);
            int index = Entries.SelectedIndex < 0 ? _entries.Count : Entries.SelectedIndex + 1;
            // The next free code after the selected one.
            var used = new HashSet<int>(_entries.Select(e => ParseCode(e.Code)));
            int code = index > 0 ? Math.Max(0, ParseCode(_entries[index - 1].Code)) : 0;
            while (used.Contains(code)) code++;
            _entries.Insert(index, new Entry { Code = code.ToString("X2"), Text = "" });
            Entries.SelectedIndex = index;
            Entries.ScrollIntoView(_entries[index]);
        }

        private static int ParseCode(string text) =>
            int.TryParse(text?.Trim(), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int code) && code <= 0xFFFF ? code : -1;

        /// <summary>Returns null and shows the reason when an entry is not valid.</summary>
        private List<KeyValuePair<int, string>> Read()
        {
            Entries.CommitEdit(DataGridEditingUnit.Row, true);
            Problem.Text = "";
            var result = new SortedDictionary<int, string>();
            foreach (var entry in _entries)
            {
                int code = ParseCode(entry.Code);
                if (code < 0) Problem.Text = $"“{entry.Code}” is not a hexadecimal code.";
                else if (result.ContainsKey(code)) Problem.Text = $"The code {code:X2} is used twice.";
                if (Problem.Text.Length > 0)
                {
                    Entries.SelectedItem = entry;
                    Entries.ScrollIntoView(entry);
                    return null;
                }
                result.Add(code, entry.Text ?? "");
            }
            return result.ToList();
        }

        private void Accept()
        {
            var entries = Read();
            if (entries == null || !Write(Definitions.FontTablePath, entries)) return;
            TextTable.Current.Replace(entries);
            DialogResult = true;
        }

        private void Import()
        {
            var dialog = new OpenFileDialog { Title = "Import font table", Filter = FileFilter };
            if (dialog.ShowDialog(this) != true) return;
            try { ShowEntries(TextTable.Parse(File.ReadAllBytes(dialog.FileName))); }
            catch (Exception ex) when (ex is IOException || ex is FormatException || ex is UnauthorizedAccessException) { Dialog.Error(this, "The font table could not be imported", ex.Message); }
        }

        private void Export()
        {
            var entries = Read();
            if (entries == null) return;
            var dialog = new SaveFileDialog { Title = "Export font table", Filter = FileFilter };
            if (dialog.ShowDialog(this) == true) Write(dialog.FileName, entries);
        }

        private bool Write(string path, List<KeyValuePair<int, string>> entries)
        {
            try
            {
                File.WriteAllBytes(path, TextTable.Format(entries));
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Dialog.Error(this, "The font table could not be saved", ex.Message);
                return false;
            }
        }
    }
}
