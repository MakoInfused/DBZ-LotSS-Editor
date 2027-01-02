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
            Levels.Fields[0].FindHighByte = (character, row) =>
            {
                var rom = RomDocument.Current;
                int address = BattlePowerOptions.FindLevelByte(rom.Data, rom.HeaderSize, character, row);
                return address < 0 ? (int?)null : rom.HeaderSize + address;
            };
            Records.SelectionChanged += (s, e) => ShowOptions();
            // Also after somebody else leads a map.
            Records.RecordLoaded += (s, e) => ShowMapSprites();
            Records.RecordLoaded += (s, e) => ShowOptions();
            MaxLevel.ValueEntered += (s, e) => EnterMaxLevel((int)MaxLevel.Value);
            TableRows.ValueEntered += (s, e) => EnterRows((int)TableRows.Value);
            OwnLevels.Click += (s, e) => ChangeTable();
            ExportLevels.Click += (s, e) => Export();
            AddStage.Click += (s, e) => ChooseStage();
            Fights.SelectionChanged += (s, e) => { if (!_isLoading) Change("Fights", source => LevelTables.SetFighting(source, Records.SelectedIndex, (LevelTables.Fighting)Fights.SelectedIndex)); };
            AddStep.Click += (s, e) => ChooseStep();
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
            var steps = LevelTables.ReadSteps(index);
            StepList.Children.Clear();
            for (int i = 0; i < steps.Count; i++)
                StepList.Children.Add(new TransformationCard(index, i, Change, i > 0 ? "Only a skill or an item can start it." : index == Piccolo ? "A scene of the story starts it." : "Nothing in the original game starts it.") { Margin = new Thickness(0, 0, 0, 8) });
            AddStep.Content = steps.Count == 0 ? "Add a transformation…" : "Add the next transformation…";
            AddStep.ToolTip = steps.Count == 0 ? "Choose the battler which this character turns into. The level table gets a row with values for it." : "Choose what the last form turns into. It gets its own values and levels behind the ones of the form before it.";
            TransformationHint.Text = steps.Count == 0 ? "This character cannot transform." : "";
        }

        private static string DescribeForeignRows(int index) => LevelTables.IsMoved(index)
            ? " Their numbers are the rest of something else which an older version of the editor stored there. You can set them to 0."
            : " Their numbers are no levels: an older version of the editor stored something else there, for example a longer name. It can still be in use, so do not change them.";

        private void ShowLevels(int index)
        {
            int levels = LevelTables.ReadLevels(index), rows = LevelTables.ReadLength(index);
            bool transforms = LevelTables.HasTransformedRow(index);
            MaxLevel.Value = levels;
            int total = LevelTables.ReadTotalLength(index), needed = LevelTables.ReadNeededLength(index);
            TableRows.Minimum = needed;
            TableRows.Maximum = LevelTables.MaximumLevel + (transforms ? 1 : 0);
            TableRows.Value = total;
            ShowStages(index, levels);
            LevelFields.Visibility = Levels.Visibility = ExportLevels.Visibility = levels > 0 ? Visibility.Visible : Visibility.Collapsed;
            LevelHint.Text = levels == 0 ? "This character has no levels. The values are those of the base form." + (LevelTables.HasHealth(index) ? "" : " It has no health, so enter values for it under Database: Battlers, or create a level table.")
                : transforms ? $"Row {rows} has the values of the transformation." + (rows - 1 > levels ? $" {NameRows(levels + 1, rows - 1)} not used." : ReadsStages(index) ? "" : " Experience never leads there.")
                : "";
            int first = transforms ? rows : levels;
            if (levels > 0 && needed > first) LevelHint.Text = $"{LevelHint.Text} {NameRows(first + 1, needed)} for the battlers in the list above.".Trim();
            var next = LevelTables.ReadSteps(index).Skip(1).Select(s => s.Row.ToString()).ToList();
            if (next.Count > 0 && levels > 0) LevelHint.Text += next.Count == 1 ? $" Row {next[0]} has the values of the next transformation." : $" The rows {string.Join(", ", next)} have the values of the next transformations.";
            if (levels > 0 && total > needed) LevelHint.Text = $"{LevelHint.Text} {NameRows(needed + 1, total)} not used: nobody reaches a level above {needed}.".Trim();
            if (levels > 0 && LevelTables.Lowest(index) > 1)
                LevelHint.Text = $"{LevelHint.Text} The game never uses the rows 1 to {LevelTables.Lowest(index) - 1}.{(LevelTables.HasForeignRows(index) ? DescribeForeignRows(index) : "")}".Trim();
            OwnLevels.Content = levels == 0 ? "Create a level table" : "Remove the level table";
            OwnLevels.ToolTip = levels == 0 ? $"Gives this character levels of their own. The table starts with the values of the base form, and needs some space in the ROM." : $"This character does not get levels anymore and has the values of the base form. The same as a max level of 0.";
        }

        private static string NameRows(int first, int last) => first == last ? $"Row {first} is" : $"The rows {first} to {last} are";

        private static bool ReadsStages(int index) => LevelTables.ReadStages(index).Count > 0;

        private static List<ChoiceItem> Battlers => Choices.Create("Battlers", AddressFormat.Index, 2, null).ToList();

        /// <summary>One row for every battler with more levels, the lowest first.</summary>
        private void ShowStages(int index, int levels)
        {
            StageFields.Visibility = levels > 0 ? Visibility.Visible : Visibility.Collapsed;
            StageList.Children.Clear();
            if (levels == 0) return;
            var battlers = Battlers;
            foreach (var stage in LevelTables.ReadStages(index).OrderBy(s => s.MaxLevel))
            {
                var battler = new ChoiceBox { ItemsSource = battlers, SelectedItem = battlers.FirstOrDefault(b => b.Key == stage.Battler) };
                var level = new NumberBox { Minimum = 1, Maximum = LevelTables.MaximumLevel, Value = stage.MaxLevel };
                var remove = new Button { Content = "Remove", VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 12), ToolTip = "This battler does not get more levels anymore. Rows of the table which nobody reaches then are removed." };
                battler.SelectionChanged += (s, e) => { if (!_isLoading && battler.SelectedItem is ChoiceItem item) ChangeStage(stage, (int)item.Key, stage.MaxLevel); };
                level.ValueEntered += (s, e) => ChangeStage(stage, stage.Battler, (int)level.Value);
                remove.Click += (s, e) => SetStages(LevelTables.ReadStages(Records.SelectedIndex).Where(t => t.Battler != stage.Battler));
                var row = new WrapPanel();
                row.Children.Add(new HexField { Header = "As this battler", Width = 300, Content = battler, ToolTip = "The character has to be this battler. A change for only one attack does not count." });
                row.Children.Add(new HexField { Header = "Can reach level", Content = level, ToolTip = "The highest level which this character can reach with experience as this battler" });
                row.Children.Add(remove);
                StageList.Children.Add(row);
            }
        }

        private void ChangeStage(LevelStage stage, int battler, int level) => SetStages(LevelTables.ReadStages(Records.SelectedIndex)
            .Select(s => s.Battler == stage.Battler ? new LevelStage { Character = s.Character, Battler = battler, MaxLevel = level } : s));

        private void SetStages(IEnumerable<LevelStage> stages)
        {
            int index = Records.SelectedIndex;
            var list = stages.ToList();
            Change("Levels of another battler", source => LevelTables.SetStages(source, index, list));
        }

        private void ChooseStage()
        {
            int index = Records.SelectedIndex, form = LevelTables.ReadTransformation(index);
            var stages = LevelTables.ReadStages(index);
            var items = Battlers;
            // The transformation is what most need first.
            long? battler = ItemPicker.Ask(this, "More levels as", view => ItemPictures.CreateList(items), stages.Any(s => s.Battler == form) ? -1 : form, key => items.FirstOrDefault(i => i.Key == key)?.KeyText);
            if (battler == null) return;
            int highest = Math.Max(LevelTables.ReadLength(index), stages.Select(s => s.MaxLevel).DefaultIfEmpty(0).Max());
            stages.Add(new LevelStage { Character = index, Battler = (int)battler, MaxLevel = Math.Min(LevelTables.MaximumLevel, highest + 10) });
            SetStages(stages);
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

        private void EnterMaxLevel(int level)
        {
            int index = Records.SelectedIndex, rows = LevelTables.ReadLength(index);
            // A transformation which starts right behind the max level stays there.
            bool follows = level > 0 && LevelTables.HasTransformedRow(index) && rows == LevelTables.ReadLevels(index) + 1;
            SetLevels(level, follows ? level + 1 : rows, "Max level");
        }

        private void EnterRows(int rows)
        {
            int index = Records.SelectedIndex;
            Change("Rows in the table", source => LevelTables.SetRows(source, index, rows));
        }

        private void SetLevels(int levels, int rows, string name)
        {
            int index = Records.SelectedIndex;
            if ((levels == 0 || rows == 0) && LevelTables.ReadLevels(index) > 0 && !Dialog.Confirm(this, "Remove the level table?", $"{Records.RecordName} does not get levels anymore and has the values of the base form. If that has none yet, it gets the ones of the first level.{(NewCharacters.IsNew(index) || LevelTables.CanRestore(index) ? "" : " The values of the original game are not in the ROM anymore, so a new table later starts with the ones of somebody else.")} You can undo this.", "Remove"))
            {
                ShowOptions();
                return;
            }
            Change(name, source => LevelTables.SetLevels(source, index, levels, rows));
        }

        private void ChooseStep()
        {
            int index = Records.SelectedIndex;
            var steps = LevelTables.ReadSteps(index);
            // The number 0 means that there is no transformation.
            var items = Battlers.Where(b => b.Key != 0 && steps.All(s => s.Battler != b.Key)).ToList();
            long? battler = ItemPicker.Ask(this, "Turns into", view => ItemPictures.CreateList(items), -1, key => items.FirstOrDefault(i => i.Key == key)?.KeyText);
            if (battler == null) return;
            Change("Transformation", source =>
            {
                if (steps.Count == 0) LevelTables.SetTransformation(source, index, (int)battler);
                else LevelTables.AddStep(source, index, (int)battler);
            });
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
