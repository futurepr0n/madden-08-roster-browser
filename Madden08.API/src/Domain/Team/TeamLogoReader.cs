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

    public record LogoResult(byte[] Data, string HeaderHex);

    public List<LogoResult> GetLogos()
    {
        if (!File.Exists(_path))
            throw new FileNotFoundException($"File not found: {_path}");

        var entries = TerfReader.Read(_path);
        var logos = new List<LogoResult>();

        foreach (var entry in entries)
        {
            var data = entry.Data;
            
            // Extract header hex for debugging (first 32 bytes)
            var headerLen = Math.Min(32, data.Length);
            var hex = BitConverter.ToString(data, 0, headerLen).Replace("-", " ");
            
            // Deep Scan for known signatures (FSH/DDS) in the first 2KB
            var scanLimit = Math.Min(2048, data.Length);
            int fshIndex = -1;
            int ddsIndex = -1;
            
            for(int k=0; k < scanLimit - 4; k++)
            {
                if (data[k] == 0x46 && data[k+1] == 0x53 && data[k+2] == 0x48) fshIndex = k;
                if (data[k] == 0x44 && data[k+1] == 0x44 && data[k+2] == 0x53) ddsIndex = k;
            }

            if (fshIndex >= 0) hex += $" [FSH found at {fshIndex}]";
            if (ddsIndex >= 0) hex += $" [DDS found at {ddsIndex}]";
            
            logos.Add(new LogoResult(data, hex));
        }
        
        return logos;
    }
}
