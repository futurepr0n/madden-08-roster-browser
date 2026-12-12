using Madden08.API.IO;

namespace Madden08.Server.Services.ModKit;

/// <summary>
/// Replaces one entry of a TERF archive (e.g. DB_TEMPLATES.dat entry 5 = the roster the game uses).
/// Follows the TerfWriter rules proven with GAMEDATA: the changed entry is stored uncompressed, every other
/// entry keeps its original bytes. Safe when outPath == terfPath (written to a temp file, then swapped in).
/// </summary>
public static class TerfEntryWriter
{
    public static void ReplaceEntry(string terfPath, int entryIndex, byte[] newData, string outPath) =>
        ReplaceEntries(terfPath, new Dictionary<int, byte[]> { [entryIndex] = newData }, outPath);

    /// <summary>Replaces several entries in one pass; entries whose bytes equal the current ones keep their stored form.</summary>
    public static void ReplaceEntries(string terfPath, IReadOnlyDictionary<int, byte[]> replacements, string outPath)
    {
        var entries = TerfReader.Read(terfPath);
        foreach (var (entryIndex, newData) in replacements)
        {
            if (entryIndex < 0 || entryIndex >= entries.Count)
                throw new ArgumentOutOfRangeException(nameof(replacements), $"{terfPath} has {entries.Count} entries");
            entries[entryIndex] = entries[entryIndex] with { Data = newData };
        }

        var tmp = outPath + ".writing";
        try
        {
            TerfWriter.Write(tmp, entries, terfPath);
            if (File.Exists(outPath)) File.Replace(tmp, outPath, null);
            else File.Move(tmp, outPath);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }
}
