using Madden08.API.Domain;
using Madden08.API.IO;
using Madden08.Server.Services;
using Microsoft.AspNetCore.Mvc;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Madden08.Server.Controllers;

[Route("api/[controller]")]
[ApiController]
public class ImageEditController : ControllerBase
{
    private readonly IWebHostEnvironment _env;
    private readonly WorkspaceService _workspaceService;

    public ImageEditController(IWebHostEnvironment env, WorkspaceService workspaceService)
    {
        _env = env;
        _workspaceService = workspaceService;
    }

    /// <summary>
    /// Find a .dat file by searching in the standard locations.
    /// Priority: playground (_playground version first), then samples, then solution root.
    /// </summary>
    private string? FindDatFile(string fileName)
    {
        var playgroundDir = Path.Combine(_env.ContentRootPath, "playground");
        var samplesDir = Path.Combine(_env.ContentRootPath, "samples");
        var solutionRoot = Directory.GetParent(_env.ContentRootPath)?.FullName ?? _env.ContentRootPath;

        var nameWithoutExt = Path.GetFileNameWithoutExtension(fileName);
        var extension = Path.GetExtension(fileName);

        // Build list of paths to check (in priority order)
        var candidates = new List<string>
        {
            // 1. Playground with _playground suffix (working copy)
            Path.Combine(playgroundDir, $"{nameWithoutExt}_playground{extension}"),
            // 2. Playground with original name
            Path.Combine(playgroundDir, fileName),
            // 3. Active workspace directory
            // 4. Samples directory
            Path.Combine(samplesDir, fileName),
            // 5. Solution root (legacy location)
            Path.Combine(solutionRoot, fileName),
        };

        // Insert workspace directory at priority 3 if active
        if (_workspaceService.HasActiveWorkspace && _workspaceService.WorkspaceDirectory != null)
        {
            candidates.Insert(2, Path.Combine(_workspaceService.WorkspaceDirectory, fileName));
        }

        foreach (var candidate in candidates)
        {
            Console.WriteLine($"[FindDatFile] Checking: {candidate}");
            if (System.IO.File.Exists(candidate))
            {
                Console.WriteLine($"[FindDatFile] Found: {candidate}");
                return candidate;
            }
        }

        Console.WriteLine($"[FindDatFile] Not found: {fileName}");
        return null;
    }

    /// <summary>
    /// Prepare a file for editing by ensuring a playground copy exists.
    /// Returns the playground file path and name.
    /// </summary>
    [HttpPost("prepare-for-edit")]
    public IActionResult PrepareForEdit([FromBody] PrepareForEditRequest request)
    {
        try
        {
            var sanitizedName = Path.GetFileName(request.DatFileName);
            var playgroundDir = Path.Combine(_env.ContentRootPath, "playground");
            var samplesDir = Path.Combine(_env.ContentRootPath, "samples");
            var solutionRoot = Directory.GetParent(_env.ContentRootPath)?.FullName ?? _env.ContentRootPath;

            // Ensure playground directory exists
            if (!Directory.Exists(playgroundDir))
                Directory.CreateDirectory(playgroundDir);

            var nameWithoutExt = Path.GetFileNameWithoutExtension(sanitizedName);
            var extension = Path.GetExtension(sanitizedName);
            var playgroundFileName = $"{nameWithoutExt}_playground{extension}";
            var playgroundPath = Path.Combine(playgroundDir, playgroundFileName);

            // If playground copy doesn't exist, create it from the source
            if (!System.IO.File.Exists(playgroundPath))
            {
                // Find the source file
                string? sourcePath = null;
                foreach (var dir in new[] { samplesDir, solutionRoot })
                {
                    var candidate = Path.Combine(dir, sanitizedName);
                    if (System.IO.File.Exists(candidate))
                    {
                        sourcePath = candidate;
                        break;
                    }
                }

                if (sourcePath == null)
                    return NotFound($"Source file not found: {sanitizedName}");

                System.IO.File.Copy(sourcePath, playgroundPath);
                Console.WriteLine($"[PREPARE] Created playground copy: {playgroundPath}");
            }
            else
            {
                Console.WriteLine($"[PREPARE] Using existing playground copy: {playgroundPath}");
            }

            return Ok(new
            {
                success = true,
                playgroundFileName,
                playgroundPath,
                originalFileName = sanitizedName
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, $"Error preparing file for edit: {ex.Message}");
        }
    }

    /// <summary>
    /// Extract the palette from a MMAP/DDS image in a .dat file.
    /// Returns the 256-color RGBA palette as base64.
    /// </summary>
    [HttpGet("palette/{datFileName}/{entryIndex:int}")]
    public IActionResult GetPalette(string datFileName, int entryIndex)
    {
        try
        {
            var sanitizedName = Path.GetFileName(datFileName);
            var filePath = FindDatFile(sanitizedName);

            if (filePath == null)
                return NotFound($"DAT file not found: {sanitizedName}. Searched in playground, samples, and solution root.");

            // Read the TERF entries
            var entries = TerfReader.Read(filePath);
            if (entryIndex < 0 || entryIndex >= entries.Count)
                return BadRequest($"Entry index {entryIndex} out of range (0-{entries.Count - 1})");

            var entry = entries[entryIndex];

            // Parse as MMAP to extract palette
            var mmapResult = MMAPReader.Parse(entry.Data);
            if (!mmapResult.IsValid)
                return BadRequest($"Failed to parse MMAP: {mmapResult.ErrorMessage}");

            // MMAP palette is RGBA, return as-is
            var paletteBase64 = Convert.ToBase64String(mmapResult.Palette);

            return Ok(new
            {
                success = true,
                paletteBase64,
                width = mmapResult.Width,
                height = mmapResult.Height,
                hasAlpha = mmapResult.HasAlpha
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, $"Error extracting palette: {ex.Message}");
        }
    }

    /// <summary>
    /// Save indexed pixel data directly to the .dat file, bypassing quantization.
    /// This is used by Art Shop when editing with the original palette.
    /// Saves to the playground directory as filename_playground.dat (or _edit.dat as fallback).
    /// </summary>
    [HttpPost("save-indexed")]
    public IActionResult SaveIndexed([FromBody] SaveIndexedRequest request)
    {
        try
        {
            if (string.IsNullOrEmpty(request.DatFileName))
                return BadRequest("datFileName is required");

            if (string.IsNullOrEmpty(request.PaletteBase64) || string.IsNullOrEmpty(request.PixelsBase64))
                return BadRequest("paletteBase64 and pixelsBase64 are required");

            var sanitizedName = Path.GetFileName(request.DatFileName);
            var playgroundDir = Path.Combine(_env.ContentRootPath, "playground");
            var solutionRoot = Directory.GetParent(_env.ContentRootPath)?.FullName ?? _env.ContentRootPath;

            // Ensure playground directory exists
            if (!Directory.Exists(playgroundDir))
                Directory.CreateDirectory(playgroundDir);

            // Find the source file (could be playground copy or original)
            var sourcePath = FindDatFile(sanitizedName);
            if (sourcePath == null)
                return NotFound($"DAT file not found: {sanitizedName}");

            // Determine the output path - save to playground as _playground version
            var nameWithoutExt = Path.GetFileNameWithoutExtension(sanitizedName);
            var extension = Path.GetExtension(sanitizedName);

            // If source is already a _playground file, save back to it
            // Otherwise create a new _playground file
            string editDatPath;
            string editDatName;
            if (sourcePath.Contains("_playground"))
            {
                editDatPath = sourcePath;
                editDatName = Path.GetFileName(sourcePath);
            }
            else
            {
                editDatName = $"{nameWithoutExt}_playground{extension}";
                editDatPath = Path.Combine(playgroundDir, editDatName);
                // Copy source to playground if it doesn't exist there yet
                if (!System.IO.File.Exists(editDatPath))
                {
                    System.IO.File.Copy(sourcePath, editDatPath, overwrite: true);
                }
            }

            Console.WriteLine($"[SAVE-INDEXED] Saving to: {editDatPath}");

            // Decode palette and pixels
            var paletteBytes = Convert.FromBase64String(request.PaletteBase64);
            var pixelBytes = Convert.FromBase64String(request.PixelsBase64);

            if (paletteBytes.Length != 1024)
                return BadRequest($"Palette must be 1024 bytes (got {paletteBytes.Length})");

            int expectedPixels = request.Width * request.Height;
            if (pixelBytes.Length != expectedPixels)
                return BadRequest($"Pixels must be {expectedPixels} bytes (got {pixelBytes.Length})");

            // Read original TERF entry for template-based replacement
            var origTerfEntry = TerfReader.ReadEntry(editDatPath, request.EntryIndex);
            int originalMipmapCount = 1;
            if (origTerfEntry.Data.Length >= 0x10 &&
                origTerfEntry.Data[0] == (byte)'M' && origTerfEntry.Data[1] == (byte)'M' &&
                origTerfEntry.Data[2] == (byte)'A' && origTerfEntry.Data[3] == (byte)'P')
            {
                originalMipmapCount = BitConverter.ToInt16(origTerfEntry.Data, 0x0E);
                if (originalMipmapCount <= 0 || originalMipmapCount > 16) originalMipmapCount = 1;
            }
            Console.WriteLine($"[SAVE-INDEXED] Original entry: {originalMipmapCount} mipmap(s), {origTerfEntry.Data.Length} bytes");

            // Use template-based approach (palette is RGBA from frontend)
            int mipmapLevels = request.MipmapLevels ?? originalMipmapCount;
            var (mmapData, usedTemplate) = MMAPWriter.WriteFromTemplateWithIndexedData(
                origTerfEntry.Data, paletteBytes, pixelBytes,
                request.Width, request.Height, PaletteFormat.RGBA, mipmapLevels);
            Console.WriteLine($"[SAVE-INDEXED] MMAP: {mmapData.Length} bytes (template={usedTemplate})");

            // Replace entry in the edit file
            var editor = new DatFileEditor(editDatPath);
            editor.ReplaceImage(request.EntryIndex, mmapData);
            editor.Save(editDatPath);

            return Ok(new
            {
                success = true,
                message = $"Entry {request.EntryIndex} saved successfully",
                editedFile = editDatName,
                editedFilePath = editDatPath,
                entryIndex = request.EntryIndex,
                mmapSize = mmapData.Length,
                usedTemplate
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SAVE-INDEXED] Error: {ex.Message}\n{ex.StackTrace}");
            return StatusCode(500, $"Error saving indexed data: {ex.Message}");
        }
    }

    [HttpPost("upload")]
    [DisableRequestSizeLimit]
    public async Task<IActionResult> UploadImage(IFormFile file)
    {
        try
        {
            if (file == null || file.Length == 0)
                return BadRequest("No file uploaded");

            var uploadsPath = Path.Combine(Directory.GetCurrentDirectory(), "uploads");

            if (!Directory.Exists(uploadsPath))
                Directory.CreateDirectory(uploadsPath);

            var filePath = Path.Combine(uploadsPath, file.FileName);
            await using var stream = new FileStream(filePath, FileMode.Create);
            await file.CopyToAsync(stream);

            return Ok(new { fileName = file.FileName, path = filePath });
        }
        catch (Exception ex)
        {
            return StatusCode(500, $"Upload failed: {ex.Message}");
        }
    }

    [HttpPost("process")]
    public IActionResult ProcessImage([FromBody] ProcessRequest request)
    {
        var imagePath = Path.Combine(Directory.GetCurrentDirectory(), "uploads", request.PngPath);

        if (!System.IO.File.Exists(imagePath))
            return NotFound("Image not found");

        using var image = Image.Load<Rgba32>(imagePath);

        // Quantize image to 256 colors
        var quantResult = ImageQuantizer.Quantize(image, 256);
        if (!quantResult.Success)
        {
            return BadRequest($"Quantization failed: {quantResult.ErrorMessage}");
        }

        // Generate mipmaps
        int mipmapLevels = request.MipmapLevels ?? 3;
        var mipmaps = MipmapGenerator.GenerateIndexedMipmaps(
            quantResult.Pixels,
            quantResult.Palette,
            quantResult.Width,
            quantResult.Height,
            mipmapLevels
        );

        // Build DDS P8 format (for download/compatibility)
        var ddsData = DDSWriter.WriteDDSP8(
            quantResult.Palette,
            mipmaps,
            quantResult.Width,
            quantResult.Height
        );

        // Build MMAP format directly (more reliable than DDS conversion)
        var mmapData = MMAPWriter.Write(
            quantResult.Palette,
            mipmaps,
            quantResult.Width,
            quantResult.Height
        );

        var result = new ImageProcessorResult
        {
            Palette = Convert.ToBase64String(quantResult.Palette),
            PixelIndices = Convert.ToBase64String(quantResult.Pixels),
            Width = quantResult.Width,
            Height = quantResult.Height,
            MipmapCount = mipmaps.Count,
            DDSData = Convert.ToBase64String(ddsData),
            MMAPData = Convert.ToBase64String(mmapData)
        };

        return Ok(result);
    }

    [HttpGet("result/{uploadId}")]
    public IActionResult GetResult(string uploadId)
    {
        var resultPath = Path.Combine(Directory.GetCurrentDirectory(), "uploads", $"{uploadId}.mmap");

        if (!System.IO.File.Exists(resultPath))
            return NotFound("Result not found");

        var data = System.IO.File.ReadAllBytes(resultPath);

        return Ok(new { Data = Convert.ToBase64String(data) });
    }
}

public record ProcessRequest(
    string PngPath,
    int? MipmapLevels = null
);

public record SaveIndexedRequest(
    string DatFileName,
    int EntryIndex,
    int Width,
    int Height,
    string PaletteBase64,
    string PixelsBase64,
    int? MipmapLevels = null
);

public record PrepareForEditRequest(
    string DatFileName
);

public class ImageProcessorResult
{
    public string Palette { get; set; } = "";
    public string PixelIndices { get; set; } = "";
    public int Width { get; set; }
    public int Height { get; set; }
    public int MipmapCount { get; set; }
    public string DDSData { get; set; } = "";
    public string MMAPData { get; set; } = "";
}
