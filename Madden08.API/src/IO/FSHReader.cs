using System.Text;

namespace Madden08.API.IO;

/// <summary>
/// Parses FSH (Madden Texture) format files.
/// </summary>
public class FSHReader
{
    /// <summary>
    /// Represents a parsed FSH image entry.
    /// </summary>
    public record FSHImage(
        int Index,
        int Width,
        int Height,
        FSHPixelFormat PixelFormat,
        int DataOffset,
        int DataSize,
        byte[] RawData
    );

    /// <summary>
    /// FSH pixel format types.
    /// </summary>
    public enum FSHPixelFormat
    {
        Unknown,
        RGBA8888,
        RGB565,
        DXT1,
        DXT3,
        DXT5,
        PAL8,
        PAL4
    }

    /// <summary>
    /// Result of FSH parsing.
    /// </summary>
    public record FSHResult(
        bool IsValid,
        string ErrorMessage,
        List<FSHImage> Images
    );

    /// <summary>
    /// Attempts to parse FSH format data.
    /// </summary>
    public static FSHResult Parse(byte[] data)
    {
        if (data.Length < 12)
            return new FSHResult(false, "File too small to be FSH", new List<FSHImage>());

        // Check for FSH magic bytes at various positions
        int fshOffset = FindFSHOffset(data);
        if (fshOffset < 0)
            return new FSHResult(false, "No FSH signature found", new List<FSHImage>());

        // Read header
        using var ms = new MemoryStream(data);
        using var reader = new BinaryReader(ms);

        reader.BaseStream.Position = fshOffset;

        var magic = reader.ReadBytes(3);
        if (magic[0] != 0x46 || magic[1] != 0x53 || magic[2] != 0x48)
            return new FSHResult(false, "Invalid FSH magic", new List<FSHImage>());

        // Try to read version (usually at offset 4)
        int version = 0;
        if (data.Length > fshOffset + 4)
        {
            ms.Position = fshOffset + 4;
            version = reader.ReadInt16();
        }

        var images = new List<FSHImage>();

        // Try different FSH format structures
        // Format A: Header + Image Directory + Data
        // Format B: Header with embedded images
        
        // Common structure: Try to find image data entries
        // FSH files often have multiple mipmaps/variants
        
        // Look for common width/height patterns
        for (int offset = fshOffset + 8; offset < data.Length - 16; offset += 4)
        {
            var img = TryParseImageAtOffset(data, offset);
            if (img != null && img.PixelFormat != FSHPixelFormat.Unknown)
            {
                images.Add(img);
            }
        }

        if (images.Count == 0)
        {
            // Fallback: Treat entire data after header as single image
            // Assume DXT1 or DXT5 which are most common in Madden
            var estimatedFormat = EstimatePixelFormat(data, fshOffset + 16);
            var dataSize = data.Length - (fshOffset + 16);
            if (dataSize > 0)
            {
                images.Add(new FSHImage(
                    0,
                    EstimateDimensions(dataSize, estimatedFormat).width,
                    EstimateDimensions(dataSize, estimatedFormat).height,
                    estimatedFormat,
                    fshOffset + 16,
                    dataSize,
                    data.AsSpan(fshOffset + 16, dataSize).ToArray()
                ));
            }
        }

        return new FSHResult(images.Count > 0, "", images);
    }

    private static int FindFSHOffset(byte[] data)
    {
        // Search for "FSH" in first 4KB
        int searchLimit = Math.Min(4096, data.Length - 3);
        for (int i = 0; i < searchLimit; i++)
        {
            if (data[i] == 0x46 && data[i + 1] == 0x53 && data[i + 2] == 0x48)
                return i;
        }
        return -1;
    }

    private static FSHImage? TryParseImageAtOffset(byte[] data, int offset)
    {
        if (offset + 8 > data.Length) return null;

        // Try to read potential width/height
        // Common widths in Madden: 32, 64, 128, 256, 512
        // Heights are often same or different for non-square
        
        int width = BitConverter.ToInt16(data, offset);
        int height = BitConverter.ToInt16(data, offset + 2);

        // Sanity check: width and height should be reasonable
        if (width < 4 || width > 2048 || height < 4 || height > 2048)
            return null;

        // Check if they're powers of 2 (common in game textures)
        if (!IsPowerOfTwo(width) || !IsPowerOfTwo(height))
            return null;

        int format = data[offset + 4];
        var pixelFormat = (FSHPixelFormat)format;

        int dataOffset = offset + 8;
        int dataSize = Math.Min(data.Length - dataOffset, width * height * 4);

        return new FSHImage(
            0,
            width,
            height,
            pixelFormat,
            dataOffset,
            dataSize,
            data.AsSpan(dataOffset, dataSize).ToArray()
        );
    }

    private static FSHPixelFormat EstimatePixelFormat(byte[] data, int dataStart)
    {
        // Analyze data to guess format
        int dataSize = data.Length - dataStart;
        
        // Most Madden logos use DXT1 or DXT5
        // DXT1: 4 bits per pixel (1/8 byte per pixel)
        // DXT5: 8 bits per pixel (1/4 byte per pixel)
        // RGBA8888: 4 bytes per pixel
        
        // Try to estimate based on typical sizes
        if (dataSize < 4096)
            return FSHPixelFormat.RGBA8888;
        
        return FSHPixelFormat.DXT5;
    }

    private static (int width, int height) EstimateDimensions(int dataSize, FSHPixelFormat format)
    {
        int bytesPerPixel = format switch
        {
            FSHPixelFormat.DXT1 => 1, // 4 bits per pixel, stored in 4x4 blocks
            FSHPixelFormat.DXT3 => 2, // 8 bits per pixel
            FSHPixelFormat.DXT5 => 2, // 8 bits per pixel
            FSHPixelFormat.RGBA8888 => 4,
            _ => 2
        };

        // Assume square texture
        // For DXT, work in 4x4 blocks
        if (format is FSHPixelFormat.DXT1 or FSHPixelFormat.DXT3 or FSHPixelFormat.DXT5)
        {
            int blocks = dataSize / (format == FSHPixelFormat.DXT1 ? 8 : 16);
            int dxtSide = (int)Math.Sqrt(blocks) * 4;
            return (dxtSide, dxtSide);
        }

        int pixels = dataSize / bytesPerPixel;
        int side = (int)Math.Sqrt(pixels);
        return (side, side);
    }

    private static bool IsPowerOfTwo(int n)
    {
        return n > 0 && (n & (n - 1)) == 0;
    }
}
