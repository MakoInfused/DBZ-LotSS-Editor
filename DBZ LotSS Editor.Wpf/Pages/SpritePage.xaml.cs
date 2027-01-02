using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor.Pages
{
    public enum SpriteKind
    {
        /// <summary>Tiles only, in the 2bpp format of the font.</summary>
        System,
        /// <summary>The poses are read from the game.</summary>
        Battlers,
        /// <summary>Characters and objects on the maps.</summary>
        Characters,
        /// <summary>One large picture for every character.</summary>
        Flyers,
        /// <summary>Backgrounds, beams and effects. Many of them share one set of tiles.</summary>
        Attacks
    }

    /// <summary>Edits one of the sprite sheet lists.</summary>
    public partial class SpritePage : UserControl
    {
        private const int DefaultFrameSize = 2;
        private readonly DefinitionFile<SpriteItem> _file;
        private bool _loading;

        public SpritePage(string definition, string title, string palettes, int bank, SpriteKind kind)
        {
            InitializeComponent();
            FieldHost.SetPage(this, title);
            Records.ItemSource = definition;
            // The great apes are also in the table of these graphics, but the battlers have them as a whole.
            if (kind == SpriteKind.Attacks) Records.IsShown = i => !AttackGraphics.IsBattler(i);
            Sprite.ExportName = Sheet.ExportName = () => ExportNames.Create(definition, Records);
            _file = (DefinitionFile<SpriteItem>)DefinitionCatalog.Get(definition);
            // The sheets of the battlers are made of several compressed blocks. The poses tell which ones, since others can follow right behind.
            Sprite.Single = kind != SpriteKind.Battlers;
            if (kind == SpriteKind.Battlers)
                Sprite.Picture.FindBlocks = address =>
                {
                    IReadOnlyList<string> shared = new string[0];
                    var blocks = IsGreatApe ? GreatApePoses.HeadGraphics : BattlerPoses.FindGraphics(Records.SelectedIndex, address, out shared);
                    SharedTiles.Text = shared.Count == 0 ? "" : $"Some of these tiles are also used by {string.Join(", ", shared)}. Changing them changes both.";
                    return blocks;
                };
            else SharedTiles.Visibility = Visibility.Collapsed;
            // An import on the Spritesheet tab can make these sheets longer than the size in the list.
            if (kind == SpriteKind.Characters) Sprite.Picture.FindBlocks = address => new[] { address };
            Sprite.Picture.Protection = (address, length) => GameText.HasPatchCode(RomDocument.Current, address, length)
                ? "The English patch has its own code in these graphics. Changing them here would break all text in the game. Use the Spritesheet tab, which stores the pose in another place." : null;
            if (kind == SpriteKind.Attacks)
            {
                // The places of the tiles are stored in many different ways and cannot be changed.
                ((TabItem)Tabs.Items[1]).Visibility = Visibility.Collapsed;
                SharedTiles.Visibility = Visibility.Visible;
                SharedTiles.Text = "The pictures of a set are made of the same tiles, so a change can show in several of them. Many beams flicker: the game switches between the first three groups of colors of the palette.";
                Sprite.Picture.FindBlocks = address => new[] { address };
            }
            if (kind == SpriteKind.System) Sprite.Picture.Encoding = TileEncoding.Planar2Bpp;

            var palette = new PreviewPalette(PaletteChoice, Sprite, () => Selected?.PaletteList == null ? palettes : "PaletteEditor." + Selected.PaletteList, bank, () => kind == SpriteKind.Characters ? CharacterPalettes.Preview(Selected, Selected?.Palette) : Selected?.Palette, value => Store(item => item.Palette = value));
            Records.SelectionChanged += (s, e) =>
            {
                // Whole rows of 8 x 8 tiles.
                Sprite.SheetHeight = Math.Max(8, ((Selected?.Size ?? 8) + 7) / 8 * 8);
                if (kind == SpriteKind.Attacks) Sprite.Picture.Encoding = AttackGraphics.IsForSprites(Records.SelectedIndex) ? TileEncoding.Planar4Bpp : TileEncoding.Planar2Bpp;
                Sprite.Picture.Compression = Selected?.Compressed == false ? null : Lz77Rle.Format;
                palette.Show();
            };
            if (kind == SpriteKind.System)
            {
                foreach (var tab in Tabs.Items.OfType<TabItem>()) tab.Visibility = tab == Tabs.Items[0] ? Visibility.Visible : Visibility.Collapsed;
                Records.RecordLoaded += (s, e) =>
                {
                    // Only for the graphics which the game really uses for its menus.
                    var rom = RomDocument.Current;
                    bool hasIcons = rom.IsOpen && Records.RecordOffset == GameText.FindFont(rom, out _) - rom.HeaderSize;
                    IconTab.Visibility = hasIcons ? Visibility.Visible : Visibility.Collapsed;
                    if (!hasIcons && Tabs.SelectedItem == IconTab) Tabs.SelectedIndex = 0;
                    if (hasIcons) ShowIcons();
                };
                RomDocument.Current.Changed += (s, e) => { if (IsVisible && IconTab.Visibility == Visibility.Visible) ShowIcons(); };
                return;
            }

            FrameSettings.Visibility = Visibility.Collapsed;
            var tabs = new PoseTabs(Tabs, Assembly, Sheet, PoseViewer)
            {
                CanAddPieces = true,
                Create = () =>
                {
                    if (kind == SpriteKind.Battlers && IsGreatApe)
                        return Named(new GreatApePoses(Records.SelectedIndex == GreatApePoses.ArmoredGreatApe, Records.RecordName));
                    if (kind == SpriteKind.Attacks)
                        return Named(new AttackPoses(Records.SelectedIndex, Sprite.Picture.PaletteOffset, text => Dialog.Confirm(this, "Import pictures", text, "Import")));
                    return kind == SpriteKind.Battlers
                        ? Named(new BattlerPoses(Records.SelectedIndex, Records.RecordName, GameText.ReadPalette(RomDocument.Current, Sprite.Picture.PaletteOffset),
                            Sprite.Picture.PaletteOffset == 0 ? null : BattlerPoses.FindPalette(Records.SelectedIndex, Sprite.Picture.PaletteOffset)))
                        : FindGameFrames() ?? new FramePoses(Sprite.Picture, Selected?.FrameWidth ?? DefaultFrameSize, Selected?.FrameHeight ?? DefaultFrameSize, Selected?.FrameInOrder ?? false);
                }
            };

            // What most users look for.
            Tabs.SelectedIndex = PoseTabs.Spritesheet;

            // Entries which the user added may have graphics whose assembly is not known. Those are cut into frames.
            IPoseSource FindGameFrames()
            {
                if (Selected == null) return null;
                if (kind == SpriteKind.Characters) return Selected.Frames?.Count > 0 ? new CharacterPoses(_file, Selected) : null;
                return Named(FlyerPoses.Find(_file, Selected, GameText.ReadPalette(RomDocument.Current, Sprite.Picture.PaletteOffset),
                    Sprite.Picture.PaletteOffset == 0 ? null : FlyerPoses.FindPalette(_file, Selected, Sprite.Picture.PaletteOffset)));
            }

            IPoseSource Named(IPoseSource source) => source == null || Selected == null ? source : new NamedPoses(source, _file, Selected);

            int shown = -1;
            Records.RecordLoaded += (s, e) =>
            {
                FrameSettings.Visibility = kind != SpriteKind.Battlers && kind != SpriteKind.Attacks && FindGameFrames() == null ? Visibility.Visible : Visibility.Collapsed;
                ShowFrameSettings();
                // The same entry is loaded again after undo, which should not jump to the first pose.
                if (shown == Records.SelectedIndex) tabs.Reload();
                else tabs.Reset();
                shown = Records.SelectedIndex;
            };
            PaletteChoice.SelectionChanged += (s, e) => tabs.Reload();
            // The colors can be changed on another page, and which palette it is.
            IsVisibleChanged += (s, e) =>
            {
                if (!IsVisible || !RomDocument.Current.IsOpen) return;
                palette.Show();
                Sprite.Reload();
            };
            // The tiles can be changed on another tab.
            RomDocument.Current.Changed += (s, e) => { if (IsVisible && Tabs.SelectedIndex > 1 && e.Kind == RomChangeKind.Edit) { palette.Show(); Sprite.Reload(); } };

            FrameWidth.ValueEntered += (s, e) => StoreFrame(item => item.FrameWidth = (int)FrameWidth.Value);
            FrameHeight.ValueEntered += (s, e) => StoreFrame(item => item.FrameHeight = (int)FrameHeight.Value);
            FrameOrder.SelectionChanged += (s, e) => StoreFrame(item => item.FrameInOrder = FrameOrder.SelectedIndex == 1);

            void StoreFrame(Action<SpriteItem> change)
            {
                if (_loading) return;
                Store(change);
                tabs.Reset();
            }
        }

        private SpriteItem Selected => Records.SelectedIndex >= 0 && Records.SelectedIndex < _file.List.Count ? _file.List[Records.SelectedIndex] : null;

        public void ShowIconTab()
        {
            if (IconTab.Visibility == Visibility.Visible) Tabs.SelectedItem = IconTab;
        }

        private void ShowIcons()
        {
            var icons = Statuses.All.Select(s => new { s.Name, Tile = Statuses.ReadTile(s), Palette = Statuses.ReadPalette(s) })
                .Concat(Statuses.Icons.Select(i => new { i.Name, Tile = HexConvert.ToInt(i.Tile), i.Palette })).ToList();
            while (Icons.Children.Count < icons.Count)
            {
                var panel = new StackPanel { Width = 190, Margin = new Thickness(0, 0, 16, 16) };
                var title = new TextBlock { Margin = new Thickness(0, 0, 0, 6) };
                title.SetResourceReference(StyleProperty, "Hex.Section");
                panel.Children.Add(title);
                panel.Children.Add(new HexImage { Header = "", Zoom = 8 });
                Icons.Children.Add(panel);
            }
            for (int i = 0; i < icons.Count; i++)
            {
                var panel = (StackPanel)Icons.Children[i];
                var image = (HexImage)panel.Children[1];
                string name = icons[i].Name;
                ((TextBlock)panel.Children[0]).Text = name;
                image.Field.Name = name;
                image.ExportName = () => name;
                Statuses.Show(image, icons[i].Tile, icons[i].Palette, Records.RecordOffset);
            }
        }

        private bool IsGreatApe => GreatApePoses.IsGreatApe(Records.SelectedIndex);

        private void Store(Action<SpriteItem> change)
        {
            if (Selected == null) return;
            change(Selected);
            try { _file.Commit(); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { FieldHost.Report("List", ex.Message); }
        }

        private void ShowFrameSettings()
        {
            _loading = true;
            FrameWidth.Value = Selected?.FrameWidth ?? DefaultFrameSize;
            FrameHeight.Value = Selected?.FrameHeight ?? DefaultFrameSize;
            FrameOrder.SelectedIndex = Selected?.FrameInOrder == true ? 1 : 0;
            _loading = false;
        }
    }
}
