#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HockeyGM.Game.Gm;
using HockeyGM.Match.Design;
using HockeyGM.Match.View;
using HockeyGM.Season;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Pro
{
    /// <summary>
    /// A pro career that's open (docs/pro-career-plan.md): his own dressing room with what's next, the skill web, what the coach saw in the game he
    /// has just played, the contracts on the table and the season behind him. Like <see cref="LeagueView"/>, it asks the league on another thread and
    /// takes the answers as they come.
    /// </summary>
    public sealed partial class CareerView
    {
        public enum Page { Home, Web, Report, Offers, Review, Settings, Looks, Scene, Life, People, Vote, Calling, Reel, Over, Turn, Chair, Next }

        public readonly LocalLeague League;
        public readonly VisualElement Root = new VisualElement();
        public Page On { get; private set; } = Page.Home;
        /// <summary>What the league last said, or null before it has.</summary>
        public CareerPage? Data { get; private set; }

        private readonly Action _leave;
        private readonly Action<string, string?, string?, Moment?> _play;
        private readonly VisualElement _picture, _body, _strip, _fill, _foot;
        private readonly Label _stripText, _say;
        private readonly Room _room = new Room();
        private readonly Portraits _faces = new Portraits(512);
        private readonly List<(Task Task, Action? Then)> _doing = new List<(Task, Action?)>();
        private Task<CareerPage>? _asking;
        private bool _stale = true, _busy;
        /// <summary>A game has just been played: when the league has it, he hears about it.</summary>
        private bool _justPlayed;
        /// <summary>Which of his games the report is about, counted from the newest.</summary>
        private int _about;
        private float _saidFor;
        private string _footed = "";
        private VisualElement? _face;
        private Player? _sitter;
        private SkillWebView? _web;
        private LookEditor? _looks;

        /// <param name="play">Starts the match, from its setup and the man he's out there against, with the walk out to it first if there is one.</param>
        public CareerView(LocalLeague league, Action leave, Action<string, string?, string?, Moment?> play)
        {
            (League, _leave, _play) = (league, leave, play);
            Designs.In(null, true);
            Root.AddToClassList("gm");
            Root.AddToClassList("career");
            _picture = Root.Box("room-picture");
            var main = Root.Box("gm-main");
            _body = main.Box("career-body");
            _strip = main.Box("strip");
            _fill = _strip.Box("strip-fill");
            _stripText = _strip.Text("", "strip-text");
            _strip.Show(false);
            _foot = main.Box("foot-bar");
            _say = Root.Text("", "say");
            _say.Show(false);
            League.Changed += Stale;
        }

        private void Stale() => _stale = true;

        /// <summary>Stop looking at it. (Closing the league is up to whoever opened it.)</summary>
        public void Close()
        {
            League.Changed -= Stale;
            _closed = true;
            Clear();
            _room.Dispose();
            _faces.Dispose();
            _looks?.Dispose();
        }

        // ------------------------------------------------------------------ keeping up

        public void Update(float dt)
        {
            Logos.Tick();
            if (_room.Step()) Hang();
            if (_looks == null && _faces.Step()) Portray();
            _looks?.Tick(dt);
            _web?.Tick(dt);
            StillTick(dt);
            Strip();
            Foot();
            for (var i = _doing.Count - 1; i >= 0; i--)
            {
                var (task, then) = _doing[i];
                if (!task.IsCompleted) continue;
                _doing.RemoveAt(i);
                (_stale, _asking) = (true, null); // (what was asked before it is out of date)
                if (task.IsFaulted)
                {
                    _justPlayed = false;
                    Say(Why(task.Exception!));
                }
                else then?.Invoke();
            }
            if (_saidFor > 0 && (_saidFor -= dt) <= 0) _say.Show(false);
            // (Until the new page is here the old one can't be pressed: a second press would answer something he hasn't seen.)
            if (_doing.Count > 0 || (_stale && Data != null)) Busy(true);
            // (While days go by there's no need to look at each of them.)
            if (_doing.Count > 0) return;
            if (_stale && _asking == null)
            {
                _stale = false;
                _asking = League.MyCareer();
            }
            if (_asking is not { IsCompleted: true } asked) return;
            _asking = null;
            Busy(false);
            if (asked.IsFaulted)
            {
                Say(Why(asked.Exception!));
                return;
            }
            Data = asked.Result;
            // What he can't walk past: what the coach saw, the deals on the table, the season that's over.
            if (_justPlayed && Data.Career.Games.Count > 0) (On, _about) = (Page.Report, 0);
            else if (_after != null) On = Page.Scene;
            else if (Resting) On = First;
            var played = _justPlayed;
            _justPlayed = false;
            Draw();
            if (!played || !ShowBig()) Moment();
        }

        private void Busy(bool busy)
        {
            if (busy == _busy) return;
            _busy = busy;
            _body.SetEnabled(!busy && _still == null);
        }

        private static string Why(AggregateException e)
        {
            var why = e.GetBaseException();
            if (why is InvalidOperationException || why is SaveException) return why.Message;
            Debug.LogException(why);
            return "Something went wrong. Try again.";
        }

        private void Do(Task task, Action? then = null) => _doing.Add((task, then));

        public void Say(string text)
        {
            _say.text = text;
            _say.Show(true);
            _saidFor = 6;
        }

        /// <summary>The line under the page while days go by.</summary>
        private void Strip()
        {
            var p = League.Progress is { Running: true } running && _doing.Count > 0 ? running : null;
            var trouble = League.Trouble;
            _strip.Show(p != null || trouble != null || _otherAt != null);
            if (_otherAt is { } gone)
            {
                _fill.style.width = Length.Percent(gone * 100);
                _stripText.text = "The other one goes by";
                return;
            }
            if (p != null)
            {
                _fill.style.width = Length.Percent((float)p.Fraction * 100);
                _stripText.text = $"{(p.Phase == "offseason" ? "The summer goes by" : Words.Date(p.Season, p.Day))}";
            }
            else if (trouble != null) _stripText.text = trouble;
        }

        /// <summary>His match is over: into the league it goes, and what the coach saw comes back.</summary>
        /// <param name="cut">Its clips, given how many goals he had before it.</param>
        internal Task Book(string result, string watched, Func<double, List<HockeyGM.Match.Career.Clip>>? cut = null)
        {
            var clips = cut?.Invoke(GoalsBefore);
            var booked = League.BookCareerGame(result, watched);
            _justPlayed = true;
            Do(booked);
            if (clips != null) Do(PutAway(clips, booked));
            return booked;
        }

        // ------------------------------------------------------------------ where he is

        internal void Go(Page page)
        {
            if (Data == null) return;
            (_signing, _staying, _twice) = (-1, false, "");
            _planning = null;
            On = page;
            Draw();
        }

        /// <summary>Back a page; from the first one, out of the career.</summary>
        public void Escape()
        {
            if (Enough()) return;
            if (On == Page.Looks) Looked();
            else if (On == Page.Web && _web is { Inside: true }) _web.Focus();
            else if (Resting || Data == null) _leave();
            else Home();
        }

        /// <summary>The page he comes to first: home, or what he can't walk past.</summary>
        private Page First => Data?.Next switch { "offers" => Page.Offers, "review" => Page.Review, "scene" => Page.Scene, "over" => Page.Over, _ => Page.Home };
        private bool Resting => On is Page.Home or Page.Offers or Page.Review or Page.Scene or Page.Over;

        private void Home()
        {
            (On, _twice) = (First, "");
            _stale = true;
            if (Data != null) Draw();
        }

        public VisualElement Scope => _still != null ? _still : _looks != null ? _looks : _body;
        public ScrollView? Scrolls => _still != null || On is Page.Web or Page.Looks ? null : _body.Q<ScrollView>();

        /// <summary>Something for a gamepad to stand on.</summary>
        internal void Land()
        {
            if (_still != null)
            {
                _still.Focus();
                return;
            }
            if (_busy) return;
            if (On == Page.Web && _web is { Inside: false }) _web.Focus();
            else if (On != Page.Web) (_body.Query<Button>(className: "first").Where(b => b.focusable).First() ?? _body.Query<Button>().Where(b => b.focusable).First())?.Focus();
        }

        internal void Redevice()
        {
            _footed = "";
            if (Data != null && On != Page.Looks) Draw();
        }

        public void Keys(Gamepad? pad)
        {
            if (pad == null || !Device.Pad || _busy || _still != null || Data == null) return;
            if (_looks != null) _looks.Keys(pad, Time.unscaledDeltaTime);
            else if (On == Page.Web) _web?.Keys(pad, Time.unscaledDeltaTime);
            else if (Data.Next == "over") return; // (there's nothing left to spend, and no last game to go over)
            else if (pad.buttonNorth.wasPressedThisFrame) Go(Page.Web);
            else if (pad.buttonWest.wasPressedThisFrame && On == Page.Home && Data.Career.Games.Count > 0) Report(0);
            else if (On == Page.Report && (pad.rightShoulder.wasPressedThisFrame || pad.leftShoulder.wasPressedThisFrame)) Report(_about + (pad.leftShoulder.wasPressedThisFrame ? 1 : -1));
        }

        private void Foot()
        {
            var what = $"{Device.Pad} {Device.Sony} {On} {Data?.Next == "over"} {Data?.Points} {Data?.Career.Games.Count > 0}";
            if (what == _footed) return;
            _footed = what;
            _foot.Clear();
            if (Device.Pad)
            {
                var hints = _foot.Box("foot-hints");
                if (On == Page.Looks) _looks?.Hints(hints);
                else if (On == Page.Web) SkillWebView.Hints(hints);
                else
                {
                    hints.Hint(PadKeys.A, "Select");
                    if (Data?.Next != "over") hints.Hint(PadKeys.Y, Data?.Points > 0 ? $"Skill web, {Words.Some(Data.Points, "point")} to spend" : "Skill web");
                    if (On == Page.Home && Data?.Career.Games.Count > 0) hints.Hint(PadKeys.X, "Last game");
                    if (On == Page.Report) hints.Hint(PadKeys.LB | PadKeys.RB, "Game before and after");
                    hints.Hint(PadKeys.B, Resting ? "Leave" : "Back");
                }
                return;
            }
            Button Foot(string words, Action act, string more = "")
            {
                var b = _foot.Press(words, act, "foot-button" + more);
                b.focusable = false;
                return b;
            }
            if (Resting) Foot("Leave", _leave);
            else Foot("Back", Escape, " go");
            if (On == Page.Web || On == Page.Looks || Data == null || Data.Next == "over") return;
            Foot(Data.Points > 0 ? $"Skill web, {Words.Some(Data.Points, "point")} to spend" : "Skill web", () => Go(Page.Web), Data.Points > 0 ? " go" : "");
            Foot("How you look", () => Go(Page.Looks));
            Foot("How games are played", () => Go(Page.Settings));
        }

        // ------------------------------------------------------------------ behind it

        private void Hang()
        {
            var there = On is not (Page.Web or Page.Looks) && _room.Picture is RenderTexture;
            if (_room.Picture is RenderTexture p) _picture.style.backgroundImage = Background.FromRenderTexture(p);
            _picture.EnableInClassList("there", there);
        }

        private void Behind(CareerPage d)
        {
            // His own sweater hangs where it's seen best, and his line's beside it.
            // (The first place is behind the page here, and the second is the one that's seen.)
            var numbers = KitCheck.Numbers(new HockeyGM.Match.Contract.TeamSetup
            {
                Players = d.Mates.Select(p => new HockeyGM.Match.Contract.PlayerSetup { Id = p.Id, Pos = p.Pos })
                    .Append(new HockeyGM.Match.Contract.PlayerSetup { Id = d.Me.Id, Pos = d.Me.Pos, Number = (int)d.Number }).ToList(),
            });
            var men = d.Mates.OrderByDescending(p => d.Line.Any(x => x.Id == p.Id)).Select(p => (p.Name, Words.N(numbers[p.Id]))).ToList();
            men.Insert(Math.Min(1, men.Count), (d.Me.LastName, Number(d)));
            _room.Want(new RoomView { From = "home", Team = d.Team, Men = men, Next = d.Opponent, When = d.Opponent == null ? "" : "tonight" });
            Hang();
        }

        private static string Number(CareerPage d) => d.Number > 0 ? Words.N(d.Number) : "";

        private Look LookOf(Player p) => Look.Read(p.Look) ?? Look.Of(p.Id, (int)Ratings.Age(p, Data!.Career.Games.LastOrDefault()?.Season ?? p.BirthYear + 25));

        /// <summary>His face goes here, or that of whoever he's talking with, once it's been taken.</summary>
        private void Portrait(VisualElement on, Player? of = null)
        {
            (_face, _sitter) = (on, of ?? Data!.Me);
            _faces.Drop();
            Portray();
        }

        private void Portray()
        {
            if (_face == null || _sitter == null || Data is not { } d) return;
            var picture = _faces.Of(new Portraits.Sitter { Design = Room.DesignOf(d.Team), Team = d.Team.Name, Name = _sitter!.LastName, Look = LookOf(_sitter), Near = 1.35f, Turn = 20 });
            if (picture == null) return;
            _face.style.backgroundImage = Background.FromRenderTexture(picture);
            _face.AddToClassList("there");
        }

        private void OpenLooks(CareerPage d)
        {
            _looks = new LookEditor(new LookEditor.Subject
            {
                First = d.Me.FirstName, Last = d.Me.LastName, Line = $"{Words.First(Words.Position(d.Me.Pos))}, {d.Team.City}", Number = Number(d), Team = d.Team.Name, Design = Room.DesignOf(d.Team),
                Now = LookOf(d.Me), Own = Look.Of(d.Me.Id, (int)d.Age),
            }, look => Do(League.SetLook(d.Me.Id, look)), Looked);
            _body.Add(_looks);
        }

        private void Looked()
        {
            _looks?.Keep();
            Home();
        }

        // ------------------------------------------------------------------ drawing it

        private void Draw()
        {
            if (Data is not { } d) return;
            Crashes.Where = $"Career, {On}";
            var held = _body.focusController?.focusedElement is VisualElement f && _body.Contains(f) ? f.name : null;
            // (The web stays as it is and only takes what's new: it knows where he was looking.)
            if (On == Page.Web && _web != null)
            {
                var inside = _web.Inside ? held : null;
                _web.Set(d);
                if (inside != null) _web.schedule.Execute(() => _web.Q<Button>(inside)?.Focus());
                return;
            }
            if (On == Page.Looks && _looks != null) return;
            _web = null;
            _face = null;
            _looks?.Dispose();
            _looks = null;
            _body.Clear();
            Behind(d);
            switch (On)
            {
                case Page.Web:
                    _body.Add(_web = new SkillWebView((id, spot) => Do(League.TakeSkill(id, spot)), id => Do(League.GiveSkillBack(id)), (mark, socket, skill) => Do(League.SetMark(mark, socket, skill))));
                    _web.Set(d);
                    break;
                case Page.Looks: OpenLooks(d); break;
                case Page.Report: DrawReport(d); break;
                case Page.Offers: DrawOffers(d); break;
                case Page.Review: DrawReview(d); break;
                case Page.Settings: DrawSettings(d); break;
                case Page.Scene: DrawScene(d); break;
                case Page.Life: DrawLife(d); break;
                case Page.People: DrawPeople(d); break;
                case Page.Vote: DrawVote(d); break;
                case Page.Calling: DrawCalling(d); break;
                case Page.Reel: DrawReel(d); break;
                case Page.Over: DrawOver(d); break;
                case Page.Turn: DrawTurn(d); break;
                case Page.Chair: DrawChair(d); break;
                case Page.Next: DrawNext(d); break;
                default: DrawHome(d); break;
            }
            _body.schedule.Execute(() =>
            {
                if (held != null && _body.Q<Button>(held) is { focusable: true } same) same.Focus();
                else Land();
            });
        }
    }
}
