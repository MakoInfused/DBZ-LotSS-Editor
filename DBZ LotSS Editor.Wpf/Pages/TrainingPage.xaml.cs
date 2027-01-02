using System.Linq;
using System.Windows;
using System.Windows.Controls;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor.Pages
{
    /// <summary>The houses where the party can train. The program has their numbers, and all others with a trainer share the last row. See Documents/battle-data.md.</summary>
    public partial class TrainingPage : UserControl
    {
        // The program compares with one number after the other.
        private const int HouseDistance = 6;

        public TrainingPage()
        {
            InitializeComponent();
            Records.RecordLoaded += (s, e) => ShowUses();
            IsVisibleChanged += (s, e) => { if (IsVisible) ShowUses(); };
            Uses.ValueEntered += (s, e) =>
            {
                var work = new RomWorkspace();
                work.Write(GameLayout.Get("Training.Uses") + MapOf(Records.SelectedIndex), new[] { (byte)Uses.Value });
                work.Commit(new ChangeSource("Trainings", $"Training - {Records.RecordName}"));
                ShowUses();
            };
        }

        private static byte Read(int address) => RomDocument.Current.Data[RomDocument.Current.HeaderSize + address];

        private static int MapOf(int house) => Read(GameLayout.Get("Training.HouseMaps") + Read(GameLayout.Get("Training.Houses") + house * HouseDistance));

        private void ShowUses()
        {
            int index = Records.SelectedIndex;
            var houses = DefinitionCatalog.Find("Training").Items;
            if (!RomDocument.Current.IsOpen || index < 0) return;
            // The last row is for all houses which the program does not ask for.
            bool isOther = index == houses.Count - 1;
            UsesField.Visibility = isOther ? Visibility.Collapsed : Visibility.Visible;
            if (isOther)
            {
                UsesHint.Text = "These enemies are in all other houses with a trainer: 0A, 5A, 5C, 81, 92 and 93 in the original game.";
                return;
            }
            int map = MapOf(index);
            Uses.Value = Read(GameLayout.Get("Training.Uses") + map);
            string name = DefinitionCatalog.Find("Maps").Items.ElementAtOrDefault(map)?.Name ?? $"map {map:X2}";
            var others = houses.Take(houses.Count - 1).Where(h => h.Index != index && MapOf(h.Index) == map).Select(h => h.Name).ToList();
            UsesHint.Text = $"This is the number for the whole map “{name}”" + (others.Count == 0 ? "." : $", so it is shared with {string.Join(" and ", others)}.");
        }
    }
}
