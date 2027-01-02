using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DBZ_LotSS_Editor
{
    /// <summary>A picture which can be larger than its place. It is moved by dragging it, and a place in it can be marked.</summary>
    public partial class LargePicture : UserControl
    {
        private const double ClickDistance = 4;
        private ScaleBox _scale;
        private Size _size;
        private Rect _mark = Rect.Empty;
        private Point? _start;
        private Point _offset;
        private bool _isDragged;

        public LargePicture()
        {
            InitializeComponent();
            Place.MouseLeftButtonDown += (s, e) =>
            {
                _start = e.GetPosition(Viewer);
                _offset = new Point(Viewer.HorizontalOffset, Viewer.VerticalOffset);
                _isDragged = false;
                Place.CaptureMouse();
            };
            Place.MouseMove += (s, e) =>
            {
                if (!(_start is Point start)) return;
                var way = e.GetPosition(Viewer) - start;
                if (!_isDragged && way.Length < ClickDistance) return;
                _isDragged = true;
                Place.Cursor = Cursors.ScrollAll;
                Viewer.ScrollToHorizontalOffset(_offset.X - way.X);
                Viewer.ScrollToVerticalOffset(_offset.Y - way.Y);
            };
            Place.MouseLeftButtonUp += (s, e) =>
            {
                bool isClick = _start != null && !_isDragged;
                var point = e.GetPosition(Place);
                Place.ReleaseMouseCapture();
                if (isClick && _size.Width > 0) Clicked?.Invoke(this, new Point(point.X / _scale.Scale, point.Y / _scale.Scale));
            };
            Place.LostMouseCapture += (s, e) =>
            {
                _start = null;
                Place.Cursor = null;
            };
        }

        /// <summary>Raised with the pixel of the picture which was clicked.</summary>
        public event EventHandler<Point> Clicked;

        /// <summary>Call this once.</summary>
        public void Connect(ScaleBox scale)
        {
            _scale = scale;
            scale.Attach(Place);
            scale.Changed += (s, place) =>
            {
                double before = Picture.Width;
                // Without the mouse, the middle stays where it is.
                var fixedPoint = place ?? new Point(Viewer.HorizontalOffset + Viewer.ViewportWidth / 2, Viewer.VerticalOffset + Viewer.ViewportHeight / 2);
                var onScreen = new Point(fixedPoint.X - Viewer.HorizontalOffset, fixedPoint.Y - Viewer.VerticalOffset);
                ShowSize();
                if (_size.Width == 0 || double.IsNaN(before) || before == 0) return;
                double factor = Picture.Width / before;
                Viewer.UpdateLayout();
                Viewer.ScrollToHorizontalOffset(fixedPoint.X * factor - onScreen.X);
                Viewer.ScrollToVerticalOffset(fixedPoint.Y * factor - onScreen.Y);
            };
        }

        public void Show(BitmapSource image, bool keepsPlace)
        {
            Picture.Source = image;
            _size = image == null ? new Size() : new Size(image.PixelWidth, image.PixelHeight);
            if (image != null) ShowSize();
            if (!keepsPlace) Viewer.ScrollToHome();
        }

        /// <summary>Marks a part of the picture, in its pixels.</summary>
        /// <param name="bringIntoView">Scrolls to it when it cannot be seen.</param>
        public void Mark(Rect place, bool bringIntoView)
        {
            _mark = place;
            ShowMark();
            if (!bringIntoView || place.IsEmpty) return;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                double scale = _scale.Scale;
                if (place.Left * scale < Viewer.HorizontalOffset || place.Right * scale > Viewer.HorizontalOffset + Viewer.ViewportWidth) Viewer.ScrollToHorizontalOffset(place.Left * scale - Viewer.ViewportWidth / 2);
                if (place.Top * scale < Viewer.VerticalOffset || place.Bottom * scale > Viewer.VerticalOffset + Viewer.ViewportHeight) Viewer.ScrollToVerticalOffset(place.Top * scale - Viewer.ViewportHeight / 2);
            }));
        }

        private void ShowSize()
        {
            double scale = _scale.Scale;
            Picture.Width = Place.Width = _size.Width * scale;
            Picture.Height = Place.Height = _size.Height * scale;
            RenderOptions.SetBitmapScalingMode(Picture, scale < 1 ? BitmapScalingMode.HighQuality : BitmapScalingMode.NearestNeighbor);
            ShowMark();
        }

        private void ShowMark()
        {
            Marker.Visibility = _mark.IsEmpty ? Visibility.Collapsed : Visibility.Visible;
            if (_mark.IsEmpty) return;
            double scale = _scale.Scale;
            Canvas.SetLeft(Marker, _mark.Left * scale - 2);
            Canvas.SetTop(Marker, _mark.Top * scale - 2);
            Marker.Width = _mark.Width * scale + 4;
            Marker.Height = _mark.Height * scale + 4;
        }
    }
}
