using System;
using System.IO;
using System.Windows.Controls;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor
{
    /// <summary>Fills the Assembly, Spritesheet and Pose tabs when they are looked at, and keeps the same pose selected in them.</summary>
    internal sealed class PoseTabs
    {
        /// <summary>The number of the tab with all poses.</summary>
        public const int Spritesheet = 2;

        private readonly TabControl _tabs;
        private readonly AssemblyView _assembly;
        private readonly SheetView _sheet;
        private readonly PoseView _view;
        private IPoseSource _source, _assemblySource;
        private int _pose;

        /// <param name="tabs">Tiles, Assembly, Spritesheet and Pose, in this order.</param>
        /// <param name="view">Null when the first tab shows the poses. Then <see cref="OpenPose"/> has to be set.</param>
        public PoseTabs(TabControl tabs, AssemblyView assembly, SheetView sheet, PoseView view)
        {
            _tabs = tabs;
            _assembly = assembly;
            _sheet = sheet;
            _view = view;
            tabs.SelectionChanged += (s, e) => { if (e.OriginalSource == tabs) Show(); };
            assembly.PoseSelected += (s, e) => { if (CreateAssembly == null) _pose = assembly.SelectedPose; };
            if (view != null) view.PoseSelected += (s, e) => _pose = view.SelectedPose;
            sheet.PoseSelected += (s, index) =>
            {
                _pose = index;
                if (OpenPose != null) OpenPose(index);
                else tabs.SelectedIndex = 3;
            };
            assembly.RenameRequested += (s, index) => Rename(_assemblySource, index);
            sheet.RenameRequested += (s, index) => Rename(_source, index);
            if (view != null) view.RenameRequested += (s, index) => Rename(_source, index);
            tabs.IsVisibleChanged += (s, e) => { if (tabs.IsVisible) Show(); };
            // Undo and redo load the whole page again. The page lives as long as the program.
            RomDocument.Current.Changed += (s, e) =>
            {
                if (e.Kind == RomChangeKind.Edit) Reload();
            };
        }

        /// <summary>Reads the poses of the selected entry.</summary>
        public Func<IPoseSource> Create { get; set; }

        /// <summary>Set when the assembly is not that of the poses.</summary>
        public Func<IPoseSource> CreateAssembly { get; set; }
        public bool CanAddPieces { get; set; }

        /// <summary>Shows a pose which was chosen on the Spritesheet tab in another place than the Pose tab.</summary>
        public Action<int> OpenPose { get; set; }

        /// <summary>Finds the pose to start with after another entry was selected. The first one when this is not set.</summary>
        public Func<IPoseSource, int> FirstPose { get; set; }

        /// <summary>Call this after another entry was selected.</summary>
        public void Reset()
        {
            _pose = -1;
            Reload();
        }

        public void Reload()
        {
            _source = _assemblySource = null;
            if (_tabs.IsVisible) Show();
        }

        public void Show()
        {
            if (!RomDocument.Current.IsOpen || _tabs.SelectedIndex <= 0) return;
            if (_tabs.SelectedIndex == 1)
            {
                if (_assemblySource == null) _assemblySource = CreateAssembly?.Invoke() ?? Source;
                _assembly.Show(_assemblySource, CreateAssembly == null ? Math.Max(0, _pose) : Math.Max(0, _assembly.SelectedPose), CanAddPieces);
            }
            else if (_tabs.SelectedIndex == 2) _sheet.Show(Source);
            else if (_tabs.SelectedIndex == 3 && _view != null)
            {
                var source = Source;
                _view.Show(source, _pose);
            }
        }

        private void Rename(IPoseSource source, int index)
        {
            if (!(source is INamedPoses names) || index < 0 || index >= source.Poses.Count) return;
            var pose = source.Poses[index];
            string before = names.EditableName(pose), name = InputDialog.AskText(_tabs, "Rename", names.RenameHint(pose), before, true);
            if (name == null || name == before) return;
            try { names.Rename(pose, name); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Dialog.Error(_tabs, "The name was not saved", ex.Message); }
            Reload();
        }

        private IPoseSource Source
        {
            get
            {
                if (_source == null) _source = Create();
                if (_pose < 0) _pose = FirstPose?.Invoke(_source) ?? 0;
                return _source;
            }
        }
    }
}
