using System.Collections.Generic;

namespace HockeyGM.Season
{
    /// <summary>A person's place in a game that's played online.</summary>
    public sealed class Chair
    {
        public bool Home;
        /// <summary>The position he keeps all game: C, LW, RW, LD or RD. Without one he goes from man to man.</summary>
        public string? Position;

        internal static void Write(JsWriter w, IReadOnlyList<Chair> all) => w.List(new List<Chair>(all), (to, p) =>
        {
            to.BeginObject();
            to.Key("side");
            to.Value(p.Home ? "home" : "away");
            if (p.Position != null)
            {
                to.Key("position");
                to.Value(p.Position);
            }
            to.EndObject();
        });
    }
}
