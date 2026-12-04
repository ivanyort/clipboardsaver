using System.Text.Json;

namespace ClipboardSaver.Core;

public sealed record AppSettings(string? Destination = null, ImageFileFormat Format = ImageFileFormat.Png, int JpegQuality = 85, string? MobileKey = null)
{
    public ImageOutputOptions GetOutputOptions() => new(Format, JpegQuality);

    public void Validate()
    {
        if (Destination is not null && !Path.IsPathFullyQualified(Destination))
            throw new InvalidDataException("A pasta configurada precisa ter um caminho absoluto.");
        if (MobileKey is not null && (MobileKey.Length != 48 || !MobileKey.All(char.IsAsciiHexDigit)))
            throw new InvalidDataException("Chave de recebimento de arquivos inválida.");
        try { _ = GetOutputOptions(); }
        catch (ArgumentOutOfRangeException ex)
        {
            throw new InvalidDataException("Formato ou qualidade de imagem inválidos nas configurações.", ex);
        }
    }
}

public sealed class SettingsStore(string directory)
{
    public string FilePath { get; } = Path.Combine(directory, "settings.json");

    public AppSettings Load()
    {
        if (!File.Exists(FilePath))
            return new AppSettings();
        using var stream = File.OpenRead(FilePath);
        var settings = JsonSerializer.Deserialize<AppSettings>(stream)
            ?? throw new InvalidDataException("O arquivo de configurações está vazio.");
        settings.Validate();
        return settings;
    }

    public void Save(AppSettings settings)
    {
        settings.Validate();
        Directory.CreateDirectory(directory);
        string temporary = Path.Combine(directory, $"settings-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, settings, new JsonSerializerOptions { WriteIndented = true });
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, FilePath, overwrite: true);
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
