using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using SixLabors.ImageSharp.Processing.Processors.Quantization;

namespace Madden08.API.IO;

/// <summary>
/// Quantizes images to 256 colors for P8/paletted format.
/// </summary>
public static class ImageQuantizer
{
    /// <summary>
    /// Result of color quantization.
    /// </summary>
    public record QuantizationResult(
        bool Success,
        string ErrorMessage,
        byte[] Palette,    // 256 * 4 bytes (BGRA format for DDS)
        byte[] Pixels,     // Width * Height bytes (palette indices)
        int Width,
        int Height
    );

    /// <summary>
    /// Quantizes an image to 256 colors and extracts palette + indexed pixels.
    /// </summary>
    public static QuantizationResult Quantize(Image<Rgba32> image, int maxColors = 256)
    {
        if (image == null)
        {
            return new QuantizationResult(false, "Image is null", Array.Empty<byte>(), Array.Empty<byte>(), 0, 0);
        }

        try
        {
            int width = image.Width;
            int height = image.Height;

            // Step 1: Apply quantization to reduce colors
            // Clone the image so we don't modify the original
            using var quantizedImage = image.Clone();
            quantizedImage.Mutate(x => x.Quantize(new OctreeQuantizer(new QuantizerOptions
            {
                MaxColors = maxColors,
                Dither = null
            })));

            // Step 2: Extract unique colors to build palette
            var colorSet = new Dictionary<Rgba32, byte>();
            var paletteList = new List<Rgba32>();

            // First pass: collect all unique colors
            quantizedImage.ProcessPixelRows(accessor =>
            {
                for (int y = 0; y < height; y++)
                {
                    var row = accessor.GetRowSpan(y);
                    for (int x = 0; x < width; x++)
                    {
                        var pixel = row[x];
                        if (!colorSet.ContainsKey(pixel) && paletteList.Count < 256)
                        {
                            colorSet[pixel] = (byte)paletteList.Count;
                            paletteList.Add(pixel);
                        }
                    }
                }
            });

            // Step 3: Build BGRA palette (256 entries * 4 bytes = 1024 bytes)
            var paletteBytes = new byte[256 * 4];
            for (int i = 0; i < paletteList.Count; i++)
            {
                var color = paletteList[i];
                // DDS P8 uses BGRA format
                paletteBytes[i * 4] = color.B;
                paletteBytes[i * 4 + 1] = color.G;
                paletteBytes[i * 4 + 2] = color.R;
                paletteBytes[i * 4 + 3] = color.A;
            }

            // Step 4: Map each pixel to palette index
            var pixels = new byte[width * height];
            quantizedImage.ProcessPixelRows(accessor =>
            {
                for (int y = 0; y < height; y++)
                {
                    var row = accessor.GetRowSpan(y);
                    for (int x = 0; x < width; x++)
                    {
                        var pixel = row[x];
                        if (colorSet.TryGetValue(pixel, out byte index))
                        {
                            pixels[y * width + x] = index;
                        }
                        else
                        {
                            // Fallback: find closest color
                            pixels[y * width + x] = FindClosestPaletteIndex(pixel, paletteList);
                        }
                    }
                }
            });

            return new QuantizationResult(true, "", paletteBytes, pixels, width, height);
        }
        catch (Exception ex)
        {
            return new QuantizationResult(false, ex.Message, Array.Empty<byte>(), Array.Empty<byte>(), 0, 0);
        }
    }

    /// <summary>
    /// Finds the closest matching palette index for a given color.
    /// </summary>
    private static byte FindClosestPaletteIndex(Rgba32 color, List<Rgba32> palette)
    {
        int bestIndex = 0;
        int bestDistance = int.MaxValue;

        for (int i = 0; i < palette.Count; i++)
        {
            var paletteColor = palette[i];

            // Calculate color distance (Euclidean in RGB space)
            int dr = color.R - paletteColor.R;
            int dg = color.G - paletteColor.G;
            int db = color.B - paletteColor.B;
            int distance = dr * dr + dg * dg + db * db;

            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestIndex = i;

                // Perfect match - stop searching
                if (distance == 0) break;
            }
        }

        return (byte)bestIndex;
    }
}
