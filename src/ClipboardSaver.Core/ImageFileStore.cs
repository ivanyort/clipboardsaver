using System.Globalization;

namespace ClipboardSaver.Core;

public sealed class ImageFileStore : IImageStore
{
    private readonly object writer = new();

    public string Save(ICapturedImage image, string directory, DateTimeOffset timestamp, ImageOutputOptions options)
        => Write(directory, timestamp, options.Extension, stream => image.Write(stream, options));

    public string SavePhoto(ReadOnlyMemory<byte> photo, string directory, DateTimeOffset timestamp)
    {
        string extension = PhotoFormat.Extension(photo.Span);
        return Write(directory, timestamp, extension, stream => stream.Write(photo.Span));
    }

    private string Write(string directory, DateTimeOffset timestamp, string extension, Action<Stream> write)
    {
        lock (writer)
            return WriteAtomic(directory, timestamp, extension, write);
    }

    private static string WriteAtomic(string directory, DateTimeOffset timestamp, string extension, Action<Stream> write)
    {
        string temporary = TemporaryPath(directory);
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                write(stream);
                stream.Flush(flushToDisk: true);
            }

            return Commit(temporary, directory, timestamp, extension);
        }
        finally { DeleteTemporary(temporary); }
    }

    public async Task<string> SaveVideoAsync(Stream source, string directory, DateTimeOffset timestamp, CancellationToken cancellation)
    {
        byte[] header = new byte[4096];
        int count = await source.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellation).ConfigureAwait(false);
        string extension = VideoFormat.Extension(header.AsSpan(0, count));
        string temporary = TemporaryPath(directory);
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                65536, FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                await output.WriteAsync(header.AsMemory(0, count), cancellation).ConfigureAwait(false);
                await source.CopyToAsync(output, cancellation).ConfigureAwait(false);
                output.Flush(flushToDisk: true);
            }

            // A slow network transfer must not stall the clipboard writer.
            lock (writer)
            {
                cancellation.ThrowIfCancellationRequested();
                return Commit(temporary, directory, timestamp, extension);
            }
        }
        finally { DeleteTemporary(temporary); }
    }

    private static string TemporaryPath(string directory)
    {
        if (!Directory.Exists(directory))
            throw new DirectoryNotFoundException("A pasta de destino não está disponível.");

        return Path.Combine(directory, $".clipboard-{Guid.NewGuid():N}.tmp");
    }

    private static string Commit(string temporary, string directory, DateTimeOffset timestamp, string extension)
    {
        string stem = timestamp.ToString("yyyy-MM-dd_HH-mm-ss-fff", CultureInfo.InvariantCulture);
        for (int suffix = 0; ; suffix++)
        {
            string name = suffix == 0 ? $"{stem}{extension}" : $"{stem}_{suffix}{extension}";
            string path = Path.Combine(directory, name);
            try
            {
                File.Move(temporary, path, overwrite: false);
                return path;
            }
            catch (IOException) when (File.Exists(path)) { }
        }
    }

    private static void DeleteTemporary(string temporary)
    {
        // Cleanup failure must not hide the original storage error.
        try { File.Delete(temporary); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
