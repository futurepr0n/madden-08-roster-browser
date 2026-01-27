using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace Madden08.API.IO;

/// <summary>
/// Generates mipmap chain for textures.
/// </summary>
public static class MipmapGenerator
{
    /// <summary>
    /// Generates a chain of mipmaps from indexed pixel data.
    /// Each mipmap is half the size of the previous one.
    /// </summary>
    /// <param name="pixels">Original indexed pixel data</param>
    /// <param name="palette">BGRA palette (1024 bytes)</param>
    /// <param name="width">Original width</param>
    /// <param name="height">Original height</param>
    /// <param name="levels">Number of mipmap levels to generate</param>
    /// <returns>List of indexed pixel data for each mipmap level</returns>
    public static List<byte[]> GenerateIndexedMipmaps(byte[] pixels, byte[] palette, int width, int height, int levels)
    {
        var mipmaps = new List<byte[]>();

        // First level is the original
        mipmaps.Add(pixels);

        // Generate remaining levels by downscaling
        int currentWidth = width;
        int currentHeight = height;
        byte[] currentPixels = pixels;

        for (int level = 1; level < levels; level++)
        {
            int newWidth = Math.Max(1, currentWidth / 2);
            int newHeight = Math.Max(1, currentHeight / 2);

            // Simple box filter downscale for indexed data
            // For each 2x2 block, pick the most common index (or first one)
            byte[] newPixels = new byte[newWidth * newHeight];

            for (int y = 0; y < newHeight; y++)
            {
                for (int x = 0; x < newWidth; x++)
                {
                    // Sample 2x2 block from source
                    int sx = x * 2;
                    int sy = y * 2;

                    // Get the 4 source pixels (or fewer at edges)
                    byte p00 = GetPixel(currentPixels, currentWidth, currentHeight, sx, sy);
                    byte p10 = GetPixel(currentPixels, currentWidth, currentHeight, sx + 1, sy);
                    byte p01 = GetPixel(currentPixels, currentWidth, currentHeight, sx, sy + 1);
                    byte p11 = GetPixel(currentPixels, currentWidth, currentHeight, sx + 1, sy + 1);

                    // For indexed images, use the most frequent index or average the colors and find closest
                    // Simple approach: take top-left (works well for most cases)
                    // Better approach: find most common or average colors
                    byte result = FindBestIndex(p00, p10, p01, p11, palette);
                    newPixels[y * newWidth + x] = result;
                }
            }

            mipmaps.Add(newPixels);
            currentPixels = newPixels;
            currentWidth = newWidth;
            currentHeight = newHeight;
        }

        return mipmaps;
    }

    /// <summary>
    /// Generates mipmaps from an RGBA image, returning indexed pixel data.
    /// </summary>
    public static List<byte[]> GenerateMipmapsFromImage(Image<Rgba32> source, byte[] palette, int levels)
    {
        var mipmaps = new List<byte[]>();
        int width = source.Width;
        int height = source.Height;

        for (int level = 0; level < levels; level++)
        {
            int mipWidth = Math.Max(1, width >> level);
            int mipHeight = Math.Max(1, height >> level);

            // Resize the image for this mipmap level
            using var resized = source.Clone(ctx => ctx.Resize(mipWidth, mipHeight));

            // Quantize to get indexed pixels
            var quantResult = ImageQuantizer.Quantize(resized, 256);
            if (quantResult.Success)
            {
                mipmaps.Add(quantResult.Pixels);
            }
            else
            {
                // Fallback: create empty mipmap
                mipmaps.Add(new byte[mipWidth * mipHeight]);
            }
        }

        return mipmaps;
    }

    private static byte GetPixel(byte[] pixels, int width, int height, int x, int y)
    {
        if (x >= width) x = width - 1;
        if (y >= height) y = height - 1;
        return pixels[y * width + x];
    }

    private static byte FindBestIndex(byte p00, byte p10, byte p01, byte p11, byte[] palette)
    {
        // Simple approach: find most common index
        if (p00 == p10 || p00 == p01 || p00 == p11) return p00;
        if (p10 == p01 || p10 == p11) return p10;
        if (p01 == p11) return p01;

        // No majority - average the colors and find closest palette match
        // For simplicity, just return p00 (top-left)
        return p00;
    }
}
