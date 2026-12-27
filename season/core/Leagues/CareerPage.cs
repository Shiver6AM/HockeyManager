using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace HockeyGM.Season
{
    /// <summary>A player's whole career as his own screen shows it.</summary>
    public sealed class CareerPage
    {
        public Player Me = null!;
        public double Age, Overall;
        /// <summary>His season so far, or null before his first game. And the seasons before.</summary>
        public SkaterSeasonStats? Season, Playoffs;
        public List<CareerLine> Before = new List<CareerLine>();
        public Career Career = null!;
        public TeamInfo Team = null!;
        public string Record = "", Label = "";

        public int Level, Points;
        public double Number => Career.Number;
        public double Into, Of;

        /// <summary>What there is to do: "scene", "camp", "game", "offers", "review", or "on" when it's only time that has to pass.</summary>
        public string Next = "on";
        public string NextText = "";
        /// <summary>His next game, for "camp" and "game".</summary>
        public TeamInfo? Opponent;
        public bool Home;
        public NightJob? Job;
        /// <summary>Where the coach has him: "L4", "scratch".</summary>
        public string Spot = "";
        /// <summary>The men on his line, him included, or nobody.</summary>
        public List<Player> Line = new List<Player>();
        /// <summary>Everybody with the club, for their sweaters in the room: name, position and id.</summary>
        public List<(string Name, string Pos, string Id)> Mates = new List<(string, string, string)>();
        /// <summary>The line-up sheet: "L1" to "L4", "P1" to "P3" and "G", and who's on it. He's there under his own name, or not at all.</summary>
        public List<(string Slot, List<(string Id, string Name)> Men)> Sheet = new List<(string, List<(string, string)>)>();
        /// <summary>The season it is.</summary>
        public int Year;
        /// <summary>His team has won it this year, with him.</summary>
        public bool Champion;
        /// <summary>The men his age, the best first, with who has them: whose names were read out the summer his wasn't. Only at camp.</summary>
        public List<(string Name, string Team, double Pick)> Class = new List<(string, string, double)>();
        /// <summary>Today's game, if there is one, is in the playoffs.</summary>
        public bool PlayoffNight;
        /// <summary>Days to the trade deadline, or null when there's none ahead; and the last trades anywhere, the newest first.</summary>
        public double? ToDeadline;
        public List<string> Wire = new List<string>();
        /// <summary>Whom he has been with who was traded this season, and where to.</summary>
        public Dictionary<string, string> Gone = new Dictionary<string, string>();
        /// <summary>While he's on the farm: the team that sent him there, that league's table with the best first, and how the series he's in stands. (Team, Season and the rest are the farm's then.)</summary>
        public TeamInfo? Upstairs;
        public List<(TeamInfo Team, CareerAwayRow Row)> Table = new List<(TeamInfo, CareerAwayRow)>();
        public string Series = "";
        /// <summary>What stands between him and going back up.</summary>
        public string UpSays = "", UpHead = "", TableSays = "";
        /// <summary>He was traded today: for whom.</summary>
        public string? TradedFor;
        /// <summary>What the coach thinks of him, in his words.</summary>
        public string CoachSays = "";
        public string Coach = "";
        /// <summary>Whom he could follow tonight, and whom he could look after, if he has the skill for it.</summary>
        public List<Player>? Shadows, Wards;
        /// <summary>What he saw on film of tonight's goalie and defensemen.</summary>
        public List<string>? Film;
        public bool CanRest;
        /// <summary>What they say about him: where he shoots, and how the referees see him.</summary>
        public List<string> Book = new List<string>();
        /// <summary>What goalies make of each of the five spots, from 1: over 1 where they wait, under it where they don't.</summary>
        public List<double> Spots = new List<double>();
        /// <summary>Tonight's opponents with a keystone of their own, and what it is once he knows.</summary>
        public List<(Player Man, WebNode? Key)> Stars = new List<(Player, WebNode?)>();
        /// <summary>Each calling: how far he is from it, and whether it's his to answer. And points from big moments.</summary>
        public List<(Calling Kind, double At, double Of, string What, bool Called)> Callings = new List<(Calling, double, double, string, bool)>();
        public int CallingPoints;
        /// <summary>Whoever won't have him touched.</summary>
        public Player? Behind;
        /// <summary>What's waiting for an answer, when <see cref="Next"/> is "scene".</summary>
        public ScenePage? Scene;
        /// <summary>What he could write up in his stall, if there's room.</summary>
        public List<CareerWant> CouldWant = new List<CareerWant>();
        /// <summary>He could say that this season is his last, stop now, or become another kind of player: at what positions, and which.</summary>
        public bool CanTell, CanStop;
        public string[] Positions = Array.Empty<string>(), Types = Array.Empty<string>();
        /// <summary>What comes after: teams that would have him run them, what he could leave, and to whom.</summary>
        public List<GmChair> Chairs = new List<GmChair>();
        public List<Bequest> Leaves = new List<Bequest>();
        public List<Player> Kids = new List<Player>();
        /// <summary>It's over, and these are the teams it was spent with, the longest first: games, goals and assists.</summary>
        public List<(TeamInfo Team, double From, double To, double Gp, double G, double A)> Spent = new List<(TeamInfo, double, double, double, double, double)>();
        /// <summary>The man for his job, and those he's closest to and furthest from, with what they think of him.</summary>
        public Player? Rival;
        public List<(Player Man, double Regard)> People = new List<(Player, double)>();
        /// <summary>Everybody he could give an evening to.</summary>
        public List<Player> Room = new List<Player>();
        /// <summary>His five, wherever they play now: what each wants, as far as he has said, and what he could teach.</summary>
        public List<FriendTold> Friends = new List<FriendTold>();
        /// <summary>The player drafted next to him, and what each of them has scored in all.</summary>
        public Player? Beside;
        public double BesideHas, IHave;
        /// <summary>Who wears the C, and what the room is voting on: every man, which way he leans and what he'd listen to, if he knows him well enough to tell.</summary>
        public Player? Captain;
        public string? VoteOn;
        public List<(Player Man, double? Leans, string? Works, string? Said)> Voters = new List<(Player, double?, string?, string?)>();
        /// <summary>His body, part by part: how worn it is (0 to 100), and what it'll take off him this summer.</summary>
        public List<(string Name, double Worn, double Takes, string From)> Body = new List<(string, double, double, string)>();
        public CareerBusiness Business = null!;
        /// <summary>How far he has got with what his contract pays extra for.</summary>
        public double BonusAt;
        /// <summary>While he's talking about a contract: what he could do besides sign, and what's true of each deal that he can know.</summary>
        public bool CanFile, CanHoldOut;
        public List<OfferTold> Offers = new List<OfferTold>();
        public Dictionary<string, TeamInfo> Teams = new Dictionary<string, TeamInfo>();
    }

    /// <summary>One of his five, as he knows him.</summary>
    public sealed class FriendTold
    {
        public Player Man = null!;
        public double Regard;
        public string Team = "", Wants = "";
        public string? Teaches;
    }

    /// <summary>What he can know of an offer besides what's in it.</summary>
    public sealed class OfferTold
    {
        /// <summary>Where it stops, as it stands, if whoever speaks for him tells him.</summary>
        public double? UpTo;
        /// <summary>Which of the things he wants he couldn't have if he signed it, and which he would.</summary>
        public List<string> Against = new List<string>(), For = new List<string>();
        /// <summary>How they take being asked again: 0 for not at all, up to 4.</summary>
        public double Patience;
        /// <summary>Whom he could keep by leaving some of it.</summary>
        public Player? Friend;
    }

    /// <summary>A pro career, played in a league of its own.</summary>
    public sealed partial class LocalLeague
    {
        /// <summary>His screen. Everything in it is a copy.</summary>
        public Task<CareerPage> MyCareer() => Read(league => Elsewhere.Within(league, () => PageOf(league)));

        /// <summary>The draft he was in, as it was read out: everybody, if nobody ever got to him, or as far as him.</summary>
        private static List<(string Name, string Team, double Pick)> DraftDay(League league)
        {
            var me = Careers.Me(league);
            var (his, end) = (me.Draft?.Overall, me.Draft?.Overall - 1 ?? 224);
            var men = league.Players.Values().Where(p => p.Id != me.Id && !string.IsNullOrEmpty(p.TeamId) && league.Teams.Has(p.TeamId!) && (p.BirthYear == me.BirthYear || his != null && p.BirthYear < me.BirthYear && p.BirthYear > me.BirthYear - 4))
                .OrderByDescending(p => p.BirthYear).ThenByDescending(p => p.Hidden.Potential).ThenBy(p => p.Id, StringComparer.Ordinal)
                .Take((int)Math.Min(end, his == null ? 60 : 45)).ToList();
            var said = men.Select((p, i) => ($"{p.FirstName} {p.LastName}", league.Teams[p.TeamId!].City, men.Count == 1 ? 1 : 1 + Math.Round(i * (end - 1) / (men.Count - 1)))).ToList();
            if (his is double n && said.Count > 0) said.Add(($"{me.FirstName} {me.LastName}", league.Teams[me.Draft!.TeamId].City, n));
            return said;
        }

        private CareerPage PageOf(League league)
        {
            var c = Copy(league.Career ?? throw No("This league has no career in it"), (x, w) => x.Write(w), HockeyGM.Season.Career.Read);
            Player Him(Player p) => Copy(p, (x, w) => x.Write(w), HockeyGM.Season.Player.Read);
            var me = Him(Careers.Me(league));
            var team = league.Teams[c.TeamId];
            var (level, into, of) = Careers.LevelAt(c.Xp);
            SkaterSeasonStats? Stats(JsMap<SkaterSeasonStats> of) => of.TryGet(me.Id, out var x) ? Copy(x, (y, w) => y.Write(w), SkaterSeasonStats.Read) : null;
            var row = HockeyGM.Season.Standings.Of(league).Find(r => r.TeamId == team.Id);
            var page = new CareerPage
            {
                Me = me, Age = Ratings.Age(me, league.Season), Overall = Ratings.Overall(me), Career = c, Team = new TeamInfo(team), Label = c.Stage == "camp" ? "Training camp" : league.Offseason != null && c.Offers == null ? "The summer" : Calendar.Label(league, _clock()),
                Season = Stats(league.SkaterStats), Playoffs = Stats(league.PlayoffSkaterStats),
                Before = league.CareerStats != null && league.CareerStats.TryGet(me.Id, out var before) ? before.ToList() : new List<CareerLine>(), Record = row == null ? "" : $"{Js.Text(row.W)}-{Js.Text(row.L)}-{Js.Text(row.Otl)}",
                Level = level, Into = into, Of = of, Points = Careers.PointsLeft(c), Coach = team.Staff != null && team.Staff.TryGet("coach", out var coach) ? coach.Name : "The coach",
            };
            page.Mates = Farm.ActiveRoster(league, team).Where(p => p.Id != me.Id).Select(p => (p.LastName, p.Pos, p.Id)).ToList();
            foreach (var t in league.Teams.Values()) page.Teams[t.Id] = new TeamInfo(t);
            foreach (var g in c.Games) if (!page.Teams.ContainsKey(g.Opponent)) page.Teams[g.Opponent] = Elsewhere.Info(league, g.Opponent);
            if (c.Away != null) page.Teams[team.Id] = page.Team;
            if (c.Away is { } away)
            {
                page.Upstairs = new TeamInfo(league.Teams[Careers.Me(league).TeamId is { Length: > 0 } his && !Elsewhere.Is(his) ? his : away.From ?? away.Team]);
                page.UpHead = Elsewhere.Head(away, page.Upstairs.City);
                page.Label = Elsewhere.Label(away);
                if (!Elsewhere.Cup(away.Kind) && away.Run is { } run && run.Losses < 3) page.Series = $"{Js.Text(run.Wins)}-{Js.Text(run.Losses)}";
                (page.Season, page.Playoffs) = (Copy(away.Stats, (y, w) => y.Write(w), SkaterSeasonStats.Read), null);
                page.UpSays = Elsewhere.Says(league);
                page.TableSays = Elsewhere.Through(away.Kind);
                page.Table = Elsewhere.Table(away).Select(x => (Elsewhere.Info(league, $"{away.Kind}:{x.Team}"), x.Row)).ToList();
                if (away.Table.TryGet(away.Team, out var won)) page.Record = $"{Js.Text(won.W)}-{Js.Text(won.L)}-{Js.Text(won.Otl)}";
            }
            page.Year = (int)league.Season;
            page.Champion = c.Away == null && league.Playoffs?.Champion == team.Id && me.TeamId == team.Id;
            if (c.Stage == "camp") page.Class = DraftDay(league);
            page.PlayoffNight = c.Stage != "camp" && !string.IsNullOrEmpty(Careers.Today(league)?.SeriesId);
            page.ToDeadline = Trades.DaysToDeadline(league);
            foreach (var x in Enumerable.Reverse(league.Transactions))
            {
                if (x.Season != league.Season) break;
                if (x.Type != "trade") continue;
                if (league.Day - x.Day <= 3 && !page.Wire.Contains(x.Note) && page.Wire.Count < 12) page.Wire.Add(x.Note);
                foreach (var id in x.PlayerIds ?? new List<string>())
                    if (!page.Gone.ContainsKey(id) && league.Players.TryGet(id, out var gone) && gone.TeamId is { Length: > 0 } now && now != team.Id) page.Gone[id] = now;
                if (page.TradedFor == null && league.Day - x.Day <= 1 && x.PlayerIds?.Contains(me.Id) == true) page.TradedFor = x.PlayerIds.Where(id => id != me.Id).Select(id => league.Players.TryGet(id, out var other) ? other.LastName : null).FirstOrDefault(n => n != null);
            }
            if (page.Mates.Count > 0 && c.Stage != "camp")
            {
                try
                {
                    var coachs = Rosters.CoachLines(league, team);
                    (string, string) On(string id) => (id, league.Players[id].LastName);
                    for (var i = 0; i < coachs.Forwards.Count; i++) page.Sheet.Add(($"L{i + 1}", coachs.Forwards[i].Where(league.Players.Has).Select(On).ToList()));
                    for (var i = 0; i < coachs.Defense.Count; i++) page.Sheet.Add(($"P{i + 1}", coachs.Defense[i].Where(league.Players.Has).Select(On).ToList()));
                }
                catch (NotEnoughPlayers)
                {
                    // (In the summer, or with half of them hurt, there are no lines to put up.)
                }
            }
            page.CoachSays = c.Trust >= 85 ? "You're the first name I write down." : c.Trust >= 70 ? "I don't have to look when you're out there." : c.Trust >= 55 ? "You've earned your shifts." : c.Trust >= 40 ? "Some nights I see it. Show me it's not some nights."
                : c.Trust >= 20 ? "I'm not sure of you yet." : "Give me one reason.";
            page.Spot = c.Stage == "camp" || team.Id == me.TeamId ? Careers.Spot(league, team) : "";
            var game = c.Stage == "camp" ? Careers.CampGame(league) : Careers.Today(league);
            if (c.Life is { } life)
            {
                var room = Farm.NhlRoster(league, team).Where(p => p.Id != me.Id && !Elsewhere.Extra(p.Id)).ToList();
                page.Rival = life.Rival is { } r && league.Players.TryGet(r, out var rival) ? Him(rival) : null;
                page.People = room.Where(p => Math.Abs(Life.Regard(life, p.Id)) >= 5).OrderByDescending(p => Math.Abs(Life.Regard(life, p.Id))).Take(5).OrderByDescending(p => Life.Regard(life, p.Id)).Select(p => (Him(p), Life.Regard(life, p.Id))).ToList();
                page.Room = room.OrderByDescending(p => Life.Regard(life, p.Id)).ThenBy(p => p.LastName, StringComparer.Ordinal).Select(Him).ToList();
                foreach (var f in life.Friends ?? new List<CareerFriend>())
                    if (league.Players.TryGet(f.Id, out var man))
                        page.Friends.Add(new FriendTold
                        {
                            Man = Him(man), Regard = Life.Regard(life, f.Id), Team = man.TeamId == null ? "No team" : league.Teams[man.TeamId].City, Wants = f.Step == 0 ? "" : People.Wants[f.Want] + (f.End == "well" ? ". He got it" : f.End == "badly" ? ". He didn't get it" : ""),
                            Teaches = People.CanLearn(life) && life.Facts.Or("taught:" + f.Id, 0) == 0 ? People.Teaches(league, man)?.Name : null,
                        });
                if (life.Beside is { } b && league.Players.TryGet(b, out var beside)) (page.Beside, page.BesideHas, page.IHave) = (Him(beside), People.Points(league, b), People.Points(league, me.Id));
                page.Captain = life.Captain != null && league.Players.TryGet(life.Captain, out var captain) ? Him(captain) : null;
                if (life.Vote is { } vote)
                {
                    page.VoteOn = vote.About == "coach" ? $"Whether to go upstairs about {Life.Coach(team)}" : $"Whether {(vote.Who == me.Id ? "you" : league.Players[vote.Who!].LastName)} should have the C";
                    page.Voters = vote.Lean.Keys().Where(league.Players.Has).Select(id => (Man: league.Players[id], Knows: Votes.Knows(life, id), Id: id)).OrderByDescending(x => Life.Regard(life, x.Id)).ThenBy(x => x.Id, StringComparer.Ordinal)
                        .Select(x => (Him(x.Man), x.Knows ? vote.Lean[x.Id] : (double?)null, x.Knows ? Votes.Works(x.Man) : null, vote.Talked.Has(x.Id) ? vote.Talked[x.Id] : null)).ToList();
                }
                page.Scene = Scenes.Page(league);
                if (page.Scene?.With is { } with) page.Scene.With = Him(with);
            }
            page.Book = HockeyGM.Season.Callings.Told(c);
            page.Spots = HockeyGM.Season.Callings.Book(c).ToList();
            page.CallingPoints = HockeyGM.Season.Callings.Points(c);
            if (c.Life != null)
                foreach (var k in HockeyGM.Season.Callings.Kinds)
                {
                    var (at, need, what) = HockeyGM.Season.Callings.Toward(league, k.Id);
                    page.Callings.Add((k, Math.Min(at, need), need, what, c.Called?.Contains(k.Id) == true));
                }
            page.Behind = HockeyGM.Season.Callings.Behind(league) is { } behind ? Him(league.Players[behind]) : null;
            page.Business = Copy(Talks.Of(league), (x, w) => x.Write(w), CareerBusiness.Read);
            page.BonusAt = page.Business.Bonus == null ? 0 : Talks.Count(league, page.Business.Bonus);
            foreach (var x in Body.Parts) page.Body.Add((x.Name, Body.Of(c, x.Id), Body.Takes(league, x.Id), x.From));
            if (page.Business.Talks is { } talks)
            {
                page.CanFile = talks.Stage == "restricted" && talks.Filed != true && RestrictedFreeAgents.CanArbitrate(league, Careers.Me(league));
                page.CanHoldOut = Talks.CanHoldOut(league);
                foreach (var o in c.Offers ?? new List<CareerOffer>()) if (o.Kind == "abroad") page.Teams[o.TeamId] = Elsewhere.Info(league, o.TeamId);
                foreach (var o in c.Offers ?? new List<CareerOffer>())
                    page.Offers.Add(new OfferTold { UpTo = Talks.Agent(c).Id == "friend" ? Talks.Limit(o) : null, Patience = o.Patience ?? 0, Against = Wants.Against(league, o.TeamId), For = Wants.For(league, o.TeamId), Friend = o.Friend != null && league.Players.TryGet(o.Friend, out var friend) ? Him(friend) : null });
            }
            page.CouldWant = Wants.Could(league);
            (page.CanTell, page.CanStop) = (Ending.CanTell(league), Ending.CanStop(league));
            if (Becoming.Can(league))
            {
                // (What he is already isn't something to become, unless he changes position with it.)
                (page.Positions, page.Types) = Becoming.Choices(me);
                page.Types = page.Types.Where(t => t != me.Archetype).ToArray();
            }
            if (c.Ended != null)
            {
                (page.Next, page.NextText) = ("over", "It's over");
                var lines = page.Before.Where(l => l.Skater is { Gp: > 0 } && l.TeamId != null && league.Teams.Has(l.TeamId)).ToList();
                page.Spent = lines.GroupBy(l => l.TeamId!).Select(t => (new TeamInfo(league.Teams[t.Key]), t.Min(l => l.Season), t.Max(l => l.Season), t.Sum(l => l.Skater!.Gp), t.Sum(l => l.Skater!.G), t.Sum(l => l.Skater!.A)))
                    .OrderByDescending(t => t.Item4).ThenBy(t => t.Item2).ToList();
                (page.Chairs, page.Leaves, page.Kids) = (Succession.Chairs(league), Succession.Leaves(league), Succession.Kids(league).Select(Him).ToList());
                return page;
            }
            if (page.Scene != null) (page.Next, page.NextText) = ("scene", page.Scene.Title);
            else if (c.Offers != null) (page.Next, page.NextText) = ("offers", "Your contract is up");
            else if (league.Phase == "offseason") (page.Next, page.NextText) = league.Offseason == null ? ("review", "The season is over") : ("on", "On to camp");
            else if (game != null && (c.Stage == "camp" || Careers.Dresses(league)))
            {
                page.Next = c.Stage == "camp" ? "camp" : "game";
                page.Home = game.Home == team.Id;
                page.Opponent = page.Teams[page.Home ? game.Away : game.Home];
                page.NextText = c.Stage == "camp" ? $"Camp game {Js.Text(c.CampGames + 1)} of {Careers.CampGames}" : page.Home ? $"{page.Opponent.City} at home" : $"At {page.Opponent.City}";
                page.Job = CoachBook.Job(league, game);
                if (Careers.Has(c, "The Shadow")) page.Shadows = Careers.CouldChoose(league, true).Select(Him).ToList();
                if (Careers.Has(c, "Nobody Touches Him")) page.Wards = Careers.CouldChoose(league, false).Select(Him).ToList();
                if (Careers.Has(c, "Film Room")) page.Film = Careers.Film(league);
                page.Stars = PlayedGames.Dressed(league.Teams[page.Opponent.Id]).Select(id => league.Players[id]).Where(p => HockeyGM.Season.Callings.Star(p) != null).OrderByDescending(Ratings.Overall).ThenBy(p => p.Id, StringComparer.Ordinal)
                    .Select(p => (Him(p), HockeyGM.Season.Callings.Knows(league, p) ? HockeyGM.Season.Callings.Star(p) : null)).ToList();
                page.CanRest = c.Stage != "camp" && c.Away == null && league.Phase == "regular-season" && Careers.Has(c, "Save It for Spring");
                var lines = Rosters.CoachLines(league, team); // (somebody called up tonight could still change it)
                var line = lines.Forwards.Concat(lines.Defense).FirstOrDefault(u => u.Contains(me.Id));
                if (line != null) page.Line = line.Select(id => Him(league.Players[id])).ToList();
            }
            else page.NextText = me.Injury?.Type == "Not signed" ? $"You've missed camp: about {Js.Text(me.Injury.DaysLeft)} days until you play" : me.Injury != null ? $"Hurt: about {Js.Text(me.Injury.DaysLeft)} more days" : page.Spot == "scratch" ? "You're not in the lineup" : "On to the next game";
            return page;
        }

        private static T Copy<T>(T x, Action<T, JsWriter> write, Func<JsReader, T> read)
        {
            var w = new JsWriter();
            write(x, w);
            return read(new JsReader(w.ToString()));
        }

        /// <summary>The setup of his next game, for the match.</summary>
        public Task<string> CareerGame() => Read(league => PlayedGames.Career(Another(league), Elsewhere.Within(league, () => NextCareerGame(league))));

        /// <summary>
        /// His team at home to anybody at all, for a scene that's acted out and not played: everybody in his own sweater, and nothing about it
        /// that could go into the league.
        /// </summary>
        public Task<string> CareerScene(string? team = null) => Read(league => PlayedGames.Scene(Another(league), team));

        /// <summary>Who the coach has him out against tonight, if anybody.</summary>
        public Task<string?> CareerMark() => Read(league => Elsewhere.Within(league, () => CoachBook.Job(league, NextCareerGame(league)).Against));

        private static ScheduledGame NextCareerGame(League league)
        {
            var c = league.Career ?? throw No("This league has no career in it");
            if (c.Stage == "camp") return Careers.CampGame(league);
            var g = Careers.Today(league) ?? throw No("There's no game to play today");
            if (!Careers.Dresses(league)) throw No("You're not in the lineup");
            if (PlayedGames.Kept(league, g.Id)?.Result.Played != null) throw No("This game has already been played");
            return g;
        }

        /// <summary>His game is over: it counts, he learns from it, and the league gets to his next.</summary>
        /// <param name="watched">What the match's watcher wrote.</param>
        public async Task<AdvanceProgress?> BookCareerGame(string result, string watched)
        {
            var camp = await Change(league =>
            {
                var g = Elsewhere.Within(league, () => NextCareerGame(league));
                var c = league.Career!;
                if (c.Away != null)
                {
                    var there = PlayedGames.Camp(league, g, result, c.PlayerId);
                    Elsewhere.Over(league, g, there.Home, there.Away, there.Overtime, there.Shootout, there.Line, watched, "played");
                    return Careers.Waits(league); // (two games the league got to at once)
                }
                if (c.Stage == "camp")
                {
                    var r = PlayedGames.Camp(league, g, result, c.PlayerId);
                    Careers.AfterCamp(league, g, r.Home, r.Away, r.Overtime, r.Shootout, r.Line, watched);
                    return true;
                }
                PlayedGames.Book(league, Another(league), league.Teams[c.TeamId], result, Me);
                c.Watched = watched;
                return false;
            }).ConfigureAwait(false);
            return camp ? null : await CareerDays(1).ConfigureAwait(false);
        }

        /// <summary>Let his next game be simmed, or time pass until there's something for him to do.</summary>
        /// <param name="games">More than one: sim this many of his. Anything else that needs him still stops it.</param>
        public async Task<AdvanceProgress?> CareerOn(int games = 1)
        {
            if (await Read(league => league.Career?.Ended != null).ConfigureAwait(false)) throw No("It's over");
            if (await Read(league => league.Career?.Away != null && league.Phase != "offseason").ConfigureAwait(false)) return await On(games).ConfigureAwait(false);
            var camp = await Change(league =>
            {
                var c = league.Career ?? throw No("This league has no career in it");
                if (c.Offers != null) throw No("Choose a contract first");
                if (c.Life?.Scene != null) throw No("Somebody's waiting for an answer");
                if (c.Stage != "camp") return false;
                var g = Careers.CampGame(league);
                var copy = Another(league);
                Rosters.PrepareForGame(copy, copy.Teams[g.Home]);
                Rosters.PrepareForGame(copy, copy.Teams[g.Away]);
                var r = GameSim.Play(copy, copy.Teams[g.Home], copy.Teams[g.Away], GameDay.Seed(copy, g.Id), false, false, false);
                Careers.AfterCamp(league, g, r.HomeScore, r.AwayScore, r.Overtime, r.Shootout, r.Box!.Skaters.TryGet(c.PlayerId, out var line) ? line : null, null);
                return true;
            }).ConfigureAwait(false);
            return camp ? null : await CareerDays(games).ConfigureAwait(false);
        }

        /// <summary>The same in another league: his game is simmed first, and then the day goes by.</summary>
        private async Task<AdvanceProgress?> On(int games)
        {
            await Read(league =>
            {
                if (league.Career!.Offers != null) throw No("Choose a contract first");
                return league.Career.Life?.Scene != null ? throw No("Somebody's waiting for an answer") : true;
            }).ConfigureAwait(false);
            AdvanceProgress? days = null;
            while (true)
            {
                if (await Change(league => Elsewhere.Sim(league, () => Another(league))).ConfigureAwait(false)) games--;
                if (!await Read(Careers.Waits).ConfigureAwait(false)) days = await CareerDays(1).ConfigureAwait(false);
                if (games <= 0 || await Read(league => league.Career!.Away == null || league.Career.Offers != null || league.Career.Life?.Scene != null || league.Phase == "offseason" || !Careers.Waits(league)).ConfigureAwait(false)) return days;
            }
        }

        private Task<AdvanceProgress> CareerDays(int games) =>
            Advance(AdvanceTarget.For(1), league => Careers.Waits(league) && (Careers.Today(league) == null || league.Career!.Offers != null || league.Career.Life?.Scene != null || --games <= 0));

        /// <summary>Answer what's waiting. What came of it comes back.</summary>
        public Task<CareerChoice> AnswerScene(int answer) => Change(league =>
        {
            if (league.Career == null) throw No("This league has no career in it");
            return Elsewhere.Within(league, () => Scenes.Answer(league, answer).Copy());
        });

        /// <summary>Put something he wants up in his stall, or take it down.</summary>
        public Task WriteDown(string want) => Change(league => Elsewhere.Within(league, () => Wants.Write(league, want)));
        public Task TakeDown(string want) => Change(league => Wants.Drop(league, want));
        /// <summary>What he did before the last good night, before every game from now on; or none of it any more.</summary>
        public Task AddToRoutine() => Change(Routines.Add);
        public Task ForgetRoutine() => Change(Routines.Forget);

        /// <summary>This season is his last, and everybody may know it.</summary>
        public Task TellThem() => Change(league => Ending.Tell(league));

        /// <summary>He stops, now that the season is over.</summary>
        public async Task<AdvanceProgress?> StopPlaying()
        {
            await Change(league => Ending.Stop(league)).ConfigureAwait(false);
            // (Until the season's in the books it isn't over.)
            return await Read(league => league.Career!.Ended == null).ConfigureAwait(false) ? await CareerDays(1).ConfigureAwait(false) : null;
        }

        /// <summary>In the summer: another position, or another kind of player, with all his points back.</summary>
        public Task BecomeSomebodyElse(string pos, string type) => Change(league => Becoming.Become(league, pos, type));

        /// <summary>One call before he answers: a friend's id, "father", "home" or "agent".</summary>
        public Task RingFirst(string who) => Change(league => Elsewhere.Within(league, () => Scenes.Ring(league, who, () => Another(league))));

        /// <summary>Talk to one of the men who'll vote: see <see cref="Votes.Ways"/>.</summary>
        public Task TalkRound(string who, string way) => Change(league => Votes.Talk(league, who, way));

        /// <summary>What his evenings go to: see <see cref="Life.Plans"/>.</summary>
        public Task PlanEvenings(string plan, string? who = null) => Change(league =>
        {
            if (league.Career == null) throw No("This league has no career in it");
            Elsewhere.Within(league, () => Life.Plan(league, plan, who));
        });

        /// <summary>The man he follows tonight, or the one he looks after.</summary>
        public Task Choose(bool shadow, string player) => Change(league => Elsewhere.Within(league, () =>
        {
            if (Careers.CouldChoose(league, shadow).All(p => p.Id != player)) throw No("He isn't playing");
            if (shadow) league.Career!.Shadow = player;
            else league.Career!.Ward = player;
        }));

        /// <summary>Put one of his marks in a socket, for one skill if it's that kind, or take it out.</summary>
        public Task SetMark(int mark, string? socket, string? skill = null) => Change(league => Marks.Set(league, mark, socket, skill));

        /// <summary>His calling: answer one, learn one of its three, make a move of his own, teach somebody.</summary>
        public Task AnswerCalling(string id) => Change(league => HockeyGM.Season.Callings.Answer(league, id));
        public Task LearnCalling(string skill) => Change(league => HockeyGM.Season.Callings.Learn(league, skill));
        public Task SignMove(int first, int second, string name) => Change(league => HockeyGM.Season.Callings.Sign(league, first, second, name));
        public Task TeachMate(string who, string skill) => Change(league => HockeyGM.Season.Callings.Teach(league, who, skill));

        public Task TakeSkill(string id, double? spot = null) => Change(league => { Careers.Take(league, id, spot); });
        public Task GiveSkillBack(string id) => Change(league => Careers.GiveBack(league, id));
        public async Task AcceptOffer(int offer)
        {
            // (If somebody else wanted him, the day is kept: it's played the other way when it's all over. Only the biggest of them.)
            var fork = await Read(league => OtherLife.Fork(league, offer) is { } f && f.Worth > KeptWorth() ? (f.Offer, f.Worth, Then: LeagueFile.ToJson(league)) : default).ConfigureAwait(false);
            await Change(league => Careers.Accept(league, offer)).ConfigureAwait(false);
            if (fork.Then == null) return;
            try
            {
                await Task.Run(() =>
                {
                    File.WriteAllBytes(OtherFile, LeagueFile.Pack(fork.Then));
                    File.WriteAllText(OtherFile + ".txt", $"{fork.Offer} {fork.Worth.ToString(CultureInfo.InvariantCulture)}");
                }).ConfigureAwait(false);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // (There's one thing less to wonder about. Nothing in the league depends on it.)
            }
        }

        private string OtherFile => Path.Combine(Folder, "other-life.gz");

        private (int Offer, double Worth) Kept()
        {
            try
            {
                var words = File.Exists(OtherFile) && File.Exists(OtherFile + ".txt") ? File.ReadAllText(OtherFile + ".txt").Split(' ') : Array.Empty<string>();
                return words.Length == 2 && int.TryParse(words[0], out var at) && double.TryParse(words[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var worth) ? (at, worth) : (-1, 0);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return (-1, 0);
            }
        }

        private double KeptWorth() => Kept().Worth;

        /// <summary>There's another life to look at, now that this one's over.</summary>
        public bool HasOther => Kept().Offer >= 0;

        /// <summary>Play the other one out, which takes a few seconds for every year of it, and keep what came of it.</summary>
        public async Task SeeOther(Func<double, bool>? on = null)
        {
            var (offer, _) = Kept();
            if (offer < 0 || await Read(league => league.Career?.Ended?.Other != null).ConfigureAwait(false)) return;
            var now = await Read(league => league.Career?.Ended != null ? Another(league) : throw No("It isn't over yet")).ConfigureAwait(false);
            var other = await Task.Run(() => OtherLife.Play(LeagueFile.Load(File.ReadAllBytes(OtherFile)), offer, now, _clock(), on)).ConfigureAwait(false);
            if (other != null) await Change(league => { league.Career!.Ended!.Other = other; }).ConfigureAwait(false);
        }

        // ---- What comes after ----

        /// <summary>A copy of this league with him managing a team in it, for <see cref="SaveFolder.Found"/>.</summary>
        public async Task<League> TakeChair(string teamId)
        {
            var copy = await Read(Another).ConfigureAwait(false);
            return await Task.Run(() => Succession.Sit(copy, teamId, Me)).ConfigureAwait(false);
        }

        /// <summary>A copy of this league at its next opening night, with somebody else to play.</summary>
        public async Task<League> NextOne(NewCareer o, string leave, string? kid)
        {
            var copy = await Read(Another).ConfigureAwait(false);
            return await Task.Run(() => Succession.Next(copy, o, leave, kid, _clock())).ConfigureAwait(false);
        }
        /// <summary>Push on an offer: see <see cref="Talks.Ask"/>.</summary>
        public Task AskFor(int offer, string what) => Change(league => Talks.Ask(league, offer, what));
        /// <summary>Let somebody outside decide what he's worth.</summary>
        public Task FileForArbitration() => Change(Talks.File);
        /// <summary>Stay at home when camp opens.</summary>
        public Task HoldOut() => Change(Talks.HoldOut);
        /// <summary>Sign nothing today.</summary>
        public async Task<AdvanceProgress> SleepOnIt()
        {
            if (!await Read(league => league.Career?.Business?.Talks != null && league.Career.Life?.Scene == null).ConfigureAwait(false)) throw No("There's nothing to sleep on");
            return await CareerDays(1).ConfigureAwait(false);
        }
        /// <summary>Save It for Spring: ask the coach to sit him tonight. It costs a little of what he thinks of him.</summary>
        public Task RestTonight() => Change(league =>
        {
            var c = league.Career ?? throw No("This league has no career in it");
            if (!Careers.Has(c, "Save It for Spring")) throw No("The coach doesn't do that");
            c.Resting = true;
            c.Trust = Math.Max(0, c.Trust - 1.5);
        });
        /// <summary>How his games are played from now on.</summary>
        public Task CareerGames(string level, double minutes) => Change(league =>
        {
            var c = league.Career ?? throw No("This league has no career in it");
            if (!RulesPage.Levels.Contains(level)) throw No("No such level");
            (c.Level, c.Minutes) = (level, Math.Max(2, Math.Min(20, minutes)));
        });
    }
}
