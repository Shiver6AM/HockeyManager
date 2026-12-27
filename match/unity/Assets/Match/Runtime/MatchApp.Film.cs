#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using HockeyGM.Match.Career;
using HockeyGM.Match.Sound;
using UnityEngine;
using CoreMatch = HockeyGM.Match.Sim.Match;

namespace HockeyGM.Game
{
    /// <summary>A career's own games, cut into clips while they're played (<see cref="Reel"/>) and shown again (<see cref="ClipFilm"/>).</summary>
    public sealed partial class MatchApp
    {
        /// <summary>What's being cut from the career's game that's on, or null.</summary>
        public Reel? Cutting { get; private set; }

        /// <summary>The clip that's on, in <see cref="Mode.Film"/>.</summary>
        public ClipFilm? Film { get; private set; }
        /// <summary>How many there are in all, and which of them this is, from 1.</summary>
        public (int At, int Of) FilmAt => (_filmed, _filmed + _toFilm.Count);

        private readonly Queue<string> _toFilm = new Queue<string>();
        private Action? _filmDone;
        private Task<Clip>? _loading;
        private int _filmed;
        private float _filmCheer;

        /// <summary>Show these, one after another, and then do <paramref name="done"/>.</summary>
        public void StartFilm(IEnumerable<string> files, Action done)
        {
            Stop();
            foreach (var f in files) _toFilm.Enqueue(f);
            (_filmDone, _filmed) = (done, 0);
            Current = Mode.Film;
            NextClip();
        }

        /// <summary>On to the next one, or out when that was the last.</summary>
        public void NextClip()
        {
            if (_toFilm.Count == 0)
            {
                EndFilm();
                return;
            }
            var file = _toFilm.Dequeue();
            _filmed++;
            Film = null;
            _loading = Task.Run(() => ReelShelf.Open(file));
        }

        public void EndFilm()
        {
            if (Current != Mode.Film) return;
            var done = _filmDone;
            Stop();
            done?.Invoke();
        }

        /// <summary>A scene that the game's own players act out, or null: <see cref="StageFilm"/>.</summary>
        public StageFilm? Stage { get; private set; }
        /// <summary>What a scene says under the picture; empty for a clip, which has words of its own.</summary>
        public (string Title, string Text) Says { get; private set; }

        /// <summary>
        /// A scene: "walk" before a night that counts, "cup" after the last one. <paramref name="setup"/> has both teams in it, and
        /// <paramref name="him"/> is whose it is.
        /// </summary>
        public void StartStage(string kind, HockeyGM.Match.Contract.MatchSetup setup, string him, string title, string text, Action done, string years = "", StageFilm.Talk? talk = null)
        {
            Stop();
            Match = new CoreMatch(setup);
            Show(Match);
            _view!.Stage();
            (_filmDone, _filmed, Current, Says) = (done, 1, Mode.Film, (title, text));
            Stage = new StageFilm(kind, Match, Match.IndexOf(him), _view, transform, years, talk);
            if (kind == "skate")
            {
                Open = false;
                _lens?.Lit(0.30f, 0.42f);
            }
            else if (kind == "banner") _lens?.Lit(0.16f, 0.26f);
            else if (kind is "talk" or "office") _lens?.Lit(0, 0.42f);
            else if (kind != "cup") _lens?.Lit(0, 0.16f);
            Stage.Step(_camera, 0); // (or the first picture is of the rink)
        }

        /// <summary>One of his goals again, slowly, with nobody else in the building.</summary>
        public void StartAlone(string file, string title, string text, Action done)
        {
            StartFilm(new[] { file }, done);
            (_alone, Says) = (true, (title, text));
            Open = false;
            _lens?.Lit(0.24f, 0.36f);
        }

        private bool _alone;

        /// <summary>Whether there's anybody in the building but the players.</summary>
        private bool Open
        {
            set
            {
                if (_arena != null) _arena.Open = value;
                if (_trim != null) _trim.Open = value;
            }
        }

        private void CloseFilm()
        {
            Stage?.Dispose();
            if (Stage != null || _alone)
            {
                _lens?.Lit(1);
                Open = true;
            }
            (Stage, _alone, Says) = (null, false, ("", ""));
            (Film, _loading, _filmDone, _filmCheer) = (null, null, null, 0);
            _toFilm.Clear();
        }

        private void StageUpdate(StageFilm stage, float dt)
        {
            _view!.Named = Names.Off;
            stage.Step(_camera, Paused ? 0 : dt, !_free.enabled);
            _filmCheer = stage.Cheer;
            if (stage.Line is { } line) Says = line;
            if (stage.Kind == "cup") _trim?.Show(stage.Frame, Match!, dt);
            var far = _free.enabled || stage.Watched is not { } man ? 0 : Vector3.Distance(_camera.transform.position, man);
            if (stage.Kind is "talk" or "office") _lens?.Focus(far, 0.35f, 3.2f);
            else _lens?.Focus(far);
            if (stage.Over || stage.Age > 0.6f && SkipPressed()) EndFilm();
        }

        private void FilmUpdate(float dt)
        {
            if (Stage is { } stage)
            {
                StageUpdate(stage, dt);
                return;
            }
            if (_loading is { IsCompleted: true } read)
            {
                _loading = null;
                if (read.IsFaulted)
                {
                    Debug.LogWarning($"A clip couldn't be shown: {read.Exception!.GetBaseException().Message}");
                    NextClip();
                    return;
                }
                if (_view != null)
                {
                    if (Application.isPlaying) Destroy(_view.gameObject);
                    else DestroyImmediate(_view.gameObject);
                }
                Match = new CoreMatch(read.Result.Setup);
                Show(Match);
                Film = new ClipFilm(read.Result, id => Match.IndexOf(id), _alone);
            }
            if (Film is not { } film || _view == null) return;
            _view.Named = Names.Off;
            if (film.Age > 0.4f && SkipPressed())
            {
                NextClip();
                return;
            }
            film.Step(_view, _camera, Paused ? 0 : dt, !_free.enabled);
            if (_alone) { }
            else if (film.Went && film.Clip.Info.Kind is "goal" or "assist")
            {
                var home = film.Clip.Info.Home;
                if (home) Booth?.Say(Sfx.Horn, 0.7f);
                _filmCheer = home ? 1 : 0.25f;
            }
            else if (film.Went && film.Clip.Info.Kind == "hit") (_filmCheer, _) = (0.45f, true);
            _filmCheer *= Mathf.Exp(-0.35f * dt);
            if (film.Frame is { } frame)
            {
                _rink?.Nets(frame, dt);
                if (!_alone) _trim?.Show(frame, Match!, dt); // (nobody's there to put the light on)
            }
            _lens?.Focus(film.TheCoachs || _free.enabled || film.Watched is not { } man ? 0 : Vector3.Distance(_camera.transform.position, man));
            if (film.Over) NextClip();
        }
    }
}
