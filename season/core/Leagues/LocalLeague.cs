using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace HockeyGM.Season
{
    /// <summary>
    /// A solo league, played on this computer and saved after every change. It does for one player what the site's server does
    /// for a group (state.ts, advance.ts and the routers).
    ///
    /// The work is done on other threads, one thing at a time, so a screen never waits for it. Events are raised on the thread
    /// the league was opened on if that has a message loop, as Unity's main thread does.
    /// </summary>
    public sealed partial class LocalLeague : ILeague, IDisposable
    {
        /// <summary>The player, as a team's manager in the league document.</summary>
        internal const string Me = "me";

        private const string Busy = "The league is simming right now. Try again when it finishes.";
        /// <summary>How often a long advance is saved along the way, and shown.</summary>
        private const double SaveEvery = 30_000, ShowEvery = 100;

        private readonly string _folder;
        private readonly Func<double> _clock;
        private readonly SynchronizationContext? _home = SynchronizationContext.Current;
        private readonly FileStream _open;
        private readonly BoxScores _boxes;
        private readonly double _created;
        /// <summary>Held while the league is read or changed.</summary>
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);

        private League _league;
        private readonly SaveExtras _extras;
        /// <summary>The league as last saved: what it goes back to when a change fails half way.</summary>
        private string _text;
        private int _version = 1;
        private volatile bool _cancel, _closed;
        private volatile AdvanceProgress? _progress;
        private Timer? _draftTimer;
        private int _ticking;

        // Saving, which goes on behind whatever the player does next.
        private readonly object _queue = new object();
        private Save? _due;
        private readonly List<(double Season, int Game, BoxScore Box)> _unwritten = new List<(double, int, BoxScore)>();
        private Task _writing = Task.CompletedTask;
        private bool _writer;

        private sealed class Save
        {
            public SaveAbout About = null!;
            public string League = "";
            public SaveExtras Extras = null!;
        }

        public event Action? Changed;
        public event Action<AdvanceProgress>? Advancing;

        /// <summary>Which save it is (see <see cref="SaveFolder"/>).</summary>
        public string Id { get; }
        public string Name { get; private set; }
        public AdvanceProgress? Progress => _progress;
        /// <summary>Why the last save failed, for as long as it hasn't worked since: a full disk, say. Nothing is lost while the game stays open.</summary>
        public string? SaveProblem { get; private set; }

        internal LocalLeague(string folder, FileStream open, League league, SaveExtras extras, SaveAbout about, Func<double> clock)
        {
            (_folder, _open, _league, _extras, _clock, _created) = (folder, open, league, extras, clock, about.Created);
            Id = Path.GetFileName(folder);
            Name = league.Name = about.Name;
            league.Id = Id;
            _boxes = new BoxScores(folder);
            // The draft clock stops while the league is closed.
            if (Drafts.ClockDue(league) != null) Drafts.PauseClock(league, about.Saved, true);
            _text = LeagueFile.ToJson(league);
        }

        // ---- Reading and changing it ----

        /// <summary>Look something up. <paramref name="f"/> mustn't change the league or keep any of it.</summary>
        internal Task<T> Read<T>(Func<League, T> f) => Held(() => f(_league));

        /// <summary>Change the league and save it. If it's refused or fails, the league is as it was.</summary>
        internal async Task<T> Change<T>(Func<League, T> f)
        {
            var result = await Held(() =>
            {
                if (_progress?.Running == true) throw new InvalidOperationException(Busy);
                return Try(() =>
                {
                    var x = f(_league);
                    HockeyGM.Season.News.FromTransactions(_league); // (trades, signings and releases made between advances)
                    Drafts.SyncClock(_league, _clock()); // (a pick made or traded during the draft)
                    Keep();
                    return x;
                });
            }).ConfigureAwait(false);
            Tell(() => Changed?.Invoke());
            return result;
        }

        private Task Change(Action<League> f) => Change(league =>
        {
            f(league);
            return true;
        });

        private Task<T> Held<T>(Func<T> f) => Task.Run(async () =>
        {
            await _gate.WaitAsync().ConfigureAwait(false);
            try
            {
                if (_closed) throw new ObjectDisposedException(Name);
                return f();
            }
            finally
            {
                _gate.Release();
            }
        });

        private T Try<T>(Func<T> f)
        {
            try
            {
                return f();
            }
            catch
            {
                // Most refusals come before anything has changed.
                if (LeagueFile.ToJson(_league) != _text) _league = LeagueFile.Parse(_text);
                throw;
            }
        }

        private void Tell(Action raise)
        {
            if (_home == null) raise();
            else _home.Post(_ => raise(), null);
        }

        // ---- Saving ----

        /// <summary>Remember the league as it is now, and have it written.</summary>
        private void Keep(bool always = false)
        {
            var text = LeagueFile.ToJson(_league);
            if (text == _text && !always) return;
            _text = text;
            _version++;
            Write();
            WatchDraftClock();
        }

        /// <summary>A new league's first save.</summary>
        internal void WriteFirst()
        {
            Write();
            WatchDraftClock();
        }

        private void Write()
        {
            var mine = Mine(_league);
            var save = new Save
            {
                League = _text,
                Extras = _extras.Copy(),
                About = new SaveAbout
                {
                    Name = Name,
                    Season = _league.Season,
                    Stage = Calendar.Label(_league, _clock()),
                    TeamId = mine?.Id,
                    Team = mine == null ? null : $"{mine.City} {mine.Name}",
                    Colors = mine?.Colors,
                    Created = _created,
                    Saved = _clock(),
                },
            };
            lock (_queue)
            {
                _due = save; // (one still waiting is out of date)
                StartWriter();
            }
        }

        private void StartWriter()
        {
            if (_writer) return;
            _writer = true;
            _writing = Task.Run(WriteWhatsDue);
        }

        private void WriteWhatsDue()
        {
            while (true)
            {
                Save save;
                List<(double Season, int Game, BoxScore Box)> games;
                lock (_queue)
                {
                    if (_due == null)
                    {
                        _writer = false;
                        return;
                    }
                    save = _due;
                    _due = null;
                    games = _unwritten.ToList();
                }
                try
                {
                    // Games first: a league that says a game was played should always have its box score.
                    foreach (var season in games.GroupBy(g => g.Season)) _boxes.Add(season.Key, season.Select(g => (g.Game, g.Box)).ToList());
                    SaveFolder.WriteLeague(_folder, SaveFile.Pack(save.About, save.League, save.Extras));
                    lock (_queue) _unwritten.RemoveRange(0, games.Count);
                    SaveProblem = null;
                }
                catch (Exception e)
                {
                    SaveProblem = e.Message;
                    lock (_queue)
                    {
                        _due ??= save; // (for the next change, or closing, to try again)
                        _writer = false;
                    }
                    Tell(() => Changed?.Invoke());
                    return;
                }
            }
        }

        /// <summary>Wait until everything is on the disk, trying again if the last save failed.</summary>
        /// <exception cref="SaveException">It still can't be saved.</exception>
        public async Task Flush()
        {
            Task writing;
            lock (_queue)
            {
                if (_due != null) StartWriter();
                writing = _writing;
            }
            await writing.ConfigureAwait(false);
            if (SaveProblem != null) throw new SaveException($"The league couldn't be saved: {SaveProblem}");
        }

        /// <summary>Stop what's going on, save and close.</summary>
        /// <exception cref="SaveException">It couldn't be saved. It's still open.</exception>
        public async Task Close()
        {
            if (_closed) return;
            await _gate.WaitAsync().ConfigureAwait(false);
            try
            {
                while (_progress?.Running == true)
                {
                    CancelAdvance();
                    _gate.Release();
                    await Task.Delay(5).ConfigureAwait(false);
                    await _gate.WaitAsync().ConfigureAwait(false);
                }
                await Flush().ConfigureAwait(false);
                _closed = true;
                _draftTimer?.Dispose();
                _open.Dispose();
            }
            finally
            {
                _gate.Release();
            }
        }

        /// <summary>Let go of it without saving: it was never on the disk.</summary>
        internal void Abandon()
        {
            _closed = true;
            _draftTimer?.Dispose();
            _open.Dispose();
        }

        public void Dispose() => Task.Run(Close).GetAwaiter().GetResult();

        // ---- Teams and settings ----

        internal static Team? Mine(League league) => league.Teams.Values().Find(t => t.Controller.Kind == "human");

        internal static void Take(League league, string teamId)
        {
            if (Mine(league) != null) throw new InvalidOperationException("You already manage a team. Release it first.");
            if (!league.Teams.TryGet(teamId, out var team)) throw new InvalidOperationException("No such team");
            team.Controller = new TeamController { Kind = "human", UserId = Me };
            team.AutoLines = true;
        }

        internal static void GiveUp(Team team)
        {
            team.Controller = new TeamController { Kind = "ai", Strategy = "balanced" };
            team.AutoLines = null;
        }

        public Task ClaimTeam(string teamId) => Change(league => Take(league, teamId));

        public Task ReleaseTeam() => Change(league => GiveUp(Mine(league) ?? throw new InvalidOperationException("You don't manage a team")));

        public Task Rename(string name) => Change(league =>
        {
            Name = league.Name = SaveFolder.CleanName(name);
        });

        public Task<List<SliderSetting>> SimSettings() => Read(league => Sliders.All.Select(s => new SliderSetting { Slider = s, Value = Sliders.Get(league, s.Key) }).ToList());

        public Task UpdateSimSettings(IReadOnlyDictionary<string, double> values) => Change(league =>
        {
            var sim = new JsMap<double>();
            foreach (var x in values) sim[x.Key] = x.Value;
            league.Settings.Sim = Sliders.Clean(sim);
        });

        public Task SetLook(string playerId, string? look) => Change(league =>
        {
            if (!league.Players.TryGet(playerId, out var p)) throw new InvalidOperationException("He has retired");
            if (look is { Length: > 200 }) throw new InvalidOperationException("That isn't a look");
            p.Look = string.IsNullOrEmpty(look) ? null : look;
        });

        // ---- Looking at it ----

        public Task<List<TeamListing>> Teams() => Read(league =>
            Js.Sort(league.Teams.Values().Select(t => new TeamListing { Team = new TeamInfo(t), Rating = TeamListing.Rate(league, t), Mine = t.Controller.Kind == "human" }).ToList(), (a, b) =>
            {
                double by = string.CompareOrdinal(a.Team.Conference, b.Team.Conference);
                if (by == 0) by = string.CompareOrdinal(a.Team.Division, b.Team.Division);
                return by != 0 ? by : string.CompareOrdinal(a.Team.City, b.Team.City);
            }));

        public Task<LeagueOverview> Overview() => Read(league =>
        {
            var os = league.Offseason;
            var season = league.Phase == "regular-season";
            var mine = Mine(league);
            return new LeagueOverview
            {
                Name = Name,
                Version = _version,
                Season = league.Season,
                Day = league.Day,
                LastRegularDay = GameDay.LastDay(league),
                GamesToday = league.Schedule.Count(g => g.Day == league.Day),
                Phase = league.Phase,
                StageLabel = Calendar.Label(league, _clock()),
                OffseasonStage = os?.Stage,
                ResignDay = os?.Stage == "re-sign" ? os.ResignDay ?? Offseason.ResignDays : (double?)null,
                FreeAgencyDay = os?.Stage == "free-agency" ? Calendar.FreeDay(os) : (double?)null,
                FreshStart = league.FreshStart == true,
                FantasyOnClock = league.Fantasy != null && league.Fantasy.Done != true ? FantasyDrafts.OnTheClock(league)?.TeamId : null,
                TradeDeadline = season ? Trades.Deadline(league) : (double?)null,
                DaysToDeadline = Trades.DaysToDeadline(league),
                TradeOffers = (league.Trades ?? new List<TradeProposal>()).Where(t => t.Status == "pending" && mine != null && t.ToTeam == mine.Id).Select(t => new OfferSummary
                {
                    Id = t.Id,
                    From = new TeamInfo(league.Teams[t.FromTeam]),
                    FromAi = t.Ai != null,
                    YouGet = t.Give.Select(a => Trades.Describe(league, a)).ToList(),
                    YouGive = t.Get.Select(a => Trades.Describe(league, a)).ToList(),
                    DaysLeft = AiOffers.DaysLeft(league, t),
                }).ToList(),
                Champion = string.IsNullOrEmpty(league.Playoffs?.Champion) ? null : new TeamInfo(league.Teams[league.Playoffs!.Champion!]),
                MyTeam = mine == null ? null : new TeamInfo(mine),
                Teams = league.Teams.Values().Select(t => new TeamInfo(t)).ToList(),
                Designs = league.DesignsRev ?? 0,
                UnreadNotices = _extras.Notices.Count(n => !n.Read),
                CanAdvance = true,
            };
        });

        public Task<HomePage> Home() => Read(league => HomePage.Of(league, Mine(league)));

        public Task<TeamPage> Team(string teamId) => Read(league =>
            TeamPage.Of(league, league.Teams.TryGet(teamId, out var team) ? team : throw new InvalidOperationException("No such team"), Mine(league)));

        public Task<PlayerInfo?> Player(string playerId) => Read(league => league.Players.TryGet(playerId, out var p) ? Memo.Within(() => PlayerInfo.Seen(league, p, Mine(league))) : null);

        public Task<SearchResults> Search(string text, int most = 12) => Read(league => SearchResults.Of(league, text, Mine(league), most));

        /// <summary>A game's box score. Null if it hasn't been played, or was played before the league was brought from the website.</summary>
        public Task<BoxScore?> BoxScore(double season, double gameId) => Held(() => Box(season, gameId));

        private BoxScore? Box(double season, double gameId)
        {
            lock (_queue)
                for (var i = _unwritten.Count - 1; i >= 0; i--)
                    if (_unwritten[i].Season == season && _unwritten[i].Game == (int)gameId) return _unwritten[i].Box;
            return _boxes.Read(season, (int)gameId);
        }

        // ---- Notices ----

        public Task<List<Notice>> Notices(int limit = 40) => Read(_ => Enumerable.Reverse(_extras.Notices).Take(limit).ToList());

        public async Task MarkRead(double? id = null)
        {
            await Held(() =>
            {
                var unread = _extras.Notices.Where(n => !n.Read && (id == null || n.Id == id)).ToList();
                foreach (var n in unread) n.Read = true;
                // (While it's simming, the next save along the way has it.)
                if (unread.Count > 0 && _progress?.Running != true) Write();
                return true;
            }).ConfigureAwait(false);
            Tell(() => Changed?.Invoke());
        }

        private void Deliver(string kind, string text, string link) => Deliver(new Notice { Kind = kind, Text = text, Link = link });

        private void Deliver(Notice n)
        {
            if (n.TeamId != null && n.TeamId != Mine(_league)?.Id) return;
            n.Id = _extras.NextNotice++;
            n.At = _clock();
            _extras.Notices.Add(n);
        }

        public Task<List<AdvanceEntry>> AdvanceLog() => Read(_ => Enumerable.Reverse(_extras.Advances).ToList());

        // ---- Moving it on ----

        public void CancelAdvance() => _cancel = true;

        public async Task<AdvanceProgress> Advance(AdvanceTarget target)
        {
            Notices before = null!;
            var from = "";
            await Held(() =>
            {
                if (_progress?.Running == true) throw new InvalidOperationException("The league is already simming");
                return Try(() =>
                {
                    LeagueYear.Ensure(_league);
                    Calendar.Check(_league, target);
                    before = new Notices(_league);
                    from = _league.Phase;
                    _cancel = false;
                    return _progress = Snapshot(new AdvanceProgress
                    {
                        Label = Calendar.Name(target, _league.Phase == "offseason"),
                        FromDay = _league.Day,
                        Total = Math.Max(1, Calendar.Estimate(_league, target)),
                    });
                });
            }).ConfigureAwait(false);
            Show();

            var games = new List<ScheduledGame>();
            double saved = _clock(), shown = saved;
            try
            {
                // One day at a time, so that screens can be looked at in between.
                while (await Held(() => !_cancel && !Calendar.Reached(_league, target, _progress!.Done, from, _progress.Phases.Contains("offseason"))).ConfigureAwait(false))
                {
                    await Held(() =>
                    {
                        var p = Copy(_progress!);
                        var (season, phase) = (_league.Season, _league.Phase);
                        if (phase == "offseason")
                        {
                            // (The re-signing week and free agency take many days: each is news only once.)
                            var stage = _league.Offseason?.Stage;
                            var to = Offseason.Step(_league, true, _clock()).To;
                            if (to != stage) p.Phases.Add(to);
                        }
                        else
                        {
                            var day = LeagueYear.Days(_league, 1);
                            games.AddRange(day.Games);
                            p.Games += day.Games.Count;
                            p.Phases.AddRange(day.PhaseChanges);
                            lock (_queue)
                                foreach (var g in day.Games)
                                {
                                    _unwritten.Add((season, (int)g.Id, g.Result!.Box!));
                                    g.Result.Box = null;
                                }
                        }
                        p.Done++;
                        if (p.Done >= p.Total) p.Total = p.Done + 1;
                        _progress = Snapshot(p);
                        if (_league.Phase != phase || _league.Season != season || _clock() - saved > SaveEvery)
                        {
                            Keep();
                            saved = _clock();
                        }
                        return true;
                    }).ConfigureAwait(false);
                    if (_clock() - shown < ShowEvery) continue;
                    shown = _clock();
                    Show();
                }
                await Held(() =>
                {
                    HockeyGM.Season.News.FromTransactions(_league);
                    var p = Copy(_progress!);
                    var (team, all) = before.Since(games, p.Phases);
                    foreach (var n in team) Deliver(n);
                    foreach (var text in all) Deliver("offseason", text, "/");
                    _extras.Advances.Add(new AdvanceEntry { FromDay = p.FromDay, ToDay = _league.Day, Games = p.Games, Phases = p.Phases, At = _clock() });
                    _extras.Trim();
                    Keep(true);
                    p.Status = _cancel ? "cancelled" : "done";
                    return _progress = Snapshot(p);
                }).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                await Held(() =>
                {
                    // Back to the last save. (Its games since then are played again, the same way.)
                    _league = LeagueFile.Parse(_text);
                    var p = Copy(_progress!);
                    (p.Status, p.Error) = ("failed", e.Message);
                    return _progress = Snapshot(p);
                }).ConfigureAwait(false);
            }
            Show();
            Tell(() => Changed?.Invoke());
            return _progress!;
        }

        /// <summary>Each one that's shown is its own, so nothing changes under a screen.</summary>
        private static AdvanceProgress Copy(AdvanceProgress p) => new AdvanceProgress
        {
            Status = p.Status, Label = p.Label, Error = p.Error, FromDay = p.FromDay, Done = p.Done, Total = p.Total, Games = p.Games, Phases = p.Phases.ToList(),
        };

        private AdvanceProgress Snapshot(AdvanceProgress p)
        {
            (p.Season, p.Day, p.Phase, p.Stage) = (_league.Season, _league.Day, _league.Phase, _league.Offseason?.Stage);
            return p;
        }

        private void Show()
        {
            var p = _progress!;
            Tell(() => Advancing?.Invoke(p));
        }

        // ---- The draft clock ----

        /// <summary>While the draft's clock runs, look once a second whether a pick is due.</summary>
        private void WatchDraftClock()
        {
            if (Drafts.ClockDue(_league) != null) _draftTimer ??= new Timer(_ => TickDraft(), null, 1000, 1000);
            else
            {
                _draftTimer?.Dispose();
                _draftTimer = null;
            }
        }

        private async void TickDraft()
        {
            if (Interlocked.Exchange(ref _ticking, 1) == 1) return;
            try
            {
                await RunDraftClock().ConfigureAwait(false);
            }
            catch (Exception)
            {
                // (It's being closed, or it's simming: there'll be another tick, or no need for one.)
            }
            finally
            {
                _ticking = 0;
            }
        }

        /// <summary>Make the picks that are due: AI teams', and the player's if their time is up.</summary>
        internal async Task RunDraftClock()
        {
            if (!await Read(league => Drafts.ClockDue(league) is double due && _clock() >= due).ConfigureAwait(false)) return;
            await Change(league =>
            {
                var before = Drafts.OnTheClock(league);
                var made = Drafts.Tick(league, _clock());
                if (league.Offseason?.Stage == "draft" && Drafts.OnTheClock(league) == null)
                {
                    Offseason.Step(league, false, _clock()); // (the draft is over: on to re-signing)
                    Deliver("offseason", "The draft is complete. The re-signing window is open.", "/offseason");
                }
                var next = Drafts.OnTheClock(league);
                if (made > 0 && next != null && next.Overall != before?.Overall) Deliver(HockeyGM.Season.Notices.OnTheClock(next));
            }).ConfigureAwait(false);
        }
    }
}
