using System.Text;
using Madden08.API.IO;

namespace Madden08.API.Domain;

public class TeamLogoReader
{
    private readonly string _path;

    public TeamLogoReader(string path)
    {
        _path = path;
    }

    public record LogoResult(
        int Index,
        int Size,
        string Format,
        int Width,
        int Height,
        bool IsValid,
        string ErrorMessage,
        byte[] RawData,
        byte[] PNGData
    );

    public List<LogoResult> GetLogos()
    {
        if (!File.Exists(_path))
            throw new FileNotFoundException($"File not found: {_path}");

        var entries = TerfReader.Read(_path);
        var logos = new List<LogoResult>();

        foreach (var entry in entries)
        {
            var data = entry.Data;
            var logo = ParseLogoEntry(data, entry.Index);
            if (logo != null)
            {
                logos.Add(logo);
            }
        }

        return logos;
    }

    private LogoResult? ParseLogoEntry(byte[] data, int index)
    {
        // Try to parse as DDS first (most reliable format)
        var ddsResult = DDSReader.Parse(data);
        if (ddsResult.IsValid && ddsResult.Image != null)
        {
            var ddsImage = ddsResult.Image;
            var converted = ImageConverter.ConvertDDS(ddsImage);
            return new LogoResult(
                index,
                data.Length,
                $"DDS ({ddsImage.PixelFormat})",
                ddsImage.Width,
                ddsImage.Height,
                converted.Success,
                converted.ErrorMessage,
                data,
                converted.Success ? Convert.FromBase64String(converted.Base64PNG) : Array.Empty<byte>()
            );
        }

        // Try to parse as FSH
        var fshResult = FSHReader.Parse(data);
        if (fshResult.IsValid && fshResult.Images.Count > 0)
        {
            // ... (FSH logic)
            var fshImage = fshResult.Images[0];
            var converted = ImageConverter.ConvertFSH(fshImage);

            return new LogoResult(
                index,
                data.Length,
                $"FSH ({fshImage.PixelFormat})",
                fshImage.Width,
                fshImage.Height,
                converted.Success,
                converted.ErrorMessage,
                data,
                converted.Success ? Convert.FromBase64String(converted.Base64PNG) : Array.Empty<byte>()
            );
        }

        // Try to parse as MMAP - convert to DDS and use standard DDSReader pipeline
        if (data.Length > 4 && data[0] == 'M' && data[1] == 'M' && data[2] == 'A' && data[3] == 'P')
        {
            // Convert MMAP to standard DDS format
            var ddsData = MMAPReader.ConvertToDDS(data);
            if (ddsData != null)
            {
                var ddsResult2 = DDSReader.Parse(ddsData);
                if (ddsResult2.IsValid && ddsResult2.Image != null)
                {
                    var converted = ImageConverter.ConvertDDS(ddsResult2.Image);
                    return new LogoResult(
                        index,
                        data.Length,
                        $"MMAP→DDS (P8)",
                        ddsResult2.Image.Width,
                        ddsResult2.Image.Height,
                        converted.Success,
                        converted.ErrorMessage,
                        data,
                        converted.Success ? Convert.FromBase64String(converted.Base64PNG) : Array.Empty<byte>()
                    );
                }
            }

            // Fallback to direct MMAP parsing if conversion fails
            var mmapResult = MMAPReader.Parse(data);
            if (mmapResult.IsValid)
            {
               // MMAP palettes appear to be RGBA, so we swap R/B because ConvertP8 assumes BGRA (DDS standard)
               // Use compositeWithBlack to preserve gradient/shine effects while making backgrounds black
               var converted = ImageConverter.ConvertP8(mmapResult.PixelData, mmapResult.Palette, mmapResult.Width, mmapResult.Height, mmapResult.HasAlpha, swapRedBlue: true, compositeWithBlack: true);
               return new LogoResult(
                   index,
                   data.Length,
                   "MMAP (P8)",
                   mmapResult.Width,
                   mmapResult.Height,
                   converted.Success,
                   converted.ErrorMessage,
                   data,
                   converted.Success ? Convert.FromBase64String(converted.Base64PNG) : Array.Empty<byte>()
               );
            }
        }

        // If neither format is recognized, return a Raw/Unknown result
        // detail the DDS error if available
        string errorDetail = "Format not recognized (Not DDS or FSH)";
        if (!ddsResult.IsValid && !string.IsNullOrEmpty(ddsResult.ErrorMessage))
        {
            errorDetail += $". DDS Error: {ddsResult.ErrorMessage}";
            
            // Check if DDS magic exists elsewhere
            int ddsIndex = -1;
            for (int k = 0; k < Math.Min(128, data.Length - 4); k++)
            {
                if (data[k] == 0x44 && data[k + 1] == 0x44 && data[k + 2] == 0x53 && data[k + 3] == 0x20)
                {
                    ddsIndex = k;
                    break;
                }
            }
            if (ddsIndex >= 0) errorDetail += $". Found 'DDS ' at offset {ddsIndex}";
            else errorDetail += $". First 4 bytes: {BitConverter.ToString(data, 0, Math.Min(4, data.Length))}";
        }

        return new LogoResult(
            index,
            data.Length,
            "Unknown / Raw",
            0, // Width unknown
            0, // Height unknown
            false,
            errorDetail,
            data,
            Array.Empty<byte>()
        );
    }
}
