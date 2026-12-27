using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using HockeyGM.Match;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Online;
using HockeyGM.Match.View;

/// <summary>
/// Somebody to play online with, over the real Unity Relay: he types a room's code as a friend would, and plays (not well) until the game is over.
/// Without a code he hosts, and says his own.
/// </summary>
public static class Friend
{
    private static readonly HttpClient Client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };

    private static async Task<(int, string)> Web(string method, string url, (string Name, string Value)[] headers, string? body)
    {
        using var ask = new HttpRequestMessage(new HttpMethod(method), url);
        if (body != null) ask.Content = new StringContent(body, Encoding.UTF8, "application/json");
        foreach (var (name, value) in headers) ask.Headers.TryAddWithoutValidation(name, value);
        try
        {
            using var answer = await Client.SendAsync(ask);
            return ((int)answer.StatusCode, await answer.Content.ReadAsStringAsync());
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return (0, "");
        }
    }

    /// <param name="settings">Unity's ProjectSettings.asset, which has the project's number.</param>
    /// <param name="straight">He can be reached straight too. If not, everything goes by the relay.</param>
    public static int Play(string? code, string settings, MatchSetup setup, string name, bool straight, double seconds)
    {
        var project = Regex.Match(File.ReadAllText(settings), @"cloudProjectId: (\S+)").Groups[1].Value;
        var desk = new RelayDesk(project, Web, () => null, _ => { });
        using var door = new Door();
        T Now<T>(Task<T> t) => t.GetAwaiter().GetResult();
        var clock = Stopwatch.StartNew();
        RelayPlace place;
        Relay relay;
        Lobby? lobby = null;
        Caller? caller = null;
        OnlineMatch? match = null;
        Task<RoomNews>? asked = null;
        List<IPEndPoint> at = straight ? door.Inside() : new List<IPEndPoint>();
        try
        {
            place = Now(code == null ? desk.Open(6, RelayDesk.Near(TimeZoneInfo.Local.BaseUtcOffset.TotalHours)) : desk.Join(code));
        }
        catch (RoomException e)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }
        relay = new Relay(door.To(place.At), place);
        Console.WriteLine($"a place in {place.Region} after {clock.ElapsedMilliseconds} ms");
        if (code == null)
        {
            setup.ControlledSide = null;
            setup.People = new List<Person> { new Person { Side = "home", Name = name }, new Person { Side = "away" } };
            lobby = new Lobby(place.Code, name, setup.People.Select(p => (p.Side, p.Position)));
            lobby.Host(at);
            relay.Desk = lobby.Hear;
            match = new OnlineMatch(door, setup, 0, lobby.News().Seats.Select(s => s.Code).ToList()) { Relay = relay };
            Console.WriteLine("code " + place.Code);
        }
        else
        {
            caller = new Caller(relay.ToHost!, place.Person, name);
            relay.Desk = (p, _) => caller.Hear(p);
            asked = caller.Join(at);
        }
        var (rng, next, look, told, late) = (new Rng(7), clock.Elapsed.TotalSeconds, 0.0, 0.0, new List<int>());
        for (double last = 0; ; Thread.Sleep(1))
        {
            var now = clock.Elapsed.TotalSeconds;
            var dt = now - last;
            last = now;
            caller?.Wait(dt);
            lobby?.Wait(dt);
            if (match == null)
            {
                door.Listen((_, _) => { });
                relay.Listen(dt, (_, _) => false);
            }
            if (asked is { IsCompleted: true })
            {
                if (asked.IsFaulted)
                {
                    Console.Error.WriteLine(asked.Exception!.GetBaseException().Message);
                    return 1;
                }
                var news = asked.Result;
                asked = null;
                if (match == null)
                {
                    Console.WriteLine($"in the room after {clock.ElapsedMilliseconds} ms: {string.Join(", ", news.Seats.Select(s => $"{s.Side} {(s.Name == "" ? "(free)" : s.Name)}"))}");
                    match = new OnlineMatch(door, straight ? news.Seats[0].At : new List<IPEndPoint>(), news.Seats[news.Seat].Code) { Relay = relay };
                }
            }
            if (match != null)
            {
                if (lobby != null)
                {
                    var seats = lobby.News().Seats;
                    for (var i = 1; i < seats.Count; i++) match.Reach(i, seats[i].At, seats[i].Code);
                    if (!match.Started && match.Here(1)) match.Start();
                }
                else if (asked == null && now > look)
                {
                    look = now + 1.5;
                    asked = caller!.Look(at);
                }
                match.Listen(dt);
                for (; next < now; next += CoreInfo.Dt)
                    if (match.Started && !match.Game!.Match.IsOver) match.Tick(Hands(match.Shown!, match.Person, rng));
                if (match.Started && caller != null) late.Add(match.Shown!.Played - match.Game!.Played);
                if (now > told)
                {
                    told = now + 5;
                    var m = match.Game?.Match;
                    Console.WriteLine($"{now,5:0} s  {(match.Started ? $"period {m!.Period}, {m.PeriodTicks / CoreInfo.TickRate} s, {m.Home.Score}-{m.Away.Score}" : "waiting for the puck")}  {match.Halt}  by the relay: {(caller != null ? match.ByRelay.ToString() : "?")}, {relay.Carried / 1024} KB"
                        + (late.Count > 0 ? $"  ahead {late.Average() * 1000 / CoreInfo.TickRate:0} ms" : ""));
                    late.Clear();
                }
                if (match.Trouble is { } trouble)
                {
                    Console.WriteLine(trouble);
                    return 0;
                }
            }
            if (now > seconds || match?.Game?.Match.IsOver == true)
            {
                match?.Leave();
                caller?.Leave();
                relay.Close();
                Console.WriteLine($"left after {now:0} s, state {match?.Game?.Match.StateHash():x16} at {match?.Game?.Played}");
                return 0;
            }
        }
    }

    private static Pad Hands(OnlineGame g, int person, Rng rng)
    {
        var m = g.Match;
        var who = g.People[person].Controlled;
        if (who < 0) return default;
        var me = m.Players[who];
        var has = m.Puck.Carrier == who;
        var to = (has ? new Vec2(26 * m.AttackSign(me.Side), 0) : m.Puck.Position.XY) - me.Position;
        var beat = g.Played % 97;
        return Pad.Of(new PadState { Move = to.Normalized(), Hustle = beat > 60, Shoot = has && to.Length < 14 && beat % 20 < 8, Pass = has && to.Length >= 14 && beat < 5 }, !has && rng.Next() < 0.01);
    }
}
