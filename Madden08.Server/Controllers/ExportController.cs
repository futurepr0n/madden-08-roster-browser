using Microsoft.AspNetCore.Mvc;
using Madden08.Server.Services;
using System.Text;

namespace Madden08.Server.Controllers;

[ApiController]
[Route("api/export")]
public class ExportController : ControllerBase
{
    private readonly MaddenService _maddenService;
    private readonly CsvService _csvService;

    public ExportController(MaddenService maddenService)
    {
        _maddenService = maddenService;
        _csvService = new CsvService();
    }

    /// <summary>
    /// Export a table as CSV file.
    /// </summary>
    /// <param name="tableName">The 4-character table name (e.g., "PLAY", "TEAM").</param>
    /// <param name="includeSchema">Whether to include schema comment line (default: true).</param>
    /// <returns>CSV file download.</returns>
    [HttpGet("csv/{tableName}")]
    public IActionResult ExportTableToCsv(string tableName, [FromQuery] bool includeSchema = true)
    {
        if (!_maddenService.IsOpen)
        {
            return NotFound(new { error = "No file currently loaded." });
        }

        return _maddenService.Execute<IActionResult>(api =>
        {
            try
            {
                var records = api.GetTableRecords(tableName);
                var fieldSchemas = api.GetFieldSchemas(tableName);

                var csv = _csvService.ToCsv(records, fieldSchemas, includeSchema);

                var bytes = Encoding.UTF8.GetBytes(csv);
                return File(bytes, "text/csv", $"{tableName}.csv");
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { error = ex.Message });
            }
        });
    }

    /// <summary>
    /// Get the schema for a table (field names, types, sizes).
    /// Returns a CSV with only the header row and schema comment.
    /// </summary>
    [HttpGet("csv/{tableName}/schema")]
    public IActionResult GetTableSchema(string tableName)
    {
        if (!_maddenService.IsOpen)
        {
            return NotFound(new { error = "No file currently loaded." });
        }

        return _maddenService.Execute<IActionResult>(api =>
        {
            try
            {
                var fieldSchemas = api.GetFieldSchemas(tableName);

                var csv = _csvService.GenerateSchemaOnlyCsv(fieldSchemas);

                var bytes = Encoding.UTF8.GetBytes(csv);
                return File(bytes, "text/csv", $"{tableName}_schema.csv");
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { error = ex.Message });
            }
        });
    }

    /// <summary>
    /// Get table schema as JSON (for UI display).
    /// </summary>
    [HttpGet("schema/{tableName}")]
    public IActionResult GetTableSchemaJson(string tableName)
    {
        if (!_maddenService.IsOpen)
        {
            return NotFound(new { error = "No file currently loaded." });
        }

        return _maddenService.Execute<IActionResult>(api =>
        {
            try
            {
                var fieldSchemas = api.GetFieldSchemas(tableName);
                var recordCount = api.GetRecordCount(tableName);

                return Ok(new
                {
                    tableName,
                    recordCount,
                    fields = fieldSchemas.Select(f => new
                    {
                        name = f.Name,
                        friendlyName = CsvService.GetFriendlyFieldName(f.Name),
                        fieldType = f.FieldType,
                        size = f.Size
                    })
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { error = ex.Message });
            }
        });
    }

    /// <summary>
    /// Export all tables as JSON (for inspection/debugging).
    /// </summary>
    [HttpGet("tables")]
    public IActionResult GetAllTablesInfo()
    {
        if (!_maddenService.IsOpen)
        {
            return NotFound(new { error = "No file currently loaded." });
        }

        return _maddenService.Execute<IActionResult>(api =>
        {
            try
            {
                var tables = api.GetTables();
                return Ok(new
                {
                    fileName = _maddenService.CurrentFile,
                    fileType = _maddenService.FileType.ToString(),
                    tableCount = tables.Count,
                    tables = tables.Select(t => new
                    {
                        name = t.Name,
                        recordCount = t.RecordCount,
                        fieldCount = t.FieldCount
                    })
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { error = ex.Message });
            }
        });
    }
}
