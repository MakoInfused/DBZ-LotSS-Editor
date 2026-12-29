using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor
{
    /// <summary>Shows which tiles a pose is made of and lets the user change them.</summary>
    public partial class AssemblyView : UserControl
    {
        private const int Zoom = 4;
        private IPoseSource _source;
        private SpriteBounds _bounds;
        private bool _loading;

        public sealed class TileItem
        {
            private readonly Func<BitmapSource> _draw;
            private BitmapSource _image;

            internal TileItem(int tile, Func<BitmapSource> draw)
            {
                Tile = tile;
                _draw = draw;
            }

            public int Tile { get; }
            public string Name => $"Tile {Tile:X2}";

            /// <summary>Drawn when it scrolls into view.</summary>
            public BitmapSource Image => _image ?? (_image = _draw());
            public override string ToString() => Name;
        }

        public AssemblyView()
        {
            InitializeComponent();
            PoseChoice.SelectionChanged += (s, e) =>
            {
                if (_loading) return;
                PoseSelected?.Invoke(this, EventArgs.Empty);
                ShowPose(0);
            };
            RenameButton.Click += (s, e) => RenameRequested?.Invoke(this, PoseChoice.SelectedIndex);
            Pieces.SelectionChanged += (s, e) => { if (!_loading) ShowPiece(); };
            TileChoice.SelectionChanged += (s, e) => { if (TileChoice.SelectedItem is TileItem item) Change(p => p.Tile = item.Tile); };
            PieceX.ValueEntered += (s, e) => Change(p => p.X = (int)PieceX.Value);
            PieceY.ValueEntered += (s, e) => Change(p => p.Y = (int)PieceY.Value);
            FlipX.Click += (s, e) => Change(p => p.FlipX = FlipX.IsChecked == true);
            FlipY.Click += (s, e) => Change(p => p.FlipY = FlipY.IsChecked == true);
            PaletteChoice.ItemsSource = Enumerable.Range(1, 8).Select(i => $"Palette {i}").ToList();
            PaletteChoice.SelectionChanged += (s, e) => Change(p => p.Attributes = p.Attributes & ~0x1C | PaletteChoice.SelectedIndex << 2);
            AddButton.Click += (s, e) => Rearrange((list, i) =>
            {
                list.Insert(i + 1, list[i].Clone());
                return i + 1;
            });
            RemoveButton.Click += (s, e) => Rearrange((list, i) =>
            {
                if (list.Count > 1) list.RemoveAt(i);
                return Math.Min(i, list.Count - 1);
            });
            BackButton.Click += (s, e) => Rearrange((list, i) => Swap(list, i, i - 1));
            FrontButton.Click += (s, e) => Rearrange((list, i) => Swap(list, i, i + 1));
            Picture.MouseLeftButtonDown += (s, e) => PickPiece(e.GetPosition(Picture));
        }

        /// <summary>Raised when the user picks another pose.</summary>
        public event EventHandler PoseSelected;

        /// <summary>Raised with the number of the pose which should get another name.</summary>
        public event EventHandler<int> RenameRequested;
        public int SelectedPose => PoseChoice.SelectedIndex;
        private Pose Current => PoseChoice.SelectedItem as Pose;
        private int PieceSize => Current.Large ? 16 : 8;

        internal void Show(IPoseSource source, int pose, bool canAddPieces)
        {
            int piece = Pieces.SelectedIndex;
            bool samePose = pose == PoseChoice.SelectedIndex;
            _source = source;
            _loading = true;
            PieceButtons.Visibility = canAddPieces ? Visibility.Visible : Visibility.Collapsed;
            Editor.Visibility = source.CanEditPieces ? Visibility.Visible : Visibility.Collapsed;
            Remark.Text = source.Remark ?? "";
            RenameButton.Visibility = source is INamedPoses ? Visibility.Visible : Visibility.Collapsed;
            PoseChoice.ItemsSource = source.Poses;
            PoseChoice.SelectedIndex = Math.Max(0, Math.Min(pose, source.Poses.Count - 1));
            _loading = false;
            if (source.CanEditPieces) ShowPose(samePose ? piece : 0);
        }

        private void ShowPose(int piece)
        {
            if (Current == null) return;
            _loading = true;
            Note.Text = Current.Note ?? "";
            Note.Visibility = Current.Note == null ? Visibility.Collapsed : Visibility.Visible;
            var bounds = Current.Bounds;
            _bounds = new SpriteBounds(bounds.Left - 8, bounds.Top - 8, bounds.Right + 8, bounds.Bottom + 8);
            PoseImage.Source = ImageFile.ToBitmap(Draw(Current.Pieces, _bounds));
            Picture.Width = _bounds.Width * Zoom;
            Picture.Height = _bounds.Height * Zoom;
            Pieces.ItemsSource = Current.Pieces.Select((p, i) =>
                $"{i + 1,3}   Tile {p.Tile:X2}   {p.X}, {p.Y}{(p.FlipX ? "  ↔" : "")}{(p.FlipY ? "  ↕" : "")}").ToList();
            Pieces.SelectedIndex = Math.Max(0, Math.Min(piece, Current.Pieces.Count - 1));
            Pieces.ScrollIntoView(Pieces.SelectedItem);
            _loading = false;
            ShowPiece();
        }

        private ColorImage Draw(IReadOnlyList<SpritePiece> pieces, SpriteBounds bounds)
        {
            var image = new ColorImage(bounds.Width, bounds.Height);
            image.Draw(SpriteAssembly.Render(pieces, Current.Tiles, bounds, Current.Large, Current.Encoding), Current.Palette, 0, 0);
            return image;
        }

        private void ShowPiece()
        {
            if (Current == null || Pieces.SelectedIndex < 0) return;
            _loading = true;
            var piece = Current.Pieces[Pieces.SelectedIndex];
            int size = PieceSize, step = Current.Large ? 2 : 1, total = Current.TileCount;
            // Portraits share the memory with others, so only the tiles of this one are offered.
            bool isPortrait = Current.Large && _source is PortraitLayouts;
            int first = isPortrait ? piece.Tile & ~0x1F : 0, count = isPortrait ? 16 : total;
            var tiles = new List<TileItem>();
            for (int tile = first; tile < first + count; tile += step)
            {
                // Large pieces use the tiles of two rows.
                if (Current.Large && tile / 16 % 2 != 0) continue;
                tiles.Add(CreateTile(piece, tile, size));
            }
            if (tiles.All(t => t.Tile != piece.Tile)) tiles.Add(CreateTile(piece, piece.Tile, size));
            TileChoice.ItemsSource = tiles;
            TileChoice.SelectedItem = tiles.First(t => t.Tile == piece.Tile);
            PieceX.Value = piece.X;
            PieceY.Value = piece.Y;
            PieceX.Increment = PieceY.Increment = Current.IsBackground || Current.IsGrid ? 8 : 1;
            FlipX.IsEnabled = FlipY.IsEnabled = !Current.IsGrid;
            PaletteField.Visibility = Current.IsBackground ? Visibility.Visible : Visibility.Collapsed;
            PaletteChoice.SelectedIndex = piece.Attributes >> 2 & 7;
            FlipX.IsChecked = piece.FlipX;
            FlipY.IsChecked = piece.FlipY;
            Canvas.SetLeft(Marker, (piece.X - _bounds.Left) * Zoom - 1);
            Canvas.SetTop(Marker, (piece.Y - _bounds.Top) * Zoom - 1);
            Marker.Width = Marker.Height = size * Zoom + 2;
            _loading = false;
        }

        private TileItem CreateTile(SpritePiece piece, int tile, int size)
        {
            var pose = Current;
            return new TileItem(tile, () =>
            {
                var image = new ColorImage(size, size);
                image.Draw(SpriteAssembly.Render(new[] { new SpritePiece { Tile = tile, Attributes = piece.Attributes & 0x1C } }, pose.Tiles, new SpriteBounds(0, 0, size, size), pose.Large, pose.Encoding), pose.Palette, 0, 0);
                return ImageFile.ToBitmap(image);
            });
        }

        private void PickPiece(Point point)
        {
            int x = (int)(point.X / Zoom) + _bounds.Left, y = (int)(point.Y / Zoom) + _bounds.Top, size = PieceSize;
            int found = Current.Pieces.FindLastIndex(p => x >= p.X && x < p.X + size && y >= p.Y && y < p.Y + size);
            if (found < 0) return;
            Pieces.SelectedIndex = found;
            Pieces.ScrollIntoView(Pieces.SelectedItem);
        }

        private static int Swap(List<SpritePiece> list, int from, int to)
        {
            if (to < 0 || to >= list.Count) return from;
            var piece = list[from];
            list[from] = list[to];
            list[to] = piece;
            return to;
        }

        private void Change(Action<SpritePiece> change)
        {
            if (!_loading) Rearrange((list, i) =>
            {
                change(list[i]);
                return i;
            });
        }

        /// <param name="change">Changes a copy of the pieces and returns which one to select.</param>
        private void Rearrange(Func<List<SpritePiece>, int, int> change)
        {
            if (Current == null || Pieces.SelectedIndex < 0) return;
            int before = Pieces.SelectedIndex;
            var pieces = Current.Pieces.Select(p => p.Clone()).ToList();
            int selected = change(pieces, before);
            try
            {
                // Saving loads the poses again, which shows the selected piece.
                _loading = true;
                Pieces.SelectedIndex = selected < Pieces.Items.Count ? selected : before;
                _loading = false;
                _source.SavePieces(Current, pieces);
                if (selected < Pieces.Items.Count) Pieces.SelectedIndex = selected;
            }
            catch (InvalidOperationException ex)
            {
                FieldHost.Report(Current.Name, ex.Message);
                ShowPose(before);
            }
        }
    }
}
