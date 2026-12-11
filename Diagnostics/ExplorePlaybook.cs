// Playbook .db file explorer
// Run with: dotnet run -- playbook <filepath>

using Madden08.API;

public static class ExplorePlaybook
{
    public static void Run(string filePath)
    {
        Console.WriteLine("=================================================");
        Console.WriteLine("Playbook .db File Explorer");
        Console.WriteLine("=================================================");
        Console.WriteLine($"File: {filePath}\n");

        if (!File.Exists(filePath))
        {
            Console.WriteLine("File not found!");
            return;
        }

        try
        {
            using var api = MaddenAPI.Open(filePath);
            var tables = api.GetTables();

            Console.WriteLine($"Found {tables.Count} tables:\n");

            foreach (var table in tables.OrderBy(t => t.Name))
            {
                Console.WriteLine($"  {table.Name,-8} Records: {table.RecordCount,5}  Fields: {table.FieldCount,2}");
            }

            // Key playbook tables to examine in detail
            var keyTables = new[] { "ARTL", "FORM", "PLYL", "PBFM", "PBPL", "PSAL", "SETL", "PLRD", "PBAI" };

            foreach (var tableName in keyTables)
            {
                var tableInfo = tables.FirstOrDefault(t => t.Name.Equals(tableName, StringComparison.OrdinalIgnoreCase));
                if (tableInfo == null || tableInfo.RecordCount == 0) continue;

                Console.WriteLine($"\n=== {tableName} ({tableInfo.RecordCount} records) ===");

                try
                {
                    var records = api.GetTableRecords(tableName);
                    if (records.Count == 0) continue;

                    // Show field names
                    var fieldNames = records[0].Keys.ToList();
                    Console.WriteLine($"Fields: {string.Join(", ", fieldNames)}");

                    // Show sample records
                    var sampleCount = Math.Min(records.Count, 5);
                    Console.WriteLine($"\nSample data (first {sampleCount} records):");

                    for (int i = 0; i < sampleCount; i++)
                    {
                        var record = records[i];
                        var values = fieldNames.Select(f =>
                        {
                            var v = record[f];
                            if (v is string s) return string.IsNullOrEmpty(s) ? "''" : $"'{s}'";
                            return v?.ToString() ?? "null";
                        });
                        Console.WriteLine($"  [{i}] {string.Join(", ", values)}");
                    }

                    // For ARTL (route data), show more detail
                    if (tableName == "ARTL" && records.Count > 0)
                    {
                        Console.WriteLine("\n  ARTL contains route/art data for play diagrams.");
                        Console.WriteLine($"  Fields that may contain coordinates: {string.Join(", ", fieldNames.Where(f => f.Contains("x") || f.Contains("y") || f.Contains("X") || f.Contains("Y") || f.Contains("01") || f.Contains("02")))}");
                    }

                    // For PSAL (player assignments), show structure
                    if (tableName == "PSAL" && records.Count > 0)
                    {
                        Console.WriteLine("\n  PSAL contains player assignment/route data for each play.");
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"  Error: {ex.Message}");
                }
            }

            Console.WriteLine("\n=================================================");
            Console.WriteLine("Exploration Complete");
            Console.WriteLine("=================================================");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error: {ex.Message}");
            Console.WriteLine(ex.StackTrace);
        }
    }
}
