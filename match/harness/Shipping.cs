using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using HockeyGM.Match;
using HockeyGM.Match.Upkeep;

/// <summary>
/// A Windows build made ready for a release on GitHub: the zip for whoever has no game yet, and the list and pack the ones who have it update
/// themselves from (core/Upkeep). All three go up with the release, under these names; its tag is the version with a v before it.
/// </summary>
internal static class Shipping
{
    public static int Make(string build, string into)
    {
        const string exe = "HockeyGM.exe";
        var core = Path.Combine(build, "HockeyGM_Data", "Managed", "HockeyGM.Match.dll");
        if (!File.Exists(Path.Combine(build, exe)) || !File.Exists(core)) return Refuse($"there's no build of the game in {build}");
        // (A build of another version would offer itself as an update for ever.)
        if (File.ReadAllBytes(core).AsSpan().IndexOf(Encoding.Unicode.GetBytes(CoreInfo.Version)) < 0) return Refuse($"that build isn't of version {CoreInfo.Version}");
        // The compiler writes where it worked into what it makes, and that has the builder's Windows name in it: not for everybody to read.
        var name = Encoding.ASCII.GetBytes("\\Users\\" + Environment.UserName + "\\");
        foreach (var f in Manifest.Under(build).Select(f => Path.Combine(build, f)))
        {
            var data = File.ReadAllBytes(f);
            var blanked = false;
            for (int at = 0, n; (n = data.AsSpan(at).IndexOf(name)) >= 0; at += n + name.Length)
            {
                if (!f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) return Refuse($"{f} has a folder of {Environment.UserName}'s in it");
                data.AsSpan(at + n + 7, name.Length - 8).Fill((byte)'-');
                blanked = true;
            }
            if (blanked) File.WriteAllBytes(f, data);
        }
        Directory.CreateDirectory(into);
        Manifest list;
        var pack = Path.Combine(into, Manifest.PackName);
        using (var o = File.Create(pack)) list = Manifest.Make(build, exe, CoreInfo.Version, o);
        var text = list.Write();
        Manifest.Read(text);
        File.WriteAllText(Path.Combine(into, Manifest.ListName), text);
        File.WriteAllText(Path.Combine(build, Manifest.ListName), text); // (so that this build can update itself too)
        var zip = Path.Combine(into, "HockeyGM.zip");
        File.Delete(zip);
        using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
            foreach (var f in list.Files.Select(f => f.Path).Append(Manifest.ListName)) z.CreateEntryFromFile(Path.Combine(build, f), "HockeyGM/" + f, CompressionLevel.Optimal);
        Console.WriteLine($"version {CoreInfo.Version}: {list.Files.Count} files, {list.Files.Sum(f => f.Length) / 1e6:0} MB, in {list.Pieces.Count} pieces; pack {new FileInfo(pack).Length / 1e6:0} MB, zip {new FileInfo(zip).Length / 1e6:0} MB");
        return 0;
    }

    /// <summary>What somebody with one version downloads to have another.</summary>
    public static int Between(string from, string to)
    {
        Manifest a = Manifest.Read(File.ReadAllText(from)), b = Manifest.Read(File.ReadAllText(to));
        var have = a.Pieces.Select(p => p.Name).ToHashSet();
        var need = b.Pieces.Where(p => !have.Contains(p.Name)).ToList();
        Console.WriteLine($"{a.Version} to {b.Version}: {need.Count} pieces, {need.Sum(p => (long)p.Packed) / 1e6:0.0} MB");
        return 0;
    }

    private static int Refuse(string why)
    {
        Console.Error.WriteLine("Not made: " + why);
        return 1;
    }
}
