using Madden08.API;
using Madden08.Server.Services.Playbook;

namespace Madden08.Server.Tests;

/// <summary>
/// Checks against EA's original playbook data. Set MADDEN_E40 to an extracted, decompressed
/// GAMEDATA entry 40 (e.g. tools/quickoutput/GAMEDATA_official/00000040.dat).
/// </summary>
[TestClass]
public class EaDataTests
{
    internal static string? E40Path()
    {
        var p = Environment.GetEnvironmentVariable("MADDEN_E40");
        return string.IsNullOrEmpty(p) || !File.Exists(p) ? null : p;
    }

    internal static string TempCopy(string src)
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"e40_{Guid.NewGuid():N}.db");
        File.Copy(src, tmp);
        return tmp;
    }

    static int I(Dictionary<string, object> r, string f) => Convert.ToInt32(r[f]);

    [TestMethod, TestCategory("Data")]
    public void EaRoutes_AnglesMatch()
    {
        var src = E40Path();
        if (src == null) { Assert.Inconclusive("MADDEN_E40 not set"); return; }
        var tmp = TempCopy(src);
        try
        {
            using var api = MaddenAPI.Open(tmp);
            var artl = api.GetTableRecords("ARTL").ToDictionary(r => I(r, "ARTL"));
            var psal = api.GetTableRecords("PSAL").GroupBy(r => I(r, "PSAL"))
                          .ToDictionary(g => g.Key, g => g.OrderBy(r => I(r, "step")).ToList());
            var errors = new List<int>();
            foreach (var plys in api.GetTableRecords("PLYS"))
            {
                if (!artl.TryGetValue(I(plys, "ARTL"), out var a)) continue;
                if (!psal.TryGetValue(I(plys, "PSAL"), out var steps)) continue;
                int n = I(a, "acnt");
                var moves = steps.Where(s => I(s, "code") == 19).ToList();
                if (n < 1 || moves.Count != n) continue;
                int px = 0, py = 0;
                for (int i = 0; i < n; i++)
                {
                    int x = I(a, $"ax{i + 1:D2}"), y = I(a, $"ay{i + 1:D2}");
                    int dx = x - px, dy = y - py; px = x; py = y;
                    if (dx == 0 && dy == 0) continue;
                    int diff = Math.Abs(((RouteStepBuilder.Angle(dx, dy) - I(moves[i], "val2") + 64) % 128 + 128) % 128 - 64);
                    errors.Add(diff);
                }
            }
            Assert.IsTrue(errors.Count > 100, $"only {errors.Count} legs compared");
            errors.Sort();
            int median = errors[errors.Count / 2];
            Console.WriteLine($"legs={errors.Count} median={median} p90={errors[(int)(errors.Count * 0.9)]}");
            Assert.IsTrue(median <= 1, $"median angle error {median}");
        }
        finally { try { File.Delete(tmp); } catch { } }
    }

    [TestMethod, TestCategory("Data")]
    public void UpdateFormation_ShiftsAllVariants_AndRecomputesFm()
    {
        var src = E40Path();
        if (src == null) { Assert.Inconclusive("MADDEN_E40 not set"); return; }
        var tmp = TempCopy(src);
        try
        {
            int setpIndex, setpId, artx0, setl;
            Dictionary<int, float> before;
            int sub0;
            using (var api = MaddenAPI.Open(tmp))
            {
                var setp = api.GetTableRecords("SETP");
                var setg = api.GetTableRecords("SETG");
                var groups = setg.Select((r, i) => (Setp: I(r, "SETP"), Index: i))
                                 .GroupBy(t => t.Setp).ToDictionary(g => g.Key, g => g.Select(t => t.Index).ToList());
                setpIndex = Enumerable.Range(0, setp.Count).First(i => groups.TryGetValue(I(setp[i], "SETP"), out var g) && g.Count >= 2);
                setpId = I(setp[setpIndex], "SETP");
                setl = I(setp[setpIndex], "SETL");
                artx0 = I(setp[setpIndex], "artx");
                before = groups[setpId].ToDictionary(i => i, i => BitConverter.Int32BitsToSingle(I(setg[i], "x___")));
                sub0 = groups[setpId].OrderBy(i => I(setg[i], "SGF_")).First();

                Assert.IsTrue(Madden08.Server.Services.PlaybookService.IsOffensiveFormation(api, setl), "Bears offense entry should read as offense");
                int changed = Madden08.Server.Services.PlaybookService.ApplyFormationDelta(api, setpIndex, artx0 + 10, I(setp[setpIndex], "arty"), offense: true);
                Assert.AreEqual(before.Count, changed);
                api.CompactAndSave();
            }
            using (var api = MaddenAPI.Open(tmp))
            {
                Assert.AreEqual(artx0 + 10, api.GetFieldValue("SETP", "artx", setpIndex));
                foreach (var (i, x0) in before)
                    Assert.AreEqual(x0 + 10f / 5.625f, BitConverter.Int32BitsToSingle(api.GetFieldValue("SETG", "x___", i)), 1e-3, $"SETG row {i}");
                float x = BitConverter.Int32BitsToSingle(api.GetFieldValue("SETG", "x___", sub0));
                float y = BitConverter.Int32BitsToSingle(api.GetFieldValue("SETG", "y___", sub0));
                var fm = Madden08.Server.Services.Playbook.FormationShift.FmFromYards(x, y, offense: true);
                Assert.AreEqual(fm.fmtx, api.GetFieldValue("SETP", "fmtx", setpIndex));
                Assert.AreEqual(fm.fmty, api.GetFieldValue("SETP", "fmty", setpIndex));
            }
        }
        finally { try { File.Delete(tmp); } catch { } }
    }

    [TestMethod, TestCategory("Data")]
    public void UpdateSetPositions_MovesSlotInThatSetOnly()
    {
        var src = E40Path();
        if (src == null) { Assert.Inconclusive("MADDEN_E40 not set"); return; }
        var tmp = TempCopy(src);
        try
        {
            int setl, idx, artx0, arty0, otherIdx, otherArtx;
            using (var api = MaddenAPI.Open(tmp))
            {
                var setp = api.GetTableRecords("SETP");
                idx = Enumerable.Range(0, setp.Count).First(i => I(setp[i], "tabo") == 2);
                setl = I(setp[idx], "SETL"); artx0 = I(setp[idx], "artx"); arty0 = I(setp[idx], "arty");
                otherIdx = Enumerable.Range(0, setp.Count).First(i => I(setp[i], "SETL") != setl && I(setp[i], "tabo") == 2);
                otherArtx = I(setp[otherIdx], "artx");
            }
            var r = Madden08.Server.Services.PlaybookService.UpdateSetPositionsInDb(tmp, setl,
                [new Madden08.Server.Services.SlotPositionUpdate { Slot = 1, X = artx0 + 20, Y = arty0 }]);
            Assert.AreEqual(1, r.updated);
            using (var api = MaddenAPI.Open(tmp))
            {
                Assert.AreEqual(artx0 + 20, api.GetFieldValue("SETP", "artx", idx));
                Assert.AreEqual(otherArtx, api.GetFieldValue("SETP", "artx", otherIdx), "other sets untouched");
            }
        }
        finally { try { File.Delete(tmp); } catch { } }
    }

    [TestMethod, TestCategory("Data")]
    public void FormationSets_ShotgunHas4WR()
    {
        var src = E40Path();
        if (src == null) { Assert.Inconclusive("MADDEN_E40 not set"); return; }
        var tmp = TempCopy(src);
        try
        {
            var fams = Madden08.Server.Services.PlaybookService.GetFormationSetsFromDb(tmp);
            var shotgun = fams.Single(f => f.Name == "Shotgun");
            var set = shotgun.Sets.Single(st => st.Name == "4WR");
            Assert.AreEqual(31, set.SetlId);
            Assert.AreEqual(11, set.Positions.Count);
            Assert.IsTrue(set.PlayCount > 0);
        }
        finally { try { File.Delete(tmp); } catch { } }
    }

    [TestMethod, TestCategory("Data")]
    public void UpdateSet_RejectsOffField()
    {
        var src = E40Path();
        if (src == null) { Assert.Inconclusive("MADDEN_E40 not set"); return; }
        var tmp = TempCopy(src);
        try
        {
            // Shotgun 4WR slot 3 (tabo 4): variants at x = -15 and +8 yd. +21 yd puts the +8 variant at 29.3 > 26.67
            var before = File.ReadAllBytes(tmp);
            var r = Madden08.Server.Services.PlaybookService.UpdateSetPositionsInDb(tmp, 31,
                [new Madden08.Server.Services.SlotPositionUpdate { Slot = 3, X = 132, Y = 74 }]);
            Assert.AreEqual(0, r.updated);
            Assert.IsNotNull(r.error);
            StringAssert.Contains(r.error, "slot 3");
            CollectionAssert.AreEqual(before, File.ReadAllBytes(tmp), "file must be unchanged");
            var r2 = Madden08.Server.Services.PlaybookService.UpdateSetPositionsInDb(tmp, 31,
                [new Madden08.Server.Services.SlotPositionUpdate { Slot = 5, X = 115, Y = 74 }]);
            Assert.AreEqual(1, r2.updated, r2.error);
        }
        finally { try { File.Delete(tmp); } catch { } }
    }
}
