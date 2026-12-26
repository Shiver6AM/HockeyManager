#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace HockeyGM.Game
{
    /// <summary>
    /// Writes down what went wrong, in a folder on the player's own computer and nowhere else: one text file an error, with the last
    /// lines of the log. It hears the log from any thread, and it never throws. No Unity in here; <see cref="Crashes"/> has that.
    /// </summary>
    public sealed class CrashLog
    {
        /// <summary>The last lines of the log that go in a report.</summary>
        public const int Lines = 50;
        /// <summary>Reports a run, at most: an error every frame shouldn't fill the disk.</summary>
        public const int MostARun = 10;
        /// <summary>Files kept, the newest.</summary>
        public const int Kept = 20;
        private const int LongestLine = 2000, LongestStack = 20000;

        /// <summary>What was on screen, set as it changes.</summary>
        public volatile string Where = "";

        private readonly string _folder, _about;
        private readonly object _line = new object();
        private readonly Queue<string> _last = new Queue<string>();
        private readonly HashSet<string> _seen = new HashSet<string>();
        [ThreadStatic] private static bool _writing;

        /// <param name="about">The game's version and the computer's, a line each.</param>
        public CrashLog(string folder, string about) => (_folder, _about) = (folder, about);

        /// <summary>A line of the log. Returns the report's file if it was an error worth one.</summary>
        public string? Hear(string? message, string? stack, string kind, bool error)
        {
            if (_writing) return null; // (something in here was logged)
            _writing = true;
            try
            {
                lock (_line)
                {
                    var (now, said) = (DateTime.Now, Cut(message ?? "", LongestLine));
                    string? file = null;
                    if (error && _seen.Count < MostARun && _seen.Add(Same(said, stack ?? "")))
                        file = Write(now, Report(now, kind, said, Cut(stack ?? "", LongestStack)));
                    _last.Enqueue($"{now.ToString("HH:mm:ss", CultureInfo.InvariantCulture)} {kind}: {said}");
                    while (_last.Count > Lines) _last.Dequeue();
                    return file;
                }
            }
            catch (Exception)
            {
                return null; // no report is better than another error
            }
            finally
            {
                _writing = false;
            }
        }

        /// <summary>What makes two errors the same one: the words, whatever the numbers in them, and where it happened.</summary>
        private static string Same(string message, string stack) => Regex.Replace(message, "[0-9]+", "0") + "\n" + stack.TrimStart().Split('\n')[0];

        private string Report(DateTime now, string kind, string message, string stack)
        {
            var s = new StringBuilder();
            s.Append("Hockey GM ran into an error. This file is only on this computer; nothing was sent.\n\n");
            s.Append("Time: ").Append(now.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture)).Append('\n');
            s.Append(_about.TrimEnd()).Append('\n');
            s.Append("On screen: ").Append(Where == "" ? "starting up" : Where).Append("\n\n");
            s.Append(kind).Append(": ").Append(message).Append("\n\n");
            s.Append(stack.Trim() == "" ? "(no stack)" : stack.Trim()).Append("\n\n");
            s.Append("The log before it:\n");
            foreach (var l in _last) s.Append(l).Append('\n');
            return Clean(s.ToString()).Replace("\r", "").Replace("\n", "\r\n"); // (Notepad's line ends)
        }

        private string Write(DateTime now, string text)
        {
            Directory.CreateDirectory(_folder);
            // (Named so that the order of the names is the order they were written in.)
            var file = Path.Combine(_folder, $"crash-{now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}-{_seen.Count:00}.txt");
            File.WriteAllText(file, text);
            foreach (var old in Old(Directory.GetFiles(_folder, "crash-*.txt"))) File.Delete(old);
            return file;
        }

        /// <summary>The files there are too many of: all but the newest.</summary>
        public static List<string> Old(IEnumerable<string> files) => files.OrderByDescending(f => Path.GetFileName(f), StringComparer.Ordinal).Skip(Kept).ToList();

        /// <summary>No longer than this, cut between words so that half a token can't get past <see cref="Clean"/>.</summary>
        private static string Cut(string s, int most)
        {
            if (s.Length <= most) return s;
            var at = most;
            while (at > most / 2 && !char.IsWhiteSpace(s[at])) at--;
            return s.Substring(0, at > most / 2 ? at : most) + " ...";
        }

        private const string Gone = "(removed)";

        private static readonly (Regex Find, string Put)[] Secrets =
        {
            // What follows an address: a website's codes and tokens are often there. And who's signing in, before it.
            (Of(@"(https?://)[^\s/@]{1,200}@"), "$1"),
            (Of(@"(https?://[^\s?#""'<>]+)[?#][^\s""'<>]+"), "$1?" + Gone),
            (Of(@"[^\s@<>""'(),;:=/\\]{1,64}@[^\s@<>""'(),;:=/\\]{1,200}\.[a-z]{2,}"), Gone),
            (Of(@"\b(bearer|basic)\s+[^\s""',;]+"), "$1 " + Gone),
            (Of(@"\b([\w-]{0,40}(?:token|password|passwd|secret|session|cookie|authorization|api[_-]?key)[""']?\s*[:=]\s*)(?!\s*(?:bearer|basic)\b)(?:""[^""\r\n]*""|'[^'\r\n]*'|[^\s,;&}""']+)"), "$1" + Gone),
            // Anything long and random: with a digit in it, or longer than any name in the code.
            (Of(@"(?<![\w-])(?:(?=[a-z_-]*[0-9])[\w-]{24,}|[\w-]{40,})"), Gone),
            // (A code to sign in with is eight letters and digits, often with a dash. "Error code: 404" can stay.)
            (Of(@"\b(code[""']?\s*[:=]?\s*[""']?)[a-z0-9]{4}[- ]?[a-z0-9]{4}\b"), "$1" + Gone),
            (new Regex(@"\b[A-Z2-9]{4}-?[A-Z2-9]{4}\b", RegexOptions.CultureInvariant), Gone),
            (Of(@"\beyJ[\w-]+\.[\w-]+(?:\.[\w-]+)?"), Gone),
            // Not a secret, but it's often somebody's whole name.
            (Of(@"([a-z]:[\\/]+Users[\\/]+)[^\\/\r\n]+"), "$1(you)"),
        };

        private static Regex Of(string pattern) => new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>The text without tokens, sign-in codes, email addresses, or anything that looks like one.</summary>
        public static string Clean(string text)
        {
            foreach (var (find, put) in Secrets) text = find.Replace(text, put);
            return text;
        }
    }
}
