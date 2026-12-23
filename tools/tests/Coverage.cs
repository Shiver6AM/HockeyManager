// Run by tools/tests/map.ts inside the open Unity editor (not part of the project): which lines a fixture ran, from the engine's own coverage.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine.TestTools;

public static class TestMap
{
    /// <summary>Counting starts with the next domain, which this asks for: a fresh one, so nothing an earlier fixture kept is reused.</summary>
    public static string Fresh(bool on)
    {
        Coverage.enabled = on;
        EditorApplication.delayCall += EditorUtility.RequestScriptReload;
        return on.ToString();
    }

    public static string Start()
    {
        Coverage.ResetAll();
        return "ok";
    }

    public static string Read(string to)
    {
        var lines = new Dictionary<string, SortedSet<uint>>();
        const BindingFlags every = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name.StartsWith("HockeyGM") && !a.GetName().Name.Contains("Tests")))
            foreach (var t in a.GetTypes())
                foreach (var m in t.GetMembers(every).OfType<MethodBase>())
                {
                    if (m.IsAbstract || m.ContainsGenericParameters) continue;
                    CoveredSequencePoint[] points;
                    try { points = Coverage.GetSequencePointsFor(m); }
                    catch (Exception) { continue; } // made by the runtime: no source
                    foreach (var p in points.Where(p => p.hitCount > 0))
                    {
                        var file = p.filename.Replace('\\', '/');
                        if (!lines.TryGetValue(file, out var ran)) lines[file] = ran = new SortedSet<uint>();
                        ran.Add(p.line);
                    }
                }
        File.WriteAllLines(to, lines.Select(l => l.Key + "|" + string.Join(",", l.Value)));
        return lines.Count + " files";
    }
}
