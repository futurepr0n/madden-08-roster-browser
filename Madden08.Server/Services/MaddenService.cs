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
    private volatile bool _dirty;
    /// <summary>True when the open roster has edits that haven't been saved.</summary>
    public bool IsDirty => _dirty;
    /// <summary>For callers that write through the raw API (Table Explorer, CSV import).</summary>
    public void MarkDirty() { if (_api != null) _dirty = true; }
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
            _dirty = false;
        }
        finally { _lock.Release(); }
    }

    public void Update(Player player)
    {
        _lock.Wait();
        try
        {
            if (_api == null) throw new InvalidOperationException("No file open");
            _dirty = true;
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
            _dirty = true;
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
            _dirty = true;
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
            _dirty = true;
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
            _dirty = true;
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
            _dirty = true;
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
            _dirty = true;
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
            _dirty = true;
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
            GameWriteGuard.Default.Ensure(CurrentFile);
            _api.CompactAndSave();
            _dirty = false;
        }
        finally { _lock.Release(); }
    }

    public void Close()
    {
        _lock.Wait();
        try { CloseInternal(); }
        finally { _lock.Release(); }
    }

    /// <summary>Saves only when there are unsaved edits (compacting rewrites the file even when nothing changed).</summary>
    public bool SaveIfDirty()
    {
        if (!_dirty || _api == null) return false;
        Save();
        return true;
    }

    /// <summary>Discards unsaved edits: closes without saving and reopens the same file.</summary>
    public void Reload()
    {
        _lock.Wait();
        try
        {
            if (_api == null) throw new InvalidOperationException("No file open");
            _api = _api.Reload();
            _dirty = false;
        }
        finally { _lock.Release(); }
    }

    private void CloseInternal()
    {
        _api?.Dispose();
        _api = null;
        CurrentFile = null;
        _dirty = false;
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
