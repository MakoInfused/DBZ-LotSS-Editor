using System;
using System.Collections.Generic;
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

        /// <summary>Where the user was before a place was picked.</summary>
        private readonly Stack<int> _before = new Stack<int>();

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
            Compression.ItemsSource = TileCompressions.All.Select(c => c.Key).ToList();
            Compression.SelectedItem = TileCompressions.All.First(c => c.Value == _compression).Key;
            TileFormat.ItemsSource = TileCodec.Names.Select(n => n.Value).ToList();
            TileFormat.SelectedItem = TileCodec.Names.First(n => n.Key == _encoding).Value;
            Picture.Field.Name = "Graphics editor";
            Picture.OffsetPicked += (s, offset) => GoTo(offset);
            BackButton.Click += (s, e) =>
            {
                SpriteOffset.Value = _before.Pop();
                ShowImage();
            };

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
            _compression = TileCompressions.All[Compression.SelectedIndex].Value;
            _encoding = TileCodec.Names[TileFormat.SelectedIndex].Key;

            Picture.Zoom = _zoom;
            Picture.Offset = _sprite;
            Picture.SheetHeight = _height;
            Picture.Picture.PaletteOffset = _palette;
            Picture.Picture.Compression = _compression;
            Picture.Picture.Encoding = _encoding;
            Picture.Reload();
            BlocksButton.IsEnabled = Picture.Picture.BlockOffsets.Count > 0;
            BackButton.IsEnabled = _before.Count > 0;
        }

        private void PickBlock()
        {
            string picked = ChoiceWindow.Pick(this, "Go to block", "These compressed blocks follow each other.",
                Picture.Picture.BlockOffsets.Select(o => HexConvert.ToAddress(o)).ToList());
            if (picked != null) GoTo(HexConvert.ToInt(picked));
        }

        private void GoTo(int offset)
        {
            _before.Push((int)SpriteOffset.Value);
            SpriteOffset.Value = offset;
            ShowImage();
        }
    }
}
