using System;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor.Tools
{
    public partial class AboutWindow : Window
    {
        public AboutWindow()
        {
            InitializeComponent();
            ThemeManager.Register(this);
            var assembly = Assembly.GetExecutingAssembly();
            Product.Text = Read<AssemblyProductAttribute>(a => a.Product);
            Version.Text = "Version " + assembly.GetName().Version.ToString(3);
            Description.Text = Read<AssemblyDescriptionAttribute>(a => a.Description);
            Author.Text = Read<AssemblyTrademarkAttribute>(a => a.Trademark);
            Copyright.Text = Read<AssemblyCopyrightAttribute>(a => a.Copyright);
            Credits.RequestNavigate += (s, e) => Process.Start(e.Uri.AbsoluteUri);

            string Read<T>(Func<T, string> value) where T : Attribute
            {
                var attribute = assembly.GetCustomAttribute<T>();
                return attribute == null ? "" : value(attribute);
            }
        }
    }
}
