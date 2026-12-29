using System.Collections.Generic;
using System.Windows;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor.Tools
{
    /// <summary>Lets the user pick one entry of a list.</summary>
    public partial class ChoiceWindow : Window
    {
        private ChoiceWindow()
        {
            InitializeComponent();
            ThemeManager.Register(this);
            AcceptButton.Click += (s, e) => DialogResult = true;
            List.MouseDoubleClick += (s, e) => { if (List.SelectedItem != null) DialogResult = true; };
        }

        public static T Pick<T>(DependencyObject owner, string title, string description, IReadOnlyList<T> items) where T : class
        {
            var window = new ChoiceWindow { Title = title, Owner = GetWindow(owner) };
            window.Heading.Text = title;
            window.Description.Text = description;
            window.List.ItemsSource = items;
            window.List.SelectedIndex = 0;
            return window.ShowDialog() == true ? window.List.SelectedItem as T : null;
        }
    }
}
