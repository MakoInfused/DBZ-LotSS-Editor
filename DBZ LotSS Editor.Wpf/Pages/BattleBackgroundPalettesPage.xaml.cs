using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor.Pages
{
    /// <summary>The colors of the backgrounds in battles.</summary>
    public partial class BattleBackgroundPalettesPage : UserControl
    {
        public const string ListName = "BattleBackgroundPalettes";

        public BattleBackgroundPalettesPage()
        {
            InitializeComponent();
            Front.ExportName = () => ExportNames.Create(ListName, Records) + "_Front";
            Back.ExportName = () => ExportNames.Create(ListName, Records) + "_Back";
            Own.Click += (s, e) => SetOwn();
            Records.SelectionChanged += (s, e) => FindPlace();
            Records.RecordLoaded += (s, e) => Show();
            // Own colors are at another address. The page lives as long as the program.
            RomDocument.Current.Changed += (s, e) => { if (IsVisible) Reload(); };
            IsVisibleChanged += (s, e) => { if (IsVisible && RomDocument.Current.IsOpen) Reload(); };
        }

        private bool IsReady => RomDocument.Current.IsOpen && Records.SelectedIndex >= 0;

        private void Reload()
        {
            FindPlace();
            FieldHost.Reload(Records);
        }

        private void FindPlace()
        {
            var rom = RomDocument.Current;
            if (!IsReady) return;
            FrontPlace.Offset = BattleBackgrounds.PaletteAddress(rom.Data, rom.HeaderSize, Records.SelectedIndex, false);
            BackPlace.Offset = BattleBackgrounds.PaletteAddress(rom.Data, rom.HeaderSize, Records.SelectedIndex, true);
        }

        private void Show()
        {
            if (!IsReady) return;
            var rom = RomDocument.Current;
            var names = DefinitionCatalog.Find(ListName).Items;
            var users = new[] { false, true }.SelectMany(b => BattleBackgrounds.FindUsers(rom.Data, rom.HeaderSize, Records.SelectedIndex, b)).Distinct().OrderBy(i => i)
                .Select(i => new Reference { Name = $"{i:X2}: {names[i].Name}", Open = () => EditLink.Open(ListName, i) }).ToList();
            Own.Visibility = users.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            Users.Content = users.Count == 0 ? null : ReferenceList.CreateLink("These backgrounds use some of the same colors. Changing one of them changes it there as well.", users);
        }

        private void SetOwn()
        {
            try { BattleBackgrounds.SetOwnColors(new ChangeSource("Own colors", $"Battle Background Palettes - {Records.RecordName}"), Records.SelectedIndex); }
            catch (InvalidOperationException ex) { Dialog.Error(this, "The colors were not changed", ex.Message); }
        }
    }
}
