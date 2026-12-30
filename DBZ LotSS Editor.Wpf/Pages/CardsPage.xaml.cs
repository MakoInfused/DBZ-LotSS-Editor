using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor.Pages
{
    /// <summary>The symbols of the cards, their values, and the card itself.</summary>
    public partial class CardsPage : UserControl
    {
        private const string Palettes = "PaletteEditor.System";
        private readonly DispatcherTimer _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        private bool _loading;

        public CardsPage()
        {
            InitializeComponent();
            Sheet.ExportName = () => ExportNames.Create(CardPoses.ListName, Records);
            foreach (var box in new[] { Attack, Defense })
            {
                box.ItemsSource = Enumerable.Range(0, CardPoses.Values).Select(CardPoses.ValueName).ToList();
                box.SelectedIndex = 0;
                box.SelectionChanged += (s, e) => ShowCard();
            }
            Symbol.ItemsSource = DefinitionCatalog.Find(CardPoses.Symbols).Items.Select(i => i.Name).ToList();
            Symbol.SelectedIndex = 0;
            Symbol.SelectionChanged += (s, e) => ShowCard();
            PreviousButton.Click += (s, e) => Step(-1);
            NextButton.Click += (s, e) => Step(1);
            Play.Click += (s, e) => _timer.IsEnabled = Play.IsChecked == true;
            _timer.Tick += (s, e) =>
            {
                // Stops by itself when the user goes somewhere else.
                if (Steps.IsVisible) Step(1);
                else Play.IsChecked = _timer.IsEnabled = false;
            };
            var tabs = new PoseTabs(Tabs, Assembly, Sheet, null)
            {
                Create = () => new CardPoses(Records.SelectedIndex, Records.RecordName),
                OpenPose = pose =>
                {
                    if (ValueBox != null) ValueBox.SelectedIndex = pose;
                    Tabs.SelectedIndex = 0;
                }
            };
            int shown = -1;
            Records.RecordLoaded += (s, e) =>
            {
                ShowCard();
                if (shown == Records.SelectedIndex) tabs.Reload();
                else tabs.Reset();
                shown = Records.SelectedIndex;
            };
            // The pictures and colors can be changed on other tabs and pages.
            RomDocument.Current.Changed += (s, e) => { if (IsVisible) ShowCard(); };
            IsVisibleChanged += (s, e) => { if (IsVisible) ShowCard(); };
            PaletteChoice.SelectionChanged += (s, e) =>
            {
                if (_loading || !(PaletteChoice.SelectedItem is ChoiceItem choice)) return;
                CardPoses.WritePalette(new ChangeSource("Palette of the symbol", $"Cards - {Records.RecordName}"), Records.SelectedIndex, (int)choice.Key);
                tabs.Reload();
            };
        }

        private CardPart Part => CardPoses.PartOf(Records.SelectedIndex);

        /// <summary>The box with the pictures of this entry, when it has more than one.</summary>
        private ComboBox ValueBox => Part == CardPart.Attack ? Attack : Part == CardPart.Defense ? Defense : null;

        private void Step(int direction)
        {
            if (ValueBox is ComboBox box) box.SelectedIndex = (box.SelectedIndex + direction + CardPoses.Values) % CardPoses.Values;
        }

        private static Visibility When(bool isVisible) => isVisible ? Visibility.Visible : Visibility.Collapsed;

        private void ShowCard()
        {
            if (!RomDocument.Current.IsOpen || Records.SelectedIndex < 0) return;
            bool isSymbol = Part == CardPart.Symbol, isWhole = Part == CardPart.Empty || Part == CardPart.Back;
            var card = isWhole ? CardPoses.DrawSymbol(Records.SelectedIndex) : CardPoses.DrawCard(isSymbol ? Records.SelectedIndex : Symbol.SelectedIndex, Attack.SelectedIndex, Defense.SelectedIndex);
            Preview.Source = card == null ? null : ImageFile.ToBitmap(card);
            Controls.Visibility = When(!isWhole);
            SymbolField.Visibility = When(!isSymbol);
            Steps.Visibility = When(ValueBox != null);
            PaletteField.Visibility = When(isSymbol);
            Hint.Text = (isSymbol ? "" : Part == CardPart.Back ? "The back is the same for all cards, without values or a symbol. " : "The values and the empty card always have the palette of the card border. ")
                + "To draw another picture, use the Spritesheet tab: export it, edit it and import it again.";
            if (!isSymbol) return;
            _loading = true;
            int first = GameLayout.Get("Cards.Palettes");
            // The game loads 8 palettes with 4 colors, one after the other.
            var choices = Enumerable.Range(0, 8).Select(i =>
            {
                var item = DefinitionCatalog.Find(Palettes)?.Items.FirstOrDefault(p => p.Address == first + i * 8);
                return new ChoiceItem(i, item?.Name ?? "(not in the list)", 1) { List = item == null ? null : Palettes, Index = item?.Index ?? 0 };
            }).ToList();
            PaletteChoice.ItemsSource = choices;
            PaletteChoice.SelectedItem = choices.FirstOrDefault(c => c.Key == CardPoses.ReadPalette(Records.SelectedIndex));
            _loading = false;
        }
    }
}
