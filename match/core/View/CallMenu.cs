using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;

namespace HockeyGM.Match.View
{
    /// <summary>
    /// What a pro career's player can call, on the D-pad: right opens the list and goes into a row, up and down move, right again says it, left goes back.
    /// Held up with the list closed, the right stick points at a spot on the ice and letting go sends the nearest man there. Only the calls he has the skill
    /// for are in it, and only when they'd count; without any there's no list.
    /// </summary>
    public sealed class CallMenu
    {
        public sealed class Row
        {
            public string Text = "", Now = "";
            public Call Call;
            /// <summary>What it's about, for a call that takes two (<see cref="Call.Against"/>: which of their lines).</summary>
            public int Of;
            /// <summary>What he can say, or none if the row is all of it.</summary>
            public List<(string Text, int Which)> Options = new List<(string, int)>();
        }

        /// <summary>Left alone this long in play it closes (seconds).</summary>
        public const double Patience = 5;
        /// <summary>How far off he can point, and how fast the mark goes there (metres, metres a second).</summary>
        public const double Farthest = 26, Speed = 26;

        public bool Open { get; private set; }
        /// <summary>The row he's on, and the option in it once he has gone in; -1 while he's still among the rows.</summary>
        public int At { get; private set; }
        public int Option { get; private set; } = -1;
        public IReadOnlyList<Row> Rows { get; private set; } = Array.Empty<Row>();
        /// <summary>The spot he's pointing at.</summary>
        public Vec2? Pointing { get; private set; }
        /// <summary>What he last said, for whoever tells him it was heard.</summary>
        public string Said { get; private set; } = "";
        /// <summary>How many times he has said something.</summary>
        public int Times { get; private set; }

        private double _idle;
        private PadKeys _held;
        private (Call Call, int Which, int Of, Vec2? At)? _says;

        private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

        /// <summary>He has a skill that needs the D-pad.</summary>
        public static bool Needs(PlayerState p) => p.Can(Skill.GoThere) || p.Can(Skill.SettleDown) || p.Can(Skill.Chirp) || p.Can(Skill.Timeout) || p.Can(Skill.CoachOnTheIce) || p.Can(Skill.NeverOffDuty) || p.Can(Skill.WonClean) || p.Can(Skill.TapeJob) || p.Can(Skill.LastWord) || p.Can(Skill.Referees);

        /// <summary>Everything he can call at this moment.</summary>
        public static List<Row> For(Sim.Match m, PlayerState p)
        {
            var rows = new List<Row>();
            if (p.Has == null) return rows;
            var s = p.Feats;
            var t = m.Team(p.Side);
            var tactics = m.CalledBy(p.Side);
            void Add(Call call, string text, string now, IEnumerable<(string, int)>? options = null, int of = 0) => rows.Add(new Row { Call = call, Text = text, Now = now, Options = options?.ToList() ?? new List<(string, int)>(), Of = of });
            IEnumerable<(string, int)> All(string[] of) => of.Select((x, i) => (Capital(x), i));
            string Man(int i) => m.Players[i].Setup.LastName;
            string Line(int[] unit) => string.Join(", ", unit.Select(Man));
            if (m.CanTap(p)) Add(Call.Tap, "Go over to your goalie", Man(t.Goalie));
            if (m.Phase != MatchPhase.Play && p.Can(Skill.Timeout) && !s.TookTimeout) Add(Call.Timeout, "Take the timeout", $"You have {p.Energy:0}% left");
            if (m.Phase != MatchPhase.Play && p.Can(Skill.Chirp))
            {
                var men = m.Players.Where(q => q.OnIce && !q.IsGoalie && q.Side != p.Side && q.Index < 64 && (s.Chirped & 1ul << q.Index) == 0).Select(q => ($"{q.Setup.LastName}, {q.Setup.Pos}", q.Index)).ToList();
                if (men.Count > 0) Add(Call.Chirp, "Have a word with", s.Prey > 0 ? $"{Man(s.Prey - 1)} is after you" : "", men);
            }
            if (m.CanArgue(p)) Add(Call.Argue, "A word with the referee", s.Argued > 0 ? $"{s.Argued} already" : "");
            if (p.Can(Skill.LastWord))
                Add(Call.Last, "The last minute", s.Five == 0 ? "Whoever is up" : $"{Sim.Match.Named(s.Five)} named", m.Players.Where(q => !q.IsGoalie && q.Side == p.Side && q.Index < 64).Select(q => ((s.Five & 1ul << q.Index) != 0 ? $"{q.Setup.LastName}, {q.Setup.Pos}: in" : $"{q.Setup.LastName}, {q.Setup.Pos}", q.Index)));
            if (tactics != null)
            {
                Add(Call.Forecheck, "Forecheck", Capital(tactics.Forecheck), All(Calls.Forechecks));
                Add(Call.Attack, "Attack", Capital(tactics.Offense), All(Calls.Attacks));
                Add(Call.PowerPlay, "Power play", Capital(tactics.Pp), All(Calls.PowerPlays));
                Add(Call.Kill, "Penalty kill", Capital(tactics.Pk), All(Calls.Kills));
            }
            if (p.Can(Skill.NeverOffDuty))
            {
                Add(Call.Forwards, "Forwards, now", Line(t.ForwardLines[t.ForwardUnit % t.ForwardLines.Length]), t.ForwardLines.Select((l, i) => (Line(l), i)));
                Add(Call.Pair, "Defense, now", Line(t.DefencePairs[t.DefenceUnit % t.DefencePairs.Length]), t.DefencePairs.Select((l, i) => (Line(l), i)));
                var o = m.Opponent(p.Side);
                for (var k = 0; k < Math.Min(4, o.ForwardLines.Length); k++)
                {
                    var ours = s.Against >> 4 * k & 15;
                    Add(Call.Against, $"Against {Man(o.ForwardLines[k][Math.Min(1, o.ForwardLines[k].Length - 1)])}'s line", ours == 0 ? "Whoever is up" : Line(t.ForwardLines[ours - 1]), new[] { ("Whoever is up", 0) }.Concat(t.ForwardLines.Select((l, i) => (Line(l), i + 1))), k);
                }
            }
            if (p.Can(Skill.WonClean)) Add(Call.Draws, "Draws you win go to", Calls.Draws[s.DrawTo], All(Calls.Draws));
            if (p.Can(Skill.TapeJob) && m.AtTheBench) Add(Call.Stick, "Your stick", Calls.Sticks[s.StickAs], All(Calls.Sticks));
            if (p.Can(Skill.Referees)) Add(Call.Falls, "When a stick catches you", Calls.Falls[s.Falls], All(Calls.Falls));
            return rows;
        }

        /// <summary>Call it every frame.</summary>
        /// <param name="keys">The keys held.</param>
        /// <param name="stick">The right stick, on the rink.</param>
        /// <param name="mouse">Or the spot the mouse is on.</param>
        public void Look(Sim.Match m, PlayerState p, PadKeys keys, Vec2 stick, double dt, Vec2? mouse = null)
        {
            var pressed = keys & ~_held;
            _held = keys;
            bool On(PadKeys k) => (pressed & k) != 0;
            // Where to go.
            if (!Open && p.Can(Skill.GoThere) && p.OnIce && m.Phase == MatchPhase.Play && (keys & PadKeys.Up) != 0 && (Pointing != null || On(PadKeys.Up)))
            {
                var from = Pointing ?? p.Position + p.Velocity * 0.5;
                Pointing = mouse is Vec2 spot ? RinkGeometry.ClampInside(spot, 1) : RinkGeometry.ClampInside(p.Position + (from + stick.ClampLength(1) * (Speed * dt) - p.Position).ClampLength(Farthest), 1);
                return;
            }
            if (Pointing is Vec2 there)
            {
                Pointing = null;
                if (m.Phase == MatchPhase.Play) (_says, Said, Times) = ((Call.Go, 0, 0, there), "", Times + 1);
                return;
            }
            var rows = For(m, p);
            if (!Open)
            {
                if (On(PadKeys.Right) && rows.Count > 0) (Open, At, Option, _idle, Rows) = (true, Math.Min(At, rows.Count - 1), -1, 0, rows);
                return;
            }
            // The rows can change under him: he stays on the one he was on, if it's still there.
            var was = Rows[At];
            var at = rows.FindIndex(r => r.Call == was.Call && r.Of == was.Of);
            Rows = rows;
            if (at < 0) (At, Option) = (Math.Max(0, Math.Min(At, rows.Count - 1)), -1);
            else At = at;
            _idle = pressed != 0 || m.Phase != MatchPhase.Play ? 0 : _idle + dt;
            if (rows.Count == 0 || _idle > Patience)
            {
                Close();
                return;
            }
            var row = rows[At];
            var n = Option < 0 ? rows.Count : row.Options.Count;
            var move = On(PadKeys.Down) ? 1 : On(PadKeys.Up) ? n - 1 : 0;
            if (Option < 0) At = (At + move) % n;
            else Option = (Math.Min(Option, n - 1) + move) % n;
            if (On(PadKeys.Left))
            {
                if (Option < 0) Close();
                else Option = -1;
            }
            else if (On(PadKeys.Right))
            {
                if (Option < 0 && row.Options.Count > 0) Option = Math.Max(0, row.Options.FindIndex(x => x.Text == row.Now));
                else
                {
                    var (text, which) = Option < 0 ? (row.Text, 0) : row.Options[Option];
                    (_says, Said, Times) = ((row.Call, which, row.Of, null), Option < 0 ? text : $"{row.Text}: {text}", Times + 1);
                    if (row.Call != Call.Last) Option = -1; // (he's naming five)
                    if (row.Options.Count == 0 || row.Call == Call.Chirp || row.Call == Call.Forwards || row.Call == Call.Pair) Close();
                }
            }
        }

        public void Close() => (Open, Option, Pointing) = (false, -1, null);

        /// <summary>He has just said something.</summary>
        public bool Says => _says != null;

        /// <summary>His input for this tick with whatever he has just said in it.</summary>
        public SkaterIntent Say(SkaterIntent x)
        {
            if (!(_says is { } s)) return x;
            _says = null;
            return s.At is Vec2 at ? x.Calling(s.Call, at) : x.Calling(s.Call, s.Which, s.Of);
        }
    }
}
