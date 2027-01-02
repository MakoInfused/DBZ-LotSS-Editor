using System;
using System.Windows;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor.Tools
{
    public partial class PreferencesWindow : Window
    {
        public PreferencesWindow()
        {
            InitializeComponent();
            ThemeManager.Register(this);
            var settings = AppSettings.Current;
            Theme.SelectedValue = settings.Theme.ToString();
            ReopenLastFile.IsChecked = settings.ReopenLastFile;
            ReopenLastPage.IsChecked = settings.ReopenLastPage;
            CreateBackups.IsChecked = settings.CreateBackups;
            MaximumBackups.Value = settings.MaximumBackups;
            DataManagement.SelectedValue = settings.DataManagement.ToString();
            OriginalSpaceBox.SelectedValue = settings.OriginalSpace.ToString();
            Emulator.Text = settings.Emulator;
            EmulatorArguments.Text = settings.EmulatorArguments;
            AcceptButton.Click += (s, e) => Accept();
        }

        private void Accept()
        {
            var settings = AppSettings.Current;
            MaximumBackups.Accept();
            settings.Theme = (AppTheme)Enum.Parse(typeof(AppTheme), (string)Theme.SelectedValue);
            settings.ReopenLastFile = ReopenLastFile.IsChecked == true;
            settings.ReopenLastPage = ReopenLastPage.IsChecked == true;
            settings.CreateBackups = CreateBackups.IsChecked == true;
            settings.MaximumBackups = (int)MaximumBackups.Value;
            settings.DataManagement = (DataManagement)Enum.Parse(typeof(DataManagement), (string)DataManagement.SelectedValue);
            settings.OriginalSpace = (OriginalSpace)Enum.Parse(typeof(OriginalSpace), (string)OriginalSpaceBox.SelectedValue);
            settings.Emulator = Emulator.FullPath;
            settings.EmulatorArguments = EmulatorArguments.Text.Trim();
            // What is chosen here is known, also for a project without an emulator.
            if (RomFile.Project?.EmulatorPath == null) TestRom.Trust();
            settings.Save();
            ThemeManager.Apply(settings.Theme);
            DialogResult = true;
        }
    }
}
