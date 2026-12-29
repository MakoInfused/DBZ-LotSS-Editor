using System.Linq;
using System.Windows.Controls;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor.Pages
{
    public partial class GlobalPage : UserControl
    {
        private const byte NoCharacter = 0xFF;

        public GlobalPage()
        {
            InitializeComponent();
            // The page lives as long as the program, so there is no need to unsubscribe.
            RomDocument.Current.Editing += OnEditing;
            ExpandStorage.Changing += (s, e) =>
            {
                var rom = RomDocument.Current;
                if (ExpandedStorage.IsEnabled(rom) && ExpandedStorage.IsUsed(rom))
                    e.Cancel = !Dialog.Confirm(this, "Remove the expanded storage?",
                        "There is data in it, for example graphics which were moved there. It will be cut off, and whatever uses it will be broken in the game.", "Remove");
            };
        }

        private void OnEditing(object sender, RomChange change)
        {
            var rom = RomDocument.Current;
            if (change.Source == ExpandStorage.Field)
            {
                bool expand = ((SwitchField)ExpandStorage.Field).Value;
                // Never cut off a ROM which was larger to begin with.
                int size = rom.HeaderSize + (expand ? ExpandedStorage.ExpandedSize : ExpandedStorage.NormalSize);
                bool isNew = expand && rom.Length <= rom.HeaderSize + ExpandedStorage.NormalSize;
                if (expand ? rom.Length < size : rom.Length == rom.HeaderSize + ExpandedStorage.ExpandedSize) change.AlsoResize(size);
                // The mark of the editor, and an empty table for what will be moved.
                if (isNew) change.AlsoWrite(rom.HeaderSize + AddressBook.Layout.Header, AddressBook.EmptyTable);
            }
            else if (change.Source == Character1.Field || change.Source == Character2.Field)
            {
                int count = new[] { "Global.Party1", "Global.Party2" }.Count(name => rom.Data[rom.HeaderSize + GameLayout.Get(name)] != NoCharacter);
                change.AlsoWrite(rom.HeaderSize + GameLayout.Get("Global.PartySize"), new[] { (byte)count });
            }
        }
    }
}
