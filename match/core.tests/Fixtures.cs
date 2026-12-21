using System;
using System.IO;
using HockeyGM.Match.Contract;

namespace HockeyGM.Match.Tests
{
    internal static class Fixtures
    {
        public static string Dir
        {
            get
            {
                var dir = new DirectoryInfo(AppContext.BaseDirectory);
                while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "fixtures"))) dir = dir.Parent;
                return dir == null ? throw new DirectoryNotFoundException("match/fixtures") : Path.Combine(dir.FullName, "fixtures");
            }
        }

        public static MatchSetup Setup(string name) => ContractJson.ReadSetup(File.ReadAllText(Path.Combine(Dir, name + ".setup.json")));

        /// <summary>The regular-season fixture and the playoff one.</summary>
        public const string Regular = "game-243";
        public const string Playoff = "game-101001";
    }
}
