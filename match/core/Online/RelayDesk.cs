using System;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace HockeyGM.Match.Online
{
    /// <summary>
    /// Where a place on Unity Relay is got: Unity's web service, over https. Everybody is signed in without a name or a password: Unity gives
    /// this computer a number, and what it needs to be the same one next time is kept (<c>remember</c>).
    /// </summary>
    public sealed class RelayDesk
    {
        /// <summary>One request: the method, the address, the headers and the body. The status and what came back; 0 when nothing did.</summary>
        public delegate Task<(int Status, string Text)> Http(string method, string url, (string Name, string Value)[] headers, string? body);

        private const string People = "https://player-auth.services.api.unity.com/v1/authentication/", Places = "https://relay-allocations.services.api.unity.com/v1/";

        private readonly string _project;
        private readonly Http _http;
        private readonly Func<string?> _remembered;
        private readonly Action<string> _remember;
        private readonly Func<DateTime> _now;
        private string _token = "";
        private DateTime _until;
        private ulong _person;

        public RelayDesk(string project, Http http, Func<string?> remembered, Action<string> remember, Func<DateTime>? now = null) =>
            (_project, _http, _remembered, _remember, _now) = (project, http, remembered, remember, now ?? (() => DateTime.UtcNow));

        /// <summary>A place for a host, and the code to it.</summary>
        /// <param name="others">How many may come to it, those who come back counted again.</param>
        public async Task<RelayPlace> Open(int others, string region)
        {
            var body = $"{{\"maxConnections\":{Math.Clamp(others, 1, 100)},\"region\":\"{region}\"}}";
            var (status, text) = await Ask("allocate", body);
            // (A region that's gone, or is full: wherever Unity likes.)
            if (status == 400 || status == 404 || status >= 500) (status, text) = await Ask("allocate", $"{{\"maxConnections\":{Math.Clamp(others, 1, 100)}}}");
            var place = Place(Good(status, text));
            (status, text) = await Ask("joincode", $"{{\"allocationId\":\"{Word(text, "allocationId")}\"}}");
            place.Code = Word(Good(status, text), "joinCode");
            return place;
        }

        /// <summary>A place for somebody who has the host's code.</summary>
        public async Task<RelayPlace> Join(string code)
        {
            code = Tidy(code);
            if (!Could(code)) throw new RoomException(NoGame);
            var (status, text) = await Ask("join", $"{{\"joinCode\":\"{code}\"}}");
            if (status is 400 or 404) throw new RoomException(NoGame);
            var place = Place(Good(status, text));
            (place.Code, place.Host) = (code, Bytes(text, "hostConnectionData"));
            return place;
        }

        public const string NoGame = "There's no game with that code. It may have ended";
        public static string Tidy(string code) => Regex.Replace(code, "[^A-Za-z0-9]", "").ToUpperInvariant();
        /// <summary>Unity's codes have only these in them.</summary>
        public static bool Could(string code) => Regex.IsMatch(code, "^[6789BCDFGHJKLMNPQRTW]{6,12}$");

        /// <summary>The region that's likely nearest, by the clock: hours from Greenwich, in winter.</summary>
        public static string Near(double hours) =>
            hours < -7.4 ? "us-west1" : hours < -5.4 ? "us-central1" : hours < -3.4 ? "us-east1" : hours < -2 ? "southamerica-east1"
            : hours < 1.5 ? "europe-west4" : hours < 4.4 ? "europe-central2" : hours < 6.6 ? "asia-south1" : hours < 8.6 ? "asia-southeast1" : hours < 9.4 ? "asia-northeast1" : "australia-southeast1";

        private async Task<(int, string)> Ask(string what, string body)
        {
            for (var again = false;; again = true)
            {
                if (_token == "" || _now() > _until) await SignIn();
                var r = await _http("POST", Places + what, new[] { ("Authorization", "Bearer " + _token) }, body);
                if (r.Status != 401 || again) return r;
                _token = ""; // (it has run out sooner than it said)
            }
        }

        private async Task SignIn()
        {
            var headers = new[] { ("ProjectId", _project) };
            var (status, text) = (0, "");
            if (_remembered() is { Length: > 0 } session) (status, text) = await _http("POST", People + "session-token", headers, $"{{\"sessionToken\":\"{session}\"}}");
            if (status is 0 or (>= 400 and < 500 and not 429)) (status, text) = await _http("POST", People + "anonymous", headers, "{}");
            Good(status, text);
            _token = Word(text, "idToken");
            _until = _now().AddSeconds(Math.Max(60, double.Parse(Number(text, "expiresIn", "3600"), CultureInfo.InvariantCulture) - 120));
            using var sha = SHA256.Create();
            _person = BitConverter.ToUInt64(sha.ComputeHash(Encoding.UTF8.GetBytes(Word(text, "userId"))), 0) | 1;
            _remember(Word(text, "sessionToken"));
        }

        private static string Good(int status, string text) => status switch
        {
            >= 200 and < 300 => text,
            0 => throw new RoomException("Can't reach Unity's relay. Check your internet connection"),
            429 => throw new RoomException("Too many tries. Wait a minute"),
            >= 500 => throw new RoomException("Unity's relay isn't working right now. Try again in a few minutes"),
            _ => throw new RoomException($"Unity's relay said no ({status})"),
        };

        private RelayPlace Place(string text)
        {
            var server = Regex.Match(text, "\"relayServer\"\\s*:\\s*\\{[^}]*\\}").Value;
            if (!IPAddress.TryParse(Word(server, "ipV4"), out var ip) || !int.TryParse(Number(server, "port", ""), out var port)) throw new RoomException("Unity's relay said something this version doesn't understand");
            return new RelayPlace { Id = Bytes(text, "allocationIdBytes"), Key = Bytes(text, "key"), Data = Bytes(text, "connectionData"), At = new IPEndPoint(ip, port), Region = Word(text, "region"), Person = _person };
        }

        // (These few answers are flat enough to be read without a JSON library, which the core has one of in Unity and another outside it.)
        private static string Word(string json, string name)
        {
            var m = Regex.Match(json, $"\"{name}\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            if (!m.Success) throw new RoomException("Unity's relay said something this version doesn't understand");
            return Regex.Replace(m.Groups[1].Value, "\\\\(?:u([0-9a-fA-F]{4})|(.))", x => x.Groups[1].Success ? ((char)int.Parse(x.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToString() : x.Groups[2].Value);
        }

        private static string Number(string json, string name, string or) => Regex.Match(json, $"\"{name}\"\\s*:\\s*\"?(\\d+)") is { Success: true } m ? m.Groups[1].Value : or;

        private static byte[] Bytes(string json, string name)
        {
            try
            {
                return Convert.FromBase64String(Word(json, name));
            }
            catch (FormatException e)
            {
                throw new RoomException("Unity's relay said something this version doesn't understand", e);
            }
        }
    }
}
