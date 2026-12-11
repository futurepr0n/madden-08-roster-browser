using System.Text;
using Madden08.API.Domain.TableExplorer;

namespace Madden08.Server.Services;

public class CsvService
{
    /// <summary>
    /// Converts a list of records to CSV format.
    /// </summary>
    /// <param name="records">The records to convert.</param>
    /// <param name="fieldSchemas">Optional field schemas for ordering and type info.</param>
    /// <param name="includeSchemaComment">Whether to include a comment line with field mappings.</param>
    /// <returns>CSV string.</returns>
    public string ToCsv(
        List<Dictionary<string, object>> records,
        List<FieldSchema>? fieldSchemas = null,
        bool includeSchemaComment = true)
    {
        if (records.Count == 0)
            return string.Empty;

        var sb = new StringBuilder();

        // Determine field order - use schema if provided, otherwise use first record's keys
        var fieldNames = fieldSchemas?.Select(f => f.Name).ToList()
            ?? records[0].Keys.ToList();

        // Schema comment line (optional)
        if (includeSchemaComment && fieldSchemas != null)
        {
            var mappings = fieldSchemas
                .Select(f => $"{f.Name}={GetFriendlyFieldName(f.Name)} ({f.FieldType}, size={f.Size})")
                .ToList();
            sb.AppendLine($"# {string.Join(", ", mappings)}");
        }

        // Header row
        sb.AppendLine(string.Join(",", fieldNames));

        // Data rows
        foreach (var record in records)
        {
            var values = fieldNames.Select(field =>
            {
                if (!record.TryGetValue(field, out var value))
                    return "";
                return EscapeCsvValue(value);
            });
            sb.AppendLine(string.Join(",", values));
        }

        return sb.ToString();
    }

    /// <summary>
    /// Parses a CSV string into a list of dictionaries.
    /// </summary>
    /// <param name="csv">The CSV content.</param>
    /// <returns>List of records as dictionaries.</returns>
    public List<Dictionary<string, object>> ParseCsv(string csv)
    {
        var records = new List<Dictionary<string, object>>();
        var lines = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries);

        if (lines.Length < 2)
            return records;

        // Find header line (skip comment lines starting with #)
        int headerIndex = 0;
        while (headerIndex < lines.Length && lines[headerIndex].TrimStart().StartsWith('#'))
        {
            headerIndex++;
        }

        if (headerIndex >= lines.Length)
            return records;

        var headers = ParseCsvLine(lines[headerIndex]);

        // Parse data rows
        for (int i = headerIndex + 1; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#'))
                continue;

            var values = ParseCsvLine(line);
            var record = new Dictionary<string, object>();

            for (int j = 0; j < headers.Count && j < values.Count; j++)
            {
                var header = headers[j].Trim();
                var value = values[j];

                // Skip empty values (no change on import)
                if (string.IsNullOrEmpty(value))
                    continue;

                // Try to parse as integer, otherwise keep as string
                if (int.TryParse(value, out int intValue))
                {
                    record[header] = intValue;
                }
                else
                {
                    record[header] = value;
                }
            }

            if (record.Count > 0)
                records.Add(record);
        }

        return records;
    }

    /// <summary>
    /// Parses a single CSV line, handling quoted values.
    /// </summary>
    private List<string> ParseCsvLine(string line)
    {
        var values = new List<string>();
        var current = new StringBuilder();
        bool inQuotes = false;

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];

            if (c == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                {
                    // Escaped quote
                    current.Append('"');
                    i++; // Skip next quote
                }
                else
                {
                    inQuotes = !inQuotes;
                }
            }
            else if (c == ',' && !inQuotes)
            {
                values.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }

        values.Add(current.ToString());
        return values;
    }

    /// <summary>
    /// Escapes a value for CSV output.
    /// </summary>
    private string EscapeCsvValue(object? value)
    {
        if (value == null)
            return "";

        var str = value.ToString() ?? "";

        // If contains comma, newline, or quote, wrap in quotes and escape quotes
        if (str.Contains(',') || str.Contains('\n') || str.Contains('"') || str.Contains('\r'))
        {
            return $"\"{str.Replace("\"", "\"\"")}\"";
        }

        return str;
    }

    /// <summary>
    /// Converts TDB field name to a friendly name.
    /// This is a basic mapping - can be extended with full mappings later.
    /// </summary>
    public static string GetFriendlyFieldName(string tdbFieldName)
    {
        // Common PLAY table field mappings
        return tdbFieldName switch
        {
            // Player identification
            "PGID" => "PlayerId",
            "PFNA" => "FirstName",
            "PLNA" => "LastName",
            "TGID" => "TeamId",
            "PPOS" => "Position",

            // Player ratings
            "POVR" => "Overall",
            "PSPD" => "Speed",
            "PACC" => "Acceleration",
            "PAGI" => "Agility",
            "PSTR" => "Strength",
            "PJMP" => "Jumping",
            "PAWK" => "Awareness",
            "PCTH" => "Catching",
            "PCAR" => "Carrying",
            "PTAK" => "Tackling",
            "PBCV" => "BallCarrierVision",
            "PKRT" => "KickReturn",
            "PPBK" => "PassBlock",
            "PRBK" => "RunBlock",
            "PTHP" => "ThrowPower",
            "PTHA" => "ThrowAccuracy",
            "PKAC" => "KickAccuracy",
            "PKPR" => "KickPower",
            "PSTA" => "Stamina",
            "PINJ" => "Injury",
            "PTGH" => "Toughness",
            "PELU" => "Elusiveness",
            "PTRK" => "Trucking",
            "PSPC" => "SpectacularCatch",
            "PCIT" => "CatchInTraffic",
            "PSHM" => "ShortRoutePrecision",
            "PMRR" => "MediumRoutePrecision",
            "PDRR" => "DeepRoutePrecision",
            "PREL" => "Release",
            "PJMV" => "JukeMove",
            "PSMV" => "SpinMove",
            "PSFM" => "StiffArm",
            "PPRS" => "PressManCoverage",
            "PMCV" => "ManCoverage",
            "PZCV" => "ZoneCoverage",
            "PPWM" => "PlayRecognition",
            "PBSH" => "BlockShed",
            "PPST" => "PursueStat",
            "PHIT" => "HitPower",
            "PFMV" => "Finesse",
            "PPMV" => "PowerMove",

            // Team fields
            "TDNA" => "TeamName",
            "TLNA" => "TeamLongName",
            "TSNA" => "TeamShortName",
            "TAID" => "TeamAbbreviation",

            // Stadium fields
            "SGNM" => "StadiumName",
            "SGID" => "StadiumId",

            // City fields
            "CYID" => "CityId",
            "CYNM" => "CityName",
            "CYST" => "CityState",

            // Default: return as-is
            _ => tdbFieldName
        };
    }

    /// <summary>
    /// Generates a schema-only CSV (header row with comment).
    /// </summary>
    public string GenerateSchemaOnlyCsv(List<FieldSchema> fieldSchemas)
    {
        var sb = new StringBuilder();

        // Comment line with field info
        var mappings = fieldSchemas
            .Select(f => $"{f.Name}={GetFriendlyFieldName(f.Name)} ({f.FieldType}, size={f.Size})")
            .ToList();
        sb.AppendLine($"# {string.Join(", ", mappings)}");

        // Header row only
        sb.AppendLine(string.Join(",", fieldSchemas.Select(f => f.Name)));

        return sb.ToString();
    }
}
