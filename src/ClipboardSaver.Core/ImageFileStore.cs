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
        if (!Directory.Exists(directory))
            throw new DirectoryNotFoundException("A pasta de destino não está disponível.");

        string temporary = Path.Combine(directory, $".clipboard-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                write(stream);
                stream.Flush(flushToDisk: true);
            }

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
        finally
        {
            // Cleanup failure must not hide the original storage error.
            try { File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
