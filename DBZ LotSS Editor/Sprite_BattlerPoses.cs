using BasicTools.BasicControls;
using HexTools;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace DBZ_LotSS_Editor
{
    public class Sprite_BattlerPoses : Sprite_Control
    {
        private const int PreviewScale = 3;

        private SplitContainer SplitContainer1;
        private HexListBox HexListBox1;
        private GroupBox PreviewGroupBox;
        private TableLayoutPanel HeaderPanel;
        private Label StatusLabel;
        private Label DetailLabel;
        private BasicButton ExportButton;
        private Panel PreviewPanel;
        private PictureBox PreviewImage;
        private ToolTip ToolTip1;

        public Sprite_BattlerPoses()
        {
            InitializeComponent();
            InitializeControls();

            HexStorage.OnDataRetrieve += HexStorage_OnDataRetrieve;
        }

        public override HexListBox HexListBox => HexListBox1;

        protected override void Dispose(bool disposing)
        {
            HexStorage.OnDataRetrieve -= HexStorage_OnDataRetrieve;

            if (disposing)
            {
                ToolTip1?.Dispose();
                PreviewImage?.Image?.Dispose();
            }

            base.Dispose(disposing);
        }

        protected override void SelectedIndexChanged()
        {
            RenderCurrentSprite();
        }

        private void HexStorage_OnDataRetrieve()
        {
            RenderCurrentSprite();
        }

        private void RenderCurrentSprite()
        {
            dynamic definition = CurrentDefinition;
            if (definition == null)
            {
                SetPreview(null, "Select a battler", "");
                return;
            }

            try
            {
                string name = Convert.ToString(definition.Name, CultureInfo.InvariantCulture);
                string offset = Convert.ToString(definition.Offset, CultureInfo.InvariantCulture);
                string palette = Convert.ToString(definition.Palette, CultureInfo.InvariantCulture);
                int declaredTileCount = Convert.ToInt32(definition.Size, CultureInfo.InvariantCulture);

                BattlerSpriteRenderResult result = BattlerSpriteRenderer.Render(
                    HexStorage.Memory,
                    HexListBox1.SelectedIndex,
                    name,
                    offset,
                    palette,
                    declaredTileCount,
                    GetDefinitionOffsets(),
                    PreviewScale);

                SetPreview(result.Bitmap, result.Summary, result.Error ?? result.Detail);
            }
            catch (Exception ex)
            {
                SetPreview(null, "Preview failed", ex.Message);
            }
        }

        private void SetPreview(Image image, string summary, string detail)
        {
            Image oldImage = PreviewImage.Image;
            PreviewImage.Image = image;
            PreviewImage.Size = image?.Size ?? Size.Empty;
            oldImage?.Dispose();

            StatusLabel.Text = summary ?? "";
            DetailLabel.Text = detail ?? "";
            ToolTip1.SetToolTip(DetailLabel, detail ?? "");
            ExportButton.Enabled = image != null;
        }

        private IReadOnlyList<int> GetDefinitionOffsets()
        {
            var offsets = new SortedSet<int>();
            foreach (HexListBoxItem item in HexListBox1.Items)
            {
                if (TryParseNumericValue(item.HexOffset, out int offset))
                    offsets.Add(offset);
            }

            return offsets.ToList();
        }

        private static bool TryParseNumericValue(string text, out int value)
        {
            value = 0;
            if (string.IsNullOrWhiteSpace(text))
                return false;

            text = text.Trim();
            if (text.StartsWith("&H", StringComparison.OrdinalIgnoreCase))
                return int.TryParse(text.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
            if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                return int.TryParse(text.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
            if (text.Any(c => (c >= 'A' && c <= 'F') || (c >= 'a' && c <= 'f')))
                return int.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);

            return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }

        private void ExportButton_Click(object sender, EventArgs e)
        {
            if (PreviewImage.Image == null)
                return;

            string selectedName = HexListBox1.SelectedItem?.Text ?? "battler";
            string safeName = new string(selectedName.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch).ToArray());

            using (var dialog = new SaveFileDialog())
            {
                dialog.Filter = "PNG Image (*.png)|*.png";
                dialog.FileName = $"{HexListBox1.SelectedIndex:D2}_{safeName}_poses.png";
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    PreviewImage.Image.Save(dialog.FileName, ImageFormat.Png);
            }
        }

        private void InitializeComponent()
        {
            SplitContainer1 = new SplitContainer();
            HexListBox1 = new HexListBox();
            PreviewGroupBox = new GroupBox();
            HeaderPanel = new TableLayoutPanel();
            StatusLabel = new Label();
            DetailLabel = new Label();
            ExportButton = new BasicButton();
            PreviewPanel = new Panel();
            PreviewImage = new PictureBox();
            ToolTip1 = new ToolTip();

            ((System.ComponentModel.ISupportInitialize)(SplitContainer1)).BeginInit();
            SplitContainer1.Panel1.SuspendLayout();
            SplitContainer1.Panel2.SuspendLayout();
            SplitContainer1.SuspendLayout();
            PreviewGroupBox.SuspendLayout();
            HeaderPanel.SuspendLayout();
            PreviewPanel.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(PreviewImage)).BeginInit();
            SuspendLayout();

            SplitContainer1.Dock = DockStyle.Fill;
            SplitContainer1.FixedPanel = FixedPanel.Panel1;
            SplitContainer1.Location = new Point(0, 0);
            SplitContainer1.Name = "SplitContainer1";
            SplitContainer1.Panel1.Padding = new Padding(16, 17, 8, 17);
            SplitContainer1.Panel1.Controls.Add(HexListBox1);
            SplitContainer1.Panel2.Padding = new Padding(8, 17, 16, 17);
            SplitContainer1.Panel2.Controls.Add(PreviewGroupBox);
            SplitContainer1.Size = new Size(787, 603);
            SplitContainer1.SplitterDistance = 260;
            SplitContainer1.TabIndex = 0;

            HexListBox1.CanEditLabel = false;
            HexListBox1.Definition = "SpriteEditor.Battlers.List";
            HexListBox1.Dock = DockStyle.Fill;
            HexListBox1.DrawMode = DrawMode.OwnerDrawFixed;
            HexListBox1.FormatString = "X2";
            HexListBox1.FormattingEnabled = true;
            HexListBox1.IndexDisplay = true;
            HexListBox1.Name = "HexListBox1";
            HexListBox1.SelectedItem = null;
            HexListBox1.TabIndex = 0;

            PreviewGroupBox.Controls.Add(PreviewPanel);
            PreviewGroupBox.Controls.Add(HeaderPanel);
            PreviewGroupBox.Dock = DockStyle.Fill;
            PreviewGroupBox.Name = "PreviewGroupBox";
            PreviewGroupBox.TabIndex = 0;
            PreviewGroupBox.TabStop = false;
            PreviewGroupBox.Text = "Poses";

            HeaderPanel.ColumnCount = 2;
            HeaderPanel.RowCount = 2;
            HeaderPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            HeaderPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 40));
            HeaderPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            HeaderPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            HeaderPanel.Controls.Add(StatusLabel, 0, 0);
            HeaderPanel.Controls.Add(DetailLabel, 0, 1);
            HeaderPanel.Controls.Add(ExportButton, 1, 0);
            HeaderPanel.SetRowSpan(ExportButton, 2);
            HeaderPanel.Dock = DockStyle.Top;
            HeaderPanel.Location = new Point(3, 18);
            HeaderPanel.Name = "HeaderPanel";
            HeaderPanel.Padding = new Padding(8, 6, 8, 6);
            HeaderPanel.Size = new Size(489, 96);
            HeaderPanel.TabIndex = 0;

            StatusLabel.AutoSize = false;
            StatusLabel.Dock = DockStyle.Fill;
            StatusLabel.AutoEllipsis = true;
            StatusLabel.Font = new Font(StatusLabel.Font, FontStyle.Bold);
            StatusLabel.Margin = new Padding(0, 4, 8, 0);
            StatusLabel.Size = new Size(170, 23);
            StatusLabel.Text = "No ROM loaded";
            StatusLabel.TextAlign = ContentAlignment.MiddleLeft;

            DetailLabel.AutoEllipsis = true;
            DetailLabel.AutoSize = false;
            DetailLabel.Dock = DockStyle.Fill;
            DetailLabel.Margin = new Padding(0, 4, 8, 0);
            DetailLabel.Size = new Size(240, 48);
            DetailLabel.Text = "Open a ROM before using this preview.";

            ExportButton.Enabled = false;
            ExportButton.Image = global::DBZ_LotSS_Editor.Resources.Export;
            ExportButton.Margin = new Padding(0, 2, 0, 0);
            ExportButton.Name = "ExportButton";
            ExportButton.Size = new Size(32, 32);
            ExportButton.TabIndex = 2;
            ExportButton.UseVisualStyleBackColor = true;
            ExportButton.Click += ExportButton_Click;
            ToolTip1.SetToolTip(ExportButton, "Export current preview");

            PreviewPanel.AutoScroll = true;
            PreviewPanel.BackColor = Color.FromArgb(0, 0, 128);
            PreviewPanel.Controls.Add(PreviewImage);
            PreviewPanel.Dock = DockStyle.Fill;
            PreviewPanel.Location = new Point(3, 88);
            PreviewPanel.Name = "PreviewPanel";
            PreviewPanel.Padding = new Padding(12);
            PreviewPanel.Size = new Size(489, 512);
            PreviewPanel.TabIndex = 1;

            PreviewImage.BackColor = Color.Transparent;
            PreviewImage.Location = new Point(12, 12);
            PreviewImage.Name = "PreviewImage";
            PreviewImage.Size = new Size(0, 0);
            PreviewImage.SizeMode = PictureBoxSizeMode.AutoSize;
            PreviewImage.TabIndex = 0;
            PreviewImage.TabStop = false;

            AutoScaleDimensions = new SizeF(8F, 16F);
            AutoScaleMode = AutoScaleMode.Font;
            Controls.Add(SplitContainer1);
            Margin = new Padding(4);
            Name = "Sprite_BattlerPoses";
            Size = new Size(787, 603);

            SplitContainer1.Panel1.ResumeLayout(false);
            SplitContainer1.Panel2.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(SplitContainer1)).EndInit();
            SplitContainer1.ResumeLayout(false);
            PreviewGroupBox.ResumeLayout(false);
            HeaderPanel.ResumeLayout(false);
            PreviewPanel.ResumeLayout(false);
            PreviewPanel.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)(PreviewImage)).EndInit();
            ResumeLayout(false);
        }
    }
}
