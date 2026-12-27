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

        private void CloseFilm()
        {
            (Film, _loading, _filmDone, _filmCheer) = (null, null, null, 0);
            _toFilm.Clear();
        }

        private void FilmUpdate(float dt)
        {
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
                Film = new ClipFilm(read.Result, id => Match.IndexOf(id));
            }
            if (Film is not { } film || _view == null) return;
            _view.Named = Names.Off;
            if (film.Age > 0.4f && SkipPressed())
            {
                NextClip();
                return;
            }
            film.Step(_view, _camera, Paused ? 0 : dt, !_free.enabled);
            if (film.Went && film.Clip.Info.Kind is "goal" or "assist")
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
                _trim?.Show(frame, Match!, dt);
            }
            _lens?.Focus(film.TheCoachs || _free.enabled || film.Watched is not { } man ? 0 : Vector3.Distance(_camera.transform.position, man));
            if (film.Over) NextClip();
        }
    }
}
