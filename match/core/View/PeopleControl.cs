using System;
using System.Collections.Generic;
using HockeyGM.Match.AI;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Sim;

namespace HockeyGM.Match.View
{
    /// <summary>
    /// Everyone playing one match (stage S11), on either side or both: it owns their <see cref="PersonControl"/>s, sees that
    /// no two of them ever have the same skater, and has the AI play once a tick around all of them.
    /// <para>Each tick: <see cref="PersonControl.Choose"/> for each person in order, then one <see cref="Produce"/>. The only
    /// person on a side plays exactly as a <see cref="PersonControl"/> on its own does.</para>
    /// </summary>
    public sealed partial class PeopleControl
    {
        private readonly TeamAI? _ai;
        private readonly PersonControl[] _all;
        private readonly PadState[] _pads;

        public PeopleControl(TeamAI? ai, IReadOnlyList<Person> people)
        {
            _ai = ai;
            _all = new PersonControl[people.Count];
            _pads = new PadState[people.Count];
            for (var i = 0; i < _all.Length; i++) _all[i] = new PersonControl(ai, SideOf(people[i]), SlotOf(people[i]), this, people[i].PlayerId);
        }

        public int Count => _all.Length;
        /// <summary>In the order they were given.</summary>
        public PersonControl this[int i] => _all[i];

        /// <summary>Who plays this setup: its list, or the one person its controlled side stands for, or nobody.</summary>
        public static IReadOnlyList<Person> In(MatchSetup setup) =>
            setup.People != null && setup.People.Count > 0 ? setup.People
            : setup.ControlledSide != null ? new[] { new Person { Side = setup.ControlledSide } }
            : Array.Empty<Person>();

        private static Side SideOf(Person p) => p.Side switch
        {
            "home" => Side.Home,
            "away" => Side.Away,
            _ => throw new ArgumentException($"No such side: {p.Side}"),
        };

        private static LineSlot? SlotOf(Person p) => p.Position switch
        {
            null => (LineSlot?)null,
            "LW" => LineSlot.LW,
            "C" => LineSlot.C,
            "RW" => LineSlot.RW,
            "LD" => LineSlot.LD,
            "RD" => LineSlot.RD,
            _ => throw new ArgumentException($"No such position: {p.Position}"),
        };

        /// <summary>Everyone's input for this tick: the AI's players once, then each person's own over them. The pads are in the people's order.</summary>
        public void Produce(Sim.Match m, IReadOnlyList<PadState> pads, TickInput into)
        {
            for (var i = 0; i < _all.Length; i++)
            {
                _pads[i] = pads[i];
                _all[i].Ready(m, ref _pads[i]);
            }
            if (_ai != null)
            {
                _ai.SetHuman(Side.Home, -1);
                _ai.SetHuman(Side.Away, -1);
                foreach (var p in _all) _ai.AddHuman(p.Side, p.Leaves);
                _ai.Produce(m, into);
            }
            // Everybody lets go first: a man one leaves can be another's already.
            foreach (var p in _all) p.LetGo(into);
            for (var i = 0; i < _all.Length; i++) _all[i].Play(m, _pads[i], into);
        }

        /// <summary>Somebody else plays on his side.</summary>
        internal bool Shares(PersonControl who)
        {
            foreach (var p in _all) if (p != who && p.Side == who.Side && !p.Absent) return true;
            return false;
        }

        /// <summary>Nobody else has this skater.</summary>
        internal bool Free(PersonControl who, PlayerState man)
        {
            foreach (var p in _all) if (p != who && p.Controlled == man.Index) return false;
            return true;
        }

        /// <summary>Free, and not in a position somebody keeps.</summary>
        private bool Open(Sim.Match m, PersonControl who, PlayerState man)
        {
            if (!Free(who, man)) return false;
            if (man.IsGoalie) return true; // nobody's position
            var slot = m.Team(man.Side).SlotOf(man);
            foreach (var p in _all) if (p.Side == man.Side && (p.Keeps == slot && p.Man == null || p.Man == man.Id) && !p.Absent) return false;
            return true;
        }

        /// <summary>
        /// Which skater someone who switches has, with others on his side: as <see cref="PlayerSwitch"/>, but one of them
        /// takes the draw or gets the man with the puck, and the rest keep theirs.
        /// </summary>
        internal int Pick(Sim.Match m, PersonControl who, bool switchNow)
        {
            var up = m.Phase == MatchPhase.Faceoff ? m.DrawMan(who.Side) : m.Puck.Carrier >= 0 ? m.Players[m.Puck.Carrier] : null;
            if (up != null && up.Side == who.Side && (!up.IsGoalie || PlayerSwitch.Keeps(m, up)) && Open(m, who, up) && Whose(m, up) == who) return up.Index;
            var has = who.Controlled >= 0 && PersonControl.Fit(m, m.Players[who.Controlled]);
            if (has && !switchNow) return who.Controlled;
            var next = PlayerSwitch.Nearest(m, who.Side, who.Controlled, p => Open(m, who, p));
            // Nobody left for him: the AI plays until there is, and takes a man called off to the bench.
            return next >= 0 ? next : has ? who.Controlled : -1;
        }

        /// <summary>
        /// The one who gets a man nobody else has: whoever has him, else someone with nobody on the ice, else the one whose
        /// skater is nearest him. In a shootout they take turns.
        /// </summary>
        private PersonControl? Whose(Sim.Match m, PlayerState man)
        {
            PersonControl? best = null;
            var least = double.MaxValue;
            var switchers = 0;
            foreach (var p in _all)
            {
                if (p.Side != man.Side || p.Keeps != null || p.Man != null || p.Absent) continue;
                if (p.Controlled == man.Index) return p;
                switchers++;
                var d = p.Controlled < 0 || !m.Players[p.Controlled].OnIce ? -1 : Vec2.Distance(m.Players[p.Controlled].Position, man.Position);
                if (d >= least) continue;
                least = d;
                best = p;
            }
            if (!m.InShootout || switchers == 0) return best;
            var score = m.ShootoutScore;
            var turn = (man.Side == Side.Home ? score.HomeTaken : score.AwayTaken) % switchers;
            foreach (var p in _all)
                if (p.Side == man.Side && p.Keeps == null && p.Man == null && !p.Absent && turn-- == 0) return p;
            return best;
        }
    }
}
