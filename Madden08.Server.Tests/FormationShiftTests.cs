using Madden08.Server.Services.Playbook;

namespace Madden08.Server.Tests;

[TestClass]
public class FormationShiftTests
{
    static int B(float f) => BitConverter.SingleToInt32Bits(f);
    static float F(int b) => BitConverter.Int32BitsToSingle(b);

    [TestMethod]
    public void Setg_ShiftsYards()
    {
        // game scale: 5.625 art units per yard across, 5.366 (110*0.04878) per yard downfield (y inverted)
        var r = FormationShift.ShiftSetg(B(15f), B(-0.8f), B(15f), B(-0.8f), 10, -5);
        Assert.AreEqual(15f + 10f / 5.625f, F(r.x), 1e-4);
        Assert.AreEqual(-0.8f + 5f / (110f * 0.04878049f), F(r.y), 1e-4);
        Assert.AreEqual(r.x, r.fx);
        Assert.AreEqual(r.y, r.fy);
    }

    [TestMethod]
    public void Setg_LeavesDifferentFlipAlone()
    {
        var r = FormationShift.ShiftSetg(B(-2f), B(-5f), B(-5f), B(-2.2f), 10, 0);
        Assert.AreEqual(B(-5f), r.fx);
        Assert.AreEqual(B(-2.2f), r.fy);
    }

    [TestMethod]
    public void Fmt_ScalesAndClampsAtZero()
    {
        Assert.AreEqual(204, FormationShift.ShiftFmt(182, 10, FormationShift.FmtPerArtX));
        Assert.AreEqual(0, FormationShift.ShiftFmt(5, -10, FormationShift.FmtPerArtX));
    }

    [TestMethod]
    public void FmFromYards_Offense_GameFormula()
    {
        // fmtx = clamp(x*(2/3)*15 + 180, 8, 352); fmty = clamp(min(y+0.6,0)*-12 + 12, 16, 94)
        Assert.AreEqual((330, 16), FormationShift.FmFromYards(15f, -0.8f, offense: true));
        Assert.AreEqual((180, 76), FormationShift.FmFromYards(0f, -6f, offense: true));
        Assert.AreEqual((352, 94), FormationShift.FmFromYards(40f, -20f, offense: true));
        Assert.AreEqual((8, 16), FormationShift.FmFromYards(-40f, 5f, offense: true));
    }

    [TestMethod]
    public void FmFromYards_Defense_GameFormula()
    {
        // fmtx = clamp(x*(2/3)*17 + 180, 0, 360); fmty = clamp((y-1.625)*-9 + 95, 16, 110)
        Assert.AreEqual((236, 82), FormationShift.FmFromYards(5f, 3f, offense: false));
        Assert.AreEqual((0, 16), FormationShift.FmFromYards(-30f, 20f, offense: false));
        Assert.AreEqual((360, 110), FormationShift.FmFromYards(30f, -5f, offense: false));
    }
}
