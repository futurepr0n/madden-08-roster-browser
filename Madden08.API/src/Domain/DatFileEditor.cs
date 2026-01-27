using Madden08.API.IO;

namespace Madden08.API.Domain;

public class DatFileEditor
{
    private readonly string _path;
    private List<TerfReader.FileEntry> _entries;

    public DatFileEditor(string path)
    {
        _path = path;
        _entries = TerfReader.Read(path);
    }

    public List<TerfReader.FileEntry> GetEntries()
    {
        return _entries.ToList();
    }

    public TerfReader.FileEntry GetEntry(int index)
    {
        return _entries[index];
    }

    public void ReplaceImage(int index, byte[] newData)
    {
        _entries[index] = _entries[index] with { Data = newData };
    }

    public void ReplaceImageWithCompression(int index, byte[] newData, int algo = 0x00)
    {
        _entries[index] = _entries[index] with { Data = newData, Algo = algo };
    }

    public void Save(string? outputPath = null)
    {
        TerfWriter.Write(outputPath ?? _path, _entries);
    }
}
