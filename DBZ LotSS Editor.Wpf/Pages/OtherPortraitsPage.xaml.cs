using System.Windows.Controls;

namespace DBZ_LotSS_Editor.Pages
{
    /// <summary>Portraits behind those of the battlers and items, which only appear in dialogues and scenes.</summary>
    public partial class OtherPortraitsPage : UserControl
    {
        public OtherPortraitsPage()
        {
            InitializeComponent();
            ListPictures.ShowPortrait(PortraitPreview, PortraitPalette, PortraitSpriteIndex, Records);
        }
    }
}
