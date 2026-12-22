using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;

namespace HockeyGM.Match.AI
{
    /// <summary>
    /// One two-minute power play, AI against AI: stage 10's scenario for tuning formations and kills.
    /// The home side takes a minor right after the opening faceoff.
    /// </summary>
    public sealed class PowerPlayScenario
    {
        public int Goals, ShortHandedGoals, Shots, Attempts;
        /// <summary>One-timers swung at, and hit.</summary>
        public int OneTimers, OneTimed;
        /// <summary>Seconds of the power play, and of those, set up in the formation.</summary>
        public double Seconds, SetUp;
        /// <summary>Seconds by what the power play was doing.</summary>
        public readonly Dictionary<Situation, double> Time = new Dictionary<Situation, double>();
        /// <summary>Why spells in their zone ended: what the last man with the puck was doing and who got it.</summary>
        public readonly Dictionary<string, int> Ends = new Dictionary<string, int>();
        /// <summary>How many spells of each situation there were.</summary>
        public readonly Dictionary<Situation, int> Spells = new Dictionary<Situation, int>();
        /// <summary>Passes by the passer's own odds (fifths), and how many of them got to a teammate.</summary>
        public readonly (int Tried, int Made)[] Reads = new (int, int)[5];
        /// <summary>Where the power play's passes in their zone ended up.</summary>
        public readonly Dictionary<string, int> Passes = new Dictionary<string, int>();
        public readonly Dictionary<string, int> Picks = new Dictionary<string, int>();
        /// <summary>Shots at the net by the spot in the formation they came from.</summary>
        public readonly Dictionary<Role, int> ShotsBySpot = new Dictionary<Role, int>();

        /// <param name="trace">Gets a line for each change of possession, for watching one closely.</param>
        public static PowerPlayScenario Play(MatchSetup setup, string formation, string kill, System.Action<string>? trace = null)
        {
            setup.Home.Tactics.Pk = kill;
            setup.Away.Tactics.Pp = formation;
            var r = new PowerPlayScenario();
            var m = new Sim.Match(setup);
            var ai = new TeamAI(setup);
            var input = new TickInput();
            void Step()
            {
                input.Clear();
                ai.Produce(m, input);
                m.Step(input);
            }
            while (m.Phase != MatchPhase.Play || m.Puck.Carrier < 0) Step();
            var offender = m.Players.First(p => p.OnIce && p.Side == Side.Home && !p.IsGoalie);
            m.CallFoul(offender, Infraction.Hooking);
            for (var t = 0; t < 3000 && m.Home.Box.Count == 0; t++) Step();
            int goals = m.Away.PpGoals, against = m.Home.Score, shots = m.Away.Shots, attempts = m.Away.ShotAttempts;
            var before = new Dictionary<string, int>(ai.Picks);
            var brain = ai.Brain(Side.Away);
            var last = m.Away.ShotAttempts;
            var swinging = -1;
            var had = -2;
            var f0 = brain.Frame(m);
            Maths.Vec2 passFrom = default, passAt = default, passVel = default;
            var passTick = -1;
            var near = 99.0;
            var nearAct = ActionKind.None;
            var nearSpeed = 0.0;
            var nearFacing = 0.0;
            var defend = 99.0;
            var length = 0.0;
            var was = Situation.None;
            var lastMan = -1;
            var lastPick = "";
            var phase = MatchPhase.Play;
            for (var t = 0; t < 40000 && m.SkatersFor(Side.Away) > m.SkatersFor(Side.Home); t++)
            {
                var spot = brain.Special == SpecialPlay.PowerPlay ? brain.CarrierSlot : Role.None;
                Step();
                if (trace != null && (m.Puck.Carrier != had || m.Phase != phase || m.Away.ShotAttempts > last))
                {
                    var f = brain.Frame(m);
                    var c = m.Puck.Carrier;
                    var who = c >= 0 ? m.Players[c] : m.Puck.LastTouch >= 0 ? m.Players[m.Puck.LastTouch] : null;
                    trace($"{r.Seconds,6:0.00}s {m.Phase}{(m.Phase == MatchPhase.Stoppage ? " " + m.Stoppage : "")} {(c >= 0 ? "has" : "loose from")} {(who == null ? "-" : (who.Side == Side.Away ? "PP" : "PK") + " #" + who.Index + who.Setup.Pos)} u {f.U(m.Puck.Position.XY):0.0} v {m.Puck.Position.Y:0.0} speed {m.Puck.Velocity.XY.Length:0} pick {(who == null ? "" : ai.LastPick[who.Index])} {brain.Situation} {brain.Special}{(m.Away.ShotAttempts > last ? " SHOT" : "")}");
                    had = c;
                    phase = m.Phase;
                }
                if (m.Phase != MatchPhase.Play) continue;
                r.Seconds += CoreInfo.Dt;
                if (m.Puck.Carrier >= 0 && m.Players[m.Puck.Carrier].Side == Side.Away)
                {
                    lastMan = m.Puck.Carrier;
                    lastPick = ai.LastPick[lastMan] ?? "";
                }
                var pass = ai.LastPass;
                if (pass.Tick != passTick && pass.From >= 0 && m.Puck.Carrier < 0 && m.Puck.LastTouch == pass.From && m.Players[pass.From].Side == Side.Away && brain.Frame(m).U(m.Puck.Position.XY) > RinkGeometry.BlueLineX)
                {
                    passTick = pass.Tick;
                    near = defend = 99;
                    passFrom = m.Puck.Position.XY;
                    passAt = m.Players[pass.To].Blade;
                    passVel = m.Puck.Velocity.XY;
                    length = Maths.Vec2.Distance(m.Puck.Position.XY, m.Players[pass.To].Blade);
                }
                if (near < 1000 && pass.Tick == passTick && passTick >= 0)
                {
                    var to = m.Players[pass.To];
                    var d = Maths.Vec2.Distance(to.Blade, m.Puck.Position.XY);
                    if (d < near)
                    {
                        near = d;
                        nearAct = to.Action;
                        nearSpeed = (m.Puck.Velocity.XY - to.Velocity).Length;
                        nearFacing = Maths.Vec2.Dot(Maths.Vec2.FromAngle(to.Facing), (m.Puck.Position.XY - to.Position).Normalized());
                    }
                    foreach (var q in m.Players) if (q.OnIce && q.Side == Side.Home) defend = System.Math.Min(defend, Maths.Vec2.Distance(q.Blade, m.Puck.Position.XY));
                    if (m.Puck.Carrier >= 0 && m.Puck.Carrier != pass.From || m.Tick - passTick > 150)
                    {
                        var c = m.Puck.Carrier;
                        var res = c == pass.To ? "complete" : c < 0 ? "nobody" : m.Players[c].Side == Side.Away ? "other mate" : "picked off";
                        if (c != pass.To) res += near < 0.6 ? $" (reached him{(nearSpeed > 20 ? ", too hard" : "")}{(nearAct != ActionKind.None ? ", " + nearAct : "")}{(nearFacing < 0 ? ", behind him" : "")})" : near < 2 ? " (just missed)" : defend < 0.6 ? " (cut out)" : " (way off)";
                        res += length < 8 ? " <8m" : length < 14 ? " 8-14m" : " 14m+";
                        r.Passes[res] = (r.Passes.TryGetValue(res, out var pn) ? pn : 0) + 1;
                        var bucket = (int)(System.Math.Min(0.999, ai.LastPassOdds) * 5);
                        r.Reads[bucket].Tried++;
                        if (c == pass.To || c >= 0 && m.Players[c].Side == Side.Away) r.Reads[bucket].Made++;
                        if (trace != null)
                            trace($"   PASS {res} odds {ai.LastPassOdds:0.00} nearest {near:0.0}m at {nearSpeed:0} m/s; ended with {(c < 0 ? "-" : m.Players[c].Setup.Pos + (m.Players[c].Side == Side.Away ? " PP" : " PK"))} {(m.Tick - passTick) * CoreInfo.Dt:0.00}s; receiver blade {f0.U(to.Blade):0.0},{to.Blade.Y:0.0} v {to.Velocity.Length:0.0} role {brain.RoleOf(to.Index)} from {f0.U(passFrom):0.0},{passFrom.Y:0.0} to where he was {f0.U(passAt):0.0},{passAt.Y:0.0} puck {f0.U(m.Puck.Position.XY):0.0},{m.Puck.Position.Y:0.0} dir {passVel}");
                        near = 1000;
                    }
                }
                if (brain.Situation != was)
                {
                    r.Spells[brain.Situation] = (r.Spells.TryGetValue(brain.Situation, out var k) ? k : 0) + 1;
                    if (was == Situation.OffensiveZone)
                    {
                        var why = $"{lastPick} -> {brain.Situation}{(m.Puck.Carrier >= 0 ? " " + (m.Players[m.Puck.Carrier].Side == Side.Away ? "ours" : m.Players[m.Puck.Carrier].IsGoalie ? "goalie" : "theirs") : " loose")}";
                        r.Ends[why] = (r.Ends.TryGetValue(why, out var e) ? e : 0) + 1;
                    }
                    was = brain.Situation;
                }
                r.Time[brain.Situation] = (r.Time.TryGetValue(brain.Situation, out var had2) ? had2 : 0) + CoreInfo.Dt;
                if (brain.Special == SpecialPlay.PowerPlay) r.SetUp += CoreInfo.Dt;
                foreach (var p in m.Players)
                    if (p.OnIce && p.Side == Side.Away && p.Action == ActionKind.OneTimer && p.ActionPhase == ActionPhase.Windup && p.ActionTicks == 1) { swinging = p.Index; r.OneTimers++; }
                if (swinging >= 0 && m.Players[swinging].Action != ActionKind.OneTimer) swinging = -1;
                if (m.Away.ShotAttempts > last && swinging >= 0) r.OneTimed++;
                if (m.Away.ShotAttempts > last) r.ShotsBySpot[spot] = (r.ShotsBySpot.TryGetValue(spot, out var n) ? n : 0) + 1;
                last = m.Away.ShotAttempts;
            }
            r.Goals = m.Away.PpGoals - goals;
            r.ShortHandedGoals = m.Home.Score - against;
            r.Shots = m.Away.Shots - shots;
            r.Attempts = m.Away.ShotAttempts - attempts;
            foreach (var kv in ai.Picks) r.Picks[kv.Key] = kv.Value - (before.TryGetValue(kv.Key, out var b) ? b : 0);
            return r;
        }
    }
}
