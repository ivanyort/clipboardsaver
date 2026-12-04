using System.Net;
using ClipboardSaver.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ClipboardSaver.Mobile;

public sealed class PhotoReceiver : IAsyncDisposable
{
    public const int Port = 53781;
    private const int MaxPhotoBytes = 32 * 1024 * 1024;
    private const long MaxVideoBytes = 2L * 1024 * 1024 * 1024;
    private static readonly string Page = ReadPage();
    private readonly WebApplication server;
    private readonly string path;
    private readonly Func<string?> destination;
    private readonly ImageFileStore store;
    private readonly Action<Exception> storageError;
    private int uploading;
    private volatile bool stopping;

    public PhotoReceiver(IReadOnlyList<IPAddress> addresses, int port, string key,
        Func<string?> destination, ImageFileStore store, Action<Exception> storageError)
    {
        this.destination = destination;
        this.store = store;
        this.storageError = storageError;
        path = "/f/" + key;
        if (addresses.Count == 0) throw new InvalidOperationException("Conecte o computador à rede local e tente novamente.");

        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.Logging.ClearProviders();
        builder.Services.Configure<HostOptions>(o => o.ShutdownTimeout = Timeout.InfiniteTimeSpan);
        builder.WebHost.UseSockets().UseKestrelCore().ConfigureKestrel(options =>
        {
            foreach (var address in addresses) options.Listen(address, port);
            options.Limits.MaxConcurrentConnections = 16;
            options.Limits.MaxRequestBodySize = MaxPhotoBytes;
        });
        server = builder.Build();
        server.Run(HandleAsync);
    }

    public Task StartAsync() => server.StartAsync();
    public IEnumerable<string> Addresses => server.Urls;

    public async ValueTask DisposeAsync()
    {
        stopping = true;
        try { await server.StopAsync().ConfigureAwait(false); }
        finally { await server.DisposeAsync().ConfigureAwait(false); }
    }

    private static string ReadPage()
    {
        using var stream = typeof(PhotoReceiver).Assembly.GetManifestResourceStream("ClipboardSaver.Mobile.Receiver.html")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private async Task HandleAsync(HttpContext context)
    {
        var request = context.Request;
        var response = context.Response;
        response.Headers.CacheControl = "no-store";
        response.Headers["Referrer-Policy"] = "no-referrer";
        response.Headers["X-Content-Type-Options"] = "nosniff";
        response.Headers["Content-Security-Policy"] = "default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'";

        var route = request.Path.Value;
        if (stopping) { response.StatusCode = 503; return; }
        if (HttpMethods.IsGet(request.Method) && (route == path || route == path + "/"))
        {
            response.ContentType = "text/html; charset=utf-8";
            await response.WriteAsync(Page);
            return;
        }
        if (HttpMethods.IsGet(request.Method) && route == path + "/pasta")
        {
            await response.WriteAsJsonAsync(new { pasta = FolderName(destination()) });
            return;
        }
        bool video = route == path + "/video";
        if (!HttpMethods.IsPost(request.Method) || (!video && route != path + "/foto"))
        {
            response.StatusCode = 404;
            return;
        }

        if (Interlocked.CompareExchange(ref uploading, 1, 0) != 0)
        {
            await ErrorAsync(response, 429, "Há outro envio em andamento. Tente novamente.");
            return;
        }
        try { await ReceiveAsync(context, video); }
        finally { Volatile.Write(ref uploading, 0); }
    }

    private async Task ReceiveAsync(HttpContext context, bool video)
    {
        var response = context.Response;
        var directory = destination();
        if (directory is null)
        {
            await ErrorAsync(response, 409, "Escolha a pasta de destino no computador.");
            return;
        }
        long limit = video ? MaxVideoBytes : MaxPhotoBytes;
        string tooLarge = video ? "O vídeo excede o limite de 2 GiB." : "A foto excede o limite de 32 MiB.";
        if (context.Request.ContentLength > limit)
        {
            await ErrorAsync(response, 413, tooLarge);
            return;
        }
        if (video)
            context.Features.GetRequiredFeature<IHttpMaxRequestBodySizeFeature>().MaxRequestBodySize = limit;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
        timeout.CancelAfter(TimeSpan.FromMinutes(video ? 30 : 2));
        try
        {
            if (video)
                await store.SaveVideoAsync(context.Request.Body, directory, DateTimeOffset.Now, timeout.Token);
            else
            {
                using var data = new MemoryStream((int)(context.Request.ContentLength ?? 0));
                await context.Request.Body.CopyToAsync(data, timeout.Token);
                timeout.Token.ThrowIfCancellationRequested();
                store.SavePhoto(data.GetBuffer().AsMemory(0, (int)data.Length), directory, DateTimeOffset.Now);
            }
        }
        catch (BadHttpRequestException ex)
        {
            await ErrorAsync(response, ex.StatusCode, ex.StatusCode == 413 ? tooLarge : "Envio incompleto.");
            return;
        }
        catch (OperationCanceledException)
        {
            if (!context.RequestAborted.IsCancellationRequested)
                await ErrorAsync(response, 408, "Tempo de envio esgotado.");
            return;
        }
        catch (IOException) when (context.RequestAborted.IsCancellationRequested)
        {
            return;
        }
        catch (InvalidDataException ex)
        {
            await ErrorAsync(response, 415, ex.Message);
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            storageError(ex);
            await ErrorAsync(response, 503, "Falha ao salvar o arquivo. Verifique a pasta de destino no computador.");
            return;
        }

        response.StatusCode = 201;
        await response.WriteAsJsonAsync(new { pasta = FolderName(directory) });
    }

    private static string? FolderName(string? directory)
    {
        if (directory is null) return null;
        return new DirectoryInfo(directory).Name;
    }

    private static Task ErrorAsync(HttpResponse response, int status, string message)
    {
        response.StatusCode = status;
        return response.WriteAsJsonAsync(new { erro = message });
    }
}
