using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using HexTools.Core;
using HexTools.Wpf;
using Microsoft.Win32;

namespace DBZ_LotSS_Editor.Pages
{
    /// <summary>The backgrounds of the maps and the rooms.</summary>
    public partial class BackgroundsPage : UserControl
    {
        private const double LargestPicture = 600;
        private MapBackground _background;
        private int _shown = -1;

        public BackgroundsPage()
        {
            InitializeComponent();
            Scale.FitText = "Whole map";
            Scale.FindFit = FindFit;
            Picture.Connect(Scale);
            TilesScale.Scale = 3;
            TilesPicture.Connect(TilesScale);
            Assembly.Changed += (s, e) =>
            {
                try { MapBackgrounds.Write(Source("Assembly"), Records.SelectedIndex, _background, null); }
                catch (InvalidOperationException ex)
                {
                    Dialog.Error(this, "This was not changed", ex.Message);
                    Show();
                }
            };
            ExportTilesButton.Click += (s, e) => ExportTiles();
            ImportTilesButton.Click += (s, e) => ImportTiles();
            Records.RecordLoaded += (s, e) => Show();
            // The page lives as long as the program.
            RomDocument.Current.Changed += (s, e) => { if (IsVisible) Show(); };
            IsVisibleChanged += (s, e) => { if (IsVisible) Show(); };
            ExportButton.Click += (s, e) => Export();
            ImportButton.Click += (s, e) => Import();
            ResetButton.Click += (s, e) => Reset();
        }

        private IChangeSource Source(string name) => new ChangeSource(name, $"Map Pictures - {Records.RecordName}");

        private void Show()
        {
            var rom = RomDocument.Current;
            int map = Records.SelectedIndex;
            _background = rom.IsOpen && map >= 0 ? MapBackgrounds.Read(rom.Data, rom.HeaderSize, map) : null;
            ImportButton.IsEnabled = ExportButton.IsEnabled = ImportTilesButton.IsEnabled = ExportTilesButton.IsEnabled = Assembly.IsEnabled = _background != null;
            bool isOwn = _background != null && MapBackgrounds.IsOwn(rom.Data, rom.HeaderSize, map);
            ResetButton.Visibility = isOwn ? Visibility.Visible : Visibility.Collapsed;
            Colors.ItemsSource = null;
            if (_background == null)
            {
                Picture.Show(null, false);
                TilesPicture.Show(null, false);
                TilesInfo.Text = Info.Text = map < 0 ? "" : "There is no picture here.";
                return;
            }
            var image = _background.Render();
            var picture = ImageFile.ToBitmap(image, _background.Palette);
            // The same map is loaded again after undo, which should not scroll.
            bool isSame = _shown == map;
            _shown = map;
            Picture.Show(picture, isSame);
            TilesPicture.Show(ImageFile.ToBitmap(_background.RenderTiles(), _background.Palette), isSame);
            Assembly.Show(_background, picture, isSame);
            TilesInfo.Text = $"{_background.Tiles.Count} tiles of 8 × 8 pixels, and {_background.CountTiles()} of them are on this map. "
                + (isOwn ? "They belong to this map only." : map < MapBackgrounds.FirstInside ? "All outdoor maps and caves share them. An import gives this map its own." : "All rooms share them. An import gives this one its own.")
                + " A tile changes at every place where it is used.";
            Info.Text = $"{image.Width} × {image.Height} pixels with {_background.CountTiles()} different tiles of 8 × 8 pixels. There is room for {MapBackgrounds.MaximumTiles}. "
                + (isOwn ? "This map has its own picture." : map < MapBackgrounds.FirstInside ? "All outdoor maps and caves share their tiles. An import gives this map its own." : "All rooms share their tiles. An import gives this one its own.")
                + " Where you can walk does not change with the picture.";
            var choice = new ChoiceItem(MapBackgrounds.PaletteAddress(rom.Data, rom.HeaderSize, map), Records.RecordName, 6) { List = BackgroundPalettesPage.ListName, Index = map };
            Colors.ItemsSource = new[] { choice };
            Colors.SelectedItem = choice;
        }

        private double FindFit()
        {
            if (_background == null) return 1;
            double scale = LargestPicture / Math.Max(_background.Width, _background.Height) / MapBackground.Tile;
            return scale > 1 ? Math.Floor(scale) : scale;
        }

        private void ExportTiles()
        {
            var dialog = new SaveFileDialog { Title = "Export tiles", Filter = ImageFile.SaveFilter, FileName = ExportNames.Create(MapBackgrounds.ListName, Records) + "_Tiles.png" };
            if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
            try { ExportTiles(dialog.FileName); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Dialog.Error(this, "The tiles could not be exported", ex.Message); }
        }

        public void ExportTiles(string path) => ImageFile.Save(ImageFile.ToBitmap(_background.RenderTiles(), _background.Palette), path);

        private void ImportTiles()
        {
            var dialog = new OpenFileDialog { Title = "Import tiles", Filter = ImageFile.OpenFilter };
            if (dialog.ShowDialog(Window.GetWindow(this)) == true) ImportTiles(dialog.FileName);
        }

        public void ImportTiles(string path)
        {
            try
            {
                var now = _background.RenderTiles();
                var image = ImageFile.ReadColorImage(path);
                if (image.Width != now.Width || image.Height != now.Height)
                    throw new FormatException($"The picture has {image.Width} × {image.Height} pixels, but the tiles need exactly {now.Width} × {now.Height}.");
                int changed = _background.ReadTiles(image, out int inexact);
                if (changed == 0)
                {
                    Dialog.Message(this, "Nothing to import", "The picture is the same as the tiles in the ROM.");
                    return;
                }
                if (inexact > 0 && !Dialog.Confirm(this, "Use the closest colors?",
                    $"{inexact:N0} tiles have colors which are not in their palette. The closest ones of that palette are used instead. To bring new colors, import the whole map on the Spritesheet tab, or change them under Palettes: Maps.", "Import"))
                {
                    Show();
                    return;
                }
                MapBackgrounds.Write(Source("Tiles"), Records.SelectedIndex, _background, null);
            }
            catch (Exception ex) when (ex is IOException || ex is FormatException || ex is NotSupportedException || ex is UnauthorizedAccessException || ex is InvalidOperationException)
            {
                Dialog.Error(this, "The tiles were not imported", ex.Message);
                Show();
            }
        }

        private void Export()
        {
            var dialog = new SaveFileDialog { Title = "Export map", Filter = ImageFile.SaveFilter, FileName = ExportNames.Create(MapBackgrounds.ListName, Records) + ".png" };
            if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
            try { Export(dialog.FileName); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Dialog.Error(this, "The map could not be exported", ex.Message); }
        }

        /// <summary>The image has the palettes of the map, so programs which work with them can change single colors.</summary>
        public void Export(string path) => ImageFile.Save(ImageFile.ToBitmap(_background.Render(), _background.Palette), path);

        private void Import()
        {
            var dialog = new OpenFileDialog { Title = "Import map", Filter = ImageFile.OpenFilter };
            if (dialog.ShowDialog(Window.GetWindow(this)) == true) Import(dialog.FileName);
        }

        public void Import(string path)
        {
            try
            {
                int map = Records.SelectedIndex, width = _background.Width * MapBackground.Tile, height = _background.Height * MapBackground.Tile;
                var image = ImageFile.ReadColorImage(path);
                if (image.Width != width || image.Height != height)
                    throw new FormatException($"The picture has {image.Width} × {image.Height} pixels, but this map needs exactly {width} × {height}.");
                var indexes = ImageFile.ReadPaletteImage(path, out var palette);
                var import = BackgroundImport.Create(_background, image, indexes, palette);

                var picture = import.Closest;
                Rgb[] colors = null;
                if (import.Recolored != null)
                {
                    bool? both = AskColors(map);
                    if (both == null) return;
                    if (both == true)
                    {
                        picture = import.Recolored;
                        colors = import.Colors;
                    }
                }
                else if (import.Inexact > 0 && !Dialog.Confirm(this, "Use the closest colors?",
                    $"{import.Inexact:N0} squares of 8 × 8 pixels have new colors, but there is no place for them. Each square can only have the 15 colors of one palette, and new colors need places in three of the palettes which this map does not use yet. "
                    + "The closest colors which the map has already are used instead.", "Import")) return;

                bool isSame = picture.Pixels.SequenceEqual(_background.Render().Pixels);
                if (isSame && colors == null)
                {
                    Dialog.Message(this, "Nothing to import", "The picture is the same as the one in the ROM.");
                    return;
                }
                if (!isSame)
                {
                    int count = _background.Draw(picture, MapBackgrounds.MaximumTiles);
                    if (count > MapBackgrounds.MaximumTiles)
                        throw new InvalidOperationException($"The picture needs {count:N0} different tiles of 8 × 8 pixels, but there is only room for {MapBackgrounds.MaximumTiles}. "
                            + "Use the same squares more often. They have to start at a multiple of 8 pixels, and mirrored ones count only once.");
                }
                MapBackgrounds.Write(Source("Picture"), map, isSame ? null : _background, colors);
            }
            catch (Exception ex) when (ex is IOException || ex is FormatException || ex is NotSupportedException || ex is UnauthorizedAccessException || ex is InvalidOperationException)
            {
                Dialog.Error(this, "The map was not imported", ex.Message);
                Show();
            }
        }

        /// <summary>True to import the colors too, false for the picture only, null to cancel.</summary>
        private bool? AskColors(int map)
        {
            bool? result = null;
            var window = new DialogWindow(this, "Import the colors too?");
            window.AddMessage("The picture has colors which are not in the palettes of this map.");
            var rom = RomDocument.Current;
            if (!MapBackgrounds.HasOwnPalette(rom.Data, rom.HeaderSize, map) && MapBackgrounds.FindUsers(rom.Data, rom.HeaderSize, map).Count > 0)
                window.AddMessage("Other maps have the same palettes. This one gets its own, so the others do not change.");
            window.AddButton("Import both", true, false, () => { result = true; window.DialogResult = true; });
            window.AddButton("Picture only", false, false, () => { result = false; window.DialogResult = true; }).ToolTip = "Uses the closest colors which the map has already";
            window.AddButton("Cancel", false, true);
            window.ShowDialog();
            return result;
        }

        private void Reset()
        {
            if (!Dialog.Confirm(this, "Use the original picture?", $"{Records.RecordName} shows the picture of the game again, and the one you imported is removed. Its colors stay. You can undo this.", "Use the original")) return;
            try { MapBackgrounds.Reset(Source("Original picture"), Records.SelectedIndex); }
            catch (InvalidOperationException ex) { Dialog.Error(this, "This change is not possible", ex.Message); }
        }
    }
}
