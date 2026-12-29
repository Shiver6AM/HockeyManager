#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace HockeyGM.Game.Tests
{
    public sealed class StyleTests
    {
        /// <summary>
        /// Every sheet is loaded for the whole game, so a class that's switched on and off mustn't have the name of a part of another screen:
        /// with an offer waiting, Trades in the menu at the side was put where the calls to teammates are.
        /// </summary>
        [Test]
        public void WhatIsSwitchedOnNeverMovesAnythingOutOfItsPlace()
        {
            var match = Path.Combine(Application.dataPath, "Match");
            var switched = new SortedSet<string>(Directory.GetFiles(Path.Combine(match, "Runtime"), "*.cs", SearchOption.AllDirectories)
                .SelectMany(f => Regex.Matches(File.ReadAllText(f), "EnableInClassList\\(\"([\\w-]+)\"").Cast<System.Text.RegularExpressions.Match>()).Select(m => m.Groups[1].Value));
            Assert.That(switched, Does.Contain("asking"));
            var wrong = new List<string>();
            foreach (var file in Directory.GetFiles(Path.Combine(match, "Resources", "UI"), "*.uss"))
                foreach (System.Text.RegularExpressions.Match rule in Regex.Matches(Regex.Replace(File.ReadAllText(file), @"/\*.*?\*/", "", RegexOptions.Singleline), @"([^{}]+)\{([^{}]*)\}"))
                    if (Regex.IsMatch(rule.Groups[2].Value, @"position:\s*absolute"))
                        wrong.AddRange(rule.Groups[1].Value.Split(',').Select(s => Regex.Match(s.Trim(), @"^(?:\.gm\s+)?\.([\w-]+)$")).Where(m => m.Success && switched.Contains(m.Groups[1].Value))
                            .Select(m => $"{Path.GetFileName(file)}: {m.Value}"));
            Assert.That(wrong, Is.Empty);
        }
    }
}
