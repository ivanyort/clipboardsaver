namespace ClipboardSaver.Core;

public enum ImageFileFormat { Png, Jpeg }

public sealed record ImageOutputOptions
{
    public ImageFileFormat Format { get; }
    public int JpegQuality { get; }
    public string Extension => Format == ImageFileFormat.Png ? ".png" : ".jpg";

    public ImageOutputOptions(ImageFileFormat format = ImageFileFormat.Png, int jpegQuality = 85)
    {
        if (!Enum.IsDefined(format))
            throw new ArgumentOutOfRangeException(nameof(format), "Formato de imagem inválido.");
        if (jpegQuality is < 1 or > 100)
            throw new ArgumentOutOfRangeException(nameof(jpegQuality), "A qualidade JPEG deve estar entre 1 e 100.");
        Format = format;
        JpegQuality = jpegQuality;
    }
}
