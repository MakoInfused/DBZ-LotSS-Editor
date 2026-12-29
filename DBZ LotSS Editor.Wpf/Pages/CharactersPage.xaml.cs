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
        public CharactersPage()
        {
            InitializeComponent();
            Levels.Table.Rules = new LevelTableRules();
            Records.SelectionChanged += (s, e) => ShowOptions();
            // The table has one row per level.
            MaxLevel.ValueEntered += (s, e) => FieldHost.Reload(Levels);
            ExportLevels.Click += (s, e) => Export();
        }

        private void ShowOptions()
        {
            int index = Records.SelectedIndex;
            if (index < 0 || index >= Definitions.Characters.List.Count) return;
            var character = Definitions.Characters.List[index];
            BattlerScope.Visibility = character.CanBattle ? Visibility.Visible : Visibility.Collapsed;
            TransformationScope.Visibility = character.CanTransform ? Visibility.Visible : Visibility.Collapsed;
            LevelsCard.Visibility = character.CanLevel ? Visibility.Visible : Visibility.Collapsed;

            var notes = new List<string>();
            if (!character.CanBattle) notes.Add("This character cannot battle.");
            if (!character.CanTransform) notes.Add("This character cannot transform.");
            if (!character.CanLevel) notes.Add("This character cannot level up. Its stats are those of the battler selected as the base form.");
            Notes.Text = string.Join(" ", notes);
        }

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
