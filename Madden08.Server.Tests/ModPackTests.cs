using System.IO.Compression;
using Madden08.Server.Services.ModKit;

namespace Madden08.Server.Tests;

[TestClass]
public class ModPackTests
{
    static string Tmp(string ext) => Path.Combine(Path.GetTempPath(), $"pack_{Guid.NewGuid():N}{ext}");

    [TestMethod]
    public void RoundTrip_AllParts()
    {
        var p = new ModPack
        {
            Meta = new PackMeta("Test Pack", "Me", "1.0", "desc"),
            Base = new() { ["DB_TEMPLATES.dat"] = "abc" },
            RosterChanges = [new FieldChange("COCH", new() { ["CCID"] = 7 }, "CDID", 29, 0),
                             new FieldChange("TEAM", new() { ["TGID"] = 1 }, "TDNA", "Bears", "ZZ")],
            GamedataEntries = new() { [40] = [1, 2, 3] },
            Files = new() { ["UIS_LIB_X.dat"] = [9, 8] },
        };
        var f = Tmp(".m08pack");
        try
        {
            ModPack.Write(p, f);
            var r = ModPack.Read(f);
            Assert.AreEqual(p.Meta, r.Meta);
            Assert.AreEqual("abc", r.Base["DB_TEMPLATES.dat"]);
            Assert.AreEqual(2, r.RosterChanges.Count);
            Assert.AreEqual(7, Convert.ToInt32(r.RosterChanges[0].Key["CCID"]));
            Assert.AreEqual(0, Convert.ToInt32(r.RosterChanges[0].New));
            Assert.AreEqual("ZZ", r.RosterChanges[1].New?.ToString());
            CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, r.GamedataEntries[40]);
            CollectionAssert.AreEqual(new byte[] { 9, 8 }, r.Files["UIS_LIB_X.dat"]);
        }
        finally { File.Delete(f); }
    }

    [TestMethod]
    public void Read_NotAZip_ReadableError()
    {
        var f = Tmp(".m08pack"); File.WriteAllText(f, "hello");
        try { var e = Assert.ThrowsException<InvalidDataException>(() => ModPack.Read(f)); StringAssert.Contains(e.Message, "not a mod pack"); }
        finally { File.Delete(f); }
    }

    [TestMethod]
    public void Read_FutureFormat_Rejected()
    {
        var f = Tmp(".m08pack");
        using (var z = ZipFile.Open(f, ZipArchiveMode.Create))
        using (var w = new StreamWriter(z.CreateEntry("pack.json").Open())) w.Write("{\"format\":99,\"name\":\"x\"}");
        try { var e = Assert.ThrowsException<InvalidDataException>(() => ModPack.Read(f)); StringAssert.Contains(e.Message, "newer"); }
        finally { File.Delete(f); }
    }

    [TestMethod]
    public void Read_DamagedPackJson_ReadableError()
    {
        foreach (var json in new[] { "{\"format\":\"1\"}", "{\"format\":1,\"roster\":{\"changes\":[{\"field\":\"X\"}]}}", "{\"format\":1,\"files\":[\"a\",\"a\"]}" })
        {
            var f = Tmp(".m08pack");
            using (var z = ZipFile.Open(f, ZipArchiveMode.Create))
            using (var w = new StreamWriter(z.CreateEntry("pack.json").Open())) w.Write(json);
            try { Assert.ThrowsException<InvalidDataException>(() => ModPack.Read(f), json); }
            finally { File.Delete(f); }
        }
    }

    [TestMethod]
    public void RoundTrip_RosterTarget()
    {
        var f = Tmp(".m08pack");
        try { ModPack.Write(new ModPack { RosterTarget = "jinx.ros" }, f); Assert.AreEqual("jinx.ros", ModPack.Read(f).RosterTarget); }
        finally { File.Delete(f); }
    }
}
