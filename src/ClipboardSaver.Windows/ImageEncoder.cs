using System.Drawing.Imaging;
using ClipboardSaver.Core;

namespace ClipboardSaver.Windows;

internal static class ImageEncoder
{
    private static readonly Lazy<ImageCodecInfo> JpegEncoder = new(() =>
        ImageCodecInfo.GetImageEncoders().Single(codec => codec.FormatID == ImageFormat.Jpeg.Guid));

    public static void Write(Image image, Stream destination, ImageOutputOptions options)
    {
        if (options.Format == ImageFileFormat.Png)
        {
            image.Save(destination, ImageFormat.Png);
            return;
        }

        // JPEG has no alpha channel. Composite at the original pixel dimensions
        // on white so transparent clipboard images do not acquire a black background.
        using var opaque = new Bitmap(image.Width, image.Height, PixelFormat.Format24bppRgb);
        using (var graphics = Graphics.FromImage(opaque))
        {
            graphics.Clear(Color.White);
            graphics.DrawImageUnscaled(image, 0, 0);
        }
        using var parameters = new EncoderParameters(1);
        parameters.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, (long)options.JpegQuality);
        opaque.Save(destination, JpegEncoder.Value, parameters);
    }
}
