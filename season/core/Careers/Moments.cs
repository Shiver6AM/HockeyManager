using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace HockeyGM.Season
{
    /// <summary>Something worth stopping for (docs/pro-career-plan.md, "Cinematics"): what it is, and what's written on it.</summary>
    public sealed class Moment
    {
        /// <summary>Without people: "sheet", "paper", "stall", "tv", "phone", "letter". On the ice or by it: "sweater", "bus", "net", "lights", "cup", "skate", "banner", "talk", "office".</summary>
        public string Kind = "";
        /// <summary>The most telling goes first; from <see cref="Moments.Once"/> it doesn't wait its turn.</summary>
        public double Weight;
        public string Title = "", Text = "";
        /// <summary>The team it's about, and the other one.</summary>
        public string? Team, Other;
        /// <summary>Whose it is: a teammate's name and number, or the letter.</summary>
        public string Name = "";
        /// <summary>The line-up sheet: where he was and where he is, as <see cref="CareerPage.Sheet"/> has them.</summary>
        public string From = "", To = "";
        /// <summary>Who he's talking with, and what's said before it's his turn: whether it's the other man who says it, and what.</summary>
        public string? With;
        public List<(bool His, string Text)> Said = new List<(bool, string)>();
        /// <summary>What it's kept as, so that it comes once.</summary>
        public string? Key;
    }

    /// <summary>
    /// What he has seen so far. It's kept beside the save and not in it: nothing in the league depends on it, and without it a scene comes
    /// twice at worst.
    /// </summary>
    public sealed class MomentsSeen
    {
        public string Team = "", Line = "";
        /// <summary>His days as a pro when there was last one, and what he had then.</summary>
        public double Day = -100;
        public HashSet<string> Keys = new HashSet<string>();
        /// <summary>Who was in the room, by id, and their names.</summary>
        public Dictionary<string, string> Mates = new Dictionary<string, string>();

        public string Write()
        {
            static string Safe(string s) => s.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');
            var lines = new List<string> { $"at\t{Safe(Team)}\t{Safe(Line)}\t{Day.ToString(CultureInfo.InvariantCulture)}" };
            lines.AddRange(Keys.OrderBy(k => k, StringComparer.Ordinal).Select(k => $"seen\t{Safe(k)}"));
            lines.AddRange(Mates.OrderBy(m => m.Key, StringComparer.Ordinal).Select(m => $"mate\t{Safe(m.Key)}\t{Safe(m.Value)}"));
            return string.Join("\n", lines) + "\n";
        }

        /// <summary>What can't be read is left out.</summary>
        public static MomentsSeen Read(string text)
        {
            var s = new MomentsSeen();
            foreach (var line in text.Split('\n'))
            {
                var p = line.TrimEnd('\r').Split('\t');
                if (p[0] == "at" && p.Length == 4 && double.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var day)) (s.Team, s.Line, s.Day) = (p[1], p[2], day);
                else if (p[0] == "seen" && p.Length == 2) s.Keys.Add(p[1]);
                else if (p[0] == "mate" && p.Length == 3) s.Mates[p[1]] = p[2];
            }
            return s;
        }
    }

    /// <summary>
    /// When there's a scene and which: worked out from his page and from what he has seen, and never changing anything. The small ones keep
    /// their distance, so there isn't one a week; what happens once in a career comes when it happens.
    /// </summary>
    public static class Moments
    {
        public const double Once = 100;
        /// <summary>Days between two small ones.</summary>
        public const double Apart = 12;

        /// <summary>How good a spot is: more is better.</summary>
        internal static int Rank(string line) => line.Length == 2 && (line[0] == 'L' || line[0] == 'P') && char.IsDigit(line[1]) ? (line[0] == 'L' ? 5 : 4) - (line[1] - '0') : line == "scratch" ? 0 : -1;

        /// <summary>What there is to see now, or null. Taking it is up to <see cref="Take"/>.</summary>
        public static Moment? Next(CareerPage d, MomentsSeen seen)
        {
            var all = All(d, seen).Where(m => m.Key == null || !seen.Keys.Contains(m.Key)).ToList();
            var lived = d.Career.Life?.Day ?? 0;
            return all.Where(m => m.Weight >= Once || lived - seen.Day >= Apart || lived < seen.Day).OrderByDescending(m => m.Weight).FirstOrDefault();
        }

        /// <summary>He has seen it. With none, only how things are now is noted.</summary>
        public static void Take(CareerPage d, MomentsSeen seen, Moment? m)
        {
            if (m != null)
            {
                if (m.Key != null) seen.Keys.Add(m.Key);
                if (m.Weight < Once) seen.Day = d.Career.Life?.Day ?? 0;
            }
            seen.Team = d.Team.Id;
            // (A sheet that had to wait is still news: he only knows where he plays once he's seen it, or once it's what it was.)
            if (d.Spot != "" && (m?.Kind == "sheet" || seen.Line == "" || Rank(d.Spot) == Rank(seen.Line) || d.Me.Injury != null)) seen.Line = d.Spot;
            seen.Mates = d.Mates.Where(x => x.Id != "").GroupBy(x => x.Id).ToDictionary(g => g.Key, g => g.First().Name);
        }

        /// <summary>
        /// He's about to play tonight's game: does he walk out to it first? Only when the night counts: the first one, the first of a playoffs,
        /// and the first for another team. Asking takes it.
        /// </summary>
        public static Moment? Walk(CareerPage d, MomentsSeen seen)
        {
            var c = d.Career;
            if (c.Stage == "camp" || d.Upstairs != null) return null; // (nobody films the farm)
            var (city, team, spring) = (d.Team.City, $"walk:team:{c.TeamId}", $"walk:playoffs:{d.Year}");
            // (A career from before there were any has played its first already.)
            var played = c.Games.Any(g => g.How is "played" or "simmed" && !Elsewhere.Is(g.Opponent));
            var elsewhere = seen.Keys.Any(k => k.StartsWith("walk:team:", StringComparison.Ordinal) && k != team);
            var fresh = seen.Keys.Add(team) && elsewhere;
            var first = seen.Keys.Add("walk:first") && !played;
            var playoffs = d.PlayoffNight && seen.Keys.Add(spring);
            Moment Out(string title, string text) => new Moment { Kind = "walk", Weight = 200, Team = c.TeamId, Title = title, Text = text };
            if (first) return Out("The first one", $"Number {Js.Text(d.Number)} goes out last. It has always been done that way.");
            if (playoffs) return Out("The playoffs", "It's the same tunnel. Nobody is talking in it.");
            return fresh ? Out(city, "Thirty steps, and nobody in front of you that you've known for longer than a week.") : null;
        }

        /// <summary>One he has seen already, to look at once more.</summary>
        public static Moment? Again(CareerPage d, string kind) => All(d, new MomentsSeen()).FirstOrDefault(m => m.Kind == kind);

        /// <summary>The talks that are had sitting down, in the room, by two men in their gear: only those are filmed.</summary>
        internal static readonly HashSet<string> Seated = new HashSet<string> { "n-nose", "i-voice", "i-truth", "read-1", "baby-1", "heir", "beside-here", "two-friends", "who-told", "eve", "vote-coach", "new-room" };

        /// <summary>And the ones in the coach's office, with the coach talking first.</summary>
        internal static readonly HashSet<string> Desk = new HashSet<string> { "sat", "shadow", "split", "new-coach", "your-word", "heir-now", "cloth", "after-2" };

        /// <summary>Somebody in the next stall has something to say to him. The page with his answers comes after it.</summary>
        private static Moment? Talk(CareerPage d)
        {
            if (d.Scene is not { Rang: null } s || d.Career.Away != null || d.Career.Stage == "camp" || d.Me.TeamId != d.Team.Id) return null;
            Moment Film(string kind, string who) => new Moment { Kind = kind, Weight = 90, Key = $"talk:{s.Id}", Team = d.Team.Id, Name = who, Title = who, Text = s.Where, Said = s.Lines.Select(l => (l.Who != null, l.Text)).ToList() };
            if (Desk.Contains(s.Id))
            {
                var coach = d.Coach.Split(' ').Last();
                return d.Me.Injury == null && s.Lines.Find(l => l.Who != null).Who == coach ? Film("office", coach) : null;
            }
            if (s.With is not { } with || !Seated.Contains(s.Id)) return null;
            if (with.Injury != null || d.Me.Injury != null || with.Pos == "G" || with.TeamId != d.Me.TeamId || s.Lines.Find(l => l.Who != null).Who != with.LastName) return null;
            var m = Film("talk", with.LastName);
            m.With = with.Id;
            return m;
        }

        private static IEnumerable<Moment> All(CareerPage d, MomentsSeen seen)
        {
            var c = d.Career;
            var (city, name) = (d.Team.City, d.Me.LastName);
            var last = c.Games.Count > 0 ? c.Games[c.Games.Count - 1] : null;
            var life = c.Life;
            var camp = c.Stage == "camp";
            var at = d.Team.Id;
            var season = d.Year;
            string City(string? id) => id != null && d.Teams.TryGetValue(id, out var t) ? t.City : "";

            // ---- When it's over, there's this and nothing else ----
            if (c.Ended is { } end)
            {
                var there = City(end.TeamId);
                yield return new Moment
                {
                    Kind = "skate", Weight = 320, Key = "last-skate", Team = end.TeamId, Title = "The last one",
                    Text = end.How == "chosen" ? "The man with the keys said ten minutes. He's gone to have his lunch." : end.How == "head" ? "Nobody said you couldn't skate. You just can't be hit." : "They forgot to ask for your pass back.",
                };
                yield return new Moment
                {
                    Kind = "paper", Weight = 310, Key = "over", Team = end.TeamId, Name = life?.Names.Or("press", "") ?? "",
                    Title = (life == null ? 0 : Life.Regard(life, "press")) switch { >= 15 => $"Thank you, {name}", <= -15 => $"{name} goes, and takes his opinions with him", _ => $"{name} is done" },
                    Text = $"{Js.Text(end.Gp)} games, {Js.Text(end.G)} goals and {Js.Text(end.A)} assists. {(end.Cups > 0 ? $"He won it {(end.Cups == 1 ? "once" : end.Cups == 2 ? "twice" : $"{Js.Text(end.Cups)} times")}." : "He never won it.")} The last of it was in {there}.",
                };
                if (end.Raised != null)
                    yield return new Moment
                    {
                        Kind = "banner", Weight = 300, Key = "banner", Team = end.Raised, Title = $"Number {Js.Text(d.Number)}", Name = $"{Years(end, c, d)}",
                        Text = $"Nobody in {City(end.Raised)} will ever wear it again. It takes nineteen seconds to get up there.",
                    };
                yield break;
            }

            // ---- Somewhere to hang it ----
            if (camp && c.CampGames == 0 && d.Class.Count > 0)
                yield return new Moment { Kind = "draft", Weight = 145, Key = "draft-day", Team = at, Title = c.Way == "top" ? "The end of June" : c.Way == "late" ? "Last summer" : "Two summers ago", Text = c.Way == "top" ? "A borrowed jacket. Your mother holding on to your sleeve, and not knowing that she was." : c.Way == "late" ? "By round four they'd started stacking the chairs. You were outside, looking at the bus times." : "Seven rounds. Your mother had bought a cake, and nobody knew what to write on it." };
            if (camp && c.CampGames == 0)
                yield return new Moment { Kind = "sweater", Weight = 140, Key = "first-room", Team = at, Title = "The stall by the door", Text = c.Games.Count > 0 ? "They've moved it one along. It took a year." : c.Way == "top" ? "They've cleared the one next to it, for the cameras." : $"{d.Mates.Count + 1} names at camp, and yours is the last one on the list. Somebody hung it up anyway." };
            else if (c.Away is { } gone && Elsewhere.Cup(gone.Kind))
            {
                if (seen.Team != at)
                    yield return new Moment { Kind = "sweater", Weight = 150, Team = at, Title = city, Text = gone.Kind == "juniors" ? "You've drawn this one on every schoolbook you ever had. It's heavier than you drew it." : "Everybody in the room is trying not to touch it too often." };
            }
            else if (Elsewhere.Is(seen.Team) && Elsewhere.Cup(seen.Team.Substring(0, seen.Team.IndexOf(':')))) { } // (he went home from there, and there was nobody to see it)
            else if (d.Upstairs is { } up && seen.Team == up.Id && c.Away?.Kind != "europe")
                yield return new Moment { Kind = "bus", Weight = 150, Team = at, Other = up.Id, Title = city, Text = c.Away?.Kind == "junior" ? $"The same road, the same driver, the same seat. {up.City} have a picture of you in a sweater that you've worn four times." : $"You had a flight to {up.City}, once. This is the other way of getting about. There's a man asleep on your shoulder, and you don't know his name yet." };
            else if (Elsewhere.Is(seen.Team) && Elsewhere.Parent(seen.Team) == at)
            {
                if (d.Next == "game") yield return new Moment { Kind = "sweater", Weight = 150, Team = at, Other = seen.Team, Title = $"Back in {city}", Text = $"Number {Js.Text(d.Number)}. Somebody kept it for you, or nobody else asked." };
            }
            else if (seen.Team != "" && seen.Team != at && (d.Next is "game" or "camp" || !Elsewhere.Is(seen.Team)))
                yield return new Moment
                {
                    Kind = "phone", Weight = 150, Key = $"moved:{season}:{Js.Text(life?.Day ?? 0)}", Team = at, Other = Elsewhere.Parent(seen.Team), Title = d.TradedFor != null ? $"{City(Elsewhere.Parent(seen.Team))} have traded you" : $"You're going to {city}",
                    Text = d.TradedFor != null ? $"For {d.TradedFor}. There's a flight at six. Somebody will pack your stall." : "There's a flight in the morning. Somebody will pack your stall.",
                };

            // ---- The big ones ----
            if (d.Champion && season >= 0) yield return new Moment { Kind = "cup", Weight = 200, Key = $"cup:{season}", Team = at, Title = $"{city} win the Cup", Text = "It's heavier than it looks. Nobody ever tells you that." };
            if (life?.Letter is "C" or "A")
                yield return new Moment
                {
                    Kind = "letter", Weight = 130, Key = $"letter:{life.Letter}:{at}", Team = at, Name = life.Letter, Title = life.Letter == "C" ? "The C" : "The A",
                    Text = life.Letter == "C" ? "Sewn on while you were at practice. It's a piece of felt." : "Not the big one. They still had to agree on it.",
                };
            if (last?.How == "played" && d.Me.Injury is { } hurt && hurt.DaysLeft >= 14 && last.Day == hurt.SinceDay)
                yield return new Moment { Kind = "lights", Weight = 120, Key = $"hurt:{season}:{Js.Text(hurt.SinceDay)}", Team = at, Title = "The lights", Text = $"Somebody is asking you what day it is. {hurt.Type}. About {Js.Text(hurt.DaysLeft)} days." };

            // ---- The rest of it ----
            if (Talk(d) is { } talk) yield return talk;
            if (!camp && d.Me.Injury == null && c.Resting != true && d.Spot != "" && seen.Line != "" && seen.Team == at && Rank(d.Spot) >= 0 && Rank(seen.Line) >= 0 && Rank(d.Spot) != Rank(seen.Line))
            {
                var (was, now) = (Rank(seen.Line), Rank(d.Spot));
                var up = now > was;
                // Out of the lineup, or into it, is always news; one line up or down only when it's a line that matters.
                var tells = was == 0 || now == 0 ? 60 : Math.Abs(now - was) >= 2 ? 50 : up && now >= 3 ? 45 : 25;
                yield return new Moment
                {
                    Kind = "sheet", Weight = tells, Team = at, From = seen.Line, To = d.Spot,
                    Title = now == 0 ? "You're not on it" : was == 0 ? "You're on it" : up ? "Up" : "Down",
                    Text = now == 0 ? $"{d.Coach} taped it up and didn't look round." : up ? $"{d.Coach} never said a word about it. It's just there." : "Nobody says anything. Everybody has read it.",
                };
            }
            if (d.ToDeadline == 0 && d.Wire.Count > 0)
                yield return new Moment { Kind = "tv", Weight = 70, Key = $"deadline:{season}", Team = at, Title = "Deadline day", Text = life?.Clocks.Any(x => x.Id == "trade") == true ? "The sound is off. Nobody has asked for it back on. You keep looking for your own name." : "The sound is off, and nobody has asked for it back on." };
            if (seen.Team == at && !camp)
                foreach (var (id, who) in seen.Mates)
                {
                    if (d.Mates.Any(m => m.Id == id) || !d.Gone.TryGetValue(id, out var to)) continue;
                    var near = life == null ? 0 : Life.Regard(life, id);
                    var friend = life?.Friends?.Any(f => f.Id == id) == true;
                    if (!friend && near < 25) continue;
                    yield return new Moment
                    {
                        Kind = "stall", Weight = friend ? 80 : 40, Team = at, Other = to, Name = who, Title = $"{who}'s stall",
                        Text = $"{City(to)}. He was gone before practice. They haven't taken the name down yet.",
                    };
                }
            if (c.Spells is { Count: > 0 } spells && spells[spells.Count - 1] is { Won: true } won && won.Season == season)
                yield return new Moment
                {
                    Kind = "paper", Weight = 160, Key = $"farm-cup:{season}", Team = at, Name = life?.Names.Or("press", "") ?? "", Title = won.Kind is "juniors" or "country" ? "Gold" : $"{won.Team} win it all",
                    Text = won.Kind is "juniors" or "country" ? $"The front page, at home. You're third from the left with your eyes shut. {name} had {Js.Text(won.G + won.A)} points in {Js.Text(won.Gp)} games." : won.Kind == "europe" ? $"You can't read it, but that's you, on somebody's shoulders. {name}, {Js.Text(won.G + won.A)} points in {Js.Text(won.Gp)} games. The rest is about the sausages." : $"Page nine, under the bowling. {name} had {Js.Text(won.G + won.A)} points in {Js.Text(won.Gp)} games there. There was a parade. It was two buses.",
                };
            foreach (var p in Papers(d, last, season)) yield return p;

            // ---- Quiet ones ----
            if (last != null && !camp)
            {
                var recent = c.Games.Where(g => g.Season == last.Season && g.How is "played" or "simmed").Reverse().ToList();
                var lost = recent.TakeWhile(g => g.Score.StartsWith("L", StringComparison.Ordinal)).Count();
                if (lost >= 3 && !last.Home)
                    yield return new Moment { Kind = "bus", Weight = 30, Key = $"bus:{season}:{Js.Text(Math.Floor(last.Day / 60))}", Team = at, Other = last.Opponent, Title = $"Out of {City(last.Opponent)}", Text = $"{Words(lost)} in a row. Nobody has put any music on." };
                var dry = recent.TakeWhile(g => g.Goals == 0).Count();
                if (dry >= 10 && d.Me.Pos != "D")
                    yield return new Moment { Kind = "net", Weight = 32, Key = $"net:{season}:{Js.Text(Math.Floor(last.Day / 60))}", Team = at, Title = "An hour after practice", Text = $"{Words(dry)} games without one. There's nobody in the net, and nobody in the building." };
            }
        }

        /// <summary>His years there, as they're sewn on a banner.</summary>
        private static string Years(CareerEnd end, Career c, CareerPage d)
        {
            var at = d.Before.Where(l => l.TeamId == end.Raised).Select(l => l.Season).DefaultIfEmpty(end.Season).ToList();
            return $"{Js.Text(at.Min())} – {Js.Text(at.Max() + 1)}";
        }

        private static string Words(int n) => n switch { 3 => "Three", 4 => "Four", 5 => "Five", 6 => "Six", 7 => "Seven", 8 => "Eight", 9 => "Nine", 10 => "Ten", 11 => "Eleven", 12 => "Twelve", _ => Js.Text(n) };

        /// <summary>What the paper has to say, and how it says it: that's up to how he has treated whoever writes it.</summary>
        private static IEnumerable<Moment> Papers(CareerPage d, CareerGame? last, int season)
        {
            var c = d.Career;
            var (city, name, at) = (d.Team.City, d.Me.LastName, d.Team.Id);
            var press = c.Life == null ? 0 : Life.Regard(c.Life, "press");
            var by = c.Life?.Names.Or("press", "") ?? "";
            Moment Paper(double weight, string key, string kind, string sour, string plain) => new Moment { Kind = "paper", Weight = weight, Key = key, Team = at, Name = by, Title = press >= 15 ? kind : press <= -15 ? sour : plain };
            if (last == null || last.How is not ("played" or "simmed")) yield break;
            var them = d.Teams.TryGetValue(last.Opponent, out var t) ? t.City : "";
            var won = last.Score.StartsWith("W", StringComparison.Ordinal);
            Moment With(Moment m, string text)
            {
                m.Text = text;
                m.Other = last.Opponent;
                return m;
            }
            var goals = (d.Season?.G ?? 0) + d.Before.Sum(l => l.Skater?.G ?? 0);
            var line = $"{city} {(won ? "beat" : "lost to")} {them} {last.Score.Substring(2)}.";
            if (d.Upstairs == null && goals > 0 && goals <= last.Goals && last.Goals > 0)
                yield return With(Paper(90, "first-goal", $"{name} gets his first, and it won't be his last", $"{name} finally on the board", $"First of his career for {name}"), $"{line} Number {Js.Text(d.Number)} kept the puck.");
            else if (last.Goals >= 3)
                yield return With(Paper(55, $"hat:{season}:{Js.Text(last.Day)}", $"Hats off to {name}", $"{name} gets three, and tells you about it", $"Three for {name}"), $"{line} The hats came down, and it took them five minutes to pick them all up.");
            for (var n = 1000; n >= 100 && d.Upstairs == null; n -= 100)
                if (goals >= n && goals - last.Goals < n)
                    yield return With(Paper(110, $"goals:{n}", $"{n}, and {name} isn't done", $"{name} gets to {n} the long way", $"{name} scores number {n}"), $"{line} It's a number that they stop the game for.");
            if (won && c.Trust < 35 && last.Goals + last.Assists == 0 && press <= -15)
                yield return With(Paper(20, $"quiet:{season}:{Js.Text(Math.Floor(last.Day / 60))}", "", $"Is anybody asking where {name} is?", ""), $"{line} Number {Js.Text(d.Number)} was there. We checked.");
        }
    }
}
