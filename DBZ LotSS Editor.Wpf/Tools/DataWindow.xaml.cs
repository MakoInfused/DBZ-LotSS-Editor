using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Input;
using HexTools.Core;
using HexTools.Wpf;
using WpfHexaEditor.Core;

namespace DBZ_LotSS_Editor.Tools
{
    /// <summary>Edits the raw bytes of the ROM.</summary>
    public partial class DataWindow : Window
    {
        private static RomDocument Rom => RomDocument.Current;

        // The editor writes into this copy, which is compared with the ROM at the end.
        private readonly byte[] _copy = (byte[])Rom.Data.Clone();
        private int _found = -1;

        public DataWindow()
        {
            InitializeComponent();
            ThemeManager.Register(this);
            ApplyColors();
            Editor.Stream = new MemoryStream(_copy);
            Editor.AllowAutoHighLightSelectionByte = false;
            // Inserting bytes would move everything behind them.
            Editor.AllowExtend = false;
            Editor.AllowDeleteByte = false;
            Message.Text = "Addresses include the file header.";

            Editor.SelectionStartChanged += (s, e) => { if (Editor.SelectionStart >= 0) Message.Text = $"Address {HexConvert.ToAddress((int)Editor.SelectionStart)}, including the file header."; };
            UseFontTable.Click += (s, e) => ShowTable();
            NextButton.Click += (s, e) => Search(true);
            PreviousButton.Click += (s, e) => Search(false);
            GoToButton.Click += (s, e) => GoTo();
            AcceptButton.Click += (s, e) => Accept();
            SearchText.PreviewKeyDown += (s, e) =>
            {
                if (e.Key != Key.Enter) return;
                Search(true);
                e.Handled = true;
            };
            Loaded += (s, e) => ShowTable();
            Closed += (s, e) => Editor.CloseProvider();
        }

        private void ApplyColors()
        {
            System.Windows.Media.SolidColorBrush Get(string key) => (System.Windows.Media.SolidColorBrush)FindResource("Hex." + key);
            Editor.Background = Get("Surface");
            Editor.Foreground = Get("Text");
            Editor.ForegroundSecondColor = Get("Accent");
            Editor.ForegroundOffSetHeaderColor = Get("TextMuted");
            Editor.ForegroundHighLightOffSetHeaderColor = Get("Accent");
            Editor.SelectionFirstColor = Get("Accent");
            Editor.SelectionSecondColor = Get("Accent");
            Editor.MouseOverColor = Get("Hover");
            Editor.TblDefaultColor = Get("Text");
            Editor.TbldteColor = Get("TextMuted");
            Editor.TblmteColor = Get("TextMuted");
            Editor.TblEndBlockColor = Get("Accent");
            Editor.TblEndLineColor = Get("Accent");
            // The status bar cannot be themed. The message shows the position instead.
            Editor.StatusBarVisibility = Visibility.Collapsed;
        }

        private void ShowTable()
        {
            if (UseFontTable.IsChecked == true && File.Exists(Definitions.FontTablePath))
            {
                Editor.LoadTblFile(Definitions.FontTablePath);
                Editor.TypeOfCharacterTable = CharacterTableType.TblFile;
            }
            else Editor.TypeOfCharacterTable = CharacterTableType.Ascii;
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            bool control = Keyboard.Modifiers == ModifierKeys.Control;
            if (control && e.Key == Key.F) SearchText.Focus();
            else if (control && e.Key == Key.G) GoTo();
            else if (e.Key == Key.F3) Search(Keyboard.Modifiers != ModifierKeys.Shift);
            else
            {
                base.OnPreviewKeyDown(e);
                return;
            }
            e.Handled = true;
        }

        private void Search(bool forward)
        {
            byte[] pattern;
            try
            {
                pattern = SearchMode.SelectedIndex == 0 ? HexConvert.FromHexString(SearchText.Text)
                    : SearchMode.SelectedIndex == 1 ? TextTable.Current.Encode(SearchText.Text)
                    : Encoding.ASCII.GetBytes(SearchText.Text);
            }
            catch (FormatException ex)
            {
                Message.Text = ex.Message;
                return;
            }
            if (pattern.Length == 0) return;

            Editor.SubmitChanges();
            int found = Find(pattern, forward);
            if (found < 0)
            {
                Message.Text = "Not found.";
                return;
            }
            _found = found;
            Select(found, pattern.Length);
            Message.Text = $"Found at {HexConvert.ToAddress(found)}.";
        }

        // Starts after the last match and wraps around at the end.
        private int Find(byte[] pattern, bool forward)
        {
            int count = _copy.Length - pattern.Length + 1;
            for (int i = 1; i <= count; i++)
            {
                int at = forward ? (_found + i) % count : ((_found < 0 ? count : _found) - i + count) % count;
                int n = 0;
                while (n < pattern.Length && _copy[at + n] == pattern[n]) n++;
                if (n == pattern.Length) return at;
            }
            return -1;
        }

        private void Select(int offset, int length)
        {
            Editor.SetPosition(offset, length);
            Editor.SelectionStart = offset;
            Editor.SelectionStop = offset + length - 1;
        }

        private void GoTo()
        {
            long? offset = InputDialog.AskNumber(this, "Go to", "Address in the file, in hexadecimal.", Math.Max(0, Editor.SelectionStart), 0, _copy.Length - 1, 6);
            if (offset.HasValue) Select((int)offset.Value, 1);
        }

        private void Accept()
        {
            Editor.SubmitChanges();
            Rom.Group(new ChangeSource("Raw data", "Data editor"), rom =>
            {
                for (int i = 0; i < _copy.Length; i++)
                {
                    if (_copy[i] == rom.Data[i]) continue;
                    int start = i;
                    while (i < _copy.Length && _copy[i] != rom.Data[i]) i++;
                    rom.Write(new ChangeSource("Raw data", "Data editor"), start, _copy.Skip(start).Take(i - start).ToArray());
                }
            });
            DialogResult = true;
        }
    }
}
