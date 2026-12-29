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
            SkipWarnings.IsChecked = settings.SkipExperimentalWarnings;
            DataManagement.SelectedValue = settings.DataManagement.ToString();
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
            settings.SkipExperimentalWarnings = SkipWarnings.IsChecked == true;
            settings.DataManagement = (DataManagement)Enum.Parse(typeof(DataManagement), (string)DataManagement.SelectedValue);
            settings.Save();
            ExperimentalPanel.SkipWarnings = settings.SkipExperimentalWarnings;
            ThemeManager.Apply(settings.Theme);
            DialogResult = true;
        }
    }
}
