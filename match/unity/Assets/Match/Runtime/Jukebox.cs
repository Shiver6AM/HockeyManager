#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace HockeyGM.Game
{
    /// <summary>
    /// The player's own songs in the menus: whatever is in the Music folder beside the saves (mp3, ogg or wav), shuffled, one after
    /// another and round again. It looks in the folder again each time round, so more can be dropped in while the game runs. With
    /// nothing there the menus sound as they always did. How loud comes from the music setting.
    /// </summary>
    public sealed class Jukebox : MonoBehaviour
    {
        /// <summary>Next to the game's other sounds, how loud a song is; how fast it comes and goes (a second); how often an empty folder is looked in again (seconds).</summary>
        private const float Level = 0.6f, Fade = 0.8f, LookAgain = 5;

        private readonly List<string> _next = new List<string>();
        private AudioSource _player = null!;
        private string _folder = "", _last = "";
        private float _level, _wait;
        private bool _loading;

        /// <summary>Is there a song on (or on its way out)? Then the crowd behind the menu keeps quiet.</summary>
        public bool Playing => _player.clip != null;

        public static Jukebox Build(Transform parent, string folder)
        {
            var go = new GameObject("Jukebox");
            go.transform.SetParent(parent, false);
            var j = go.AddComponent<Jukebox>();
            j._player = go.AddComponent<AudioSource>();
            (j._player.playOnAwake, j._player.loop, j._player.spatialBlend, j._player.volume) = (false, false, 0, 0);
            j._folder = folder;
            try { Directory.CreateDirectory(folder); }
            catch (Exception e) { Debug.LogWarning($"No music folder: {e.Message}"); }
            return j;
        }

        /// <summary>Every frame: on in the menus; out of them it fades and waits where it was. <paramref name="loud"/> is the music setting.</summary>
        public void Tick(bool on, float loud, float dt)
        {
            _level = Mathf.MoveTowards(_level, on ? 1 : 0, Fade * dt);
            _player.volume = _level * loud * Level;
            if (_player.clip != null)
            {
                if (_level <= 0) { if (_player.isPlaying) _player.Pause(); return; }
                if (_player.isPlaying) return;
                if (_player.time > 0 && _player.time < _player.clip.length - 0.1f) { _player.UnPause(); return; }
                Drop(); // it's done
            }
            if (!on || _loading || (_wait -= dt) > 0) return;
            if (Pick() is { } song) StartCoroutine(Load(song));
            else _wait = LookAgain;
        }

        /// <summary>The next song: all of them once, shuffled, and never the same one twice running if there's another.</summary>
        private string? Pick()
        {
            _next.RemoveAll(f => !File.Exists(f));
            if (_next.Count == 0)
            {
                try { _next.AddRange(Directory.GetFiles(_folder).Where(f => Kind(f) != AudioType.UNKNOWN).OrderBy(_ => UnityEngine.Random.value)); }
                catch (Exception) { return null; }
                if (_next.Count > 1 && _next[0] == _last) (_next[0], _next[^1]) = (_next[^1], _next[0]);
            }
            if (_next.Count == 0) return null;
            _last = _next[0];
            _next.RemoveAt(0);
            return _last;
        }

        private static AudioType Kind(string file) => Path.GetExtension(file).ToLowerInvariant() switch
        {
            ".mp3" => AudioType.MPEG,
            ".ogg" => AudioType.OGGVORBIS,
            ".wav" => AudioType.WAV,
            _ => AudioType.UNKNOWN,
        };

        private IEnumerator Load(string file)
        {
            _loading = true;
            using (var ask = UnityWebRequestMultimedia.GetAudioClip(new Uri(file).AbsoluteUri, Kind(file)))
            {
                yield return ask.SendWebRequest();
                AudioClip? clip = null;
                if (ask.result == UnityWebRequest.Result.Success)
                {
                    try { clip = DownloadHandlerAudioClip.GetContent(ask); }
                    catch (Exception e) { Debug.LogWarning($"{Path.GetFileName(file)}: {e.Message}"); }
                }
                if (clip != null && clip.length > 0)
                {
                    _player.clip = clip;
                    _player.Play();
                }
                else
                {
                    Debug.LogWarning($"Couldn't play {Path.GetFileName(file)}.");
                    _wait = 1; // on to the next
                }
            }
            _loading = false;
        }

        private void Drop()
        {
            var clip = _player.clip;
            _player.Stop();
            _player.clip = null;
            if (clip != null) Destroy(clip);
        }

        private void OnDestroy()
        {
            if (_player != null && _player.clip != null) Destroy(_player.clip);
        }
    }
}
