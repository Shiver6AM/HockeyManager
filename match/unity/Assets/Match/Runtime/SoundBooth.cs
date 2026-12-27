#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HockeyGM.Match.Sound;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>
    /// Plays what the core heard (<see cref="Cues"/>): recordings (Resources/Sounds, a few takes of each so that no two slap
    /// shots in a row are the same) and, for what has none, sounds made on other threads as the app starts; until one is
    /// ready it's simply not heard. How loud each kind is comes from the settings.
    /// </summary>
    [ExecuteAlways] // so that what it made is freed in the editor's tests too
    public sealed class SoundBooth : MonoBehaviour
    {
        private const int Voices = 28;
        /// <summary>The horn has the building to itself this long before the song.</summary>
        private const float SongAfter = 4.4f;

        private readonly Dictionary<Sfx, AudioClip> _clips = new Dictionary<Sfx, AudioClip>();
        private readonly Dictionary<Sfx, AudioClip[]> _takes = new Dictionary<Sfx, AudioClip[]>();
        private readonly Dictionary<Sfx, int> _last = new Dictionary<Sfx, int>();
        private readonly List<(Sfx Sound, Task<float[]> Made)> _making = new List<(Sfx, Task<float[]>)>();
        private AudioSource[] _voices = Array.Empty<AudioSource>();
        private AudioSource _murmur = null!, _cheer = null!, _music = null!;
        private float _songIn = -1, _musicLevel, _level = 1;
        private bool _fading;

        /// <summary>The whole mix: down behind the menu and while paused.</summary>
        public float Master = 1;
        /// <summary>How many of the sounds are ready to play.</summary>
        public int Ready => _clips.Count + _takes.Count;
        /// <summary>How many of them are recordings.</summary>
        public int Recorded => _takes.Count;
        /// <summary>How many have been played.</summary>
        public int Started { get; private set; }

        public static SoundBooth Build(Transform parent)
        {
            var go = new GameObject("Sound booth");
            go.transform.SetParent(parent, false);
            var b = go.AddComponent<SoundBooth>();
            b.Open();
            return b;
        }

        private void Open()
        {
            AudioSource Source(bool loop)
            {
                var s = gameObject.AddComponent<AudioSource>();
                (s.playOnAwake, s.loop, s.spatialBlend, s.volume) = (false, loop, 0, loop ? 0 : 1);
                return s;
            }
            _voices = Enumerable.Range(0, Voices).Select(_ => Source(false)).ToArray();
            _murmur = Source(true);
            _cheer = Source(true);
            _music = Source(false);
            foreach (var takes in Resources.LoadAll<AudioClip>("Sounds").GroupBy(c => c.name.Split(' ')[0]))
                if (Enum.TryParse(takes.Key, out Sfx of)) _takes[of] = takes.OrderBy(c => c.name).ToArray();
            if (_takes.TryGetValue(Sfx.Murmur, out var murmur)) Round(_murmur, murmur[0]);
            if (_takes.TryGetValue(Sfx.Cheer, out var cheer)) Round(_cheer, cheer[0]);
            foreach (var s in SoundBank.All)
            {
                var sound = s;
                if (_takes.ContainsKey(sound)) continue;
                _making.Add((sound, Work.Run(() => SoundBank.Make(sound), patient: true)));
            }
        }

        /// <summary>Hand finished sounds to the audio system, a couple a frame.</summary>
        public void Collect(int most = 2)
        {
            for (var i = _making.Count - 1; i >= 0 && most > 0; i--)
            {
                var (sound, made) = _making[i];
                if (!made.IsCompleted) continue;
                _making.RemoveAt(i);
                if (made.IsFaulted)
                {
                    Debug.LogError($"The sound {sound} couldn't be made: {made.Exception?.GetBaseException().Message}");
                    continue;
                }
                var clip = AudioClip.Create(sound.ToString(), made.Result.Length, 1, Synth.Rate, false);
                clip.SetData(made.Result, 0);
                _clips[sound] = clip;
                most--;
                if (sound == Sfx.Murmur) Round(_murmur, clip);
                if (sound == Sfx.Cheer) Round(_cheer, clip);
            }
        }

        /// <summary>Wait for them all (tests).</summary>
        public void CollectAll()
        {
            Work.Finish();
            Task.WaitAll(_making.Select(m => (Task)m.Made).ToArray());
            Collect(int.MaxValue);
        }

        private static void Round(AudioSource s, AudioClip clip)
        {
            s.clip = clip;
            s.volume = 0;
            s.Play();
        }

        /// <summary>Play what a tick had to offer. <paramref name="ears"/> says which way is left.</summary>
        public void Hear(List<Cue> cues, Transform ears)
        {
            foreach (var c in cues)
            {
                var at = Coords.ToUnity(c.At) - ears.position;
                var side = c.At.Length < 1e-6 ? 0 : Mathf.Clamp(Vector3.Dot(at, ears.right) / 26f, -0.7f, 0.7f);
                var level = (float)c.Level;
                switch (c.Sound)
                {
                    case Sfx.Horn:
                        Say(c.Sound, 0.8f);
                        _songIn = SongAfter;
                        break;
                    case Sfx.Stride: Say(c.Sound, level * 0.55f, side, 0.08f, spare: true); break;
                    case Sfx.Stop: Say(c.Sound, level * 0.7f, side, 0.1f, spare: true); break;
                    default: Say(c.Sound, level, side, 0.04f); break;
                }
            }
        }

        /// <summary>A take of it: any but the one heard last.</summary>
        private bool Take(Sfx sound, out AudioClip clip)
        {
            if (!_takes.TryGetValue(sound, out var takes)) return _clips.TryGetValue(sound, out clip);
            var i = UnityEngine.Random.Range(0, takes.Length);
            if (takes.Length > 1 && _last.TryGetValue(sound, out var last) && i == last) i = (i + UnityEngine.Random.Range(1, takes.Length)) % takes.Length;
            clip = takes[_last[sound] = i];
            return true;
        }

        /// <param name="vary">How much its pitch may differ from time to time.</param>
        /// <param name="spare">Not worth stopping another sound for.</param>
        public void Say(Sfx sound, float level, float side = 0, float vary = 0, bool spare = false)
        {
            level *= Prefs.Volume(SoundBank.Group(sound)) * Master;
            if (level <= 0.004f || !Take(sound, out var clip)) return;
            var voice = _voices.FirstOrDefault(v => !v.isPlaying);
            if (voice == null)
            {
                if (spare) return;
                voice = _voices.OrderBy(v => v.clip == null ? 0 : v.clip.length - v.time).First();
            }
            voice.clip = clip;
            voice.volume = level;
            voice.panStereo = side;
            voice.pitch = 1 + UnityEngine.Random.Range(-vary, vary);
            voice.Play();
            Started++;
        }

        /// <summary>A tune over the loudspeakers; it goes on until it's done or <see cref="Quiet"/>.</summary>
        public void Music(Sfx tune, float level = 1)
        {
            if (!_clips.TryGetValue(tune, out var clip)) return;
            _music.clip = clip;
            (_musicLevel, _fading, _level) = (level, false, 1);
            _music.volume = level * Prefs.Volume(SoundGroup.Music) * Master;
            _music.Play();
        }

        /// <summary>The puck's about to drop: the music goes down.</summary>
        public void Quiet()
        {
            _fading = true;
            _songIn = -1;
        }

        /// <summary>Stop everything but the crowd: the game's gone.</summary>
        public void Cut()
        {
            Quiet();
            foreach (var v in _voices) v.Stop();
            _music.Stop();
        }

        /// <summary>Every frame: the crowd follows its mood, the music fades.</summary>
        public void Tick(double buzz, double cheer, float dt)
        {
            Collect();
            var crowd = Prefs.Volume(SoundGroup.Crowd) * Master;
            var k = 1 - Mathf.Exp(-5 * dt);
            var shout = crowd * (float)Math.Pow(cheer, 1.4) * 0.8f;
            _murmur.volume = Mathf.Lerp(_murmur.volume, crowd * Mathf.Lerp(0.12f, 0.85f, (float)buzz), k);
            _cheer.volume = Mathf.Lerp(_cheer.volume, shout, shout > _cheer.volume ? 1 - Mathf.Exp(-9 * dt) : k);
            if (_songIn > 0 && (_songIn -= dt) <= 0) Music(Sfx.GoalSong);
            if (_fading) _level = Mathf.Max(0, _level - dt / 1.6f);
            _music.volume = _musicLevel * _level * Prefs.Volume(SoundGroup.Music) * Master;
            if (_fading && _level <= 0 && _music.isPlaying) _music.Stop();
        }

        private void OnDestroy()
        {
            foreach (var c in _clips.Values)
                if (Application.isPlaying) Destroy(c);
                else DestroyImmediate(c);
        }
    }
}
