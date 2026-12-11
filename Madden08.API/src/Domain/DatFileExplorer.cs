using Madden08.API.IO;

namespace Madden08.API.Domain;

public class DatFileExplorer
{
    private readonly string _path;

    public DatFileExplorer(string path)
    {
        _path = path;
    }

    public record FileEntryResult(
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

    public List<FileEntryResult> GetEntries()
    {
        if (!File.Exists(_path))
            throw new FileNotFoundException($"File not found: {_path}");

        var entries = TerfReader.Read(_path);
        var results = new List<FileEntryResult>();

        foreach (var entry in entries)
        {
            var data = entry.Data;
            var result = ParseEntry(data, entry.Index);
            results.Add(result);
        }

        return results;
    }

    /// <summary>
    /// Parse a single entry's raw bytes, detecting format (DDS/FSH/MMAP) and converting to PNG.
    /// </summary>
    public FileEntryResult ParseEntry(byte[] data, int index)
    {
        var ddsResult = DDSReader.Parse(data);
        if (ddsResult.IsValid && ddsResult.Image != null)
        {
            var ddsImage = ddsResult.Image;
            var converted = ImageConverter.ConvertDDS(ddsImage);
            return new FileEntryResult(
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

        var fshResult = FSHReader.Parse(data);
        if (fshResult.IsValid && fshResult.Images.Count > 0)
        {
            var fshImage = fshResult.Images[0];
            var converted = ImageConverter.ConvertFSH(fshImage);

            return new FileEntryResult(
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

        if (data.Length > 4 && data[0] == 'M' && data[1] == 'M' && data[2] == 'A' && data[3] == 'P')
        {
            var ddsData = MMAPReader.ConvertToDDS(data);
            if (ddsData != null)
            {
                var ddsResult2 = DDSReader.Parse(ddsData);
                if (ddsResult2.IsValid && ddsResult2.Image != null)
                {
                    var converted = ImageConverter.ConvertDDS(ddsResult2.Image);
                    return new FileEntryResult(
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

            var mmapResult = MMAPReader.Parse(data);
            if (mmapResult.IsValid)
            {
                var converted = ImageConverter.ConvertP8(mmapResult.PixelData, mmapResult.Palette, mmapResult.Width, mmapResult.Height, mmapResult.HasAlpha, swapRedBlue: true, compositeWithBlack: true);
                return new FileEntryResult(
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

        string errorDetail = "Format not recognized (Not DDS, FSH, or MMAP)";
        if (!ddsResult.IsValid && !string.IsNullOrEmpty(ddsResult.ErrorMessage))
        {
            errorDetail += $". DDS Error: {ddsResult.ErrorMessage}";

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

        return new FileEntryResult(
            index,
            data.Length,
            "Unknown / Raw",
            0,
            0,
            false,
            errorDetail,
            data,
            Array.Empty<byte>()
        );
    }
}
