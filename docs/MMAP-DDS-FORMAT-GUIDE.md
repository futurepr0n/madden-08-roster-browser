# Madden 08 DAT File Format Guide

## Overview

This document captures the technical knowledge gained from reverse-engineering Madden 08's texture formats, specifically the TERF container format and MMAP (MipMap) texture format. This guide is intended for developers and AI agents working on extracting, displaying, or modifying these files.

---

## Table of Contents

1. [TERF Container Format](#terf-container-format)
2. [MMAP Format (EA's Proprietary Texture Format)](#mmap-format)
3. [DDS P8 Format (Paletted Textures)](#dds-p8-format)
4. [Converting MMAP to DDS](#converting-mmap-to-dds)
5. [Critical Gotchas & Lessons Learned](#critical-gotchas--lessons-learned)
6. [Code Reference](#code-reference)

---

## TERF Container Format

Madden 08 `.dat` files (e.g., `UIS_LIB_TEAM_LOGOS.dat`) use the **TERF** container format to store multiple assets.

### Structure

```
┌─────────────────────────────────────────┐
│ TERF Header (8 bytes)                   │
│   - Magic: "TERF" (4 bytes)             │
│   - Size: uint32                        │
├─────────────────────────────────────────┤
│ DIR1 Section                            │
│   - Magic: "DIR1" (4 bytes)             │
│   - Size: uint32                        │
│   - File entries (offset, size pairs)   │
├─────────────────────────────────────────┤
│ COMP Section (optional)                 │
│   - Magic: "COMP" (4 bytes)             │
│   - Compression info per file           │
│   - Algo: 0 = uncompressed, 5 = EA LZ   │
├─────────────────────────────────────────┤
│ DATA Section                            │
│   - Magic: "DATA" (4 bytes)             │
│   - Actual file data                    │
└─────────────────────────────────────────┘
```

### Compression

- **Algo 0**: Uncompressed - read data directly
- **Algo 5**: EA Madden LZ compression - requires decompression

### QuickBMS Compatibility

QuickBMS with `comtype ea_madden` can extract these files. The extracted MMAP files are converted to DDS format by QuickBMS.

---

## MMAP Format

MMAP is EA's proprietary texture format for storing mipmapped, paletted (P8) textures.

### File Structure (87,196 bytes typical for 256x256 with 3 mipmaps)

```
Offset    Size    Description
──────────────────────────────────────────────────────────
0x00      4       Magic: "MMAP"
0x04      4       Version (typically 0x00000002)
0x08      4       Format flags (0x03020100)
0x0C      2       Format type (0x0001 = paletted)
0x0E      2       Mipmap count (e.g., 3)
0x10      4       Unknown
0x14      4       Data size
0x18      4       Header size (40)
0x1C      4       Palette descriptor offset (IMPORTANT!)
0x20-0x27 8       Additional header data
──────────────────────────────────────────────────────────
0x28      16      Mipmap 0 descriptor (256x256)
0x38      16      Mipmap 1 descriptor (128x128)
0x48      16      Mipmap 2 descriptor (64x64)
0x58      8       Padding (to align to offset 0x60 = 96)
──────────────────────────────────────────────────────────
0x60      65536   Mipmap 0 pixel data (256×256)
0x10060   16384   Mipmap 1 pixel data (128×128)
0x14060   4096    Mipmap 2 pixel data (64×64)
──────────────────────────────────────────────────────────
0x15060   60      Additional descriptors (palette descriptor here)
0x1509C   28      Padding/unknown
──────────────────────────────────────────────────────────
0x150B0   1024    Palette data (256 entries × 4 bytes RGBA)
```

### 512x512 Single-Mipmap Layout (Player Portraits)

Player portraits in `UIS_LIB_PLAYER_PORT.dat` use a single mipmap at 512x512:

```
Offset    Size      Description
──────────────────────────────────────────────────────────
0x00      40        MMAP Header (same structure as above)
0x28      16        Mipmap 0 descriptor (512x512)
0x38      8         Padding to 0x40
0x40      262,144   Mipmap 0 pixel data (512×512)
0x40040   12        Palette descriptor
0x4004C   1,024     Palette data (256 entries × RGBA)
──────────────────────────────────────────────────────────
Total: ~263,292 bytes
```

Key differences from team logos:
- Only **1 mipmap** (not 3)
- Pixel data is 4× larger (262,144 vs 65,536)
- Modded files use 512x512; original unmodded files use 96x96

### Mipmap Descriptor Structure (16 bytes)

```
Offset    Size    Description
──────────────────────────────────────────
0x00      2       Width
0x02      2       Height
0x04      4       Format
0x08      4       Data size
0x0C      4       Data offset (from file start)
```

### Palette Descriptor Structure

The palette location is NOT simply "file end - 1024"! It's specified via a descriptor:

```
At MMAP offset 0x1C (byte 28): Palette descriptor offset (e.g., 86112)

At that descriptor offset:
  +0x00   4 bytes   Unknown/flags
  +0x04   4 bytes   Size (1024 for palette)
  +0x08   4 bytes   Actual palette data offset (e.g., 86144)
```

### Palette Format

**CRITICAL**: MMAP stores palette as **RGBA** (Red, Green, Blue, Alpha), NOT BGRA!

```
Each palette entry (4 bytes):
  Byte 0: Red
  Byte 1: Green
  Byte 2: Blue
  Byte 3: Alpha
```

---

## DDS P8 Format

DDS (DirectDraw Surface) P8 format is the standard paletted texture format.

### File Structure

```
Offset    Size    Description
──────────────────────────────────────────
0x00      4       Magic: "DDS "
0x04      124     DDS Header
0x80      1024    Palette (256 × 4 bytes BGRA)
0x480     varies  Pixel data (indices into palette)
```

### DDS Header (124 bytes)

```c
struct DDS_HEADER {
    uint32 dwSize;           // 124
    uint32 dwFlags;          // DDSD flags
    uint32 dwHeight;
    uint32 dwWidth;
    uint32 dwPitchOrLinearSize;
    uint32 dwDepth;
    uint32 dwMipMapCount;
    uint32 dwReserved1[11];
    DDS_PIXELFORMAT ddspf;   // 32 bytes
    uint32 dwCaps;
    uint32 dwCaps2;
    uint32 dwCaps3;
    uint32 dwCaps4;
    uint32 dwReserved2;
};
```

### DDS Pixel Format for P8

```c
struct DDS_PIXELFORMAT {
    uint32 dwSize;           // 32
    uint32 dwFlags;          // 0x00000020 (DDPF_PALETTEINDEXED8)
    uint32 dwFourCC;         // 0
    uint32 dwRGBBitCount;    // 8
    uint32 dwRBitMask;       // 0
    uint32 dwGBitMask;       // 0
    uint32 dwBBitMask;       // 0
    uint32 dwABitMask;       // 0
};
```

### Palette Format

**CRITICAL**: DDS P8 stores palette as **BGRA** (Windows RGBQUAD format)!

```
Each palette entry (4 bytes):
  Byte 0: Blue
  Byte 1: Green
  Byte 2: Red
  Byte 3: Alpha (often ignored for P8)
```

---

## Converting MMAP to DDS

### Step-by-Step Process

1. **Verify MMAP magic** ("MMAP" at offset 0)

2. **Read mipmap descriptor** at offset 40:
   ```
   width = ReadUInt16(40)
   height = ReadUInt16(42)
   format = ReadUInt32(44)
   pixelSize = ReadUInt32(48)
   pixelDataOffset = ReadUInt32(52)  // Usually 96
   ```

3. **Find palette location** (THE TRICKY PART!):
   ```
   paletteDescriptorOffset = ReadUInt32(28)
   actualPaletteOffset = ReadUInt32(paletteDescriptorOffset + 8)
   ```

   **DO NOT** assume palette is at `fileLength - 1024`!

4. **Read and convert palette** (RGBA → BGRA):
   ```csharp
   byte[] palette = new byte[1024];
   Array.Copy(data, actualPaletteOffset, palette, 0, 1024);

   // Swap R and B for each entry
   for (int i = 0; i < 256; i++) {
       int offset = i * 4;
       byte r = palette[offset];     // MMAP: R
       byte b = palette[offset + 2]; // MMAP: B
       palette[offset] = b;          // DDS: B
       palette[offset + 2] = r;      // DDS: R
   }
   ```

5. **Write DDS file**:
   - 4 bytes: "DDS " magic
   - 124 bytes: DDS header
   - 1024 bytes: Converted palette (BGRA)
   - N bytes: Pixel data (unchanged)

### Pixel Data

Pixel data is unchanged between MMAP and DDS - it's just indices (0-255) into the palette.

Calculate total pixel size for mipmaps:
```
Total = width×height + (width/2)×(height/2) + (width/4)×(height/4) + ...
For 256×256 with 3 mipmaps: 65536 + 16384 + 4096 = 86016 bytes
```

---

## Critical Gotchas & Lessons Learned

### 1. Palette Location Is NOT At File End

**WRONG**: `paletteOffset = fileLength - 1024`

**RIGHT**: Read from descriptor at offset 28, then read actual offset from that descriptor.

The header's "palette offset" (at byte 28) points to a **descriptor**, not the palette itself. The descriptor then contains the actual palette data offset.

**Example**:
- File length: 87,196 bytes
- Header says palette at: 86,112 (actually a descriptor!)
- Descriptor says data at: 86,144 (actual palette!)
- Wrong calculation: 87,196 - 1,024 = 86,172 (28 bytes off!)

This 28-byte offset = 7 palette entries, causing visible color shifts.

### 2. Palette Byte Order Differs Between MMAP and DDS

| Format | Byte Order | Byte 0 | Byte 1 | Byte 2 | Byte 3 |
|--------|------------|--------|--------|--------|--------|
| MMAP   | RGBA       | Red    | Green  | Blue   | Alpha  |
| DDS P8 | BGRA       | Blue   | Green  | Red    | Alpha  |

**Symptom of not swapping**: Orange appears as blue, red appears as cyan, etc.

### 3. Grayscale Images Hide Color Bugs

If you test with a grayscale image (where R=G=B for all colors), the R↔B swap bug is invisible! Always test with colorful images.

### 4. Alpha Channel Handling

For P8 paletted images, the alpha channel in the palette is typically:
- Ignored by most renderers (GIMP, etc.)
- Should be treated as fully opaque (255) when rendering to RGBA

### 5. QuickBMS Does Format Conversion

QuickBMS with `comtype ea_madden` extracts MMAP files as DDS. It handles:
- Palette location finding
- RGBA → BGRA conversion
- Proper DDS header generation

---

## Code Reference

### Key Files in This Project

- `Madden08.API/src/IO/MMAPReader.cs` - MMAP parsing and MMAP→DDS conversion
- `Madden08.API/src/IO/MMAPWriter.cs` - MMAP writing (includes `WriteFromTemplate()` for game-compatible output)
- `Madden08.API/src/IO/DDSReader.cs` - DDS parsing
- `Madden08.API/src/IO/DDSWriter.cs` - DDS P8 writing
- `Madden08.API/src/IO/ImageConverter.cs` - DDS/MMAP to PNG conversion
- `Madden08.API/src/IO/ImageQuantizer.cs` - PNG → 256-color quantization
- `Madden08.API/src/IO/MipmapGenerator.cs` - Indexed mipmap generation
- `Madden08.API/src/IO/TerfReader.cs` - TERF container extraction
- `Madden08.API/src/IO/TerfWriter.cs` - TERF container writing
- `Madden08.API/src/Domain/DatFileEditor.cs` - High-level TERF entry replacement
- `Madden08.API/src/Domain/Team/TeamLogoReader.cs` - High-level logo reading

### MMAPWriter.WriteFromTemplate() — Critical Method

The **only verified approach** for producing game-compatible MMAP files. Instead of building
headers from scratch, it copies the original entry byte-for-byte and only splices in new
pixel data and palette at the exact offsets read from the template.

```csharp
// Template splice: preserves all header bytes, only replaces pixel + palette data
byte[]? result = MMAPWriter.WriteFromTemplate(originalMmapData, bgraPalette, pixels);

// High-level helper with auto-resize and fallback
var (mmapData, usedTemplate) = MMAPWriter.WriteWithTemplateFallback(
    originalEntryData, image, mipmapLevelsFallback);
```

See `docs/formats/art-replacement-guide.md` for the full workflow guide.

### MMAPReader.ConvertToDDS() Key Logic

```csharp
// 1. Read palette descriptor offset from header
reader.BaseStream.Seek(28, SeekOrigin.Begin);
int paletteDescriptorOffset = reader.ReadInt32();

// 2. Read actual palette offset from descriptor
reader.BaseStream.Seek(paletteDescriptorOffset + 8, SeekOrigin.Begin);
int paletteOffset = reader.ReadInt32();

// 3. Read and convert palette (RGBA → BGRA)
byte[] palette = new byte[1024];
Array.Copy(data, paletteOffset, palette, 0, 1024);

for (int i = 0; i < 256; i++) {
    int offset = i * 4;
    byte r = palette[offset];
    byte b = palette[offset + 2];
    palette[offset] = b;      // Swap R→B
    palette[offset + 2] = r;  // Swap B→R
}
```

### ImageConverter.ConvertP8ForDDS() Key Logic

```csharp
// DDS P8 palette is BGRA format
for (int i = 0; i < pixelCount; i++) {
    int paletteIndex = data[i];
    int paletteOffset = paletteIndex * 4;

    byte b = palette[paletteOffset];     // Blue
    byte g = palette[paletteOffset + 1]; // Green
    byte r = palette[paletteOffset + 2]; // Red
    // Alpha ignored - use 255

    rgba[i * 4] = r;
    rgba[i * 4 + 1] = g;
    rgba[i * 4 + 2] = b;
    rgba[i * 4 + 3] = 255;
}
```

---

## Testing & Verification

### Compare With QuickBMS Output

1. Extract files with QuickBMS using `madden_terf.bms` script
2. Compare byte-for-byte with your converted DDS
3. Render both to PNG and compare visually

### Test Cases to Cover

1. **Grayscale images** - Won't catch R↔B swap bugs
2. **Colorful images** - Essential for catching color bugs (e.g., Bengals logo)
3. **Multiple entries** - Ensure palette offset calculation works for all files
4. **Different mipmap counts** - Verify pixel data size calculation

---

## External Resources

- [FootballIdiot Forum](https://www.footballidiot.com/forum/) - Madden modding community
- [QuickBMS](https://aluigi.altervista.org/quickbms.htm) - Universal game archive extractor
- [DDS File Format Spec](https://docs.microsoft.com/en-us/windows/win32/direct3ddds/dx-graphics-dds-pguide) - Microsoft DDS documentation
- [NVIDIA DDS Plugin](https://developer.nvidia.com/nvidia-texture-tools-exporter) - For Photoshop DDS editing

---

## Changelog

- **2026-01-25**: Initial documentation based on reverse-engineering work
  - Discovered palette descriptor indirection (offset 28 → descriptor → actual offset)
  - Identified RGBA → BGRA conversion requirement
  - Documented MMAP header structure
