using System;
using System.Windows.Controls;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor.Pages
{
    /// <summary>Every entry holds two portraits in one compressed block.</summary>
    public partial class PortraitsPage : UserControl
    {
        private const string PaletteList = "PaletteEditor.Portraits";
        private static int PaletteBank => GameLayout.Get("Portraits.PaletteBank");

        public PortraitsPage()
        {
            InitializeComponent();
            Portrait1.Picture.Compression = Portrait2.Picture.Compression = Lz77Rle.Format;
            FieldHost.SetPage(this, "Portraits");
            var file = Definitions.Portraits;
            PortraitItem Selected() => Records.SelectedIndex >= 0 ? file.List[Records.SelectedIndex] : null;

            var palettes = new[]
            {
                new PreviewPalette(PaletteChoice1, Portrait1, () => PaletteList, PaletteBank, () => Selected()?.Palette1, value => { Selected().Palette1 = value; file.Commit(); }),
                new PreviewPalette(PaletteChoice2, Portrait2, () => PaletteList, PaletteBank, () => Selected()?.Palette2, value => { Selected().Palette2 = value; file.Commit(); })
            };
            Records.SelectionChanged += (s, e) =>
            {
                foreach (var palette in palettes) palette.Show();
            };
            var tabs = new PoseTabs(Tabs, Assembly, Sheet, PoseViewer)
            {
                Create = () => new PortraitPoses(Records.RecordOffset, count => Dialog.Confirm(this, "Move portraits?",
                    "The new portraits no longer fit in their place. They can be moved to the expanded storage, and everything that uses them will be updated.", "Move")),
                CreateAssembly = () => new PortraitLayouts(Portrait1.Picture.Sheet == null ? new byte[1024] : TileCodec.Encode(Portrait1.Picture.Sheet, 1024, TileEncoding.Planar4Bpp),
                    Portrait1.Picture.Palette)
            };
            Sheet.ExportName = () => ExportNames.Create(Records.ItemSource, Records);
            Portrait1.ExportName = () => ExportNames.Create(Records.ItemSource, Records, HalfName(0));
            Portrait2.ExportName = () => ExportNames.Create(Records.ItemSource, Records, HalfName(1));
            Tabs.SelectedIndex = PoseTabs.Spritesheet;
            Sheet.Zoom = 3;
            PoseViewer.Scene = pose =>
            {
                var style = GameText.Dialogue(RomDocument.Current);
                style.Portrait = (rom, number) => new MessagePortrait { Image = pose.Render(new SpriteBounds(0, 0, 32, 32)), Palette = pose.Palette };
                var renderer = new GameMessageRenderer(rom => style);
                // Any portrait, followed by a space.
                return renderer.Render(RomDocument.Current, renderer.Parse(new byte[] { 0xF4, 0x00, 0x01 })[0]);
            };
            int shown = -1;
            Records.RecordLoaded += (s, e) =>
            {
                if (shown == Records.SelectedIndex) tabs.Reload();
                else tabs.Reset();
                shown = Records.SelectedIndex;
            };
            // The colors can be changed on another page.
            IsVisibleChanged += (s, e) =>
            {
                if (!IsVisible || !RomDocument.Current.IsOpen) return;
                Portrait1.Reload();
                Portrait2.Reload();
            };
            foreach (var box in new[] { PaletteChoice1, PaletteChoice2 }) box.SelectionChanged += (s, e) => tabs.Reload();
            // The tiles can be changed on another tab.
            RomDocument.Current.Changed += (s, e) =>
            {
                if (!IsVisible || Tabs.SelectedIndex != 2 || e.Kind != RomChangeKind.Edit) return;
                Portrait1.Reload();
                Portrait2.Reload();
            };
            Portrait1.ImportConflict += (s, e) => Resolve(Portrait1, e);
            Portrait2.ImportConflict += (s, e) => Resolve(Portrait2, e);
        }

        /// <summary>The names of the entries have both portraits in them, such as "Goku | Gohan".</summary>
        private string HalfName(int half)
        {
            var names = Records.RecordName.Split('|');
            return names.Length == 2 ? names[half].Trim() : $"{Records.RecordName} {half + 1}";
        }

        private void MoveToOriginal(HexImage image, ImageConflict conflict)
        {
            try
            {
                PortraitPoses.Move(image.Field, conflict, Records.RecordName);
            }
            catch (NoPlaceException) { }
            catch (InvalidOperationException ex)
            {
                Dialog.Error(this, "The image was not imported", ex.Message);
            }
        }

        /// <summary>Moves the portraits when the new ones are too large for the old place.</summary>
        private void Resolve(HexImage image, ImageConflictEventArgs e)
        {
            e.Handled = true;
            var rom = RomDocument.Current;
            var conflict = e.Conflict;
            if (!ExpandedStorage.IsEnabled(rom) && ExpandedStorage.CanStore(rom))
            {
                MoveToOriginal(image, conflict);
                return;
            }
            bool isManual = AppSettings.Current.DataManagement == DataManagement.Manual;
            var places = ExpandedStorage.FindSpace(rom.Data, rom.HeaderSize, conflict.Data.Length);
            string size = $"The new image needs {conflict.Data.Length:N0} bytes, but the original has only {conflict.OriginalLength:N0}.";
            if (places.Count == 0)
            {
                Dialog.Error(this, "The image was not imported", $"{size} {ExpandedStorage.Advice(rom)}");
                return;
            }

            MemoryChunk target = places[0];
            if (isManual)
            {
                var request = new PlaceRequest { Work = new RomWorkspace(), Title = $"Portraits ({Records.RecordName})", Reason = $"{size} They are compressed like the ones of the game.", Size = conflict.Data.Length };
                if (!(Tools.PlanWindow.Choose(System.Windows.Window.GetWindow(this), request) is int place)) return;
                target = new MemoryChunk(place, conflict.Data.Length);
            }
            else if (!Dialog.Confirm(this, "Move the image?", $"{size} It can be moved to the expanded storage at {HexConvert.ToAddress(target.Address)}, and everything that uses it will be updated.", "Move"))
                return;

            try
            {
                // The list follows, which selects the entry again and loads the images from their new place.
                PortraitPoses.Move(image.Field, conflict, target);
            }
            catch (InvalidOperationException ex)
            {
                Dialog.Error(this, "The image was not imported", ex.Message);
            }
        }
    }
}
