using Madden08.API.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Madden08.API.Tests.IO;

[TestClass]
public class TerfReaderTests
{
    private const string TestFile = @"C:\Users\Mark\Development\madden-08-roster-browser\UIS_LIB_TEAM_LOGOS.dat";

    [TestMethod]
    public void Read_ShouldParseRealFile()
    {
        if (!File.Exists(TestFile))
        {
            Assert.Inconclusive($"Test file not found: {TestFile}");
            return;
        }

        var entries = TerfReader.Read(TestFile);

        Assert.IsNotNull(entries);
        Assert.IsTrue(entries.Count > 0, "Should have found entries in the TERF file.");

        Console.WriteLine($"Found {entries.Count} entries.");

            foreach (var entry in entries.Take(5))
            {
                Console.WriteLine($"Entry {entry.Index}: Offset={entry.Offset}, Size={entry.Size}, Algo={entry.Algo}, Decomp={entry.DecompressedSize}, DataLen={entry.Data.Length}");
                
                if (entry.Data.Length >= 4)
                {
                    var header = BitConverter.ToString(entry.Data, 0, 4);
                    var headerStr = System.Text.Encoding.ASCII.GetString(entry.Data, 0, 4);
                    // Replace non-printable chars
                    headerStr = new string(headerStr.Select(c => char.IsControl(c) ? '.' : c).ToArray());
                    Console.WriteLine($"  Header: {header} ({headerStr})");
                }

                if (entry.Index == 1)
                {
                    Console.WriteLine("  First 64 bytes of Entry 1:");
                    Console.WriteLine(BitConverter.ToString(entry.Data.Take(64).ToArray()));
                }

                if (entry.Algo != 0)
                {
                    Assert.AreEqual(entry.DecompressedSize, entry.Data.Length, "Data length should match decompressed size for compressed entries.");
                }
                else
                {
                    Assert.AreEqual(entry.Size, entry.Data.Length, "Data length should match size for uncompressed entries.");
                }
            }
        }
    }

