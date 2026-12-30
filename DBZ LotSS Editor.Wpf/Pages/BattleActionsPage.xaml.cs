using System.Windows.Controls;
using HexTools.Core;

namespace DBZ_LotSS_Editor.Pages
{
    /// <summary>The scripts of battles which do not belong to a skill, and the parts which several scripts share.</summary>
    public partial class BattleActionsPage : UserControl
    {
        private readonly SkillScripts.BattleActionSource _source = (SkillScripts.BattleActionSource)DefinitionCatalog.Find(SkillScripts.ActionsList);

        public BattleActionsPage()
        {
            InitializeComponent();
            SkillScripts.Connect(Script);
            Records.RecordLoaded += (s, e) =>
            {
                Description.Text = _source.Describe(Records.SelectedIndex) ?? "";
                Description.Visibility = Description.Text.Length > 0 ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
                Script.Show($"Actions - {Records.RecordName}", _source.Choices(Records.SelectedIndex));
            };
            // An own copy or a longer script can change the parts.
            RomDocument.Current.Changed += (s, e) => { if (IsVisible) Dispatcher.BeginInvoke(new System.Action(_source.Update)); };
        }
    }
}
