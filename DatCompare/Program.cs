using Madden08.API.IO;

// DAT File Comparison Tool
// Usage:
//   DatCompare dump <file>                     - Dump structure of a single file
//   DatCompare compare <file1> <file2>         - Compare two files
//   DatCompare compare3 <clean> <working> <broken> - Three-way comparison
//   DatCompare roundtrip <input> <output>      - Read and write back (test TerfWriter)

if (args.Length < 2)
{
    Console.WriteLine("DAT File Comparison Tool");
    Console.WriteLine();
    Console.WriteLine("Usage:");
    Console.WriteLine("  DatCompare dump <file>                         - Dump structure of a single file");
    Console.WriteLine("  DatCompare compare <file1> <file2>             - Compare two files");
    Console.WriteLine("  DatCompare compare3 <clean> <working> <broken> - Three-way comparison");
    Console.WriteLine("  DatCompare roundtrip <input> <output>          - Read and write back (test TerfWriter)");
    return 1;
}

var command = args[0].ToLower();

try
{
    switch (command)
    {
        case "dump":
            {
                var path = args[1];
                Console.WriteLine(DatFileComparer.DumpStructure(path));
                break;
            }

        case "compare":
            {
                if (args.Length < 3)
                {
                    Console.WriteLine("Error: compare requires two file paths");
                    return 1;
                }
                var path1 = args[1];
                var path2 = args[2];
                Console.WriteLine(DatFileComparer.Compare(path1, path2));
                break;
            }

        case "compare3":
            {
                if (args.Length < 4)
                {
                    Console.WriteLine("Error: compare3 requires three file paths (clean, working, broken)");
                    return 1;
                }
                var clean = args[1];
                var working = args[2];
                var broken = args[3];
                Console.WriteLine(DatFileComparer.CompareThree(clean, working, broken));
                break;
            }

        case "roundtrip":
            {
                if (args.Length < 3)
                {
                    Console.WriteLine("Error: roundtrip requires input and output paths");
                    return 1;
                }
                var input = args[1];
                var output = args[2];

                Console.WriteLine($"Reading: {input}");
                var entries = TerfReader.Read(input);
                Console.WriteLine($"Read {entries.Count} entries");

                Console.WriteLine($"Writing: {output}");
                TerfWriter.Write(output, entries);
                Console.WriteLine("Done");

                // Compare input and output
                Console.WriteLine();
                Console.WriteLine(DatFileComparer.Compare(input, output));
                break;
            }

        default:
            Console.WriteLine($"Unknown command: {command}");
            return 1;
    }
}
catch (Exception ex)
{
    Console.WriteLine($"Error: {ex.Message}");
    Console.WriteLine(ex.StackTrace);
    return 1;
}

return 0;
