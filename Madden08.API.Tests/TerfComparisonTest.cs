using Madden08.API.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Madden08.API.Tests;

[TestClass]
public class TerfComparisonTest
{
    // Path constants for test data
    private static readonly string SamplesRoot = Path.GetFullPath(Path.Combine(
        Directory.GetCurrentDirectory(), "..", "..", "..", "..", "Madden08.Server", "samples"));
    private static readonly string GoldCopyPath = @"C:\Users\Mark\Development\fatboy-football\orig\pc\data0\GAMEDATA.dat";

    [TestMethod]
    public void AnalyzeGoldCopyRawData()
    {
        // Analyze the raw compressed data to understand the format
        var goldPath = @"C:\Users\Mark\Development\fatboy-football\orig\pc\data0\GAMEDATA.dat";

        if (!File.Exists(goldPath))
        {
            Assert.Inconclusive($"Gold copy not found: {goldPath}");
            return;
        }

        Console.WriteLine($"Analyzing raw data from: {goldPath}");

        using var fs = File.OpenRead(goldPath);
        using var reader = new BinaryReader(fs);

        // Skip to DATA chunk to get raw compressed data
        var entries = new List<(int Index, int Offset, int Size, int Algo, int DecompSize)>();
        int fileCount = 0;
        long dataChunkStart = 0;

        while (reader.BaseStream.Position < reader.BaseStream.Length)
        {
            var chunkStart = reader.BaseStream.Position;
            var typeBytes = reader.ReadBytes(4);
            if (typeBytes.Length < 4) break;

            var type = System.Text.Encoding.ASCII.GetString(typeBytes);
            var size = reader.ReadInt32();
            if (size <= 0) break;

            switch (type)
            {
                case "TERF":
                    reader.ReadBytes(6);
                    fileCount = reader.ReadInt16();
                    break;

                case "DIR1":
                    for (int i = 0; i < fileCount; i++)
                    {
                        var offset = reader.ReadInt32();
                        var fileSize = reader.ReadInt32();
                        entries.Add((i, offset, fileSize, 0, 0));
                    }
                    break;

                case "COMP":
                    for (int i = 0; i < fileCount; i++)
                    {
                        var algo = reader.ReadInt32();
                        var decompSize = reader.ReadInt32();
                        if (i < entries.Count)
                        {
                            var e = entries[i];
                            entries[i] = (e.Index, e.Offset, e.Size, algo, decompSize);
                        }
                    }
                    break;

                case "DATA":
                    dataChunkStart = chunkStart;
                    break;
            }

            reader.BaseStream.Seek(chunkStart + size, SeekOrigin.Begin);
        }

        Console.WriteLine($"Total entries: {entries.Count}");
        Console.WriteLine($"DATA chunk start: 0x{dataChunkStart:X}");

        // Show first few compressed entries
        var compressedEntries = entries.Where(e => e.Algo != 0).Take(5).ToList();
        foreach (var entry in compressedEntries)
        {
            var absoluteOffset = dataChunkStart + entry.Offset;
            reader.BaseStream.Seek(absoluteOffset, SeekOrigin.Begin);
            var rawData = reader.ReadBytes(Math.Min(64, entry.Size));

            Console.WriteLine($"\nEntry {entry.Index}: Algo={entry.Algo}, CompSize={entry.Size}, DecompSize={entry.DecompSize}");
            Console.WriteLine($"  Absolute offset: 0x{absoluteOffset:X}");
            Console.WriteLine($"  First 64 bytes (hex): {BitConverter.ToString(rawData).Replace("-", " ")}");
            Console.WriteLine($"  First 16 as ASCII: '{new string(rawData.Take(16).Select(b => b >= 32 && b < 127 ? (char)b : '.').ToArray())}'");

            // Analyze command bytes
            if (rawData.Length > 0)
            {
                var firstByte = rawData[0];
                Console.WriteLine($"  First byte: 0x{firstByte:X2} ({firstByte}) - High bit {((firstByte & 0x80) != 0 ? "SET" : "CLEAR")}");

                if (firstByte == 0x10 || firstByte == 0x11)
                    Console.WriteLine($"  -> Looks like standard RefPack header (0x10/0x11 0xFB)");
                else if (firstByte == 0xFB)
                    Console.WriteLine($"  -> Looks like headerless RefPack (0xFB)");
                else if ((firstByte & 0x80) != 0)
                    Console.WriteLine($"  -> EA Madden format: Literal command, count = {firstByte & 0x7F}");
                else if (firstByte == 0)
                    Console.WriteLine($"  -> Stop code");
                else
                    Console.WriteLine($"  -> EA Madden format: Match command, length = {firstByte}");
            }
        }
    }

    [TestMethod]
    public void DecompressGoldCopyGamedata()
    {
        // Test the Gold copy GAMEDATA.dat
        // Note: GAMEDATA.dat contains various game data files, not just TDB/MMAP
        var goldPath = @"C:\Users\Mark\Development\fatboy-football\orig\pc\data0\GAMEDATA.dat";

        if (!File.Exists(goldPath))
        {
            Assert.Inconclusive($"Gold copy not found: {goldPath}");
            return;
        }

        Console.WriteLine($"Testing Gold copy: {goldPath}");

        var entries = TerfReader.Read(goldPath);
        Console.WriteLine($"Total entries: {entries.Count}");

        int validTdb = 0;
        int validMmap = 0;
        int sizeMatch = 0;
        int sizeMismatch = 0;

        foreach (var entry in entries)
        {
            if (EAMaddenRefPack.IsTdbSignature(entry.Data))
                validTdb++;
            else if (EAMaddenRefPack.IsMmapSignature(entry.Data))
                validMmap++;

            // Check if decompressed size matches expected
            int expectedSize = entry.Algo != 0 ? entry.DecompressedSize : entry.Size;
            if (entry.Data.Length == expectedSize)
                sizeMatch++;
            else
            {
                sizeMismatch++;
                Console.WriteLine($"Entry {entry.Index}: Size mismatch - expected {expectedSize}, got {entry.Data.Length}");
            }
        }

        Console.WriteLine($"\nValid TDB entries: {validTdb}");
        Console.WriteLine($"Valid MMAP entries: {validMmap}");
        Console.WriteLine($"Entries with correct size: {sizeMatch}");
        Console.WriteLine($"Entries with wrong size: {sizeMismatch}");

        // The key validation: all entries should decompress to the correct size
        Assert.AreEqual(entries.Count, sizeMatch,
            $"All entries should have correct decompressed size. {sizeMismatch} entries have wrong size.");
    }

    [TestMethod]
    public void CompareDecompressedDataWithQuickBMS()
    {
        var solutionRoot = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "..", "..", "..", ".."));
        var datPath = Path.Combine(solutionRoot, "UIS_LIB_TEAM_LOGOS.dat");
        var ddsFolder = Path.Combine(solutionRoot, "Madden-DAT-Decryptor", "SingleFile");

        Console.WriteLine($"DAT path: {datPath}");
        Console.WriteLine($"DDS folder: {ddsFolder}");

        Assert.IsTrue(File.Exists(datPath), $"DAT file not found: {datPath}");
        Assert.IsTrue(Directory.Exists(ddsFolder), $"DDS folder not found: {ddsFolder}");

        // Read TERF entries
        var terfEntries = TerfReader.Read(datPath);
        Console.WriteLine($"Total TERF entries: {terfEntries.Count}");

        // Read QuickBMS-extracted DDS files
        var ddsFiles = Directory.GetFiles(ddsFolder, "*.DDS", SearchOption.TopDirectoryOnly)
            .OrderBy(f =>
            {
                var name = Path.GetFileNameWithoutExtension(f);
                if (name.StartsWith("File") && int.TryParse(name.Substring(4), out int num))
                    return num;
                return int.MaxValue;
            })
            .ToList();
        Console.WriteLine($"Total DDS files: {ddsFiles.Count}");

        // Filter TERF entries to only MMAP files (QuickBMS only extracts these)
        var mmapEntries = terfEntries.Where(e =>
            e.Data.Length >= 4 &&
            e.Data[0] == 'M' && e.Data[1] == 'M' && e.Data[2] == 'A' && e.Data[3] == 'P'
        ).ToList();
        Console.WriteLine($"MMAP entries: {mmapEntries.Count}");

        // Compare first 10 MMAP entries with QuickBMS DDS files
        for (int i = 0; i < Math.Min(10, Math.Min(mmapEntries.Count, ddsFiles.Count)); i++)
        {
            var ourEntry = mmapEntries[i];
            var quickBmsData = File.ReadAllBytes(ddsFiles[i]);

            var ourMagic = ourEntry.Data.Length >= 4
                ? System.Text.Encoding.ASCII.GetString(ourEntry.Data, 0, 4)
                : "N/A";
            var qbmsMagic = quickBmsData.Length >= 4
                ? System.Text.Encoding.ASCII.GetString(quickBmsData, 0, 4)
                : "N/A";

            bool exactMatch = ourEntry.Data.Length == quickBmsData.Length
                && ourEntry.Data.SequenceEqual(quickBmsData);

            // Count matching bytes at start
            int matchingBytes = 0;
            for (int j = 0; j < Math.Min(ourEntry.Data.Length, quickBmsData.Length); j++)
            {
                if (ourEntry.Data[j] == quickBmsData[j])
                    matchingBytes++;
                else
                    break;
            }

            Console.WriteLine($"Entry {i}: Our size={ourEntry.Data.Length}, QBMS size={quickBmsData.Length}");
            Console.WriteLine($"  Our magic='{ourMagic}', QBMS magic='{qbmsMagic}'");
            Console.WriteLine($"  Algo={ourEntry.Algo}, DecompSize={ourEntry.DecompressedSize}");
            Console.WriteLine($"  ExactMatch={exactMatch}, MatchingBytesAtStart={matchingBytes}");

            // Show first 32 bytes of each
            var ourHex = BitConverter.ToString(ourEntry.Data.Take(32).ToArray()).Replace("-", " ");
            var qbmsHex = BitConverter.ToString(quickBmsData.Take(32).ToArray()).Replace("-", " ");
            Console.WriteLine($"  Our first 32:  {ourHex}");
            Console.WriteLine($"  QBMS first 32: {qbmsHex}");

            // If our data is MMAP, try converting to DDS
            if (ourMagic == "MMAP")
            {
                // Debug: show MMAP header values
                using var dbgMs = new MemoryStream(ourEntry.Data);
                using var dbgReader = new BinaryReader(dbgMs);
                dbgReader.BaseStream.Seek(24, SeekOrigin.Begin);
                int dbgHeaderSize = dbgReader.ReadInt32();
                int dbgPaletteOffset = dbgReader.ReadInt32();
                Console.WriteLine($"  MMAP header: headerSize={dbgHeaderSize}, paletteOffset={dbgPaletteOffset} (0x{dbgPaletteOffset:X})");

                // Show palette bytes at the header-specified offset
                if (dbgPaletteOffset + 16 <= ourEntry.Data.Length)
                {
                    var mmapPal = BitConverter.ToString(ourEntry.Data.Skip(dbgPaletteOffset).Take(16).ToArray()).Replace("-", " ");
                    Console.WriteLine($"  MMAP palette at header offset {dbgPaletteOffset}: {mmapPal}");
                }

                // Also check palette at the very end of the file (last 1024 bytes)
                int endPaletteOffset = ourEntry.Data.Length - 1024;
                if (endPaletteOffset > 0)
                {
                    var endPal = BitConverter.ToString(ourEntry.Data.Skip(endPaletteOffset).Take(16).ToArray()).Replace("-", " ");
                    Console.WriteLine($"  MMAP palette at file end {endPaletteOffset}: {endPal}");
                }

                var convertedDds = MMAPReader.ConvertToDDS(ourEntry.Data);
                if (convertedDds != null)
                {
                    var convMagic = System.Text.Encoding.ASCII.GetString(convertedDds, 0, 4);
                    bool convMatch = convertedDds.Length == quickBmsData.Length
                        && convertedDds.SequenceEqual(quickBmsData);

                    // Count matching bytes
                    int convMatchBytes = 0;
                    for (int j = 0; j < Math.Min(convertedDds.Length, quickBmsData.Length); j++)
                    {
                        if (convertedDds[j] == quickBmsData[j])
                            convMatchBytes++;
                        else
                            break;
                    }

                    Console.WriteLine($"  [CONVERTED] Magic='{convMagic}', Size={convertedDds.Length}, ExactMatch={convMatch}, MatchingBytesAtStart={convMatchBytes}");
                    var convHex = BitConverter.ToString(convertedDds.Take(32).ToArray()).Replace("-", " ");
                    Console.WriteLine($"  Conv first 32: {convHex}");

                    // Also compare palette (at offset 128 in DDS, at paletteOffset in MMAP)
                    if (convertedDds.Length >= 128 + 32 && quickBmsData.Length >= 128 + 32)
                    {
                        var ourPal = BitConverter.ToString(convertedDds.Skip(128).Take(16).ToArray()).Replace("-", " ");
                        var qbmsPal = BitConverter.ToString(quickBmsData.Skip(128).Take(16).ToArray()).Replace("-", " ");
                        Console.WriteLine($"  Our palette:  {ourPal}");
                        Console.WriteLine($"  QBMS palette: {qbmsPal}");
                    }

                    // Compare pixel data (at offset 128+1024 in DDS)
                    if (convertedDds.Length >= 1152 + 32 && quickBmsData.Length >= 1152 + 32)
                    {
                        var ourPix = BitConverter.ToString(convertedDds.Skip(1152).Take(16).ToArray()).Replace("-", " ");
                        var qbmsPix = BitConverter.ToString(quickBmsData.Skip(1152).Take(16).ToArray()).Replace("-", " ");
                        Console.WriteLine($"  Our pixels:   {ourPix}");
                        Console.WriteLine($"  QBMS pixels:  {qbmsPix}");
                    }
                }
                else
                {
                    Console.WriteLine($"  [CONVERTED] Failed to convert MMAP to DDS");
                }
            }
            Console.WriteLine("");
        }
    }

    [TestMethod]
    public void AnalyzePaletteMapping()
    {
        var solutionRoot = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "..", "..", "..", ".."));
        var datPath = Path.Combine(solutionRoot, "UIS_LIB_TEAM_LOGOS.dat");
        var ddsFolder = Path.Combine(solutionRoot, "Madden-DAT-Decryptor", "SingleFile");

        var terfEntries = TerfReader.Read(datPath);
        var ddsFiles = Directory.GetFiles(ddsFolder, "*.DDS", SearchOption.TopDirectoryOnly)
            .OrderBy(f =>
            {
                var name = Path.GetFileNameWithoutExtension(f);
                if (name.StartsWith("File") && int.TryParse(name.Substring(4), out int num))
                    return num;
                return int.MaxValue;
            })
            .ToList();

        var mmapEntries = terfEntries.Where(e =>
            e.Data.Length >= 4 &&
            e.Data[0] == 'M' && e.Data[1] == 'M' && e.Data[2] == 'A' && e.Data[3] == 'P'
        ).ToList();

        // Analyze first entry in detail
        var mmapData = mmapEntries[0].Data;
        var qbmsData = File.ReadAllBytes(ddsFiles[0]);

        // Extract our palette (from file end)
        int ourPaletteOffset = mmapData.Length - 1024;
        byte[] ourPalette = mmapData.Skip(ourPaletteOffset).Take(1024).ToArray();

        // Extract QBMS palette (at offset 128 in DDS)
        byte[] qbmsPalette = qbmsData.Skip(128).Take(1024).ToArray();

        Console.WriteLine("=== PALETTE ANALYSIS ===");
        Console.WriteLine($"Our palette from MMAP offset {ourPaletteOffset}");
        Console.WriteLine($"QBMS palette from DDS offset 128");

        // Check if palettes contain the same colors (in different order)
        var ourColors = new HashSet<uint>();
        var qbmsColors = new HashSet<uint>();

        for (int i = 0; i < 256; i++)
        {
            uint ourColor = BitConverter.ToUInt32(ourPalette, i * 4);
            uint qbmsColor = BitConverter.ToUInt32(qbmsPalette, i * 4);
            ourColors.Add(ourColor);
            qbmsColors.Add(qbmsColor);
        }

        int commonColors = ourColors.Intersect(qbmsColors).Count();
        Console.WriteLine($"Unique colors in our palette: {ourColors.Count}");
        Console.WriteLine($"Unique colors in QBMS palette: {qbmsColors.Count}");
        Console.WriteLine($"Colors in common: {commonColors}");

        // Show first 16 palette entries from each
        Console.WriteLine("\nFirst 16 palette entries (BGRA format):");
        Console.WriteLine("Index | Our Palette          | QBMS Palette");
        Console.WriteLine("------+----------------------+----------------------");
        for (int i = 0; i < 16; i++)
        {
            var ourEntry = $"{ourPalette[i*4]:X2} {ourPalette[i*4+1]:X2} {ourPalette[i*4+2]:X2} {ourPalette[i*4+3]:X2}";
            var qbmsEntry = $"{qbmsPalette[i*4]:X2} {qbmsPalette[i*4+1]:X2} {qbmsPalette[i*4+2]:X2} {qbmsPalette[i*4+3]:X2}";
            Console.WriteLine($"  {i,3} | {ourEntry}             | {qbmsEntry}");
        }

        // Check if there's a simple index remapping
        Console.WriteLine("\nChecking for index remapping pattern...");
        int remappingsFound = 0;
        for (int i = 0; i < 256 && remappingsFound < 10; i++)
        {
            uint ourColor = BitConverter.ToUInt32(ourPalette, i * 4);
            // Find this color in QBMS palette
            for (int j = 0; j < 256; j++)
            {
                uint qbmsColor = BitConverter.ToUInt32(qbmsPalette, j * 4);
                if (ourColor == qbmsColor)
                {
                    Console.WriteLine($"  Our[{i}] = QBMS[{j}] = 0x{ourColor:X8}");
                    remappingsFound++;
                    break;
                }
            }
        }

        // Also check pixel data more thoroughly - compare ALL pixel bytes
        byte[] ourPixels = mmapData.Skip(96).Take(256 * 256).ToArray();
        byte[] qbmsPixels = qbmsData.Skip(1152).Take(256 * 256).ToArray();

        int pixelMismatches = 0;
        int firstMismatchIndex = -1;
        for (int i = 0; i < Math.Min(ourPixels.Length, qbmsPixels.Length); i++)
        {
            if (ourPixels[i] != qbmsPixels[i])
            {
                pixelMismatches++;
                if (firstMismatchIndex == -1) firstMismatchIndex = i;
            }
        }

        Console.WriteLine($"\nPixel data comparison (256x256 = 65536 bytes):");
        Console.WriteLine($"  Our pixel count: {ourPixels.Length}");
        Console.WriteLine($"  QBMS pixel count: {qbmsPixels.Length}");
        Console.WriteLine($"  Mismatches: {pixelMismatches}");
        if (firstMismatchIndex >= 0)
        {
            Console.WriteLine($"  First mismatch at index {firstMismatchIndex} (row {firstMismatchIndex / 256}, col {firstMismatchIndex % 256})");
            Console.WriteLine($"  Our value: {ourPixels[firstMismatchIndex]:X2}, QBMS value: {qbmsPixels[firstMismatchIndex]:X2}");
        }

        // Check different offsets in MMAP for palette data
        Console.WriteLine("\n=== SEARCHING FOR QBMS PALETTE COLORS IN MMAP ===");
        // QBMS palette entry 0: 67 67 67 10
        byte[] qbmsEntry0 = new byte[] { 0x67, 0x67, 0x67, 0x10 };
        for (int offset = 0; offset < mmapData.Length - 4; offset++)
        {
            if (mmapData[offset] == qbmsEntry0[0] &&
                mmapData[offset + 1] == qbmsEntry0[1] &&
                mmapData[offset + 2] == qbmsEntry0[2] &&
                mmapData[offset + 3] == qbmsEntry0[3])
            {
                Console.WriteLine($"  Found QBMS palette entry 0 (67 67 67 10) at MMAP offset {offset} (0x{offset:X})");
            }
        }

        // Check offsets around the header-specified palette location
        Console.WriteLine("\nChecking palette at various offsets:");
        int[] offsets = { 86112, 86144, 86172 - 28, 86172, 86172 + 28 };
        foreach (int off in offsets)
        {
            if (off + 16 <= mmapData.Length && off >= 0)
            {
                var pal = BitConverter.ToString(mmapData.Skip(off).Take(16).ToArray()).Replace("-", " ");
                Console.WriteLine($"  Offset {off}: {pal}");
            }
        }

        // Render both files to PNG and save for visual comparison
        Console.WriteLine("\n=== RENDERING COMPARISON ===");

        // Render our MMAP file
        var ourDds = MMAPReader.ConvertToDDS(mmapData);
        if (ourDds != null)
        {
            var ddsResult = DDSReader.Parse(ourDds);
            if (ddsResult.IsValid && ddsResult.Image != null)
            {
                var converted = ImageConverter.ConvertDDS(ddsResult.Image);
                Console.WriteLine($"Our render: Success={converted.Success}, Width={converted.Width}, Height={converted.Height}");
                if (converted.Success)
                {
                    File.WriteAllBytes(Path.Combine(solutionRoot, "test_our_render.png"), Convert.FromBase64String(converted.Base64PNG));
                    Console.WriteLine($"  Saved to test_our_render.png");
                }
            }
        }

        // Render QBMS DDS file directly
        var qbmsResult = DDSReader.Parse(qbmsData);
        if (qbmsResult.IsValid && qbmsResult.Image != null)
        {
            var converted = ImageConverter.ConvertDDS(qbmsResult.Image);
            Console.WriteLine($"QBMS render: Success={converted.Success}, Width={converted.Width}, Height={converted.Height}");
            if (converted.Success)
            {
                File.WriteAllBytes(Path.Combine(solutionRoot, "test_qbms_render.png"), Convert.FromBase64String(converted.Base64PNG));
                Console.WriteLine($"  Saved to test_qbms_render.png");
            }
        }
    }

    #region Multi-Version Test Coverage

    /// <summary>
    /// Helper method to validate a TERF archive decompresses correctly.
    /// </summary>
    private static void ValidateTerfDecompression(string path, string description)
    {
        if (!File.Exists(path))
        {
            Assert.Inconclusive($"{description} not found: {path}");
            return;
        }

        Console.WriteLine($"Testing {description}: {Path.GetFileName(path)}");
        Console.WriteLine($"  Path: {path}");

        var entries = TerfReader.Read(path);
        Console.WriteLine($"  Total entries: {entries.Count}");

        int validTdb = 0;
        int validMmap = 0;
        int sizeMatch = 0;
        int sizeMismatch = 0;

        foreach (var entry in entries)
        {
            if (EAMaddenRefPack.IsTdbSignature(entry.Data))
                validTdb++;
            else if (EAMaddenRefPack.IsMmapSignature(entry.Data))
                validMmap++;

            // Check if decompressed size matches expected
            int expectedSize = entry.Algo != 0 ? entry.DecompressedSize : entry.Size;
            if (entry.Data.Length == expectedSize)
                sizeMatch++;
            else
            {
                sizeMismatch++;
                if (sizeMismatch <= 5) // Only log first 5 mismatches
                {
                    Console.WriteLine($"  Entry {entry.Index}: Size mismatch - expected {expectedSize}, got {entry.Data.Length}");
                }
            }
        }

        Console.WriteLine($"  Valid TDB entries: {validTdb}");
        Console.WriteLine($"  Valid MMAP entries: {validMmap}");
        Console.WriteLine($"  Other entries: {entries.Count - validTdb - validMmap}");
        Console.WriteLine($"  Entries with correct size: {sizeMatch}/{entries.Count}");

        Assert.AreEqual(entries.Count, sizeMatch,
            $"All entries should have correct decompressed size. {sizeMismatch} entries have wrong size.");
    }

    [TestMethod]
    public void Decompress_SamplesGamedata_DecompressesCorrectly()
    {
        var path = Path.Combine(SamplesRoot, "GAMEDATA.dat");
        ValidateTerfDecompression(path, "Samples GAMEDATA.dat");
    }

    [TestMethod]
    public void Decompress_SamplesGamedataModified_DecompressesCorrectly()
    {
        var path = Path.Combine(SamplesRoot, "GAMEDATA-modified.dat");
        ValidateTerfDecompression(path, "GAMEDATA-modified.dat (2011 mod version)");
    }

    [TestMethod]
    public void Decompress_SamplesGamedataTweaked_DecompressesCorrectly()
    {
        var path = Path.Combine(SamplesRoot, "GAMEDATA-tweaked.dat");
        ValidateTerfDecompression(path, "GAMEDATA-tweaked.dat");
    }

    [TestMethod]
    public void Decompress_SamplesGamedataUncompressed_DecompressesCorrectly()
    {
        var path = Path.Combine(SamplesRoot, "GAMEDATA-uncompressed.dat");
        ValidateTerfDecompression(path, "GAMEDATA-uncompressed.dat");
    }

    [TestMethod]
    public void Decompress_SamplesUisLibTeamLogos_DecompressesCorrectly()
    {
        var path = Path.Combine(SamplesRoot, "UIS_LIB_TEAM_LOGOS.dat");
        ValidateTerfDecompression(path, "UIS_LIB_TEAM_LOGOS.dat");
    }

    [TestMethod]
    public void Decompress_GoldCopyGamedata_HasExpectedEntryCount()
    {
        if (!File.Exists(GoldCopyPath))
        {
            Assert.Inconclusive($"Gold copy not found: {GoldCopyPath}");
            return;
        }

        var entries = TerfReader.Read(GoldCopyPath);

        // Gold copy should have 113 entries based on prior analysis
        Assert.AreEqual(113, entries.Count,
            "Gold copy GAMEDATA.dat should have exactly 113 entries");

        Console.WriteLine($"Gold copy verified: {entries.Count} entries");
    }

    #endregion
}
