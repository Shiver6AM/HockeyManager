using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HockeyGM.Match.Upkeep;
using Xunit;

namespace HockeyGM.Match.Tests;

/// <summary>A version of the game brought up to the next: cut in pieces, the missing ones fetched, put together, and in the old one's place.</summary>
public sealed class UpkeepTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "hockey-gm-upkeep-" + Guid.NewGuid().ToString("N"));
    private string Game => Path.Combine(_root, "game");
    private readonly Random _random = new(7);

    public UpkeepTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, true);

    private byte[] Noise(int length)
    {
        var b = new byte[length];
        _random.NextBytes(b);
        return b;
    }

    private static void Put(string folder, string path, byte[] data)
    {
        var to = Path.Combine(folder, path);
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        File.WriteAllBytes(to, data);
    }

    private static Dictionary<string, string> Everything(string folder) =>
        Directory.GetFiles(folder, "*", SearchOption.AllDirectories).ToDictionary(f => Path.GetRelativePath(folder, f).Replace('\\', '/'), f => Convert.ToHexString(File.ReadAllBytes(f).AsSpan()[..Math.Min(64, (int)new FileInfo(f).Length)]) + new FileInfo(f).Length);

    private static (Manifest List, byte[] Pack) Cut(string build, string version)
    {
        using var pack = new MemoryStream();
        return (Manifest.Read(Manifest.Make(build, "HockeyGM.exe", version, pack).Write()), pack.ToArray());
    }

    /// <summary>Version 1 where it's played, with a file of the player's own beside it, and version 2 as it was built.</summary>
    private (Manifest List, byte[] Pack) TwoVersions()
    {
        var big = Noise(3_000_000);
        Put(Game, "HockeyGM.exe", Noise(5000));
        Put(Game, "HockeyGM_Data/big", big);
        Put(Game, "HockeyGM_Data/same", Noise(100_000));
        Put(Game, "HockeyGM_Data/gone", Noise(300));
        File.WriteAllText(Path.Combine(Game, Manifest.ListName), Cut(Game, "1.0.0").List.Write());
        Put(Game, "my notes.txt", Noise(20));
        var built = Path.Combine(_root, "built");
        Put(built, "HockeyGM.exe", Noise(6000));
        Put(built, "HockeyGM_Data/big", big[..1_500_000].Concat(Noise(777)).Concat(big[1_500_000..]).ToArray());
        Put(built, "HockeyGM_Data/same", File.ReadAllBytes(Path.Combine(Game, "HockeyGM_Data/same")));
        Put(built, "HockeyGM_Data/fresh/empty", Array.Empty<byte>());
        Put(built, "HockeyGM_BurstDebugInformation_DoNotShip/x.txt", Noise(10));
        return Cut(built, "2.0.0");
    }

    private void Fetch(Patch p, byte[] pack)
    {
        foreach (var a in p.Asks) p.Got(a, pack[(int)a.From..(int)(a.From + a.Length)]);
    }

    [Fact]
    public void ANewVersionTakesTheOldOnesPlaceWithLittleDownloaded()
    {
        var (list, pack) = TwoVersions();
        Assert.DoesNotContain(list.Files, f => f.Path.Contains("DoNotShip"));
        var before = Everything(Game);
        var patch = Patch.Look(Game, list);
        Assert.InRange(patch.ToDownload, 6000, 500_000); // (of 3.1 MB)
        Fetch(patch, pack);
        patch.Assemble();
        foreach (var (path, what) in before) Assert.Equal(what, Everything(Game)[path]);

        Assert.Equal(Path.GetFullPath(Game), Swap.GameOf(Path.Combine(Game, Swap.Folder, Swap.New)));
        Assert.Null(Swap.GameOf(Game));
        Swap.Go(Game);
        Assert.True(Swap.Clean(Game));
        var now = Everything(Game);
        foreach (var (path, what) in Everything(Path.Combine(_root, "built")).Where(f => Manifest.Ships(f.Key))) Assert.Equal(what, now[path]);
        Assert.Equal(before["my notes.txt"], now["my notes.txt"]);
        Assert.False(now.ContainsKey("HockeyGM_Data/gone"));
        Assert.Equal(list.Write(), File.ReadAllText(Path.Combine(Game, Manifest.ListName)));
        Assert.Equal(0, Patch.Look(Game, list).ToDownload);
    }

    [Fact]
    public void ADownloadThatWasCutOffCarriesOn()
    {
        var (list, pack) = TwoVersions();
        var first = Patch.Look(Game, list);
        var all = first.ToDownload;
        var ask = first.Asks[0];
        first.Got(ask, pack[(int)ask.From..(int)(ask.From + ask.Length)]);
        var second = Patch.Look(Game, list);
        Assert.Equal(all - ask.Length, second.ToDownload);
        Fetch(second, pack);
        second.Assemble();
    }

    [Fact]
    public void ADamagedDownloadIsRefused()
    {
        var (list, pack) = TwoVersions();
        var patch = Patch.Look(Game, list);
        var ask = patch.Asks[0];
        var data = pack[(int)ask.From..(int)(ask.From + ask.Length)];
        Assert.Throws<InvalidDataException>(() => patch.Got(ask, data[..^1]));
        data[data.Length / 2] ^= 1;
        Assert.Throws<InvalidDataException>(() => patch.Got(ask, data));
        Assert.Throws<InvalidDataException>(() => patch.Assemble());
        Assert.Null(Swap.GameOf(Path.Combine(Game, Swap.Folder, Swap.New)));
    }

    [Fact]
    public void AFileThatWasDamagedHereIsReplaced()
    {
        var (list, pack) = TwoVersions();
        var same = Path.Combine(Game, "HockeyGM_Data/same");
        var right = File.ReadAllBytes(same);
        var wrong = (byte[])right.Clone();
        wrong[50_000] ^= 1;
        File.WriteAllBytes(same, wrong);
        var patch = Patch.Look(Game, list);
        Fetch(patch, pack);
        patch.Assemble();
        Swap.Go(Game);
        Assert.Equal(right, File.ReadAllBytes(same));
    }

    [Fact]
    public void AGameWithNoListGetsEverything()
    {
        var (list, pack) = TwoVersions();
        File.Delete(Path.Combine(Game, Manifest.ListName));
        var patch = Patch.Look(Game, list);
        Assert.Equal(pack.Length, patch.ToDownload);
        Fetch(patch, pack);
        patch.Assemble();
        Swap.Go(Game);
        Assert.True(File.Exists(Path.Combine(Game, "HockeyGM_Data/gone"))); // (it can't know whose that is)
    }

    [Fact]
    public void IfAFileWontMoveEverythingGoesBack()
    {
        if (!OperatingSystem.IsWindows()) return; // (elsewhere an open file can be moved)
        var (list, pack) = TwoVersions();
        var patch = Patch.Look(Game, list);
        Fetch(patch, pack);
        patch.Assemble();
        var before = Everything(Game).Where(f => !f.Key.StartsWith(Swap.Folder)).ToDictionary(f => f.Key, f => f.Value);
        using (File.Open(Path.Combine(Game, "HockeyGM_Data/gone"), FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.ThrowsAny<IOException>(() => Swap.Go(Game, 0.3));
        Assert.Equal(before, Everything(Game).Where(f => !f.Key.StartsWith(Swap.Folder)).ToDictionary(f => f.Key, f => f.Value));
        Assert.False(Swap.Interrupted(Game));
        patch.Assemble();
        Swap.Go(Game); // and once it's let go of, it works
        Assert.False(File.Exists(Path.Combine(Game, "HockeyGM_Data/gone")));
    }

    [Fact]
    public void ASwapTheComputerWentOffInIsDoneAgain()
    {
        var (list, pack) = TwoVersions();
        var patch = Patch.Look(Game, list);
        Fetch(patch, pack);
        patch.Assemble();
        Assert.False(Swap.Interrupted(Game));
        // As it would be left: one file away, its new one not there yet.
        var old = Path.Combine(Game, Swap.Folder, "old");
        Directory.CreateDirectory(old);
        File.Move(Path.Combine(Game, "HockeyGM_Data/big"), Path.Combine(old, "big"));
        Assert.True(Swap.Interrupted(Game));
        Swap.Go(Game);
        Assert.Equal(0, Patch.Look(Game, list).ToDownload);
    }

    [Theory]
    [InlineData("../evil.exe")]
    [InlineData("a/../../evil.exe")]
    [InlineData("C:/evil.exe")]
    [InlineData("/evil.exe")]
    [InlineData("a\\evil.exe")]
    [InlineData("a//b")]
    [InlineData("nul.txt")]
    [InlineData("trailing.")]
    [InlineData("x.exe:stream")]
    [InlineData("HockeyGM_Update/new/x")]
    [InlineData("")]
    public void AListCantReachOutOfTheGamesFolder(string path)
    {
        Assert.False(Manifest.Safe(path));
        var (list, _) = TwoVersions();
        Assert.Throws<InvalidDataException>(() => Manifest.Read(list.Write().Replace("HockeyGM_Data/fresh/empty", path)));
    }

    [Fact]
    public void AListThatMakesNoSenseIsRefused()
    {
        var text = TwoVersions().List.Write();
        foreach (var bad in new[] { "", "<html>", text[..^40], text.Replace("hockey-gm-files 1", "hockey-gm-files 2"), text.Replace("HockeyGM.exe", "Other.exe").Replace("\nOther.exe\n", "\nHockeyGM.exe\n"), text + text })
            Assert.Throws<InvalidDataException>(() => Manifest.Read(bad));
    }
}
