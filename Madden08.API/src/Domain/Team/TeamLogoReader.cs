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
            // Use the first (highest quality) image from the FSH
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

        // If neither format is recognized, return a Raw/Unknown result
        return new LogoResult(
            index,
            data.Length,
            "Unknown / Raw",
            0, // Width unknown
            0, // Height unknown
            false,
            "Format not recognized (Not DDS or FSH)",
            data,
            Array.Empty<byte>()
        );
    }
}
