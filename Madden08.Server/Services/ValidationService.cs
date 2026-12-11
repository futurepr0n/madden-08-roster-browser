using Madden08.API;
using Madden08.API.Domain.TableExplorer;

namespace Madden08.Server.Services;

public class ValidationService
{
    /// <summary>
    /// Result of validating a single field.
    /// </summary>
    public record FieldValidationError(string FieldName, string Message, object? AttemptedValue);

    /// <summary>
    /// Result of validating a single row.
    /// </summary>
    public record RowValidationResult(
        int RowNumber,
        bool IsValid,
        Dictionary<string, object> Data,
        List<FieldValidationError> Errors);

    /// <summary>
    /// Result of validating an entire CSV import.
    /// </summary>
    public record ImportValidationResult(
        bool IsValid,
        int TotalRows,
        int ValidRows,
        int InvalidRows,
        List<RowValidationResult> RowResults,
        List<string> GeneralErrors);

    /// <summary>
    /// Validates CSV records against the table schema.
    /// </summary>
    /// <param name="records">The parsed CSV records.</param>
    /// <param name="fieldSchemas">The field schemas from the table.</param>
    /// <param name="tableName">The table name being imported to.</param>
    /// <param name="api">The MaddenAPI instance for checking existing records.</param>
    /// <param name="keyFieldName">The primary key field name (e.g., "PGID" for PLAY table).</param>
    /// <returns>Validation result with details per row.</returns>
    public ImportValidationResult ValidateRecords(
        List<Dictionary<string, object>> records,
        List<FieldSchema> fieldSchemas,
        string tableName,
        MaddenAPI api,
        string? keyFieldName = null)
    {
        var rowResults = new List<RowValidationResult>();
        var generalErrors = new List<string>();

        // Build schema lookup
        var schemaLookup = fieldSchemas.ToDictionary(f => f.Name, StringComparer.OrdinalIgnoreCase);

        // Get existing records to validate keys exist
        List<Dictionary<string, object>>? existingRecords = null;
        HashSet<int>? existingKeys = null;

        if (!string.IsNullOrEmpty(keyFieldName))
        {
            try
            {
                existingRecords = api.GetTableRecords(tableName);
                existingKeys = existingRecords
                    .Where(r => r.TryGetValue(keyFieldName, out var v) && v is int)
                    .Select(r => (int)r[keyFieldName])
                    .ToHashSet();
            }
            catch (Exception ex)
            {
                generalErrors.Add($"Failed to load existing records: {ex.Message}");
            }
        }

        // Validate each row
        for (int i = 0; i < records.Count; i++)
        {
            var record = records[i];
            var rowErrors = new List<FieldValidationError>();

            // Check key field exists in the table
            if (!string.IsNullOrEmpty(keyFieldName) && existingKeys != null)
            {
                if (!record.TryGetValue(keyFieldName, out var keyValue))
                {
                    rowErrors.Add(new FieldValidationError(keyFieldName, $"Missing required key field '{keyFieldName}'", null));
                }
                else if (keyValue is int intKey && !existingKeys.Contains(intKey))
                {
                    rowErrors.Add(new FieldValidationError(keyFieldName, $"Record with {keyFieldName}={intKey} does not exist in table", intKey));
                }
            }

            // Validate each field in the record
            foreach (var kvp in record)
            {
                var fieldName = kvp.Key;
                var value = kvp.Value;

                if (!schemaLookup.TryGetValue(fieldName, out var fieldSchema))
                {
                    rowErrors.Add(new FieldValidationError(fieldName, $"Unknown field '{fieldName}'", value));
                    continue;
                }

                var fieldError = ValidateFieldValue(fieldName, value, fieldSchema);
                if (fieldError != null)
                {
                    rowErrors.Add(fieldError);
                }
            }

            rowResults.Add(new RowValidationResult(
                RowNumber: i + 1, // 1-based for user display
                IsValid: rowErrors.Count == 0,
                Data: record,
                Errors: rowErrors
            ));
        }

        var validCount = rowResults.Count(r => r.IsValid);
        var invalidCount = rowResults.Count(r => !r.IsValid);

        return new ImportValidationResult(
            IsValid: invalidCount == 0 && generalErrors.Count == 0,
            TotalRows: records.Count,
            ValidRows: validCount,
            InvalidRows: invalidCount,
            RowResults: rowResults,
            GeneralErrors: generalErrors
        );
    }

    /// <summary>
    /// Validates a single field value against its schema.
    /// </summary>
    private FieldValidationError? ValidateFieldValue(string fieldName, object value, FieldSchema schema)
    {
        // Check type compatibility
        switch (schema.FieldType)
        {
            case "tdbString":
                if (value is not string strValue)
                {
                    // Allow integers to be converted to strings
                    if (value is int)
                        return null;
                    return new FieldValidationError(fieldName, $"Expected string value", value);
                }
                // Check max length
                if (strValue.Length > schema.Size)
                {
                    return new FieldValidationError(fieldName,
                        $"String too long: {strValue.Length} chars (max {schema.Size})", value);
                }
                break;

            case "tdbSInt":
            case "tdbUInt":
            case "tdbInt":
                if (value is not int intValue)
                {
                    // Try to parse string as int
                    if (value is string s && int.TryParse(s, out _))
                        return null;
                    return new FieldValidationError(fieldName, $"Expected integer value", value);
                }
                // Validate range based on size (bits)
                var (min, max) = GetIntegerRange(schema.FieldType, schema.Size);
                if (intValue < min || intValue > max)
                {
                    return new FieldValidationError(fieldName,
                        $"Value {intValue} out of range ({min} to {max})", value);
                }
                break;

            case "tdbFloat":
                if (value is not (float or double or int))
                {
                    return new FieldValidationError(fieldName, $"Expected numeric value", value);
                }
                break;

            case "tdbBinary":
                // Binary fields are typically not edited via CSV
                // For now, just warn
                return new FieldValidationError(fieldName, "Binary fields cannot be edited via CSV import", value);
        }

        return null;
    }

    /// <summary>
    /// Gets the valid range for an integer field based on type and bit size.
    /// </summary>
    private (long min, long max) GetIntegerRange(string fieldType, int bitSize)
    {
        // TDB stores integers with specific bit widths
        // Size is in bits, not bytes
        if (fieldType == "tdbSInt")
        {
            // Signed integer
            var halfRange = 1L << (bitSize - 1);
            return (-halfRange, halfRange - 1);
        }
        else
        {
            // Unsigned integer
            var maxVal = (1L << bitSize) - 1;
            return (0, maxVal);
        }
    }

    /// <summary>
    /// Detects the primary key field for common tables.
    /// </summary>
    public static string? GetKeyFieldForTable(string tableName)
    {
        return tableName.ToUpperInvariant() switch
        {
            "PLAY" => "PGID",  // Player ID
            "TEAM" => "TGID",  // Team ID
            "CITY" => "CYID",  // City ID
            "STAD" => "SGID",  // Stadium ID
            "COCH" => "CGID",  // Coach ID
            "DCHT" => null,    // Depth chart has composite key
            "DRAF" => "DPID",  // Draft pick ID
            "PLYL" => "PLYL",  // Play ID (playbook)
            "ARTL" => "ARTL",  // Route art ID
            _ => null
        };
    }
}
