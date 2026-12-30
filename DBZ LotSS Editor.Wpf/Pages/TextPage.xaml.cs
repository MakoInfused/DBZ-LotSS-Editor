using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor.Pages
{
    /// <summary>Edits one of the text lists.</summary>
    public partial class TextPage : UserControl
    {
        /// <param name="isMessage">True for text which is shown in a window, false for names.</param>
        public TextPage(string definition, string title, bool isMessage)
        {
            InitializeComponent();
            FieldHost.SetPage(this, title);
            Records.ItemSource = definition;
            Table.Definition = definition;
            if (isMessage)
            {
                Message = new HexMessageBox { Renderer = new GameMessageRenderer(rom => title == "Dialogues" ? GameText.Dialogue(rom) : GameText.Description(rom)), Remark = GameText.PreviewRemark };
                TextValue = Message.TextBox;
                TextValue.Terminator = "FFFF";
                Table.Child = Message;
                Hint.Text = "Ctrl+Enter or leaving the box saves, Escape goes back. A longer text needs the expanded storage. The game does not make its windows larger for it, so look at the preview.";
            }
            else
            {
                TextValue = new HexTextBox { LengthMode = TextLengthMode.LengthPrefix, MinWidth = 420, MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left };
                Table.Child = TextValue;
                Hint.Text = "Enter saves, Escape goes back. A longer name needs the expanded storage, and it may not fit into every window of the game.";
            }
            TextValue.Field.Name = "Text";
            TextValue.ToolTip = isMessage ? "What the game shows. The buttons below enter codes for names, line breaks and portraits." : "The name as the game shows it";
            var field = (TextField)TextValue.Field;
            field.MaximumLength = TextStorage.MaximumLength(definition);
            field.Relocate = text => TextStorage.Move(Records.ItemSource, field.Address - RomDocument.Current.HeaderSize, text, field);
            Records.SelectionChanged += (s, e) => FindPlace();
            // All texts of a list can be in another bank. The page lives as long as the program.
            RomDocument.Current.Changed += (s, e) => FindPlace();
            IsVisibleChanged += (s, e) =>
            {
                if (!IsVisible) return;
                FindPlace();
                FieldHost.Reload(Records);
            };
            TextValue.FontFamily = new FontFamily("Consolas");
            TextValue.FontSize = 15;
        }

        private void FindPlace()
        {
            string list = Records.ItemSource;
            Table.Offset = Records.SelectedIndex < 0 ? 0 : TextStorage.Distance(list, DefinitionCatalog.Get(list).TableOffset + Records.RecordOffset);
        }

        public HexTextBox TextValue { get; }

        /// <summary>The box with the preview, or null for names.</summary>
        public HexMessageBox Message { get; }
    }
}
