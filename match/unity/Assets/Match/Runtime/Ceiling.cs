#nullable enable
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>
    /// Keeps the whole mix under full scale: a goal is the horn, the roar and the crowd at once, which would crackle. It turns
    /// everything down for as long as it's too much and lets it back up over the next half second. Sits with the ears.
    /// </summary>
    public sealed class Ceiling : MonoBehaviour
    {
        private const float Top = 0.94f;
        private float _gain = 1, _rate = 48000;

        private void Awake() => _rate = Mathf.Max(8000, AudioSettings.outputSampleRate);

        private void OnAudioFilterRead(float[] data, int channels) => _gain = Hold(data, channels, _gain, _rate);

        /// <summary>Turn a stretch of sound down where it must be. Returns how far down it ended.</summary>
        public static float Hold(float[] data, int channels, float gain, float rate)
        {
            var frames = data.Length / Mathf.Max(1, channels);
            if (frames == 0) return gain;
            var most = 0f;
            foreach (var v in data) most = Mathf.Max(most, Mathf.Abs(v));
            var fits = most > Top ? Top / most : 1;
            // Down at once over the first few samples, up slowly.
            var end = fits < gain ? fits : Mathf.Min(fits, gain + (1 - gain) * (1 - Mathf.Exp(-frames / (rate * 0.35f))));
            var quick = Mathf.Min(frames, 48);
            for (var i = 0; i < frames; i++)
            {
                var g = fits < gain ? Mathf.Lerp(gain, end, i / (float)quick) : Mathf.Lerp(gain, end, i / (float)frames);
                for (var c = 0; c < channels; c++) data[i * channels + c] = Mathf.Clamp(data[i * channels + c] * g, -1, 1);
            }
            return end;
        }
    }
}
