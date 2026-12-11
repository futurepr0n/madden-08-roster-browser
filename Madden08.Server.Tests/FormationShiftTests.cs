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
        var r = FormationShift.ShiftSetg(B(15f), B(-0.8f), B(15f), B(-0.8f), 10, -5);
        Assert.AreEqual(16.85f, F(r.x), 1e-4);
        Assert.AreEqual(0.3f, F(r.y), 1e-4);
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
}
