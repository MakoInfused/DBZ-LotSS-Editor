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
            // The messages have no file, because the ROM knows where they are.
            bool hasFile = DefinitionCatalog.Find(definition) is IDefinitionFile;
            Records.CanEditList = hasFile;
            if (hasFile) Table.Definition = definition;
            if (definition == MessageTexts.QuoteList) Records.FixedReason = "A quote belongs to a skill, so it is added on the page of that skill: Database: Skills, with “New” beside the quote. A quote which no skill has anymore is under Text: Messages again.";
            if (isMessage)
            {
                Message = new HexMessageBox { Renderer = new GameMessageRenderer(FindStyle), Remark = GameText.PreviewRemark };
                if (IsBattle) Message.Table = BattleText.Table;
                TextValue = Message.TextBox;
                TextValue.Terminator = "FFFF";
                Table.Child = Message;
                Hint.Text = "Ctrl+Enter or leaving the box saves, Escape goes back. A longer text gets another place in the ROM. The game does not make its windows larger for it, so look at the preview."
                    + (definition != MessageTexts.MessageList ? "" : "\nPortraits are for what somebody says, and for messages before a fight. During an attack the game already shows the ones of the fighters, and another one leaves a gap and wrong colors.");
            }
            else
            {
                TextValue = new HexTextBox { LengthMode = TextLengthMode.LengthPrefix, MinWidth = 420, MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left };
                Table.Child = TextValue;
                Hint.Text = "Enter saves, Escape goes back. A longer name gets another place in the ROM, and it may not fit into every window of the game.";
            }
            TextValue.Field.Name = "Text";
            TextValue.ToolTip = isMessage ? "What the game shows. The buttons below enter codes for names, line breaks and portraits." : "The name as the game shows it";
            var field = (TextField)TextValue.Field;
            if (Message != null)
            {
                var renderer = (GameMessageRenderer)Message.Renderer;
                field.Fill = renderer.Fill;
                field.FindEnd = renderer.FindEnd;
            }
            else
            {
                field.Fill = GameMessageRenderer.FillName;
                field.FindEnd = GameMessageRenderer.FindNameEnd;
            }
            field.MaximumLength = TextStorage.MaximumLength(definition);
            field.Relocate = text => TextStorage.Move(Records.ItemSource, field.Address - RomDocument.Current.HeaderSize, text, field);
            Records.SelectionChanged += (s, e) => FindPlace();
            // All texts of a list can be in another bank. The page lives as long as the program.
            RomDocument.Current.Changed += (s, e) =>
            {
                int before = Table.Offset;
                FindPlace();
                // The entry can have the same place in its new bank, so the list does not change.
                if (Table.Offset != before && IsVisible) FieldHost.Reload(Records);
            };
            IsVisibleChanged += (s, e) =>
            {
                if (!IsVisible) return;
                FindPlace();
                FieldHost.Reload(Records);
            };
            TextValue.FontFamily = new FontFamily("Consolas");
            TextValue.FontSize = 15;
        }

        private bool IsBattle => Records.ItemSource == MessageTexts.MessageList || Records.ItemSource == MessageTexts.QuoteList;

        private MessageStyle FindStyle(RomDocument rom)
        {
            if (IsBattle)
            {
                var style = GameText.Find(rom, NarrowTextKinds.Battles);
                // The quotes belong to attacks, where the game shows the portraits of the fighters.
                style.OffersPortraits = Records.ItemSource != MessageTexts.QuoteList;
                return style;
            }
            var kind = Records.SelectedIndex < 0 ? NarrowTextKinds.None : TextStorage.FindKind(Records.ItemSource, TextValue.Field.Address - rom.HeaderSize);
            return GameText.Find(rom, kind);
        }

        private void FindPlace()
        {
            string list = Records.ItemSource;
            Table.Offset = Records.SelectedIndex < 0 ? 0 : TextStorage.Distance(list, ((DefinitionCatalog.Find(list) as IDefinitionFile)?.TableOffset ?? 0) + Records.RecordOffset);
        }

        public HexTextBox TextValue { get; }

        /// <summary>The box with the preview, or null for names.</summary>
        public HexMessageBox Message { get; }
    }
}
