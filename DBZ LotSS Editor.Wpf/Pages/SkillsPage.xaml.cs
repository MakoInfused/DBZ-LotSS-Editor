using System.Windows.Controls;

namespace DBZ_LotSS_Editor.Pages
{
    public partial class SkillsPage : UserControl
    {
        public SkillsPage()
        {
            InitializeComponent();
            ScriptLink.Connect(ScriptPointer, Script, 0x1E, 0);
        }
    }
}
