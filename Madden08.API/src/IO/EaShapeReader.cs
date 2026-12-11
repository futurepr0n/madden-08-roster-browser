using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Madden08.API.IO;

/// <summary>
/// Reads EA Shape/P8 texture format used in Madden 08 portrait and UI files.
///
/// Format: "00 01 02 03" magic header, followed by a 40-byte descriptor (padded to 64),
/// pixel data, palette descriptor area, and a 32-byte footer with MMAP tag.
///
/// Supports:
/// - Format 9: 8bpp (256-color P8 palette), used for most portraits
/// - Format 5: 4bpp (16-color palette), used for some UI elements
/// </summary>
public static class EaShapeReader
{
    private static readonly byte[] Magic = [0x00, 0x01, 0x02, 0x03];

    /// <summary>
    /// Information about a parsed EA Shape texture.
    /// </summary>
    public record TextureInfo(
        int Width,
        int Height,
        int Format,
        int PixelDataSize,
        int PaletteEntryCount,
        int TotalSize
    );

    /// <summary>
    /// Checks if data starts with the EA Shape magic bytes.
    /// </summary>
    public static bool IsEaShapeFormat(byte[] data)
    {
        return data.Length >= 4 &&
               data[0] == 0x00 && data[1] == 0x01 &&
               data[2] == 0x02 && data[3] == 0x03;
    }

    /// <summary>
    /// Reads texture metadata without decoding pixel data.
    /// </summary>
    public static TextureInfo? ReadInfo(byte[] data)
    {
        if (!IsEaShapeFormat(data) || data.Length < 0x30)
            return null;

        int width = BitConverter.ToUInt16(data, 0x20);
        int height = BitConverter.ToUInt16(data, 0x22);
        int format = BitConverter.ToInt32(data, 0x24);
        int pixelDataSize = BitConverter.ToInt32(data, 0x28);
        int paletteEntryCount = format == 9 ? 256 : (format == 5 ? 16 : 0);

        return new TextureInfo(width, height, format, pixelDataSize, paletteEntryCount, data.Length);
    }

    /// <summary>
    /// Decodes an EA Shape texture and returns a PNG byte array.
    /// </summary>
    /// <param name="data">The raw EA Shape entry data.</param>
    /// <returns>PNG-encoded image bytes, or null if format is unrecognized.</returns>
    public static byte[]? ToPng(byte[] data)
    {
        var info = ReadInfo(data);
        if (info == null) return null;

        // Read pixel data starting at offset 0x40
        int pixelOffset = 0x40;
        if (pixelOffset + info.PixelDataSize > data.Length)
            return null;

        // Read palette from PaletteAreaOffset
        int paletteAreaOffset = BitConverter.ToInt32(data, 0x14);
        // Palette starts 0x18 bytes into the palette area
        int paletteStart = paletteAreaOffset + 0x18;
        int paletteByteSize = info.PaletteEntryCount * 4;

        if (paletteStart + paletteByteSize > data.Length)
            return null;

        // Read RGBA palette
        var palette = new Rgba32[info.PaletteEntryCount];
        for (int i = 0; i < info.PaletteEntryCount; i++)
        {
            int off = paletteStart + i * 4;
            palette[i] = new Rgba32(data[off], data[off + 1], data[off + 2], data[off + 3]);
        }

        // Build the image
        using var image = new Image<Rgba32>(info.Width, info.Height);

        if (info.Format == 9)
        {
            // 8bpp - 1 byte per pixel
            for (int y = 0; y < info.Height; y++)
            {
                for (int x = 0; x < info.Width; x++)
                {
                    int idx = data[pixelOffset + y * info.Width + x];
                    if (idx < palette.Length)
                        image[x, y] = palette[idx];
                }
            }
        }
        else if (info.Format == 5)
        {
            // 4bpp - 2 pixels per byte (high nibble first)
            for (int y = 0; y < info.Height; y++)
            {
                for (int x = 0; x < info.Width; x += 2)
                {
                    int byteIdx = pixelOffset + (y * info.Width + x) / 2;
                    if (byteIdx >= data.Length) break;

                    byte b = data[byteIdx];
                    int idx0 = (b >> 4) & 0x0F;
                    int idx1 = b & 0x0F;

                    if (idx0 < palette.Length)
                        image[x, y] = palette[idx0];
                    if (x + 1 < info.Width && idx1 < palette.Length)
                        image[x + 1, y] = palette[idx1];
                }
            }
        }
        else
        {
            return null;
        }

        using var ms = new MemoryStream();
        image.SaveAsPng(ms);
        return ms.ToArray();
    }
}
