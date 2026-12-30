using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using HexTools.Core;
using HexTools.Wpf;
using Microsoft.Win32;

namespace DBZ_LotSS_Editor.Pages
{
    /// <summary>What is behind the fighters in battles.</summary>
    public partial class BattleBackgroundsPage : UserControl
    {
        private BattleBackgroundLayer _front, _back;

        public BattleBackgroundsPage()
        {
            InitializeComponent();
            Records.RecordLoaded += (s, e) => Show();
            // The page lives as long as the program.
            RomDocument.Current.Changed += (s, e) => { if (IsVisible) Show(); };
            IsVisibleChanged += (s, e) => { if (IsVisible) Show(); };
            ExportFront.Click += (s, e) => Export(false);
            ExportBack.Click += (s, e) => Export(true);
            ImportFront.Click += (s, e) => Import(false);
            ImportBack.Click += (s, e) => Import(true);
            ResetButton.Click += (s, e) => Reset();
            TilePalette.ItemsSource = Enumerable.Range(1, BattleBackgroundLayer.Palettes).Select(p => $"Palette {p}").ToList();
            TileSheet.Picture.Encoding = TileEncoding.Planar2Bpp;
            TileSheet.Picture.Compression = Lz77Rle.Format;
            TileSheet.Picture.FindBlocks = address => new[] { address };
            TileSheet.Picture.Store = tiles => BattleBackgrounds.WriteTiles(Source(NamePart(IsTileBack) + " tiles"), Records.SelectedIndex, IsTileBack, tiles);
            TileSheet.ExportName = () => $"{ExportNames.Create(BattleBackgrounds.ListName, Records)}_{NamePart(IsTileBack)}_Tiles";
            TilePicture.SelectionChanged += (s, e) => ShowTiles(true);
            TilePalette.SelectionChanged += (s, e) => ShowTiles(false);
        }

        private static string NamePart(bool isBack) => isBack ? "Back" : "Front";
        private IChangeSource Source(string name) => new ChangeSource(name, $"Battle Backgrounds - {Records.RecordName}");
        private bool IsTileBack => TilePicture.SelectedIndex == 1;
        private int _tileScene = -1;
        private bool _loadingTiles;

        /// <param name="choosePalette">Shows the colors which most of the tiles have in this picture.</param>
        private void ShowTiles(bool choosePalette)
        {
            if (_loadingTiles || _front == null || _back == null) return;
            var rom = RomDocument.Current;
            int scene = Records.SelectedIndex;
            _loadingTiles = true;
            bool hasBack = BattleBackgrounds.HasBack(scene);
            TilePictureField.Visibility = hasBack ? Visibility.Visible : Visibility.Collapsed;
            if (!hasBack) TilePicture.SelectedIndex = 0;
            if (choosePalette || TilePalette.SelectedIndex < 0) TilePalette.SelectedIndex = (IsTileBack ? _back : _front).UsualPalette();
            _loadingTiles = false;

            var users = BattleBackgrounds.FindTileUsers(rom.Data, rom.HeaderSize, scene, IsTileBack);
            var names = DefinitionCatalog.Find(BattleBackgrounds.ListName).Items;
            TileUsers.Text = users.Count < 2 ? "Only this background uses these tiles."
                : $"{users.Count} backgrounds share these tiles, so a change shows in all of them: {string.Join("; ", users.Select(u => names[u].Name))}. To change only this one, import its picture on the {NamePart(IsTileBack)} tab instead.";
            TileSheet.Offset = BattleBackgrounds.TilesAddress(rom.Data, rom.HeaderSize, scene, IsTileBack);
            TileSheet.Picture.PaletteOffset = BattleBackgrounds.PaletteAddress(rom.Data, rom.HeaderSize, scene, IsTileBack) + TilePalette.SelectedIndex * BattleBackgroundLayer.PaletteColors * 2;
            TileSheet.Reload();
        }

        private Rgb Behind => _front.Palette[0];

        private void Show()
        {
            var rom = RomDocument.Current;
            int scene = Records.SelectedIndex;
            bool isReady = rom.IsOpen && scene >= 0;
            _front = isReady ? BattleBackgrounds.Read(rom.Data, rom.HeaderSize, scene, false) : null;
            _back = isReady && _front != null ? BattleBackgrounds.Read(rom.Data, rom.HeaderSize, scene, true) : null;
            bool isShown = _back != null;
            ImportFront.IsEnabled = ExportFront.IsEnabled = ImportBack.IsEnabled = ExportBack.IsEnabled = isShown;
            ResetButton.Visibility = isShown && BattleBackgrounds.IsChanged(rom.Data, rom.HeaderSize, scene) ? Visibility.Visible : Visibility.Collapsed;
            BackTab.Visibility = isReady && !BattleBackgrounds.HasBack(scene) ? Visibility.Collapsed : Visibility.Visible;
            if (BackTab.Visibility != Visibility.Visible && BackTab.IsSelected) Tabs.SelectedIndex = 0;
            Together.Source = Front.Source = Back.Source = null;
            Colors.ItemsSource = null;
            FrontInfo.Text = BackInfo.Text = isReady && !isShown ? "This background cannot be read, probably because of a patch." : "";
            if (!isShown) return;

            ShowPicture(Front, _front.Render(null));
            FrontPlace.Background = new SolidColorBrush(Color.FromRgb(Behind.R, Behind.G, Behind.B));
            ShowPicture(Back, _back.Render(Behind));
            // Without a back picture, the game only shows the color behind everything.
            ShowPicture(Together, BattleBackgrounds.HasBack(scene) ? Combine() : _front.Render(Behind));
            FrontInfo.Text = $"The ground and what stands on it. {Describe(_front)} Transparent parts show {(BattleBackgrounds.HasBack(scene) ? "the picture in the back" : "the color behind everything")}.{(BattleBackgrounds.IsRepeated(rom.Data, rom.HeaderSize, scene) ? " The game uses the same half twice here, and the seam can be seen when the camera moves." : "")}";
            BackInfo.Text = $"The sky, which the camera goes up to when somebody flies. {Describe(_back)}";
            var choice = new ChoiceItem(BattleBackgrounds.PaletteAddress(rom.Data, rom.HeaderSize, scene, false), Records.RecordName, 6) { List = BattleBackgroundPalettesPage.ListName, Index = scene };
            Colors.ItemsSource = new[] { choice };
            Colors.SelectedItem = choice;
            ShowTiles(_tileScene != scene);
            _tileScene = scene;
        }

        private static void ShowPicture(Image image, ColorImage picture)
        {
            image.Source = ImageFile.ToBitmap(picture);
            image.Width = picture.Width;
            image.Height = picture.Height;
        }

        private static string Describe(BattleBackgroundLayer layer) => $"{layer.Width} × {layer.Height} pixels with {layer.CountTiles()} different tiles of 8 × 8 pixels. There is room for {BattleBackgrounds.MaximumTiles}.";

        /// <summary>Both pictures like on the screen.</summary>
        private ColorImage Combine()
        {
            var front = _front.Render(null);
            var back = _back.Render(Behind);
            var image = new ColorImage(front.Width, front.Height);
            for (int i = 0; i < image.Pixels.Length; i++)
                image.Pixels[i] = front.Pixels[i] != 0 ? front.Pixels[i] : back.Pixels[(BattleBackgrounds.Horizon * back.Width + i) % back.Pixels.Length];
            return image;
        }

        private void Export(bool isBack)
        {
            string name = ExportNames.Create(BattleBackgrounds.ListName, Records) + "_" + NamePart(isBack);
            var dialog = new SaveFileDialog { Title = "Export background", Filter = ImageFile.SaveFilter, FileName = name + ".png" };
            if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
            try { Export(dialog.FileName, isBack); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Dialog.Error(this, "The background could not be exported", ex.Message); }
        }

        public void Export(string path, bool isBack) => ImageFile.Save(ImageFile.ToBitmap(isBack ? _back.Render(Behind) : _front.Render(CanBeTransparent(path) ? (Rgb?)null : Behind)), path);

        private static bool CanBeTransparent(string path) => !string.Equals(Path.GetExtension(path), ".bmp", StringComparison.OrdinalIgnoreCase);

        private void Import(bool isBack)
        {
            var dialog = new OpenFileDialog { Title = "Import background", Filter = ImageFile.OpenFilter };
            if (dialog.ShowDialog(Window.GetWindow(this)) == true) Import(dialog.FileName, isBack);
        }

        public void Import(string path, bool isBack)
        {
            try
            {
                var layer = isBack ? _back : _front;
                var image = ImageFile.ReadColorImage(path);
                if (image.Width != layer.Width || image.Height != layer.Height)
                    throw new FormatException($"The picture has {image.Width} × {image.Height} pixels, but this one needs exactly {layer.Width} × {layer.Height}.");
                var import = BattleBackgroundImport.Create(layer, image, Behind, isBack, false);
                if (import.HasNewColors)
                {
                    bool? both = AskColors(isBack, import.Inexact);
                    if (both == null) return;
                    if (both == false) import = BattleBackgroundImport.Create(layer, image, Behind, isBack, true);
                }
                if (!import.HasNewColors && import.Layer.Render(Behind).Pixels.SequenceEqual(layer.Render(Behind).Pixels) && import.Layer.Render(null).Pixels.SequenceEqual(layer.Render(null).Pixels))
                {
                    Dialog.Message(this, "Nothing to import", "The picture is the same as the one in the ROM.");
                    return;
                }
                int count = import.Layer.Tiles.Length / BattleBackgroundLayer.TileBytes;
                if (count > BattleBackgrounds.MaximumTiles)
                    throw new InvalidOperationException($"The picture needs {count:N0} different tiles of 8 × 8 pixels, but there is only room for {BattleBackgrounds.MaximumTiles}. "
                        + "Use the same squares more often. They have to start at a multiple of 8 pixels, and mirrored ones count only once.");
                BattleBackgrounds.Write(Source($"{NamePart(isBack)} picture"), Records.SelectedIndex, isBack, import.Layer, import.HasNewColors, import.Behind.Equals(Behind) ? (Rgb?)null : import.Behind);
            }
            catch (Exception ex) when (ex is IOException || ex is FormatException || ex is NotSupportedException || ex is UnauthorizedAccessException || ex is InvalidOperationException)
            {
                Dialog.Error(this, "The background was not imported", ex.Message);
            }
        }

        /// <summary>True to import the colors too, false for the picture only, null to cancel.</summary>
        private bool? AskColors(bool isBack, int inexact)
        {
            bool? result = null;
            var window = new DialogWindow(this, "Import the colors too?");
            window.AddMessage("The picture has colors which are not in the palettes of this background.");
            if (inexact > 0) window.AddMessage($"The console has 8 palettes with 3 colors for this picture, and every square of 8 × 8 pixels can only use one of them. {inexact:N0} squares need more than that, so they get the closest colors.");
            var rom = RomDocument.Current;
            if (BattleBackgrounds.FindUsers(rom.Data, rom.HeaderSize, Records.SelectedIndex, isBack).Count > 0) window.AddMessage("Other backgrounds have the same palettes. This one gets its own, so the others do not change.");
            window.AddButton("Import both", true, false, () => { result = true; window.DialogResult = true; });
            window.AddButton("Picture only", false, false, () => { result = false; window.DialogResult = true; }).ToolTip = "Uses the closest colors which the background has already";
            window.AddButton("Cancel", false, true);
            window.ShowDialog();
            return result;
        }

        private void Reset()
        {
            if (!Dialog.Confirm(this, "Use the original background?", $"{Records.RecordName} gets the pictures and colors of the original game again, and the ones you imported are removed. You can undo this.", "Use the original")) return;
            BattleBackgrounds.Reset(Source("Original background"), Records.SelectedIndex);
        }
    }
}
