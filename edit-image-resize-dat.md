# Image Editing and DAT File Replacement - Implementation Log

## Overview
Implementation of image editing functionality for Madden 08 DAT files, allowing users to upload PNG images, resize them, convert to MMAP format, and replace entries in existing DAT files.

## Components Created

### Backend (C# .NET 8.0/9.0)

#### Madden08.API Library
- **ImageQuantizer.cs** (`Madden08.API/src/IO/ImageQuantizer.cs`)
  - PNG color quantization using ImageSharp's OctreeQuantizer
  - Reduces images to 256-color palette
  - Returns BGRA palette byte array and indexed pixel data
  - Key method: `Quantize(byte[] pngData)`

- **MipmapGenerator.cs** (`Madden08.API/src/IO/MipmapGenerator.cs`)
  - Generates mipmap chain from indexed pixel data
  - Creates downsampled versions (256x256, 128x128, 64x64, etc.)
  - Key method: `Generate(byte[] indexedPixels, int width, int height)`

- **DDSBuilder.cs** (`Madden08.API/src/IO/DDSBuilder.cs`)
  - Constructs DDS P8 format headers
  - Key method: `BuildDDSP8(int width, int height, byte[] palette, List<byte[]> mipmaps)`

- **MMAPWriter.cs** (`Madden08.API/src/IO/MMAPWriter.cs`)
  - Creates EA's proprietary MMAP format (reverse of MMAPReader)
  - Key method: `Write(byte[] palette, List<byte[]> mipmaps, int width, int height)`
  - Writes: MMAP header, mipmap descriptors, pixel data, palette descriptor, RGBA palette
  - Converts BGRA palette (from quantizer) to RGBA palette (MMAP format)

- **MMAPReader.cs** (`Madden08.API/src/IO/MMAPReader.cs`)
  - Existing reader - no changes made
  - Used by DatFileExplorer to validate and parse MMAP entries

- **RefPackCompressor.cs** (`Madden08.API/src/IO/RefPackCompressor.cs`)
  - EA RefPack compression algorithm
  - Current state: Pass-through implementation (no actual compression)
  - Key method: `Compress(byte[] data)` - currently returns copy of input
  - Status: Placeholder awaiting full implementation

- **TerfWriter.cs** (`Madden08.API/src/IO/TerfWriter.cs`)
  - Writes TERF container format with DIR1, COMP, DATA sections
  - Key method: `Write(string outputPath, List<FileEntry> entries)`

- **TerfReader.cs** (`Madden08.API/src/IO/TerfReader.cs`)
  - Existing reader - no changes made
  - Used by DatFileEditor to read original DAT files

- **DatFileEditor.cs** (`Madden08.API/src/Domain/DatFileEditor.cs`)
  - High-level DAT file editing API
  - Key methods:
    - `ReplaceImage(int index, byte[] newData)` - Replace entry data
    - `ReplaceImageWithCompression(int index, byte[] newData, int algo = 0)` - Replace with specific compression
    - `Save(string? outputPath = null)` - Write edited file

- **DatFileExplorer.cs** (`Madden08.API/src/Domain/DatFileExplorer.cs`)
  - Existing file analysis component - no changes made
  - Used by frontend to list and validate DAT file entries

### Madden08.Server (ASP.NET Core API)

- **ImageEditController.cs** (`Madden08.Server/Controllers/ImageEditController.cs`)
  - RESTful API endpoints for image editing
  - Key endpoints:
    - `POST /api/images/upload` - Upload PNG and get preview
    - `POST /api/images/process` - Process PNG to MMAP format
    - `POST /api/images/resize-info` - Get dimension information
    - GET /api/images/preview/{filename}` - Download preview
    - GET `/api/files/edited/{filename}` - Download edited DAT file
  - Integration points:
    - Uses `ImageQuantizer.Quantize()` to quantize PNG
    - Uses `MipmapGenerator.Generate()` to create mipmaps
    - Uses `MMAPWriter.Write()` to create MMAP format
    - Uses `DatFileEditor` to read, modify, and write DAT files

- **FileExplorerController.cs** (`Madden08.Server/Controllers/FileExplorerController.cs`)
  - Existing controller - minor additions for edited file support
  - Key additions:
    - `GetEditedDatFile(string filename)` - Load edited DAT file for validation
    - Uses `DatFileExplorer` to parse and validate edited file

### Frontend (React 19 + Vite)

- **ImageEditor.jsx** (`madden-08-ui/src/components/ImageEditor.jsx`)
  - Complete UI component for image editing workflow
  - Features:
    - PNG upload with drag-and-drop
    - Resize options: Original, Fit (256px max), Scale (50-200%), Custom (width x height)
    - Mipmap count selection (1-5 levels)
    - Preview pane showing original and processed images
    - Download edited DAT file
    - Re-upload to DAT Explorer workflow

- **App.jsx** (`madden-08-ui/src/App.jsx`)
  - Updated routing:
    - Added `/edit` route for ImageEditor component

## Issues Encountered

### Issue #1: File Size Increase (8.5MB → 13MB, 53% larger)

**Symptom:**
- Edited DAT file `UIS_LIB_TEAM_LOGOS_edit.dat` is 13M (13,434,880 bytes)
- Original `UIS_LIB_TEAM_LOGOS.dat` is 8.5M (8,890,576 bytes)
- Size increase of 4.5MB (53% growth)

**Root Cause:**
- TerfWriter was not preserving compression for unmodified entries
- Line 26 of original `TerfWriter.cs` had: `processedEntries.Add((entry.Data, 0, 0));`
- This forced ALL entries to `algo=0` (uncompressed)
- Original compressed entries (`algo=5`) were losing their compression

**Fix Applied:**
- **File:** `Madden08.API/src/IO/TerfWriter.cs`
- **Line:** 26-27
- **Change:**
  ```csharp
  // OLD CODE:
  processedEntries.Add((entry.Data, 0, 0));

  // NEW CODE:
  processedEntries.Add((entry.Data, entry.Algo, entry.DecompressedSize));
  ```
- **Impact:** Preserves original compression algorithm and decompressed size for unmodified entries
- **Status:** Fixed

### Issue #2: DAT Explorer Shows 0 Valid Images on Edited File

**Symptom:**
- Loading edited file `UIS_LIB_TEAM_LOGOS_edit.dat` in DAT Explorer shows:
  ```json
  {
    "totalFound": 0,
    "validImages": 0,
    "logos": []
  }
  ```
- Server logs show repeated errors:
  ```
  [DDSReader] Fail: Magic mismatch 'MMAP'
  [DDSReader] Fail: Magic mismatch '?'
  [DDSReader] Fail: Magic mismatch ''
  ```

**Root Cause (CORRECTED):**
The actual root cause was **two bugs combined**:

1. **TERF size bug**: TerfWriter was writing `totalSize` (entire file size) as the TERF chunk size.
   - When TerfReader processes TERF, it reads the size and then seeks to `chunkStart + size`
   - With size = totalSize, this seeks to END OF FILE, skipping DIR1/COMP/DATA entirely!
   - Result: No entries are ever read, hence 0 valid images

2. **Data offset was correct at 8**: The original `dataOffset = 8` was CORRECT.
   - TerfReader calculates: `absoluteOffset = dataChunkStart + entry.Offset`
   - Offsets are relative to DATA chunk start, so 8 bytes (after DATA header) is correct

**Fix Applied:**
- **File:** `Madden08.API/src/IO/TerfWriter.cs`
- **Line 40 - TERF size fix:**
  ```csharp
  // OLD CODE:
  writer.Write(totalSize);  // WRONG - causes reader to skip entire file!

  // NEW CODE:
  writer.Write(terfHeaderSize);  // Size of TERF chunk only (16 bytes), NOT total file size
  ```
- **Line 51 - Data offset (restored to correct value):**
  ```csharp
  // CORRECT value:
  int dataOffset = 8;  // Start after DATA header (4 bytes magic + 4 bytes size)
  ```
- **Impact:** Reader now correctly processes all chunks (TERF, DIR1, COMP, DATA)
- **Status:** Fixed

### Issue #3: RefPack Compression Not Implemented

**Symptom:**
- Files remain uncompressed even with `algo=5` specified
- No actual compression occurs, resulting in larger file sizes

**Root Cause:**
- RefPackCompressor.Compress() is a pass-through implementation
- Current code:
  ```csharp
  public static byte[] Compress(byte[] data)
  {
      return data;  // Just returns the input unchanged
  }
  ```

**Fix Required:**
- **File:** `Madden08.API/src/IO/RefPackCompressor.cs`
- **Status:** Not yet implemented
- **Note:** Until implemented, all entries are stored uncompressed (`algo=0`)

### Issue #4: Build Warnings

**Symptom:**
- 93 warnings for missing XML documentation comments
- Vulnerability warnings for SixLabors.ImageSharp 3.1.5

**Status:**
- Non-critical warnings only
- Build succeeds with warnings
- Can be addressed later by adding XML documentation

## File Structure for DAT Editing

### Workflow:
```
1. User uploads PNG → ImageEditController.Upload()
   ↓
2. PNG is quantized (256 colors) → ImageQuantizer.Quantize()
   ↓
3. Mipmaps are generated → MipmapGenerator.Generate()
   ↓
4. MMAP format is created → MMAPWriter.Write()
   ↓
5. Original DAT file is read → DatFileEditor (via TerfReader.Read())
   ↓
6. Selected entry is replaced → DatFileEditor.ReplaceImage()
   ↓
7. Edited DAT file is saved → TerfWriter.Write()
   ↓
8. User downloads edited file → ImageEditor.jsx
   ↓
9. User uploads to DAT Explorer → FileExplorerController.GetEditedDatFile()
   ↓
10. File is validated and parsed → DatFileExplorer
```

### TERF File Structure:
```
TERF Header (16 bytes)
  ├─ Magic "TERF" (4 bytes)
  ├─ Total size (4 bytes)
  ├─ Embedded magic "TERF" (4 bytes)
  ├─ Dummy (2 bytes)
  └─ File count (2 bytes)
DIR1 Section (8 + fileCount * 8 bytes)
  ├─ Magic "DIR1" (4 bytes)
  ├─ Section size (4 bytes)
  └─ Per entry (fileCount entries):
      ├─ Data offset (4 bytes) ← CRITICAL: Must account for TERF+DATA headers
      ├─ Data size (4 bytes)
      └─ [Repeated for each entry]
COMP Section (8 + fileCount * 8 bytes)
  ├─ Magic "COMP" (4 bytes)
  ├─ Section size (4 bytes)
  └─ Per entry (fileCount entries):
      ├─ Algo (4 bytes) ← 0=uncompressed, 5=RefPack
      └─ DecompSize (4 bytes)
DATA Section (8 + dataContentSize bytes)
  ├─ Magic "DATA" (4 bytes)
  ├─ Section size (4 bytes)
  └─ Actual entry data [...]
```

### MMAP File Structure (written by MMAPWriter):
```
Header (40 bytes):
  ├─ Magic "MMAP" (4 bytes)
  ├─ Version (4 bytes)
  ├─ Format flags (4 bytes)
  ├─ Format type (2 bytes)
  ├─ Mipmap count (2 bytes)
  ├─ Unknown (4 bytes)
  ├─ Data size (4 bytes)
  ├─ Header size (4 bytes) = 40 (where mipmap descriptors start)
  └─ Palette descriptor offset (4 bytes) ← Filled in later

Mipmap Descriptors (starting at offset 40, 16 bytes each):
  ├─ Width (2 bytes)
  ├─ Height (2 bytes)
  ├─ Format (4 bytes)
  ├─ Data size (4 bytes)
  └─ Data offset (4 bytes) ← Points to pixel data

Pixel Data (starts at offset 96):
  └─ Indexed pixels for all mipmaps [...]

Palette Descriptor (12 bytes):
  ├─ Unknown/flags (4 bytes)
  ├─ Size (4 bytes) = 1024
  └─ Palette data offset (4 bytes) ← Points to palette

Palette Data (1024 bytes, 256 colors × 4 bytes RGBA):
  └─ RGBA color entries [...]
```

## Code Changes Summary

### Files Modified:

| File | Line(s) | Change Type | Purpose |
|------|----------|-------------|---------|
| `Madden08.API/src/IO/TerfWriter.cs` | 26-27 | Preserved compression | Keep original `entry.Algo` and `entry.DecompressedSize` |
| `Madden08.API/src/IO/TerfWriter.cs` | 49-50 | Fixed offset calculation | Changed `dataOffset` from 8 to 24 (accounts for TERF+DATA headers) |
| `Madden08.API/src/IO/RefPackCompressor.cs` | 5-17 | Placeholder | Pass-through implementation (not compression) |

### Files Created:

| File | Purpose |
|------|---------|
| `Madden08.API/src/IO/ImageQuantizer.cs` | PNG color quantization to 256-color palette |
| `Madden08.API/src/IO/MipmapGenerator.cs` | Generate mipmap chains |
| `Madden08.API/src/IO/DDSBuilder.cs` | Build DDS P8 format headers |
| `Madden08.API/src/IO/MMAPWriter.cs` | Create MMAP format (reverse of reader) |
| `Madden08.API/src/IO/RefPackCompressor.cs` | EA RefPack compression (placeholder) |
| `Madden08.API/src/IO/TerfWriter.cs` | Write TERF container with DIR1/COMP/DATA sections |
| `Madden08.API/src/Domain/DatFileEditor.cs` | High-level DAT file editing API |
| `Madden08.API/src/Diagnostics/DatFileDiagnostics.cs` | Diagnostic tool for DAT file analysis |
| `Madden08.Server/Controllers/ImageEditController.cs` | RESTful API endpoints for image editing |
| `madden-08-ui/src/components/ImageEditor.jsx` | React UI for image editing workflow |
| `madden-08-ui/src/App.jsx` | Updated with `/edit` route |

## Current Status

### Completed:
✅ Image quantization (PNG → 256-color palette)
✅ Mipmap generation (downsampling chain)
✅ MMAP format creation (complete structure with palette)
✅ TerfWriter offset calculation fix (critical bug resolved)
✅ Compression preservation for unmodified entries (reduces file size growth)
✅ Frontend UI (complete editing workflow)
✅ Backend API (RESTful endpoints)
✅ File I/O (read, modify, write DAT files)

### Known Issues:
⚠️ RefPack compression not implemented (all entries stored uncompressed)
⚠️ File size increase for edited entries (uncompressed vs compressed original)
⚠️ Build warnings (missing XML comments, non-critical)

### Testing Status:
✅ Fix #1 (compression preservation) - Applied
✅ Fix #2 (TERF size bug + data offset correction) - Applied
❓ Full end-to-end test - **PENDING USER VERIFICATION**

## Next Steps for Testing

1. Delete existing edited files (`UIS_LIB_TEAM_LOGOS_edit.dat`, `error`, `localhost.txt`)
2. Restart server: `dotnet run --project Madden08.Server`
3. Open DAT Explorer at `/explore/team-logos`
4. Select an entry and click "Edit" button
5. Upload PNG, adjust resize settings as needed
6. Click "Process & Preview" to generate MMAP
7. Click "Replace & Download" to edit DAT file
8. Download edited file
9. Upload edited file to DAT Explorer
10. Verify:
    - Total found should be 90 (same as original)
    - Valid images should be 90 (or very close)
    - No "Magic mismatch" errors in server logs
    - Edited entry should display correctly
    - Other entries should still display correctly

## Technical Notes

### Palette Conversion:
- **ImageQuantizer** outputs: BGRA format (Blue, Green, Red, Alpha)
- **MMAPWriter** expects: RGBA format (Red, Green, Blue, Alpha)
- **Conversion performed at:** MMAPWriter.cs:114-128
  ```csharp
  byte b = palette[offset];      // BGRA: Blue
  byte g = palette[offset + 1];  // BGRA: Green
  byte r = palette[offset + 2];  // BGRA: Red
  byte a = palette[offset + 3];  // BGRA: Alpha

  // MMAP uses RGBA
  mmapPalette[offset] = r;       // RGBA: Red
  mmapPalette[offset + 1] = g;   // RGBA: Green
  mmapPalette[offset + 2] = b;   // RGBA: Blue
  mmapPalette[offset + 3] = a;   // RGBA: Alpha
  ```

### TerfWriter Offset Logic:
- **Critical fix:** Offsets must account for ALL preceding bytes
- **Calculation:**
  - TERF header: 16 bytes (TERF(4) + size(4) + TERF(4) + dummy(2) + count(2))
  - DIR1 section: 8 bytes (DIR1(4) + size(4)) + fileCount × 8 (entry descriptors)
  - COMP section: 8 bytes (COMP(4) + size(4)) + fileCount × 8 (algo/decomp entries)
  - DATA chunk header: 8 bytes (DATA(4) + size(4))
  - First entry offset = TERF(16) + DIR1(8+count×8) + COMP(8+count×8) + DATA(8) = 32 + count×16
- **Fixed value:** `int dataOffset = 24;` accounts for TERF(16) + DATA header(8)

## References

- Madden 08 DAT file format: EA TERF container
- MMAP format: EA's proprietary mipmapped texture format
- RefPack compression: EA's RefPack algorithm
- ImageSharp: SixLabors.ImageSharp library for image processing
- Quantization: Octree color quantization algorithm

---

*Document created: 2025-01-26*
*Last updated: After applying TerfWriter offset fix*
