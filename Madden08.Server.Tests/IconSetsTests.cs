using Madden08.API.IO;
using Madden08.Server.Services.ModKit.GamepadIcons;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Madden08.Server.Tests;

[TestClass]
public class IconSetsTests
{
    static bool HasAlpha(Image<Rgba32> img)
    {
        for (int y = 0; y < img.Height; y++)
            for (int x = 0; x < img.Width; x++)
                if (img[x, y].A > 0) return true;
        return false;
    }

    [TestMethod]
    public void PlayStation_HasFaceButtons()
    {
        var set = IconSets.Load(GamepadStyle.PlayStation, "", null);
        for (int b = 1; b <= 4; b++)
        {
            Assert.IsTrue(set.ContainsKey(b), $"button {b}");
            Assert.IsTrue(HasAlpha(set[b]), $"button {b} is empty");
        }
        Assert.AreEqual(12, set.Count);
    }

    [TestMethod]
    public void Custom_FallsBackPerButton()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"cust_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            using (var red = new Image<Rgba32>(10, 10, new Rgba32(255, 0, 0, 255))) red.SaveAsPng(Path.Combine(dir, "1.png"));
            var set = IconSets.Load(GamepadStyle.Custom, "", dir);
            Assert.AreEqual(new Rgba32(255, 0, 0, 255), set[1][5, 5]);
            var ps = IconSets.Load(GamepadStyle.PlayStation, "", null);
            Assert.AreEqual(ps[2].Width, set[2].Width);
            Assert.AreEqual(ps[2][ps[2].Width / 2, 5], set[2][set[2].Width / 2, 5]);
        }
        finally { Directory.Delete(dir, true); }
    }

    [TestMethod]
    public void ControllerPicture_PlayStationFromPack_NumbersNone()
    {
        Assert.IsNotNull(IconSets.ControllerPicture(GamepadStyle.PlayStation, null));
        Assert.IsNull(IconSets.ControllerPicture(GamepadStyle.Numbers, null));
        Assert.IsNull(IconSets.ControllerPicture(GamepadStyle.Custom, null));
    }

    [TestMethod, TestCategory("Data")]
    public void Xbox_FromWorkspaceIcons()
    {
        var ico = Environment.GetEnvironmentVariable("MADDEN_CTRLICONS");
        if (string.IsNullOrEmpty(ico) || !File.Exists(ico)) { Assert.Inconclusive("MADDEN_CTRLICONS not set"); return; }
        var ws = Path.Combine(Path.GetTempPath(), $"ws_{Guid.NewGuid():N}");
        Directory.CreateDirectory(ws);
        File.Copy(ico, Path.Combine(ws, "UIS_LIB_CONTROLLER_ICONS.dat"));
        try
        {
            var set = IconSets.Load(GamepadStyle.Xbox, ws, null);
            Assert.IsTrue(set.ContainsKey(1) && set.ContainsKey(12));
            Assert.IsFalse(set.ContainsKey(9));
            long r = 0, g = 0, bl = 0;
            for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++) { var p = set[1][x, y]; if (p.A > 200) { r += p.R; g += p.G; bl += p.B; } }
            Assert.IsTrue(g > r && g > bl, $"A should be green-dominant ({r},{g},{bl})");
        }
        finally { Directory.Delete(ws, true); }
    }
}
