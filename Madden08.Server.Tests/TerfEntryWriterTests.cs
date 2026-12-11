using Madden08.API.IO;
using Madden08.Server.Services.ModKit;

namespace Madden08.Server.Tests;

[TestClass]
public class TerfEntryWriterTests
{
    static string? Dbt()
    {
        var p = Environment.GetEnvironmentVariable("MADDEN_DBT");
        return string.IsNullOrEmpty(p) || !File.Exists(p) ? null : p;
    }

    [TestMethod, TestCategory("Data")]
    public void ReplaceEntry_RoundTrip_OtherEntriesIdentical()
    {
        var dbt = Dbt();
        if (dbt == null) { Assert.Inconclusive("MADDEN_DBT not set"); return; }
        var src = Path.Combine(Path.GetTempPath(), $"dbt_src_{Guid.NewGuid():N}.dat");
        var outp = Path.Combine(Path.GetTempPath(), $"dbt_out_{Guid.NewGuid():N}.dat");
        File.Copy(dbt, src);
        try
        {
            var before = TerfReader.Read(src);
            var entry5 = before[5].Data;
            TerfEntryWriter.ReplaceEntry(src, 5, entry5, outp);
            var after = TerfReader.Read(outp);
            Assert.AreEqual(before.Count, after.Count);
            for (int i = 0; i < before.Count; i++)
                CollectionAssert.AreEqual(before[i].Data, after[i].Data, $"entry {i}");
            Assert.AreEqual((byte)'D', after[5].Data[0]);
        }
        finally { File.Delete(src); if (File.Exists(outp)) File.Delete(outp); }
    }

    [TestMethod, TestCategory("Data")]
    public void ReplaceEntry_BadIndex_Throws()
    {
        var dbt = Dbt();
        if (dbt == null) { Assert.Inconclusive("MADDEN_DBT not set"); return; }
        var outp = Path.Combine(Path.GetTempPath(), $"dbt_out_{Guid.NewGuid():N}.dat");
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => TerfEntryWriter.ReplaceEntry(dbt, 9999, [1, 2], outp));
        Assert.IsFalse(File.Exists(outp));
    }
}
