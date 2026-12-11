using Madden08.Server.Services;
using Madden08.Server.Services.Playbook;

namespace Madden08.Server.Tests;

[TestClass]
public class RouteStepBuilderTests
{
    static RoutePoint P(int x, int y, int c) => new() { XOffset = x, YOffset = y, Command = c };

    [TestMethod]
    public void Angle_Cardinals()
    {
        Assert.AreEqual(32, RouteStepBuilder.Angle(0, -20));  // downfield
        Assert.AreEqual(0, RouteStepBuilder.Angle(20, 0));    // right
        Assert.AreEqual(64, RouteStepBuilder.Angle(-20, 0));  // left
        Assert.AreEqual(96, RouteStepBuilder.Angle(0, 20));   // back (no clamp)
    }

    [TestMethod]
    public void Angle_BackRight_WrapsInto97To127()
    {
        var a = RouteStepBuilder.Angle(5, 20);
        Assert.IsTrue(a > 96 && a <= 127, $"{a}");
    }

    [TestMethod]
    public void Distance_ScaleAndClamp()
    {
        Assert.AreEqual(50, RouteStepBuilder.Distance(0, -20));
        Assert.AreEqual(255, RouteStepBuilder.Distance(0, -200));
        Assert.AreEqual(1, RouteStepBuilder.Distance(0, 0));
    }

    [TestMethod]
    public void OutLeft_RelativeStepsBecomeLegs()
    {
        // UI points are relative steps: 20 downfield, then 30 left
        var s = RouteStepBuilder.Build(new[] { P(0, -20, 19), P(-30, 0, 19) }, false);
        CollectionAssert.AreEqual(new[] { 19, 19, 21, 255 }, s.Select(x => x.Code).ToArray());
        Assert.AreEqual(32, s[0].Val2); Assert.AreEqual(50, s[0].Val1);
        Assert.AreEqual(64, s[1].Val2); Assert.AreEqual(75, s[1].Val1);
    }

    [TestMethod]
    public void Cut_UsesLegDirection()
    {
        // cut step goes up-left
        var s = RouteStepBuilder.Build(new[] { P(10, -20, 19), P(-5, -5, 20) }, false);
        Assert.AreEqual(20, s[1].Code);
        Assert.AreEqual(2, s[1].Val1);
    }

    [TestMethod]
    public void ZeroStep_IsSkipped_TrailerKept()
    {
        var s = RouteStepBuilder.Build(new[] { P(0, -10, 19), P(0, 0, 19) }, false);
        CollectionAssert.AreEqual(new[] { 19, 21, 255 }, s.Select(x => x.Code).ToArray());
    }

    [TestMethod]
    public void RunPlay_UsesCode47AndHoldTrailer()
    {
        var s = RouteStepBuilder.Build(new[] { P(-10, -5, 47) }, true);
        CollectionAssert.AreEqual(new[] { 47, 33, 255 }, s.Select(x => x.Code).ToArray());
    }

    static List<PsalStep> Steps(int n)
    {
        var l = Enumerable.Range(0, n - 1).Select(_ => new PsalStep { Code = 19, Val1 = 10, Val2 = 32, Val3 = 254 }).ToList();
        l.Add(new PsalStep { Code = 255 });
        return l;
    }

    [TestMethod]
    public void Limit_TenFits() => Assert.AreEqual(8, RouteStepBuilder.FitToGameLimit(2, Steps(8))!.Count);

    [TestMethod]
    public void Limit_ElevenWithTerminator_DropsTerminator()
    {
        var r = RouteStepBuilder.FitToGameLimit(2, Steps(9));
        Assert.AreEqual(8, r!.Count);
        Assert.AreNotEqual(255, r[^1].Code);
    }

    [TestMethod]
    public void Limit_Twelve_Rejected() => Assert.IsNull(RouteStepBuilder.FitToGameLimit(2, Steps(10)));

    [TestMethod]
    public void ToAbsolute_RunningSums()
    {
        var a = RouteStepBuilder.ToAbsolute(new[] { P(0, -20, 19), P(-30, 0, 19), P(5, 5, 20) });
        CollectionAssert.AreEqual(new[] { 0, -30, -25 }, a.Select(p => p.XOffset).ToArray());
        CollectionAssert.AreEqual(new[] { -20, -20, -15 }, a.Select(p => p.YOffset).ToArray());
        Assert.AreEqual(20, a[2].Command);
    }

    [TestMethod]
    public void FirstMoveAngle_SkipsCutAndTrailer()
    {
        var steps = new List<PsalStep> { new() { Code = 20, Val1 = 1, Val2 = 1 }, new() { Code = 47, Val2 = 40 }, new() { Code = 33 } };
        Assert.AreEqual(40, RouteStepBuilder.FirstMoveAngle(steps));
        Assert.IsNull(RouteStepBuilder.FirstMoveAngle(new List<PsalStep> { new() { Code = 33 }, new() { Code = 255 } }));
    }

    [TestMethod]
    public void ArtlRange_RejectsYPastSignedByte()
    {
        // ARTL ay/av/at are signed bytes, ax/au signed 16-bit (TDB_WriteARTLPoints)
        Assert.IsNull(RouteStepBuilder.ArtlRangeError(RouteStepBuilder.ToAbsolute(new[] { P(0, -100, 19), P(0, -20, 19) })));
        StringAssert.Contains(RouteStepBuilder.ArtlRangeError(RouteStepBuilder.ToAbsolute(new[] { P(0, -100, 19), P(0, -40, 19) })), "-128");
        Assert.IsNotNull(RouteStepBuilder.ArtlRangeError(new[] { new RoutePoint { XOffset = 0, YOffset = 0, ControlV = 200 } }));
    }
}
