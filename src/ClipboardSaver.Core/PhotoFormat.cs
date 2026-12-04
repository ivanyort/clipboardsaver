using System.Buffers.Binary;

namespace ClipboardSaver.Core;

internal static class PhotoFormat
{
    public static string Extension(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith((ReadOnlySpan<byte>)[0xff, 0xd8, 0xff])) return ".jpg";
        if (data.StartsWith((ReadOnlySpan<byte>)[137, 80, 78, 71, 13, 10, 26, 10])) return ".png";
        if (data.Length >= 16 && data.StartsWith("RIFF"u8) && data[8..12].SequenceEqual("WEBP"u8))
            return ".webp";

        if (data.Length >= 16 && data[4..8].SequenceEqual("ftyp"u8))
        {
            uint size = BinaryPrimitives.ReadUInt32BigEndian(data);
            if (size >= 16 && size <= data.Length && size % 4 == 0)
            {
                bool heic = false, heif = false;
                for (int offset = 8; offset < size; offset += 4)
                {
                    if (offset == 12) continue; // Minor version between major and compatible brands.
                    var brand = data.Slice(offset, 4);
                    if (brand.SequenceEqual("avif"u8) || brand.SequenceEqual("avis"u8)) return ".avif";
                    heic |= brand.SequenceEqual("heic"u8) || brand.SequenceEqual("heix"u8)
                        || brand.SequenceEqual("hevc"u8) || brand.SequenceEqual("hevx"u8);
                    heif |= brand.SequenceEqual("mif1"u8) || brand.SequenceEqual("msf1"u8);
                }
                if (heic) return ".heic";
                if (heif) return ".heif";
            }
        }
        throw new InvalidDataException("Formato de foto incompatível. Use JPEG, PNG, WebP, HEIC, HEIF ou AVIF.");
    }
}
