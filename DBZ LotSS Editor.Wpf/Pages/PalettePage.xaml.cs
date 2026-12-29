using System.Windows.Controls;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor.Pages
{
    /// <summary>Edits one of the palette lists.</summary>
    public partial class PalettePage : UserControl
    {
        /// <param name="bank">Added to the addresses in the list.</param>
        public PalettePage(string definition, string title, int bank, int colors)
        {
            InitializeComponent();
            FieldHost.SetPage(this, title);
            Records.ItemSource = definition;
            Bank.Offset = bank;
            Palette.Colors = colors;
            Palette.ExportName = () => ExportNames.Create(definition, Records);
        }
    }
}
