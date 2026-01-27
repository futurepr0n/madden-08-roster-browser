using System.IO;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using SixLabors.ImageSharp.Formats.Png;

namespace Madden08.API.IO;

/// <summary>
/// Converts FSH and DDS formats to displayable image data (RGBA/PNG).
/// </summary>
public class ImageConverter
{
    /// <summary>
    /// Represents converted image data.
    /// </summary>
    public record ConvertedImage(
        bool Success,
        string ErrorMessage,
        int Width,
        int Height,
        string Base64PNG,
        byte[] RGBAData
    );

    /// <summary>
    /// Converts FSH format data to PNG.
    /// </summary>
    public static ConvertedImage ConvertFSH(FSHReader.FSHImage fshImage)
    {
        try
        {
            if (fshImage.PixelFormat == FSHReader.FSHPixelFormat.Unknown)
                return new ConvertedImage(false, "Unknown FSH pixel format", 0, 0, "", Array.Empty<byte>());

            return fshImage.PixelFormat switch
            {
                FSHReader.FSHPixelFormat.DXT1 => ConvertDXT1(fshImage.RawData, fshImage.Width, fshImage.Height),
                FSHReader.FSHPixelFormat.DXT3 => ConvertDXT3(fshImage.RawData, fshImage.Width, fshImage.Height),
                FSHReader.FSHPixelFormat.DXT5 => ConvertDXT5(fshImage.RawData, fshImage.Width, fshImage.Height),
                FSHReader.FSHPixelFormat.RGBA8888 => ConvertRGBA8888(fshImage.RawData, fshImage.Width, fshImage.Height),
                _ => new ConvertedImage(false, $"Unsupported FSH format: {fshImage.PixelFormat}", 0, 0, "", Array.Empty<byte>())
            };
        }
        catch (Exception ex)
        {
            return new ConvertedImage(false, $"FSH conversion error: {ex.Message}", 0, 0, "", Array.Empty<byte>());
        }
    }

    /// <summary>
    /// Converts DDS format data to PNG.
    /// </summary>
    public static ConvertedImage ConvertDDS(DDSReader.DDSImage ddsImage)
    {
        try
        {
            if (ddsImage.PixelFormat == DDSReader.DDSPixelFormat.Unknown)
                return new ConvertedImage(false, "Unknown DDS pixel format", 0, 0, "", Array.Empty<byte>());

            return ddsImage.PixelFormat switch
            {
                DDSReader.DDSPixelFormat.DXT1 => ConvertDXT1(ddsImage.RawData, ddsImage.Width, ddsImage.Height),
                DDSReader.DDSPixelFormat.DXT3 => ConvertDXT3(ddsImage.RawData, ddsImage.Width, ddsImage.Height),
                DDSReader.DDSPixelFormat.DXT5 => ConvertDXT5(ddsImage.RawData, ddsImage.Width, ddsImage.Height),
                DDSReader.DDSPixelFormat.ARGB8888 => ConvertARGB8888(ddsImage.RawData, ddsImage.Width, ddsImage.Height),
                DDSReader.DDSPixelFormat.X8R8G8B8 => ConvertX8R8G8B8(ddsImage.RawData, ddsImage.Width, ddsImage.Height),
                DDSReader.DDSPixelFormat.RGB888 => ConvertRGB888(ddsImage.RawData, ddsImage.Width, ddsImage.Height),
                DDSReader.DDSPixelFormat.RGB565 => ConvertRGB565(ddsImage.RawData, ddsImage.Width, ddsImage.Height),
                DDSReader.DDSPixelFormat.P8 => ConvertP8ForDDS(ddsImage.RawData, ddsImage.Palette, ddsImage.Width, ddsImage.Height, ddsImage.HasAlpha),
                _ => new ConvertedImage(false, $"Unsupported DDS format: {ddsImage.PixelFormat}", 0, 0, "", Array.Empty<byte>())
            };
        }
        catch (Exception ex)
        {
            return new ConvertedImage(false, $"DDS conversion error: {ex.Message}", 0, 0, "", Array.Empty<byte>());
        }
    }

    /// <summary>
    /// Converts Paletted 8-bit DDS data to RGBA.
    /// DDS P8 palette stores RGBA but the alpha channel is typically NOT used for transparency
    /// in indexed images. GIMP and other tools ignore P8 alpha entirely.
    /// We use RGB directly with full opacity, matching how GIMP renders these files.
    /// </summary>
    private static ConvertedImage ConvertP8ForDDS(byte[] data, byte[]? palette, int width, int height, bool hasAlphaFlag)
    {
        if (palette == null || palette.Length < 1024)
            return new ConvertedImage(false, "Missing or invalid palette for P8 image", 0, 0, "", Array.Empty<byte>());

        int pixelCount = width * height;
        var rgba = new byte[pixelCount * 4];

        for (int i = 0; i < pixelCount && i < data.Length; i++)
        {
            int paletteIndex = data[i];
            int paletteOffset = paletteIndex * 4;

            // DDS P8 palette is stored as BGRA (Windows RGBQUAD format), not RGBA!
            // Alpha is ignored for indexed images (same behavior as GIMP DDS plugin)
            byte b = palette[paletteOffset];
            byte g = palette[paletteOffset + 1];
            byte r = palette[paletteOffset + 2];
            // Alpha (palette[paletteOffset + 3]) is intentionally ignored

            rgba[i * 4] = r;
            rgba[i * 4 + 1] = g;
            rgba[i * 4 + 2] = b;
            rgba[i * 4 + 3] = 255; // Fully opaque
        }

        return ConvertRGBA8888(rgba, width, height);
    }

    /// <summary>
    /// Checks if a P8 palette has meaningful alpha values (not just 0 and 255).
    /// </summary>
    private static bool HasMeaningfulAlpha(byte[] palette)
    {
        int uniqueAlphas = 0;
        bool[] seen = new bool[256];

        for (int i = 3; i < palette.Length && i < 1024; i += 4)
        {
            byte alpha = palette[i];
            if (!seen[alpha])
            {
                seen[alpha] = true;
                uniqueAlphas++;
                // If we have more than 2 unique alpha values, there's meaningful alpha data
                if (uniqueAlphas > 2) return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Converts raw RGBA data to PNG base64.
    /// </summary>
    public static ConvertedImage ConvertRGBA8888(byte[] rgbaData, int width, int height)
    {
        try
        {
            int expectedSize = width * height * 4;
            if (rgbaData.Length < expectedSize)
                rgbaData = PadData(rgbaData, expectedSize);

            using var image = Image.LoadPixelData<Rgba32>(rgbaData, width, height);
            using var ms = new MemoryStream();
            image.Save(ms, new PngEncoder());
            var base64 = Convert.ToBase64String(ms.ToArray());

            return new ConvertedImage(true, "", width, height, base64, rgbaData);
        }
        catch (Exception ex)
        {
            return new ConvertedImage(false, $"RGBA conversion error: {ex.Message}", 0, 0, "", Array.Empty<byte>());
        }
    }

    private static ConvertedImage ConvertARGB8888(byte[] data, int width, int height)
    {
        // Convert ARGB to RGBA by swapping alpha position
        int expectedSize = width * height * 4;
        var rgba = new byte[Math.Min(data.Length, expectedSize)];

        for (int i = 0; i < rgba.Length; i += 4)
        {
            rgba[i] = data[i + 1];     // R
            rgba[i + 1] = data[i + 2]; // G
            rgba[i + 2] = data[i + 3]; // B
            rgba[i + 3] = data[i];     // A
        }

        return ConvertRGBA8888(rgba, width, height);
    }

    private static ConvertedImage ConvertX8R8G8B8(byte[] data, int width, int height)
    {
        // Convert XRGB to RGBA (alpha = 255)
        int expectedSize = width * height * 4;
        var rgba = new byte[Math.Min(data.Length, expectedSize)];

        for (int i = 0; i < rgba.Length; i += 4)
        {
            rgba[i] = data[i + 2];     // R
            rgba[i + 1] = data[i + 1]; // G
            rgba[i + 2] = data[i];     // B
            rgba[i + 3] = 255;         // A
        }

        return ConvertRGBA8888(rgba, width, height);
    }

    private static ConvertedImage ConvertRGB888(byte[] data, int width, int height)
    {
        // Convert RGB to RGBA (alpha = 255)
        int expectedSize = width * height * 4;
        var rgba = new byte[Math.Min(data.Length, expectedSize)];

        for (int i = 0, j = 0; i < rgba.Length && j + 2 < data.Length; i += 4, j += 3)
        {
            rgba[i] = data[j];         // R
            rgba[i + 1] = data[j + 1]; // G
            rgba[i + 2] = data[j + 2]; // B
            rgba[i + 3] = 255;         // A
        }

        return ConvertRGBA8888(rgba, width, height);
    }

    private static ConvertedImage ConvertRGB565(byte[] data, int width, int height)
    {
        int pixelCount = width * height;
        var rgba = new byte[pixelCount * 4];

        for (int i = 0, j = 0; i < pixelCount && j + 1 < data.Length; i++, j += 2)
        {
            ushort pixel = BitConverter.ToUInt16(data, j);
            byte r = (byte)((pixel >> 11) & 0x1F);
            byte g = (byte)((pixel >> 5) & 0x3F);
            byte b = (byte)(pixel & 0x1F);

            // Scale to 8-bit
            r = (byte)((r << 3) | (r >> 2));
            g = (byte)((g << 2) | (g >> 4));
            b = (byte)((b << 3) | (b >> 2));

            rgba[i * 4] = r;
            rgba[i * 4 + 1] = g;
            rgba[i * 4 + 2] = b;
            rgba[i * 4 + 3] = 255;
        }

        return ConvertRGBA8888(rgba, width, height);
    }

    /// <summary>
    /// Converts Paletted 8-bit data to RGBA.
    /// </summary>
    /// <param name="compositeWithBlack">If true, alpha-blend with black background (preserves gradients while making transparent areas black)</param>
    public static ConvertedImage ConvertP8(byte[] data, byte[]? palette, int width, int height, bool hasAlphaFlag, bool swapRedBlue = false, bool compositeWithBlack = false)
    {
        if (palette == null || palette.Length < 1024)
            return new ConvertedImage(false, "Missing or invalid palette for P8 image", 0, 0, "", Array.Empty<byte>());

        // If DDPF_ALPHAPIXELS flag is NOT set, we ignore palette alpha
        bool ignoreAlpha = !hasAlphaFlag;

        int pixelCount = width * height;
        var rgba = new byte[pixelCount * 4];

        for (int i = 0; i < pixelCount && i < data.Length; i++)
        {
            int paletteIndex = data[i];
            int paletteOffset = paletteIndex * 4;

            // Palette is typically BGRA in DDS, but can be RGBA in other formats
            byte b = palette[paletteOffset];
            byte g = palette[paletteOffset + 1];
            byte r = palette[paletteOffset + 2];
            byte a = palette[paletteOffset + 3];

            if (swapRedBlue)
            {
                // Input was RGBA, so we read R as B, B as R. Swap them back.
                (r, b) = (b, r);
            }

            // If flag says no alpha, force opaque
            if (ignoreAlpha) a = 255;

            // If compositing with black, alpha-blend the color onto black background
            // This preserves gradient/shine effects while making transparent areas black
            if (compositeWithBlack && a < 255)
            {
                // Alpha blend: output = foreground * alpha / 255 + background * (255 - alpha) / 255
                // Since background is black (0,0,0), it simplifies to: output = foreground * alpha / 255
                r = (byte)(r * a / 255);
                g = (byte)(g * a / 255);
                b = (byte)(b * a / 255);
                a = 255; // Result is fully opaque
            }

            rgba[i * 4] = r;
            rgba[i * 4 + 1] = g;
            rgba[i * 4 + 2] = b;
            rgba[i * 4 + 3] = a;
        }

        return ConvertRGBA8888(rgba, width, height);
    }

    /// <summary>
    /// Converts DXT1 compressed data to RGBA.
    /// </summary>
    private static ConvertedImage ConvertDXT1(byte[] data, int width, int height)
    {
        try
        {
            int blockSize = 8; // DXT1 blocks are 8 bytes
            var rgba = new byte[width * height * 4];

            int blockCountX = (width + 3) / 4;
            int blockCountY = (height + 3) / 4;

            for (int by = 0; by < blockCountY; by++)
            {
                for (int bx = 0; bx < blockCountX; bx++)
                {
                    int blockIndex = (by * blockCountX + bx) * blockSize;
                    if (blockIndex + blockSize > data.Length) break;

                    var colors = DecodeDXT1Colors(data, blockIndex);
                    var indices = DecodeDXT1Indices(data, blockIndex + 4);

                    for (int py = 0; py < 4; py++)
                    {
                        for (int px = 0; px < 4; px++)
                        {
                            int x = bx * 4 + px;
                            int y = by * 4 + py;

                            if (x < width && y < height)
                            {
                                int index = (int)((indices >> (2 * (py * 4 + px))) & 0x03);
                                var color = colors[index];

                                int pixelOffset = (y * width + x) * 4;
                                rgba[pixelOffset] = color.R;
                                rgba[pixelOffset + 1] = color.G;
                                rgba[pixelOffset + 2] = color.B;
                                rgba[pixelOffset + 3] = color.A;
                            }
                        }
                    }
                }
            }

            return ConvertRGBA8888(rgba, width, height);
        }
        catch (Exception ex)
        {
            return new ConvertedImage(false, $"DXT1 conversion error: {ex.Message}", 0, 0, "", Array.Empty<byte>());
        }
    }

    /// <summary>
    /// Converts DXT3 compressed data to RGBA.
    /// </summary>
    private static ConvertedImage ConvertDXT3(byte[] data, int width, int height)
    {
        try
        {
            int blockSize = 16; // DXT3 blocks are 16 bytes
            var rgba = new byte[width * height * 4];

            int blockCountX = (width + 3) / 4;
            int blockCountY = (height + 3) / 4;

            for (int by = 0; by < blockCountY; by++)
            {
                for (int bx = 0; bx < blockCountX; bx++)
                {
                    int blockIndex = (by * blockCountX + bx) * blockSize;
                    if (blockIndex + blockSize > data.Length) break;

                    var alphaData = BitConverter.ToUInt64(data, blockIndex);
                    var colors = DecodeDXT1Colors(data, blockIndex + 8);
                    var indices = DecodeDXT1Indices(data, blockIndex + 12);

                    for (int py = 0; py < 4; py++)
                    {
                        for (int px = 0; px < 4; px++)
                        {
                            int x = bx * 4 + px;
                            int y = by * 4 + py;

                            if (x < width && y < height)
                            {
                                int index = (int)((indices >> (2 * (py * 4 + px))) & 0x03);
                                int alphaIndex = py * 4 + px;
                                byte alpha = (byte)((alphaData >> (4 * alphaIndex)) & 0x0F);
                                alpha = (byte)(alpha | (alpha << 4)); // Scale 4-bit to 8-bit

                                var color = colors[index];

                                int pixelOffset = (y * width + x) * 4;
                                rgba[pixelOffset] = color.R;
                                rgba[pixelOffset + 1] = color.G;
                                rgba[pixelOffset + 2] = color.B;
                                rgba[pixelOffset + 3] = alpha;
                            }
                        }
                    }
                }
            }

            return ConvertRGBA8888(rgba, width, height);
        }
        catch (Exception ex)
        {
            return new ConvertedImage(false, $"DXT3 conversion error: {ex.Message}", 0, 0, "", Array.Empty<byte>());
        }
    }

    /// <summary>
    /// Converts DXT5 compressed data to RGBA.
    /// </summary>
    private static ConvertedImage ConvertDXT5(byte[] data, int width, int height)
    {
        try
        {
            int blockSize = 16; // DXT5 blocks are 16 bytes
            var rgba = new byte[width * height * 4];

            int blockCountX = (width + 3) / 4;
            int blockCountY = (height + 3) / 4;

            for (int by = 0; by < blockCountY; by++)
            {
                for (int bx = 0; bx < blockCountX; bx++)
                {
                    int blockIndex = (by * blockCountX + bx) * blockSize;
                    if (blockIndex + blockSize > data.Length) break;

                    var alphas = DecodeDXT5Alpha(data, blockIndex);
                    var colors = DecodeDXT1Colors(data, blockIndex + 8);
                    var indices = DecodeDXT1Indices(data, blockIndex + 12);

                    for (int py = 0; py < 4; py++)
                    {
                        for (int px = 0; px < 4; px++)
                        {
                            int x = bx * 4 + px;
                            int y = by * 4 + py;

                            if (x < width && y < height)
                            {
                                int index = (int)((indices >> (2 * (py * 4 + px))) & 0x03);
                                byte alpha = alphas[py * 4 + px];
                                var color = colors[index];

                                int pixelOffset = (y * width + x) * 4;
                                rgba[pixelOffset] = color.R;
                                rgba[pixelOffset + 1] = color.G;
                                rgba[pixelOffset + 2] = color.B;
                                rgba[pixelOffset + 3] = alpha;
                            }
                        }
                    }
                }
            }

            return ConvertRGBA8888(rgba, width, height);
        }
        catch (Exception ex)
        {
            return new ConvertedImage(false, $"DXT5 conversion error: {ex.Message}", 0, 0, "", Array.Empty<byte>());
        }
    }

    private static (byte R, byte G, byte B, byte A)[] DecodeDXT1Colors(byte[] data, int offset)
    {
        ushort color0 = BitConverter.ToUInt16(data, offset);
        ushort color1 = BitConverter.ToUInt16(data, offset + 2);

        var c0 = RGB565To888(color0);
        var c1 = RGB565To888(color1);

        var colors = new (byte R, byte G, byte B, byte A)[4];

        if (color0 > color1)
        {
            colors[0] = (c0.R, c0.G, c0.B, 255);
            colors[1] = (c1.R, c1.G, c1.B, 255);
            colors[2] = ((byte)((2 * c0.R + c1.R) / 3), (byte)((2 * c0.G + c1.G) / 3), (byte)((2 * c0.B + c1.B) / 3), 255);
            colors[3] = ((byte)((c0.R + 2 * c1.R) / 3), (byte)((c0.G + 2 * c1.G) / 3), (byte)((c0.B + 2 * c1.B) / 3), 255);
        }
        else
        {
            colors[0] = (c0.R, c0.G, c0.B, 255);
            colors[1] = (c1.R, c1.G, c1.B, 255);
            colors[2] = ((byte)((c0.R + c1.R) / 2), (byte)((c0.G + c1.G) / 2), (byte)((c0.B + c1.B) / 2), 255);
            colors[3] = (0, 0, 0, 0);
        }

        return colors;
    }

    private static uint DecodeDXT1Indices(byte[] data, int offset)
    {
        return BitConverter.ToUInt32(data, offset);
    }

    private static byte[] DecodeDXT5Alpha(byte[] data, int offset)
    {
        byte alpha0 = data[offset];
        byte alpha1 = data[offset + 1];

        var alphas = new byte[8];
        alphas[0] = alpha0;
        alphas[1] = alpha1;

        if (alpha0 > alpha1)
        {
            alphas[2] = (byte)((6 * alpha0 + 1 * alpha1) / 7);
            alphas[3] = (byte)((5 * alpha0 + 2 * alpha1) / 7);
            alphas[4] = (byte)((4 * alpha0 + 3 * alpha1) / 7);
            alphas[5] = (byte)((3 * alpha0 + 4 * alpha1) / 7);
            alphas[6] = (byte)((2 * alpha0 + 5 * alpha1) / 7);
            alphas[7] = (byte)((1 * alpha0 + 6 * alpha1) / 7);
        }
        else
        {
            alphas[2] = (byte)((4 * alpha0 + 1 * alpha1) / 5);
            alphas[3] = (byte)((3 * alpha0 + 2 * alpha1) / 5);
            alphas[4] = (byte)((2 * alpha0 + 3 * alpha1) / 5);
            alphas[5] = (byte)((1 * alpha0 + 4 * alpha1) / 5);
            alphas[6] = 0;
            alphas[7] = 255;
        }

        uint alphaIndices = BitConverter.ToUInt32(data, offset + 2);
        var result = new byte[16];

        for (int i = 0; i < 16; i++)
        {
            int index = (int)((alphaIndices >> (3 * i)) & 0x07);
            result[i] = alphas[index];
        }

        return result;
    }

    private static (byte R, byte G, byte B) RGB565To888(ushort color)
    {
        byte r = (byte)((color >> 11) & 0x1F);
        byte g = (byte)((color >> 5) & 0x3F);
        byte b = (byte)(color & 0x1F);

        r = (byte)((r << 3) | (r >> 2));
        g = (byte)((g << 2) | (g >> 4));
        b = (byte)((b << 3) | (b >> 2));

        return (r, g, b);
    }

    private static byte[] PadData(byte[] data, int targetSize)
    {
        var padded = new byte[targetSize];
        Buffer.BlockCopy(data, 0, padded, 0, data.Length);
        return padded;
    }
}
