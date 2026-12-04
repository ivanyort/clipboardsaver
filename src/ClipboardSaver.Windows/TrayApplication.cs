using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using ClipboardSaver.Mobile;
using ClipboardSaver.Core;

namespace ClipboardSaver.Windows;

internal sealed class TrayApplication : ApplicationContext
{
    private readonly Control dispatcher = new();
    private readonly ClipboardListener listener;
    private readonly ClipboardCapture capture;
    private readonly SettingsStore settingsStore;
    private readonly AppLog log;
    private readonly NotifyIcon tray;
    private readonly Icon icon;
    private readonly ContextMenuStrip menu = new();
    private readonly ToolStripMenuItem status = new("Captura pausada") { Enabled = false };
    private readonly ToolStripMenuItem pause = new("Retomar captura");
    private readonly ToolStripMenuItem startup = new("Iniciar com o Windows");
    private readonly ToolStripMenuItem imageSettings = new("Formato e qualidade…");
    private readonly ToolStripMenuItem lastErrorItem = new("Ver último erro") { Enabled = false };
    private readonly ImageFileStore fileStore = new();
    private readonly ToolStripMenuItem receivePhotos = new("Receber fotos e vídeos do celular");
    private readonly ToolStripMenuItem mobileAddress = new("Mostrar QR Code para o celular…") { Enabled = false };
    internal PhotoReceiver? Receiver { get; private set; }
    private Task receiverTransition = Task.CompletedTask;
    private volatile AppSettings settings = new();
    private string? lastError;
    private bool exiting;

    public TrayApplication(string dataDirectory, AppLog log)
    {
        this.log = log;
        settingsStore = new SettingsStore(dataDirectory);
        dispatcher.CreateControl();
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        listener = new ClipboardListener();
        capture = new ClipboardCapture(new WindowsClipboard(listener.Handle), fileStore);
        listener.Updated += OnClipboardUpdated;
        capture.StateChanged += RefreshState;
        capture.Saved += _ => { status.Text = $"Última captura: {DateTime.Now:HH:mm:ss}"; };
        capture.Error += error => ReportError(error.Message, error.Exception);

        using var iconStream = typeof(TrayApplication).Assembly.GetManifestResourceStream("ClipboardSaver.Windows.Assets.clipboard.ico")
            ?? throw new InvalidOperationException("Ícone indisponível.");
        icon = new Icon(iconStream);
        menu.Items.Add(status);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Escolher pasta…", null, (_, _) => Guard(ChooseFolder));
        menu.Items.Add("Abrir pasta", null, (_, _) => Guard(OpenFolder));
        imageSettings.Click += (_, _) => Guard(ChooseImageSettings);
        menu.Items.Add(imageSettings);
        pause.Click += (_, _) => Guard(TogglePause);
        menu.Items.Add(pause);
        receivePhotos.Click += async (_, _) => await (receiverTransition = ToggleReceiverAsync());
        mobileAddress.Click += (_, _) => Guard(ShowMobileAddress);
        menu.Items.Add(receivePhotos);
        menu.Items.Add(mobileAddress);
        startup.Click += (_, _) => Guard(() =>
        {
            StartupRegistration.SetEnabled(!StartupRegistration.Enabled);
            startup.Checked = StartupRegistration.Enabled;
        });
        menu.Items.Add(startup);
        menu.Items.Add(new ToolStripSeparator());
        lastErrorItem.Click += (_, _) => MessageBox.Show(lastError, "Clipboard Saver", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        menu.Items.Add(lastErrorItem);
        menu.Items.Add("Sair", null, async (_, _) => await QuitAsync());
        tray = new NotifyIcon { Icon = icon, ContextMenuStrip = menu, Text = "Clipboard Saver — pausado", Visible = true };
        tray.DoubleClick += (_, _) => Guard(OpenFolder);
        dispatcher.BeginInvoke(Initialize);
    }

    private void Initialize()
    {
        Guard(() => { startup.Checked = StartupRegistration.Enabled; });
        try { settings = settingsStore.Load(); }
        catch (Exception ex)
        {
            ReportError("Não foi possível ler as configurações. Escolha novamente a pasta de destino.", ex);
        }

        capture.ConfigureOutput(settings.GetOutputOptions());
        RefreshImageSettings();

        if (settings.Destination is null)
            Guard(ChooseFolder);
        else
            Guard(() => Resume(settings.Destination));
    }

    private async void OnClipboardUpdated() => await capture.ClipboardChangedAsync();

    private void ChooseFolder()
    {
        bool wasActive = capture.Active;
        capture.Pause();
        try
        {
            using var dialog = new FolderBrowserDialog
            {
                Description = "Escolha onde salvar as imagens do clipboard",
                UseDescriptionForTitle = true,
                SelectedPath = settings.Destination ?? Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
                ShowNewFolderButton = true
            };
            if (dialog.ShowDialog() != DialogResult.OK)
                return;

            CheckDirectory(dialog.SelectedPath);
            var updated = settings with { Destination = dialog.SelectedPath };
            settingsStore.Save(updated);
            settings = updated;
            wasActive = true;
        }
        finally
        {
            if (wasActive && settings.Destination is not null)
                Resume(settings.Destination);
        }
    }

    private static void CheckDirectory(string directory)
    {
        if (!Path.IsPathFullyQualified(directory) || !Directory.Exists(directory))
            throw new DirectoryNotFoundException("A pasta escolhida não está disponível.");
        string probe = Path.Combine(directory, $".clipboard-check-{Guid.NewGuid():N}.tmp");
        using var stream = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
        stream.WriteByte(0);
        stream.Flush(flushToDisk: true);
    }

    private void ChooseImageSettings()
    {
        using var dialog = new ImageSettingsDialog(settings.GetOutputOptions());
        if (dialog.ShowDialog() != DialogResult.OK)
            return;

        var options = dialog.OutputOptions;
        var updated = settings with { Format = options.Format, JpegQuality = options.JpegQuality };
        settingsStore.Save(updated);
        settings = updated;
        capture.ConfigureOutput(options);
        RefreshImageSettings();
    }

    private void RefreshImageSettings()
    {
        imageSettings.Text = settings.Format == ImageFileFormat.Png
            ? "Formato e qualidade: PNG…"
            : $"Formato e qualidade: JPEG ({settings.JpegQuality})…";
    }

    private void Resume(string directory)
    {
        CheckDirectory(directory);
        capture.Resume(directory);
    }

    private void TogglePause()
    {
        if (capture.Active) capture.Pause();
        else if (settings.Destination is null) ChooseFolder();
        else Resume(settings.Destination);
    }

    private async Task ToggleReceiverAsync()
    {
        receivePhotos.Enabled = false;
        mobileAddress.Enabled = false;
        try
        {
            if (Receiver is not null)
            {
                await StopReceiverAsync();
                return;
            }

            if (settings.Destination is null) ChooseFolder();
            if (settings.Destination is null || exiting) return;
            await StartReceiverAsync(MobileAddressDialog.LocalAddresses(), PhotoReceiver.Port);
            if (!exiting) ShowMobileAddress();
        }
        catch (IOException ex) when (ex.GetBaseException() is SocketException { SocketErrorCode: SocketError.AddressAlreadyInUse })
        {
            ReportError($"A porta {PhotoReceiver.Port} já está em uso. Feche o aplicativo que a utiliza e tente novamente.", ex);
        }
        catch (Exception ex)
        {
            ReportError($"Falha no recebimento de arquivos do celular. {ex.Message}", ex);
        }
        finally
        {
            receivePhotos.Enabled = true;
            mobileAddress.Enabled = Receiver is not null;
        }
    }

    internal async Task StartReceiverAsync(IReadOnlyList<IPAddress> addresses, int port)
    {
        CheckDirectory(settings.Destination ?? throw new InvalidOperationException("Escolha a pasta de destino."));
        if (settings.MobileKey is null)
        {
            var updated = settings with { MobileKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)) };
            settingsStore.Save(updated);
            settings = updated;
        }
        var candidate = new PhotoReceiver(addresses, port,
            settings.MobileKey!, () => settings.Destination, fileStore,
            ex => dispatcher.BeginInvoke(() => ReportError("Não foi possível salvar o arquivo do celular.", ex)));
        try { await candidate.StartAsync(); }
        catch
        {
            await candidate.DisposeAsync();
            throw;
        }
        Receiver = candidate;
        receivePhotos.Checked = true;
    }

    private void ShowMobileAddress()
    {
        if (Receiver is not null) MobileAddressDialog.Show(settings.MobileKey!, Receiver.Addresses);
    }

    internal async Task StopReceiverAsync()
    {
        if (Receiver is null) return;
        var active = Receiver;
        Receiver = null;
        receivePhotos.Checked = false;
        await active.DisposeAsync();
    }

    private void OpenFolder()
    {
        if (settings.Destination is null) { ChooseFolder(); return; }
        if (!Directory.Exists(settings.Destination))
            throw new DirectoryNotFoundException("A pasta de destino não está disponível.");
        Process.Start(new ProcessStartInfo(settings.Destination) { UseShellExecute = true });
    }

    private void RefreshState()
    {
        pause.Text = capture.Active ? "Pausar captura" : "Retomar captura";
        status.Text = capture.Active ? "Captura ativa" : "Captura pausada";
        tray.Text = capture.Active ? "Clipboard Saver — captura ativa" : "Clipboard Saver — pausado";
    }

    private void Guard(Action action)
    {
        try { action(); }
        catch (Exception ex) { ReportError(ex.Message, ex); }
    }

    private void ReportError(string message, Exception? exception)
    {
        log.Write(message, exception);
        lastError = exception is null ? message : $"{message}\n\n{exception.Message}";
        lastErrorItem.Enabled = true;
        tray.ShowBalloonTip(5000, "Clipboard Saver", message, ToolTipIcon.Warning);
    }

    private async Task QuitAsync()
    {
        if (exiting) return;
        exiting = true;
        menu.Enabled = false;
        var stopCapture = capture.StopAsync();
        await receiverTransition;
        await Task.WhenAll(stopCapture, StopReceiverAsync());
        ExitThread();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (Receiver is { } active)
            {
                Receiver = null;
                active.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
            listener.Updated -= OnClipboardUpdated;
            listener.Dispose();
            tray.Visible = false;
            tray.Dispose();
            menu.Dispose();
            icon.Dispose();
            dispatcher.Dispose();
        }
        base.Dispose(disposing);
    }
}
