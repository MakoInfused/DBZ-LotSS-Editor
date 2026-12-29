using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor
{
    /// <summary>Shows one pose at a time on a screen of the console.</summary>
    public partial class PoseView : UserControl
    {
        private const int ScreenWidth = 256, ScreenHeight = 224, Zoom = 2;
        private static readonly Rgb Backdrop = new Rgb(32, 32, 40);
        private readonly DispatcherTimer _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        private bool _loading;

        public PoseView()
        {
            InitializeComponent();
            PoseChoice.SelectionChanged += (s, e) =>
            {
                if (_loading) return;
                PoseSelected?.Invoke(this, EventArgs.Empty);
                Draw();
            };
            RenameButton.Click += (s, e) => RenameRequested?.Invoke(this, PoseChoice.SelectedIndex);
            PreviousButton.Click += (s, e) => Step(-1);
            NextButton.Click += (s, e) => Step(1);
            Mirrored.Click += (s, e) => Draw();
            Play.Click += (s, e) => _timer.IsEnabled = Play.IsChecked == true;
            _timer.Tick += (s, e) =>
            {
                // Stops by itself when the user goes somewhere else.
                if (IsVisible) Step(1);
                else Play.IsChecked = _timer.IsEnabled = false;
            };
        }

        /// <summary>Raised when another pose is shown.</summary>
        public event EventHandler PoseSelected;

        /// <summary>Raised with the number of the pose which should get another name.</summary>
        public event EventHandler<int> RenameRequested;
        public int SelectedPose => PoseChoice.SelectedIndex;

        /// <summary>Draws a pose the way it is used, or null to put it in the middle of the screen.</summary>
        internal Func<Pose, ColorImage> Scene { get; set; }

        internal void Show(IPoseSource source, int pose)
        {
            _loading = true;
            _source = source;
            Viewer.Visibility = source.Poses.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            Mirrored.Visibility = Scene == null ? Visibility.Visible : Visibility.Collapsed;
            Remark.Text = source.Remark ?? "";
            RenameButton.Visibility = source is INamedPoses ? Visibility.Visible : Visibility.Collapsed;
            PoseChoice.ItemsSource = source.Poses;
            PoseChoice.SelectedIndex = Math.Max(0, Math.Min(pose, source.Poses.Count - 1));
            _loading = false;
            Draw();
        }

        private IPoseSource _source;

        private void Step(int direction)
        {
            int count = PoseChoice.Items.Count;
            if (count > 0) PoseChoice.SelectedIndex = (PoseChoice.SelectedIndex + direction + count) % count;
        }

        private void Draw()
        {
            if (!(PoseChoice.SelectedItem is Pose pose)) return;
            var image = Scene?.Invoke(pose) ?? DrawScreen(pose, Mirrored.IsChecked == true);
            Screen.Source = ImageFile.ToBitmap(image);
            Screen.Width = image.Width * Zoom;
            Screen.Height = image.Height * Zoom;
        }

        private ColorImage DrawScreen(Pose pose, bool mirrored)
        {
            var scene = _source.DrawScene(pose);
            if (scene != null) return mirrored ? scene.Mirror() : scene;

            var screen = new ColorImage(ScreenWidth, ScreenHeight, Backdrop);
            var bounds = pose.Bounds;
            // Positions are relative to the origin of the pose, which is mirrored as well.
            screen.Draw(pose.Render(bounds), pose.Palette, ScreenWidth / 2 + (mirrored ? -bounds.Right : bounds.Left), ScreenHeight / 2 + bounds.Top, mirrored);
            return screen;
        }
    }
}
