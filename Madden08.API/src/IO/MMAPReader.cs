using System.Text;

namespace Madden08.API.IO;

/// <summary>
/// Parses Madden MMAP (MipMap) containers.
/// </summary>
public class MMAPReader
{
    public class MMAPResult
    {
        public bool IsValid { get; set; }
        public byte[] PixelData { get; set; } = Array.Empty<byte>();
        public byte[] Palette { get; set; } = Array.Empty<byte>();
        public int Width { get; set; }
        public int Height { get; set; }
        public string ErrorMessage { get; set; } = "";
        public bool HasAlpha { get; set; }
    }

    public static MMAPResult Parse(byte[] data)
    {
        if (data.Length < 32)
            return new MMAPResult { IsValid = false, ErrorMessage = "Data too small for MMAP header" };

        var magic = Encoding.ASCII.GetString(data, 0, 4);
        if (magic != "MMAP")
            return new MMAPResult { IsValid = false, ErrorMessage = $"Invalid MMAP magic: {magic}" };

        using var ms = new MemoryStream(data);
        using var reader = new BinaryReader(ms);

        // Read mipmap descriptor at offset 40 to get actual pixel data offset
        // Structure: width(2), height(2), format(4), size(4), dataOffset(4)
        reader.BaseStream.Seek(40, SeekOrigin.Begin);
        int width = reader.ReadUInt16();
        int height = reader.ReadUInt16();
        int format = reader.ReadInt32();
        int pixelSize = reader.ReadInt32();
        int pixelDataOffset = reader.ReadInt32(); // Actual pixel data offset (e.g. 96)

        // Sanity checks
        if (pixelDataOffset < 0 || pixelDataOffset > data.Length) pixelDataOffset = 96; // Fallback
        if (width <= 0 || width > 2048) width = 256;
        if (height <= 0 || height > 2048) height = 256;

        // The palette location is specified in a descriptor structure.
        // At byte 28 of the MMAP header, there's an offset to a palette descriptor.
        // That descriptor contains the actual palette data offset.
        reader.BaseStream.Seek(28, SeekOrigin.Begin);
        int paletteDescriptorOffset = reader.ReadInt32();

        int paletteOffset;
        if (paletteDescriptorOffset > 0 && paletteDescriptorOffset + 12 <= data.Length)
        {
            // Read the actual palette offset from the descriptor
            // Descriptor structure: unknown(4), size(4), dataOffset(4)
            reader.BaseStream.Seek(paletteDescriptorOffset + 8, SeekOrigin.Begin);
            paletteOffset = reader.ReadInt32();
        }
        else
        {
            // Fallback to file end - 1024 if descriptor is invalid
            paletteOffset = data.Length - 1024;
        }

        if (paletteOffset < pixelDataOffset || paletteOffset + 1024 > data.Length)
        {
             return new MMAPResult { IsValid = false, ErrorMessage = $"Invalid palette location: {paletteOffset}" };
        }

        byte[] palette = new byte[1024];
        Array.Copy(data, paletteOffset, palette, 0, 1024);

        // NOTE: Removed palette shift heuristic - it was causing color corruption
        // The palette should be used as-is from the file

        return new MMAPResult
        {
            IsValid = true,
            Width = width,
            Height = height,
            PixelData = data.Skip(pixelDataOffset).Take(width * height).ToArray(),
            Palette = palette,
            HasAlpha = true  // Preserve alpha for gradient/shine effects
        };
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
    /// Converts MMAP data to standard DDS format.
    /// </summary>
    public static byte[]? ConvertToDDS(byte[] data)
    {
        if (data.Length < 64)
            return null;

        var magic = Encoding.ASCII.GetString(data, 0, 4);
        if (magic != "MMAP")
            return null;

        using var ms = new MemoryStream(data);
        using var reader = new BinaryReader(ms);

        // Read MMAP header info
        // Offset 12-13: format type (01 = paletted)
        // Offset 14-15: mipmap count (03 = 3 mipmaps)
        reader.BaseStream.Seek(12, SeekOrigin.Begin);
        int formatType = reader.ReadUInt16();
        int mipmapCount = reader.ReadUInt16();

        // Read mipmap descriptor at offset 40
        reader.BaseStream.Seek(40, SeekOrigin.Begin);
        int width = reader.ReadUInt16();
        int height = reader.ReadUInt16();
        int format = reader.ReadInt32();
        int pixelSize = reader.ReadInt32();
        int pixelDataOffset = reader.ReadInt32(); // e.g., 96

        // Sanity checks
        if (width <= 0 || width > 4096) width = 256;
        if (height <= 0 || height > 4096) height = 256;
        if (mipmapCount <= 0 || mipmapCount > 16) mipmapCount = 3;
        if (pixelDataOffset < 40 || pixelDataOffset > data.Length) pixelDataOffset = 96;

        // The palette location is specified in a descriptor structure.
        // At byte 28 of the MMAP header, there's an offset to a palette descriptor.
        // That descriptor contains the actual palette data offset.
        reader.BaseStream.Seek(28, SeekOrigin.Begin);
        int paletteDescriptorOffset = reader.ReadInt32();

        int paletteOffset;
        if (paletteDescriptorOffset > 0 && paletteDescriptorOffset + 12 <= data.Length)
        {
            // Read the actual palette offset from the descriptor
            // Descriptor structure: unknown(4), size(4), dataOffset(4)
            reader.BaseStream.Seek(paletteDescriptorOffset + 8, SeekOrigin.Begin);
            paletteOffset = reader.ReadInt32();
        }
        else
        {
            // Fallback to file end - 1024 if descriptor is invalid
            paletteOffset = data.Length - 1024;
        }

        if (paletteOffset < pixelDataOffset || paletteOffset + 1024 > data.Length) return null;

        // Calculate total pixel data size for the given mipmaps
        int totalPixelDataSize = CalculateTotalPixelSize(width, height, mipmapCount);

        // Read palette (1024 bytes) and convert from RGBA to BGRA
        // MMAP stores palette as RGBA, but DDS P8 expects BGRA (Windows RGBQUAD format)
        byte[] palette = new byte[1024];
        Array.Copy(data, paletteOffset, palette, 0, 1024);

        // Swap R and B channels for each palette entry
        for (int i = 0; i < 256; i++)
        {
            int offset = i * 4;
            byte r = palette[offset];     // MMAP: R
            byte b = palette[offset + 2]; // MMAP: B
            palette[offset] = b;          // DDS: B
            palette[offset + 2] = r;      // DDS: R
        }

        // Read pixel data (from pixelDataOffset to paletteOffset)
        int availablePixelData = paletteOffset - pixelDataOffset;
        if (availablePixelData < 0) availablePixelData = 0;
        byte[] pixelData = new byte[Math.Min(availablePixelData, totalPixelDataSize)];
        if (pixelDataOffset + pixelData.Length <= data.Length)
            Array.Copy(data, pixelDataOffset, pixelData, 0, pixelData.Length);

        // Build DDS file
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);

        // DDS Magic
        writer.Write(Encoding.ASCII.GetBytes("DDS "));

        // DDS Header (124 bytes)
        writer.Write(124);                         // Size
        uint flags = 0x00081007;                   // DDSD_CAPS | DDSD_HEIGHT | DDSD_WIDTH | DDSD_PIXELFORMAT | DDSD_MIPMAPCOUNT
        writer.Write(flags);                       // Flags
        writer.Write(height);                      // Height
        writer.Write(width);                       // Width
        writer.Write(width * height);              // LinearSize (main image pixel count for P8)
        writer.Write(0);                           // Depth
        writer.Write(mipmapCount);                 // MipmapCount

        // Reserved1 (11 DWORDs = 44 bytes)
        for (int i = 0; i < 11; i++)
            writer.Write(0);

        // Pixel Format (32 bytes)
        writer.Write(32);                          // PF Size
        writer.Write(0x00000020);                  // PF Flags (DDPF_PALETTEINDEXED8)
        writer.Write(0);                           // FourCC (none for P8)
        writer.Write(8);                           // RGBBitCount
        writer.Write(0);                           // RBitMask
        writer.Write(0);                           // GBitMask
        writer.Write(0);                           // BBitMask
        writer.Write(0);                           // ABitMask

        // Caps (16 bytes)
        uint caps = 0x00401008;                    // DDSCAPS_COMPLEX | DDSCAPS_TEXTURE | DDSCAPS_MIPMAP
        writer.Write(caps);                        // Caps1
        writer.Write(0);                           // Caps2
        writer.Write(0);                           // Caps3
        writer.Write(0);                           // Caps4
        writer.Write(0);                           // Reserved2

        // Palette (256 * 4 = 1024 bytes)
        writer.Write(palette);

        // Pixel data
        writer.Write(pixelData);

        return output.ToArray();
    }

    private static int CalculateMipmapCount(int width, int height)
    {
        int count = 1;
        int w = width, h = height;
        while (w > 1 || h > 1)
        {
            w = Math.Max(1, w / 2);
            h = Math.Max(1, h / 2);
            count++;
        }
        return count;
    }

    private static int CalculateTotalPixelSize(int width, int height, int mipmapCount)
    {
        int total = 0;
        int w = width, h = height;
        for (int i = 0; i < mipmapCount; i++)
        {
            total += w * h;
            w = Math.Max(1, w / 2);
            h = Math.Max(1, h / 2);
        }
        return total;
    }
}
