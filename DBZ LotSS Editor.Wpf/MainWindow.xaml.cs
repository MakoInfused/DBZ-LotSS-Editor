using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using DBZ_LotSS_Editor.Pages;
using DBZ_LotSS_Editor.Tools;
using HexTools.Core;
using HexTools.Wpf;
using Microsoft.Win32;

namespace DBZ_LotSS_Editor
{
    public partial class MainWindow : Window
    {
        private static RomDocument Rom => RomDocument.Current;
        private static AppSettings Settings => AppSettings.Current;

        private readonly IReadOnlyList<EditorPage> _pages = EditorPages.Create();
        private readonly StartPage _start = new StartPage();
        private readonly DispatcherTimer _noticeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        private readonly string _title;
        private string _status = "No ROM";

        public MainWindow()
        {
            InitializeComponent();
            ThemeManager.Register(this);
            var version = Assembly.GetExecutingAssembly().GetName().Version;
            _title = $"DBZ LotSS Editor v{version.ToString(3)}";

            Width = Math.Max(MinWidth, Math.Min(Settings.WindowWidth, SystemParameters.WorkArea.Width));
            Height = Math.Max(MinHeight, Math.Min(Settings.WindowHeight, SystemParameters.WorkArea.Height));
            if (Settings.WindowMaximized) WindowState = WindowState.Maximized;

            StartHost.Content = _start;
            BindCommands();
            BuildNavigation();
            EditLink.Describe = list => _pages.FirstOrDefault(p => p.List == (list == MapLeaders.ListName ? MapLeaders.Sprites : list)) is EditorPage page ? $"{page.Section}: {page.Title}" : null;
            EditLink.Open = Follow;
            ListPictures.Connect();
            ListDetails.Connect();
            BuildThemeMenu();

            Rom.Reset += (s, e) => ShowRom();
            Rom.Changed += OnRomChanged;
            FieldHost.Error += (s, e) => ShowNotice(string.IsNullOrEmpty(e.Field) ? e.Message : $"{e.Field}: {e.Message}");
            _noticeTimer.Tick += (s, e) => HideNotice();
            Notice.MouseLeftButtonDown += (s, e) => HideNotice();
            LastChange.MouseLeftButtonDown += (s, e) => { if (e.ClickCount == 2) EditorCommands.History.Execute(null, this); };
            ExitMenu.Click += (s, e) => Close();

            ShowRecent();
            ShowRom();
            Loaded += (s, e) => Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Start));
        }

        private void Start()
        {
            if (Definitions.Errors.Count > 0)
                Dialog.Message(this, "Some definition files could not be read", "The built-in defaults are used instead.\n\n" + string.Join("\n", Definitions.Errors));

            string[] arguments = Environment.GetCommandLineArgs();
            if (arguments.Length > 1 && File.Exists(arguments[1])) OpenFile(arguments[1]);
            else if (Settings.ReopenLastFile && Settings.RecentFiles.Count > 0 && File.Exists(Settings.RecentFiles[0])) OpenFile(Settings.RecentFiles[0]);
        }

        #region Commands

        private void BindCommands()
        {
            bool HasRom() => Rom.IsOpen;
            Bind(ApplicationCommands.Open, () => AskOpen());
            Bind(ApplicationCommands.Save, () => Save(RomFile.Path), HasRom);
            Bind(ApplicationCommands.SaveAs, () => SaveAs(), HasRom);
            Bind(ApplicationCommands.Close, () => { if (ConfirmLoss("close the ROM")) RomFile.Close(); }, HasRom);
            Bind(EditorCommands.Reload, () => { if (ConfirmLoss("reload the ROM")) OpenFile(RomFile.Path); }, HasRom);
            Bind(EditorCommands.ShowFile, () => ShowInExplorer(RomFile.Path), HasRom);
            Bind(EditorCommands.ShowDefinitions, () => ShowInExplorer(Definitions.FontTablePath));
            Bind(EditorCommands.Undo, () => { CommitEdits(); Rom.Undo(); }, () => Rom.CanUndo);
            Bind(EditorCommands.Redo, () => { CommitEdits(); Rom.Redo(); }, () => Rom.CanRedo);
            Bind(EditorCommands.FontTable, () => { if (new FontTableWindow { Owner = this }.ShowDialog() == true) ReloadPage(); });
            Bind(EditorCommands.DataEditor, () => { CommitEdits(); new DataWindow { Owner = this }.ShowDialog(); ReloadPage(); }, HasRom);
            Bind(EditorCommands.Graphics, () => { CommitEdits(); new GraphicsWindow { Owner = this }.ShowDialog(); ReloadPage(); }, HasRom);
            Bind(EditorCommands.History, () => { CommitEdits(); new HistoryWindow { Owner = this }.ShowDialog(); });
            Bind(EditorCommands.Preferences, () => new PreferencesWindow { Owner = this }.ShowDialog());
            Bind(EditorCommands.About, () => new AboutWindow { Owner = this }.ShowDialog());
            Bind(EditorCommands.NextPage, () => MovePage(1), HasRom);
            Bind(EditorCommands.PreviousPage, () => MovePage(-1), HasRom);
            Bind(NavigationCommands.BrowseBack, GoBack, () => _back.Count > 0);
            CommandBindings.Add(new CommandBinding(NavigationCommands.GoToPage, (s, e) =>
            {
                if (ConfirmLoss("open another ROM")) OpenFile((string)e.Parameter);
            }));
        }

        private void Bind(ICommand command, Action action, Func<bool> canExecute = null) =>
            CommandBindings.Add(new CommandBinding(command, (s, e) => action(), (s, e) => e.CanExecute = canExecute == null || canExecute()));

        // Ctrl+Z in a text box undoes typing first, and edits of the ROM when nothing was typed.
        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (Keyboard.Modifiers == ModifierKeys.Control && (e.Key == Key.Z || e.Key == Key.Y) && Keyboard.FocusedElement is TextBoxBase box)
            {
                bool typing = e.Key == Key.Z ? box.CanUndo : box.CanRedo;
                if (!typing || box is NumberBox)
                {
                    (e.Key == Key.Z ? EditorCommands.Undo : EditorCommands.Redo).Execute(null, this);
                    e.Handled = true;
                }
            }
            base.OnPreviewKeyDown(e);
        }

        /// <summary>Accepts what is being typed, as if the focus had moved on.</summary>
        private void CommitEdits()
        {
            var focused = Keyboard.FocusedElement;
            if (focused is DependencyObject element && FindTable(element) is HexTable table) table.CommitEdit(DataGridEditingUnit.Row, true);
            else if (focused is NumberBox number) number.Accept();
            else if (focused is HexTextBox text) text.Accept();
            // Tables write after the edit has ended.
            Dispatcher.Invoke(DispatcherPriority.ContextIdle, new Action(() => { }));
        }

        private static HexTable FindTable(DependencyObject element)
        {
            while (element != null && !(element is HexTable))
                element = element is System.Windows.Media.Visual ? System.Windows.Media.VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);
            return element as HexTable;
        }

        private void ShowInExplorer(string path)
        {
            try { Process.Start("explorer.exe", $"/select,\"{path}\""); }
            catch (Win32Exception ex) { ShowNotice(ex.Message); }
        }

        #endregion

        #region Files

        private void AskOpen()
        {
            if (!ConfirmLoss("open another ROM")) return;
            var dialog = new OpenFileDialog { Title = "Open ROM", Filter = RomFile.Filter };
            if (dialog.ShowDialog(this) == true) OpenFile(dialog.FileName);
        }

        private void OpenFile(string path)
        {
            try
            {
                RomFile.Open(path);
                Settings.AddRecent(path);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException || ex is NotSupportedException || ex is ArgumentException)
            {
                if (!File.Exists(path)) Settings.RemoveRecent(path);
                Dialog.Error(this, "The ROM could not be opened", ex.Message);
            }
            Settings.Save();
            ShowRecent();
            OfferTable();
        }

        /// <summary>ROMs of version 0.80.0 have data in the expanded storage, but no table with the addresses.</summary>
        private void OfferTable()
        {
            if (!AddressBook.NeedsTable(Rom) || !Dialog.Confirm(this, "Update this ROM for the new version?",
                "An older version of the editor moved data in this ROM. The moved data was found, and everything is shown correctly either way.\n\n"
                + "This version writes a table with the new addresses into the expanded storage, so that every copy of the editor finds them. "
                + "The table can be added now, which you can undo. Save the ROM afterwards to keep it.", "Add the table", "Not now")) return;
            try
            {
                if (AddressBook.Upgrade(new ChangeSource("Table of moved data", "Expanded storage"))) ShowNotice("The table was added. Save the ROM to keep it.");
                else Dialog.Error(this, "The table was not added", $"There is other data in the ROM from {HexConvert.ToAddress(AddressBook.Layout.Header)} on, which the editor does not know. "
                    + "Nothing was changed. The editor still finds what was moved with the pointers of the game.");
            }
            catch (InvalidOperationException ex)
            {
                Dialog.Error(this, "The table was not added", ex.Message);
            }
        }

        private bool SaveAs()
        {
            CommitEdits();
            var dialog = new SaveFileDialog
            {
                Title = "Save ROM as",
                Filter = RomFile.Filter,
                FileName = Path.GetFileName(RomFile.Path),
                InitialDirectory = Path.GetDirectoryName(RomFile.Path)
            };
            if (dialog.ShowDialog(this) != true) return false;
            if (!Save(dialog.FileName)) return false;
            Settings.AddRecent(dialog.FileName);
            Settings.Save();
            ShowRecent();
            return true;
        }

        private bool Save(string path)
        {
            CommitEdits();
            try
            {
                _status = RomFile.Save(path);
                ShowStatus();
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException)
            {
                Dialog.Error(this, "The ROM could not be saved", ex.Message);
                return false;
            }
        }

        /// <summary>Returns true when it is fine to go on.</summary>
        private bool ConfirmLoss(string action)
        {
            CommitEdits();
            if (!Rom.HasUnsavedChanges) return true;
            bool? save = Dialog.AskSave(this, action);
            return save.HasValue && (!save.Value || Save(RomFile.Path));
        }

        private void ShowRecent()
        {
            _start.ShowRecent(Settings.RecentFiles);
            RecentMenu.Items.Clear();
            foreach (string path in Settings.RecentFiles)
            {
                var item = new MenuItem { Header = new TextBlock { Text = path }, Command = NavigationCommands.GoToPage, CommandParameter = path };
                RecentMenu.Items.Add(item);
            }
            if (Settings.RecentFiles.Count > 0)
            {
                RecentMenu.Items.Add(new Separator());
                var clear = new MenuItem { Header = "_Clear" };
                clear.Click += (s, e) =>
                {
                    Settings.RecentFiles.Clear();
                    Settings.Save();
                    ShowRecent();
                };
                RecentMenu.Items.Add(clear);
            }
            RecentMenu.IsEnabled = RecentMenu.Items.Count > 0;
        }

        protected override void OnDragOver(DragEventArgs e)
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }

        protected override void OnDrop(DragEventArgs e)
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length == 1 && ConfirmLoss("open another ROM")) OpenFile(files[0]);
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!ConfirmLoss("exit"))
            {
                e.Cancel = true;
                return;
            }
            // Puts back what belongs to the changes which were not saved.
            RomFile.Close();
            Settings.WindowMaximized = WindowState == WindowState.Maximized;
            if (WindowState == WindowState.Normal)
            {
                Settings.WindowWidth = ActualWidth;
                Settings.WindowHeight = ActualHeight;
            }
            Settings.Save();
            base.OnClosing(e);
        }

        #endregion

        #region Pages and status

        private void BuildNavigation()
        {
            foreach (var pages in _pages.GroupBy(p => p.Section))
            {
                var section = new EditorSection(pages.Key) { IsExpanded = !Settings.CollapsedSections.Contains(pages.Key) };
                foreach (var page in pages) page.Group = section;
                section.PropertyChanged += (s, e) =>
                {
                    Settings.CollapsedSections.Remove(section.Name);
                    if (!section.IsExpanded) Settings.CollapsedSections.Add(section.Name);
                };
            }
            var view = new ListCollectionView(_pages.ToList());
            view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(EditorPage.Group)));
            Navigation.ItemsSource = view;
            Navigation.SelectedItem = Settings.ReopenLastPage ? _pages.FirstOrDefault(p => p.Id == Settings.LastPage) ?? _pages[0] : _pages[0];
            Navigation.SelectionChanged += (s, e) =>
            {
                if (e.OriginalSource != Navigation) return;
                HideNotice();
                // Only the pages which an edit button has left can be reached again.
                if (!_following) _back.Clear();
                ShowBack();
                ShowPage();
            };
        }

        private readonly Stack<KeyValuePair<EditorPage, int>> _back = new Stack<KeyValuePair<EditorPage, int>>();
        private bool _following;

        /// <summary>Shows the page where an item of a list can be edited.</summary>
        private void Follow(string list, int index)
        {
            if (list == MapLeaders.ListName)
            {
                index = MapLeaders.FindSprite(index);
                if (index < 0) return;
                list = MapLeaders.Sprites;
            }
            var page = _pages.FirstOrDefault(p => p.List == list);
            if (page == null || !Rom.IsOpen) return;
            CommitEdits();
            if (Navigation.SelectedItem is EditorPage current) _back.Push(new KeyValuePair<EditorPage, int>(current, FindRecords(current)?.SelectedIndex ?? -1));
            Show(page, index);
            // The strength of a skill is different for every battler, so the one it was opened for is shown.
            if (page.View is SkillsPage skills) skills.ShowFor(_back.Count > 0 && _back.Peek().Key.List == "Battlers" ? _back.Peek().Value : -1);
        }

        private void GoBack()
        {
            if (_back.Count == 0) return;
            CommitEdits();
            var place = _back.Pop();
            Show(place.Key, place.Value);
        }

        private void Show(EditorPage page, int index)
        {
            page.Group.IsExpanded = true;
            _following = true;
            Navigation.SelectedItem = page;
            _following = false;
            Navigation.ScrollIntoView(page);
            if (index >= 0) FindRecords(page)?.Show(index);
            ShowBack();
        }

        private void ShowBack()
        {
            BackButton.Visibility = _back.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (_back.Count > 0) BackButton.ToolTip = $"Back to {_back.Peek().Key.Section}: {_back.Peek().Key.Title} (Alt+Left)";
        }

        private static RecordPage FindRecords(EditorPage page) => Find(page.View);

        private static RecordPage Find(DependencyObject element)
        {
            if (element is RecordPage records) return records;
            foreach (var child in LogicalTreeHelper.GetChildren(element).OfType<DependencyObject>())
                if (Find(child) is RecordPage found) return found;
            return null;
        }

        private void MovePage(int direction)
        {
            int index = Navigation.SelectedIndex + direction;
            if (index < 0 || index >= _pages.Count) return;
            _pages[index].Group.IsExpanded = true;
            Navigation.SelectedIndex = index;
        }

        private void ShowRom()
        {
            bool open = Rom.IsOpen;
            _status = open ? "Loaded" : "No ROM";
            Title = open ? $"{Path.GetFileName(RomFile.Path)} - {_title}" : _title;
            Navigation.IsEnabled = open;
            PageArea.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            StartHost.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
            LastChange.Text = "";
            HideNotice();
            _back.Clear();
            ShowBack();
            ShowPage();
            ShowStatus();
        }

        private void ShowPage()
        {
            if (!Rom.IsOpen || !(Navigation.SelectedItem is EditorPage page)) return;
            Settings.LastPage = page.Id;
            PageTitle.Text = $"{page.Section}: {page.Title}";
            PageHost.Content = page.View;
            ReloadPage();
        }

        private void ReloadPage()
        {
            if (PageHost.Content is DependencyObject page) FieldHost.Reload(page);
        }

        private void OnRomChanged(object sender, RomChangedEventArgs e)
        {
            string prefix = e.Kind == RomChangeKind.Edit ? "" : e.Kind + ": ";
            LastChange.Text = $"{prefix}{e.Change.Name} ({e.Change.Owner})   {e.Change.Summary}";
            _status = "Loaded";
            ShowStatus();
            if (e.Kind != RomChangeKind.Edit) ReloadPage();
        }

        private void ShowStatus() => StatusText.Text = Rom.HasUnsavedChanges ? "Unsaved" : _status;

        private void ShowNotice(string text)
        {
            NoticeText.Text = text;
            Notice.Visibility = Visibility.Visible;
            _noticeTimer.Stop();
            _noticeTimer.Start();
        }

        private void HideNotice()
        {
            _noticeTimer.Stop();
            Notice.Visibility = Visibility.Collapsed;
        }

        private void BuildThemeMenu()
        {
            var items = ThemeMenu.Items.OfType<MenuItem>().ToList();
            void Mark()
            {
                foreach (var item in items) item.IsChecked = (string)item.Tag == ThemeManager.Theme.ToString();
            }
            foreach (var item in items)
                item.Click += (s, e) =>
                {
                    Settings.Theme = (AppTheme)Enum.Parse(typeof(AppTheme), (string)item.Tag);
                    ThemeManager.Apply(Settings.Theme);
                    Settings.Save();
                };
            ThemeManager.Changed += (s, e) => Mark();
            Mark();
        }

        #endregion
    }
}
