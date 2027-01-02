using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor
{
    /// <summary>Shows which blocks and tiles a map is made of, and lets the user change them.</summary>
    public partial class MapAssemblyView : UserControl
    {
        private const double NarrowWidth = 640;
        private MapBackground _background;
        private bool _loading;
        private int _place, _part;

        /// <summary>Something to choose with its picture, which is drawn when it scrolls into view.</summary>
        public sealed class PictureItem
        {
            private readonly Func<BitmapSource> _draw;
            private BitmapSource _image;

            internal PictureItem(int number, string name, Func<BitmapSource> draw)
            {
                Number = number;
                Name = name;
                _draw = draw;
            }

            public int Number { get; }
            public string Name { get; }
            public BitmapSource Image => _image ?? (_image = _draw());
            public override string ToString() => Name;
        }

        public MapAssemblyView()
        {
            InitializeComponent();
            Scale.Scale = 2;
            Map.Connect(Scale);
            // In a small window, the map needs the whole width.
            SizeChanged += (s, e) =>
            {
                bool isNarrow = ActualWidth < NarrowWidth;
                DockPanel.SetDock(Panel, isNarrow ? Dock.Bottom : Dock.Right);
                Panel.HorizontalAlignment = isNarrow ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
                Panel.Margin = isNarrow ? new Thickness(0, 16, 0, 0) : new Thickness(20, 0, 0, 0);
                Map.MaxHeight = isNarrow ? 320 : 620;
            };
            Map.Clicked += (s, point) => Select((int)point.Y / MapBackground.Block * _background.BlocksPerRow + (int)point.X / MapBackground.Block, 0, false);
            Picture.MouseLeftButtonDown += (s, e) =>
            {
                var point = e.GetPosition(Picture);
                Select(_place, (point.Y >= Picture.Height / 2 ? MapBackground.BlockTiles : 0) + (point.X >= Picture.Width / 2 ? 1 : 0), false);
            };
            BlockChoice.SelectionChanged += (s, e) => { if (BlockChoice.SelectedItem is PictureItem item) Change(b => (int[])_blocks[item.Number].Clone()); };
            TileChoice.SelectionChanged += (s, e) => { if (TileChoice.SelectedItem is PictureItem item) ChangePart(w => MapBackground.WithTile(w, item.Number)); };
            RowChoice.SelectionChanged += (s, e) => { if (RowChoice.SelectedItem is PictureItem item) ChangePart(w => MapBackground.WithRow(w, item.Number)); };
            FlipX.Click += (s, e) => ChangePart(SetFlip);
            FlipY.Click += (s, e) => ChangePart(SetFlip);
        }

        private int SetFlip(int word) => MapBackground.WithFlip(word, FlipX.IsChecked == true, FlipY.IsChecked == true);

        /// <summary>Raised after the blocks of the background were changed, which still has to be saved.</summary>
        public event EventHandler Changed;

        private List<int[]> _blocks = new List<int[]>();

        /// <param name="isSame">It is the map from before, so the selection stays.</param>
        internal void Show(MapBackground background, BitmapSource picture, bool isSame)
        {
            _background = background;
            _blocks = background.ListBlocks();
            Map.Show(picture, isSame);
            if (isSame && _place < background.BlockCount) Select(_place, _part, false);
            else Select(0, 0, false);
        }

        public void Select(int place, int part, bool bringIntoView)
        {
            if (_background == null || place < 0 || place >= _background.BlockCount) return;
            _place = place;
            _part = part;
            _loading = true;
            var block = _background.ReadBlock(place);
            int word = block[part], count = _background.FindBlocks(block).Count, size = MapBackground.Block, column = place % _background.BlocksPerRow, row = place / _background.BlocksPerRow;
            Map.Mark(new Rect(column * size, row * size, size, size), bringIntoView);
            Info.Text = $"Column {column + 1}, row {row + 1}. " + (count == 1 ? "This block is only here." : $"This block is at {count:N0} places of this map.");
            BlockImage.Source = ImageFile.ToBitmap(_background.RenderBlock(block), _background.Palette);
            Canvas.SetLeft(Marker, part % MapBackground.BlockTiles * Picture.Width / 2 - 1);
            Canvas.SetTop(Marker, part / MapBackground.BlockTiles * Picture.Height / 2 - 1);

            var background = _background;
            var blocks = _blocks.Select((b, i) => new PictureItem(i, $"Block {i + 1}", () => ImageFile.ToBitmap(background.RenderBlock(b), background.Palette))).ToList();
            BlockChoice.ItemsSource = blocks;
            BlockChoice.SelectedItem = blocks.FirstOrDefault(b => _blocks[b.Number].SequenceEqual(block));
            var tiles = Enumerable.Range(0, background.Tiles.Count).Select(t => new PictureItem(t, $"Tile {t:X3}", () => DrawTile(background, MapBackground.WithTile(MapBackground.WithFlip(word, false, false), t)))).ToList();
            TileChoice.ItemsSource = tiles;
            TileChoice.SelectedItem = tiles.FirstOrDefault(t => t.Number == MapBackground.TileOf(word));
            int first = MapBackgrounds.FirstRow, now = MapBackground.RowOf(word);
            var rows = Enumerable.Range(first, MapBackgrounds.OwnRows).Select(r => new PictureItem(r, $"Palette {r - first + 1}", null)).ToList();
            if (now < first || now >= first + MapBackgrounds.OwnRows) rows.Add(new PictureItem(now, "A palette of all maps", null));
            RowChoice.ItemsSource = rows;
            RowChoice.SelectedItem = rows.First(r => r.Number == now);
            FlipX.IsChecked = MapBackground.IsFlippedX(word);
            FlipY.IsChecked = MapBackground.IsFlippedY(word);
            _loading = false;
        }

        private static BitmapSource DrawTile(MapBackground background, int word) =>
            ImageFile.ToBitmap(new HexTools.Core.IndexedImage(MapBackground.Tile, MapBackground.Tile, background.Pixels(word)), background.Palette);

        private void ChangePart(Func<int, int> change) => Change(block =>
        {
            block[_part] = change(block[_part]);
            return block;
        });

        private void Change(Func<int[], int[]> change)
        {
            if (_loading || _background == null) return;
            var before = _background.ReadBlock(_place);
            var after = change((int[])before.Clone());
            if (after.SequenceEqual(before)) return;
            _background.WriteBlock(Scope.SelectedIndex == 0 ? _background.FindBlocks(before) : new List<int> { _place }, after);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
