#nullable enable
using System;
using System.Linq;
using HockeyGM.Season;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Gm
{
    /// <summary>A new deal for one of your own: what he's asking, what each length would take, and your offer.</summary>
    internal static class OfferPanel
    {
        public static void Open(LeagueView frame, PlayerPage page)
        {
            var p = page.Player;
            var panel = frame.OpenAsk($"A new deal for {p.Name}");
            var asked = frame.League.ExtensionTerms(p.Id);
            frame.Do(asked, () =>
            {
                if (panel.panel != null) Fill(frame, panel, p, asked.Result);
            });
        }

        private static void Fill(LeagueView frame, VisualElement panel, PlayerInfo p, DealTerms t)
        {
            panel.Text($"He's asking {Words.Money(t.AskSalary)} a year for {Words.Some(t.AskYears, "season")}. He makes {Words.Money(p.Salary ?? 0)} now.", "ask-words");
            var two = panel.Box("man-two");
            var (left, right) = (two.Box("man-column"), two.Box("man-column last"));
            left.Text(t.Interest, "section");
            foreach (var (why, good) in t.Reasons)
            {
                var row = left.Box("who-now");
                row.Add(new Heat.Arrow(good), "moved-by " + (good ? "up" : "down"));
                row.Text(why, "who-text");
            }
            if (t.Term != "") left.Text(t.Term, "who-text spaced");
            if (t.Priorities.Count > 0) left.Text(string.Join(". ", t.Priorities) + ".", "who-text");
            right.Text("What his agent says it would take", "section");
            foreach (var (years, salary) in t.Estimates) right.Said(Words.Some(years, "season"), Words.Money(salary) + " a year", Math.Abs(years - t.AskYears) < 0.5 ? "strong" : "");

            var (offer, length) = (t.AskSalary, t.AskYears);
            var answer = panel.Text($"He'll hear you out {Words.Some(t.AttemptsLeft, "more time")}.", "ask-answer");
            var pay = panel.Add(new Dial("Salary", 800_000, Math.Max(16_000_000, Math.Ceiling(t.AskSalary * 1.3 / 1e6) * 1e6), offer, 25_000, v => offer = v, Words.Money), "");
            var term = panel.Add(new Dial("Seasons", 1, 8, length, 1, v => length = v), "");
            var foot = panel.Box("ask-foot");
            foot.Press("Close", () => frame.Shut(), "solid");
            Button make = null!;
            make = foot.Press("Make the offer", () =>
            {
                make.SetEnabled(false);
                var said = frame.League.OfferExtension(p.Id, offer, length);
                frame.Do(said, () =>
                {
                    var r = said.Result;
                    if (r.Accepted || r.Waiting || r.Over)
                    {
                        frame.Shut();
                        frame.Say(r.Message);
                        return;
                    }
                    if (panel.panel == null) return;
                    answer.text = $"{r.Message} He'll hear you out {Words.Some(r.AttemptsLeft, "more time")}.";
                    make.SetEnabled(r.AttemptsLeft > 0);
                    if (r.CounterSalary is double counter)
                    {
                        pay.Say(offer = counter);
                        term.Say(length = r.CounterYears ?? length);
                        make.text = "Offer that";
                    }
                });
                // (A refusal, for want of cap room say, is shown at the bottom; he can still be made another offer.)
                make.schedule.Execute(() =>
                {
                    if (said.IsFaulted) make.SetEnabled(true);
                }).Every(200).Until(() => said.IsCompleted);
            }, "solid first");
            frame.LandOn("Salary");
        }
    }
}
