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
        private BasicButton ExportButton;
        private Panel PreviewPanel;
        private PictureBox PreviewImage;
        private System.ComponentModel.IContainer components;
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
            ToolTip1.SetToolTip(StatusLabel, detail ?? "");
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
            this.components = new System.ComponentModel.Container();
            this.SplitContainer1 = new System.Windows.Forms.SplitContainer();
            this.HexListBox1 = new HexTools.HexListBox();
            this.PreviewGroupBox = new System.Windows.Forms.GroupBox();
            this.PreviewPanel = new System.Windows.Forms.Panel();
            this.HeaderPanel = new System.Windows.Forms.TableLayoutPanel();
            this.StatusLabel = new System.Windows.Forms.Label();
            this.ToolTip1 = new System.Windows.Forms.ToolTip(this.components);
            this.PreviewImage = new System.Windows.Forms.PictureBox();
            this.ExportButton = new BasicTools.BasicControls.BasicButton();
            ((System.ComponentModel.ISupportInitialize)(this.SplitContainer1)).BeginInit();
            this.SplitContainer1.Panel1.SuspendLayout();
            this.SplitContainer1.Panel2.SuspendLayout();
            this.SplitContainer1.SuspendLayout();
            this.PreviewGroupBox.SuspendLayout();
            this.PreviewPanel.SuspendLayout();
            this.HeaderPanel.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.PreviewImage)).BeginInit();
            this.SuspendLayout();
            // 
            // SplitContainer1
            // 
            this.SplitContainer1.Dock = System.Windows.Forms.DockStyle.Fill;
            this.SplitContainer1.FixedPanel = System.Windows.Forms.FixedPanel.Panel1;
            this.SplitContainer1.Location = new System.Drawing.Point(0, 0);
            this.SplitContainer1.Margin = new System.Windows.Forms.Padding(4, 5, 4, 5);
            this.SplitContainer1.Name = "SplitContainer1";
            // 
            // SplitContainer1.Panel1
            // 
            this.SplitContainer1.Panel1.Controls.Add(this.HexListBox1);
            this.SplitContainer1.Panel1.Padding = new System.Windows.Forms.Padding(24, 27, 12, 27);
            // 
            // SplitContainer1.Panel2
            // 
            this.SplitContainer1.Panel2.Controls.Add(this.PreviewGroupBox);
            this.SplitContainer1.Panel2.Padding = new System.Windows.Forms.Padding(12, 27, 24, 27);
            this.SplitContainer1.Size = new System.Drawing.Size(1180, 942);
            this.SplitContainer1.SplitterDistance = 260;
            this.SplitContainer1.SplitterWidth = 6;
            this.SplitContainer1.TabIndex = 0;
            // 
            // HexListBox1
            // 
            this.HexListBox1.Definition = "SpriteEditor.Battlers.List";
            this.HexListBox1.Dock = System.Windows.Forms.DockStyle.Fill;
            this.HexListBox1.DrawMode = System.Windows.Forms.DrawMode.OwnerDrawFixed;
            this.HexListBox1.FormatString = "X2";
            this.HexListBox1.FormattingEnabled = true;
            this.HexListBox1.IndexDisplay = true;
            this.HexListBox1.Location = new System.Drawing.Point(24, 27);
            this.HexListBox1.Margin = new System.Windows.Forms.Padding(4, 5, 4, 5);
            this.HexListBox1.Name = "HexListBox1";
            this.HexListBox1.SelectedItem = null;
            this.HexListBox1.Size = new System.Drawing.Size(224, 888);
            this.HexListBox1.TabIndex = 0;
            // 
            // PreviewGroupBox
            // 
            this.PreviewGroupBox.Controls.Add(this.PreviewPanel);
            this.PreviewGroupBox.Controls.Add(this.HeaderPanel);
            this.PreviewGroupBox.Dock = System.Windows.Forms.DockStyle.Fill;
            this.PreviewGroupBox.Location = new System.Drawing.Point(12, 27);
            this.PreviewGroupBox.Margin = new System.Windows.Forms.Padding(4, 5, 4, 5);
            this.PreviewGroupBox.Name = "PreviewGroupBox";
            this.PreviewGroupBox.Padding = new System.Windows.Forms.Padding(4, 5, 4, 5);
            this.PreviewGroupBox.Size = new System.Drawing.Size(878, 888);
            this.PreviewGroupBox.TabIndex = 0;
            this.PreviewGroupBox.TabStop = false;
            this.PreviewGroupBox.Text = "Poses";
            // 
            // PreviewPanel
            // 
            this.PreviewPanel.AutoScroll = true;
            this.PreviewPanel.BackColor = System.Drawing.Color.FromArgb(((int)(((byte)(0)))), ((int)(((byte)(0)))), ((int)(((byte)(128)))));
            this.PreviewPanel.Controls.Add(this.PreviewImage);
            this.PreviewPanel.Dock = System.Windows.Forms.DockStyle.Fill;
            this.PreviewPanel.Location = new System.Drawing.Point(4, 94);
            this.PreviewPanel.Margin = new System.Windows.Forms.Padding(4, 5, 4, 5);
            this.PreviewPanel.Name = "PreviewPanel";
            this.PreviewPanel.Padding = new System.Windows.Forms.Padding(18, 19, 18, 19);
            this.PreviewPanel.Size = new System.Drawing.Size(870, 789);
            this.PreviewPanel.TabIndex = 1;
            // 
            // HeaderPanel
            // 
            this.HeaderPanel.ColumnCount = 2;
            this.HeaderPanel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100F));
            this.HeaderPanel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 60F));
            this.HeaderPanel.Controls.Add(this.StatusLabel, 0, 0);
            this.HeaderPanel.Controls.Add(this.ExportButton, 1, 0);
            this.HeaderPanel.Dock = System.Windows.Forms.DockStyle.Top;
            this.HeaderPanel.Location = new System.Drawing.Point(4, 29);
            this.HeaderPanel.Margin = new System.Windows.Forms.Padding(4, 5, 4, 5);
            this.HeaderPanel.Name = "HeaderPanel";
            this.HeaderPanel.Padding = new System.Windows.Forms.Padding(12, 9, 12, 9);
            this.HeaderPanel.RowCount = 2;
            this.HeaderPanel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 41F));
            this.HeaderPanel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 100F));
            this.HeaderPanel.Size = new System.Drawing.Size(870, 65);
            this.HeaderPanel.TabIndex = 0;
            // 
            // StatusLabel
            // 
            this.StatusLabel.AutoEllipsis = true;
            this.StatusLabel.Dock = System.Windows.Forms.DockStyle.Fill;
            this.StatusLabel.Font = new System.Drawing.Font("Microsoft Sans Serif", 7.875F, System.Drawing.FontStyle.Bold);
            this.StatusLabel.Location = new System.Drawing.Point(12, 15);
            this.StatusLabel.Margin = new System.Windows.Forms.Padding(0, 6, 12, 0);
            this.StatusLabel.Name = "StatusLabel";
            this.StatusLabel.Size = new System.Drawing.Size(774, 35);
            this.StatusLabel.TabIndex = 0;
            this.StatusLabel.Text = "No ROM loaded";
            this.StatusLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // PreviewImage
            // 
            this.PreviewImage.BackColor = System.Drawing.Color.Transparent;
            this.PreviewImage.Location = new System.Drawing.Point(18, 19);
            this.PreviewImage.Margin = new System.Windows.Forms.Padding(4, 5, 4, 5);
            this.PreviewImage.Name = "PreviewImage";
            this.PreviewImage.Size = new System.Drawing.Size(0, 0);
            this.PreviewImage.SizeMode = System.Windows.Forms.PictureBoxSizeMode.AutoSize;
            this.PreviewImage.TabIndex = 0;
            this.PreviewImage.TabStop = false;
            // 
            // ExportButton
            // 
            this.ExportButton.Enabled = false;
            this.ExportButton.Image = global::DBZ_LotSS_Editor.Resources.Export;
            this.ExportButton.Location = new System.Drawing.Point(798, 12);
            this.ExportButton.Margin = new System.Windows.Forms.Padding(0, 3, 0, 0);
            this.ExportButton.Name = "ExportButton";
            this.HeaderPanel.SetRowSpan(this.ExportButton, 2);
            this.ExportButton.Size = new System.Drawing.Size(48, 44);
            this.ExportButton.TabIndex = 2;
            this.ToolTip1.SetToolTip(this.ExportButton, "Export current preview");
            this.ExportButton.UseVisualStyleBackColor = true;
            // 
            // Sprite_BattlerPoses
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(12F, 25F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.Controls.Add(this.SplitContainer1);
            this.Margin = new System.Windows.Forms.Padding(6, 6, 6, 6);
            this.Name = "Sprite_BattlerPoses";
            this.Size = new System.Drawing.Size(1180, 942);
            this.SplitContainer1.Panel1.ResumeLayout(false);
            this.SplitContainer1.Panel2.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.SplitContainer1)).EndInit();
            this.SplitContainer1.ResumeLayout(false);
            this.PreviewGroupBox.ResumeLayout(false);
            this.PreviewPanel.ResumeLayout(false);
            this.PreviewPanel.PerformLayout();
            this.HeaderPanel.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.PreviewImage)).EndInit();
            this.ResumeLayout(false);

        }
    }
}
