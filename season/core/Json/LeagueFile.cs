using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace HockeyGM.Season
{
    /// <summary>A league as a file: the site's "Download league data", plain or gzipped.</summary>
    public static class LeagueFile
    {
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        public static League Parse(string json) => Parse(json, out _);

        /// <param name="notes">What wouldn't be written back as it was. Empty for a sound document of this version.</param>
        public static League Parse(string json, out IReadOnlyList<string> notes)
        {
            var r = new JsReader(json);
            var league = League.Read(r);
            r.End();
            notes = r.Notes;
            return league;
        }

        public static string ToJson(League league)
        {
            var w = new JsWriter();
            league.Write(w);
            return w.ToString();
        }

        public static League Load(byte[] file) => Parse(Unpack(file));

        public static byte[] Save(League league) => Pack(ToJson(league));

        /// <summary>The text of a file, gzipped or not.</summary>
        public static string Unpack(byte[] file)
        {
            if (file.Length < 2 || file[0] != 0x1f || file[1] != 0x8b) return Utf8.GetString(file);
            using var zip = new GZipStream(new MemoryStream(file), CompressionMode.Decompress);
            using var text = new StreamReader(zip, Utf8);
            return text.ReadToEnd();
        }

        public static byte[] Pack(string json)
        {
            using var file = new MemoryStream();
            using (var zip = new GZipStream(file, CompressionLevel.Optimal, true))
            {
                var bytes = Utf8.GetBytes(json);
                zip.Write(bytes, 0, bytes.Length);
            }
            return file.ToArray();
        }
    }
}
