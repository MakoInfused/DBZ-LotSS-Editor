using System.Windows.Controls;

namespace DBZ_LotSS_Editor.Pages
{
    public partial class GroupsPage : UserControl
    {
        public GroupsPage()
        {
            InitializeComponent();
            MusicChoice.Attach(Music, Records, true);
        }
    }
}
