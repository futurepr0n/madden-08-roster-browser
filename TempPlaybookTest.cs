using Madden08.API;

var playbookSchemaPath = @"C:\Users\Mark\Development\fatboy-football\orig\pc\data0\DB_TEMPLATES_entry0.tdb";

Console.WriteLine("Attempting to open playbook schema file...");
Console.WriteLine($"Path: {playbookSchemaPath}");

try
{
    using var api = MaddenAPI.Open(playbookSchemaPath);
    var tables = api.GetTables();
    
    Console.WriteLine($"\nFound {tables.Count} tables:\n");
    
    foreach (var table in tables.OrderBy(t => t.Name))
    {
        Console.WriteLine($"  {table.Name,-8} Records: {table.RecordCount,5}  Fields: {table.FieldCount,2}");
    }
}
catch (Exception ex)
{
    Console.WriteLine($"Error: {ex.Message}");
    Console.WriteLine(ex.StackTrace);
}
