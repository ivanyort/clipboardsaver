using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using ClipboardSaver.Core;
using ClipboardSaver.Mobile;
using ClipboardSaver.Tests;

internal static class MobileTests
{
    private const string Key = "0123456789abcdef0123456789abcdef0123456789abcdef";
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aX1sAAAAASUVORK5CYII=");

    public static async Task RunAsync(TestRun run)
    {
        await run.Test("Phone page, folder changes, original bytes, storage and request failures over HTTP", async () =>
        {
            using var root = new TemporaryDirectory();
            string folder = Directory.CreateDirectory(Path.Combine(root.Path, "Projeto ação")).FullName;
            var settings = new SettingsStore(root.Path);
            settings.Save(new AppSettings(folder, ImageFileFormat.Jpeg, 30, Key));
            int errors = 0;
            await using var receiver = new PhotoReceiver([IPAddress.Loopback], 0, settings.Load().MobileKey!,
                () => settings.Load().Destination, new ImageFileStore(), _ => Interlocked.Increment(ref errors));
            await receiver.StartAsync();
            using var client = Client(receiver);
            Check.True((await client.GetStringAsync("")).Contains("Fotografar"));
            Check.Equal("Projeto ação", (await client.GetFromJsonAsync<JsonObject>("pasta"))?["pasta"]?.GetValue<string>());
            using var wrong = await client.PostAsync("/f/outra-chave/foto", new ByteArrayContent(Png));
            Check.Equal(HttpStatusCode.NotFound, wrong.StatusCode);
            using var bad = await client.PostAsync("foto", new StringContent("sem imagem"));
            Check.Equal(HttpStatusCode.UnsupportedMediaType, bad.StatusCode);
            Check.Equal(0, Directory.GetFiles(folder).Length);

            async Task Send(string expectedFolder)
            {
                using var saved = await client.PostAsync("foto", new ByteArrayContent(Png));
                Check.Equal(HttpStatusCode.Created, saved.StatusCode);
                Check.Equal(Path.GetFileName(expectedFolder),
                    (await saved.Content.ReadFromJsonAsync<JsonObject>())?["pasta"]?.GetValue<string>());
                Check.True(File.ReadAllBytes(Directory.GetFiles(expectedFolder, "*.png").Single()).SequenceEqual(Png));
            }
            await Send(folder);
            string next = Directory.CreateDirectory(Path.Combine(root.Path, "outro")).FullName;
            settings.Save(settings.Load() with { Destination = next });
            Check.Equal("outro", (await client.GetFromJsonAsync<JsonObject>("pasta"))?["pasta"]?.GetValue<string>());
            await Send(next);
            Directory.Delete(next, true);
            using var failure = await client.PostAsync("foto", new ByteArrayContent(Png));
            Check.Equal(HttpStatusCode.ServiceUnavailable, failure.StatusCode);
            Check.True(!Directory.Exists(next));
            Check.Equal(1, errors);
        });

        await run.Test("Disabling the receiver drains an accepted upload to its original folder", async () =>
        {
            using var before = new TemporaryDirectory();
            using var after = new TemporaryDirectory();
            string selected = before.Path;
            var admitted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var receiver = new PhotoReceiver([IPAddress.Loopback], 0, Key, () =>
            {
                string snapshot = Volatile.Read(ref selected);
                admitted.TrySetResult();
                return snapshot;
            }, new ImageFileStore(), _ => { });
            await receiver.StartAsync();
            using var client = Client(receiver);
            using var body = new PausedUpload(Png);
            var upload = client.PostAsync("foto", body);
            Task? stopping = null;
            try
            {
                await admitted.Task.WaitAsync(TimeSpan.FromSeconds(5));
                Volatile.Write(ref selected, after.Path);
                using var busy = await client.PostAsync("foto", new ByteArrayContent(Png));
                Check.Equal(HttpStatusCode.TooManyRequests, busy.StatusCode);
                stopping = receiver.DisposeAsync().AsTask();
                Check.True(!stopping.IsCompleted && !upload.IsCompleted);
                Check.Equal(0, Directory.GetFiles(before.Path).Length);
                body.Release();
                using var saved = await upload;
                Check.Equal(HttpStatusCode.Created, saved.StatusCode);
                Check.True(File.ReadAllBytes(Directory.GetFiles(before.Path).Single()).SequenceEqual(Png));
                Check.Equal(0, Directory.GetFiles(after.Path).Length);
            }
            finally
            {
                body.Release();
                await (stopping ?? receiver.DisposeAsync().AsTask());
            }
        });

        await run.Test("Phone videos keep their bytes and container regardless of the declared MIME type", async () =>
        {
            using var root = new TemporaryDirectory();
            await using var receiver = new PhotoReceiver([IPAddress.Loopback], 0, Key,
                () => root.Path, new ImageFileStore(), _ => { });
            await receiver.StartAsync();
            using var client = Client(receiver);
            string page = await client.GetStringAsync("");
            Check.True(page.Contains("Gravar vídeo") && page.Contains("Escolher vídeo"));
            (byte[] bytes, string extension)[] samples =
            [
                ("\0\0\0\u0010ftypisom\0\0\0\0"u8.ToArray(), ".mp4"),
                ("\0\0\0\u0010ftypqt  \0\0\0\0"u8.ToArray(), ".mov"),
                ("\0\0\0\u0010ftyp3gp6\0\0\0\0"u8.ToArray(), ".3gp"),
                (Convert.FromHexString("1A45DFA39F428681014282847765626D"), ".webm")
            ];
            foreach (var (bytes, extension) in samples)
            {
                using var body = new ByteArrayContent(bytes);
                body.Headers.ContentType = new("application/octet-stream");
                using var saved = await client.PostAsync("video", body);
                Check.Equal(HttpStatusCode.Created, saved.StatusCode);
                Check.True(File.ReadAllBytes(Directory.GetFiles(root.Path, "*" + extension).Single()).SequenceEqual(bytes));
            }
            using var invalid = await client.PostAsync("video", new ByteArrayContent(Png));
            Check.Equal(HttpStatusCode.UnsupportedMediaType, invalid.StatusCode);
            using var wrongKey = await client.PostAsync("/f/outra-chave/video", new ByteArrayContent(samples[0].bytes));
            Check.Equal(HttpStatusCode.NotFound, wrongKey.StatusCode);
            Check.Equal(samples.Length, Directory.GetFiles(root.Path).Length);
        });

        await run.Test("Partial video is streamed to its original folder, cleaned on disconnect and never acknowledged", async () =>
        {
            using var first = new TemporaryDirectory();
            using var second = new TemporaryDirectory();
            string destination = first.Path;
            await using var receiver = new PhotoReceiver([IPAddress.Loopback], 0, Key,
                () => Volatile.Read(ref destination), new ImageFileStore(), _ => { });
            await receiver.StartAsync();
            using var client = Client(receiver);
            var uri = new Uri(client.BaseAddress!, "video");
            byte[] block = new byte[128 * 1024];
            "\0\0\0\u0010ftypmp42\0\0\0\0"u8.CopyTo(block);
            using (var sender = new TcpClient())
            {
                await sender.ConnectAsync(uri.Host, uri.Port);
                var stream = sender.GetStream();
                string headers = $"POST {uri.AbsolutePath} HTTP/1.1\r\nHost: {uri.Authority}\r\nContent-Length: {2 * block.Length}\r\n\r\n";
                await stream.WriteAsync(System.Text.Encoding.ASCII.GetBytes(headers));
                await stream.WriteAsync(block);
                await Check.Eventually(() => Directory.GetFiles(first.Path, "*.tmp").Any(p => new FileInfo(p).Length > 0));
                Volatile.Write(ref destination, second.Path);
                using var busy = await client.PostAsync("foto", new ByteArrayContent(Png));
                Check.Equal(HttpStatusCode.TooManyRequests, busy.StatusCode);
                Check.Equal(0, Directory.GetFiles(first.Path, "*.mp4").Length);
            }
            await Check.Eventually(() => Directory.GetFiles(first.Path).Length == 0);
            using var saved = await client.PostAsync("video", new ByteArrayContent(block));
            Check.Equal(HttpStatusCode.Created, saved.StatusCode);
            Check.True(File.ReadAllBytes(Directory.GetFiles(second.Path, "*.mp4").Single()).SequenceEqual(block));
        });

        await run.Test("An occupied port fails startup and a fresh receiver can later use the same address", async () =>
        {
            using var root = new TemporaryDirectory();
            using var occupied = new TcpListener(IPAddress.Loopback, 0);
            occupied.Start();
            int port = ((IPEndPoint)occupied.LocalEndpoint).Port;
            PhotoReceiver Create() => new([IPAddress.Loopback], port, Key, () => root.Path, new ImageFileStore(), _ => { });
            await using (var blocked = Create())
            {
                bool failed = false;
                try { await blocked.StartAsync(); }
                catch (IOException) { failed = true; }
                Check.True(failed);
            }
            occupied.Stop();
            await using var active = Create();
            await active.StartAsync();
            using var client = Client(active);
            Check.True((await client.GetStringAsync("")).Contains("Fotografar"));
        });

        await run.Test("Original photo formats and colliding timestamps", () =>
        {
            using var root = new TemporaryDirectory();
            var store = new ImageFileStore();
            var time = DateTimeOffset.Now;
            (byte[] bytes, string extension)[] photos =
            [
                (Png, ".png"), ([0xff, 0xd8, 0xff, 0xe1], ".jpg"),
                ("RIFFxxxxWEBPVP8 "u8.ToArray(), ".webp"),
                ("\0\0\0\u0014ftypmif1\0\0\0\0heic"u8.ToArray(), ".heic"),
                ("\0\0\0\u0010ftypmif1\0\0\0\0"u8.ToArray(), ".heif"),
                ("\0\0\0\u0014ftypmif1\0\0\0\0avif"u8.ToArray(), ".avif"),
                (Png, ".png")
            ];
            foreach (var (bytes, extension) in photos)
            {
                string file = store.SavePhoto(bytes, root.Path, time);
                Check.Equal(extension, Path.GetExtension(file));
                Check.True(File.ReadAllBytes(file).SequenceEqual(bytes));
            }
            Check.Equal(photos.Length, Directory.GetFiles(root.Path).Length);
        });
    }

    private static HttpClient Client(PhotoReceiver receiver) => new()
    {
        BaseAddress = new Uri($"{receiver.Addresses.Single()}/f/{Key}/"),
        Timeout = TimeSpan.FromSeconds(10)
    };

    private sealed class PausedUpload(byte[] bytes) : HttpContent
    {
        private readonly TaskCompletionSource resume = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public void Release() => resume.TrySetResult();
        protected override bool TryComputeLength(out long length) { length = bytes.Length; return true; }
        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            await stream.WriteAsync(bytes.AsMemory(0, 1));
            await stream.FlushAsync();
            await resume.Task;
            await stream.WriteAsync(bytes.AsMemory(1));
        }
    }
}
