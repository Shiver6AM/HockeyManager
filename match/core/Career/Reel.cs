using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;

namespace HockeyGM.Match.Career
{
    /// <summary>
    /// Cuts a career's clips out of a game as it's played: his goals, the ones he set up, the men he put down, and what the coach will want a word about.
    /// Like the <see cref="Watcher"/> it only looks. Call <see cref="Look"/> after the frame of a tick is on the tape, and <see cref="Finish"/> at the end.
    /// </summary>
    public sealed class Reel
    {
        /// <summary>How much is kept from before and after what it's about, in ticks.</summary>
        public const int Before = 330, After = 210;
        /// <summary>At most this many in a game: the best of his own, and what the coach saw.</summary>
        public const int Most = 6, MostOfTheCoachs = 3;

        private readonly FrameTape _tape;
        private readonly Watcher _watcher;
        private readonly int _him;
        private readonly List<ClipInfo> _coming = new List<ClipInfo>();
        private int _moments, _events, _goals;

        /// <summary>What has been cut so far.</summary>
        public List<Clip> Clips { get; } = new List<Clip>();

        public Reel(Sim.Match m, Watcher watcher, string him, FrameTape tape) => (_tape, _watcher, _him) = (tape, watcher, m.IndexOf(him));

        /// <summary>What the coach would stop the video at.</summary>
        public static bool IsTheCoachs(string kind) => kind is "goal-off-giveaway" or "goal-not-back" or "goal-tired" or "giveaway" or "not-back";

        public void Look(Sim.Match m)
        {
            if (_him < 0) return;
            var p = m.Players[_him];
            for (; _moments < _watcher.Moments.Count; _moments++)
            {
                var x = _watcher.Moments[_moments];
                if (x.Kind is "goal" or "assist")
                {
                    var g = m.GoalEvents.Last(e => e.Scorer == p.Id || e.Assists.Contains(p.Id));
                    var c = Coming(m, x.Kind, x.Kind == "goal" ? 3 : g.Assists.Count > 0 && g.Assists[0] == p.Id ? 1.5 : 1);
                    c.Other = x.Kind == "goal" ? "" : g.Scorer;
                    if (x.Kind == "goal" && ++_goals == 3) (c.Worth, c.Title) = (c.Worth + 3, "Hat trick");
                    if (m.Period > m.Setup.Rules.Periods) (c.Worth, c.Title) = (c.Worth + 3, x.Kind == "goal" ? "The winner, in overtime" : "Set up the winner, in overtime");
                }
                else if (IsTheCoachs(x.Kind)) Coming(m, x.Kind, 0);
            }
            // (A goal after he'd beaten two of them: the watcher says so a moment before or after it says goal.)
            if (_watcher.Moments.Any(x => x.Kind == "beauty" && x.Period == m.Period && Math.Abs(x.Second - m.PeriodTicks / CoreInfo.TickRate) <= 1) && _coming.LastOrDefault(c => c.Kind == "goal" && c.Title == "") is { } best)
                (best.Worth, best.Title) = (best.Worth + 3, "Through all of them");
            for (; _events < m.Events.Count; _events++)
            {
                var e = m.Events[_events];
                if (e.Type != "hit" || e.Player != p.Id || e.Other == null || m.IndexOf(e.Other) is not (>= 0 and var other) || !(m.Players[other].Knock.Force > 1.15)) continue;
                var c = Coming(m, "hit", Math.Min(3, m.Players[other].Knock.Force));
                c.Other = e.Other;
            }
            for (var i = 0; i < _coming.Count; i++)
                if (m.Tick >= _coming[i].At + After) Cut(m, _coming[i--]);
        }

        private ClipInfo Coming(Sim.Match m, string kind, double worth)
        {
            var c = new ClipInfo { Kind = kind, Worth = worth, Who = m.Players[_him].Id, At = m.Tick, Period = m.Period, Second = m.PeriodTicks / CoreInfo.TickRate, Home = m.Players[_him].Side == Side.Home };
            c.Opponent = (c.Home ? m.Setup.Away : m.Setup.Home).Id;
            _coming.Add(c);
            return c;
        }

        private void Cut(Sim.Match m, ClipInfo c)
        {
            _coming.Remove(c);
            var clip = new Clip { Info = c, Setup = m.Setup };
            // From where the puck was dropped, if that's nearer, and no further than the tape goes.
            for (var t = Math.Max(_tape.First, c.At - Before); t < Math.Min(_tape.Last, c.At + After); t++)
            {
                if (!_tape.Read(t, out var f, out _, out _)) continue;
                if (f.Phase == MatchPhase.Faceoff && f.Tick < c.At) clip.Frames.Clear();
                else if (f.Phase == MatchPhase.Faceoff) break;
                var kept = new MatchFrame();
                kept.CopyFrom(f);
                clip.Frames.Add(kept);
            }
            if (clip.Frames.Count < 60) return;
            Clips.Add(clip);
            // The least of them goes when there are too many.
            var coachs = IsTheCoachs(c.Kind);
            var alike = Clips.Where(x => IsTheCoachs(x.Info.Kind) == coachs).ToList();
            if (alike.Count > (coachs ? MostOfTheCoachs : Most)) Clips.Remove(alike.OrderBy(x => Grave(x.Info.Kind)).ThenBy(x => x.Info.Worth).First());
        }

        private static int Grave(string kind) => kind.StartsWith("goal", StringComparison.Ordinal) ? 1 : 0;

        /// <summary>The game's over: what was still coming is cut where it stands, and the goal that won it is known.</summary>
        /// <param name="before">Goals he had scored in the league before tonight.</param>
        public List<Clip> Finish(Sim.Match m, double before)
        {
            while (_coming.Count > 0) Cut(m, _coming[0]);
            if (_him < 0) return Clips;
            var us = m.Players[_him].Side;
            var (ours, theirs) = (m.Team(us).Score, m.Team(us == Side.Home ? Side.Away : Side.Home).Score);
            var of = m.GoalEvents.Where(g => g.TeamId == m.Team(us).Setup.Id).ToList();
            var won = ours > theirs && theirs < of.Count ? of[theirs] : null;
            var n = 0;
            foreach (var g in m.GoalEvents.Where(g => g.Scorer == m.Players[_him].Id))
            {
                n++;
                var second = Clips.FirstOrDefault(c => c.Info.Kind == "goal" && c.Info.Period == g.Period && Math.Abs(c.Info.Second - SecondOf(m, g)) <= 1)?.Info;
                if (second == null) continue;
                if (won == g && second.Title == "") (second.Worth, second.Title) = (second.Worth + 2, "The winner");
                var all = before + n;
                if (all == 1) (second.Worth, second.Title) = (second.Worth + 20, "Your first goal");
                else if (all % 100 == 0) (second.Worth, second.Title) = (second.Worth + 12, $"Goal number {all:0}");
            }
            foreach (var c in Clips.Where(c => c.Info.Title == "")) c.Info.Title = Named(c.Info, m);
            return Clips;
        }

        private static int SecondOf(Sim.Match m, GoalEvent g) => (int)g.Time;

        private static string Named(ClipInfo c, Sim.Match m)
        {
            string Him(string id) => m.IndexOf(id) is >= 0 and var i ? m.Players[i].Setup.LastName : "somebody";
            return c.Kind switch
            {
                "goal" => "A goal", "assist" => $"You set up {Him(c.Other)}", "hit" => $"You put {Him(c.Other)} down", "goal-off-giveaway" => "You lost it, and it's in our net", "goal-not-back" => "You weren't back",
                "goal-tired" => "Too long on the ice", "giveaway" => "You lost it in our end", _ => "Where were you?",
            };
        }
    }
}
