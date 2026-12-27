#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using HockeyGM.Game.Gm;
using HockeyGM.Season;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Pro
{
    /// <summary>The pro careers kept on this computer: go on with one, or begin another.</summary>
    public sealed class CareersScreen
    {
        private static readonly string[] Positions = { "C", "LW", "RW", "D" }, PositionNames = { "Center", "Left wing", "Right wing", "Defense" };

        /// <summary>What each kind of player is, in a line.</summary>
        internal static string About(string type) => type switch
        {
            "Sniper" => "Finds a shot where there isn't one. The coach wants to see the rest of your game.",
            "Playmaker" => "Sees the pass first. You'll be asked to make your line better.",
            "Power Forward" => "Goes through people to the net.",
            "Two-Way" => "The first one back. Coaches trust you sooner, and give you the hard matchups.",
            "Speedster" => "Faster than the man covering you, for as long as your legs last.",
            "Grinder" => "Finishes checks, blocks shots, wins the ugly pucks.",
            "Enforcer" => "You're there so nobody takes liberties. You'll never be a star, and every room wants you.",
            "Offensive D" => "Runs it from the point and joins the rush.",
            "Two-Way D" => "Does everything well enough to be out there in any minute.",
            "Shutdown D" => "Nobody gets by. Goals against are your statistic.",
            _ => "",
        };

        private readonly VisualElement _panel, _list, _foot;
        private readonly SaveFolder _saves;
        private readonly Action<LocalLeague> _open;
        private readonly Action _back;
        private readonly Label _note;
        private (Task Task, Action Then)? _doing;
        private string _deleting = "";
        private NewCareer? _making;

        /// <param name="closing">The one last open, still being saved: it can't be opened again before that's done.</param>
        public CareersScreen(VisualElement panel, SaveFolder saves, Task closing, Action<LocalLeague> open, Action back)
        {
            (_panel, _saves, _open, _back) = (panel, saves, open, back);
            _list = panel.Add(new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden }, "list tall leagues");
            _note = panel.Text("", "league-note");
            _foot = panel.Box("foot");
            Wait("", closing, Fill);
        }

        private void Wait(string what, Task task, Action then)
        {
            _note.text = what;
            _note.RemoveFromClassList("trouble");
            _panel.SetEnabled(false);
            _doing = (task, then);
        }

        public void Update()
        {
            Logos.Tick();
            if (_doing is not { } now || !now.Task.IsCompleted) return;
            _doing = null;
            _panel.SetEnabled(true);
            _note.text = "";
            if (now.Task.IsFaulted)
            {
                var why = now.Task.Exception!.GetBaseException();
                if (!(why is SaveException || why is InvalidOperationException || why is IOException)) Debug.LogException(why);
                Fill();
                _note.text = why.Message;
                _note.AddToClassList("trouble");
            }
            else now.Then();
        }

        /// <summary>Back out of the form first. True if there was one.</summary>
        public bool Escape()
        {
            if (_doing != null) return true;
            if (_making == null && _deleting == "") return false;
            (_making, _deleting) = (null, "");
            Fill();
            return true;
        }

        private void Load(string what, Task<LocalLeague> league) => Wait(what, league, () => _open(league.Result));

        private void Fill()
        {
            _foot.Clear();
            var list = ((ScrollView)_list).contentContainer;
            list.Clear();
            if (_making != null)
            {
                Make(list, _making);
                return;
            }
            List<SaveSlot> slots;
            try
            {
                slots = _saves.List();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                (slots, _note.text) = (new List<SaveSlot>(), e.Message);
            }
            if (slots.Count == 0)
            {
                var none = list.Box("league-none");
                none.Text("One player. His whole career.", "hero-city");
                none.Text("Drafted first, drafted last, or not at all. You play your own shifts and nobody else's. The coach remembers what you do with them.", "dim wrap");
            }
            foreach (var s in slots) Card(list, s, s == slots[0]);
            _foot.Press("Back", _back);
            _foot.Press("New career", () =>
            {
                _making = new NewCareer { Seed = unchecked((uint)Guid.NewGuid().GetHashCode()), Level = Prefs.Level, Minutes = 5, Number = UnityEngine.Random.Range(40, 97), Look = HockeyGM.Match.Design.Look.Of(Guid.NewGuid().ToString(), 20).Write() };
                Fill();
            }, "button main" + (slots.Count == 0 ? " first" : ""));
            _panel.schedule.Execute(() => _panel.Q<Button>(className: "first")?.Focus());
        }

        private void Card(VisualElement list, SaveSlot s, bool first)
        {
            var card = list.Box("league-card");
            card.name = $"career {s.Id}";
            var a = s.About;
            if (a?.TeamId != null && a.Colors is { } colours) card.Logo(a.TeamId, colours, "crest-pick");
            else card.Box("crest crest-pick");
            var words = card.Box("league-words");
            words.Text(a?.Name ?? "A career that can't be read", "league-game");
            words.Text(s.Problem ?? $"{a!.Team}  ·  {Words.Season(a.Season)}  ·  {a.Stage}  ·  {Words.Ago(a.Saved, DateTimeOffset.UtcNow)}", s.Problem == null ? "dim" : "tone-bad");
            if (_deleting == s.Id)
            {
                card.Text("Delete it for good?", "soft league-sure");
                card.Press("Delete", () =>
                {
                    _deleting = "";
                    Wait("Deleting…", Task.Run(() => _saves.Delete(s.Id)), Fill);
                }, "small-button main").name = $"delete {s.Id}";
                card.Press("Keep it", () => Escape(), "small-button keep first").name = $"keep {s.Id}";
                return;
            }
            card.Press("Delete", () =>
            {
                _deleting = s.Id;
                Fill();
            }, "small-button").name = $"ask to delete {s.Id}";
            if (s.Problem == null) card.Press("Play on", () => Load("Opening his league…", _saves.Away(x => x.Open(s.Id))), "small-button main" + (first ? " first" : "")).name = $"open {s.Id}";
        }

        // ------------------------------------------------------------------ a new one

        private static readonly double[] MinuteChoices = { 3, 5, 10, 20 };

        /// <summary>Who he is: everything there is to choose for a new one. The names are only taken over when they're asked for.</summary>
        internal static List<(TextField In, Action<string> Set)> Fields(VisualElement list, NewCareer o)
        {
            var written = new List<(TextField In, Action<string> Set)>();
            TextField Field(string label, string value, Action<string> set)
            {
                var row = list.Box("setting");
                row.Text(label, "setting-label");
                var f = row.Add(new TextField { value = value, maxLength = 24 }, "league-field");
                f.RegisterValueChangedCallback(e => set(e.newValue));
                written.Add((f, set));
                LetterBoard.Beside(f, label);
                return f;
            }
            Label way = null!, place = null!;
            string Told(IReadOnlyList<Beginning> of, string id) => of.First(b => b.Id == id).About;
            list.Pick("How you got here", Openings.Ways.Select(w => w.Name).ToList(), Math.Max(0, Openings.Ways.ToList().FindIndex(w => w.Id == o.Way)), i =>
            {
                o.Way = Openings.Ways[i].Id;
                way.text = Told(Openings.Ways, o.Way);
            });
            way = list.Text(Told(Openings.Ways, o.Way), "dim wrap note under-pick");
            list.Pick("Where you come from", Openings.Places.Select(p => p.Name).ToList(), Math.Max(0, Openings.Places.ToList().FindIndex(p => p.Id == o.Opening)), i =>
            {
                o.Opening = Openings.Places[i].Id;
                place.text = Told(Openings.Places, o.Opening);
            });
            place = list.Text(Told(Openings.Places, o.Opening), "dim wrap note under-pick");
            Field("First name", o.FirstName, v => o.FirstName = v);
            Field("Last name", o.LastName, v => o.LastName = v);
            VisualElement kinds = null!;
            list.Pick("Position", PositionNames, Math.Max(0, Array.IndexOf(Positions, o.Pos)), i =>
            {
                o.Pos = Positions[i];
                if (!Types().Contains(o.Archetype)) (o.Archetype, o.Start) = (Types()[Math.Min(1, Types().Length - 1)], null);
                Kinds();
            });
            list.Pick("Shoots", new[] { "Left", "Right" }, o.Shoots == "R" ? 1 : 0, i => o.Shoots = i == 1 ? "R" : "L");
            kinds = list.Box("career-kinds");
            Kinds();

            string[] Types() => o.Pos == "D" ? HockeyGM.Season.Careers.DefenseTypes : HockeyGM.Season.Careers.ForwardTypes;
            void Kinds()
            {
                kinds.Clear();
                Label about = null!;
                VisualElement starts = null!;
                kinds.Pick("Kind of player", Types(), Array.IndexOf(Types(), o.Archetype), i =>
                {
                    (o.Archetype, o.Start) = (Types()[i], null);
                    Told();
                });
                about = kinds.Text("", "dim wrap note under-pick");
                starts = kinds.Box("");
                Told();
                void Told()
                {
                    about.text = About(o.Archetype);
                    starts.Clear();
                    var at = SkillWeb.StartsFor(o.Archetype);
                    if (at.Count > 1) starts.Pick("Skill web begins at", at.Select(n => n.Region.Name).ToList(), Math.Max(0, at.FindIndex(n => n.Id == o.Start)), i => o.Start = at[i].Id);
                }
            }

            var teams = list.Box("setting");
            teams.Text("Camp with", "setting-label");
            var clubs = HockeyGM.Season.Names.Franchises;
            var club = teams.Box("career-club");
            void Club()
            {
                club.Clear();
                var t = clubs.FirstOrDefault(f => f.Abbr == o.TeamId);
                if (t != null) club.Logo(t.Abbr, (t.Color1, t.Color2), "crest-row");
                club.Text(t == null ? "Whoever asks" : $"{t.City} {t.Name}", "career-club-name");
            }
            Club();
            void Turn(int by)
            {
                var i = clubs.ToList().FindIndex(f => f.Abbr == o.TeamId) + by;
                o.TeamId = i < -1 ? clubs[clubs.Count - 1].Abbr : i < 0 || i >= clubs.Count ? null : clubs[i].Abbr;
                Club();
            }
            teams.Press("‹", () => Turn(-1), "small-button").name = "team before";
            teams.Press("›", () => Turn(1), "small-button").name = "team after";

            written.AddRange(Rest(list, o));
            return written;
        }

        /// <summary>What there is to choose when who he is has been settled: his number, and how his games are played.</summary>
        internal static List<(TextField In, Action<string> Set)> Rest(VisualElement list, NewCareer o)
        {
            var row = list.Box("setting");
            row.Text("Number", "setting-label");
            var f = row.Add(new TextField { value = Words.N(o.Number), maxLength = 2 }, "league-field");
            void Set(string v) => o.Number = double.TryParse(v, out var n) ? n : 0;
            f.RegisterValueChangedCallback(e => Set(e.newValue));
            LetterBoard.Beside(f, "Number");
            list.Pick("Level", MatchApp.LevelNames, Math.Max(0, Array.IndexOf(MatchApp.Levels, o.Level)), i => o.Level = MatchApp.Levels[i]);
            list.Pick("Periods", MinuteChoices.Select(m => $"{m:0} min").ToList(), Math.Max(0, Array.IndexOf(MinuteChoices, o.Minutes)), i => o.Minutes = MinuteChoices[i]);
            return new List<(TextField, Action<string>)> { (f, Set) };
        }

        private void Make(VisualElement list, NewCareer o)
        {
            var written = Fields(list, o);
            _foot.Press("Back", () => Escape());
            _foot.Press("Go to camp", () =>
            {
                foreach (var (f, set) in written) set(f.value);
                if (o.LastName.Trim() == "")
                {
                    _note.text = "He needs a last name";
                    _note.AddToClassList("trouble");
                    return;
                }
                Load("Making a league for him…", _saves.Away(s => s.Begin(o)));
            }, "button main first");
            _panel.schedule.Execute(() => (Device.Pad ? _panel.Q<Button>("write First name") : (Focusable?)_panel.Q<TextField>())?.Focus());
        }
    }
}
