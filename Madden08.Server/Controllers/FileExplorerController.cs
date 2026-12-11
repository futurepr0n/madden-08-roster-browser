using Madden08.API.Domain;
using Madden08.API.IO;
using Madden08.Server.Services;
using Microsoft.AspNetCore.Mvc;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace Madden08.Server.Controllers;

[ApiController]
[Route("api/files")]
public class FileExplorerController : ControllerBase
{
    private readonly IWebHostEnvironment _env;
    private readonly WorkspaceService _workspaceService;

    public FileExplorerController(IWebHostEnvironment env, WorkspaceService workspaceService)
    {
        _env = env;
        _workspaceService = workspaceService;
    }

    // NOTE: Upload endpoint moved to FilesController.UploadFile with format detection

    [HttpGet("explore/logos")]
    public IActionResult GetLogos([FromQuery] string fileName)
    {
        if (string.IsNullOrEmpty(fileName))
            return BadRequest("FileName is required.");

        var uploadsPath = Path.Combine(_env.ContentRootPath, "uploads");
        var filePath = Path.Combine(uploadsPath, fileName);

        if (!System.IO.File.Exists(filePath))
            return NotFound($"File not found: {fileName}");

        try
        {
            var reader = new TeamLogoReader(filePath);
            var logos = reader.GetLogos();

            var result = logos.Select(item => new
            {
                Index = item.Index,
                Size = item.Size,
                Format = item.Format,
                Width = item.Width,
                Height = item.Height,
                IsValid = item.IsValid,
                ErrorMessage = item.ErrorMessage,
                PNGBase64 = item.PNGData.Length > 0 ? Convert.ToBase64String(item.PNGData) : null,
                RawBase64 = (string?)null
            }).ToList();

            return Ok(new
            {
                TotalFound = result.Count,
                ValidImages = result.Count(r => r.IsValid),
                Logos = result
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, $"Error reading logos: {ex.Message}");
        }
    }

    [HttpGet("explore/local")]
    public IActionResult GetLocalLogos([FromQuery] bool includeRaw = false)
    {
        return LoadDatFile("UIS_LIB_TEAM_LOGOS.dat", "Team Logos (UIS_LIB_TEAM_LOGOS.dat)", includeRaw);
    }

    /// <summary>
    /// Load pre-extracted DDS files from a folder (for testing QuickBMS-extracted files).
    /// </summary>
    [HttpGet("explore/extracted-dds")]
    public IActionResult GetExtractedDDS([FromQuery] string? folderPath = null)
    {
        // Default to the Madden-DAT-Decryptor/SingleFile folder
        var solutionRoot = Directory.GetParent(_env.ContentRootPath)?.FullName ?? _env.ContentRootPath;
        var ddsFolder = folderPath ?? Path.Combine(solutionRoot, "Madden-DAT-Decryptor", "SingleFile");

        Console.WriteLine($"[DEBUG] Looking for DDS files in: {ddsFolder}");

        if (!Directory.Exists(ddsFolder))
            return NotFound($"DDS folder not found: {ddsFolder}");

        try
        {
            var ddsFiles = Directory.GetFiles(ddsFolder, "*.DDS", SearchOption.TopDirectoryOnly)
                .OrderBy(f =>
                {
                    // Extract number from filename like "File1.DDS" -> 1
                    var name = Path.GetFileNameWithoutExtension(f);
                    if (name.StartsWith("File") && int.TryParse(name.Substring(4), out int num))
                        return num;
                    return int.MaxValue;
                })
                .ToList();

            Console.WriteLine($"[DEBUG] Found {ddsFiles.Count} DDS files");

            var results = new List<object>();

            foreach (var ddsFile in ddsFiles.Take(50)) // Limit to first 50 for performance
            {
                var fileName = Path.GetFileName(ddsFile);
                try
                {
                    var data = System.IO.File.ReadAllBytes(ddsFile);
                    var ddsResult = DDSReader.Parse(data);

                    if (ddsResult.IsValid && ddsResult.Image != null)
                    {
                        var converted = ImageConverter.ConvertDDS(ddsResult.Image);
                        results.Add(new
                        {
                            FileName = fileName,
                            Width = ddsResult.Image.Width,
                            Height = ddsResult.Image.Height,
                            Format = ddsResult.Image.PixelFormat.ToString(),
                            HasAlpha = ddsResult.Image.HasAlpha,
                            IsValid = converted.Success,
                            ErrorMessage = converted.ErrorMessage,
                            PNGBase64 = converted.Success ? converted.Base64PNG : null
                        });
                    }
                    else
                    {
                        results.Add(new
                        {
                            FileName = fileName,
                            Width = 0,
                            Height = 0,
                            Format = "Unknown",
                            HasAlpha = false,
                            IsValid = false,
                            ErrorMessage = ddsResult.ErrorMessage,
                            PNGBase64 = (string?)null
                        });
                    }
                }
                catch (Exception ex)
                {
                    results.Add(new
                    {
                        FileName = fileName,
                        Width = 0,
                        Height = 0,
                        Format = "Error",
                        HasAlpha = false,
                        IsValid = false,
                        ErrorMessage = ex.Message,
                        PNGBase64 = (string?)null
                    });
                }
            }

            return Ok(new
            {
                FolderPath = ddsFolder,
                TotalFiles = ddsFiles.Count,
                ValidImages = results.Count(r => ((dynamic)r).IsValid),
                Files = results
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, $"Error reading DDS files: {ex.Message}");
        }
    }

    /// <summary>
    /// Compare our decompressed TERF entries with QuickBMS-extracted DDS files.
    /// </summary>
    [HttpGet("debug/compare")]
    public IActionResult DebugCompare([FromQuery] int maxEntries = 10)
    {
        var solutionRoot = Directory.GetParent(_env.ContentRootPath)?.FullName ?? _env.ContentRootPath;
        var datFilePath = Path.Combine(solutionRoot, "UIS_LIB_TEAM_LOGOS.dat");
        var ddsFolder = Path.Combine(solutionRoot, "Madden-DAT-Decryptor", "SingleFile");

        if (!System.IO.File.Exists(datFilePath))
            return NotFound($"DAT file not found: {datFilePath}");

        if (!Directory.Exists(ddsFolder))
            return NotFound($"DDS folder not found: {ddsFolder}");

        try
        {
            // Read our decompressed entries
            var terfEntries = TerfReader.Read(datFilePath);

            // Read QuickBMS-extracted DDS files
            var ddsFiles = Directory.GetFiles(ddsFolder, "*.DDS", SearchOption.TopDirectoryOnly)
                .OrderBy(f =>
                {
                    var name = Path.GetFileNameWithoutExtension(f);
                    if (name.StartsWith("File") && int.TryParse(name.Substring(4), out int num))
                        return num;
                    return int.MaxValue;
                })
                .ToList();

            var comparisons = new List<object>();

            for (int i = 0; i < Math.Min(maxEntries, Math.Min(terfEntries.Count, ddsFiles.Count)); i++)
            {
                var ourEntry = terfEntries[i];
                var quickBmsFile = ddsFiles[i];
                var quickBmsData = System.IO.File.ReadAllBytes(quickBmsFile);

                // Get first 64 bytes of each for comparison
                var ourHeader = BitConverter.ToString(ourEntry.Data.Take(64).ToArray()).Replace("-", " ");
                var qbmsHeader = BitConverter.ToString(quickBmsData.Take(64).ToArray()).Replace("-", " ");

                // Check if they start with DDS magic
                var ourMagic = ourEntry.Data.Length >= 4
                    ? System.Text.Encoding.ASCII.GetString(ourEntry.Data, 0, 4).Replace("\0", "\\0")
                    : "N/A";
                var qbmsMagic = quickBmsData.Length >= 4
                    ? System.Text.Encoding.ASCII.GetString(quickBmsData, 0, 4).Replace("\0", "\\0")
                    : "N/A";

                // Check byte-by-byte match
                bool exactMatch = ourEntry.Data.Length == quickBmsData.Length
                    && ourEntry.Data.SequenceEqual(quickBmsData);

                // Count matching bytes at start
                int matchingBytes = 0;
                for (int j = 0; j < Math.Min(ourEntry.Data.Length, quickBmsData.Length); j++)
                {
                    if (ourEntry.Data[j] == quickBmsData[j])
                        matchingBytes++;
                    else
                        break;
                }

                comparisons.Add(new
                {
                    Index = i,
                    FileName = Path.GetFileName(quickBmsFile),
                    OurSize = ourEntry.Data.Length,
                    QuickBmsSize = quickBmsData.Length,
                    OurCompressed = ourEntry.Algo != 0,
                    OurAlgo = ourEntry.Algo,
                    OurDecompressedSize = ourEntry.DecompressedSize,
                    OurMagic = ourMagic,
                    QuickBmsMagic = qbmsMagic,
                    ExactMatch = exactMatch,
                    MatchingBytesAtStart = matchingBytes,
                    OurFirst64 = ourHeader,
                    QuickBmsFirst64 = qbmsHeader
                });
            }

            return Ok(new
            {
                TotalTerfEntries = terfEntries.Count,
                TotalDdsFiles = ddsFiles.Count,
                Comparisons = comparisons
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, $"Error: {ex.Message}\n{ex.StackTrace}");
        }
    }

    [HttpGet("debug/entries")]
    public IActionResult DebugEntries()
    {
        var filePath = Path.Combine(_env.ContentRootPath, "UIS_LIB_TEAM_LOGOS.dat");

        Console.WriteLine($"[DEBUG] Looking for file: {filePath}");
        Console.WriteLine($"[DEBUG] File exists: {System.IO.File.Exists(filePath)}");

        if (!System.IO.File.Exists(filePath))
        {
            Console.WriteLine($"[DEBUG] File NOT FOUND");
            return NotFound($"UIS_LIB_TEAM_LOGOS.dat not found: {filePath}");
        }

        try
        {
            Console.WriteLine($"[DEBUG] Starting TERF read...");
            Console.WriteLine($"[DEBUG] Creating TeamLogoReader...");
            var reader = new TeamLogoReader(filePath);
            Console.WriteLine($"[DEBUG] Calling GetLogos()...");
            var logos = reader.GetLogos();
            Console.WriteLine($"[DEBUG] Got {logos.Count} logos from TeamLogoReader");

            Console.WriteLine($"[DEBUG] Calling TerfReader.Read()...");
            var terfEntries = TerfReader.Read(filePath);
            Console.WriteLine($"[DEBUG] Got {terfEntries.Count} TERF entries");

            Console.WriteLine($"[DEBUG] Building debug array from first 20 entries...");
            var debug = terfEntries.Take(20).Select((entry, idx) => new
            {
                Index = entry.Index,
                Size = entry.Data.Length,
                First16Bytes = BitConverter.ToString(entry.Data.Take(Math.Min(16, entry.Data.Length)).ToArray()).Replace("-", " ").ToUpper(),
                HasFSH = BitConverter.ToString(entry.Data.Take(2048).ToArray()).Contains("46-53-48"),
                HasDDS = BitConverter.ToString(entry.Data.Take(2048).ToArray()).Contains("44-44-53"),
                DDSParseResult = DDSReader.Parse(entry.Data).IsValid,
                DDSError = DDSReader.Parse(entry.Data).ErrorMessage,
                IsValid = logos.Any(l => l.Index == idx)
            }).ToList();

            return Ok(new
            {
                TotalTerfEntries = terfEntries.Count,
                TotalValidLogos = logos.Count,
                DebugFirst20 = debug
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, $"Error: {ex.Message}");
        }
    }

    private IActionResult LoadDatFile(string fileName, string displayName, bool includeRaw = false)
    {
        var playgroundDir = Path.Combine(_env.ContentRootPath, "playground");
        var samplesDir = Path.Combine(_env.ContentRootPath, "samples");
        var solutionRoot = Directory.GetParent(_env.ContentRootPath)?.FullName ?? _env.ContentRootPath;

        // Ensure playground directory exists
        if (!Directory.Exists(playgroundDir))
            Directory.CreateDirectory(playgroundDir);

        // Playground copy path
        var nameWithoutExt = Path.GetFileNameWithoutExtension(fileName);
        var ext = Path.GetExtension(fileName);
        var playgroundPath = Path.Combine(playgroundDir, $"{nameWithoutExt}_playground{ext}");

        // Source paths (priority order)
        var samplesPath = Path.Combine(samplesDir, fileName);
        var legacyPath = Path.Combine(solutionRoot, fileName);

        // Determine source file
        string? sourcePath = null;
        string sourceLocation = "";
        if (System.IO.File.Exists(samplesPath))
        {
            sourcePath = samplesPath;
            sourceLocation = "samples";
        }
        else if (System.IO.File.Exists(legacyPath))
        {
            sourcePath = legacyPath;
            sourceLocation = "project";
        }

        if (sourcePath == null)
        {
            Console.WriteLine($"[DEBUG] {displayName} not found in samples/ or solution root");
            return NotFound($"{displayName} not found in samples/ or solution root");
        }

        // Create/update playground copy if source is newer or playground doesn't exist
        if (!System.IO.File.Exists(playgroundPath) ||
            System.IO.File.GetLastWriteTimeUtc(sourcePath) > System.IO.File.GetLastWriteTimeUtc(playgroundPath))
        {
            Console.WriteLine($"[DEBUG] Creating playground copy of {displayName} from {sourceLocation}");
            System.IO.File.Copy(sourcePath, playgroundPath, true);
        }

        Console.WriteLine($"[DEBUG] Loading {displayName} from playground: {playgroundPath}");

        try
        {
            var explorer = new DatFileExplorer(playgroundPath);
            var entries = explorer.GetEntries();
            Console.WriteLine($"[DEBUG] Got {entries.Count} entries from {displayName}");

            var result = entries.Where(e => e.IsValid || e.PNGData.Length > 0).Select(item => new
            {
                Index = item.Index,
                Size = item.Size,
                Format = item.Format,
                Width = item.Width,
                Height = item.Height,
                IsValid = item.IsValid,
                ErrorMessage = item.ErrorMessage,
                PNGBase64 = item.PNGData.Length > 0 ? Convert.ToBase64String(item.PNGData) : null,
                RawBase64 = includeRaw && (!item.IsValid || item.PNGData.Length == 0) ? Convert.ToBase64String(item.RawData) : (string?)null
            }).ToList();

            return Ok(new
            {
                FilePath = playgroundPath,
                SourcePath = sourcePath,
                SourceLocation = sourceLocation,
                WorkingLocation = "playground",
                FileType = displayName,
                TotalFound = result.Count,
                ValidImages = result.Count(r => r.IsValid),
                Entries = result
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, $"Error reading {displayName}: {ex.Message}");
        }
    }

    [HttpGet("explore/fieldart")]
    public IActionResult GetFieldArt([FromQuery] bool includeRaw = false)
    {
        return LoadDatFile("FIELDART.dat", "Field Art (FIELDART.dat)", includeRaw);
    }

    [HttpGet("explore/uniforms")]
    public IActionResult GetUniforms([FromQuery] bool includeRaw = false)
    {
        return LoadDatFile("UNIFORMS.dat", "Uniforms (UNIFORMS.dat)", includeRaw);
    }

    [HttpGet("explore/logo-slivers")]
    public IActionResult GetLogoSlivers([FromQuery] bool includeRaw = false)
    {
        return LoadDatFile("UIS_LIB_LOGO_SLIVERS.dat", "Logo Slivers (UIS_LIB_LOGO_SLIVERS.dat)", includeRaw);
    }

    [HttpGet("explore/fe-backgrounds")]
    public IActionResult GetFEBackgrounds([FromQuery] bool includeRaw = false)
    {
        return LoadDatFile("UIS_LIB_FE_BACKGROUNDS.dat", "FE Backgrounds (UIS_LIB_FE_BACKGROUNDS.dat)", includeRaw);
    }

    [HttpGet("explore/team-fonts")]
    public IActionResult GetTeamFonts([FromQuery] bool includeRaw = false)
    {
        return LoadDatFile("UIS_LIB_TEAM_FONTS.dat", "Team Fonts (UIS_LIB_TEAM_FONTS.dat)", includeRaw);
    }

    [HttpGet("explore/dat")]
    public IActionResult GetDatFile([FromQuery] string fileName, [FromQuery] bool includeRaw = false)
    {
        if (string.IsNullOrEmpty(fileName))
            return BadRequest("FileName is required.");

        var sanitizedName = Path.GetFileName(fileName);
        return LoadDatFile(sanitizedName, sanitizedName, includeRaw);
    }

    [HttpPut("edit/{fileName}")]
    public IActionResult EditFile(string fileName, [FromBody] EditFileRequest request)
    {
        if (string.IsNullOrEmpty(fileName))
            return BadRequest("FileName is required.");

        var sanitizedName = Path.GetFileName(fileName);
        var solutionRoot = Directory.GetParent(_env.ContentRootPath)?.FullName ?? _env.ContentRootPath;
        var filePath = Path.Combine(solutionRoot, sanitizedName);

        if (!System.IO.File.Exists(filePath))
            return NotFound($"{sanitizedName} not found: {filePath}");

        try
        {
            var editor = new DatFileEditor(filePath);
            editor.ReplaceImage(request.Index, request.Data);
            editor.Save();
            return Ok(new { success = true, message = $"Entry {request.Index} updated" });
        }
        catch (Exception ex)
        {
            return StatusCode(500, $"Error editing file: {ex.Message}");
        }
    }

    /// <summary>
    /// Replace an image in a .dat file with a new PNG.
    /// Creates a copy of the original file (filename_edit.dat) and modifies the copy.
    /// Supports resize modes: "none" (keep original size), "fit" (stretch to target), "crop" (extract region).
    /// </summary>
    [HttpPost("replace-image")]
    [DisableRequestSizeLimit]
    public async Task<IActionResult> ReplaceImage(
        [FromForm] string datFileName,
        [FromForm] int entryIndex,
        [FromForm] int? mipmapLevels,
        [FromForm] string? resizeMode,       // "none", "fit", "crop"
        [FromForm] int? targetWidth,         // Target width (for fit mode or override)
        [FromForm] int? targetHeight,        // Target height (for fit mode or override)
        [FromForm] int? cropX,               // Crop region start X
        [FromForm] int? cropY,               // Crop region start Y
        [FromForm] int? cropWidth,           // Crop region width
        [FromForm] int? cropHeight,          // Crop region height
        IFormFile pngFile)
    {
        try
        {
            // Validate inputs
            if (string.IsNullOrEmpty(datFileName))
                return BadRequest("datFileName is required.");

            if (pngFile == null || pngFile.Length == 0)
                return BadRequest("PNG file is required.");

            var sanitizedDatName = Path.GetFileName(datFileName);

            // Resolve the file using the same logic as playground/workspace loading
            var originalDatPath = ResolvePlaygroundPath(sanitizedDatName);
            if (originalDatPath == null)
                return NotFound($"DAT file not found: {sanitizedDatName}");

            Console.WriteLine($"[REPLACE] Resolved {sanitizedDatName} to: {originalDatPath}");

            // Determine output path - save back to the same file if it's a playground copy,
            // otherwise create a playground copy for non-destructive editing
            var playgroundDir = Path.Combine(_env.ContentRootPath, "playground");
            if (!Directory.Exists(playgroundDir))
                Directory.CreateDirectory(playgroundDir);

            var nameWithoutExt = Path.GetFileNameWithoutExtension(sanitizedDatName);
            var extension = Path.GetExtension(sanitizedDatName);
            string editDatPath;
            string editDatName;

            if (originalDatPath.Contains("_playground") || originalDatPath.Contains(Path.Combine("playground", "")))
            {
                // Already a playground file - edit in-place
                editDatPath = originalDatPath;
                editDatName = Path.GetFileName(originalDatPath);
            }
            else
            {
                // Create a playground copy for non-destructive editing
                var baseName = nameWithoutExt.Replace("_playground", "");
                editDatName = $"{baseName}_playground{extension}";
                editDatPath = Path.Combine(playgroundDir, editDatName);
                System.IO.File.Copy(originalDatPath, editDatPath, overwrite: true);
                Console.WriteLine($"[REPLACE] Created playground copy: {editDatPath}");
            }

            // Save uploaded PNG to temp location
            var uploadsPath = Path.Combine(_env.ContentRootPath, "uploads");
            if (!Directory.Exists(uploadsPath))
                Directory.CreateDirectory(uploadsPath);

            var tempPngPath = Path.Combine(uploadsPath, $"temp_{Guid.NewGuid()}.png");
            await using (var stream = new FileStream(tempPngPath, FileMode.Create))
            {
                await pngFile.CopyToAsync(stream);
            }

            try
            {
                // Get original image dimensions from the existing entry
                var explorer = new DatFileExplorer(editDatPath);
                var datEntries = explorer.GetEntries();

                if (entryIndex < 0 || entryIndex >= datEntries.Count)
                {
                    return BadRequest($"Entry index {entryIndex} is out of range (0-{datEntries.Count - 1})");
                }

                var originalImageEntry = datEntries[entryIndex];
                int originalWidth = originalImageEntry.Width;
                int originalHeight = originalImageEntry.Height;

                // Read the original entry's mipmap count from MMAP header (offset 0x0E, 2 bytes)
                int originalMipmapCount = 1;
                var origRawData = originalImageEntry.RawData.Length > 0 ? originalImageEntry.RawData : originalImageEntry.PNGData;
                // Get raw MMAP bytes from the TERF entry directly
                var origTerfEntry = TerfReader.ReadEntry(editDatPath, entryIndex);
                if (origTerfEntry.Data.Length >= 0x10 &&
                    origTerfEntry.Data[0] == (byte)'M' && origTerfEntry.Data[1] == (byte)'M' &&
                    origTerfEntry.Data[2] == (byte)'A' && origTerfEntry.Data[3] == (byte)'P')
                {
                    originalMipmapCount = BitConverter.ToInt16(origTerfEntry.Data, 0x0E);
                    if (originalMipmapCount <= 0 || originalMipmapCount > 16) originalMipmapCount = 1;
                }
                Console.WriteLine($"[REPLACE] Original entry: {originalWidth}x{originalHeight}, {originalMipmapCount} mipmap(s), {origTerfEntry.Data.Length} bytes");

                // Load and process the PNG
                using var image = Image.Load<Rgba32>(tempPngPath);
                Console.WriteLine($"[REPLACE] Loaded PNG: {image.Width}x{image.Height}");

                // Apply resize/crop based on mode
                string mode = resizeMode?.ToLower() ?? "none";

                if (mode == "fit")
                {
                    // Resize to match original entry dimensions (or specified target)
                    int tgtWidth = targetWidth ?? originalWidth;
                    int tgtHeight = targetHeight ?? originalHeight;

                    if (tgtWidth > 0 && tgtHeight > 0)
                    {
                        image.Mutate(x => x.Resize(tgtWidth, tgtHeight));
                        Console.WriteLine($"[REPLACE] Resized (fit) to {tgtWidth}x{tgtHeight}");
                    }
                }
                else if (mode == "crop")
                {
                    // Crop a region from the image
                    int cx = cropX ?? 0;
                    int cy = cropY ?? 0;
                    int cw = cropWidth ?? (targetWidth ?? originalWidth);
                    int ch = cropHeight ?? (targetHeight ?? originalHeight);

                    // Clamp crop region to image bounds
                    cx = Math.Max(0, Math.Min(cx, image.Width - 1));
                    cy = Math.Max(0, Math.Min(cy, image.Height - 1));
                    cw = Math.Min(cw, image.Width - cx);
                    ch = Math.Min(ch, image.Height - cy);

                    if (cw > 0 && ch > 0)
                    {
                        image.Mutate(x => x.Crop(new Rectangle(cx, cy, cw, ch)));
                        Console.WriteLine($"[REPLACE] Cropped region ({cx},{cy}) {cw}x{ch}");
                    }
                }
                // mode == "none" - use image as-is

                Console.WriteLine($"[REPLACE] Final dimensions: {image.Width}x{image.Height}");

                // Use template-based approach (falls back to Write() automatically)
                int mipLevels = mipmapLevels ?? originalMipmapCount;
                var (mmapData, usedTemplate) = MMAPWriter.WriteWithTemplateFallback(
                    origTerfEntry.Data, image, mipLevels);
                Console.WriteLine($"[REPLACE] MMAP: {mmapData.Length} bytes (template={usedTemplate})");

                // Load the edit file and replace the entry
                var editor = new DatFileEditor(editDatPath);
                var entries = editor.GetEntries();

                var originalEntry = entries[entryIndex];
                Console.WriteLine($"[REPLACE] Original entry {entryIndex}: {originalEntry.Data.Length} bytes");

                // Replace the entry with new MMAP data (uncompressed, algo=0)
                editor.ReplaceImage(entryIndex, mmapData);
                editor.Save(editDatPath);
                Console.WriteLine($"[REPLACE] Saved modified file to {editDatPath}");

                return Ok(new
                {
                    success = true,
                    message = $"Entry {entryIndex} replaced successfully",
                    originalFile = sanitizedDatName,
                    editedFile = editDatName,
                    editedFilePath = editDatPath,
                    entryIndex = entryIndex,
                    originalSize = originalEntry.Data.Length,
                    newSize = mmapData.Length,
                    originalDimensions = new { width = originalWidth, height = originalHeight },
                    newDimensions = new { width = image.Width, height = image.Height },
                    resizeMode = mode,
                    usedTemplate
                });
            }
            finally
            {
                // Clean up temp PNG file
                if (System.IO.File.Exists(tempPngPath))
                {
                    System.IO.File.Delete(tempPngPath);
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[REPLACE] Error: {ex.Message}\n{ex.StackTrace}");
            return StatusCode(500, $"Error replacing image: {ex.Message}");
        }
    }

    /// <summary>
    /// Get the path to the edited version of a .dat file (if it exists).
    /// </summary>
    [HttpGet("edit-status/{fileName}")]
    public IActionResult GetEditStatus(string fileName)
    {
        var sanitizedName = Path.GetFileName(fileName);
        var solutionRoot = Directory.GetParent(_env.ContentRootPath)?.FullName ?? _env.ContentRootPath;

        var nameWithoutExt = Path.GetFileNameWithoutExtension(sanitizedName);
        var extension = Path.GetExtension(sanitizedName);
        var editDatName = $"{nameWithoutExt}_edit{extension}";
        var editDatPath = Path.Combine(solutionRoot, editDatName);
        var originalDatPath = Path.Combine(solutionRoot, sanitizedName);

        return Ok(new
        {
            originalFile = sanitizedName,
            originalExists = System.IO.File.Exists(originalDatPath),
            editedFile = editDatName,
            editedExists = System.IO.File.Exists(editDatPath),
            editedFilePath = editDatPath
        });
    }

    /// <summary>
    /// Load the edited version of a .dat file for viewing.
    /// </summary>
    [HttpGet("explore/edited/{fileName}")]
    public IActionResult GetEditedDatFile(string fileName, [FromQuery] bool includeRaw = false)
    {
        var sanitizedName = Path.GetFileName(fileName);
        var nameWithoutExt = Path.GetFileNameWithoutExtension(sanitizedName);
        var extension = Path.GetExtension(sanitizedName);
        var editDatName = $"{nameWithoutExt}_edit{extension}";

        return LoadDatFile(editDatName, $"Edited: {editDatName}", includeRaw);
    }

    /// <summary>
    /// Load a specific file from the playground directory.
    /// Handles both original names (will look for _playground version) and explicit _playground names.
    /// </summary>
    [HttpGet("explore/playground/{fileName}")]
    public IActionResult GetPlaygroundDatFile(string fileName, [FromQuery] bool includeRaw = false)
    {
        var sanitizedName = Path.GetFileName(fileName);
        var playgroundDir = Path.Combine(_env.ContentRootPath, "playground");
        var samplesDir = Path.Combine(_env.ContentRootPath, "samples");

        // Ensure playground directory exists
        if (!Directory.Exists(playgroundDir))
            Directory.CreateDirectory(playgroundDir);

        // Determine if this is already a _playground file or an original
        string playgroundPath;
        string displayName;

        if (sanitizedName.Contains("_playground"))
        {
            // Already a playground filename - use directly
            playgroundPath = Path.Combine(playgroundDir, sanitizedName);
            displayName = $"Working Copy: {sanitizedName}";
        }
        else
        {
            // Convert to playground filename
            var nameWithoutExt = Path.GetFileNameWithoutExtension(sanitizedName);
            var extension = Path.GetExtension(sanitizedName);
            var playgroundFileName = $"{nameWithoutExt}_playground{extension}";
            playgroundPath = Path.Combine(playgroundDir, playgroundFileName);
            displayName = $"Working Copy: {playgroundFileName}";
        }

        // If playground file doesn't exist, try workspace directory, then samples
        if (!System.IO.File.Exists(playgroundPath))
        {
            // Check active workspace directory
            var originalName = sanitizedName.Replace("_playground", "");
            if (_workspaceService.HasActiveWorkspace && _workspaceService.WorkspaceDirectory != null)
            {
                var workspacePath = Path.Combine(_workspaceService.WorkspaceDirectory, originalName);
                if (System.IO.File.Exists(workspacePath))
                {
                    // Use workspace file directly (no copy needed)
                    playgroundPath = workspacePath;
                    displayName = $"Workspace: {originalName}";
                    Console.WriteLine($"[PLAYGROUND] Using workspace file: {workspacePath}");
                }
            }

            // Fall back to samples if still not found
            if (!System.IO.File.Exists(playgroundPath))
            {
                var samplesPath = Path.Combine(samplesDir, originalName);

                if (System.IO.File.Exists(samplesPath))
                {
                    Console.WriteLine($"[PLAYGROUND] Creating playground copy from samples: {playgroundPath}");
                    System.IO.File.Copy(samplesPath, playgroundPath, true);
                }
                else
                {
                    return NotFound($"Playground file not found and no source available: {sanitizedName}");
                }
            }
        }

        Console.WriteLine($"[PLAYGROUND] Loading: {playgroundPath}");

        try
        {
            var explorer = new DatFileExplorer(playgroundPath);
            var entries = explorer.GetEntries();
            Console.WriteLine($"[PLAYGROUND] Got {entries.Count} entries");

            var result = entries.Where(e => e.IsValid || e.PNGData.Length > 0).Select(item => new
            {
                Index = item.Index,
                Size = item.Size,
                Format = item.Format,
                Width = item.Width,
                Height = item.Height,
                IsValid = item.IsValid,
                ErrorMessage = item.ErrorMessage,
                PNGBase64 = item.PNGData.Length > 0 ? Convert.ToBase64String(item.PNGData) : null,
                RawBase64 = includeRaw && (!item.IsValid || item.PNGData.Length == 0) ? Convert.ToBase64String(item.RawData) : (string?)null
            }).ToList();

            return Ok(new
            {
                FilePath = playgroundPath,
                FileName = Path.GetFileName(playgroundPath),
                WorkingLocation = "playground",
                FileType = displayName,
                TotalFound = result.Count,
                ValidImages = result.Count(r => r.IsValid),
                IsPlayground = true,
                Entries = result
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, $"Error reading playground file: {ex.Message}");
        }
    }

    /// <summary>
    /// Get lightweight metadata for all entries in a .dat file without loading image data.
    /// Uses TerfReader.ReadMetadataOnly() + header peeking for instant response on large files.
    /// </summary>
    [HttpGet("explore/playground/{fileName}/metadata")]
    public IActionResult GetPlaygroundMetadata(string fileName)
    {
        var sanitizedName = Path.GetFileName(fileName);

        // Resolve the file path (same logic as GetPlaygroundDatFile)
        string? filePath = ResolvePlaygroundPath(sanitizedName);
        if (filePath == null)
            return NotFound($"File not found: {sanitizedName}");

        try
        {
            var (entries, dataChunkStart) = TerfReader.ReadMetadataOnly(filePath);
            var result = new List<object>();

            // Open file once to peek at header bytes for format detection
            using var fs = System.IO.File.OpenRead(filePath);
            using var reader = new BinaryReader(fs);

            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                bool isCompressed = entry.Algo != 0;
                int effectiveSize = isCompressed ? entry.DecompressedSize : entry.Size;
                bool isEmpty = entry.Size == 0;

                string format = "Unknown";
                int? width = null, height = null;

                if (isEmpty)
                {
                    format = "Empty";
                }
                else if (!isCompressed && dataChunkStart > 0 && entry.Size > 0)
                {
                    // Read first 64 bytes to detect format
                    var absoluteOffset = dataChunkStart + entry.Offset;
                    if (absoluteOffset < fs.Length)
                    {
                        reader.BaseStream.Seek(absoluteOffset, SeekOrigin.Begin);
                        int bytesToRead = Math.Min(64, entry.Size);
                        var headerBytes = reader.ReadBytes(bytesToRead);

                        if (headerBytes.Length >= 4)
                        {
                            // DDS: "DDS " magic
                            if (headerBytes[0] == 'D' && headerBytes[1] == 'D' && headerBytes[2] == 'S' && headerBytes[3] == ' ')
                            {
                                format = "DDS";
                                // DDS header: height at offset 12, width at offset 16
                                if (headerBytes.Length >= 20)
                                {
                                    height = BitConverter.ToInt32(headerBytes, 12);
                                    width = BitConverter.ToInt32(headerBytes, 16);
                                }
                            }
                            // MMAP: "MMAP" magic
                            else if (headerBytes[0] == 'M' && headerBytes[1] == 'M' && headerBytes[2] == 'A' && headerBytes[3] == 'P')
                            {
                                format = "MMAP";
                                // MMAP: width at 0x28, height at 0x2A
                                if (headerBytes.Length >= 0x2C)
                                {
                                    width = BitConverter.ToUInt16(headerBytes, 0x28);
                                    height = BitConverter.ToUInt16(headerBytes, 0x2A);
                                }
                            }
                            // EA Shape: 00 01 02 03
                            else if (headerBytes[0] == 0x00 && headerBytes[1] == 0x01 && headerBytes[2] == 0x02 && headerBytes[3] == 0x03)
                            {
                                format = "EA Shape";
                                // EA Shape: width at 0x20, height at 0x22
                                if (headerBytes.Length >= 0x24)
                                {
                                    width = BitConverter.ToUInt16(headerBytes, 0x20);
                                    height = BitConverter.ToUInt16(headerBytes, 0x22);
                                }
                            }
                            // TDB: "DB" magic
                            else if (headerBytes[0] == 'D' && headerBytes[1] == 'B')
                            {
                                format = "TDB";
                            }
                            // FSH: scan for "FSH" in first 64 bytes
                            else
                            {
                                for (int k = 0; k < headerBytes.Length - 2; k++)
                                {
                                    if (headerBytes[k] == 0x46 && headerBytes[k + 1] == 0x53 && headerBytes[k + 2] == 0x48)
                                    {
                                        format = "FSH";
                                        break;
                                    }
                                }
                            }
                        }
                    }
                }
                else if (isCompressed)
                {
                    format = "Compressed";
                }

                result.Add(new
                {
                    index = i,
                    size = effectiveSize,
                    compressedSize = entry.Size,
                    decompressedSize = entry.DecompressedSize,
                    format,
                    width,
                    height,
                    isCompressed,
                    algo = entry.Algo
                });
            }

            return Ok(new
            {
                fileName = Path.GetFileName(filePath),
                filePath,
                entryCount = entries.Count,
                entries = result
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, $"Error reading metadata: {ex.Message}");
        }
    }

    /// <summary>
    /// Load a single entry from a .dat file on-demand, returning full PNG data.
    /// Uses TerfReader.ReadEntry() for efficient single-entry loading.
    /// </summary>
    [HttpGet("explore/playground/{fileName}/entry/{index:int}")]
    public IActionResult GetPlaygroundEntry(string fileName, int index)
    {
        var sanitizedName = Path.GetFileName(fileName);

        string? filePath = ResolvePlaygroundPath(sanitizedName);
        if (filePath == null)
            return NotFound($"File not found: {sanitizedName}");

        try
        {
            var entry = TerfReader.ReadEntry(filePath, index);
            var explorer = new DatFileExplorer(filePath);
            var parsed = explorer.ParseEntry(entry.Data, index);

            return Ok(new
            {
                index = parsed.Index,
                size = parsed.Size,
                format = parsed.Format,
                width = parsed.Width,
                height = parsed.Height,
                isValid = parsed.IsValid,
                errorMessage = parsed.ErrorMessage,
                pngBase64 = parsed.PNGData.Length > 0 ? Convert.ToBase64String(parsed.PNGData) : null
            });
        }
        catch (ArgumentOutOfRangeException)
        {
            return BadRequest($"Entry index {index} is out of range");
        }
        catch (Exception ex)
        {
            return StatusCode(500, $"Error reading entry {index}: {ex.Message}");
        }
    }

    /// <summary>
    /// Resolves a filename to the actual file path, checking playground, workspace, and samples directories.
    /// </summary>
    private string? ResolvePlaygroundPath(string sanitizedName)
    {
        var playgroundDir = Path.Combine(_env.ContentRootPath, "playground");
        var samplesDir = Path.Combine(_env.ContentRootPath, "samples");

        if (!Directory.Exists(playgroundDir))
            Directory.CreateDirectory(playgroundDir);

        string playgroundPath;
        if (sanitizedName.Contains("_playground"))
        {
            playgroundPath = Path.Combine(playgroundDir, sanitizedName);
        }
        else
        {
            var nameWithoutExt = Path.GetFileNameWithoutExtension(sanitizedName);
            var extension = Path.GetExtension(sanitizedName);
            playgroundPath = Path.Combine(playgroundDir, $"{nameWithoutExt}_playground{extension}");
        }

        if (System.IO.File.Exists(playgroundPath))
            return playgroundPath;

        // Check workspace directory
        var originalName = sanitizedName.Replace("_playground", "");
        if (_workspaceService.HasActiveWorkspace && _workspaceService.WorkspaceDirectory != null)
        {
            var workspacePath = Path.Combine(_workspaceService.WorkspaceDirectory, originalName);
            if (System.IO.File.Exists(workspacePath))
                return workspacePath;
        }

        // Fall back to samples
        var samplesPath = Path.Combine(samplesDir, originalName);
        if (System.IO.File.Exists(samplesPath))
        {
            // Copy to playground first
            System.IO.File.Copy(samplesPath, playgroundPath, true);
            return playgroundPath;
        }

        return null;
    }

    #region Session-Based File Management

    private string GetSessionsPath() => Path.Combine(_env.ContentRootPath, "sessions");

    private string GetSessionPath(string sessionId) => Path.Combine(GetSessionsPath(), sessionId);

    /// <summary>
    /// Create a new editing session for a file.
    /// Returns a session ID that can be used to track modifications.
    /// </summary>
    [HttpPost("sessions/create")]
    public IActionResult CreateSession([FromBody] CreateSessionRequest request)
    {
        try
        {
            var sessionId = Guid.NewGuid().ToString("N")[..12]; // Short unique ID
            var sessionPath = GetSessionPath(sessionId);
            var originalsPath = Path.Combine(sessionPath, "originals");
            var modifiedPath = Path.Combine(sessionPath, "modified");

            Directory.CreateDirectory(originalsPath);
            Directory.CreateDirectory(modifiedPath);

            // Find the source file
            var solutionRoot = Directory.GetParent(_env.ContentRootPath)?.FullName ?? _env.ContentRootPath;
            string sourceFilePath;

            if (!string.IsNullOrEmpty(request.UploadedFileName))
            {
                // User uploaded a file - look in uploads folder
                sourceFilePath = Path.Combine(_env.ContentRootPath, "uploads", request.UploadedFileName);
            }
            else
            {
                // Local file from solution root
                sourceFilePath = Path.Combine(solutionRoot, request.FileName);
            }

            if (!System.IO.File.Exists(sourceFilePath))
                return NotFound($"Source file not found: {request.FileName}");

            // Copy original to session's originals folder
            var originalFileName = Path.GetFileName(sourceFilePath);
            var originalFilePath = Path.Combine(originalsPath, originalFileName);
            System.IO.File.Copy(sourceFilePath, originalFilePath, overwrite: true);

            // Create session metadata
            var metadata = new
            {
                sessionId,
                createdAt = DateTime.UtcNow,
                originalFileName,
                sourceType = string.IsNullOrEmpty(request.UploadedFileName) ? "local" : "uploaded"
            };

            var metadataPath = Path.Combine(sessionPath, "session.json");
            System.IO.File.WriteAllText(metadataPath, System.Text.Json.JsonSerializer.Serialize(metadata));

            Console.WriteLine($"[SESSION] Created session {sessionId} for {originalFileName}");

            return Ok(new
            {
                sessionId,
                originalFileName,
                originalFilePath,
                sessionPath
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, $"Error creating session: {ex.Message}");
        }
    }

    /// <summary>
    /// List all editing sessions.
    /// </summary>
    [HttpGet("sessions")]
    public IActionResult ListSessions()
    {
        try
        {
            var sessionsPath = GetSessionsPath();
            if (!Directory.Exists(sessionsPath))
                return Ok(new { sessions = new List<object>() });

            var sessions = new List<object>();
            foreach (var sessionDir in Directory.GetDirectories(sessionsPath))
            {
                var sessionId = Path.GetFileName(sessionDir);
                var metadataPath = Path.Combine(sessionDir, "session.json");

                if (System.IO.File.Exists(metadataPath))
                {
                    var metadata = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object>>(
                        System.IO.File.ReadAllText(metadataPath));

                    var modifiedPath = Path.Combine(sessionDir, "modified");
                    var versions = new List<object>();

                    if (Directory.Exists(modifiedPath))
                    {
                        var files = Directory.GetFiles(modifiedPath, "*.dat")
                            .OrderBy(f => System.IO.File.GetCreationTime(f))
                            .ToList();

                        for (int i = 0; i < files.Count; i++)
                        {
                            var fileInfo = new FileInfo(files[i]);
                            versions.Add(new
                            {
                                version = i + 1,
                                fileName = fileInfo.Name,
                                createdAt = fileInfo.CreationTime,
                                fileSize = fileInfo.Length
                            });
                        }
                    }

                    sessions.Add(new
                    {
                        sessionId,
                        metadata,
                        versionCount = versions.Count,
                        versions
                    });
                }
            }

            return Ok(new { sessions });
        }
        catch (Exception ex)
        {
            return StatusCode(500, $"Error listing sessions: {ex.Message}");
        }
    }

    /// <summary>
    /// Get details about a specific session.
    /// </summary>
    [HttpGet("sessions/{sessionId}")]
    public IActionResult GetSession(string sessionId)
    {
        try
        {
            var sessionPath = GetSessionPath(sessionId);
            if (!Directory.Exists(sessionPath))
                return NotFound($"Session not found: {sessionId}");

            var metadataPath = Path.Combine(sessionPath, "session.json");
            var metadata = System.IO.File.Exists(metadataPath)
                ? System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object>>(
                    System.IO.File.ReadAllText(metadataPath))
                : new Dictionary<string, object>();

            var originalsPath = Path.Combine(sessionPath, "originals");
            var modifiedPath = Path.Combine(sessionPath, "modified");

            var originals = Directory.Exists(originalsPath)
                ? Directory.GetFiles(originalsPath).Select(f => new FileInfo(f)).Select(fi => (object)new
                {
                    fileName = fi.Name,
                    fileSize = fi.Length,
                    createdAt = fi.CreationTime
                }).ToList()
                : new List<object>();

            var modified = Directory.Exists(modifiedPath)
                ? Directory.GetFiles(modifiedPath, "*.dat")
                    .OrderBy(f => System.IO.File.GetCreationTime(f))
                    .Select((f, idx) => new FileInfo(f))
                    .Select((fi, idx) => (object)new
                    {
                        version = idx + 1,
                        fileName = fi.Name,
                        fileSize = fi.Length,
                        createdAt = fi.CreationTime
                    }).ToList()
                : new List<object>();

            return Ok(new
            {
                sessionId,
                metadata,
                originals,
                modified
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, $"Error getting session: {ex.Message}");
        }
    }

    /// <summary>
    /// Replace an image within a session, creating a new version.
    /// </summary>
    [HttpPost("sessions/{sessionId}/replace-image")]
    [DisableRequestSizeLimit]
    public async Task<IActionResult> ReplaceImageInSession(
        string sessionId,
        [FromForm] int entryIndex,
        [FromForm] int? mipmapLevels,
        [FromForm] string? resizeMode,
        [FromForm] int? targetWidth,
        [FromForm] int? targetHeight,
        [FromForm] int? cropX,
        [FromForm] int? cropY,
        [FromForm] int? cropWidth,
        [FromForm] int? cropHeight,
        [FromForm] int? baseVersion, // Which version to modify (null = latest or original)
        IFormFile pngFile)
    {
        try
        {
            var sessionPath = GetSessionPath(sessionId);
            if (!Directory.Exists(sessionPath))
                return NotFound($"Session not found: {sessionId}");

            if (pngFile == null || pngFile.Length == 0)
                return BadRequest("PNG file is required.");

            var originalsPath = Path.Combine(sessionPath, "originals");
            var modifiedPath = Path.Combine(sessionPath, "modified");

            // Find the source file (base version or original)
            string sourceFilePath;
            if (baseVersion.HasValue && baseVersion.Value > 0)
            {
                // Use specific version
                var versionFiles = Directory.GetFiles(modifiedPath, "*.dat")
                    .OrderBy(f => System.IO.File.GetCreationTime(f))
                    .ToList();

                if (baseVersion.Value > versionFiles.Count)
                    return BadRequest($"Version {baseVersion.Value} not found");

                sourceFilePath = versionFiles[baseVersion.Value - 1];
            }
            else
            {
                // Check for latest modified version, otherwise use original
                var latestModified = Directory.GetFiles(modifiedPath, "*.dat")
                    .OrderByDescending(f => System.IO.File.GetCreationTime(f))
                    .FirstOrDefault();

                if (latestModified != null)
                {
                    sourceFilePath = latestModified;
                }
                else
                {
                    // Use original
                    var originalFile = Directory.GetFiles(originalsPath, "*.dat").FirstOrDefault();
                    if (originalFile == null)
                        return NotFound("No original file found in session");
                    sourceFilePath = originalFile;
                }
            }

            // Determine next version number
            var existingVersions = Directory.GetFiles(modifiedPath, "*.dat").Length;
            var nextVersion = existingVersions + 1;

            // Create new version filename
            var originalFileName = Path.GetFileNameWithoutExtension(Directory.GetFiles(originalsPath, "*.dat").First());
            var newVersionFileName = $"{originalFileName}_v{nextVersion}.dat";
            var newVersionPath = Path.Combine(modifiedPath, newVersionFileName);

            // Copy source to new version
            System.IO.File.Copy(sourceFilePath, newVersionPath, overwrite: false);
            Console.WriteLine($"[SESSION] Created version {nextVersion} from {Path.GetFileName(sourceFilePath)}");

            // Save uploaded PNG to temp location
            var tempPngPath = Path.Combine(_env.ContentRootPath, "uploads", $"temp_{Guid.NewGuid()}.png");
            await using (var stream = new FileStream(tempPngPath, FileMode.Create))
            {
                await pngFile.CopyToAsync(stream);
            }

            try
            {
                // Get original image dimensions
                var explorer = new DatFileExplorer(newVersionPath);
                var datEntries = explorer.GetEntries();

                if (entryIndex < 0 || entryIndex >= datEntries.Count)
                    return BadRequest($"Entry index {entryIndex} is out of range");

                var originalImageEntry = datEntries[entryIndex];
                int originalWidth = originalImageEntry.Width;
                int originalHeight = originalImageEntry.Height;

                // Read original TERF entry for template-based replacement
                var origTerfEntry = TerfReader.ReadEntry(newVersionPath, entryIndex);
                int originalMipmapCount = 1;
                if (origTerfEntry.Data.Length >= 0x10 &&
                    origTerfEntry.Data[0] == (byte)'M' && origTerfEntry.Data[1] == (byte)'M' &&
                    origTerfEntry.Data[2] == (byte)'A' && origTerfEntry.Data[3] == (byte)'P')
                {
                    originalMipmapCount = BitConverter.ToInt16(origTerfEntry.Data, 0x0E);
                    if (originalMipmapCount <= 0 || originalMipmapCount > 16) originalMipmapCount = 1;
                }
                Console.WriteLine($"[SESSION] Original entry: {originalWidth}x{originalHeight}, {originalMipmapCount} mipmap(s)");

                // Load and process the PNG
                using var image = Image.Load<Rgba32>(tempPngPath);

                // Apply resize/crop
                string mode = resizeMode?.ToLower() ?? "none";
                if (mode == "fit")
                {
                    int tgtWidth = targetWidth ?? originalWidth;
                    int tgtHeight = targetHeight ?? originalHeight;
                    if (tgtWidth > 0 && tgtHeight > 0)
                        image.Mutate(x => x.Resize(tgtWidth, tgtHeight));
                }
                else if (mode == "crop")
                {
                    int cx = cropX ?? 0;
                    int cy = cropY ?? 0;
                    int cw = cropWidth ?? originalWidth;
                    int ch = cropHeight ?? originalHeight;
                    cx = Math.Max(0, Math.Min(cx, image.Width - 1));
                    cy = Math.Max(0, Math.Min(cy, image.Height - 1));
                    cw = Math.Min(cw, image.Width - cx);
                    ch = Math.Min(ch, image.Height - cy);
                    if (cw > 0 && ch > 0)
                        image.Mutate(x => x.Crop(new Rectangle(cx, cy, cw, ch)));
                }

                // Use template-based approach (falls back to Write() automatically)
                int mipLevels = mipmapLevels ?? originalMipmapCount;
                var (mmapData, usedTemplate) = MMAPWriter.WriteWithTemplateFallback(
                    origTerfEntry.Data, image, mipLevels);
                Console.WriteLine($"[SESSION] MMAP: {mmapData.Length} bytes (template={usedTemplate})");

                // Replace the entry
                var editor = new DatFileEditor(newVersionPath);
                editor.ReplaceImage(entryIndex, mmapData);
                editor.Save(newVersionPath);

                var fileInfo = new FileInfo(newVersionPath);

                return Ok(new
                {
                    success = true,
                    sessionId,
                    version = nextVersion,
                    fileName = newVersionFileName,
                    filePath = newVersionPath,
                    fileSize = fileInfo.Length,
                    entryIndex,
                    originalDimensions = new { width = originalWidth, height = originalHeight },
                    newDimensions = new { width = image.Width, height = image.Height },
                    resizeMode = mode,
                    usedTemplate
                });
            }
            finally
            {
                if (System.IO.File.Exists(tempPngPath))
                    System.IO.File.Delete(tempPngPath);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SESSION] Error: {ex.Message}\n{ex.StackTrace}");
            return StatusCode(500, $"Error replacing image: {ex.Message}");
        }
    }

    /// <summary>
    /// Download a file from a session (original or specific version).
    /// </summary>
    [HttpGet("sessions/{sessionId}/download")]
    public IActionResult DownloadSessionFile(string sessionId, [FromQuery] int? version)
    {
        try
        {
            var sessionPath = GetSessionPath(sessionId);
            if (!Directory.Exists(sessionPath))
                return NotFound($"Session not found: {sessionId}");

            string filePath;
            string downloadFileName;

            if (version.HasValue && version.Value > 0)
            {
                // Download specific version
                var modifiedPath = Path.Combine(sessionPath, "modified");
                var versionFiles = Directory.GetFiles(modifiedPath, "*.dat")
                    .OrderBy(f => System.IO.File.GetCreationTime(f))
                    .ToList();

                if (version.Value > versionFiles.Count)
                    return NotFound($"Version {version.Value} not found");

                filePath = versionFiles[version.Value - 1];
                downloadFileName = Path.GetFileName(filePath);
            }
            else
            {
                // Download original
                var originalsPath = Path.Combine(sessionPath, "originals");
                var originalFile = Directory.GetFiles(originalsPath, "*.dat").FirstOrDefault();
                if (originalFile == null)
                    return NotFound("No original file found in session");

                filePath = originalFile;
                downloadFileName = Path.GetFileName(filePath);
            }

            var bytes = System.IO.File.ReadAllBytes(filePath);
            return File(bytes, "application/octet-stream", downloadFileName);
        }
        catch (Exception ex)
        {
            return StatusCode(500, $"Error downloading file: {ex.Message}");
        }
    }

    /// <summary>
    /// Download the latest modified version from a session.
    /// </summary>
    [HttpGet("sessions/{sessionId}/download/latest")]
    public IActionResult DownloadLatestVersion(string sessionId)
    {
        try
        {
            var sessionPath = GetSessionPath(sessionId);
            if (!Directory.Exists(sessionPath))
                return NotFound($"Session not found: {sessionId}");

            var modifiedPath = Path.Combine(sessionPath, "modified");
            var latestFile = Directory.GetFiles(modifiedPath, "*.dat")
                .OrderByDescending(f => System.IO.File.GetCreationTime(f))
                .FirstOrDefault();

            if (latestFile == null)
            {
                // No modifications - download original
                var originalsPath = Path.Combine(sessionPath, "originals");
                latestFile = Directory.GetFiles(originalsPath, "*.dat").FirstOrDefault();
                if (latestFile == null)
                    return NotFound("No files found in session");
            }

            var bytes = System.IO.File.ReadAllBytes(latestFile);
            return File(bytes, "application/octet-stream", Path.GetFileName(latestFile));
        }
        catch (Exception ex)
        {
            return StatusCode(500, $"Error downloading file: {ex.Message}");
        }
    }

    /// <summary>
    /// Explore a specific version from a session.
    /// </summary>
    [HttpGet("sessions/{sessionId}/explore")]
    public IActionResult ExploreSessionFile(string sessionId, [FromQuery] int? version, [FromQuery] bool includeRaw = false)
    {
        try
        {
            var sessionPath = GetSessionPath(sessionId);
            if (!Directory.Exists(sessionPath))
                return NotFound($"Session not found: {sessionId}");

            string filePath;
            string displayName;

            if (version.HasValue && version.Value > 0)
            {
                var modifiedPath = Path.Combine(sessionPath, "modified");
                var versionFiles = Directory.GetFiles(modifiedPath, "*.dat")
                    .OrderBy(f => System.IO.File.GetCreationTime(f))
                    .ToList();

                if (version.Value > versionFiles.Count)
                    return NotFound($"Version {version.Value} not found");

                filePath = versionFiles[version.Value - 1];
                displayName = $"Session {sessionId} - Version {version.Value}";
            }
            else
            {
                var originalsPath = Path.Combine(sessionPath, "originals");
                var originalFile = Directory.GetFiles(originalsPath, "*.dat").FirstOrDefault();
                if (originalFile == null)
                    return NotFound("No original file found in session");

                filePath = originalFile;
                displayName = $"Session {sessionId} - Original";
            }

            var explorer = new DatFileExplorer(filePath);
            var entries = explorer.GetEntries();

            var result = entries.Where(e => e.IsValid || e.PNGData.Length > 0).Select(item => new
            {
                Index = item.Index,
                Size = item.Size,
                Format = item.Format,
                Width = item.Width,
                Height = item.Height,
                IsValid = item.IsValid,
                ErrorMessage = item.ErrorMessage,
                PNGBase64 = item.PNGData.Length > 0 ? Convert.ToBase64String(item.PNGData) : null,
                RawBase64 = includeRaw && (!item.IsValid || item.PNGData.Length == 0) ? Convert.ToBase64String(item.RawData) : (string?)null
            }).ToList();

            return Ok(new
            {
                SessionId = sessionId,
                Version = version,
                FilePath = filePath,
                FileType = displayName,
                TotalFound = result.Count,
                ValidImages = result.Count(r => r.IsValid),
                Entries = result
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, $"Error exploring session file: {ex.Message}");
        }
    }

    /// <summary>
    /// Download any modified .dat file (non-session, legacy support).
    /// </summary>
    [HttpGet("download/{fileName}")]
    public IActionResult DownloadDatFile(string fileName)
    {
        try
        {
            var sanitizedName = Path.GetFileName(fileName);
            var solutionRoot = Directory.GetParent(_env.ContentRootPath)?.FullName ?? _env.ContentRootPath;
            var filePath = Path.Combine(solutionRoot, sanitizedName);

            if (!System.IO.File.Exists(filePath))
                return NotFound($"File not found: {sanitizedName}");

            var bytes = System.IO.File.ReadAllBytes(filePath);
            return File(bytes, "application/octet-stream", sanitizedName);
        }
        catch (Exception ex)
        {
            return StatusCode(500, $"Error downloading file: {ex.Message}");
        }
    }

    /// <summary>
    /// List all modified .dat files (non-session files with _edit suffix).
    /// </summary>
    [HttpGet("modified")]
    public IActionResult ListModifiedFiles()
    {
        try
        {
            var solutionRoot = Directory.GetParent(_env.ContentRootPath)?.FullName ?? _env.ContentRootPath;
            var editedFiles = Directory.GetFiles(solutionRoot, "*_edit.dat")
                .Select(f => new FileInfo(f))
                .Select(fi => new
                {
                    fileName = fi.Name,
                    originalFileName = fi.Name.Replace("_edit.dat", ".dat"),
                    fileSize = fi.Length,
                    lastModified = fi.LastWriteTime
                })
                .ToList();

            return Ok(new { modifiedFiles = editedFiles });
        }
        catch (Exception ex)
        {
            return StatusCode(500, $"Error listing modified files: {ex.Message}");
        }
    }

    #endregion
}

public record CreateSessionRequest(
    string FileName,
    string? UploadedFileName = null
);

public record EditFileRequest(
    int Index,
    byte[] Data
);

public record ReplaceImageRequest(
    string DatFileName,
    int EntryIndex,
    int? MipmapLevels
);

public record SessionInfo(
    string SessionId,
    DateTime CreatedAt,
    string OriginalFileName,
    List<VersionInfo> Versions
);

public record VersionInfo(
    int Version,
    string FileName,
    string FilePath,
    DateTime CreatedAt,
    long FileSize
);
