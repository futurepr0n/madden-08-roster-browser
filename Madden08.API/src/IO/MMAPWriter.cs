using System.Text;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace Madden08.API.IO;

/// <summary>
/// Specifies the byte order of a 256-color palette (1024 bytes).
/// </summary>
public enum PaletteFormat
{
    /// <summary>BGRA order — output of ImageQuantizer.</summary>
    BGRA,
    /// <summary>RGBA order — from browser/frontend or MMAP on-disk format.</summary>
    RGBA
}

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

        // Pixel data starts at offset 0x40 (64) to match original EA MMAP layout
        // Header(0x28=40) + 1 descriptor(14) + padding(10) = 64
        int pixelDataStart = 0x28 + (mipmapCount * 14);
        // Round up to next 16-byte boundary (matching EA alignment)
        pixelDataStart = ((pixelDataStart + 15) / 16) * 16;

        // Palette descriptor comes after pixel data
        int paletteDescOffset = pixelDataStart + totalPixelSize;
        // Palette data comes after descriptor (12 bytes)
        int paletteDataOffset = paletteDescOffset + 12;
        // Total data size = pixels + palette descriptor(12) + palette(1024) + padding(16-byte aligned)
        int dataSize = totalPixelSize + 12 + 1024;
        // Add padding to match original structure (round up to 16)
        int totalSize = paletteDataOffset + 1024;
        int paddedDataSize = ((dataSize + 15) / 16) * 16;

        // === MMAP Header (0x00 - 0x27, 40 bytes) ===

        // 0x00: Magic "MMAP"
        writer.Write(Encoding.ASCII.GetBytes("MMAP"));

        // 0x04: Version
        writer.Write(0x00000002);

        // 0x08: Format flags (matches original: 00 01 02 03)
        writer.Write(0x03020100);

        // 0x0C: Format type (0x0001 = paletted)
        writer.Write((short)0x0001);

        // 0x0E: Mipmap count
        writer.Write((short)mipmapCount);

        // 0x10: Unknown field (0x01 in originals)
        writer.Write(0x00000001);

        // 0x14: Data size (total payload including palette descriptor + palette)
        writer.Write(paddedDataSize);

        // 0x18: Header size (40 = 0x28)
        writer.Write(40);

        // 0x1C: Palette descriptor offset
        writer.Write(paletteDescOffset);

        // 0x20: Total file size (or secondary data size reference)
        writer.Write(totalSize);

        // 0x24: Padding
        writer.Write(0);

        // === Mipmap descriptors at 0x28 ===
        int currentOffset = pixelDataStart;
        int mipWidth = width;
        int mipHeight = height;

        for (int i = 0; i < mipmapCount; i++)
        {
            writer.Write((short)mipWidth);
            writer.Write((short)mipHeight);
            // Format: 9 = P8 (8bpp paletted), matching original EA format
            writer.Write(9);
            writer.Write(mipmaps[i].Length);
            writer.Write(currentOffset);

            currentOffset += mipmaps[i].Length;
            mipWidth = Math.Max(1, mipWidth / 2);
            mipHeight = Math.Max(1, mipHeight / 2);
        }

        // Pad to pixel data start
        while (output.Position < pixelDataStart)
            writer.Write((byte)0);

        // === Pixel data ===
        foreach (var mip in mipmaps)
        {
            writer.Write(mip);
        }

        // === Palette descriptor (12 bytes) ===
        writer.Write(0);     // Flags/unknown
        writer.Write(1024);  // Palette size
        writer.Write(paletteDataOffset);  // Palette data offset

        // === Palette data (1024 bytes, BGRA to RGBA conversion) ===
        byte[] mmapPalette = new byte[1024];
        for (int i = 0; i < 256; i++)
        {
            int offset = i * 4;
            byte b = palette[offset];      // BGRA: Blue
            byte g = palette[offset + 1];  // BGRA: Green
            byte r = palette[offset + 2];  // BGRA: Red
            byte a = palette[offset + 3];  // BGRA: Alpha

            mmapPalette[offset] = r;       // RGBA: Red
            mmapPalette[offset + 1] = g;   // RGBA: Green
            mmapPalette[offset + 2] = b;   // RGBA: Blue
            mmapPalette[offset + 3] = a;   // RGBA: Alpha
        }
        writer.Write(mmapPalette);

        // Pad to 16-byte alignment at the end (matching originals)
        while (output.Position % 16 != 0)
            writer.Write((byte)0);

        return output.ToArray();
    }

    /// <summary>
    /// Creates an MMAP file by using an original MMAP entry as a template.
    /// Preserves ALL header bytes exactly, only replacing pixel data and palette.
    /// This is the safest approach for game compatibility since the game is
    /// sensitive to exact header layout.
    /// </summary>
    /// <param name="originalMmapData">Raw bytes of the original MMAP entry from the TERF archive</param>
    /// <param name="palette">1024 bytes (256 colors * 4 bytes BGRA from quantizer)</param>
    /// <param name="pixels">Pixel indices (width * height bytes for main mipmap)</param>
    /// <returns>Modified MMAP data with new pixel/palette spliced in, or null if template is incompatible</returns>
    public static byte[]? WriteFromTemplate(byte[] originalMmapData, byte[] palette, byte[] pixels)
    {
        if (originalMmapData.Length < 0x38) // Need at least header + 1 mipmap descriptor
            return null;

        // Verify MMAP magic
        if (originalMmapData[0] != (byte)'M' || originalMmapData[1] != (byte)'M' ||
            originalMmapData[2] != (byte)'A' || originalMmapData[3] != (byte)'P')
            return null;

        // Read mipmap descriptor at offset 0x28
        int width = BitConverter.ToUInt16(originalMmapData, 0x28);
        int height = BitConverter.ToUInt16(originalMmapData, 0x2A);
        int pixelSize = BitConverter.ToInt32(originalMmapData, 0x30);
        int pixelDataOffset = BitConverter.ToInt32(originalMmapData, 0x34);

        Console.WriteLine($"[MMAPWriter] Template: {width}x{height}, pixelSize={pixelSize}, pixelOffset=0x{pixelDataOffset:X}");

        // Verify our pixel data matches expected size
        if (pixels.Length != pixelSize)
        {
            Console.WriteLine($"[MMAPWriter] Template pixel size mismatch: expected {pixelSize}, got {pixels.Length}");
            return null;
        }

        // Verify pixel data offset is sane
        if (pixelDataOffset < 0x28 || pixelDataOffset + pixelSize > originalMmapData.Length)
        {
            Console.WriteLine($"[MMAPWriter] Template pixel data offset out of bounds");
            return null;
        }

        // Read palette descriptor offset from header at 0x1C
        int paletteDescOffset = BitConverter.ToInt32(originalMmapData, 0x1C);
        if (paletteDescOffset <= 0 || paletteDescOffset + 12 > originalMmapData.Length)
        {
            Console.WriteLine($"[MMAPWriter] Template palette descriptor offset invalid: 0x{paletteDescOffset:X}");
            return null;
        }

        // Read palette data offset from descriptor (descriptor + 8)
        int paletteDataOffset = BitConverter.ToInt32(originalMmapData, paletteDescOffset + 8);
        if (paletteDataOffset <= 0 || paletteDataOffset + 1024 > originalMmapData.Length)
        {
            Console.WriteLine($"[MMAPWriter] Template palette data offset invalid: 0x{paletteDataOffset:X}");
            return null;
        }

        Console.WriteLine($"[MMAPWriter] Template: paletteDescOffset=0x{paletteDescOffset:X}, paletteDataOffset=0x{paletteDataOffset:X}");

        // Make a copy of the original data — preserves ALL header bytes
        byte[] result = new byte[originalMmapData.Length];
        Array.Copy(originalMmapData, result, originalMmapData.Length);

        // Splice in new pixel data at the exact offset
        Array.Copy(pixels, 0, result, pixelDataOffset, pixels.Length);

        // Convert palette from BGRA (quantizer output) to RGBA (MMAP format) and splice in
        for (int i = 0; i < 256; i++)
        {
            int offset = i * 4;
            byte b = palette[offset];      // BGRA: Blue
            byte g = palette[offset + 1];  // BGRA: Green
            byte r = palette[offset + 2];  // BGRA: Red
            byte a = palette[offset + 3];  // BGRA: Alpha

            result[paletteDataOffset + offset] = r;       // RGBA: Red
            result[paletteDataOffset + offset + 1] = g;   // RGBA: Green
            result[paletteDataOffset + offset + 2] = b;   // RGBA: Blue
            result[paletteDataOffset + offset + 3] = a;   // RGBA: Alpha
        }

        Console.WriteLine($"[MMAPWriter] Template splice complete: {result.Length} bytes (same as original)");
        return result;
    }

    /// <summary>
    /// High-level helper: quantizes an RGBA image and writes MMAP data using the original
    /// TERF entry as a template (preserving exact header bytes). Falls back to Write() if
    /// the template is unavailable or incompatible.
    /// </summary>
    /// <param name="originalEntryData">Raw bytes of the original MMAP entry from the TERF archive (may be non-MMAP).</param>
    /// <param name="image">The replacement image (will be resized if dimensions don't match template).</param>
    /// <param name="mipmapLevelsFallback">Mipmap count to use when falling back to Write().</param>
    /// <returns>Tuple of (mmapBytes, usedTemplate).</returns>
    public static (byte[] MmapData, bool UsedTemplate) WriteWithTemplateFallback(
        byte[] originalEntryData, Image<Rgba32> image, int mipmapLevelsFallback)
    {
        bool hasTemplate = originalEntryData.Length >= 0x38
            && originalEntryData[0] == (byte)'M' && originalEntryData[1] == (byte)'M'
            && originalEntryData[2] == (byte)'A' && originalEntryData[3] == (byte)'P';

        if (hasTemplate)
        {
            // Read template dimensions
            int templateWidth = BitConverter.ToUInt16(originalEntryData, 0x28);
            int templateHeight = BitConverter.ToUInt16(originalEntryData, 0x2A);

            // Resize image to match template if needed
            if (image.Width != templateWidth || image.Height != templateHeight)
            {
                Console.WriteLine($"[MMAPWriter] Resizing {image.Width}x{image.Height} → {templateWidth}x{templateHeight} to match template");
                image.Mutate(x => x.Resize(templateWidth, templateHeight));
            }

            // Quantize
            var quantResult = ImageQuantizer.Quantize(image, 256);
            if (quantResult.Success)
            {
                var spliced = WriteFromTemplate(originalEntryData, quantResult.Palette, quantResult.Pixels);
                if (spliced != null)
                {
                    Console.WriteLine($"[MMAPWriter] Template splice: {spliced.Length} bytes");
                    return (spliced, true);
                }
            }

            Console.WriteLine("[MMAPWriter] Template splice failed, falling back to Write()");

            // Re-quantize in case the first attempt mutated state
            var fallbackQuant = ImageQuantizer.Quantize(image, 256);
            if (!fallbackQuant.Success)
                throw new InvalidOperationException($"Quantization failed: {fallbackQuant.ErrorMessage}");

            var mipmaps = MipmapGenerator.GenerateIndexedMipmaps(
                fallbackQuant.Pixels, fallbackQuant.Palette,
                fallbackQuant.Width, fallbackQuant.Height, mipmapLevelsFallback);

            return (Write(fallbackQuant.Palette, mipmaps, fallbackQuant.Width, fallbackQuant.Height), false);
        }

        // No MMAP template at all — build from scratch
        var q = ImageQuantizer.Quantize(image, 256);
        if (!q.Success)
            throw new InvalidOperationException($"Quantization failed: {q.ErrorMessage}");

        var mips = MipmapGenerator.GenerateIndexedMipmaps(
            q.Pixels, q.Palette, q.Width, q.Height, mipmapLevelsFallback);

        return (Write(q.Palette, mips, q.Width, q.Height), false);
    }

    /// <summary>
    /// Template-based write for pre-quantized indexed data (e.g. from Art Shop).
    /// The caller already has palette + pixel indices; this method splices them into
    /// the original entry, handling palette format conversion if needed.
    /// Falls back to Write() on dimension mismatch.
    /// </summary>
    /// <param name="originalEntryData">Raw bytes of the original MMAP entry.</param>
    /// <param name="palette">1024-byte palette in the format specified by <paramref name="paletteFormat"/>.</param>
    /// <param name="pixels">Pixel indices (width * height bytes).</param>
    /// <param name="width">Image width.</param>
    /// <param name="height">Image height.</param>
    /// <param name="paletteFormat">Byte order of the incoming palette.</param>
    /// <param name="mipmapLevelsFallback">Mipmap count for fallback path.</param>
    /// <returns>Tuple of (mmapBytes, usedTemplate).</returns>
    public static (byte[] MmapData, bool UsedTemplate) WriteFromTemplateWithIndexedData(
        byte[] originalEntryData, byte[] palette, byte[] pixels,
        int width, int height, PaletteFormat paletteFormat, int mipmapLevelsFallback)
    {
        // Convert palette to BGRA (what WriteFromTemplate expects) if needed
        byte[] bgraPalette;
        if (paletteFormat == PaletteFormat.RGBA)
        {
            bgraPalette = new byte[1024];
            for (int i = 0; i < 256; i++)
            {
                int off = i * 4;
                bgraPalette[off] = palette[off + 2];     // B ← RGBA[2]
                bgraPalette[off + 1] = palette[off + 1]; // G
                bgraPalette[off + 2] = palette[off];     // R ← RGBA[0]
                bgraPalette[off + 3] = palette[off + 3]; // A
            }
        }
        else
        {
            bgraPalette = palette;
        }

        bool hasTemplate = originalEntryData.Length >= 0x38
            && originalEntryData[0] == (byte)'M' && originalEntryData[1] == (byte)'M'
            && originalEntryData[2] == (byte)'A' && originalEntryData[3] == (byte)'P';

        if (hasTemplate)
        {
            // Check dimension match — can't resize pre-quantized data
            int templateWidth = BitConverter.ToUInt16(originalEntryData, 0x28);
            int templateHeight = BitConverter.ToUInt16(originalEntryData, 0x2A);

            if (width == templateWidth && height == templateHeight)
            {
                var spliced = WriteFromTemplate(originalEntryData, bgraPalette, pixels);
                if (spliced != null)
                {
                    Console.WriteLine($"[MMAPWriter] Template splice (indexed): {spliced.Length} bytes");
                    return (spliced, true);
                }
            }
            else
            {
                Console.WriteLine($"[MMAPWriter] Indexed dimension mismatch ({width}x{height} vs {templateWidth}x{templateHeight}), falling back");
            }
        }

        // Fallback: build from scratch
        var mipmaps = MipmapGenerator.GenerateIndexedMipmaps(
            pixels, bgraPalette, width, height, mipmapLevelsFallback);
        return (Write(bgraPalette, mipmaps, width, height), false);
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
