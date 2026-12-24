#nullable enable
using System;
using System.Collections.Generic;
using HockeyGM.Season;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Gm
{
    /// <summary>
    /// How good something is, in five colours from red to green, the same everywhere: what a player is now on a solid tag, what
    /// he could become as a letter on a tint of it, a skill's bar filled with it. Never pay, age, years, trade value or stats.
    /// The number is always there too, so nothing depends on seeing the colour.
    /// </summary>
    internal static class Heat
    {
        private static string Level(double v, double green, double lime, double yellow, double orange) =>
            v >= green ? "hot-5" : v >= lime ? "hot-4" : v >= yellow ? "hot-3" : v >= orange ? "hot-2" : "hot-1";

        /// <summary>A player's overall, or one of his ratings.</summary>
        public static string Of(double rating) => Level(rating, 80, 75, 70, 65);
        /// <summary>Coaches, scouts, trainers.</summary>
        public static string OfStaff(double rating) => Level(rating, 78, 68, 58, 45);
        /// <summary>A whole team's: they're all within a few points of each other.</summary>
        public static string OfTeam(double rating) => Level(rating, 72.6, 71.4, 70.2, 69);

        public static string OfGrade(string grade) => grade switch
        {
            "A+" or "A" => "hot-5", "A-" or "B+" => "hot-4", "B" or "B-" => "hot-3", "C+" or "C" or "C-" => "hot-2", _ => "hot-1",
        };

        /// <summary>What something does for a man or a line, in rating points: next to nothing either way is plain.</summary>
        public static string OfPoints(double by) => by >= 1.8 ? "hot-5" : by >= 0.25 ? "hot-4" : by > -0.25 ? "" : by > -2 ? "hot-2" : "hot-1";

        /// <summary>Good or bad for him, or neither when it's next to nothing.</summary>
        public static string OfGain(double by, double least = 0.0001) => by >= least ? "up" : by <= -least ? "down" : "";

        // ------------------------------------------------------------------ as they're drawn

        public static void Tag(this VisualElement into, double rating, string? level = null, string classes = "") => into.Text(Words.N(rating), $"tag {level ?? Of(rating)} {classes}");

        public static void Pot(this VisualElement into, string grade, string classes = "") => into.Text(grade, $"pot {OfGrade(grade)} {classes}");

        /// <summary>What he's rated, and how that has changed since the end of last season.</summary>
        public static void Overall(this VisualElement into, PlayerInfo p, string classes = "")
        {
            if (!p.Scouted)
            {
                into.Text("?", $"tag plain {classes}");
                return;
            }
            into.Tag(p.Overall, null, classes);
            into.Moved(p.Change, classes);
        }

        /// <summary>▲2, ▼1, or nothing if it hasn't moved. It takes the same room either way, so what's beside it lines up.</summary>
        public static void Moved(this VisualElement into, double? by, string classes = "")
        {
            var box = into.Box("moved " + classes);
            if (by is not double d || d == 0) return;
            box.tooltip = $"{(d > 0 ? "Up" : "Down")} {Words.N(Math.Abs(d))} since the end of last season";
            box.pickingMode = PickingMode.Position;
            box.Add(new Arrow(d > 0), "moved-by " + OfGain(d));
            box.Text(Words.N(Math.Abs(d)), "moved-text " + OfGain(d));
        }

        /// <summary>A rating on a line: its name, how far along it is, and the number.</summary>
        public static void Skill(this VisualElement into, string name, double value, string? level = null)
        {
            var s = into.Box("skill");
            s.Text(name, "skill-name");
            s.Box("bar").Box("bar-fill " + (level ?? Of(value))).style.width = Length.Percent(Mathf.Clamp01((float)value / 100) * 100);
            s.Text(Words.N(value), "skill-value");
        }

        /// <summary>What it is at one end of a line and how much at the other.</summary>
        public static VisualElement Said(this VisualElement into, string what, string how, string classes = "")
        {
            var row = into.Box("said");
            row.Text(what, "said-what");
            row.Text(how, "said-how " + classes);
            return row;
        }

        /// <summary>A tick, for the one that's chosen.</summary>
        internal sealed class Tick : VisualElement
        {
            public Tick()
            {
                pickingMode = PickingMode.Ignore;
                generateVisualContent += c =>
                {
                    var (r, p) = (contentRect, c.painter2D);
                    (p.strokeColor, p.lineWidth, p.lineCap, p.lineJoin) = (resolvedStyle.color, 3, LineCap.Round, LineJoin.Round);
                    p.BeginPath();
                    p.MoveTo(new Vector2(r.xMin + r.width * 0.1f, r.yMin + r.height * 0.55f));
                    p.LineTo(new Vector2(r.xMin + r.width * 0.4f, r.yMin + r.height * 0.85f));
                    p.LineTo(new Vector2(r.xMin + r.width * 0.9f, r.yMin + r.height * 0.15f));
                    p.Stroke();
                };
            }
        }

        /// <summary>A small triangle, up or down. (The typeface hasn't got one.)</summary>
        internal sealed class Arrow : VisualElement
        {
            public Arrow(bool up)
            {
                pickingMode = PickingMode.Ignore;
                generateVisualContent += c =>
                {
                    var (r, p) = (contentRect, c.painter2D);
                    var (tip, tail) = up ? (r.yMin, r.yMax) : (r.yMax, r.yMin);
                    p.fillColor = resolvedStyle.color;
                    p.BeginPath();
                    p.MoveTo(new Vector2(r.xMin, tail));
                    p.LineTo(new Vector2(r.xMax, tail));
                    p.LineTo(new Vector2(r.center.x, tip));
                    p.ClosePath();
                    p.Fill();
                };
            }
        }
    }

    /// <summary>The columns tables are made of, so the same thing is as wide and sorted the same way in all of them.</summary>
    internal static class Cells
    {
        private static readonly string[] Order = { "C", "LW", "RW", "D", "G" };
        public const double None = double.NegativeInfinity;

        public static Column<T> Number<T>(string title, string help, Func<T, double> by, Func<T, string>? text = null, int width = 56, int spare = 0, string style = "") =>
            new Column<T> { Title = title, Help = help, Width = width, By = by, Text = text ?? (x => Words.N(by(x))), Spare = spare, Class = _ => style };

        public static Column<T> Written<T>(string title, string help, Func<T, string> by, int width, int spare = 0, string style = "") =>
            new Column<T> { Title = title, Help = help, Width = width, Left = true, ByName = by, Text = by, Spare = spare, Class = _ => style };

        /// <summary>Nothing, as wide as something is in the table above.</summary>
        public static Column<T> Gap<T>(int width, int spare = 0) => new Column<T> { Width = width, Spare = spare };

        /// <summary>His name, and what's wrong with him.</summary>
        public static Column<T> Name<T>(Func<T, PlayerInfo> of, int width = 250, string? heading = null, bool logo = false) => new Column<T>
        {
            Title = "Name", Heading = heading, Width = width, Left = true, ByName = x => $"{of(x).LastName} {of(x).FirstName}",
            Draw = (cell, x) =>
            {
                var p = of(x);
                if (logo) Crest(cell, p.Team);
                cell.Text(p.Name, "cell-name");
                if (p.Injury != null) cell.Add(new Label(width < 200 ? "+" : width < 240 && !p.DayToDay ? "Hurt" : Words.Out(p)) { tooltip = $"{p.Injury}. {Words.Out(p)}." }, "cell-note");
                if (p.OnWaivers) cell.Text("On waivers", "cell-note");
            },
        };

        private static void Crest(VisualElement cell, TeamInfo? t)
        {
            if (t != null) cell.Logo(t, "crest-row");
            else cell.Box("crest crest-row");
        }

        public static Column<T> Team<T>(string title, Func<T, TeamInfo?> of, int width = 190, string none = "–") => new Column<T>
        {
            Title = title, Width = width, Left = true, ByName = x => of(x)?.City ?? "~",
            Draw = (cell, x) =>
            {
                if (of(x) is { } t) cell.Logo(t, "crest-row");
                cell.Text(of(x)?.City ?? none, "cell-plain");
            },
        };

        /// <summary>A column about something a row has, for rows that may not have one: those come last and are left empty.</summary>
        public static Column<T> Over<T, TOf>(Column<TOf> c, Func<T, TOf?> of) where TOf : class => new Column<T>
        {
            Title = c.Title, Heading = c.Heading, Help = c.Help, Width = c.Width, Left = c.Left, Tags = c.Tags, Spare = c.Spare,
            Text = x => of(x) is { } o ? c.Text(o) : "", By = c.By == null ? null : x => of(x) is { } o ? c.By(o) : None, ByName = c.ByName == null ? null : x => of(x) is { } o ? c.ByName(o) : "~",
            Class = c.Class == null ? null : x => of(x) is { } o ? c.Class(o) : "",
            Draw = c.Draw == null ? null : (cell, x) =>
            {
                if (of(x) is { } o) c.Draw(cell, o);
            },
        };

        public static Column<T> Pos<T>(Func<T, PlayerInfo> of) => new Column<T>
        {
            Title = "Pos", Help = "Every position he plays, his best first", Width = 92, Left = true, ByName = x => $"{Array.IndexOf(Order, of(x).Pos)}{of(x).Positions}", Text = x => of(x).Positions,
        };

        public static Column<T> Age<T>(Func<T, PlayerInfo> of) => Number<T>("Age", "", x => of(x).Age, width: 50);

        public static Column<T> Overall<T>(Func<T, PlayerInfo> of) => new Column<T>
        {
            Title = "OVR", Help = "Overall rating, and how it has changed since the end of last season", Width = 90, Tags = true, By = x => of(x).Scouted ? of(x).Overall : -1,
            Draw = (cell, x) => cell.Overall(of(x)),
        };

        public static Column<T> Potential<T>(Func<T, PlayerInfo> of) => new Column<T>
        {
            Title = "Pot", Help = "How good your scouts think he can become", Width = 56, Tags = true, By = x => Rank(of(x).Grade),
            Draw = (cell, x) =>
            {
                if (of(x).Grade != "") cell.Pot(of(x).Grade);
            },
        };

        /// <summary>A diamond for each of his traits, the colour of how strong it is.</summary>
        public static Column<T> Traits<T>(Func<T, PlayerInfo> of, int spare = 0) => new Column<T>
        {
            Title = "Traits", Help = "What sets him apart: bronze, silver, gold and purple, for the strongest", Width = 84, Left = true, Spare = spare, By = x => Sum(of(x)),
            Draw = (cell, x) =>
            {
                foreach (var t in of(x).Traits) cell.Add(new VisualElement { tooltip = $"{t.Label}, {t.TierName.ToLowerInvariant()}. {t.Help}" }, $"trait tier-{t.Tier}");
            },
        };

        private static double Sum(PlayerInfo p)
        {
            double sum = 0;
            foreach (var t in p.Traits) sum += t.Tier;
            return sum;
        }

        private static double Rank(string grade) => grade == "" ? -100 : -"A+A A-B+B B-C+C C-D F ".IndexOf(grade.PadRight(2), StringComparison.Ordinal);

        public static Column<T> Salary<T>(Func<T, PlayerInfo> of, int spare = 0) => Number<T>("Salary", "Salary a year", x => of(x).Salary ?? 0, x => of(x).Salary is double s ? Words.Money(s) : "–", 88, spare);

        public static Column<T> Years<T>(Func<T, PlayerInfo> of, int spare = 0) => Number<T>("Years", "Seasons left on his contract, with this one", x => of(x).YearsLeft, x => of(x).Salary == null ? "–" : Words.N(of(x).YearsLeft), 62, spare);
    }
}
