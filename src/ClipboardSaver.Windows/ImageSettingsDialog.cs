using ClipboardSaver.Core;

namespace ClipboardSaver.Windows;

internal sealed class ImageSettingsDialog : Form
{
    private readonly ComboBox format = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, Name = "ImageFormat" };
    private readonly NumericUpDown quality = new() { Minimum = 1, Maximum = 100, Dock = DockStyle.Fill, Name = "JpegQuality" };
    private readonly Label qualityLabel = new() { Text = "Qualidade JPEG (1–100):", AutoSize = true, Anchor = AnchorStyles.Left };

    public ImageOutputOptions OutputOptions => new(
        format.SelectedIndex == 0 ? ImageFileFormat.Png : ImageFileFormat.Jpeg, (int)quality.Value);

    public ImageSettingsDialog(ImageOutputOptions options)
    {
        Text = "Formato e qualidade das imagens";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Font;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(16);

        var layout = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, Dock = DockStyle.Fill };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 240));
        layout.Controls.Add(new Label { Text = "Formato:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        format.Items.AddRange(["PNG — sem perdas", "JPEG — qualidade ajustável"]);
        layout.Controls.Add(format, 1, 0);
        layout.Controls.Add(qualityLabel, 0, 1);
        layout.Controls.Add(quality, 1, 1);
        var help = new Label
        {
            AutoSize = true,
            MaximumSize = new Size(420, 0),
            Margin = new Padding(3, 14, 3, 14),
            Text = "PNG mantém a qualidade e a transparência.\n\nJPEG: valores menores geralmente geram arquivos menores, com perda de detalhes. Comece com 85. Textos podem perder nitidez; áreas transparentes ficam brancas.\n\nA escolha vale para novas capturas. Imagens já aceitas para gravação mantêm a configuração anterior."
        };
        layout.Controls.Add(help, 0, 2);
        layout.SetColumnSpan(help, 2);
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill };
        var cancel = new Button { Text = "Cancelar", DialogResult = DialogResult.Cancel, AutoSize = true };
        var save = new Button { Text = "Salvar", DialogResult = DialogResult.OK, AutoSize = true };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(save);
        layout.Controls.Add(buttons, 0, 3);
        layout.SetColumnSpan(buttons, 2);
        Controls.Add(layout);
        AcceptButton = save;
        CancelButton = cancel;
        quality.Value = options.JpegQuality;
        format.SelectedIndexChanged += (_, _) => quality.Enabled = qualityLabel.Enabled = format.SelectedIndex == 1;
        format.SelectedIndex = options.Format == ImageFileFormat.Png ? 0 : 1;
    }
}
