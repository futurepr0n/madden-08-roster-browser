# Madden 08 Image Replacement Strategy

## Executive Summary

This document outlines a comprehensive plan for implementing image replacement functionality in Madden 08 .dat files. Based on our reverse-engineering work, we have **approximately 70% of the required capabilities** already implemented. The remaining work involves implementing the reverse operations (writing instead of reading).

---

## Table of Contents

1. [Current Capabilities](#current-capabilities)
2. [Missing Capabilities](#missing-capabilities)
3. [Implementation Phases](#implementation-phases)
4. [Technical Challenges](#technical-challenges)
5. [File-by-File Implementation Guide](#file-by-file-implementation-guide)
6. [Testing Strategy](#testing-strategy)
7. [Risk Assessment](#risk-assessment)

---

## Current Capabilities

### What We Have (Reading/Extraction)

| Component | Status | File Location |
|-----------|--------|---------------|
| TERF Container Parsing | ✅ Complete | `Madden08.API/src/IO/TerfReader.cs` |
| RefPack Decompression (Algo 5) | ✅ Complete | `TerfReader.cs:138-225` |
| MMAP Header Parsing | ✅ Complete | `Madden08.API/src/IO/MMAPReader.cs` |
| MMAP → DDS Conversion | ✅ Complete | `MMAPReader.ConvertToDDS()` |
| Palette RGBA→BGRA Conversion | ✅ Complete | `MMAPReader.cs:177-185` |
| DDS P8 Parsing | ✅ Complete | `Madden08.API/src/IO/DDSReader.cs` |
| P8 → PNG Rendering | ✅ Complete | `Madden08.API/src/IO/ImageConverter.cs` |
| FSH/DXT1/DXT3/DXT5 Support | ✅ Complete | `ImageConverter.cs` |
| ImageSharp Integration | ✅ Complete | PNG encoding/decoding |

### Key Knowledge Gained

1. **TERF Structure**: DIR1 (offsets), COMP (compression info), DATA (file data)
2. **MMAP Structure**: Header (40 bytes), Descriptors, Pixel Data, Palette (1024 bytes)
3. **Palette Location**: Via descriptor chain at offset 28, not file_end - 1024
4. **Color Order**: MMAP uses RGBA, DDS uses BGRA
5. **Mipmap Sizes**: 256×256 + 128×128 + 64×64 = 86,016 bytes

---

## Implementation Status (Updated 2026-02-09)

### All Components — COMPLETE

| Component | Status | File Location |
|-----------|--------|---------------|
| PNG → P8 Quantization | ✅ Complete | `Madden08.API/src/IO/ImageQuantizer.cs` |
| Mipmap Generation | ✅ Complete | `Madden08.API/src/IO/MipmapGenerator.cs` |
| DDS P8 Builder | ✅ Complete | `Madden08.API/src/IO/DDSWriter.cs` |
| MMAP Writer (from scratch) | ✅ Complete | `MMAPWriter.Write()` |
| MMAP Writer (template splice) | ✅ Complete, **VERIFIED IN-GAME** | `MMAPWriter.WriteFromTemplate()` |
| Template Fallback Helper | ✅ Complete | `MMAPWriter.WriteWithTemplateFallback()` |
| Template Indexed Helper | ✅ Complete | `MMAPWriter.WriteFromTemplateWithIndexedData()` |
| TERF Writer | ✅ Complete | `Madden08.API/src/IO/TerfWriter.cs` |
| Entry Replacement Logic | ✅ Complete | `Madden08.API/src/Domain/DatFileEditor.cs` |

### Critical Discovery: Template Splice

Building MMAP headers from scratch (`MMAPWriter.Write()`) produces entries the game rejects.
The **template splice** approach (`MMAPWriter.WriteFromTemplate()`) copies the original entry's
exact bytes and only overwrites pixel data + palette at their precise offsets. This is the
only approach verified to produce game-compatible output.

All three replacement endpoints now use template splice with automatic fallback.
See `docs/formats/art-replacement-guide.md` for the full workflow guide.

---

## Original Estimates (Preserved for Reference)

### What We Needed to Build (Writing/Replacement)

| Component | Complexity | Estimated Effort | Dependencies |
|-----------|------------|------------------|--------------|
| PNG → P8 Quantization | Medium | 4-6 hours | ImageSharp |
| Mipmap Generation | Low | 2-3 hours | ImageSharp |
| DDS P8 Builder | Medium | 3-4 hours | None |
| DDS → MMAP Conversion | Medium | 4-6 hours | DDS P8 Builder |
| RefPack Compression | High | 8-12 hours | Algorithm research |
| TERF Writer | High | 6-8 hours | RefPack Compression |
| Entry Replacement Logic | Medium | 4-6 hours | TERF Writer |

**Total Estimated Effort**: 30-45 hours

---

## Implementation Phases

### Phase 1: Image Preparation (PNG → P8 DDS)

**Goal**: Convert any input image to a valid DDS P8 format

#### Step 1.1: PNG Loading & Validation
```csharp
// Use ImageSharp to load and validate input
using var image = Image.Load<Rgba32>(inputPath);

// Validate dimensions (must match target: 256x256, 128x128, or 64x64)
if (image.Width != targetWidth || image.Height != targetHeight)
{
    image.Mutate(x => x.Resize(targetWidth, targetHeight));
}
```

#### Step 1.2: Color Quantization (256 colors)
```csharp
// ImageSharp has built-in quantizers
using SixLabors.ImageSharp.Processing.Processors.Quantization;

// Octree quantizer produces good results
var quantizer = new OctreeQuantizer(new QuantizerOptions
{
    MaxColors = 256
});

// Apply quantization
image.Mutate(x => x.Quantize(quantizer));

// Extract palette and indexed pixels
IndexedImageFrame<Rgba32> indexedFrame = /* from quantized image */;
```

#### Step 1.3: Mipmap Generation
```csharp
public static List<byte[]> GenerateMipmaps(Image<Rgba32> source, int levels)
{
    var mipmaps = new List<byte[]>();
    int width = source.Width;
    int height = source.Height;

    for (int i = 0; i < levels; i++)
    {
        using var mipmap = source.Clone(x => x.Resize(width, height));
        mipmaps.Add(ExtractPixelIndices(mipmap));

        width = Math.Max(1, width / 2);
        height = Math.Max(1, height / 2);
    }

    return mipmaps;
}
```

#### Step 1.4: DDS P8 Builder
```csharp
public static byte[] BuildDDSP8(int width, int height, byte[] palette, List<byte[]> mipmaps)
{
    using var output = new MemoryStream();
    using var writer = new BinaryWriter(output);

    // Magic
    writer.Write(Encoding.ASCII.GetBytes("DDS "));

    // DDS Header (124 bytes)
    writer.Write(124);                    // dwSize
    writer.Write(0x00081007);             // dwFlags
    writer.Write(height);
    writer.Write(width);
    writer.Write(width * height);         // LinearSize
    writer.Write(0);                      // Depth
    writer.Write(mipmaps.Count);          // MipmapCount

    // Reserved1 (11 DWORDs)
    for (int i = 0; i < 11; i++) writer.Write(0);

    // Pixel Format (32 bytes)
    writer.Write(32);                     // PF Size
    writer.Write(0x00000020);             // DDPF_PALETTEINDEXED8
    writer.Write(0);                      // FourCC
    writer.Write(8);                      // RGBBitCount
    writer.Write(0); writer.Write(0);     // Masks
    writer.Write(0); writer.Write(0);

    // Caps
    writer.Write(0x00401008);             // DDSCAPS_COMPLEX | TEXTURE | MIPMAP
    for (int i = 0; i < 4; i++) writer.Write(0);

    // Palette (256 * 4 = 1024 bytes, BGRA format)
    writer.Write(palette);

    // Pixel data for all mipmaps
    foreach (var mipmap in mipmaps)
    {
        writer.Write(mipmap);
    }

    return output.ToArray();
}
```

---

### Phase 2: DDS → MMAP Conversion

**Goal**: Convert DDS P8 back to MMAP format (reverse of our reader)

```csharp
public static byte[] ConvertToMMAP(byte[] ddsData)
{
    // Parse DDS to extract components
    var ddsResult = DDSReader.Parse(ddsData);
    if (!ddsResult.IsValid) throw new Exception("Invalid DDS");

    var image = ddsResult.Image!;

    using var output = new MemoryStream();
    using var writer = new BinaryWriter(output);

    // MMAP Header (40 bytes)
    writer.Write(Encoding.ASCII.GetBytes("MMAP"));  // Magic
    writer.Write(0x00000002);                        // Version
    writer.Write(0x03020100);                        // Format flags
    writer.Write((short)0x0001);                     // Format type (paletted)
    writer.Write((short)image.MipmapCount);          // Mipmap count
    writer.Write(0);                                 // Unknown
    writer.Write(CalculateDataSize(image));          // Data size
    writer.Write(40);                                // Header size

    // Placeholder for palette descriptor offset (will patch later)
    long paletteDescOffsetPos = output.Position;
    writer.Write(0);                                 // Palette descriptor offset

    // Additional header padding to 40 bytes
    writer.Write((long)0);

    // Mipmap descriptors (16 bytes each)
    int pixelOffset = 96;  // After headers
    int w = image.Width, h = image.Height;
    for (int i = 0; i < image.MipmapCount; i++)
    {
        writer.Write((short)w);
        writer.Write((short)h);
        writer.Write(0);                             // Format
        writer.Write(w * h);                         // Size
        writer.Write(pixelOffset);                   // Offset

        pixelOffset += w * h;
        w = Math.Max(1, w / 2);
        h = Math.Max(1, h / 2);
    }

    // Pad to offset 96
    while (output.Position < 96)
        writer.Write((byte)0);

    // Pixel data
    writer.Write(image.RawData);

    // Palette descriptor
    int paletteDescOffset = (int)output.Position;
    writer.Write(0);                                 // Unknown
    writer.Write(1024);                              // Palette size
    int paletteDataOffset = paletteDescOffset + 12;
    writer.Write(paletteDataOffset);                 // Palette data offset

    // Palette data (convert BGRA → RGBA)
    byte[] palette = new byte[1024];
    Array.Copy(image.Palette, palette, 1024);
    for (int i = 0; i < 256; i++)
    {
        int offset = i * 4;
        byte b = palette[offset];
        byte r = palette[offset + 2];
        palette[offset] = r;      // RGBA: R
        palette[offset + 2] = b;  // RGBA: B
    }
    writer.Write(palette);

    // Patch palette descriptor offset in header
    output.Seek(paletteDescOffsetPos, SeekOrigin.Begin);
    writer.Write(paletteDescOffset);

    return output.ToArray();
}
```

---

### Phase 3: RefPack Compression

**Goal**: Implement the RefPack/EA Madden compression algorithm

This is the most complex component. RefPack is a variant of LZ77 compression.

#### Compression Algorithm Overview

```
RefPack uses 4 command types based on first byte:

00-7F: 2-byte command (short match)
  - literalLen = b0 & 0x03
  - matchLen = ((b0 & 0x1C) >> 2) + 3
  - matchOffset = ((b0 & 0x60) << 3) + b1 + 1

80-BF: 3-byte command (medium match)
  - literalLen = b1 >> 6
  - matchLen = (b0 & 0x3F) + 4
  - matchOffset = ((b1 & 0x3F) << 8) + b2 + 1

C0-DF: 4-byte command (long match)
  - literalLen = b0 & 0x03
  - matchLen = ((b0 & 0x0C) << 6) + b3 + 5
  - matchOffset = ((b0 & 0x10) << 12) + (b1 << 8) + b2 + 1

E0-FF: 1-byte command (literal run)
  - literalLen = ((b0 & 0x1F) << 2) + 4
```

#### Implementation Strategy

```csharp
public static byte[] Compress(byte[] input)
{
    var output = new List<byte>();
    int pos = 0;

    while (pos < input.Length)
    {
        // Find longest match in sliding window (up to 131072 bytes back)
        var match = FindBestMatch(input, pos, maxOffset: 131072, maxLength: 1028);

        if (match.Length >= 3)
        {
            // Emit any pending literals
            EmitLiterals(output, input, literalStart, pos - literalStart);

            // Emit match command
            EmitMatch(output, match.Offset, match.Length);

            pos += match.Length;
        }
        else
        {
            // Accumulate literal
            pos++;
        }
    }

    // Emit remaining literals
    EmitLiterals(output, input, literalStart, input.Length - literalStart);

    return output.ToArray();
}
```

**Note**: A working RefPack compressor exists in open-source projects:
- https://github.com/wouanagaine/SC4Mapper-2013/blob/master/Modules/qfs.c
- Python implementation in various EA modding tools

---

### Phase 4: TERF Writer

**Goal**: Write modified data back to the TERF container

```csharp
public class TerfWriter
{
    public static void Write(string path, List<TerfReader.FileEntry> entries)
    {
        using var fs = File.Create(path);
        using var writer = new BinaryWriter(fs);

        // Calculate offsets and sizes
        int fileCount = entries.Count;
        int dir1Size = 8 + fileCount * 8;  // header + entries
        int compSize = 8 + fileCount * 8;   // header + entries
        int dataHeaderSize = 8;

        // Compress all entries and calculate DATA size
        var compressedEntries = new List<(byte[] data, int algo, int decompSize)>();
        foreach (var entry in entries)
        {
            byte[] compressed = RefPackCompressor.Compress(entry.Data);

            // Only use compression if it actually saves space
            if (compressed.Length < entry.Data.Length)
            {
                compressedEntries.Add((compressed, 5, entry.Data.Length));
            }
            else
            {
                compressedEntries.Add((entry.Data, 0, 0));
            }
        }

        // TERF Header
        int terfSize = CalculateTotalSize(fileCount, compressedEntries);
        writer.Write(Encoding.ASCII.GetBytes("TERF"));
        writer.Write(terfSize);
        writer.Write(Encoding.ASCII.GetBytes("TERF"));  // DUMMY
        writer.Write((short)0);
        writer.Write((short)fileCount);

        // DIR1 Section
        writer.Write(Encoding.ASCII.GetBytes("DIR1"));
        writer.Write(dir1Size);

        int dataOffset = 8;  // Relative to DATA chunk start
        foreach (var entry in compressedEntries)
        {
            writer.Write(dataOffset);
            writer.Write(entry.data.Length);
            dataOffset += entry.data.Length;
        }

        // COMP Section
        writer.Write(Encoding.ASCII.GetBytes("COMP"));
        writer.Write(compSize);
        foreach (var entry in compressedEntries)
        {
            writer.Write(entry.algo);
            writer.Write(entry.decompSize);
        }

        // DATA Section
        int dataSize = 8 + compressedEntries.Sum(e => e.data.Length);
        writer.Write(Encoding.ASCII.GetBytes("DATA"));
        writer.Write(dataSize);
        foreach (var entry in compressedEntries)
        {
            writer.Write(entry.data);
        }
    }
}
```

---

### Phase 5: Entry Replacement API

**Goal**: High-level API for replacing specific entries

```csharp
public class DatFileEditor
{
    private readonly string _path;
    private List<TerfReader.FileEntry> _entries;

    public DatFileEditor(string path)
    {
        _path = path;
        _entries = TerfReader.Read(path);
    }

    /// <summary>
    /// Replace an entry with a new PNG image.
    /// </summary>
    public void ReplaceImage(int index, string pngPath)
    {
        // 1. Load and prepare PNG
        using var image = Image.Load<Rgba32>(pngPath);

        // 2. Get target dimensions from existing entry
        var existing = _entries[index];
        var mmapResult = MMAPReader.Parse(existing.Data);
        int targetWidth = mmapResult.Width;
        int targetHeight = mmapResult.Height;

        // 3. Resize if needed
        if (image.Width != targetWidth || image.Height != targetHeight)
        {
            image.Mutate(x => x.Resize(targetWidth, targetHeight));
        }

        // 4. Quantize to 256 colors
        var quantizer = new OctreeQuantizer(new QuantizerOptions { MaxColors = 256 });
        image.Mutate(x => x.Quantize(quantizer));

        // 5. Extract palette and pixels
        var (palette, pixels) = ExtractIndexedData(image);

        // 6. Generate mipmaps
        var mipmaps = GenerateMipmaps(image, mmapResult.MipmapCount);

        // 7. Build DDS P8
        var ddsData = BuildDDSP8(targetWidth, targetHeight, palette, mipmaps);

        // 8. Convert to MMAP
        var mmapData = ConvertToMMAP(ddsData);

        // 9. Replace entry
        _entries[index] = _entries[index] with { Data = mmapData };
    }

    /// <summary>
    /// Save all changes back to the file.
    /// </summary>
    public void Save(string? outputPath = null)
    {
        TerfWriter.Write(outputPath ?? _path, _entries);
    }
}
```

---

## Technical Challenges

### Challenge 1: RefPack Compression Accuracy

**Risk**: Our compression might produce larger files or be incompatible with the game.

**Mitigation**:
- Test decompression of our compressed data
- Compare file sizes with original compression
- Consider storing uncompressed (algo=0) as fallback

### Challenge 2: Palette Matching

**Risk**: Quantized colors may look different from original.

**Mitigation**:
- Offer option to use original palette and map input colors
- Provide dithering options
- Allow manual palette editing

### Challenge 3: Mipmap Quality

**Risk**: Auto-generated mipmaps may not match game expectations.

**Mitigation**:
- Use high-quality downscaling (Lanczos, Mitchell-Netravali)
- Allow custom mipmap input

### Challenge 4: TERF Offset Calculations

**Risk**: Incorrect offsets will corrupt the file.

**Mitigation**:
- Comprehensive test suite comparing before/after
- Verify each entry can be read back after writing
- Maintain backup of original files

---

## File-by-File Implementation Guide

### New Files to Create

| File | Purpose |
|------|---------|
| `Madden08.API/src/IO/ImageQuantizer.cs` | PNG → P8 quantization |
| `Madden08.API/src/IO/MipmapGenerator.cs` | Mipmap generation |
| `Madden08.API/src/IO/DDSBuilder.cs` | Build DDS P8 from components |
| `Madden08.API/src/IO/MMAPWriter.cs` | DDS → MMAP conversion |
| `Madden08.API/src/IO/RefPackCompressor.cs` | RefPack compression |
| `Madden08.API/src/IO/TerfWriter.cs` | TERF container writing |
| `Madden08.API/src/Domain/DatFileEditor.cs` | High-level editing API |

### Files to Modify

| File | Modification |
|------|-------------|
| `FileExplorerController.cs` | Add PUT endpoint for replacement |
| `LogoExplorer.jsx` | Add upload/replace UI |

---

## Testing Strategy

### Unit Tests

```csharp
[TestClass]
public class ImageReplacementTests
{
    [TestMethod]
    public void Quantize_ProducesValidPalette()
    {
        var png = LoadTestImage("colorful.png");
        var quantized = ImageQuantizer.Quantize(png, 256);

        Assert.AreEqual(256, quantized.Palette.Length / 4);
        Assert.IsTrue(quantized.Pixels.All(p => p < 256));
    }

    [TestMethod]
    public void RoundTrip_MMAPToMMAPPreservesImage()
    {
        var original = File.ReadAllBytes("test.mmap");
        var dds = MMAPReader.ConvertToDDS(original);
        var reconstructed = MMAPWriter.ConvertToMMAP(dds);

        // Should be visually identical
        var origPng = RenderToPng(original);
        var reconPng = RenderToPng(reconstructed);
        Assert.AreEqual(origPng, reconPng);
    }

    [TestMethod]
    public void RefPack_CompressDecompressRoundtrip()
    {
        var original = File.ReadAllBytes("test_data.bin");
        var compressed = RefPackCompressor.Compress(original);
        var decompressed = TerfReader.Decompress(compressed, original.Length);

        Assert.IsTrue(original.SequenceEqual(decompressed));
    }
}
```

### Integration Tests

1. **Full Round-Trip**: Extract → Modify → Repack → Load in Game
2. **File Size Comparison**: Ensure repacked files are similar size
3. **Visual Comparison**: Render before/after and compare

---

## Risk Assessment

| Risk | Probability | Impact | Mitigation |
|------|-------------|--------|------------|
| RefPack incompatibility | Medium | High | Test extensively, fallback to uncompressed |
| Image quality degradation | Low | Medium | Offer palette preservation mode |
| File corruption | Low | High | Always backup, verify read-back |
| Game rejection of modified files | Medium | High | Match original format exactly |

---

## Recommended Implementation Order

1. **Phase 1A**: ImageQuantizer (use ImageSharp quantization)
2. **Phase 1B**: MipmapGenerator (use ImageSharp resize)
3. **Phase 2**: DDSBuilder + MMAPWriter
4. **Phase 3**: RefPackCompressor (can defer - use algo=0 initially)
5. **Phase 4**: TerfWriter
6. **Phase 5**: DatFileEditor + UI

**Quick Win**: Skip compression initially (use algo=0). This allows testing the entire pipeline without RefPack complexity. Add compression optimization later.

---

## Resources

### RefPack/QFS Compression References

- [SC4Mapper QFS Implementation](https://github.com/wouanagaine/SC4Mapper-2013/blob/master/Modules/qfs.c)
- [SimCity 4 Modding Wiki](https://www.wiki.sc4devotion.com/index.php?title=DBPF_Compression)
- [EA RefPack Documentation](https://www.wiki.sc4devotion.com/index.php?title=QFS_compression)

### ImageSharp Documentation

- [Quantization](https://docs.sixlabors.com/articles/imagesharp/processing.html)
- [Resize](https://docs.sixlabors.com/api/ImageSharp/SixLabors.ImageSharp.Processing.ResizeExtensions.html)

---

## Appendix: Data Flow Diagram

```
                    ┌─────────────┐
                    │  Input PNG  │
                    └──────┬──────┘
                           │
                    ┌──────▼──────┐
                    │   Resize    │
                    │  (if needed)│
                    └──────┬──────┘
                           │
                    ┌──────▼──────┐
                    │  Quantize   │
                    │  (256 colors)│
                    └──────┬──────┘
                           │
              ┌────────────┼────────────┐
              │            │            │
        ┌─────▼─────┐ ┌────▼────┐ ┌────▼────┐
        │  Palette  │ │ Pixels  │ │ Mipmaps │
        │  (BGRA)   │ │ (256x256)│ │(128,64) │
        └─────┬─────┘ └────┬────┘ └────┬────┘
              │            │            │
              └────────────┼────────────┘
                           │
                    ┌──────▼──────┐
                    │  DDS P8     │
                    │  Builder    │
                    └──────┬──────┘
                           │
                    ┌──────▼──────┐
                    │  MMAP       │
                    │  Converter  │
                    └──────┬──────┘
                           │
                    ┌──────▼──────┐
                    │  RefPack    │
                    │  Compress   │
                    └──────┬──────┘
                           │
                    ┌──────▼──────┐
                    │  TERF       │
                    │  Writer     │
                    └──────┬──────┘
                           │
                    ┌──────▼──────┐
                    │ Output .dat │
                    └─────────────┘
```

---

## Changelog

- **2026-01-25**: Initial strategy document created
