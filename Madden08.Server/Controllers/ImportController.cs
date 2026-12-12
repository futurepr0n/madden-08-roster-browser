using Microsoft.AspNetCore.Mvc;
using Madden08.Server.Services;
using System.Text;

namespace Madden08.Server.Controllers;

[ApiController]
[Route("api/import")]
public class ImportController : ControllerBase
{
    private readonly MaddenService _maddenService;
    private readonly CsvService _csvService;
    private readonly ValidationService _validationService;

    public ImportController(MaddenService maddenService)
    {
        _maddenService = maddenService;
        _csvService = new CsvService();
        _validationService = new ValidationService();
    }

    /// <summary>
    /// Request model for CSV import.
    /// </summary>
    public record ImportRequest
    {
        /// <summary>Whether to skip invalid rows instead of rolling back on any error.</summary>
        public bool SkipInvalidRows { get; init; } = false;

        /// <summary>Whether to only validate without applying changes.</summary>
        public bool ValidateOnly { get; init; } = false;
    }

    /// <summary>
    /// Response model for CSV import.
    /// </summary>
    public record ImportResponse
    {
        public bool Success { get; init; }
        public string Message { get; init; } = "";
        public int TotalRows { get; init; }
        public int ValidRows { get; init; }
        public int InvalidRows { get; init; }
        public int AppliedRows { get; init; }
        public int SkippedRows { get; init; }
        public List<RowError> Errors { get; init; } = new();
    }

    public record RowError
    {
        public int RowNumber { get; init; }
        public string Field { get; init; } = "";
        public string Error { get; init; } = "";
        public object? AttemptedValue { get; init; }
    }

    /// <summary>
    /// Import a CSV file into a table.
    /// </summary>
    /// <param name="tableName">The 4-character table name to import into.</param>
    /// <param name="file">The CSV file to import.</param>
    /// <param name="skipInvalidRows">If true, skip invalid rows. If false (default), rollback on any error.</param>
    /// <param name="validateOnly">If true, only validate without applying changes.</param>
    [HttpPost("csv/{tableName}")]
    public async Task<IActionResult> ImportCsv(
        string tableName,
        IFormFile file,
        [FromQuery] bool skipInvalidRows = false,
        [FromQuery] bool validateOnly = false)
    {
        if (!_maddenService.IsOpen)
        {
            return NotFound(new { error = "No file currently loaded." });
        }

        if (file == null || file.Length == 0)
        {
            return BadRequest(new { error = "No file uploaded." });
        }

        try
        {
            // Read CSV content
            string csvContent;
            using (var reader = new StreamReader(file.OpenReadStream(), Encoding.UTF8))
            {
                csvContent = await reader.ReadToEndAsync();
            }

            // Parse CSV
            var records = _csvService.ParseCsv(csvContent);

            if (records.Count == 0)
            {
                return BadRequest(new { error = "CSV file is empty or has no data rows." });
            }

            return _maddenService.Execute<IActionResult>(api =>
            {
                try
                {
                    // Get field schemas for validation
                    var fieldSchemas = api.GetFieldSchemas(tableName);
                    var keyField = ValidationService.GetKeyFieldForTable(tableName);

                    // Validate all records
                    var validationResult = _validationService.ValidateRecords(
                        records, fieldSchemas, tableName, api, keyField);

                    // Collect errors for response
                    var errors = validationResult.RowResults
                        .Where(r => !r.IsValid)
                        .SelectMany(r => r.Errors.Select(e => new RowError
                        {
                            RowNumber = r.RowNumber,
                            Field = e.FieldName,
                            Error = e.Message,
                            AttemptedValue = e.AttemptedValue
                        }))
                        .ToList();

                    // Add general errors
                    foreach (var generalError in validationResult.GeneralErrors)
                    {
                        errors.Insert(0, new RowError
                        {
                            RowNumber = 0,
                            Field = "",
                            Error = generalError,
                            AttemptedValue = null
                        });
                    }

                    // If validate only, return validation results
                    if (validateOnly)
                    {
                        return Ok(new ImportResponse
                        {
                            Success = validationResult.IsValid,
                            Message = validationResult.IsValid
                                ? $"Validation passed for {validationResult.ValidRows} rows"
                                : $"Validation failed: {validationResult.InvalidRows} invalid rows",
                            TotalRows = validationResult.TotalRows,
                            ValidRows = validationResult.ValidRows,
                            InvalidRows = validationResult.InvalidRows,
                            AppliedRows = 0,
                            SkippedRows = 0,
                            Errors = errors
                        });
                    }

                    // If not skipping invalid rows and there are errors, return error
                    if (!skipInvalidRows && !validationResult.IsValid)
                    {
                        return Ok(new ImportResponse
                        {
                            Success = false,
                            Message = $"Import aborted: {validationResult.InvalidRows} invalid rows. No changes applied.",
                            TotalRows = validationResult.TotalRows,
                            ValidRows = validationResult.ValidRows,
                            InvalidRows = validationResult.InvalidRows,
                            AppliedRows = 0,
                            SkippedRows = validationResult.InvalidRows,
                            Errors = errors
                        });
                    }

                    // Apply valid rows
                    var appliedCount = 0;
                    var skippedCount = 0;
                    var applyErrors = new List<RowError>();

                    // Build a lookup of existing records by key field
                    Dictionary<int, int>? keyToRecordIndex = null;
                    if (!string.IsNullOrEmpty(keyField))
                    {
                        var existingRecords = api.GetTableRecords(tableName);
                        keyToRecordIndex = new Dictionary<int, int>();
                        for (int i = 0; i < existingRecords.Count; i++)
                        {
                            if (existingRecords[i].TryGetValue(keyField, out var keyVal) && keyVal is int intKey)
                            {
                                keyToRecordIndex[intKey] = i;
                            }
                        }
                    }

                    // Build field type lookup
                    var fieldTypeLookup = fieldSchemas.ToDictionary(
                        f => f.Name,
                        f => f.FieldType,
                        StringComparer.OrdinalIgnoreCase);

                    foreach (var rowResult in validationResult.RowResults)
                    {
                        if (!rowResult.IsValid)
                        {
                            skippedCount++;
                            continue;
                        }

                        try
                        {
                            // Find the record index using the key field
                            int recordIndex = -1;
                            if (keyToRecordIndex != null && !string.IsNullOrEmpty(keyField))
                            {
                                if (rowResult.Data.TryGetValue(keyField, out var keyVal) && keyVal is int intKey)
                                {
                                    if (keyToRecordIndex.TryGetValue(intKey, out recordIndex))
                                    {
                                        // Found the record index
                                    }
                                    else
                                    {
                                        applyErrors.Add(new RowError
                                        {
                                            RowNumber = rowResult.RowNumber,
                                            Field = keyField,
                                            Error = $"Record not found for {keyField}={intKey}",
                                            AttemptedValue = intKey
                                        });
                                        skippedCount++;
                                        continue;
                                    }
                                }
                            }

                            if (recordIndex < 0)
                            {
                                applyErrors.Add(new RowError
                                {
                                    RowNumber = rowResult.RowNumber,
                                    Field = keyField ?? "",
                                    Error = "Cannot determine record index for update",
                                    AttemptedValue = null
                                });
                                skippedCount++;
                                continue;
                            }

                            // Apply each field update
                            foreach (var kvp in rowResult.Data)
                            {
                                // Skip the key field - we don't update it
                                if (kvp.Key.Equals(keyField, StringComparison.OrdinalIgnoreCase))
                                    continue;

                                if (!fieldTypeLookup.TryGetValue(kvp.Key, out var fieldType))
                                    continue;

                                if (fieldType == "tdbString")
                                {
                                    var strValue = kvp.Value?.ToString() ?? "";
                                    api.SetFieldValue(tableName, kvp.Key, recordIndex, strValue); _maddenService.MarkDirty();
                                }
                                else
                                {
                                    // Convert to int
                                    int intValue;
                                    if (kvp.Value is int iv)
                                        intValue = iv;
                                    else if (int.TryParse(kvp.Value?.ToString(), out var parsed))
                                        intValue = parsed;
                                    else
                                        continue;

                                    api.SetFieldValue(tableName, kvp.Key, recordIndex, intValue); _maddenService.MarkDirty();
                                }
                            }

                            appliedCount++;
                        }
                        catch (Exception ex)
                        {
                            applyErrors.Add(new RowError
                            {
                                RowNumber = rowResult.RowNumber,
                                Field = "",
                                Error = $"Failed to apply row: {ex.Message}",
                                AttemptedValue = null
                            });
                            skippedCount++;
                        }
                    }

                    // Save changes if any rows were applied
                    if (appliedCount > 0)
                    {
                        GameWriteGuard.Default.Ensure(_maddenService.CurrentFile);
                        api.CompactAndSave();
                    }

                    // Combine validation errors with apply errors
                    var allErrors = errors.Concat(applyErrors).ToList();

                    return Ok(new ImportResponse
                    {
                        Success = appliedCount > 0 && applyErrors.Count == 0,
                        Message = appliedCount > 0
                            ? $"Successfully updated {appliedCount} records"
                            : "No records were updated",
                        TotalRows = validationResult.TotalRows,
                        ValidRows = validationResult.ValidRows,
                        InvalidRows = validationResult.InvalidRows,
                        AppliedRows = appliedCount,
                        SkippedRows = skippedCount,
                        Errors = allErrors
                    });
                }
                catch (Exception ex)
                {
                    return StatusCode(500, new { error = ex.Message });
                }
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = ex.Message });
        }
    }

    /// <summary>
    /// Preview/validate a CSV file without applying changes.
    /// </summary>
    [HttpPost("csv/{tableName}/preview")]
    public async Task<IActionResult> PreviewImport(string tableName, IFormFile file)
    {
        return await ImportCsv(tableName, file, validateOnly: true);
    }
}
