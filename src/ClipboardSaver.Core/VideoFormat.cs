using System.Buffers.Binary;

namespace ClipboardSaver.Core;

internal static class VideoFormat
{
    // Recognize the container supplied by a phone without decoding or changing its streams.
    public static string Extension(ReadOnlySpan<byte> header)
    {
        if (header.StartsWith((ReadOnlySpan<byte>)[0x1a, 0x45, 0xdf, 0xa3]) &&
            header[..Math.Min(64, header.Length)].IndexOf((ReadOnlySpan<byte>)[0x42, 0x82, 0x84, 119, 101, 98, 109]) >= 0)
            return ".webm";

        if (header.Length >= 16 && header[4..8].SequenceEqual("ftyp"u8))
        {
            uint size = BinaryPrimitives.ReadUInt32BigEndian(header);
            if (size >= 16 && size <= header.Length && size % 4 == 0)
            {
                var brand = header[8..12];
                if (brand.SequenceEqual("qt  "u8)) return ".mov";
                if (brand.StartsWith("3gp"u8)) return ".3gp";
                if (brand.SequenceEqual("isom"u8) || brand.StartsWith("iso"u8) && char.IsAsciiDigit((char)brand[3])
                    || brand.SequenceEqual("mp41"u8) || brand.SequenceEqual("mp42"u8)
                    || brand.SequenceEqual("avc1"u8) || brand.SequenceEqual("M4V "u8))
                    return ".mp4";
            }
        }
        throw new InvalidDataException("Formato de vídeo incompatível. Use MP4, MOV, WebM ou 3GP.");
    }
}
