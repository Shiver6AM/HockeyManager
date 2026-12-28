#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using HockeyGM.Match.Upkeep;
using UnityEngine;
using UnityEngine.Networking;

namespace HockeyGM.Game
{
    /// <summary>
    /// The newer version, downloaded and put in this one's place: what isn't here already comes from the release's page, the whole new version is put
    /// together beside this one (<see cref="Patch"/>) and started, and it takes the old one's place as soon as that has closed (<see cref="Swap"/>).
    /// </summary>
    public sealed class Updater : MonoBehaviour
    {
        private const string Finish = "-finish-update", Updated = "-updated", Failed = "-update-failed";
        private const int AtOnce = 4, Tries = 4;

        /// <summary>The folder the game is in.</summary>
        private static string Game => Path.GetDirectoryName(Application.dataPath)!;

        public static bool Can => Application.platform == RuntimePlatform.WindowsPlayer && !Application.isBatchMode;

        /// <summary>What it's doing, how far that is (0 to 1), and whether it's gone wrong.</summary>
        public string Doing { get; private set; } = "Seeing what's new";
        public float Share { get; private set; }
        public bool Wrong { get; private set; }
        /// <summary>Too late to stop it: the new version has been started.</summary>
        public bool Leaving { get; private set; }

        private readonly CancellationTokenSource _stop = new CancellationTokenSource();
        private Release _to = null!;
        private bool _background;
        private int _open;
        private long _got;
        private string? _trouble;

        public static Updater Begin(GameObject on, Release to)
        {
            var u = on.AddComponent<Updater>();
            u._to = to;
            u.StartCoroutine(u.Work());
            return u;
        }

        /// <summary>For a test: as it looks part of the way.</summary>
        internal void Say(string doing, float share, bool wrong = false) => (Doing, Share, Wrong) = (doing, share, wrong);

        public void Stop()
        {
            if (!Leaving) Destroy(this);
        }

        private void Awake() => (_background, Application.runInBackground) = (Application.runInBackground, true);

        private void OnDestroy()
        {
            _stop.Cancel();
            Application.runInBackground = _background;
        }

        private void Trouble(string words)
        {
            StopAllCoroutines();
            _stop.Cancel();
            Say(words, 0, true);
        }

        private IEnumerator Work()
        {
            using (var web = UnityWebRequest.Get(_to.File(Manifest.ListName)))
            {
                web.timeout = 60;
                yield return web.SendWebRequest();
                if (web.responseCode != 200 || web.result != UnityWebRequest.Result.Success)
                {
                    Trouble("GitHub doesn't answer. Try again in a while.");
                    yield break;
                }
                var text = web.downloadHandler.text;
                Patch? patch = null;
                yield return Away(() =>
                {
                    var next = Manifest.Read(text);
                    if (next.Version != _to.Version) throw new InvalidDataException("It's another version's list");
                    patch = Patch.Look(Game, next, _stop.Token);
                    if (Room() is { } room && room < patch.Room) throw new IOException($"It needs {patch.Room / 1e9:0.0} GB free on this disk until it's done, and there's {room / 1e9:0.0}.");
                });
                if (patch == null) yield break;

                var whole = patch.ToDownload;
                var asks = new Queue<Patch.Ask>(patch.Asks);
                while (asks.Count > 0 || _open > 0)
                {
                    while (_open < AtOnce && asks.Count > 0) StartCoroutine(Fetch(patch, asks.Dequeue()));
                    Say($"Downloading, {_got / 1e6:0} of {whole / 1e6:0} MB", whole == 0 ? 1 : (float)((double)_got / whole));
                    yield return null;
                    if (_trouble != null)
                    {
                        Trouble(_trouble);
                        yield break;
                    }
                }

                var share = 0.0;
                var done = false;
                StartCoroutine(Showing());
                yield return Away(() => patch.Assemble(x => Volatile.Write(ref share, x), _stop.Token));
                done = true;

                IEnumerator Showing()
                {
                    while (!done)
                    {
                        if (!Wrong) Say("Putting it together", (float)Volatile.Read(ref share));
                        yield return null;
                    }
                }
            }
            if (Wrong) yield break;
            Say("Closing. It opens again by itself in a moment", 1);
            Leaving = true;
            yield return new WaitForSecondsRealtime(1.2f); // (so that can be read)
            if (Replace()) Application.Quit();
            else
            {
                Leaving = false;
                Trouble("The new version wouldn't start. This one is as it was.");
            }
        }

        private IEnumerator Fetch(Patch patch, Patch.Ask ask)
        {
            _open++;
            for (var n = 1; ; n++)
            {
                using var web = UnityWebRequest.Get(_to.File(Manifest.PackName));
                web.timeout = 120;
                web.SetRequestHeader("Range", $"bytes={ask.From}-{ask.From + ask.Length - 1}");
                web.SendWebRequest();
                while (!web.isDone)
                {
                    // (The whole pack instead of a part of it: something on the way doesn't know how to ask for parts.)
                    if (web.downloadedBytes > (ulong)ask.Length) web.Abort();
                    yield return null;
                }
                if (web.result == UnityWebRequest.Result.Success && web.responseCode == 206)
                {
                    var data = web.downloadHandler.data;
                    var t = Task.Run(() => patch.Got(ask, data));
                    while (!t.IsCompleted) yield return null;
                    if (t.Status == TaskStatus.RanToCompletion)
                    {
                        _got += ask.Length;
                        _open--;
                        yield break;
                    }
                    if (Inner(t) is not InvalidDataException) n = Tries; // (the disk, not the download)
                }
                if (n >= Tries)
                {
                    _trouble ??= "The download stopped. Try again: this version is as it was.";
                    _open--;
                    yield break;
                }
                yield return new WaitForSecondsRealtime(n * 2);
            }
        }

        /// <summary>Something slow, off the main thread. If it goes wrong, so does the update.</summary>
        private IEnumerator Away(Action what)
        {
            var t = Task.Run(what);
            while (!t.IsCompleted) yield return null;
            if (t.Status == TaskStatus.RanToCompletion) yield break;
            var e = Inner(t);
            UnityEngine.Debug.LogWarning("Update: " + e);
            Trouble(e switch
            {
                UnauthorizedAccessException => "Windows doesn't let the game change its own folder. Move that somewhere like Documents and try again.",
                InvalidDataException => "What was downloaded isn't right. Try again: this version is as it was.",
                IOException io => io.Message,
                _ => "The update went wrong. This version is as it was.",
            });
        }

        private static Exception Inner(Task t) => t.Exception?.GetBaseException() ?? new OperationCanceledException();

        private static long? Room()
        {
            try
            {
                return new DriveInfo(Path.GetPathRoot(Game)!).AvailableFreeSpace;
            }
            catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException)
            {
                return null; // (a folder on another computer, say)
            }
        }

        /// <summary>Start the new version, to take this one's place when it has closed.</summary>
        private static bool Replace() => Start(Path.Combine(Game, Swap.Folder, Swap.New), $"-batchmode -nographics {Finish} {Process.GetCurrentProcess().Id}");

        private static bool Start(string folder, string args)
        {
            try
            {
                var exe = Path.GetFileName(Process.GetCurrentProcess().MainModule!.FileName);
                using var p = Process.Start(new ProcessStartInfo(Path.Combine(folder, exe), args) { WorkingDirectory = folder, UseShellExecute = false });
                return p != null;
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
            {
                UnityEngine.Debug.LogWarning("Update: " + e);
                return false;
            }
        }

        /// <summary>Before anything else is loaded: if this is the new version, started to take the old one's place, that's all it does.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void TakeItsPlace()
        {
            if (Application.isEditor || Application.platform != RuntimePlatform.WindowsPlayer) return;
            var args = Environment.GetCommandLineArgs();
            var i = Array.IndexOf(args, Finish);
            if (i < 0 || Swap.GameOf(Game) is not { } game) return;
            var how = Updated;
            try
            {
                if (i + 1 < args.Length && int.TryParse(args[i + 1], out var old)) Wait(old);
                Swap.Go(game);
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogError("Update: " + e);
                how = Failed;
            }
            Start(game, how);
            Process.GetCurrentProcess().Kill();
        }

        private static void Wait(int id)
        {
            try
            {
                using var p = Process.GetProcessById(id);
                p.WaitForExit(60_000);
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // It has closed already.
            }
        }

        /// <summary>
        /// The game has started as usual: clear away what an update left, or do it again if the computer went off in the middle of it.
        /// </summary>
        /// <returns>What to say on the main menu about it, if anything.</returns>
        public static string Tidy()
        {
            if (!Can) return "";
            var game = Game;
            if (Swap.Interrupted(game) && Replace())
            {
                Application.Quit();
                return "Finishing an update";
            }
            Task.Run(() => Swap.Clean(game));
            var args = Environment.GetCommandLineArgs();
            return Array.IndexOf(args, Failed) >= 0 ? "The update couldn't be put in place: something else had the game's files open. This is the version you had."
                : Array.IndexOf(args, Updated) >= 0 ? $"Updated to version {HockeyGM.Match.CoreInfo.Version}." : "";
        }
    }
}
