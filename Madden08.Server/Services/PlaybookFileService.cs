using Madden08.API;

namespace Madden08.Server.Services;

/// <summary>
/// Dedicated singleton for managing standalone .db playbook files.
/// Keeps playbook file handles separate from MaddenService (which handles .ros/.fra files),
/// preventing the crash where loading a .db file would silently close the roster.
/// </summary>
public class PlaybookFileService : IDisposable
{
    private MaddenAPI? _api;
    public bool IsOpen => _api != null;
    public string? CurrentFile { get; private set; }

    private readonly SemaphoreSlim _lock = new(1, 1);

    public void Open(string path)
    {
        _lock.Wait();
        try
        {
            if (_api != null) CloseInternal();
            _api = MaddenAPI.Open(path);
            CurrentFile = path;
        }
        finally { _lock.Release(); }
    }

    public T Execute<T>(Func<MaddenAPI, T> action)
    {
        _lock.Wait();
        try
        {
            if (_api == null) throw new InvalidOperationException("No playbook file open");
            return action(_api);
        }
        finally { _lock.Release(); }
    }

    public void Save()
    {
        _lock.Wait();
        try
        {
            if (_api == null) throw new InvalidOperationException("No playbook file open");
            GameWriteGuard.Default.Ensure(CurrentFile);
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

    private void CloseInternal()
    {
        _api?.Dispose();
        _api = null;
        CurrentFile = null;
    }

    public void Dispose()
    {
        Close();
        _lock.Dispose();
    }
}
