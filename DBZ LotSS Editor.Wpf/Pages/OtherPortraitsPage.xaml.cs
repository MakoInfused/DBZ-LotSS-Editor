using System.Windows.Controls;
using HexTools.Core;

namespace DBZ_LotSS_Editor.Pages
{
    /// <summary>Portraits behind those of the battlers and items, which only appear in dialogues and scenes.</summary>
    public partial class OtherPortraitsPage : UserControl
    {
        public OtherPortraitsPage()
        {
            InitializeComponent();
            ListPictures.ShowPortrait(PortraitPreview, PortraitPalette, PortraitSpriteIndex, Records);
            RomDocument.Current.Editing += OnEditing;
        }

        /// <summary>The game has a second copy of which half is shown, and it looks at that one when it shows such a portrait by itself.</summary>
        private void OnEditing(object sender, RomChange change)
        {
            if (change.Source != PortraitSpriteIndex.Field) return;
            var rom = RomDocument.Current;
            int number = Records.SelectedIndex + GameLayout.Get("OtherPortraits.HalfCopyFirst"), at = rom.HeaderSize + GameLayout.Get("OtherPortraits.HalfCopy") + number / 8;
            byte bit = (byte)(1 << number % 8);
            change.AlsoWrite(at, new[] { (byte)(rom.Data[at] & ~bit | (PortraitSpriteIndex.IsChecked == true ? bit : 0)) });
        }
    }
}
