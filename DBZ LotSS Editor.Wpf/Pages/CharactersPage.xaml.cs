using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using HexTools.Core;
using HexTools.Wpf;
using Microsoft.Win32;

namespace DBZ_LotSS_Editor.Pages
{
    public partial class CharactersPage : UserControl
    {
        private const int FirstLevels = 48;

        /// <summary>True while the page shows values, which is not a change by the user.</summary>
        private bool _isLoading;

        public CharactersPage()
        {
            InitializeComponent();
            Levels.Table.Rules = new LevelTableRules();
            Records.SelectionChanged += (s, e) => ShowOptions();
            // Also after somebody else leads a map.
            Records.RecordLoaded += (s, e) => ShowMapSprites();
            Records.RecordLoaded += (s, e) => ShowOptions();
            MaxLevel.ValueEntered += (s, e) => SetLevels((int)MaxLevel.Value, LevelTables.ReadLength(Records.SelectedIndex), "Max level");
            TableRows.ValueEntered += (s, e) => EnterRows((int)TableRows.Value);
            OwnLevels.Click += (s, e) => ChangeTable();
            ExportLevels.Click += (s, e) => Export();
            Fights.SelectionChanged += (s, e) => { if (!_isLoading) Change("Fights", source => LevelTables.SetFighting(source, Records.SelectedIndex, (LevelTables.Fighting)Fights.SelectedIndex)); };
            Transformation.SelectionChanged += (s, e) =>
            {
                if (!_isLoading && Transformation.SelectedItem is ChoiceItem battler) Change("Transformation", source => LevelTables.SetTransformation(source, Records.SelectedIndex, (int)battler.Key));
            };
            ChangeTransformation.Click += (s, e) => AddOrRemoveTransformation();
            StartsInBattle.Click += (s, e) => SetTrigger();
            AfterLoss.Click += (s, e) => SetTrigger();
            TriggerLevel.ValueEntered += (s, e) => SetTrigger();
            TriggerGroup.SelectionChanged += (s, e) => { if (!_isLoading) SetTrigger(); };
            AddSprite.Click += (s, e) => ChooseSprite();
        }

        private void ShowOptions()
        {
            int index = Records.SelectedIndex;
            if (index < 0 || index >= Definitions.Characters.List.Count) return;
            _isLoading = true;
            try
            {
                var fights = LevelTables.ReadFighting(index);
                Fights.SelectedIndex = (int)fights;
                BattlerScope.Visibility = LevelTables.CanChangeBaseForm(index) ? Visibility.Visible : Visibility.Collapsed;
                BattleHint.Text = LevelTables.CanChangeBaseForm(index) ? "" : "The base form can be changed as soon as this character fights.";
                ShowTransformation(index);
                ShowLevels(index);
            }
            finally { _isLoading = false; }
            foreach (var hint in new[] { BattleHint, TransformationHint, LevelHint }) hint.Visibility = hint.Text == "" ? Visibility.Collapsed : Visibility.Visible;
        }

        private void ShowTransformation(int index)
        {
            int battler = LevelTables.ReadTransformation(index);
            var trigger = LevelTables.ReadTrigger(index);
            // The number 0 means that there is no transformation.
            Transformation.ItemsSource = Choices.Create("Battlers", AddressFormat.Index, 2, null).Where(i => i.Key != 0).ToList();
            Transformation.SelectedItem = Transformation.Items.Cast<ChoiceItem>().FirstOrDefault(i => i.Key == battler);
            TransformationFields.Visibility = battler >= 0 ? Visibility.Visible : Visibility.Collapsed;
            ChangeTransformation.Content = battler >= 0 ? "Remove" : "Add a transformation…";
            ChangeTransformation.ToolTip = battler >= 0 ? "This character does not transform anymore, not even in the story. The row of the level table for it is removed." : "Choose the battler which this character turns into. The level table gets a row with values for it. Needs the expanded storage.";
            StartsInBattle.IsChecked = trigger != null;
            TriggerFields.Visibility = trigger != null ? Visibility.Visible : Visibility.Collapsed;
            if (trigger != null)
            {
                TriggerGroup.ItemsSource = Choices.Create("Groups", AddressFormat.Index, 2, null);
                TriggerGroup.SelectedItem = TriggerGroup.Items.Cast<ChoiceItem>().FirstOrDefault(i => i.Key == trigger.Group);
                TriggerLevel.Value = trigger.Level;
                AfterLoss.IsChecked = trigger.AfterLoss;
            }
            TransformationHint.Text = battler < 0 ? "This character cannot transform."
                : trigger != null ? "" : index == Piccolo ? "A scene of the story starts it." : "Nothing in the original game starts it.";
        }

        private static string DescribeForeignRows() => LevelTables.IsMoved
            ? " Their numbers are the rest of something else which an older version of the editor stored there. You can set them to 0."
            : " Their numbers are no levels: an older version of the editor stored something else there, for example a longer name. It can still be in use, so do not change them.";

        private void ShowLevels(int index)
        {
            int levels = LevelTables.ReadLevels(index), rows = LevelTables.ReadLength(index);
            bool transforms = LevelTables.HasTransformedRow(index);
            MaxLevel.Value = levels;
            TableRows.Value = rows;
            LevelFields.Visibility = Levels.Visibility = ExportLevels.Visibility = levels > 0 ? Visibility.Visible : Visibility.Collapsed;
            LevelHint.Text = levels == 0 ? "This character has no levels. The values are those of the base form." + (LevelTables.HasHealth(index) ? "" : " It has no health, so enter values for it under Database: Battlers, or create a level table.")
                : transforms ? $"Row {rows} has the values of the transformation. " + (rows - 1 > levels ? $"The rows {levels + 1} to {rows - 1} are not used." : "Experience never leads there.")
                : rows > levels ? $"Experience only leads to level {levels}. The rows behind it are not used." : "";
            if (levels > 0 && LevelTables.Lowest(index) > 1)
                LevelHint.Text = $"{LevelHint.Text} The game never uses the rows 1 to {LevelTables.Lowest(index) - 1}.{(LevelTables.HasForeignRows(index) ? DescribeForeignRows() : "")}".Trim();
            OwnLevels.Content = levels == 0 ? "Create a level table" : "Remove the level table";
            OwnLevels.ToolTip = levels == 0 ? "Gives this character levels of his own. The table starts with the values of the base form, and needs the expanded storage." : "This character does not get levels anymore and has the values of the base form. The same as a max level of 0. Needs the expanded storage.";
        }

        /// <summary>Its transformation is a part of the story.</summary>
        private const int Piccolo = 2;

        private void Change(string name, Action<IChangeSource> change)
        {
            try { change(new ChangeSource(name, $"Characters - {Records.RecordName}")); }
            catch (InvalidOperationException ex) { Dialog.Error(this, "This was not changed", ex.Message); }
            FieldHost.Reload(Records);
        }

        private void ChangeTable()
        {
            if (LevelTables.ReadLevels(Records.SelectedIndex) == 0) SetLevels(FirstLevels, FirstLevels, "Level table");
            else SetLevels(0, 0, "Level table");
        }

        private void EnterRows(int rows)
        {
            int index = Records.SelectedIndex, highest = rows - (LevelTables.HasTransformedRow(index) ? 1 : 0);
            // A shorter table has fewer levels, and there has to be at least one.
            SetLevels(rows == 0 ? 0 : Math.Max(LevelTables.Lowest(index), Math.Min(LevelTables.ReadLevels(index), highest)), rows, "Rows in the table");
        }

        private void SetLevels(int levels, int rows, string name)
        {
            int index = Records.SelectedIndex;
            if ((levels == 0 || rows == 0) && LevelTables.ReadLevels(index) > 0 && !Dialog.Confirm(this, "Remove the level table?", $"{Records.RecordName} does not get levels anymore and has the values of the base form. If that has none yet, it gets the ones of the first level. You can undo this.", "Remove"))
            {
                ShowOptions();
                return;
            }
            Change(name, source => LevelTables.SetLevels(source, index, levels, rows));
        }

        private void AddOrRemoveTransformation()
        {
            int index = Records.SelectedIndex;
            if (LevelTables.ReadTransformation(index) >= 0)
            {
                if (!Dialog.Confirm(this, "Remove the transformation?", $"{Records.RecordName} does not transform anymore, not even in the story, and the last row of the level table is removed. You can undo this.", "Remove")) return;
                Change("Transformation", source => LevelTables.SetTransformation(source, index, -1));
                return;
            }
            var items = ((IEnumerable<ChoiceItem>)Transformation.ItemsSource).ToList();
            long? battler = ItemPicker.Ask(this, "Turns into", view => ItemPictures.CreateList(items), -1, key => items.FirstOrDefault(i => i.Key == key)?.KeyText);
            if (battler != null) Change("Transformation", source => LevelTables.SetTransformation(source, index, (int)battler));
        }

        private void SetTrigger()
        {
            var before = LevelTables.ReadTrigger(Records.SelectedIndex);
            var trigger = StartsInBattle.IsChecked != true ? null
                : before == null ? new LevelTables.Trigger { Level = 1 }
                : new LevelTables.Trigger { Group = (int)((TriggerGroup.SelectedItem as ChoiceItem)?.Key ?? before.Group), Level = (int)TriggerLevel.Value, AfterLoss = AfterLoss.IsChecked == true };
            Change("Start of the transformation", source => LevelTables.SetTrigger(source, Records.SelectedIndex, trigger));
        }

        #region Map sprites

        private static List<SpriteItem> AllSprites => ((DefinitionFile<SpriteItem>)DefinitionCatalog.Get(MapLeaders.Sprites)).List.ToList();
        private CharacterItem Character => Definitions.Characters.List[Records.SelectedIndex];

        /// <summary>The game does not know which sprite belongs to a character, so the list of characters says it.</summary>
        private void ShowMapSprites()
        {
            MapSprites.Children.Clear();
            MapHint.Text = "";
            int index = Records.SelectedIndex;
            if (index < 0 || index >= Definitions.Characters.List.Count || !RomDocument.Current.IsOpen) return;

            var sprites = AllSprites;
            var shown = (Character.MapSprites ?? new List<string>()).Select(HexConvert.ToInt).Select(a => sprites.FindIndex(s => HexConvert.ToInt(s.Offset) == a)).Where(i => i >= 0).ToList();
            var leaders = Enumerable.Range(0, DefinitionCatalog.Find(MapLeaders.ListName).Items.Count).ToDictionary(l => l, MapLeaders.FindSprite);
            foreach (int i in shown)
            {
                var choice = new ChoiceItem(sprites[i].Address, sprites[i].Name, 6) { List = MapLeaders.Sprites, Index = i };
                var remove = new Button { Content = "Remove", VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 24, 12), ToolTip = "Removes the link from this character. The sprite itself and the ROM do not change." };
                remove.Click += (s, e) => SetSprites(shown.Where(o => o != i));
                bool walks = leaders.ContainsValue(i);
                MapSprites.Children.Add(new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Children =
                    {
                        new HexField
                        {
                            Header = shown.Count == 1 ? "Map sprite" : $"Map sprite {shown.IndexOf(i) + 1}",
                            Width = 340,
                            ToolTip = DescribeSprite(sprites[i], walks),
                            Content = new ChoiceBox { IsFixed = true, ItemsSource = new[] { choice }, SelectedItem = choice }
                        },
                        remove
                    }
                });
            }
            if (shown.Count == 0)
            {
                MapHint.Text = "No sprite on the maps is linked to this character.";
                return;
            }
            int leader = leaders.Where(l => shown.Contains(l.Value)).Select(l => (int?)l.Key).FirstOrDefault() ?? -1;
            int maps = leader < 0 ? 0 : MapLeaders.CountMaps(leader);
            MapHint.Text = leader < 0 ? "This character can only be seen in scenes or standing around. Only Goku, Gohan and Piccolo can walk around on the maps."
                : $"Walks around on {maps} {(maps == 1 ? "map" : "maps")}, no matter who is in the party. Who it is on which map can be changed under Database: Maps.";
        }

        private static string DescribeSprite(SpriteItem sprite, bool walks)
        {
            const string why = "The game loads its graphics in sheets. Some characters have a sheet for walking and more pictures for scenes in a second one, others are only in one, often together with somebody else.";
            var frames = sprite.Frames?.Select(f => f.Name).Where(n => !string.IsNullOrEmpty(n)).Distinct().ToList() ?? new List<string>();
            return (walks ? "The sheet for walking around on the maps." : "A sheet for scenes and for standing around.")
                + (frames.Count > 0 ? $"\nIt has: {string.Join(", ", frames)}." : "") + $"\n\n{why}\n\nThis is only a link, so that you find the graphics. The pencil opens them, and there they can be changed.";
        }

        private void ChooseSprite()
        {
            var linked = (Character.MapSprites ?? new List<string>()).Select(HexConvert.ToInt).ToList();
            var sprites = AllSprites;
            var items = Choices.Create(MapLeaders.Sprites, AddressFormat.PC, 6, null).Where(i => !linked.Contains(HexConvert.ToInt(sprites[i.Index].Offset))).ToList();
            long? chosen = ItemPicker.Ask(this, "Sprite on the maps", view => ItemPictures.CreateList(items), -1, key => items.FirstOrDefault(i => i.Key == key)?.KeyText);
            if (chosen == null) return;
            SetSprites(linked.Select(a => sprites.FindIndex(s => HexConvert.ToInt(s.Offset) == a)).Where(i => i >= 0).Concat(new[] { items.First(i => i.Key == chosen).Index }));
        }

        public void SetSprites(IEnumerable<int> indexes)
        {
            var sprites = AllSprites;
            Character.MapSprites = indexes.Select(i => sprites[i].Offset).ToList();
            try { Definitions.Characters.Commit(); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Dialog.Error(this, "The list of characters could not be saved", ex.Message); }
            ShowMapSprites();
        }

        #endregion

        private void Export()
        {
            var dialog = new SaveFileDialog { Title = "Export levels", Filter = "CSV file|*.csv", FileName = Records.RecordName + ".csv" };
            if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
            var lines = new List<string> { "Level," + string.Join(",", Levels.Fields.Select(f => f.Header)) };
            lines.AddRange(Levels.Table.Rows.Select(r => r.Number + "," + string.Join(",", r.Values.Select(v => v.ToString(CultureInfo.InvariantCulture)))));
            try { File.WriteAllLines(dialog.FileName, lines); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Dialog.Error(this, "The levels could not be exported", ex.Message); }
        }
    }
}
