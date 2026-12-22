#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>The games that come with the match: match/fixtures in the project, and packed into Resources in a build.</summary>
    public static class Fixtures
    {
        /// <summary>Where a build finds them; PlayerBuilder puts them there while it works.</summary>
        public const string Packed = "Fixtures";
        private const string Ending = ".setup";

        /// <summary>match/fixtures beside the Unity project. Only the editor has it.</summary>
        public static string Dir => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "fixtures"));

        /// <summary>Every setup, by name ("game-243").</summary>
        public static List<(string Name, string Text)> All()
        {
            var all = Application.isEditor
                ? Directory.GetFiles(Dir, "*" + Ending + ".json").Select(f => (Path.GetFileNameWithoutExtension(f), File.ReadAllText(f)))
                : Resources.LoadAll<TextAsset>(Packed).Select(t => (t.name, t.text));
            return all.Select(f => (f.Item1.Replace(Ending, ""), f.Item2)).OrderBy(f => f.Item1, StringComparer.Ordinal).ToList();
        }

        public static string Setup(string name) => All().First(f => f.Name == name).Text;
    }
}
