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
            EditLink.Describe = list => _pages.FirstOrDefault(p => p.List == (list == MapLeaders.ListName ? MapLeaders.Sprites : list == DialogueTexts.Choices ? DialogueTexts.List : list)) is EditorPage page ? $"{page.Section}: {page.Title}" : null;
            EditLink.Open = Follow;
            ListPictures.Connect();
            ListDetails.Connect();

            Rom.Reset += (s, e) => { if (Rom.IsSwitching) ShowSwitched(); else ShowRom(); };
            Rom.Switching += (s, e) => RememberRecord();
            Rom.Refused += (s, e) => OnRefused();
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
            Bind(EditorCommands.NewProject, () => CreateProject(null));
            Bind(EditorCommands.ProjectSettings, () => ChangeProject(RomFile.Project), () => RomFile.Project != null);
            Bind(EditorCommands.ExportRom, ExportRom, () => RomFile.Project != null);
            Bind(EditorCommands.Test, Test, HasRom);
            Bind(ApplicationCommands.Save, () => Save(), HasRom);
            Bind(ApplicationCommands.SaveAs, () => SaveAs(), HasRom);
            Bind(ApplicationCommands.Close, () => { if (ConfirmLoss($"close the {Kind}")) RomFile.Close(); }, HasRom);
            Bind(EditorCommands.Reload, () => { if (ConfirmLoss($"reload the {Kind}")) OpenFile(RomFile.Path); }, HasRom);
            Bind(EditorCommands.ShowFile, () => ShowInExplorer(RomFile.Path), HasRom);
            Bind(EditorCommands.ShowDefinitions, () => ShowInExplorer(Definitions.FontTablePath));
            Bind(EditorCommands.Undo, () => { CommitEdits(); Rom.Undo(); }, () => Rom.CanUndo);
            Bind(EditorCommands.Redo, () => { CommitEdits(); Rom.Redo(); }, () => Rom.CanRedo);
            Bind(EditorCommands.FontTable, () => { if (new FontTableWindow { Owner = this }.ShowDialog() == true) ReloadPage(); });
            Bind(EditorCommands.DataEditor, () => { CommitEdits(); new DataWindow { Owner = this }.ShowDialog(); ReloadPage(); }, HasRom);
            Bind(EditorCommands.Graphics, () => { CommitEdits(); new GraphicsWindow { Owner = this }.ShowDialog(); ReloadPage(); }, HasRom);
            Bind(EditorCommands.History, () => { CommitEdits(); new HistoryWindow { Owner = this }.ShowDialog(); });
            Bind(EditorCommands.Storage, () => { CommitEdits(); new StorageWindow { Owner = this }.ShowDialog(); ReloadPage(); }, HasRom);
            GameOption.IsManual = () => AppSettings.Current.DataManagement == HexTools.Core.DataManagement.Manual;
            ExpandedStorage.Use = () => AppSettings.Current.OriginalSpace;
            ExpandedStorage.Choose = request => PlanWindow.Choose(this, request);
            PlacePlan.Confirm = plan => PlanWindow.Confirm(this, plan);
            Bind(EditorCommands.ShowOriginal, () =>
            {
                CommitEdits();
                RomFile.ShowOriginal(!Rom.IsPreview);
            }, () => RomFile.HasOriginal);
            Bind(EditorCommands.Preferences, () => new PreferencesWindow { Owner = this }.ShowDialog());
            Bind(EditorCommands.About, () => new AboutWindow { Owner = this }.ShowDialog());
            Bind(EditorCommands.NextPage, () => MovePage(1), HasRom);
            Bind(EditorCommands.PreviousPage, () => MovePage(-1), HasRom);
            Bind(NavigationCommands.BrowseBack, GoBack, () => _back.Count > 0);
            CommandBindings.Add(new CommandBinding(NavigationCommands.GoToPage, (s, e) =>
            {
                if (ConfirmLoss("open another file")) OpenFile((string)e.Parameter);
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
            var dialog = new OpenFileDialog { Title = "Open ROM, project or patch", Filter = RomFile.OpenFilter };
            if (dialog.ShowDialog(this) == true) OpenOther(dialog.FileName);
        }

        /// <summary>Opens a file which the user chose. For a patch, the question about unsaved changes comes with the new project.</summary>
        private void OpenOther(string path)
        {
            if (PatchFormats.Find(path) != null || ConfirmLoss("open another file")) OpenFile(path);
        }

        /// <summary>What is open, for questions.</summary>
        private static string Kind => RomFile.Project == null ? "ROM" : "project";

        private void OpenFile(string path)
        {
            if (PatchFormats.Find(path) != null)
            {
                CreateProject(path);
                return;
            }
            try
            {
                if (RomFile.IsProject(path))
                {
                    if (!OpenProject(RomProject.Load(path))) return;
                }
                else RomFile.Open(path);
                Settings.AddRecent(path);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException || ex is NotSupportedException || ex is ArgumentException)
            {
                if (!File.Exists(path)) Settings.RemoveRecent(path);
                Dialog.Error(this, RomFile.IsProject(path) ? "The project could not be opened" : "The ROM could not be opened", ex.Message);
            }
            Settings.Save();
            ShowRecent();
            OfferTable();
            OfferRepairs();
        }

        #region Projects

        /// <summary>Opens the ROM of a project. Returns false when it was not possible and the user already knows.</summary>
        private bool OpenProject(RomProject project)
        {
            string missing = null;
            if (project.BaseRomPath == null || !File.Exists(project.BaseRomPath)) missing = $"The base ROM was not found: {project.BaseRomPath ?? "none is chosen"}";
            else if (project.PatchPath == null || !File.Exists(project.PatchPath)) missing = $"The patch was not found: {project.PatchPath ?? "none is chosen"}";
            if (missing != null)
            {
                if (Dialog.Confirm(this, "A file of the project is missing", missing + "\n\nWhen it was moved or renamed, choose it in the project settings.", "Project settings…")) ChangeProject(project);
                return false;
            }
            project.LoadBase();
            if (project.IsOtherRom && !Dialog.Confirm(this, "This is another base ROM",
                $"The patch was made for another version of {Path.GetFileName(project.BaseRomPath)}, or somebody has changed the file. The game may not work with it.\n\n"
                + "If this is the right one, open the project settings afterwards and save them.", "Open it anyway")) return false;
            RomFile.Open(project);
            return true;
        }

        /// <param name="patch">A patch to start with, or null.</param>
        private void CreateProject(string patch)
        {
            CommitEdits();
            Rom.EndPreview();
            string open = Rom.IsOpen ? RomFile.Path : null;
            var project = new RomProject
            {
                BaseRom = RomFile.Project?.BaseRomPath ?? open, Patch = patch,
                Emulator = RomFile.Project?.EmulatorPath ?? Settings.Emulator, EmulatorArguments = RomFile.Project?.EmulatorArguments ?? Settings.EmulatorArguments
            };
            var dialog = new ProjectDialog(this, project, RomFile.ProjectKind, open) { UsesOpenRom = Rom.HasUnsavedChanges && patch == null };
            if (dialog.ShowDialog() != true) return;
            var changed = dialog.UsesOpenRom ? (byte[])Rom.Data.Clone() : null;
            if (changed == null && !ConfirmLoss("open the new project")) return;
            StoreProject(project, changed);
        }

        private void ChangeProject(RomProject project)
        {
            CommitEdits();
            string rom = project.BaseRomPath, patch = project.PatchPath;
            var changed = project.Clone();
            if (new ProjectDialog(this, changed, RomFile.ProjectKind).ShowDialog() != true) return;
            bool isOpen = project == RomFile.Project;
            if (isOpen && rom == changed.BaseRomPath && patch == changed.PatchPath)
            {
                // Only the emulator is another one, so nothing has to be read again.
                project.Emulator = changed.Emulator;
                project.EmulatorArguments = changed.EmulatorArguments;
                project.BaseRom = changed.BaseRom;
                project.Patch = changed.Patch;
                project.BaseRomCrc32 = RomProject.Checksum(project.BaseData);
                Try("The project could not be saved", project.Save);
                RememberEmulator();
            }
            else if (!isOpen || ConfirmLoss("open the other files")) StoreProject(changed, null);
        }

        private void StoreProject(RomProject project, byte[] changed)
        {
            if (!Try("The project could not be saved", () => RomFile.Create(project, changed))) return;
            OpenFile(project.Path);
            RememberEmulator();
        }

        /// <summary>The emulator which was chosen here is known from now on, and new projects start with it.</summary>
        private void RememberEmulator()
        {
            if (RomFile.Project?.EmulatorPath == null) return;
            TestRom.Trust();
            Settings.Emulator = RomFile.Project.EmulatorPath;
            Settings.EmulatorArguments = RomFile.Project.EmulatorArguments;
            Settings.Save();
        }

        private bool Try(string error, Action action)
        {
            try
            {
                action();
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException || ex is InvalidOperationException || ex is InvalidDataException || ex is Win32Exception)
            {
                Dialog.Error(this, error, ex.Message);
                return false;
            }
        }

        private void ExportRom()
        {
            CommitEdits();
            var dialog = new SaveFileDialog
            {
                Title = "Export ROM", Filter = RomFile.Filter, InitialDirectory = Path.GetDirectoryName(RomFile.Path),
                FileName = RomFile.Project.Name + Path.GetExtension(RomFile.Project.BaseRomPath)
            };
            if (dialog.ShowDialog(this) == true && Try("The ROM could not be exported", () => RomFile.Export(dialog.FileName))) ShowNotice($"The ROM was exported to {dialog.FileName}");
        }

        /// <summary>Starts a program. Tests replace it.</summary>
        internal static Action<ProcessStartInfo> StartProgram { get; set; } = start => Process.Start(start)?.Dispose();

        private void Test()
        {
            CommitEdits();
            if (TestRom.EmulatorPath == null || !File.Exists(TestRom.EmulatorPath))
            {
                if (!Dialog.Confirm(this, "Choose an emulator", (TestRom.EmulatorPath == null ? "The editor does not know your emulator yet." : $"The emulator was not found: {TestRom.EmulatorPath}")
                    + "\n\nChoose its program, for example snes9x-x64.exe. It can be changed later under Settings.", "Choose…")) return;
                var dialog = new OpenFileDialog { Title = "Choose the emulator", Filter = "Programs|*.exe|All files|*.*" };
                if (dialog.ShowDialog(this) != true) return;
                SetEmulator(dialog.FileName);
            }
            else if (!TestRom.IsKnown)
            {
                if (!Dialog.Confirm(this, "Start this program?", $"The project starts this program to test the ROM:\n\n{TestRom.Describe()}\n\nOnly go on if you know it.", "Start")) return;
                TestRom.Trust();
                Settings.Save();
            }
            Try("The test could not be started", () => StartProgram(TestRom.Create()));
        }

        /// <summary>Sets the emulator of the project, or the one for everything else.</summary>
        internal void SetEmulator(string path)
        {
            if (RomFile.Project != null)
            {
                RomFile.Project.Emulator = path;
                Try("The project could not be saved", RomFile.Project.Save);
                RememberEmulator();
                return;
            }
            Settings.Emulator = path;
            TestRom.Trust();
            Settings.Save();
        }

        #endregion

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

        /// <summary>The first version which could add battlers and portraits did not know all of their tables.</summary>
        private void OfferRepairs()
        {
            Repair(NewBattler.List, "battlers", "Two of their values are missing, and the game can stop when they attack.");
            Repair("Groups", "groups", "The game takes any numbers for the items which they drop.");
            Repair("OtherPortraits", "portraits", "Because of that, the game shows the wrong half of the portraits of some items.");
        }

        private void Repair(string list, string title, string problem)
        {
            if (!GameTables.IsIncomplete(Rom, list) || !Dialog.Confirm(this, $"Repair the new {title}?",
                $"This ROM has {title} which were added with an older version of the editor. {problem}\n\nThis can be repaired now, which you can undo. Save the ROM afterwards to keep it.", "Repair", "Not now")) return;
            try
            {
                GameTables.Complete(new ChangeSource("Repair", list), list);
                ShowNotice($"The new {title} were repaired. Save the ROM to keep it.");
            }
            catch (InvalidOperationException ex)
            {
                Dialog.Error(this, $"The {title} were not repaired", ex.Message);
            }
        }

        private bool SaveAs()
        {
            CommitEdits();
            var dialog = new SaveFileDialog
            {
                Title = RomFile.Project == null ? "Save ROM as" : "Save project as",
                Filter = RomFile.Project == null ? RomFile.Filter : RomFile.ProjectKind.Filter,
                FileName = Path.GetFileName(RomFile.Path),
                InitialDirectory = Path.GetDirectoryName(RomFile.Path)
            };
            if (dialog.ShowDialog(this) != true) return false;
            string path = dialog.FileName;
            if (!Save(() => RomFile.Project == null ? RomFile.SaveRom(path) : RomFile.SaveProject(path))) return false;
            ShowTitle();
            Settings.AddRecent(dialog.FileName);
            Settings.Save();
            ShowRecent();
            return true;
        }

        private bool Save(Func<string> save = null)
        {
            CommitEdits();
            try
            {
                _status = (save ?? RomFile.Save)();
                ShowStatus();
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException || ex is InvalidOperationException || ex is InvalidDataException)
            {
                Dialog.Error(this, $"The {Kind} could not be saved", ex.Message);
                return false;
            }
        }

        /// <summary>Returns true when it is fine to go on.</summary>
        private bool ConfirmLoss(string action)
        {
            CommitEdits();
            if (!Rom.HasUnsavedChanges) return true;
            bool? save = Dialog.AskSave(this, action);
            return save.HasValue && (!save.Value || Save());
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
            if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length == 1) OpenOther(files[0]);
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
            if (list == DialogueTexts.Choices) list = DialogueTexts.List;
            var page = _pages.FirstOrDefault(p => p.List == list);
            if (page == null || !Rom.IsOpen) return;
            CommitEdits();
            if (Navigation.SelectedItem is EditorPage current) _back.Push(new KeyValuePair<EditorPage, int>(current, FindRecords(current)?.SelectedIndex ?? -1));
            Show(page, index);
            if (page.View is SpritePage sprites && _back.Count > 0 && _back.Peek().Key.List == Statuses.ListName) sprites.ShowIconTab();
            // The power of a skill is different for every battler, so the one it was opened for is shown.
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
            _ownRecord = -1;
            ShowOriginalState();
            ShowTitle();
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

        private void ShowTitle() => Title = Rom.IsOpen ? $"{Path.GetFileName(RomFile.Path)}{(Rom.IsPreview ? " (original)" : "")} - {_title}" : _title;

        #region Original

        // The entry which was selected before the original was shown, which may not have it, and the one which is shown instead.
        private int _ownRecord = -1, _insteadRecord = -1, _record = -1;
        private EditorPage _ownPage;

        private void RememberRecord() => _record = Navigation.SelectedItem is EditorPage page ? FindRecords(page)?.SelectedIndex ?? -1 : -1;

        /// <summary>The same page with the other ROM: the same entry, tab and way back.</summary>
        private void ShowSwitched()
        {
            HideNotice();
            ShowTitle();
            ShowOriginalState();
            ShowStatus();
            ShowPage();
            if (!(Navigation.SelectedItem is EditorPage page) || !(FindRecords(page) is RecordPage records) || _record < 0) return;
            int index = _record;
            if (!Rom.IsPreview && page == _ownPage && _ownRecord >= 0 && _record == _insteadRecord) index = _ownRecord;
            _ownRecord = -1;
            bool exists = DefinitionCatalog.Find(records.ItemSource) is IItemSource list && list.Items.Any(i => i.Index == index && i.Enabled);
            if (exists) records.Show(index);
            else if (Rom.IsPreview)
            {
                _ownPage = page;
                _ownRecord = index;
                _insteadRecord = records.SelectedIndex;
                ShowNotice($"The original ROM does not have entry {index:X2} of this list, so another one is shown.");
            }
        }

        private void ShowOriginalState()
        {
            OriginalButton.Visibility = RomFile.HasOriginal && !Rom.IsPreview ? Visibility.Visible : Visibility.Collapsed;
            OriginalBanner.Visibility = Rom.IsPreview ? Visibility.Visible : Visibility.Collapsed;
            OriginalMenu.IsChecked = Rom.IsPreview;
            if (Rom.IsPreview) OriginalText.Text = $"You see the original ROM without your changes ({Path.GetFileName(RomFile.Project.BaseRomPath)}). Nothing can be changed here.";
        }

        /// <summary>True until the page shows the values of the ROM again after a change was refused.</summary>
        internal bool IsRefusing { get; private set; }

        private void OnRefused()
        {
            if (IsRefusing) return;
            IsRefusing = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                IsRefusing = false;
                ReloadPage();
                // A notice would be behind the other window.
                var tool = OwnedWindows.OfType<Window>().FirstOrDefault(w => w.IsActive);
                if (tool is DataWindow || tool is GraphicsWindow || tool is StorageWindow) Dialog.Message(tool, "This was not changed", RomDocument.PreviewMessage);
                else ShowNotice(RomDocument.PreviewMessage);
            }));
        }

        #endregion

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

        private void ShowStatus() => StatusText.Text = Rom.IsPreview ? "Original" : Rom.HasUnsavedChanges ? "Unsaved" : _status;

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

        #endregion
    }
}
