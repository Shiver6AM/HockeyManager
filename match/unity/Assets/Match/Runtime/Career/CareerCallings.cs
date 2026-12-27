#nullable enable
using System;
using System.Linq;
using HockeyGM.Game.Gm;
using HockeyGM.Season;
using UnityEngine.UIElements;
using CoreMatch = HockeyGM.Match.Sim.Match;

namespace HockeyGM.Game.Pro
{
    /// <summary>What his career has made of him: his calling and its three skills, and what goalies and referees think they know.</summary>
    public sealed partial class CareerView
    {
        /// <summary>The calling he has pressed once: it's for good, so it takes two.</summary>
        private string? _sure;

        private static bool Waiting(CareerPage d) => d.Career.Calling is { } has ? d.CallingPoints > 0 && has.Skills.Count < 3 : d.Career.Called?.Count > 0;

        private void DrawCalling(CareerPage d)
        {
            var c = Sheet(2);
            if (d.Career.Calling is { } has) Mine(c[0], d, has);
            else Six(c[0], d);

            Head(c[1], "What goalies know", true);
            Net(c[1], d);
            if (d.Book.Count == 0) c[1].Text("Nothing yet. Keep going to the same place and they'll start waiting for you there.", "home-words");
            foreach (var line in d.Book) c[1].Text(line, "career-owed");
            var refs = d.Career.Life?.Facts.Or("refs", 0) ?? 0;
            Head(c[1], "The referees");
            Bar(c[1], (refs + 10) / 20, "hot-" + (refs >= 5 ? 5 : refs >= 1.5 ? 4 : refs > -2 ? 3 : refs > -5 ? 2 : 1));
            if (HockeyGM.Season.Callings.Refs(d.Career) is { } seen) c[1].Text(seen, "career-owed");
            c[1].Text("Clean nights are remembered. So are penalties, arguments, and going down easily.", "home-words");
            if (d.Behind is { } b)
            {
                Head(c[1], "At your back");
                c[1].Text($"{b.FirstName} {b.LastName}. Whoever goes after you hears from him.", "career-owed");
            }
        }

        // ---- Before he has one ----

        private void Six(VisualElement into, CareerPage d)
        {
            _head.Text("Callings", "scene-title");
            into.Text("Nobody chooses to be one of these. It comes for what you've done, and you'll only ever answer one.", "home-words");
            var first = true;
            foreach (var (k, at, of, what, called) in d.Callings.OrderByDescending(x => x.Called).ThenByDescending(x => x.At / x.Of))
            {
                var box = into.Box("friend");
                var row = box.Box("owed-row");
                row.Text(k.Name, "friend-name");
                if (called) row.Text("Yours if you want it", "line-end hot-5");
                else if (of > 1) row.Text($"{Words.N(at)} of {Words.N(of)}", "line-end soft");
                if (!called)
                {
                    box.Text(what, "career-clock");
                    if (of > 1) Bar(box, at / of, "career-xp");
                    continue;
                }
                box.Text(k.Says, "career-owed");
                foreach (var s in k.Skills) box.Text($"{s.Name}. {s.Does}", "career-clock");
                box.Press(_sure == k.Id ? "For good?" : "Answer it", () =>
                {
                    if (_sure != k.Id)
                    {
                        _sure = k.Id;
                        Draw();
                        return;
                    }
                    _sure = null;
                    Do(League.AnswerCalling(k.Id));
                }, "solid career-play" + (first ? " first" : "")).name = "answer " + k.Id;
                first = false;
            }
        }

        // ---- And once he has ----

        private void Mine(VisualElement into, CareerPage d, CareerCalling has)
        {
            var kind = HockeyGM.Season.Callings.Kind(has.Id);
            _head.Text(kind.Name, "scene-title");
            into.Text(kind.Says, "home-words");
            into.Text(has.Skills.Count == 3 ? "You have all three." : d.CallingPoints > 0 ? "Something big happened. Learn another." : "The next one takes something big: a playoff series, the letter, a 250th game.", "career-owed");
            var first = true;
            foreach (var s in kind.Skills)
            {
                var mine = has.Skills.Contains(s.Name);
                var box = into.Box("friend");
                var row = box.Box("owed-row");
                row.Text(s.Name, "friend-name");
                if (mine) row.Text("Yours", "line-end hot-5");
                box.Text(s.Does, "career-clock");
                if (mine && s.Name == "Signature") Signature(box, has);
                if (mine && s.Name == "Teach It") Teaching(box, d, has);
                if (mine || d.CallingPoints < 1) continue;
                box.Press("Learn it", () => Do(League.LearnCalling(s.Name)), "solid career-play" + (first ? " first" : "")).name = "learn " + s.Name;
                first = false;
            }
        }

        private void Signature(VisualElement into, CareerCalling has)
        {
            var moves = CoreMatch.SignatureMoves;
            var (a, b) = ((int)(has.First ?? 1), (int)(has.Second ?? 6));
            var name = new TextField { value = has.Name ?? "", maxLength = 24 };
            // (The two are never the same one: choosing the other's puts the other where this was.)
            Moves("First", a, i => League.SignMove(i, i == b ? a : b, name.value));
            Moves("Then", b, i => League.SignMove(i == a ? b : a, i, name.value));
            void Moves(string when, int now, Func<int, System.Threading.Tasks.Task> choose)
            {
                into.Text(when, "career-clock");
                var chips = into.Box("web-spots");
                for (var i = 1; i <= moves.Length; i++)
                {
                    var k = i;
                    chips.Press(moves[i - 1], () => Do(choose(k)), "view" + (i == now ? " on" : "")).name = $"{when} {i}";
                }
            }
            var row = into.Box("setting");
            row.Text("They call it", "setting-label");
            row.Add(name, "league-field");
            LetterBoard.Beside(name, "They call it");
            // Kept once he's done writing it: keeping it draws the page again, and that would take the field from under him.
            var kept = name.value;
            name.schedule.Execute(() =>
            {
                if (name.value == kept || name.panel?.focusController?.focusedElement is VisualElement at && (at == name || name.Contains(at)) || name.panel?.visualTree.Q<LetterBoard>() != null) return;
                kept = name.value;
                Do(League.SignMove(a, b, kept));
            }).Every(200);
        }

        private void Teaching(VisualElement into, CareerPage d, CareerCalling has)
        {
            var known = HockeyGM.Season.Callings.CanTeach(d.Career);
            var men = d.Room.Where(p => p.Pos != "G").ToList();
            if (known.Count == 0 || men.Count == 0)
            {
                into.Text("You'll need a named skill of your own to teach.", "career-clock");
                return;
            }
            var (who, what) = (men.FindIndex(p => p.Id == has.Who), known.FindIndex(n => n.Id == has.Lesson));
            // (A press goes on to the next, as with who he shadows.)
            into.Press(who < 0 ? "Choose somebody" : $"Whom: {men[who].LastName}, {men[who].Pos}", () => Do(League.TeachMate(men[(who + 1) % men.Count].Id, known[Math.Max(0, what)].Id)), "solid career-play").name = "teach";
            if (who < 0) return;
            var chips = into.Box("web-spots");
            foreach (var n in known) chips.Press(n.Name, () => Do(League.TeachMate(men[who].Id, n.Id)), "view" + (n.Id == has.Lesson ? " on" : "")).name = "lesson " + n.Id;
        }

        // ---- The net, as he looks at it ----

        /// <summary>Five spots, green where nobody expects him and red where they wait.</summary>
        private static void Net(VisualElement into, CareerPage d)
        {
            var net = into.Box("book-net");
            for (var i = 1; i <= 5; i++)
            {
                var at = d.Spots.Count > i ? d.Spots[i] : 1;
                net.Box($"book-spot spot-{i} pip hot-{(at >= 1.5 ? 1 : at >= 1.15 ? 2 : at > 0.88 ? 0 : 4)}");
            }
        }

        /// <summary>On the home page: the way in, lit when there's something to answer or learn.</summary>
        private void CallingIn(VisualElement into, CareerPage d)
        {
            if (d.Career.Life == null) return;
            var words = d.Career.Calling is { } has ? HockeyGM.Season.Callings.Kind(has.Id).Name + (Waiting(d) ? ": something to learn" : "") : Waiting(d) ? "You've been called something" : "Callings";
            into.Press(words, () => Go(Page.Calling), "solid quiet career-play" + (Waiting(d) ? " spend" : "")).name = "calling";
        }
    }
}
