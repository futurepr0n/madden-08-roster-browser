# Logo Explorer Troubleshooting Log

## Problem Statement
The goal is to render Team Logos from `UIS_LIB_TEAM_LOGOS.dat`. These files use a specific "MMAP" container format wrapping a 256-color Paletted (P8) texture. While we have successfully extracted the data, displaying the correct colors and alignment has proven difficult due to non-standard headers and offsets.

## Current Status
- **Extraction**: ✅ Success. `TerfReader` correctly extracts files from the DAT archive.
- **Format Identification**: ✅ Success. Identified as "MMAP" format containing P8 data.
- **Image Rendering**: ⚠️ Partial. The image shape is visible (valid pixel data), but:
    - **Position**: Corrected (mostly) by adjusting header size.
    - **Color**: Incorrect. The palette seems misaligned (Ghost/Black image) or swapped (Blue/Orange inversion).

---

## Technical Challenges

### 1. MMAP Container Format
The files start with a custom `MMAP` header, not a standard DirectDraw Surface (DDS) header.
- **Issue**: We had to reverse-engineer the header size.
- **Findings**:
    - Offset 0: "MMAP" Magic
    - Offset 24: Header Size (appears to be `40` bytes).
    - Offset 28: Palette Offset (e.g., `86112` - at the end of the file).
    - Offset 40: Pixel Data Start.

### 2. 256-Color Palette (P8) Alignment
The image data consists of 8-bit indices (0-255) for each pixel. These indices map to a 1024-byte palette (256 colors x 4 bytes).
- **Issue**: The indices in the pixel data (e.g., 0, 1, 2) often map to `00 00 00 00` (transparent/black) entries in the palette we extracted.
- **Symptom**: "Ghost" images (black silhouettes) because the active colors are shifted later in the palette array.
- **Attempted Fixes**:
    - Reading palette from start of file (Failed - read pixel data as palette).
    - Reading palette from end of file (Better, but indices 0-10 still mapped to empty colors).
    - **Heuristic Shift**: Attempted to automatically "shift" the palette to aligning the first valid color with Index 0. This is a hack and implies we are still missing the exact "Palette Start Index" or "First Color Offset" from the header.

### 3. Channel Swapping (RGBA vs BGRA)
Standard DDS files use **BGRA** (Blue-Green-Red-Alpha).
- **Issue**: MMAP seems to use **RGBA** (Red-Green-Blue-Alpha).
- **Symptom**: Bears logo appearing with an Orange face and Blue outline (inverted).
- **Fix**: Implemented `swapRedBlue` flag in `ImageConverter`.

---

## Implementation History

### Phase 1: Basic Extraction
- **DDSReader**: Built initial reader.
- **Bug**: Struct alignment issue caused all flags to be read wrong. **Fixed**.
- **Result**: Recognized "DDS" files, but Logos failed (Unknown Format).

### Phase 2: P8 Support
- **Discovery**: Logos use 8-bit Paletted mode (P8), which modern tools often drop.
- **Fix**: Implemented `ConvertP8` in `ImageConverter` to manually map indices to colors.
- **Bug**: "Invisible" images.
- **Fix**: Force Opacity (Alpha=255) when the file lacks the "Alpha Pixels" flag.

### Phase 3: MMAP Support
- **Discovery**: Files have a 40-byte wrapper (`MMAP`).
- **Implementation**: Created `MMAPReader.cs` to strip the wrapper.
- **Offset Struggles**:
    - Tried Header=28 (Wrong).
    - Tried Header=32 (Wrong).
    - Found Header Size at Offset 24 (Value=40). **Current Best**.
    - Found Palette Offset at Offset 28 (Value=86112). **Current Best**.

---

## Next Steps / Hypotheses

1.  **Palette Start Index**: The header likely contains a "Start Index" value (e.g., start at index 16 instead of 0). If we ignore this, Index 0 maps to Color 0 (Transparent), but the pixel data implies Index 0 should map to Color 16.
2.  **Swizzling**: PS2/Console textures often "swizzle" (reorder) palettes or pixel blocks for performance. If the palette looks "scrambled", it might need un-swizzling.
3.  **Alpha Channel**: The "Ghost" issue might just be Alpha=0. We are currently forcing Alpha=255 only if *entire* palette is empty, but we might need to force it per-entry if it looks valid but transparent.
