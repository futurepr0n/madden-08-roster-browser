using Madden08.API.IO;
using Madden08.Server.Services.ModKit;

namespace Madden08.Server.Tests;

[TestClass]
public class ButtonLabelsTests
{
    static string? Dbt()
    {
        var p = Environment.GetEnvironmentVariable("MADDEN_DBT");
        return p != null && File.Exists(p) ? p : null;
    }

    static string Copy(string src)
    {
        var dst = Path.Combine(Path.GetTempPath(), $"btn_{Guid.NewGuid():N}.dat");
        File.Copy(src, dst);
        return dst;
    }

    static string? Label(List<ButtonLabel> all, int type, int button) =>
        all.FirstOrDefault(l => l.Type == type && l.Button == button)?.Text;

    [TestMethod, TestCategory("Data")]
    public void Read_FindsGenericAndXbox360Sets()
    {
        var dbt = Dbt(); if (dbt == null) { Assert.Inconclusive("MADDEN_DBT not set"); return; }
        var all = ButtonLabels.Read(dbt);
        Assert.AreEqual("1", Label(all, ButtonLabels.GenericGamePad, 0));
        Assert.AreEqual("A", Label(all, ButtonLabels.Xbox360, 0));
    }

    [TestMethod, TestCategory("Data")]
    public void ApplyXbox_RelabelsNumberedSets_LeavesOthersAndOtherEntries()
    {
        var src = Dbt(); if (src == null) { Assert.Inconclusive("MADDEN_DBT not set"); return; }
        var dbt = Copy(src);
        try
        {
            var before = ButtonLabels.Read(dbt);
            ButtonLabels.Apply(dbt, ButtonLabelStyle.Xbox, null);
            var after = ButtonLabels.Read(dbt);

            Assert.AreEqual("A", Label(after, ButtonLabels.GenericGamePad, 0));
            Assert.AreEqual("Y", Label(after, ButtonLabels.GenericGamePad, 3));
            Assert.AreEqual("RT", Label(after, ButtonLabels.GenericGamePad, 11));
            Assert.AreEqual("B", Label(after, 10, 1)); // Logitech Dual Action: numbered set
            // Named sets untouched
            Assert.AreEqual(Label(before, 0, 0), Label(after, 0, 0));       // keyboard
            Assert.AreEqual(Label(before, 7, 9), Label(after, 7, 9));       // Sidewinder
            Assert.AreEqual(before.Count, after.Count);

            var a = TerfReader.Read(src); var b = TerfReader.Read(dbt);
            Assert.AreEqual(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++)
                if (i != ButtonLabels.Entry) CollectionAssert.AreEqual(a[i].Data, b[i].Data, $"entry {i} changed");
        }
        finally { File.Delete(dbt); }
    }

    [TestMethod, TestCategory("Data")]
    public void ApplyPlayStation_UsesPlayStationOrder()
    {
        var src = Dbt(); if (src == null) { Assert.Inconclusive("MADDEN_DBT not set"); return; }
        var dbt = Copy(src);
        try
        {
            ButtonLabels.Apply(dbt, ButtonLabelStyle.PlayStation, null);
            var after = ButtonLabels.Read(dbt);
            Assert.AreEqual("Cross", Label(after, ButtonLabels.GenericGamePad, 0));
            Assert.AreEqual("Triangle", Label(after, ButtonLabels.GenericGamePad, 3));
            Assert.AreEqual("L2", Label(after, ButtonLabels.GenericGamePad, 10));
        }
        finally { File.Delete(dbt); }
    }

    [TestMethod, TestCategory("Data")]
    public void ApplyNumbers_RestoresSourceLabels()
    {
        var src = Dbt(); if (src == null) { Assert.Inconclusive("MADDEN_DBT not set"); return; }
        var dbt = Copy(src);
        try
        {
            ButtonLabels.Apply(dbt, ButtonLabelStyle.Xbox, null);
            ButtonLabels.Apply(dbt, ButtonLabelStyle.Numbers, src);
            var orig = ButtonLabels.Read(src); var now = ButtonLabels.Read(dbt);
            CollectionAssert.AreEqual(orig.Select(l => l.Text).ToList(), now.Select(l => l.Text).ToList());
            Assert.AreEqual(ButtonLabelStyle.Numbers, ButtonLabels.Detect(now));
        }
        finally { File.Delete(dbt); }
    }

    [TestMethod]
    public void Detect_RecognisesStyles()
    {
        List<ButtonLabel> Set(params string[] t) =>
            t.Select((x, i) => new ButtonLabel(ButtonLabels.GenericGamePad, i, x)).ToList();
        Assert.AreEqual(ButtonLabelStyle.Xbox, ButtonLabels.Detect(Set("A", "B", "X", "Y")));
        Assert.AreEqual(ButtonLabelStyle.PlayStation, ButtonLabels.Detect(Set("Cross", "Circle")));
        Assert.AreEqual(ButtonLabelStyle.Numbers, ButtonLabels.Detect(Set("1", "2", "3")));
    }
}
