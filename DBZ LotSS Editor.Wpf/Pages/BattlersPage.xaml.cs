using System.Windows;
using System.Windows.Controls;
using HexTools.Core;

namespace DBZ_LotSS_Editor.Pages
{
    public partial class BattlersPage : UserControl
    {
        private readonly BattlerActions _actions = new BattlerActions(RomDocument.Current, Definitions.BattlerActions);
        private bool _loading;

        public BattlersPage()
        {
            InitializeComponent();
            TurnProfile.ItemsSource = _actions.TurnProfiles;
            SelectorProfile.ItemsSource = BattlerActions.SelectorProfiles;
            TurnProfile.SelectionChanged += (s, e) =>
            {
                if (!_loading) _actions.WriteTurnProfile(Source("Turn Profile"), Records.SelectedIndex, TurnProfile.SelectedIndex);
            };
            SelectorProfile.SelectionChanged += (s, e) =>
            {
                if (_loading) return;
                _actions.WriteSelectorProfile(Source("Action Selector Profile"), Records.SelectedIndex, SelectorProfile.SelectedIndex);
                ActionSummary.Text = _actions.Describe(Records.SelectedIndex);
            };
            Records.RecordLoaded += (s, e) => ShowActions();
            BattlersSprite.Field.Loaded += (s, e) => ShowFixedPalette();
            Skills.Field.Loaded += (s, e) => ActionSummary.Text = _actions.Describe(Records.SelectedIndex);
        }

        private IChangeSource Source(string name) => new ChangeSource(name, $"Battlers - {Records.RecordName}");

        /// <summary>Some sprites have colors of their own. The list of sprites says which.</summary>
        private void ShowFixedPalette()
        {
            var sprites = ((DefinitionFile<SpriteItem>)DefinitionCatalog.Get("SpriteEditor.Battlers")).List;
            int index = BattlersSprite.Field.IsAvailable ? RomDocument.Current.Data[BattlersSprite.Field.Address] : -1;
            string reason = index >= 0 && index < sprites.Count ? sprites[index].FixedPalette : null;
            BattlePaletteField.IsEnabled = reason == null;
            BattlePaletteField.ToolTip = FixedReason.Text = reason;
            FixedPaletteList.Show(index);
            FixedColors.Visibility = FixedPaletteList.HasPalettes ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ShowActions()
        {
            _loading = true;
            TurnProfile.SelectedIndex = _actions.ReadTurnProfile(Records.SelectedIndex);
            TurnProfile.IsEnabled = TurnProfile.SelectedIndex >= 0;
            SelectorProfile.SelectedIndex = _actions.ReadSelectorProfile(Records.SelectedIndex);
            SelectorProfile.IsEnabled = SelectorProfile.SelectedIndex >= 0;
            ActionSummary.Text = _actions.Describe(Records.SelectedIndex);
            _loading = false;
        }
    }
}
