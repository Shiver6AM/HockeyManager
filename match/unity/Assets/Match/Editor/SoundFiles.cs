#nullable enable
using UnityEditor;
using UnityEngine;

namespace HockeyGM.Game.Editor
{
    /// <summary>How the recordings come in (match/art/build_sounds.py cuts them): unpacked as they load, so none is late.</summary>
    public sealed class SoundFiles : AssetPostprocessor
    {
        private void OnPreprocessAudio()
        {
            if (!assetPath.Contains("/Resources/Sounds/")) return;
            var i = (AudioImporter)assetImporter;
            i.forceToMono = true;
            i.loadInBackground = true;
            var s = i.defaultSampleSettings;
            s.loadType = AudioClipLoadType.DecompressOnLoad;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = 0.8f;
            s.preloadAudioData = true;
            i.defaultSampleSettings = s;
        }

        public override uint GetVersion() => 1;
    }
}
