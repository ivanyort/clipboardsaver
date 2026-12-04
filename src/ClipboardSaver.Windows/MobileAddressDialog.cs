using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using ClipboardSaver.Mobile;
using QRCoder;

namespace ClipboardSaver.Windows;

internal static class MobileAddressDialog
{
    public static IPAddress[] LocalAddresses() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == OperationalStatus.Up &&
            n.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211)
        .Select(n => n.GetIPProperties())
        .OrderByDescending(properties => properties.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork))
        .SelectMany(properties => properties.UnicastAddresses)
        .Select(a => a.Address)
        .Where(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a))
        .Distinct().ToArray();

    public static void Show(string key, IEnumerable<string> listeners)
    {
        using var dialog = Create(key, listeners);
        dialog.ShowDialog();
    }

    internal static Form Create(string key, IEnumerable<string> listeners)
    {
        var dialog = new Form
        {
            Text = "Receber fotos e vídeos do celular",
            StartPosition = FormStartPosition.CenterScreen,
            AutoScaleMode = AutoScaleMode.Dpi,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false, MinimizeBox = false,
            ClientSize = new Size(625, 490)
        };
        var label = new Label
        {
            Text = "Com o celular na mesma rede, aponte a câmera para o QR Code e toque no link. Se ele não abrir, escolha outro endereço abaixo e escaneie de novo.",
            Bounds = new Rectangle(14, 14, 595, 45)
        };
        var qr = new PictureBox
        {
            AccessibleName = "QR Code para abrir a página de fotos e vídeos",
            Bounds = new Rectangle(160, 60, 305, 305),
            BackColor = Color.White, SizeMode = PictureBoxSizeMode.CenterImage
        };
        var addresses = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Endereço no celular",
            Bounds = new Rectangle(14, 386, 595, 30)
        };
        foreach (string address in listeners)
            addresses.Items.Add($"{address}/f/{key}/");
        addresses.Items.Add($"http://{Dns.GetHostName()}:{PhotoReceiver.Port}/f/{key}/");
        addresses.SelectedIndexChanged += (_, _) =>
        {
            var previous = qr.Image;
            using var data = QRCodeGenerator.GenerateQrCode((string)addresses.SelectedItem!, QRCodeGenerator.ECCLevel.M);
            using var code = new QRCode(data);
            qr.Image = code.GetGraphic(Math.Max(1, qr.ClientSize.Width / data.ModuleMatrix.Count));
            previous?.Dispose();
        };
        qr.Disposed += (_, _) => qr.Image?.Dispose();
        addresses.SelectedIndex = 0;
        var copy = new Button { Text = "Copiar endereço", Bounds = new Rectangle(350, 435, 145, 32) };
        copy.Click += (_, _) =>
        {
            try { Clipboard.SetText((string)addresses.SelectedItem!); }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                MessageBox.Show(dialog, "O clipboard está ocupado. Tente copiar novamente.", dialog.Text);
            }
        };
        var close = new Button { Text = "Fechar", DialogResult = DialogResult.OK, Bounds = new Rectangle(505, 435, 104, 32) };
        dialog.Controls.AddRange([label, qr, addresses, copy, close]);
        dialog.CancelButton = close;
        return dialog;
    }
}
