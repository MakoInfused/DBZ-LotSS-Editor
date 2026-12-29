using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace DBZ_LotSS_Editor.Pages
{
    /// <summary>Shown while no ROM is open.</summary>
    public partial class StartPage : UserControl
    {
        public StartPage() => InitializeComponent();

        public void ShowRecent(IEnumerable<string> paths)
        {
            var files = paths.Take(5).Select(p => new { Path = p, Name = Path.GetFileName(p), Folder = Path.GetDirectoryName(p) }).ToList();
            RecentList.ItemsSource = files;
            RecentPanel.Visibility = files.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
