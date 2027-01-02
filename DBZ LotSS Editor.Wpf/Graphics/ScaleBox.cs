using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor
{
    /// <summary>How large a picture is shown: a list, two buttons, the mouse wheel over the picture, and the keys + and -.</summary>
    public sealed class ScaleBox : StackPanel
    {
        private sealed class Level
        {
            public double Scale;
            public string Name;
            public override string ToString() => Name;
        }

        private const int WheelStep = 120;
        private static readonly double[] Scales = { 0.25, 0.5, 1, 1.5, 2, 3, 4, 6, 8 };
        private readonly ComboBox _list = new ComboBox();
        private readonly Button _smaller, _larger;
        private FrameworkElement _picture;
        private Window _window;
        private string _fitText;
        private int _wheel;

        public ScaleBox()
        {
            Orientation = Orientation.Horizontal;
            _smaller = CreateButton("Icon.Minus", "Smaller (-)", -1);
            _larger = CreateButton("Icon.Plus", "Larger (+)", 1);
            Children.Add(new HexField
            {
                Header = "Scale", Width = 150, Content = _list,
                ToolTip = "Only for this page. It does not change the exported picture.\nThe mouse wheel over the picture and the keys + and - do the same. Hold Shift to scroll with the wheel."
            });
            Children.Add(_smaller);
            Children.Add(_larger);
            Fill(1);
            _list.SelectionChanged += (s, e) => { if (_list.SelectedItem != null) Report(null); };
        }

        private Button CreateButton(string icon, string hint, int direction)
        {
            var button = new Button { ToolTip = hint, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 2, 15) };
            button.SetResourceReference(StyleProperty, "Hex.IconButton");
            button.SetResourceReference(TagProperty, icon);
            button.Click += (s, e) => Step(direction, null);
            return button;
        }

        /// <summary>The name of the entry which shows everything at once. Without it, there is no such entry.</summary>
        public string FitText
        {
            get => _fitText;
            set
            {
                _fitText = value;
                Fill(0);
            }
        }

        /// <summary>The scale for <see cref="FitText"/>.</summary>
        public Func<double> FindFit { get; set; }

        private void Fill(double selected)
        {
            var levels = Scales.Select(s => new Level { Scale = s, Name = $"{s * 100:0} %" }).ToList();
            if (_fitText != null) levels.Insert(0, new Level { Name = _fitText });
            _list.ItemsSource = levels;
            Select(selected);
        }

        private void Select(double scale) => _list.SelectedItem = ((IEnumerable<Level>)_list.ItemsSource).First(l => l.Scale == scale);

        /// <summary>1 is the real size.</summary>
        public double Scale
        {
            get => _list.SelectedItem is Level level && level.Scale > 0 ? level.Scale : FindFit?.Invoke() ?? 1;
            set => Select(value);
        }

        /// <summary>Raised after another scale was chosen, with the place of the mouse in the picture when it was the wheel.</summary>
        public event EventHandler<Point?> Changed;

        private Point? _place;

        private void Report(Point? place)
        {
            ShowButtons();
            Changed?.Invoke(this, place ?? _place);
        }

        private void ShowButtons()
        {
            _smaller.IsEnabled = Scales.Any(s => s < Scale - 0.001);
            _larger.IsEnabled = Scales.Any(s => s > Scale + 0.001);
        }

        /// <summary>Goes to the next scale in a direction.</summary>
        public void Step(int direction, Point? place)
        {
            double now = Scale;
            var next = direction > 0 ? Scales.Where(s => s > now + 0.001) : Scales.Where(s => s < now - 0.001).Reverse();
            if (!next.Any()) return;
            _place = place;
            Select(next.First());
            _place = null;
        }

        /// <summary>Call this once with the picture which has this scale.</summary>
        public void Attach(FrameworkElement picture)
        {
            _picture = picture;
            picture.PreviewMouseWheel += (s, e) =>
            {
                // With Shift, the wheel scrolls as everywhere else.
                if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) return;
                e.Handled = true;
                if (Math.Sign(e.Delta) != Math.Sign(_wheel)) _wheel = 0;
                // Touchpads send many small steps.
                _wheel += e.Delta;
                if (Math.Abs(_wheel) < WheelStep) return;
                _wheel = 0;
                Step(Math.Sign(e.Delta), e.GetPosition(picture));
            };
            picture.IsVisibleChanged += (s, e) => Listen();
            picture.Loaded += (s, e) => Listen();
            picture.Unloaded += (s, e) => Listen();
        }

        /// <summary>The keys work wherever the focus is, so the user does not have to click the picture first.</summary>
        private void Listen()
        {
            if (_window != null) _window.PreviewKeyDown -= OnKey;
            _window = _picture.IsVisible ? Window.GetWindow(_picture) : null;
            if (_window != null) _window.PreviewKeyDown += OnKey;
        }

        private void OnKey(object sender, KeyEventArgs e)
        {
            if (Keyboard.FocusedElement is TextBoxBase || (Keyboard.Modifiers & ~ModifierKeys.Shift) != 0) return;
            int direction = e.Key == Key.Add || e.Key == Key.OemPlus ? 1 : e.Key == Key.Subtract || e.Key == Key.OemMinus ? -1 : 0;
            if (direction == 0) return;
            Step(direction, null);
            e.Handled = true;
        }
    }
}
