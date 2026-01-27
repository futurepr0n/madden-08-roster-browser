using System.Text;

namespace Madden08.API.IO;

/// <summary>
/// Writes DDS files in P8 (paletted) format.
/// </summary>
public static class DDSWriter
{
    /// <summary>
    /// Creates a DDS file in P8 paletted format.
    /// </summary>
    /// <param name="palette">1024 bytes (256 colors * 4 bytes BGRA)</param>
    /// <param name="mipmaps">List of mipmap levels (pixel indices)</param>
    /// <param name="width">Image width</param>
    /// <param name="height">Image height</param>
    /// <returns>Complete DDS file as byte array</returns>
    public static byte[] WriteDDSP8(byte[] palette, List<byte[]> mipmaps, int width, int height)
    {
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);

        // DDS Magic
        writer.Write(Encoding.ASCII.GetBytes("DDS "));

        // DDS_HEADER (124 bytes)
        writer.Write(124);  // dwSize
        writer.Write(0x000A1007);  // dwFlags: CAPS | HEIGHT | WIDTH | PIXELFORMAT | MIPMAPCOUNT | LINEARSIZE
        writer.Write(height);  // dwHeight
        writer.Write(width);   // dwWidth

        // Calculate pitch/linear size for paletted format (1 byte per pixel)
        int pitchOrLinearSize = width * height;
        writer.Write(pitchOrLinearSize);  // dwPitchOrLinearSize

        writer.Write(0);  // dwDepth
        writer.Write(mipmaps.Count);  // dwMipMapCount

        // dwReserved1[11]
        for (int i = 0; i < 11; i++)
            writer.Write(0);

        // DDS_PIXELFORMAT (32 bytes)
        writer.Write(32);  // dwSize
        writer.Write(0x00000020);  // dwFlags: DDPF_PALETTEINDEXED8
        writer.Write(0);  // dwFourCC
        writer.Write(8);  // dwRGBBitCount (8 bits per pixel for P8)
        writer.Write(0);  // dwRBitMask
        writer.Write(0);  // dwGBitMask
        writer.Write(0);  // dwBBitMask
        writer.Write(0);  // dwABitMask

        // Back to DDS_HEADER
        writer.Write(0x00401008);  // dwCaps: TEXTURE | MIPMAP | COMPLEX
        writer.Write(0);  // dwCaps2
        writer.Write(0);  // dwCaps3
        writer.Write(0);  // dwCaps4
        writer.Write(0);  // dwReserved2

        // Write palette (1024 bytes)
        writer.Write(palette);

        // Write mipmap data
        foreach (var mipmap in mipmaps)
        {
            writer.Write(mipmap);
        }

        return ms.ToArray();
    }
}
