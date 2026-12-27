using System;
using System.Collections.Generic;
using HockeyGM.Match.AI;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;

namespace HockeyGM.Match.Online
{
    /// <summary>
    /// The match as everybody online plays it: each computer steps the whole of it from the same setup and the same controls, and
    /// gets the same game. Nothing else has to be sent.
    /// </summary>
    public sealed class OnlineGame
    {
        /// <summary>The state is compared once in this many ticks.</summary>
        public const int CheckEvery = 60;

        private readonly TeamAI _ai;
        private readonly TickInput _input = new TickInput();
        private readonly PadState[] _pads;

        public Sim.Match Match { get; }
        public PeopleControl People { get; }
        public TeamAI Ai => _ai;
        /// <summary>What everybody on the ice did in the last tick, for a recording.</summary>
        public TickInput Input => _input;
        /// <summary>Ticks played. (The match's own count stands still while it's over.)</summary>
        public int Played { get; private set; }

        public OnlineGame(MatchSetup setup)
        {
            Match = new Sim.Match(setup);
            _ai = new TeamAI(Match);
            People = new PeopleControl(_ai, PeopleControl.In(setup));
            _pads = new PadState[People.Count];
        }

        /// <summary>Become another game of the same setup, as it is now. (Copies.g.cs has how.)</summary>
        public void CopyFrom(OnlineGame o)
        {
            Match.CopyFrom(o.Match);
            _ai.CopyFrom(o._ai);
            People.CopyFrom(o.People);
            Played = o.Played;
        }

        public void Step(IReadOnlyList<Share> shares)
        {
            for (var i = 0; i < _pads.Length; i++)
            {
                var s = shares[i];
                People[i].Absent = s.Absent;
                _pads[i] = s.Absent ? default : s.Pad.State;
                People[i].Choose(Match, s.Pad.Switch && !s.Absent);
            }
            _input.Clear();
            People.Produce(Match, _pads, _input);
            Match.Step(_input);
            Played++;
        }
    }
}
