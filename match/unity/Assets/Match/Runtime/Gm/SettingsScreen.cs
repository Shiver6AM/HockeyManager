#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HockeyGM.Season;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Gm
{
    public sealed class SettingsData
    {
        public List<SliderSetting> Sliders = null!;
        public RulesPage Rules = null!;
        /// <summary>When the league has moved on, the latest first.</summary>
        public List<AdvanceEntry> Moves = new List<AdvanceEntry>();
    }

    /// <summary>The game's settings and this league's: how it's simmed, the trade deadline, games played by hand, and its save.</summary>
    public sealed class SettingsScreen : LeaguePage<SettingsData>
    {
        public static readonly string[] Views = { "This league", "Game", "Sound", "Controls" };
        private static readonly string[] LevelNames = { "Rookie", "Pro", "All-star", "Superstar" };
        private static int _view;

        public override string Title => "Settings";
        public override string Tab => "Settings";
        public override bool Turns => true;
        public override void Turn(int by) => Show(Mathf.Clamp(_view + by, 0, Views.Length - 1));
        public override string Press => "Change";
        public override string? Option => _view == 0 && Mine && Data?.Sliders.Any(Moved) == true ? "Back to normal" : null;
        public override IEnumerable<(string Strong, string Soft, bool Warn)> Facts => new[] { (Frame.Overview!.Name, "your league", false) };

        /// <summary>In a friends' league the commissioner decides how it's played. The others can look.</summary>
        private bool Mine => Frame.Overview?.Friends is not { Commissioner: false };

        private static bool Moved(SliderSetting s) => Math.Abs(s.Value - 1) > 0.001;

        protected override async Task<SettingsData> Read(ILeague league) => new SettingsData
        {
            Sliders = await league.SimSettings().ConfigureAwait(false), Rules = await league.Rules().ConfigureAwait(false), Moves = await league.AdvanceLog().ConfigureAwait(false),
        };

        public void Show(int view)
        {
            if (view == _view) return;
            (_view, At, Scroll) = (view, null, Vector2.zero);
            Frame.Reframe();
        }

        public override void Opt()
        {
            if (Option != null) Frame.Sure("Back to normal?", "Every slider goes back to 1.0.", "Back to normal", () => Frame.Do(Frame.League.UpdateSimSettings(new Dictionary<string, double>())));
        }

        internal override void Draw(VisualElement into)
        {
            var page = into.Box("two-sheets");
            var sheet = page.Box("roster settings-sheet");
            var bar = sheet.Views(Views, _view, Show);
            if (_view > 0)
            {
                Frame.GameSettings(sheet.Box("game-settings"), _view - 1);
                return;
            }
            var changed = Data.Sliders.Count(Moved);
            bar.Text(!Mine ? "The commissioner sets these" : changed == 0 ? "1.0 is normal. Changes count from the next day simmed" : $"{changed} changed from normal", "bar-words soft");
            if (Option != null) bar.Option(Option, Opt);
            var first = true;
            foreach (var group in Data.Sliders.GroupBy(s => s.Slider.Group))
            {
                sheet.Text(group.Key, "section slider-group");
                foreach (var s in group)
                {
                    var row = sheet.Box("slider-row");
                    row.Add(new Dial(s.Slider.Label, s.Slider.Min, s.Slider.Max, s.Value, s.Slider.Step, v => Slide(s, v), v => v == 0 ? "Off" : v.ToString("0.0#")), first ? "first" : "").SetEnabled(Mine);
                    row.Text(s.Slider.Help, "slider-help");
                    first = false;
                }
            }
            Rules(page.Box("roster side-sheet pad man-side"));
        }

        private void Slide(SliderSetting s, double v)
        {
            s.Value = v;
            Frame.Do(Frame.League.UpdateSimSettings(Data.Sliders.ToDictionary(x => x.Slider.Key, x => x.Value)));
        }

        private void Rules(VisualElement side)
        {
            var (r, o) = (Data.Rules, Frame.Overview!);
            void Set(Action change)
            {
                change();
                Frame.Do(Frame.League.SetPlaying(r.Play, r.Easiest, r.Shortest, r.Hours, r.Versus));
            }
            if (o.Friends is { } f)
            {
                side.Text("Who's here", "side-title");
                foreach (var m in f.Members)
                    side.Text($"{(m.Me ? "You" : m.Name)}: {(m.TeamId == null ? "no team yet" : o.Teams.Find(t => t.Id == m.TeamId)?.City)}{(m.Ready ? ", ready" : "")}", "who-text");
                side.Text($"Friends join with the code {f.InviteCode}.", "who-text soft").name = "invite";
                side.Text("Trades", "side-title spaced");
            }
            else side.Text("Trades", "side-title");
            if (o.Phase == "regular-season" && o.DaysToDeadline >= 0)
            {
                side.Add(new Dial("Deadline", o.Day + 1, r.LastDay, Math.Max(o.Day + 1, r.DeadlineDay), 1, v => Frame.Do(Frame.League.SetDeadline(v)), v => Words.Date(o.Season, v).Split(',').Last().Trim()), "wordy").SetEnabled(Mine);
                side.Text("Trades are frozen from then through the playoffs and during the draft.", "who-text soft");
                if (Mine && r.DeadlineDay != r.UsualDeadline && r.UsualDeadline > o.Day) side.Press($"Back to {Words.Date(o.Season, r.UsualDeadline)}", () => Frame.Do(Frame.League.SetDeadline(null)), "solid offer-make").name = "usual";
            }
            else side.Text("This season's deadline has passed. It can be moved again once a new season begins.", "who-text soft");
            if (o.Friends != null)
            {
                side.Pick("Trades wait for the commissioner", new[] { "No", "Yes" }, r.Review ? 1 : 0, i => Frame.Do(Frame.League.SetReview(i == 1))).SetEnabled(Mine);
                side.Text("If they do, one between managers, or with a team the computer runs, only goes through once the commissioner approves it.", "who-text soft");
            }
            side.Text("Playing games yourself", "side-title spaced");
            side.Text("You can play your team's next game yourself, and the result counts.", "who-text soft");
            side.Pick("Your own games", new[] { "On", "Off" }, r.Play ? 0 : 1, i => Set(() => r.Play = i == 0)).SetEnabled(Mine);
            var levels = RulesPage.Levels.ToList();
            side.Add(new Dial("Easiest level", 0, levels.Count - 1, Math.Max(0, levels.IndexOf(r.Easiest)), 1, v => Set(() => r.Easiest = levels[(int)v]), v => LevelNames[(int)v]), "wordy").SetEnabled(r.Play && Mine);
            var minutes = RulesPage.Minutes.ToList();
            side.Add(new Dial("Shortest periods", 0, minutes.Count - 1, Math.Max(0, minutes.IndexOf(r.Shortest)), 1, v => Set(() => r.Shortest = minutes[(int)v]), v => $"{Words.N(minutes[(int)v])} min"), "wordy").SetEnabled(r.Play && Mine);
            if (o.Friends != null)
            {
                side.Pick("Against another manager's team", new[] { "Simmed", "Playable" }, r.Versus ? 1 : 0, i => Set(() => r.Versus = i == 1)).SetEnabled(r.Play && Mine);
                var waits = RulesPage.Waits.Append(r.Hours).Distinct().OrderBy(h => h).ToList();
                side.Add(new Dial("The league waits", 0, waits.Count - 1, waits.IndexOf(r.Hours), 1, v => Set(() => r.Hours = waits[(int)v]), v => Words.Some(waits[(int)v], "hour")), "wordy").SetEnabled(r.Play && Mine);
                side.Text("Nobody can sim while somebody is playing a game, for that long at most.", "who-text soft");
            }
            side.Text("Games with short periods have fewer goals and shots than simmed ones, and count that way in the stats.", "who-text soft");
            if (o.MyTeam is { } mine)
            {
                side.Text("Your team", "side-title spaced");
                side.Text("Give it up and the computer runs it. You can take over any other team, or this one again.", "who-text soft");
                side.Press($"Give up {mine.City}", () => Frame.Sure($"Give up the {mine.Name}?", $"The computer runs {mine.City} from now on. Its lines, contracts and picks stay as they are, and you can pick another team.",
                    "Give it up", () => Frame.Do(Frame.League.ReleaseTeam(), () => Frame.Go(new PickTeamScreen()))), "solid offer-make").name = "release";
            }
            if (Data.Moves.Count > 0)
            {
                side.Text("How the league has moved on", "side-title spaced").name = "moves";
                foreach (var m in Data.Moves.Take(8))
                    side.Text($"{DateTimeOffset.FromUnixTimeMilliseconds((long)m.At).ToLocalTime():MMM d, h:mm tt}: {(m.Games > 0 ? Words.Some(m.Games, "game") + " played" : "no games")}{(m.Phases.Count > 0 ? $", on to the {string.Join(", ", m.Phases.Select(p => p.Replace('-', ' ')))}" : "")}", "who-text");
            }
            if (Frame.CopySave == null || Frame.DeleteSave == null) return;
            side.Text("League data", "side-title spaced");
            side.Text("A copy is another save you can open or keep, just as the league is now.", "who-text soft");
            side.Press("Save a copy", () => Frame.CopySave!(), "solid offer-make").name = "copy";
            side.Press("Delete the league", () => Frame.Sure($"Delete {o.Name}?", "The league and all its seasons are gone for good. This can't be undone.", "Delete it", () => Frame.DeleteSave!()), "solid offer-make").name = "delete";
        }
    }
}
