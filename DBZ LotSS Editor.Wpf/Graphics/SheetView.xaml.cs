using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using HexTools.Core;
using HexTools.Wpf;
using Microsoft.Win32;

namespace DBZ_LotSS_Editor
{
    /// <summary>Shows all poses next to each other, and exchanges them with image editors.</summary>
    public partial class SheetView : UserControl
    {
        private IPoseSource _source;

        /// <summary>One pose as it is shown here.</summary>
        private sealed class Card : INotifyPropertyChanged
        {
            private double _scale;
            public int Index { get; set; }
            public string Tip { get; set; }
            public string Name { get; set; }
            public BitmapSource Image { get; set; }
            public double Width => Image.PixelWidth * _scale;
            public double Height => Image.PixelHeight * _scale;
            public event PropertyChangedEventHandler PropertyChanged;

            public void SetScale(double scale)
            {
                _scale = scale;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
            }
        }

        public SheetView()
        {
            InitializeComponent();
            AskColors = ShowQuestion;
            Scale.Scale = UsualScale;
            Scale.Attach(Cards);
            Scale.Changed += (s, e) => { foreach (Card card in Cards.Items) card.SetScale(Scale.Scale); };
            ExportButton.Click += (s, e) => Export();
            ImportButton.Click += (s, e) => Import();
            Cards.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((s, e) =>
            {
                if ((e.OriginalSource as FrameworkElement)?.Tag is int index) PoseSelected?.Invoke(this, index);
            }));
            Cards.MouseRightButtonUp += (s, e) =>
            {
                if (!(_source is INamedPoses)) return;
                var element = e.OriginalSource as DependencyObject;
                while (element != null && !(element is Button)) element = VisualTreeHelper.GetParent(element);
                if (!((element as Button)?.Tag is int index)) return;
                var rename = new MenuItem { Header = "Rename…" };
                rename.Click += (sender, args) => RenameRequested?.Invoke(this, index);
                new ContextMenu { Items = { rename }, PlacementTarget = (Button)element, IsOpen = true };
                e.Handled = true;
            };
        }

        /// <summary>Raised with the number of the pose which was clicked.</summary>
        public event EventHandler<int> PoseSelected;

        /// <summary>Raised with the number of the pose which should get another name.</summary>
        public event EventHandler<int> RenameRequested;

        /// <summary>Suggested name for exported files.</summary>
        public Func<string> ExportName { get; set; }
        private const double UsualScale = 2;

        /// <summary>The scale to start with.</summary>
        public double Zoom { get => Scale.Scale; set => Scale.Scale = value; }

        internal void Show(IPoseSource source)
        {
            _source = source;
            Remark.Text = source.Remark ?? "";
            ImportButton.IsEnabled = ExportButton.IsEnabled = source.Poses.Count > 0;
            Cards.ItemsSource = source.Poses.Select((pose, i) =>
            {
                var bounds = pose.Bounds;
                var image = new ColorImage(bounds.Width, bounds.Height);
                image.Draw(pose.Render(bounds), pose.Palette, 0, 0);
                var card = new Card { Index = i, Tip = source is INamedPoses ? "Open on the Pose tab. Right-click to rename." : "Open on the Pose tab", Name = pose.ToString(), Image = ImageFile.ToBitmap(image) };
                card.SetScale(Scale.Scale);
                return card;
            }).ToList();
        }

        private void Export()
        {
            var dialog = new SaveFileDialog { Title = "Export spritesheet", Filter = ImageFile.SaveFilter, FileName = ExportName() + ".png" };
            if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
            try { Export(dialog.FileName); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Dialog.Error(this, "The spritesheet could not be exported", ex.Message); }
        }

        public void Export(string path)
        {
            var sheet = new PoseSheet(_source.Poses);
            ImageFile.Save(sheet.HasOnePalette ? ImageFile.ToBitmap(sheet.Render(), _source.Poses[0].Palette) : ImageFile.ToBitmap(sheet.RenderColors()), path);
        }

        internal enum ColorChoice { Cancel, PictureOnly, Both }

        /// <summary>Asks what to do with new colors. The palette of its own is only created when the second value is true.</summary>
        internal Func<PaletteImport, KeyValuePair<ColorChoice, bool>> AskColors { get; set; }

        /// <summary>Imports a picture whose colors are not in the palettes yet. Returns false when all of them are.</summary>
        private bool ImportColors(string path, PoseSheet sheet)
        {
            var poses = _source.Poses;
            if (poses.All(p => p.PaletteSource == null)) return false;
            var image = ImageFile.ReadColorImage(path);
            var indexes = ImageFile.ReadPaletteImage(path, out var stored)?.Pixels;
            PaletteImport.ClearBackground(image, indexes, stored, poses[0].Palette);
            var import = PaletteImport.Create(sheet, poses, image, indexes);
            if (import == null) return false;

            var answer = AskColors(import);
            if (answer.Key == ColorChoice.Cancel) return true;
            if (answer.Key == ColorChoice.PictureOnly)
            {
                // An image with a palette of its own was made for these places, whatever its colors are.
                var pictures = indexes != null && sheet.HasOnePalette && indexes.All(i => i < poses[0].Palette.Length)
                    ? sheet.Split(new IndexedImage(image.Width, image.Height, indexes.Select((p, i) => image.Pixels[i] == 0 ? (byte)0 : p).ToArray())) : import.ClosestPictures;
                if (pictures.Any(p => p != null)) _source.Import(sheet, pictures);
                return true;
            }

            if (answer.Value) import = PaletteImport.Create(sheet, poses, image, indexes, true);
            var source = new ChangeSource("Spritesheet and colors", FieldHost.GetPage(this) ?? "Sprites");
            RomDocument.Current.Group(source, rom =>
            {
                if (import.Pictures.Any(p => p != null)) _source.Import(sheet, import.Pictures);
                foreach (var palette in import.Palettes)
                {
                    var addresses = answer.Value && palette.Source.Own != null ? palette.Source.Own.Create() : palette.Source.Addresses;
                    foreach (int address in addresses)
                        for (int i = 1; i < palette.Colors.Length; i++)
                            if (!palette.Colors[i].Equals(palette.Before[i]))
                                rom.Write(source, rom.HeaderSize + address + i * 2, HexConvert.WriteNumber(palette.Colors[i].ToSnes(), 2, Endian.Little));
                }
            });
            return true;
        }

        private KeyValuePair<ColorChoice, bool> ShowQuestion(PaletteImport import)
        {
            var choice = ColorChoice.Cancel;
            var window = new DialogWindow(this, "Import the colors too?");
            foreach (var palette in import.Palettes)
            {
                var source = palette.Source;
                window.AddMessage($"{(palette.Added == 1 ? "One color of the image is" : $"{palette.Added} colors of the image are")} not in the palette “{source.Name}”."
                    + (source.Others.Count == 0 ? " Nothing else in the list uses it." : $" These are shown with it too and will change{(source.When == null ? "" : ", but only " + source.When)}: {string.Join(", ", source.Others)}."));
            }
            var own = import.Palettes.Select(p => p.Source.Own).FirstOrDefault(o => o != null);
            var box = own == null ? null : new CheckBox { Content = own.Text, ToolTip = own.Hint, IsChecked = true, Margin = new Thickness(0, 16, 0, 0) };
            if (box != null)
            {
                window.Add(box);
                window.AddMessage(own.Hint);
            }
            window.AddButton("Import both", true, false, () => { choice = ColorChoice.Both; window.DialogResult = true; });
            window.AddButton("Picture only", false, false, () => { choice = ColorChoice.PictureOnly; window.DialogResult = true; }).ToolTip = "Keeps the palette as it is";
            window.AddButton("Cancel", false, true);
            window.ShowDialog();
            return new KeyValuePair<ColorChoice, bool>(choice, box?.IsChecked == true);
        }

        private void Import()
        {
            var dialog = new OpenFileDialog { Title = "Import spritesheet", Filter = ImageFile.OpenFilter };
            if (dialog.ShowDialog(Window.GetWindow(this)) == true) Import(dialog.FileName);
        }

        public void Import(string path)
        {
            try
            {
                var sheet = new PoseSheet(_source.Poses);
                if (ImportColors(path, sheet)) return;
                var pictures = sheet.HasOnePalette
                    ? sheet.Split(ImageFile.ReadIndexed(path, _source.Poses[0].Palette))
                    : sheet.Split(ImageFile.ReadColorImage(path));
                if (pictures.All(p => p == null))
                {
                    Dialog.Message(this, "Nothing to import", "The picture is the same as the poses in the ROM.");
                    return;
                }
                _source.Import(sheet, pictures);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) when (ex is IOException || ex is FormatException || ex is NotSupportedException || ex is UnauthorizedAccessException || ex is InvalidOperationException)
            {
                Dialog.Error(this, "The spritesheet was not imported", ex.Message);
            }
        }
    }
}
