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
            Console.WriteLine($"Entry {entry.Index}: Offset={entry.Offset}, Size={entry.Size}, Algo={entry.Algo}, DataLen={entry.Data.Length}");
            Assert.AreEqual(entry.Size, entry.Data.Length);
        }
    }
}
