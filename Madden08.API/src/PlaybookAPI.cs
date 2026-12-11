using Madden08.API.Domain.Playbook;
using Madden08.API.TDB;
using Madden08.API.TDB.Table;
using Madden08.API.Util;

namespace Madden08.API;

/// <summary>
/// API for reading and writing Madden 08 playbook files (.dat with TDB tables).
/// Playbook files contain formations (PBFM), plays (PLYL), and related data.
/// </summary>
/// <remarks>
/// Offensive playbooks use PBT1 database type, defensive use PBD2.
/// </remarks>
public class PlaybookAPI : IDisposable
{
    private readonly string _fileName;
    private int _handle;
    private List<Formation>? _formations;
    private List<Play>? _plays;
    private List<PlayerSlotEntry>? _playerSlots;

    private PlaybookAPI(string fileName, int handle)
    {
        _fileName = fileName;
        _handle = handle;
    }

    /// <summary>The file name this API instance is configured with.</summary>
    public string FileName => _fileName;

    /// <summary>Flag indicating the file exists.</summary>
    public bool Exists => File.Exists(_fileName);

    /// <summary>The formations in the playbook.</summary>
    public List<Formation> Formations => _formations ??= LoadTable(Tables.Formations);

    /// <summary>The plays in the playbook.</summary>
    public List<Play> Plays => _plays ??= LoadTable(Tables.Plays);

    /// <summary>The player slot entries in the playbook (raw PTES data).</summary>
    public List<PlayerSlotEntry> PlayerSlots => _playerSlots ??= LoadTable(Tables.PlayerSlots);

    /// <summary>
    /// Get a formation with its player slots populated.
    /// </summary>
    public Formation GetFormationWithSlots(Formation formation)
    {
        var slots = PlayerSlots
            .Where(s => s.FormationId == formation.FormationId)
            .OrderBy(s => s.SlotIndex)
            .Select(s => s.ToSlot())
            .ToList();
        return formation.WithSlots(slots);
    }

    /// <summary>
    /// Get all formations with their player slots populated.
    /// </summary>
    public List<Formation> GetFormationsWithSlots()
    {
        var slotsByFormation = PlayerSlots
            .GroupBy(s => s.FormationId)
            .ToDictionary(
                g => g.Key,
                g => g.OrderBy(s => s.SlotIndex).Select(s => s.ToSlot()).ToList() as IReadOnlyList<PlayerSlot>);

        return Formations
            .Select(f => slotsByFormation.TryGetValue(f.FormationId, out var slots)
                ? f.WithSlots(slots)
                : f)
            .ToList();
    }

    /// <summary>
    /// Update a formation in the playbook file.
    /// </summary>
    public List<Formation> Update(Formation formation) =>
        _formations = SaveTable(Tables.Formations, formation, _formations);

    /// <summary>
    /// Update multiple formations in the playbook file.
    /// </summary>
    public List<Formation> Update(List<Formation> formations) =>
        _formations = SaveTable(Tables.Formations, formations, _formations);

    /// <summary>
    /// Update a play in the playbook file.
    /// </summary>
    public List<Play> Update(Play play) =>
        _plays = SaveTable(Tables.Plays, play, _plays);

    /// <summary>
    /// Update multiple plays in the playbook file.
    /// </summary>
    public List<Play> Update(List<Play> plays) =>
        _plays = SaveTable(Tables.Plays, plays, _plays);

    /// <summary>
    /// Update a player slot entry in the playbook file.
    /// </summary>
    public List<PlayerSlotEntry> Update(PlayerSlotEntry slot) =>
        _playerSlots = SaveTable(Tables.PlayerSlots, slot, _playerSlots);

    /// <summary>
    /// Update multiple player slot entries in the playbook file.
    /// </summary>
    public List<PlayerSlotEntry> Update(List<PlayerSlotEntry> slots) =>
        _playerSlots = SaveTable(Tables.PlayerSlots, slots, _playerSlots);

    /// <summary>
    /// Get all plays for a specific formation.
    /// </summary>
    public IEnumerable<Play> GetPlaysForFormation(int formationId) =>
        Plays.Where(p => p.FormationId == formationId);

    /// <summary>
    /// Get all plays for a specific formation.
    /// </summary>
    public IEnumerable<Play> GetPlaysForFormation(Formation formation) =>
        GetPlaysForFormation(formation.FormationId);

    /// <summary>
    /// Get all pass plays in the playbook.
    /// </summary>
    public IEnumerable<Play> GetPassPlays() => Plays.Where(p => p.IsPassPlay);

    /// <summary>
    /// Get all run plays in the playbook.
    /// </summary>
    public IEnumerable<Play> GetRunPlays() => Plays.Where(p => p.IsRunPlay);

    /// <summary>
    /// Close the playbook file. This needs to be done to ensure any locks are released.
    /// </summary>
    public void Close()
    {
        if (_handle > -1 && !TDBAccess.TDBClose(_handle))
            throw new InvalidOperationException($"Failed to close file [ {_fileName} ]");
        _handle = -1;
    }

    /// <summary>
    /// Same functionality as Close(), allows wrapping in a using block.
    /// </summary>
    public void Dispose()
    {
        Close();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Compact and save the playbook file. Until this is called, changes are not persisted.
    /// </summary>
    public void CompactAndSave()
    {
        if (_handle < 0)
            throw new InvalidOperationException("File has not been opened.");
        if (!TDBAccess.TDBDatabaseCompact(_handle))
            throw new InvalidOperationException("Failed to compact database.");
        if (!TDBAccess.TDBSave(_handle))
            throw new InvalidOperationException("Failed to save database.");
    }

    /// <summary>
    /// Reload the file without saving any changed state.
    /// </summary>
    public PlaybookAPI Reload()
    {
        Close();
        return Open(_fileName);
    }

    /// <summary>
    /// Check if a table exists in the playbook file.
    /// </summary>
    public bool HasTable(string tableName)
    {
        if (_handle < 0) return false;
        for (var i = 0; i < TDBAccess.TDBDatabaseGetTableCount(_handle); i++)
        {
            TableProperties properties = new();
            if (!TDBAccess.TDBTableGetProperties(_handle, i, ref properties)) continue;
            if (properties.Name.EqualsIgnoreCase(tableName)) return true;
        }
        return false;
    }

    /// <summary>
    /// Get a list of all table names in the playbook file.
    /// </summary>
    public List<string> GetTableNames()
    {
        if (_handle < 0)
            throw new InvalidOperationException("File has not been opened.");

        var names = new List<string>();
        for (var i = 0; i < TDBAccess.TDBDatabaseGetTableCount(_handle); i++)
        {
            TableProperties properties = new();
            if (TDBAccess.TDBTableGetProperties(_handle, i, ref properties))
                names.Add(properties.Name);
        }
        return names;
    }

    private List<T> LoadTable<T>(ITable<T> table)
    {
        if (_handle < 0)
            throw new InvalidOperationException("File has not been opened.");
        var properties = GetTable(table.Name);
        return Enumerable.Range(0, properties.RecordCount)
            .Select(record => table.Load(new TableRecord(_handle, properties, record)))
            .ToList();
    }

    private List<T> SaveTable<T>(ITable<T> table, T item, IReadOnlyCollection<T>? current)
        where T : Domain.Common.IDomainRecord => SaveTable(table, [item], current);

    private List<T> SaveTable<T>(ITable<T> table, IEnumerable<T> items, IReadOnlyCollection<T>? current)
        where T : Domain.Common.IDomainRecord
    {
        if (_handle < 0)
            throw new InvalidOperationException("File has not been opened for reading and writing.");
        if (current == null)
            throw new InvalidDataException("The data has not been loaded for modification.");

        var properties = GetTable(table.Name);
        var modifiedRecords = items.Select(i =>
        {
            TableRecord record = new(_handle, properties, i.Record);
            table.Save(i, record);
            return new KeyValuePair<int, T>(i.Record, i);
        }).ToDictionary();

        return current.Select(c => modifiedRecords.GetValueOrDefault(c.Record, c)).ToList();
    }

    private TableProperties GetTable(string tableName)
    {
        for (var i = 0; i < TDBAccess.TDBDatabaseGetTableCount(_handle); i++)
        {
            TableProperties properties = new();
            if (!TDBAccess.TDBTableGetProperties(_handle, i, ref properties)) continue;
            if (properties.Name.EqualsIgnoreCase(tableName)) return properties;
        }

        throw new InvalidOperationException($"Unknown table [ {tableName} ]");
    }

    /// <summary>
    /// Open a playbook file.
    /// </summary>
    /// <returns>A new PlaybookAPI instance opened for the playbook file.</returns>
    public static PlaybookAPI Open(string fileName)
    {
        if (!File.Exists(fileName))
            throw new InvalidOperationException($"File [ {fileName} ] could not be found.");

        var handle = TDBAccess.TDBOpen(fileName);
        if (handle < 0)
            throw new InvalidOperationException($"Failed to open [ {fileName} ]");
        return new PlaybookAPI(fileName, handle);
    }
}
