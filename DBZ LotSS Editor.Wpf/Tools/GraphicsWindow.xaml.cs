using System;
using System.Linq;
using System.Windows;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor.Tools
{
    /// <summary>Shows graphics anywhere in the ROM. The last position is remembered while the editor is open.</summary>
    public partial class GraphicsWindow : Window
    {
        private static int _sprite;
        private static int _palette;
        private static int _height = 128;
        private static double _zoom = 3;
        private static ITileCompression _compression = Lz77Rle.Format;
        private static TileEncoding _encoding = TileEncoding.Planar4Bpp;

        public GraphicsWindow()
        {
            InitializeComponent();
            ThemeManager.Register(this);
            int last = RomDocument.Current.Length - RomDocument.Current.HeaderSize - 1;
            SpriteOffset.Maximum = PaletteOffset.Maximum = last;
            SpriteOffset.Value = Math.Min(_sprite, last);
            PaletteOffset.Value = Math.Min(_palette, last);
            SheetHeight.Value = _height;
            Zoom.Value = _zoom;
            Compression.SelectedValue = _compression == null ? "None" : nameof(Lz77Rle);
            TileFormat.SelectedValue = _encoding.ToString();
            Picture.Field.Name = "Graphics viewer";

            foreach (var box in new[] { SpriteOffset, PaletteOffset, SheetHeight }) box.ValueEntered += (s, e) => ShowImage();
            Compression.SelectionChanged += (s, e) => ShowImage();
            TileFormat.SelectionChanged += (s, e) => ShowImage();
            Zoom.ValueChanged += (s, e) => Picture.Zoom = _zoom = Zoom.Value;
            BlocksButton.Click += (s, e) => PickBlock();
            Loaded += (s, e) => ShowImage();
        }

        private void ShowImage()
        {
            _sprite = (int)SpriteOffset.Value;
            _palette = (int)PaletteOffset.Value;
            _height = (int)(SheetHeight.Value + 7) / 8 * 8;
            _compression = (string)Compression.SelectedValue == "None" ? null : Lz77Rle.Format;
            _encoding = (TileEncoding)Enum.Parse(typeof(TileEncoding), (string)TileFormat.SelectedValue);

            Picture.Zoom = _zoom;
            Picture.Offset = _sprite;
            Picture.SheetHeight = _height;
            Picture.Picture.PaletteOffset = _palette;
            Picture.Picture.Compression = _compression;
            Picture.Picture.Encoding = _encoding;
            Picture.Reload();
            BlocksButton.IsEnabled = Picture.Picture.BlockOffsets.Count > 0;
        }

        private void PickBlock()
        {
            string picked = ChoiceWindow.Pick(this, "Go to block", "These compressed blocks follow each other.",
                Picture.Picture.BlockOffsets.Select(o => HexConvert.ToAddress(o)).ToList());
            if (picked == null) return;
            SpriteOffset.Value = HexConvert.ToInt(picked);
            ShowImage();
        }
    }
}
