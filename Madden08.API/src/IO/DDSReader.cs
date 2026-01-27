using System.Text;

namespace Madden08.API.IO;

/// <summary>
/// Parses DDS (DirectDraw Surface) format files.
/// </summary>
public class DDSReader
{
    /// <summary>
    /// Represents a parsed DDS image.
    /// </summary>
    public record DDSImage(
        int Width,
        int Height,
        DDSPixelFormat PixelFormat,
        int MipmapCount,
        int DataOffset,
        int DataSize,
        byte[] RawData,
        byte[]? Palette = null,
        bool HasAlpha = false
    );

    /// <summary>
    /// DDS pixel format flags.
    /// </summary>
    [Flags]
    public enum DDSPixelFormatFlags : uint
    {
        DDPF_ALPHAPIXELS = 0x00000001,
        DDPF_ALPHA = 0x00000002,
        DDPF_FOURCC = 0x00000004,
        DDPF_RGB = 0x00000008, 
        DDPF_PALETTEINDEXED8 = 0x00000020, 
        DDPF_RGB_STANDARD = 0x00000040,
        DDPF_LUMINANCE = 0x00020000
    }

    /// <summary>
    /// Known DDS pixel formats (FourCC codes).
    /// </summary>
    public enum DDSPixelFormat
    {
        Unknown,
        DXT1,
        DXT3,
        DXT5,
        ARGB8888,
        RGB888,
        RGB565,
        A8R8G8B8,
        X8R8G8B8,
        P8 // Paletted 8-bit
    }

    /// <summary>
    /// DDS header structure (124 bytes).
    /// </summary>
    private struct DDSHeader
    {
        public uint Size;           // Should be 124
        public uint Flags;
        public uint Height;
        public uint Width;
        public uint PitchOrLinearSize;
        public uint Depth;
        public uint MipmapCount;
        // Reserved1 [11]
        public uint Reserved1_0;
        public uint Reserved1_1;
        public uint Reserved1_2;
        public uint Reserved1_3;
        public uint Reserved1_4;
        public uint Reserved1_5;
        public uint Reserved1_6;
        public uint Reserved1_7;
        public uint Reserved1_8;
        public uint Reserved1_9;
        public uint Reserved1_10;
        
        // Pixel Format Structure (32 bytes)
        public uint PFSize; // Struct size (32)
        public DDSPixelFormatFlags PFFlags;
        public uint FourCC;
        public uint RGBBitCount;
        public uint RBitMask;
        public uint GBitMask;
        public uint BBitMask;
        public uint ABitMask;
        
        public uint Caps;
        public uint Caps2;
        public uint Caps3;
        public uint Caps4;
        public uint Reserved2;
    }

    /// <summary>
    /// Result of DDS parsing.
    /// </summary>
    public record DDSResult(
        bool IsValid,
        string ErrorMessage,
        DDSImage? Image
    );

    /// <summary>
    /// Attempts to parse DDS format data.
    /// </summary>
    public static DDSResult Parse(byte[] data)
    {
        if (data.Length < 128) 
        {
            Console.WriteLine($"[DDSReader] Fail: Data length {data.Length} < 128");
            return new DDSResult(false, "File too small to be DDS", null);
        }

        // Check for DDS magic
        var magic = Encoding.ASCII.GetString(data, 0, 4);
        if (magic != "DDS ")
        {
            Console.WriteLine($"[DDSReader] Fail: Magic mismatch '{magic}'");
            return new DDSResult(false, "Invalid DDS magic", null);
        }

        // Parse header
        var header = ParseHeader(data, 4);
        if (header == null)
        {
            Console.WriteLine($"[DDSReader] Fail: Header parse failed (Size mismatch or read error)");
            return new DDSResult(false, "Invalid DDS header", null);
        }

        // Parse pixel format
        var pixelFormat = ParsePixelFormat(header.Value);

        // Calculate data offset (after magic + header)
        int headerSize = 4 + 124;
        int dataOffset = headerSize;
        byte[]? palette = null;

        // If P8, read palette (256 * 4 bytes = 1024 bytes)
        if (pixelFormat == DDSPixelFormat.P8)
        {
            if (data.Length < headerSize + 1024)
                return new DDSResult(false, "File too small for P8 palette", null);
            
            palette = new byte[1024];
            Array.Copy(data, headerSize, palette, 0, 1024);
            dataOffset += 1024;
        }

        int dataSize = data.Length - dataOffset;
        if (dataSize < 0) dataSize = 0;

        var imageData = new DDSImage(
            (int)header.Value.Width,
            (int)header.Value.Height,
            pixelFormat,
            (int)header.Value.MipmapCount,
            dataOffset,
            dataSize,
            data.AsSpan(dataOffset, dataSize).ToArray(),
            palette,
            (header.Value.PFFlags & DDSPixelFormatFlags.DDPF_ALPHAPIXELS) != 0
        );

        return new DDSResult(true, "", imageData);
    }

    private static DDSHeader? ParseHeader(byte[] data, int offset)
    {
        if (data.Length < offset + 124)
            return null;

        using var ms = new MemoryStream(data, offset, 124);
        using var reader = new BinaryReader(ms);

        var header = new DDSHeader
        {
            Size = reader.ReadUInt32()
        };

        if (header.Size != 124)
            return null; // Invalid header size

        header.Flags = reader.ReadUInt32();
        header.Height = reader.ReadUInt32();
        header.Width = reader.ReadUInt32();
        header.PitchOrLinearSize = reader.ReadUInt32();
        header.Depth = reader.ReadUInt32();
        header.MipmapCount = reader.ReadUInt32();

        // Skip reserved1
        header.Reserved1_0 = reader.ReadUInt32();
        header.Reserved1_1 = reader.ReadUInt32();
        header.Reserved1_2 = reader.ReadUInt32();
        header.Reserved1_3 = reader.ReadUInt32();
        header.Reserved1_4 = reader.ReadUInt32();
        header.Reserved1_5 = reader.ReadUInt32();
        header.Reserved1_6 = reader.ReadUInt32();
        header.Reserved1_7 = reader.ReadUInt32();
        header.Reserved1_8 = reader.ReadUInt32();
        header.Reserved1_9 = reader.ReadUInt32();
        header.Reserved1_10 = reader.ReadUInt32();

        // Parse pixel format section (32 bytes)
        header.PFSize = reader.ReadUInt32(); // Read the structure size (correction from previous bug)
        header.PFFlags = (DDSPixelFormatFlags)reader.ReadUInt32();
        header.FourCC = reader.ReadUInt32();
        header.RGBBitCount = reader.ReadUInt32();
        header.RBitMask = reader.ReadUInt32();
        header.GBitMask = reader.ReadUInt32();
        header.BBitMask = reader.ReadUInt32();
        header.ABitMask = reader.ReadUInt32();

        // Rest of header
        header.Caps = reader.ReadUInt32();
        header.Caps2 = reader.ReadUInt32();
        header.Caps3 = reader.ReadUInt32();
        header.Caps4 = reader.ReadUInt32();
        header.Reserved2 = reader.ReadUInt32();

        return header;
    }

    private static DDSPixelFormat ParsePixelFormat(DDSHeader header)
    {
        // Check for DXT formats via FourCC
        if ((header.PFFlags & DDSPixelFormatFlags.DDPF_FOURCC) != 0)
        {
            var fourCC = new string(new[]
            {
                (char)(header.FourCC & 0xFF),
                (char)((header.FourCC >> 8) & 0xFF),
                (char)((header.FourCC >> 16) & 0xFF),
                (char)((header.FourCC >> 24) & 0xFF)
            });

            return fourCC switch
            {
                "DXT1" => DDSPixelFormat.DXT1,
                "DXT3" => DDSPixelFormat.DXT3,
                "DXT5" => DDSPixelFormat.DXT5,
                _ => DDSPixelFormat.Unknown
            };
        }

        // Check for Paletted 8-bit
        // Some P8 DDS files use flag 0x20
        bool hasP8Flag = (header.PFFlags & DDSPixelFormatFlags.DDPF_PALETTEINDEXED8) != 0;
        if (hasP8Flag && header.RGBBitCount == 8)
        {
            return DDSPixelFormat.P8;
        }

        // Check for uncompressed RGB (0x40 or 0x8 or just count=32/24/16)
        bool hasRGB = (header.PFFlags & (DDSPixelFormatFlags.DDPF_RGB | DDSPixelFormatFlags.DDPF_RGB_STANDARD)) != 0;
        
        // Also check if it's 8-bit uncompressed which implies paletted in old DDS
        if (header.RGBBitCount == 8 && header.RBitMask == 0) // No bitmasks usually means palette index
        {
             return DDSPixelFormat.P8;
        }

        if (hasRGB || header.RGBBitCount > 8)
        {
            return header.RGBBitCount switch
            {
                32 when header.ABitMask == 0xFF000000 => DDSPixelFormat.ARGB8888,
                32 when header.ABitMask == 0x00000000 => DDSPixelFormat.X8R8G8B8,
                24 => DDSPixelFormat.RGB888,
                16 => DDSPixelFormat.RGB565,
                _ => DDSPixelFormat.Unknown
            };
        }

        return DDSPixelFormat.Unknown;
    }
}
