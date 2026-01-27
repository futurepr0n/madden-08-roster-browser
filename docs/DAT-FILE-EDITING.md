# DAT File Editing System

This document describes the implementation of the DAT file exploration and image editing system for Madden 08.

## Overview

The DAT file editing system allows users to:
- Browse images stored in Madden 08's `.dat` archive files
- Replace individual images with custom PNGs
- Resize/crop replacement images to match original dimensions
- Download modified files while preserving originals
- Track editing sessions with version history

## Architecture

### Backend Components

| File | Purpose |
|------|---------|
| `Madden08.Server/Controllers/FileExplorerController.cs` | Main API controller for DAT file operations |
| `Madden08.Server/Controllers/ImageEditController.cs` | Standalone image processing (PNG → MMAP conversion) |
| `Madden08.API/src/Domain/DatFileExplorer.cs` | Reads and parses DAT file entries |
| `Madden08.API/src/Domain/DatFileEditor.cs` | Modifies and saves DAT files |
| `Madden08.API/src/IO/TerfReader.cs` | Reads TERF container format |
| `Madden08.API/src/IO/TerfWriter.cs` | Writes TERF container format |
| `Madden08.API/src/IO/MMAPWriter.cs` | Creates MMAP texture format |
| `Madden08.API/src/IO/DDSWriter.cs` | Creates DDS P8 format |
| `Madden08.API/src/IO/ImageQuantizer.cs` | Quantizes images to 256-color palette |
| `Madden08.API/src/IO/MipmapGenerator.cs` | Generates mipmaps for textures |

### Frontend Components

| File | Purpose |
|------|---------|
| `madden-08-ui/src/components/LogoExplorer.jsx` | Main DAT file explorer with editing UI |
| `madden-08-ui/src/components/ImageEditor.jsx` | Standalone image editor component |
| `madden-08-ui/src/components/RawBitmapViewer.jsx` | Viewer for raw bitmap data |

## File Formats

### TERF Container Format (`.dat` files)

Madden 08 uses a custom archive format called TERF:

```
+------------------+
| TERF Header      |  16 bytes: Magic, size, embedded magic, dummy, file count
+------------------+
| DIR1 Section     |  File directory with offsets and sizes
+------------------+
| COMP Section     |  Compression info (algorithm, decompressed sizes)
+------------------+
| DATA Section     |  Actual file data (may be compressed)
+------------------+
```

**Detailed TERF Structure:**
```
TERF Header (16 bytes):
  Offset  Size  Description
  0x00    4     Magic "TERF"
  0x04    4     Chunk size (16 = header size only, NOT total file size!)
  0x08    4     Embedded magic "TERF"
  0x0C    2     Dummy (0)
  0x0E    2     File count (number of entries)

DIR1 Section (8 + fileCount × 8 bytes):
  0x00    4     Magic "DIR1"
  0x04    4     Section size
  Per entry:
    0x00  4     Data offset (relative to DATA chunk start)
    0x04  4     Data size (compressed size)

COMP Section (8 + fileCount × 8 bytes):
  0x00    4     Magic "COMP"
  0x04    4     Section size
  Per entry:
    0x00  4     Compression algorithm (0=none, 5=RefPack)
    0x04  4     Decompressed size

DATA Section (8 + data bytes):
  0x00    4     Magic "DATA"
  0x04    4     Section size
  0x08    ...   Entry data (concatenated)
```

**Compression Algorithms:**
- `0x00` - Uncompressed
- `0x05` - RefPack compression (EA's proprietary, also known as QFS)

### MMAP Texture Format

EA's proprietary mipmapped paletted texture format:

```
Offset  Size    Description
0x00    4       Magic "MMAP"
0x04    4       Version (typically 0x00000002)
0x08    4       Format flags (0x03020100)
0x0C    2       Format type (0x0001 = paletted)
0x0E    2       Mipmap count
0x10    4       Unknown (0)
0x14    4       Total pixel data size
0x18    4       Header size (40)
0x1C    4       Palette descriptor offset
0x20    8       Reserved (zeros)
0x28    ...     Mipmap descriptors (16 bytes each)
        ...     Pixel data (palette indices)
        ...     Palette descriptor (12 bytes)
        ...     Palette data (1024 bytes = 256 colors × 4 bytes RGBA)
```

**Palette Byte Order:** MMAP uses RGBA, while DDS uses BGRA.

### DDS P8 Format

DirectDraw Surface with paletted pixels:

```
Offset  Size    Description
0x00    4       Magic "DDS "
0x04    124     DDS Header
0x80    1024    Palette (256 colors × 4 bytes BGRA)
0x480   ...     Pixel data (palette indices per mipmap)
```

## API Endpoints

### File Exploration

| Method | Endpoint | Description |
|--------|----------|-------------|
| `POST` | `/api/files/upload` | Upload a .dat file for exploration |
| `GET` | `/api/files/explore/local` | Load local UIS_LIB_TEAM_LOGOS.dat |
| `GET` | `/api/files/explore/fieldart` | Load local FIELDART.dat |
| `GET` | `/api/files/explore/uniforms` | Load local UNIFORMS.dat |
| `GET` | `/api/files/explore/dat?fileName=X` | Load any .dat file by name |
| `GET` | `/api/files/explore/edited/{fileName}` | Load edited version of a file |

### Image Replacement

| Method | Endpoint | Description |
|--------|----------|-------------|
| `POST` | `/api/files/replace-image` | Replace an image in a .dat file |
| `GET` | `/api/files/edit-status/{fileName}` | Check if edited version exists |
| `GET` | `/api/files/modified` | List all modified files |

**Replace Image Parameters:**
```
datFileName     string   Required  Name of the .dat file
entryIndex      int      Required  Index of image to replace
pngFile         file     Required  PNG file to use as replacement
mipmapLevels    int?     Optional  Number of mipmaps (default: 3)
resizeMode      string?  Optional  "none", "fit", or "crop"
targetWidth     int?     Optional  Target width for resize
targetHeight    int?     Optional  Target height for resize
cropX           int?     Optional  Crop region start X
cropY           int?     Optional  Crop region start Y
cropWidth       int?     Optional  Crop region width
cropHeight      int?     Optional  Crop region height
```

### Download

| Method | Endpoint | Description |
|--------|----------|-------------|
| `GET` | `/api/files/download/{fileName}` | Download any .dat file |

### Session Management

Sessions provide organized version tracking for editing workflows.

| Method | Endpoint | Description |
|--------|----------|-------------|
| `POST` | `/api/files/sessions/create` | Create new editing session |
| `GET` | `/api/files/sessions` | List all sessions |
| `GET` | `/api/files/sessions/{id}` | Get session details |
| `POST` | `/api/files/sessions/{id}/replace-image` | Replace image (creates new version) |
| `GET` | `/api/files/sessions/{id}/explore?version=N` | Explore session file |
| `GET` | `/api/files/sessions/{id}/download?version=N` | Download from session |
| `GET` | `/api/files/sessions/{id}/download/latest` | Download latest version |

**Session Folder Structure:**
```
Madden08.Server/sessions/
  {sessionId}/
    session.json          # Metadata (createdAt, originalFileName, sourceType)
    originals/            # Untouched original file(s)
      UNIFORMS.dat
    modified/             # All versions created during session
      UNIFORMS_v1.dat
      UNIFORMS_v2.dat
      UNIFORMS_v3.dat
```

## Image Processing Pipeline

When replacing an image, the following steps occur:

```
PNG Upload
    ↓
Load with ImageSharp (Rgba32)
    ↓
Apply Resize/Crop (if requested)
    ├── Fit Mode: Stretch to target dimensions
    ├── Crop Mode: Extract region at (cropX, cropY)
    └── None Mode: Use as-is
    ↓
Quantize to 256 colors (OctreeQuantizer)
    ↓
Generate Mipmaps (indexed, using palette)
    ↓
Build MMAP Format
    ↓
Replace Entry in DAT File (TerfWriter)
    ↓
Save Modified DAT
```

## Frontend Usage

### LogoExplorer Component

The main exploration interface provides:

1. **File Type Selection** - Dropdown to choose which .dat file to explore
2. **Load Original/Edited** - Buttons to load original or modified version
3. **Image Grid** - Thumbnails of all images in the file
4. **Detail View** - Selected image info and replacement options
5. **Resize Mode Selector** - Choose how replacement images are processed
6. **Crop Preview** - Visual drag-to-select for crop mode
7. **Download Buttons** - Download original or edited files

### Resize Modes

| Mode | Behavior |
|------|----------|
| **Fit** | Stretches/shrinks image to match original dimensions exactly |
| **Crop** | Shows visual selector to choose which region to extract |
| **None** | Uses replacement image at its original size |

### Crop Tool

When crop mode is selected and a PNG is uploaded:
- Preview shows the uploaded image with a draggable selection box
- Selection box size matches the original image dimensions
- Dark overlay shows areas that will be excluded
- Drag to position the selection box
- Position (x, y) is shown in real-time

## Code Examples

### Creating an Editing Session

```javascript
const response = await fetch('/api/files/sessions/create', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({
        fileName: 'UNIFORMS.dat'
    })
});
const { sessionId } = await response.json();
```

### Replacing an Image

```javascript
const formData = new FormData();
formData.append('datFileName', 'UNIFORMS.dat');
formData.append('entryIndex', '5');
formData.append('pngFile', selectedFile);
formData.append('resizeMode', 'fit');
formData.append('mipmapLevels', '3');

const response = await fetch('/api/files/replace-image', {
    method: 'POST',
    body: formData
});
```

### Downloading Modified File

```javascript
const response = await fetch('/api/files/download/UNIFORMS_edit.dat');
const blob = await response.blob();
const url = URL.createObjectURL(blob);
// Trigger download...
```

## Important Notes

### File Preservation
- Original files are **never modified**
- All edits create `{name}_edit.dat` copies
- Session system preserves complete version history

### Image Constraints
- Images are quantized to 256 colors (MMAP format limitation)
- Mipmaps are automatically generated
- Palette uses RGBA byte order in MMAP

### Known Limitations
- Only paletted (P8) format images are supported
- DXT compressed textures are not yet supported
- Maximum 256 colors per image

## Troubleshooting

### "Quantization failed"
- Image may be too complex for 256 colors
- Try simplifying the image or reducing color count

### "Entry index out of range"
- The selected entry doesn't exist in the file
- Refresh and verify the entry list

### Download fails
- Edited file may not exist yet
- Perform a replacement operation first

## Implementation Pitfalls (Critical)

This section documents bugs that were encountered during development. **Read carefully before modifying TerfWriter or TerfReader.**

### Pitfall #1: TERF Chunk Size Field

**WRONG:** Writing total file size as TERF chunk size
```csharp
// DON'T DO THIS - causes reader to skip entire file!
int totalSize = terfHeaderSize + dir1Size + compSize + dataSize;
writer.Write(Encoding.ASCII.GetBytes("TERF"));
writer.Write(totalSize);  // WRONG!
```

**CORRECT:** Write only the TERF header size (16 bytes)
```csharp
// CORRECT - reader will advance to next chunk properly
writer.Write(Encoding.ASCII.GetBytes("TERF"));
writer.Write(terfHeaderSize);  // Always 16
```

**Why this matters:** TerfReader uses chunk-based parsing. After reading each chunk, it seeks to `chunkStart + size`. If TERF's size is the total file size, the reader seeks to EOF and never processes DIR1, COMP, or DATA sections.

### Pitfall #2: DIR1 Data Offsets

**WRONG:** Calculating offsets from file start
```csharp
// DON'T DO THIS - offsets will be wrong!
int dataOffset = 24;  // Trying to account for TERF header + DATA header
```

**CORRECT:** Offsets are relative to DATA chunk start
```csharp
// CORRECT - offset 8 = right after DATA header (4 magic + 4 size)
int dataOffset = 8;
foreach (var entry in entries)
{
    writer.Write(dataOffset);
    writer.Write(entry.Data.Length);
    dataOffset += entry.Data.Length;
}
```

**Why this matters:** TerfReader calculates absolute positions as:
```csharp
var absoluteOffset = dataChunkStart + entry.Offset;
```
Where `dataChunkStart` is the file position where "DATA" magic begins. So offset 8 correctly points to the first byte after the DATA header.

### Pitfall #3: Compression Preservation

**WRONG:** Resetting compression info for all entries
```csharp
// DON'T DO THIS - loses original compression!
processedEntries.Add((entry.Data, 0, 0));
```

**CORRECT:** Preserve original compression metadata
```csharp
// CORRECT - keeps original algo and decompressed size
processedEntries.Add((entry.Data, entry.Algo, entry.DecompressedSize));
```

**Why this matters:** If an entry was originally compressed (algo=5), TerfReader expects to decompress it. Setting algo=0 means the reader treats compressed data as uncompressed, causing corruption.

### Pitfall #4: Palette Byte Order

**WRONG:** Using ImageSharp palette directly in MMAP
```csharp
// DON'T DO THIS - colors will be wrong!
// ImageSharp quantizer outputs BGRA
mmapData.Write(palette);  // BGRA into MMAP = wrong colors
```

**CORRECT:** Convert BGRA to RGBA for MMAP format
```csharp
// CORRECT - MMAP expects RGBA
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
```

### Quick Reference: Correct TerfWriter Structure

```csharp
// TERF Header - size = 16 (header only!)
writer.Write("TERF");
writer.Write(16);              // NOT totalSize!
writer.Write("TERF");
writer.Write((short)0);
writer.Write((short)fileCount);

// DIR1 - offsets relative to DATA chunk start
writer.Write("DIR1");
writer.Write(8 + fileCount * 8);
int dataOffset = 8;            // After DATA header, NOT 24!
foreach (entry) {
    writer.Write(dataOffset);
    writer.Write(entry.Size);
    dataOffset += entry.Size;
}

// COMP - preserve original compression
writer.Write("COMP");
writer.Write(8 + fileCount * 8);
foreach (entry) {
    writer.Write(entry.Algo);           // Keep original!
    writer.Write(entry.DecompressedSize); // Keep original!
}

// DATA
writer.Write("DATA");
writer.Write(8 + totalDataSize);
foreach (entry) {
    writer.Write(entry.Data);
}
```

## Future Improvements

- [ ] Support for DXT compressed textures
- [ ] Batch image replacement
- [ ] Undo/redo support within sessions
- [ ] Direct in-browser image editing
- [ ] Compare view (original vs modified)
