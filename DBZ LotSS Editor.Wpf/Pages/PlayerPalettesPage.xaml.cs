using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor.Pages
{
    /// <summary>The map palettes of the playable characters. Everything about them is in PaletteEditor_Players.json.</summary>
    public partial class PlayerPalettesPage : UserControl
    {
        /// <summary>Where the characters and objects on the maps are.</summary>
        private const string SpriteList = "SpriteEditor.Characters";

        public PlayerPalettesPage()
        {
            InitializeComponent();
            Palette.ExportName = () => ExportNames.Create(Records.ItemSource, Records);
            Own.Click += (s, e) => SetOwn();
            Records.SelectionChanged += (s, e) => FindPlace();
            Records.RecordLoaded += (s, e) => Show();
            // The palette of its own is at another address. The page lives as long as the program.
            RomDocument.Current.Changed += (s, e) => { if (IsVisible) Reload(); };
            IsVisibleChanged += (s, e) => { if (IsVisible && RomDocument.Current.IsOpen) Reload(); };
        }

        private PlayerPaletteItem Selected
        {
            get
            {
                var list = CharacterPalettes.Players.List;
                return RomDocument.Current.IsOpen && Records.SelectedIndex >= 0 && Records.SelectedIndex < list.Count ? list[Records.SelectedIndex] : null;
            }
        }

        private void Reload()
        {
            FindPlace();
            FieldHost.Reload(Records);
        }

        private void FindPlace()
        {
            var player = Selected;
            // The scope is added to the address in the list.
            if (player != null) Place.Offset = CharacterPalettes.CurrentAddress(player) - player.Address;
        }

        private void Show()
        {
            var player = Selected;
            var palette = player == null ? null : CharacterPalettes.Find(player);
            Own.Visibility = player != null && CharacterPalettes.CanHaveOwn(player) ? Visibility.Visible : Visibility.Collapsed;
            Own.IsChecked = player != null && CharacterPalettes.HasOwn(player);
            var names = DefinitionCatalog.Find(SpriteList).Items;
            var users = palette?.Users.Select(i => new Reference { Name = $"{i:X2}: {names[i].Name}", Open = () => EditLink.Open(SpriteList, i) }).ToList();
            Users.Content = users == null || users.Count == 0 ? null
                : ReferenceList.CreateLink($"These have the same colors{(palette.When == null ? "" : ", but only " + palette.When)}. Changing a color changes it there as well.", users);
        }

        private void SetOwn()
        {
            var player = Selected;
            if (player == null) return;
            bool own = Own.IsChecked == true;
            try
            {
                if (!own && !Dialog.Confirm(this, $"Share the palette of {player.Name} again?",
                    $"{player.Name} gets the colors of the shared palette, and the ones he has now are removed. You can undo this.", "Share"))
                {
                    Own.IsChecked = true;
                    return;
                }
                CharacterPalettes.SetOwn(player, own);
            }
            catch (InvalidOperationException ex)
            {
                Own.IsChecked = !own;
                Dialog.Error(this, "The palette was not changed", ex.Message);
            }
        }
    }
}
