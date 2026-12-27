using System.Collections.Generic;
using HockeyGM.Match.AI;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;

namespace HockeyGM.Match.Scripted
{
    /// <summary>Stands in for several people in one match (stage S11): a <see cref="ScriptedPerson"/> for each, on either side.</summary>
    public sealed class ScriptedPeople : IInputSource
    {
        public PeopleControl People { get; }
        private readonly ScriptedPerson[] _each;
        private readonly PadState[] _pads;

        public ScriptedPeople(TeamAI ai, IReadOnlyList<Person> people, uint seed)
        {
            People = new PeopleControl(ai, people);
            _each = new ScriptedPerson[people.Count];
            _pads = new PadState[people.Count];
            // The first one is the same person who plays alone.
            for (var i = 0; i < _each.Length; i++) _each[i] = new ScriptedPerson(ai, People[i], seed, "scripted-person" + (i == 0 ? "" : "-" + i));
        }

        public void Produce(Sim.Match m, TickInput into)
        {
            for (var i = 0; i < _each.Length; i++) _pads[i] = _each[i].React(m);
            People.Produce(m, _pads, into);
        }
    }
}
