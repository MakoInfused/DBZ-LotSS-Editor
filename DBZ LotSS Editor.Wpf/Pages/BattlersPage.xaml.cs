using System.Linq;
using System.Windows;
using System.Windows.Controls;
using HexTools.Core;
using HexTools.Wpf;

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
            BattlersSprite.FieldChanged += (s, e) => ShowForm();
            // The page lives as long as the program, so there is no need to unsubscribe.
            RomDocument.Current.Editing += (s, change) =>
            {
                if (change.Source != BattlersSprite.Field) return;
                var rom = RomDocument.Current;
                foreach (var write in BattlerForms.Changes(rom, Records.SelectedIndex, rom.Data[BattlersSprite.Field.Address])) change.AlsoWrite(write.Key, write.Value);
            };
            FixForm.Click += (s, e) =>
            {
                var source = Source("Battle Sprite");
                RomDocument.Current.Group(source, rom =>
                {
                    foreach (var write in BattlerForms.Changes(rom, Records.SelectedIndex, (int)BattlersSprite.Key)) rom.Write(source, write.Key, write.Value);
                });
                ShowForm();
            };
            Skills.Field.Loaded += (s, e) => ActionSummary.Text = _actions.Describe(Records.SelectedIndex);
        }

        private IChangeSource Source(string name) => new ChangeSource(name, $"Battlers - {Records.RecordName}");

        /// <summary>Some sprites have colors of their own, which cannot be chosen. The list of sprites says which.</summary>
        private void ShowForm()
        {
            var rom = RomDocument.Current;
            var sprites = ((DefinitionFile<SpriteItem>)DefinitionCatalog.Get("SpriteEditor.Battlers")).List;
            int index = BattlersSprite.Field.IsAvailable ? (int)BattlersSprite.Key : -1;
            var sprite = index >= 0 && index < sprites.Count ? sprites[index] : null;

            BattlePaletteField.Visibility = sprite?.FixedPalettes == null ? Visibility.Visible : Visibility.Collapsed;
            FixedPalettes.Children.Clear();
            if (sprite?.FixedPalettes != null)
            {
                string list = "PaletteEditor." + (sprite.PaletteList ?? "Battlers");
                var items = DefinitionCatalog.Find(list)?.Items;
                int number = 1;
                foreach (int address in sprite.FixedPalettes.Select(HexConvert.ToInt))
                {
                    var item = items?.FirstOrDefault(i => i.Address == address);
                    var choice = new ChoiceItem(address, item?.Name ?? "(not in the list)", 6) { List = item == null ? null : list, Index = item?.Index ?? 0 };
                    FixedPalettes.Children.Add(new HexField
                    {
                        Header = $"Battle palette {number++}",
                        Width = 340,
                        ToolTip = sprite.FixedPalette,
                        Content = new ChoiceBox { IsFixed = true, ItemsSource = new[] { choice }, SelectedItem = choice }
                    });
                }
            }

            bool isBlocked = index >= 0 && BattlerForms.IsBlocked(rom, Records.SelectedIndex, index);
            bool isComplete = index < 0 || BattlerForms.IsComplete(rom, Records.SelectedIndex);
            bool isApe = index >= 0 && BattlerForms.IsApe(rom, Records.SelectedIndex);
            var groups = isApe ? BattlerForms.FindGroupsWithOthers(rom, Records.SelectedIndex) : null;
            FixForm.Visibility = isComplete || isBlocked ? Visibility.Collapsed : Visibility.Visible;
            FormHint.Text = isBlocked ? "The game decides in another way than expected who is a great ape, probably because of another patch. So only the sprite was changed, and the battler is drawn wrong."
                : !isComplete ? "Other data of this battler does not match its sprite, so the game draws it wrong in some places."
                : groups?.Count > 0 ? $"The game can only draw great apes correctly when they fight alone. This one is with others in group {string.Join(", ", groups.Take(8).Select(g => g.ToString("X2")))}{(groups.Count > 8 ? " and more" : "")}."
                : "";
            FormProblem.Visibility = FormHint.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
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
