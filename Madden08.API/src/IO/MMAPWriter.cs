using System.Text;

namespace Madden08.API.IO;

/// <summary>
/// Writes MMAP format files (EA's proprietary mipmapped texture format).
/// </summary>
public static class MMAPWriter
{
    /// <summary>
    /// Creates an MMAP file from quantized image data.
    /// </summary>
    /// <param name="palette">1024 bytes (256 colors * 4 bytes BGRA from quantizer)</param>
    /// <param name="mipmaps">List of mipmap pixel data (indices into palette)</param>
    /// <param name="width">Image width</param>
    /// <param name="height">Image height</param>
    /// <returns>Complete MMAP file as byte array</returns>
    public static byte[] Write(byte[] palette, List<byte[]> mipmaps, int width, int height)
    {
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);

        int mipmapCount = mipmaps.Count;

        // Calculate total pixel data size
        int totalPixelSize = 0;
        foreach (var mip in mipmaps)
        {
            totalPixelSize += mip.Length;
        }

        // MMAP Header starts at offset 0
        // Offset 0x00: Magic "MMAP"
        writer.Write(Encoding.ASCII.GetBytes("MMAP"));

        // Offset 0x04: Version (typically 0x00000002)
        writer.Write(0x00000002);

        // Offset 0x08: Format flags (0x03020100)
        writer.Write(0x03020100);

        // Offset 0x0C: Format type (0x0001 = paletted) as short
        writer.Write((short)0x0001);

        // Offset 0x0E: Mipmap count as short
        writer.Write((short)mipmapCount);

        // Offset 0x10: Unknown (0)
        writer.Write(0);

        // Offset 0x14: Data size (total pixel data)
        writer.Write(totalPixelSize);

        // Offset 0x18: Header size (40 = 0x28, where mipmap descriptors start)
        writer.Write(40);

        // Offset 0x1C: Palette descriptor offset - will be filled in later
        int paletteDescOffsetPosition = (int)output.Position;
        writer.Write(0);  // Placeholder

        // Offset 0x20-0x27: Additional header data (8 bytes, zeros)
        writer.Write(0);
        writer.Write(0);

        // Offset 0x28: Mipmap descriptors start
        // Pixel data starts at offset 96 (0x60) for typical files
        int pixelDataStart = 96;

        int currentOffset = pixelDataStart;
        int mipWidth = width;
        int mipHeight = height;

        for (int i = 0; i < mipmapCount; i++)
        {
            // Width (2 bytes)
            writer.Write((short)mipWidth);
            // Height (2 bytes)
            writer.Write((short)mipHeight);
            // Format (4 bytes) - 0 for indexed
            writer.Write(0);
            // Data size (4 bytes)
            writer.Write(mipmaps[i].Length);
            // Data offset (4 bytes)
            writer.Write(currentOffset);

            currentOffset += mipmaps[i].Length;
            mipWidth = Math.Max(1, mipWidth / 2);
            mipHeight = Math.Max(1, mipHeight / 2);
        }

        // Pad to pixel data start (offset 96)
        while (output.Position < pixelDataStart)
            writer.Write((byte)0);

        // Write pixel data for all mipmaps
        foreach (var mip in mipmaps)
        {
            writer.Write(mip);
        }

        // Palette descriptor offset (points to where we'll write the descriptor)
        int paletteDescOffset = (int)output.Position;

        // Palette descriptor (12 bytes):
        //   +0x00: Unknown/flags (4 bytes)
        //   +0x04: Size (1024 for palette)
        //   +0x08: Actual palette data offset
        writer.Write(0);  // Flags/unknown
        writer.Write(1024);  // Palette size
        int paletteDataOffset = paletteDescOffset + 12;
        writer.Write(paletteDataOffset);

        // Convert palette from BGRA (quantizer output) to RGBA (MMAP format)
        byte[] mmapPalette = new byte[1024];
        for (int i = 0; i < 256; i++)
        {
            int offset = i * 4;
            byte b = palette[offset];      // BGRA: Blue
            byte g = palette[offset + 1];  // BGRA: Green
            byte r = palette[offset + 2];  // BGRA: Red
            byte a = palette[offset + 3];  // BGRA: Alpha

            // MMAP uses RGBA
            mmapPalette[offset] = r;       // RGBA: Red
            mmapPalette[offset + 1] = g;   // RGBA: Green
            mmapPalette[offset + 2] = b;   // RGBA: Blue
            mmapPalette[offset + 3] = a;   // RGBA: Alpha
        }

        // Write palette
        writer.Write(mmapPalette);

        // Go back and fill in the palette descriptor offset in the header
        long endPosition = output.Position;
        output.Seek(paletteDescOffsetPosition, SeekOrigin.Begin);
        writer.Write(paletteDescOffset);
        output.Seek(endPosition, SeekOrigin.Begin);

        return output.ToArray();
    }

    /// <summary>
    /// Legacy method - converts DDS P8 data to MMAP format.
    /// Parses DDS header to extract dimensions and data, then creates MMAP.
    /// </summary>
    public static byte[] ConvertToMMAP(byte[] ddsData)
    {
        // DDS P8 format:
        // Offset 0: "DDS " magic (4 bytes)
        // Offset 4: DDS_HEADER (124 bytes)
        //   - dwSize at offset 4 (value: 124)
        //   - dwHeight at offset 12
        //   - dwWidth at offset 16
        //   - dwMipMapCount at offset 28
        // Offset 128: Palette (1024 bytes)
        // Offset 1152: Pixel data

        if (ddsData.Length < 1152)
            throw new ArgumentException($"DDS data too small: {ddsData.Length} bytes (minimum 1152 for header + palette)");

        // Verify DDS magic
        string magic = Encoding.ASCII.GetString(ddsData, 0, 4);
        if (magic != "DDS ")
            throw new ArgumentException($"Invalid DDS magic: '{magic}'");

        // Read dimensions from DDS header
        int height = BitConverter.ToInt32(ddsData, 12);
        int width = BitConverter.ToInt32(ddsData, 16);
        int mipmapCount = BitConverter.ToInt32(ddsData, 28);

        if (mipmapCount == 0) mipmapCount = 1;

        // Extract palette (at offset 128, 1024 bytes)
        byte[] palette = new byte[1024];
        Array.Copy(ddsData, 128, palette, 0, 1024);

        // Extract pixel data (starts at offset 1152)
        int pixelDataStart = 1152;

        // Build mipmap list
        var mipmaps = new List<byte[]>();
        int offset = pixelDataStart;
        int mipWidth = width;
        int mipHeight = height;

        for (int i = 0; i < mipmapCount && offset < ddsData.Length; i++)
        {
            int mipSize = mipWidth * mipHeight;
            if (offset + mipSize > ddsData.Length)
            {
                // Not enough data for this mipmap, stop
                break;
            }

            byte[] mipData = new byte[mipSize];
            Array.Copy(ddsData, offset, mipData, 0, mipSize);
            mipmaps.Add(mipData);

            offset += mipSize;
            mipWidth = Math.Max(1, mipWidth / 2);
            mipHeight = Math.Max(1, mipHeight / 2);
        }

        if (mipmaps.Count == 0)
            throw new ArgumentException("No mipmap data could be extracted from DDS");

        return Write(palette, mipmaps, width, height);
    }
}
