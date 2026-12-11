using Madden08.API;
using Madden08.API.Domain;
using Madden08.API.Domain.Coach;

namespace Madden08.Server.Services;

public enum FileType
{
    Unknown,
    Roster,
    Franchise
}

public class MaddenService : IDisposable
{
    private MaddenAPI? _api;
    public MaddenAPI? Api => _api;
    public bool IsOpen => _api != null;
    public string? CurrentFile { get; private set; }
    public FileType FileType => IsOpen ? DetectFileType(CurrentFile ?? "") : FileType.Unknown;
    
    public T Execute<T>(Func<MaddenAPI, T> action)
    {
        _lock.Wait();
        try
        {
            if (_api == null) throw new InvalidOperationException("No file open");
            return action(_api);
        }
        finally { _lock.Release(); }
    }


    private readonly SemaphoreSlim _lock = new(1, 1);

    public void Open(string path)
    {
        var ext = Path.GetExtension(path).ToUpperInvariant();
        if (ext == ".DB")
            throw new InvalidOperationException(
                "Standalone .db playbook files must be opened via PlaybookFileService, not MaddenService.");

        _lock.Wait();
        try
        {
            if (_api != null) CloseInternal();
            _api = MaddenAPI.Open(path);
            CurrentFile = path;
        }
        finally { _lock.Release(); }
    }

    public void Update(Player player)
    {
        _lock.Wait();
        try
        {
            if (_api == null) throw new InvalidOperationException("No file open");
            _api.Update(player);
        }
        finally { _lock.Release(); }
    }

    public void UpdateTeam(Team team)
    {
        _lock.Wait();
        try
        {
            if (_api == null) throw new InvalidOperationException("No file open");
            _api.Update(team);
        }
        finally { _lock.Release(); }
    }

    public void UpdateStadium(Stadium stadium)
    {
        _lock.Wait();
        try
        {
            if (_api == null) throw new InvalidOperationException("No file open");
            _api.Update(stadium);
        }
        finally { _lock.Release(); }
    }

    public void UpdateCity(City city)
    {
        _lock.Wait();
        try
        {
            if (_api == null) throw new InvalidOperationException("No file open");
            _api.Update(city);
        }
        finally { _lock.Release(); }
    }

    public void Update(Coach coach)
    {
        _lock.Wait();
        try
        {
            if (_api == null) throw new InvalidOperationException("No file open");
            _api.Update(coach);
        }
        finally { _lock.Release(); }
    }

    public List<DraftPick> Update(DraftPick pick)
    {
        _lock.Wait();
        try
        {
            if (_api == null) throw new InvalidOperationException("No file open");
            return _api.Update(pick);
        }
        finally { _lock.Release(); }
    }

    public void Update(DepthChartEntry entry)
    {
        _lock.Wait();
        try
        {
            if (_api == null) throw new InvalidOperationException("No file open");
            _api.Update(entry);
        }
        finally { _lock.Release(); }
    }

    public void Update(List<DepthChartEntry> entries)
    {
        _lock.Wait();
        try
        {
            if (_api == null) throw new InvalidOperationException("No file open");
            _api.Update(entries);
        }
        finally { _lock.Release(); }
    }

    public void Save()
    {
        _lock.Wait();
        try
        {
            if (_api == null) throw new InvalidOperationException("No file open");
            _api.CompactAndSave();
        }
        finally { _lock.Release(); }
    }

    public void Close()
    {
        _lock.Wait();
        try { CloseInternal(); }
        finally { _lock.Release(); }
    }

    /// <summary>Discards unsaved edits: closes without saving and reopens the same file.</summary>
    public void Reload()
    {
        _lock.Wait();
        try
        {
            if (_api == null) throw new InvalidOperationException("No file open");
            _api = _api.Reload();
        }
        finally { _lock.Release(); }
    }

    private void CloseInternal()
    {
        _api?.Dispose();
        _api = null;
        CurrentFile = null;
    }

    private FileType DetectFileType(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return FileType.Unknown;

        var extension = Path.GetExtension(path).ToUpperInvariant();
        return extension switch
        {
            ".ROS" => FileType.Roster,
            ".FRA" => FileType.Franchise,
            _ => FileType.Unknown
        };
    }

    public void Dispose()
    {
        Close();
        _lock.Dispose();
    }
}
