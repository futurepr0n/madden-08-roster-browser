using System.Security.Cryptography;
using Madden08.API.IO;
using Madden08.Server.Services;
using Madden08.Server.Services.ModKit;
using Madden08.Server.Services.ModKit.GamepadIcons;

namespace Madden08.Server.Tests;

[TestClass]
public class GamepadStyleApplierTests
{
    static string Tmp() { var d = Path.Combine(Path.GetTempPath(), $"gpa_{Guid.NewGuid():N}"); Directory.CreateDirectory(d); return d; }
    static string Sha(string p) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)));

    static void WriteTerf(string path, int count, Func<int, byte[]> make)
    {
        var entries = Enumerable.Range(0, count).Select(i => { var d = make(i); return new TerfReader.FileEntry(i, 0, d.Length) { Data = d }; }).ToList();
        TerfWriter.Write(path, entries);
    }

    static byte[] Mmap(int w, int h, byte seed, byte r = 100, byte g = 100, byte b = 100)
    {
        var m = MmapAtlasTests.BuildMmap(1, 1, w, h);
        var a = MmapAtlas.Parse(m);
        for (int i = 0; i < a.Palettes[0].Length; i += 4) { a.Palettes[0][i] = r; a.Palettes[0][i + 1] = g; a.Palettes[0][i + 2] = b; a.Palettes[0][i + 3] = 255; }
        Array.Fill(a.Frames[0].Pixels, seed);
        return a.ToBytes();
    }

    static byte[] Ring13()
    {
        var a = MmapAtlas.Parse(MmapAtlasTests.BuildMmap(13, 3, 16, 16));
        for (int p = 0; p < 3; p++)
            for (int i = 0; i < 256; i++)
            {
                byte[] c = i >= 1 && i <= 3 ? [(byte)(40 + p * 80), (byte)(200 - p * 80), (byte)(10 * i), 255] : i == 0 ? [0, 0, 0, 0] : [(byte)i, (byte)i, (byte)(255 - i), 255];
                c.CopyTo(a.Palettes[p], i * 4);
            }
        foreach (var f in a.Frames) Array.Fill(f.Pixels, (byte)10);
        for (int x = 0; x < 16; x++) a.Frames[0].Pixels[x] = 1;
        return a.ToBytes();
    }

    /// <summary>Source folder with synthetic ICONS / STADATA / COMMON files in the game's layout.</summary>
    static string MakeSourceDir(bool stadata = true)
    {
        var d = Tmp();
        WriteTerf(Path.Combine(d, "UIS_LIB_CONTROLLER_ICONS.dat"), 200, i =>
            i >= 177 && i <= 188 ? Mmap(64, 64, 3, 20, 220, 20)              // game Xbox art: green
            : i >= 97 && i <= 176 ? Mmap(64, 64, (byte)(i % 200))           // numbered sets
            : new byte[] { 1, 2, 3, (byte)i });
        if (stadata)
            WriteTerf(Path.Combine(d, "STADATA.dat"), 140, i => i is 129 or 130 or 131 or 132 or 135 or 137 ? Ring13() : new byte[] { 9, 9, (byte)i });
        WriteTerf(Path.Combine(d, "UIS_LIB_COMMON.dat"), 350, i =>
            i is 32 or 37 or 31 or 34 or 348 or 349 or 3 or 7 ? Mmap(32, 32, 5)
            : i is 25 or 282 or 283 or 284 ? Mmap(64, 48, 6)
            : i == 138 ? Mmap(64, 96, 7)
            : new byte[] { 1, (byte)i });
        WriteTerf(Path.Combine(d, "UIS_LIB_FRONT_END.dat"), 160, i => i == 151 ? Mmap(32, 32, 8) : i == 34 ? Mmap(24, 24, 8) : new byte[] { 2, (byte)i });
        return d;
    }

    static (string ws, WorkspaceManifest m) MakeWorkspace(string src, params string[] files)
    {
        var ws = Tmp();
        var m = new WorkspaceManifest { Id = "t", Mode = "folder", SourceDirectory = src };
        foreach (var f in files)
        {
            File.Copy(Path.Combine(src, f), Path.Combine(ws, f));
            m.Origins[f] = "folder:" + src;
            m.SourceHashes[f] = Sha(Path.Combine(src, f));
        }
        return (ws, m);
    }

    static GameFolders NoGame() => new(null, null, Tmp());

    static HashSet<int> Mapped(string file) =>
        GamepadPlaces.All.Where(p => p.File == file && p.Kind != "text").SelectMany(p => p.Entries).ToHashSet();

    static string[] Files => ["UIS_LIB_CONTROLLER_ICONS.dat", "STADATA.dat", "UIS_LIB_COMMON.dat", "UIS_LIB_FRONT_END.dat"];

    [TestMethod]
    public void Apply_ChangesOnlyMappedEntries()
    {
        var src = MakeSourceDir(); var (ws, m) = MakeWorkspace(src, Files);
        var r = GamepadStyleApplier.Apply(ws, m, GamepadStyle.PlayStation, null, NoGame());
        Assert.IsTrue(r.Changed.Count >= 4, string.Join("; ", r.Changed.Concat(r.Skipped)));
        foreach (var f in Files)
        {
            var a = TerfReader.Read(Path.Combine(src, f)); var b = TerfReader.Read(Path.Combine(ws, f));
            Assert.AreEqual(a.Count, b.Count);
            int diff = 0;
            for (int i = 0; i < a.Count; i++)
            {
                if (a[i].Data.SequenceEqual(b[i].Data)) continue;
                Assert.IsTrue(Mapped(f).Contains(i), $"{f} entry {i} changed but is not mapped");
                diff++;
            }
            Assert.IsTrue(diff > 0, $"{f} nothing changed");
        }
        // 64x64 numbered play-call icon 1 became a Cross icon: not the old flat fill any more
        var ic = MmapAtlas.Parse(TerfReader.Read(Path.Combine(ws, "UIS_LIB_CONTROLLER_ICONS.dat"))[97].Data);
        Assert.IsTrue(ic.Frames[0].Pixels.Distinct().Count() > 3);
    }

    [TestMethod]
    public void Apply_Sequence_EndsIdenticalToSource()
    {
        var src = MakeSourceDir(); var (ws, m) = MakeWorkspace(src, Files);
        GamepadStyleApplier.Apply(ws, m, GamepadStyle.Xbox, null, NoGame());
        GamepadStyleApplier.Apply(ws, m, GamepadStyle.PlayStation, null, NoGame());
        GamepadStyleApplier.Apply(ws, m, GamepadStyle.Numbers, null, NoGame());
        foreach (var f in Files)
        {
            var a = TerfReader.Read(Path.Combine(src, f)); var b = TerfReader.Read(Path.Combine(ws, f));
            for (int i = 0; i < a.Count; i++) CollectionAssert.AreEqual(a[i].Data, b[i].Data, $"{f} entry {i}");
        }
    }

    [TestMethod]
    public void Apply_RepeatedStyle_DoesNotStack()
    {
        var src = MakeSourceDir(); var (ws, m) = MakeWorkspace(src, Files);
        GamepadStyleApplier.Apply(ws, m, GamepadStyle.PlayStation, null, NoGame());
        var once = TerfReader.Read(Path.Combine(ws, "STADATA.dat"))[129].Data;
        GamepadStyleApplier.Apply(ws, m, GamepadStyle.PlayStation, null, NoGame());
        CollectionAssert.AreEqual(once, TerfReader.Read(Path.Combine(ws, "STADATA.dat"))[129].Data);
    }

    [TestMethod]
    public void Apply_MissingFile_SkipsPlaceWithReason()
    {
        var src = MakeSourceDir(stadata: false);
        var (ws, m) = MakeWorkspace(src, "UIS_LIB_CONTROLLER_ICONS.dat", "UIS_LIB_COMMON.dat", "UIS_LIB_FRONT_END.dat");
        var r = GamepadStyleApplier.Apply(ws, m, GamepadStyle.PlayStation, null, NoGame());
        Assert.IsTrue(r.Skipped.Any(s => s.Contains("STADATA.dat")), string.Join("; ", r.Skipped));
        Assert.IsTrue(r.Changed.Any(s => s.Contains("Play-call")), string.Join("; ", r.Changed));
        Assert.IsFalse(File.Exists(Path.Combine(ws, "STADATA.dat")));
    }

    [TestMethod]
    public void Apply_CopiesIconsFileFromInstall_OriginInstall()
    {
        var src = MakeSourceDir();
        var install = Tmp(); Directory.CreateDirectory(Path.Combine(install, "data1"));
        var inst = Path.Combine(install, "data1", "UIS_LIB_CONTROLLER_ICONS.dat");
        File.Copy(Path.Combine(src, "UIS_LIB_CONTROLLER_ICONS.dat"), inst);
        var before = Sha(inst);
        var (ws, m) = MakeWorkspace(src, "STADATA.dat", "UIS_LIB_COMMON.dat", "UIS_LIB_FRONT_END.dat");
        var r = GamepadStyleApplier.Apply(ws, m, GamepadStyle.Xbox, null, new GameFolders(install, null, Tmp()));
        Assert.IsTrue(File.Exists(Path.Combine(ws, "UIS_LIB_CONTROLLER_ICONS.dat")), string.Join("; ", r.Skipped));
        Assert.AreEqual("install", m.Origins["UIS_LIB_CONTROLLER_ICONS.dat"]);
        Assert.AreEqual(before, Sha(inst), "install file must not be written");
        // and the numbered sets now hold Xbox (green) art
        var e97 = MmapAtlas.Parse(TerfReader.Read(Path.Combine(ws, "UIS_LIB_CONTROLLER_ICONS.dat"))[97].Data);
        Assert.IsTrue(e97.Palettes[0].Where((_, i) => i % 4 == 1).Any(g => g > 150));
        // Numbers afterwards restores from the install copy
        GamepadStyleApplier.Apply(ws, m, GamepadStyle.Numbers, null, new GameFolders(install, null, Tmp()));
        CollectionAssert.AreEqual(TerfReader.Read(inst)[97].Data, TerfReader.Read(Path.Combine(ws, "UIS_LIB_CONTROLLER_ICONS.dat"))[97].Data);
    }

    [TestMethod]
    public void Apply_WithPendingRosterEdits_Refuses()
    {
        var src = MakeSourceDir(); var (ws, m) = MakeWorkspace(src, Files);
        var before = Files.Select(f => Sha(Path.Combine(ws, f))).ToArray();
        var ex = Assert.ThrowsException<InvalidOperationException>(() =>
            GamepadStyleApplier.Apply(ws, m, GamepadStyle.PlayStation, null, NoGame(), () => true));
        StringAssert.Contains(ex.Message, "unsaved");
        CollectionAssert.AreEqual(before, Files.Select(f => Sha(Path.Combine(ws, f))).ToArray());
    }

    [TestMethod]
    public void Apply_NeverWritesSource()
    {
        var src = MakeSourceDir(); var (ws, m) = MakeWorkspace(src, Files);
        var before = Files.Select(f => Sha(Path.Combine(src, f))).ToArray();
        foreach (var s in new[] { GamepadStyle.Xbox, GamepadStyle.PlayStation, GamepadStyle.Numbers })
            GamepadStyleApplier.Apply(ws, m, s, null, NoGame());
        CollectionAssert.AreEqual(before, Files.Select(f => Sha(Path.Combine(src, f))).ToArray());
    }

    [TestMethod]
    public void Places_AllHaveKnownKinds()
    {
        foreach (var p in GamepadPlaces.All) Assert.IsTrue(p.Kind is "text" or "singleIcon" or "atlas" or "picture", p.Name);
        foreach (var p in GamepadPlaces.All.Where(p => p.Kind == "singleIcon")) Assert.AreEqual(p.Entries.Length, p.Buttons.Length, p.Name);
    }

    [TestMethod, TestCategory("Data")]
    public void Apply_RealFiles_PlayStation_ThenNumbers_RestoresSource()
    {
        var sta = Environment.GetEnvironmentVariable("MADDEN_STADATA"); var ico = Environment.GetEnvironmentVariable("MADDEN_CTRLICONS");
        if (string.IsNullOrEmpty(sta) || !File.Exists(sta) || string.IsNullOrEmpty(ico) || !File.Exists(ico)) { Assert.Inconclusive("env not set"); return; }
        var src = Tmp(); File.Copy(sta, Path.Combine(src, "STADATA.dat")); File.Copy(ico, Path.Combine(src, "UIS_LIB_CONTROLLER_ICONS.dat"));
        var (ws, m) = MakeWorkspace(src, "STADATA.dat", "UIS_LIB_CONTROLLER_ICONS.dat");
        var r = GamepadStyleApplier.Apply(ws, m, GamepadStyle.PlayStation, null, NoGame());
        Assert.IsTrue(r.Changed.Any(c => c.Contains("Receiver")), string.Join("; ", r.Changed.Concat(r.Skipped)));
        var s0 = TerfReader.Read(Path.Combine(src, "STADATA.dat")); var s1 = TerfReader.Read(Path.Combine(ws, "STADATA.dat"));
        for (int i = 0; i < s0.Count; i++)
            if (i is 129 or 130 or 131 or 132 or 135 or 137) CollectionAssert.AreNotEqual(s0[i].Data, s1[i].Data, $"entry {i}");
            else CollectionAssert.AreEqual(s0[i].Data, s1[i].Data, $"entry {i}");
        GamepadStyleApplier.Apply(ws, m, GamepadStyle.Numbers, null, NoGame());
        s1 = TerfReader.Read(Path.Combine(ws, "STADATA.dat"));
        for (int i = 0; i < s0.Count; i++) CollectionAssert.AreEqual(s0[i].Data, s1[i].Data, $"entry {i}");
    }

    [TestMethod]
    public void InstallLookup_PrefersData0_SameAsWorkspaceFiles()
    {
        var install = Tmp();
        foreach (var d in new[] { "data0", "data1" }) { Directory.CreateDirectory(Path.Combine(install, d)); File.WriteAllText(Path.Combine(install, d, "X.dat"), d); }
        var m = new WorkspaceManifest { Id = "t", GameInstallDir = install };
        var a = GamepadStyleApplier.InstallFile(install, "X.dat");
        Assert.AreEqual(Path.Combine(install, "data0", "X.dat"), a);
        Assert.AreEqual(a, WorkspaceFiles.SourceOf(m, "X.dat", "install"));
    }

    [TestMethod]
    public void Apply_RefusedByWriteGuard_WritesNothing()
    {
        var src = MakeSourceDir(); var (ws, m) = MakeWorkspace(src, Files);
        var before = Files.Select(f => Sha(Path.Combine(ws, f))).ToArray();
        var old = GameWriteGuard.Default;
        GameWriteGuard.Default = new GameWriteGuard(() => new GameFolders(null, null, Path.Combine(Tmp(), "elsewhere")));
        try
        {
            Assert.ThrowsException<UnauthorizedAccessException>(() => GamepadStyleApplier.Apply(ws, m, GamepadStyle.PlayStation, null, NoGame()));
        }
        finally { GameWriteGuard.Default = old; }
        CollectionAssert.AreEqual(before, Files.Select(f => Sha(Path.Combine(ws, f))).ToArray());
    }

    [TestMethod]
    public void Apply_CorruptCustomPng_WritesNothing()
    {
        var src = MakeSourceDir();
        var install = Tmp(); Directory.CreateDirectory(Path.Combine(install, "data1"));
        File.Copy(Path.Combine(src, "UIS_LIB_CONTROLLER_ICONS.dat"), Path.Combine(install, "data1", "UIS_LIB_CONTROLLER_ICONS.dat"));
        var (ws, m) = MakeWorkspace(src, "STADATA.dat", "UIS_LIB_COMMON.dat", "UIS_LIB_FRONT_END.dat");
        var custom = Path.Combine(ws, GamepadStyleApplier.CustomDirName); Directory.CreateDirectory(custom);
        File.WriteAllBytes(Path.Combine(custom, "3.png"), [1, 2, 3, 4, 5, 6, 7, 8, 9]);
        var before = new[] { "STADATA.dat", "UIS_LIB_COMMON.dat", "UIS_LIB_FRONT_END.dat" }.Select(f => Sha(Path.Combine(ws, f))).ToArray();
        Assert.ThrowsException<SixLabors.ImageSharp.UnknownImageFormatException>(() =>
            GamepadStyleApplier.Apply(ws, m, GamepadStyle.Custom, custom, new GameFolders(install, null, Tmp())));
        Assert.IsFalse(File.Exists(Path.Combine(ws, "UIS_LIB_CONTROLLER_ICONS.dat")), "install copy must not be left behind");
        Assert.IsFalse(m.Origins.ContainsKey("UIS_LIB_CONTROLLER_ICONS.dat"));
        CollectionAssert.AreEqual(before, new[] { "STADATA.dat", "UIS_LIB_COMMON.dat", "UIS_LIB_FRONT_END.dat" }.Select(f => Sha(Path.Combine(ws, f))).ToArray());
    }

    [TestMethod]
    public void Apply_AtlasEqualsOneBatch()
    {
        var src = MakeSourceDir(); var (ws, m) = MakeWorkspace(src, "STADATA.dat");
        GamepadStyleApplier.Apply(ws, m, GamepadStyle.PlayStation, null, NoGame());
        var place = GamepadPlaces.All.First(p => p.File == "STADATA.dat" && p.Kind == "atlas");
        var entry = place.Entries[0];
        var expected = MmapAtlas.Parse(TerfReader.Read(Path.Combine(src, "STADATA.dat"))[entry].Data);
        var icons = IconSets.Load(GamepadStyle.PlayStation, ws, null);
        try
        {
            var frames = place.Buttons.Where(b => icons.ContainsKey(b) && b - 1 < expected.Frames.Count).ToDictionary(b => b - 1, b => icons[b]);
            IconComposer.ReplaceAtlasFrames(expected, frames);
        }
        finally { foreach (var i in icons.Values) i.Dispose(); }
        CollectionAssert.AreEqual(expected.ToBytes(), TerfReader.Read(Path.Combine(ws, "STADATA.dat"))[entry].Data);
    }
}
