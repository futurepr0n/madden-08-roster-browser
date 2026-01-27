using Madden08.API.IO;
using Microsoft.AspNetCore.Mvc;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Madden08.Server.Controllers;

[Route("api/[controller]")]
[ApiController]
public class ImageEditController : ControllerBase
{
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
