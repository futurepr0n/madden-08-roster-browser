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
}
