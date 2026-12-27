#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using HockeyGM.Game.Gm;
using HockeyGM.Match.Design;
using HockeyGM.Match.View;
using HockeyGM.Season;
using UnityEngine;
using UnityEngine.UIElements;
using DesignLine = HockeyGM.Match.Contract.DesignLine;
using Life = HockeyGM.Season.Life;

namespace HockeyGM.Game.Pro
{
    /// <summary>
    /// The scenes without people (docs/pro-career-plan.md, "Cinematics"): a line-up board with his name moved, a headline, a stall that has been
    /// cleared, a television with the sound off. When each comes is up to season/core/Careers/Moments.cs; here is how it looks. One press and it's over.
    /// </summary>
    public sealed partial class CareerView
    {
        /// <summary>
        /// Films a scene on the ice, and comes back here after. With it goes what it's made of: for the goal he has in his head ("net") its clip,
        /// and for the others both teams, as the match would get them.
        /// </summary>
        public Action<Moment, string>? Staged;

        private readonly Queue<Moment> _coming = new Queue<Moment>();
        private MomentsSeen? _seen;
        private Button? _still;
        private VisualElement? _stage, _shade;
        private Action<float>? _moves;
        private float _stillAge, _stillFor;
        private Room? _near;
        private Texture2D? _printed;
        private Task<Raster>? _printing;

        /// <summary>The scene that's on, or null (tests ask).</summary>
        public Moment? Showing { get; private set; }

        private string SeenFile => Path.Combine(League.Folder, "seen.txt");

        private MomentsSeen SeenSoFar(CareerPage d)
        {
            if (_seen != null) return _seen;
            try
            {
                if (File.Exists(SeenFile)) return _seen = MomentsSeen.Read(File.ReadAllText(SeenFile));
            }
            catch (IOException)
            {
            }
            _seen = new MomentsSeen();
            // (A career from before there were any begins here, and not with all that it has missed.)
            if (d.Career.Stage != "camp" || d.Career.CampGames > 0)
            {
                foreach (var old in Enumerable.Range(0, 60).Select(_ => Moments.Next(d, _seen)).TakeWhile(m => m != null)) Moments.Take(d, _seen, old);
                Moments.Take(d, _seen, null);
                _seen.Day = -100;
            }
            return _seen;
        }

        /// <summary>He's on a page where something may come first: is there anything?</summary>
        private void Moment()
        {
            if (_still != null || !Resting || _after != null || Data is not { } d) return;
            if (_coming.Count > 0)
            {
                NextStill(); // (what was still to come when he was taken to the ice)
                return;
            }
            var seen = SeenSoFar(d);
            // (Whatever can't wait comes in one go; of the others there's never more than one.)
            var all = new List<Moment>();
            do
            {
                if (Moments.Next(d, seen) is not { } m) break;
                all.Add(m);
                Moments.Take(d, seen, m);
            }
            while (all[all.Count - 1].Weight >= Moments.Once && all.Count < 5);
            if (all.Count == 0) Moments.Take(d, seen, null);
            KeepSeen(seen);
            all.ForEach(Show);
        }

        private void KeepSeen(MomentsSeen seen)
        {
            try
            {
                File.WriteAllText(SeenFile, seen.Write());
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning($"What he has seen couldn't be kept: {e.Message}");
            }
        }

        /// <summary>Show this one now.</summary>
        public void Show(Moment m)
        {
            _coming.Enqueue(m);
            // A trade is a call, and then a hook in another room.
            if (m.Kind == "phone" && Data is { } d) _coming.Enqueue(new Moment { Kind = "sweater", Team = m.Team, Title = d.Team.City, Text = $"Number {Words.N(d.Number)}, between two men you've only ever hit." });
            if (_still == null) NextStill();
        }

        /// <summary>One that's filmed. False when there's nothing to film it with.</summary>
        private bool OnTheIce(Moment m)
        {
            if (Staged == null) return false;
            if (m.Kind == "net")
            {
                ReadReel();
                var (file, _) = _reel.FirstOrDefault(x => x.Info.Kind == "goal");
                if (file == null) return false;
                Staged(m, file);
                return true;
            }
            var scene = League.CareerScene(m.Kind == "banner" ? m.Team : null);
            Do(scene, () =>
            {
                // (Whoever isn't dressed tonight isn't in it to be filmed: then it's only read.)
                if (m.With != null && !scene.Result.Contains($"\"{m.With}\"")) NextStill();
                else Staged(m, scene.Result);
            });
            return true;
        }

        /// <summary>What he walks out to tonight's game with, if it's one that counts.</summary>
        private Moment? WalkOut()
        {
            if (Data is not { } d) return null;
            var seen = SeenSoFar(d);
            var m = Moments.Walk(d, seen);
            KeepSeen(seen);
            return m;
        }

        private void NextStill()
        {
            Clear();
            if (_coming.Count == 0 || Data is not { } d)
            {
                _body.SetEnabled(!_busy);
                Land();
                return;
            }
            var m = _coming.Dequeue();
            if (m.Kind is "net" or "cup" or "skate" or "banner" or "talk" or "office")
            {
                if (OnTheIce(m)) return;
                NextStill();
                return;
            }
            Showing = m;
            _body.SetEnabled(false);
            _still = Root.Press("", () =>
            {
                if (_stillFor > 0.5f) NextStill();
            }, "moment first");
            _still.name = "still";
            _stage = _still.Box($"still-stage still-{m.Kind}");
            _still.Box("still-edge");
            _shade = _still.Box("film-black");
            _still.Box("film-bar top");
            var foot = _still.Box("film-bar bottom");
            var words = foot.Box("film-words");
            words.Text(m.Title, "film-title");
            words.Text(m.Text, "film-when");
            var skip = foot.Box("film-skip");
            if (Device.Pad) skip.Hint(PadKeys.A, "Go on");
            else skip.Text("Click to go on", "hint-words");
            (_stillAge, _stillFor) = (0, 0);
            _moves = null;
            switch (m.Kind)
            {
                case "sheet": Board(_stage, d, m); break;
                case "paper": Paper(_stage, d, m); break;
                case "draft": DraftDay(_stage, d); break;
                case "tv": Television(_stage, d); break;
                case "phone": Phone(_stage, d); break;
                case "letter": Letter(_stage, d, m); break;
                case "bus": Bus(_stage, d); break;
                case "lights": Lights(_stage); break;
                default: Stall(_stage, d, m); break;
            }
            _still.schedule.Execute(() => _still?.Focus());
        }

        private void Clear()
        {
            Showing = null;
            _still?.RemoveFromHierarchy();
            (_still, _stage, _shade, _moves, _printing) = (null, null, null, null, null);
            _near?.Dispose();
            _near = null;
            if (_printed != null) Room.Drop(_printed);
            _printed = null;
        }

        /// <summary>B: past this one and whatever comes after it.</summary>
        private bool Enough()
        {
            if (_still == null) return false;
            _coming.Clear();
            NextStill();
            return true;
        }

        private void StillTick(float dt)
        {
            if (_still == null || _stage == null) return;
            _stillFor += dt;
            // (Nothing moves until there's a picture to look at, but nobody waits for ever.)
            if (_near != null && _stillFor < 6)
            {
                if (_near.Step() && _near.Picture is RenderTexture p) _stage.style.backgroundImage = Background.FromRenderTexture(p);
                if (_near.Picture == null) return;
            }
            if (_printing != null)
            {
                if (!_printing.IsCompleted) return;
                if (!_printing.IsFaulted) _stage.style.backgroundImage = Background.FromTexture2D(_printed = Designs.Picture(_printing.Result, "Letter"));
                _printing = null;
            }
            _stillAge += dt;
            _shade!.style.opacity = Mathf.Clamp01(1 - _stillAge / 0.7f);
            _moves?.Invoke(_stillAge);
        }

        // ------------------------------------------------------------------ moving things

        private static float Ease(float t) => Mathf.SmoothStep(0, 1, Mathf.Clamp01(t));

        /// <summary>The camera goes slowly in on a point of the picture (0 to 1 each way).</summary>
        private static void Push(VisualElement e, float age, float from, float to, float seconds, float x = 0.5f, float y = 0.5f)
        {
            var k = 1 - Mathf.Exp(-2.2f * age / seconds);
            e.style.transformOrigin = new TransformOrigin(Length.Percent(x * 100), Length.Percent(y * 100));
            e.style.scale = new Scale(Vector3.one * Mathf.Lerp(from, to, k));
        }

        // ------------------------------------------------------------------ a stall

        /// <summary>His sweater on its hook, in whoever's room it is; or the place of somebody who has gone.</summary>
        private void Stall(VisualElement on, CareerPage d, Moment m)
        {
            var gone = m.Kind == "stall";
            (on.style.top, on.style.bottom) = (Length.Percent(6), Length.Percent(-6)); // the names are under the black otherwise
            // The man it's about is in the middle, and the next in the room on both sides of him.
            var numbers = d.Mates.Select((p, i) => (p.Name, Words.N(2 + (i * 17 + 9) % 88))).ToList();
            var men = new List<(string, string)> { gone ? (m.Name, "") : (d.Me.LastName, Number(d)) };
            men.AddRange(numbers.Where(x => x.Name != m.Name));
            _near = new Room();
            _near.Want(new RoomView { From = gone ? "empty" : "stall", Team = d.Team, Men = men });
            _moves = age => Push(on, age, 1.02f, 1.14f, 14, 0.5f, gone ? 0.42f : 0.5f);
        }

        // ------------------------------------------------------------------ the board with the lines

        private void Board(VisualElement on, CareerPage d, Moment m)
        {
            var board = on.Box("lines-board");
            var head = board.Box("board-head");
            head.Text(d.Team.City, "board-team");
            head.Text(d.Opponent != null ? (d.Home ? $"vs {d.Opponent.City}" : $"at {d.Opponent.City}") : "", "board-game");
            var rows = board.Box("board-rows");
            var places = new Dictionary<string, VisualElement>();
            var his = d.Career.PlayerId;
            void Line(VisualElement into, string slot, string label, List<(string Id, string Name)> men, int across)
            {
                var row = into.Box("board-line");
                row.Text(label, "board-slot");
                for (var i = 0; i < across; i++)
                {
                    var place = row.Box("board-place");
                    if (i < men.Count && men[i].Id != his) place.Text(men[i].Name, "strip-name");
                    else if (i < men.Count) places[slot] = place;
                }
                // (Where he was: past the end of the line, where strips wait.)
                if (!places.ContainsKey(slot)) places[slot] = row.Box("board-place waits");
            }
            var (left, right) = (rows.Box("board-half wide"), rows.Box("board-half"));
            foreach (var (slot, men) in d.Sheet) Line(slot[0] == 'L' ? left : right, slot, slot[1..], men, slot[0] == 'L' ? 3 : 2);
            var out_ = right.Box("board-line board-out");
            out_.Text("Not tonight", "board-slot out");
            places["scratch"] = out_.Box("board-place waits");
            var strip = board.Text(d.Me.LastName, "strip-name his");
            var clicked = false;
            _moves = age =>
            {
                Push(on, age, 1, 1.05f, 9);
                if (!places.TryGetValue(m.From, out var from) || !places.TryGetValue(m.To, out var to)) return;
                var (a, b) = (board.WorldToLocal(from.worldBound.position), board.WorldToLocal(to.worldBound.position));
                if (float.IsNaN(a.x) || float.IsNaN(b.x)) return;
                // Lifted, carried and put down.
                var t = Ease((age - 1.5f) / 0.9f);
                var at = Vector2.Lerp(a, b, t);
                var up = Mathf.Sin(t * Mathf.PI);
                strip.style.left = at.x;
                strip.style.top = at.y - up * 18;
                strip.style.width = Mathf.Lerp(from.resolvedStyle.width, to.resolvedStyle.width, t);
                strip.style.scale = new Scale(Vector3.one * (1 + up * 0.12f));
                strip.style.rotate = new Rotate(Angle.Degrees(up * -3 + t * -1.1f));
                if (t < 1 || clicked) return;
                clicked = true;
                Ui.Pressed?.Invoke();
            };
        }

        // ------------------------------------------------------------------ the paper

        private void Paper(VisualElement on, CareerPage d, Moment m)
        {
            var paper = on.Box("paper");
            var top = paper.Box("paper-top");
            top.Text(Words.Date(d.Year, d.Career.Games.Count > 0 ? d.Career.Games[^1].Day : 0), "paper-small");
            top.Text("Sports", "paper-small");
            paper.Text("The Morning Skate", "paper-mast");
            paper.Text(m.Title, "paper-head");
            var under = paper.Box("paper-under");
            var picture = under.Box("paper-picture");
            // His own face: it's his cutting.
            Portrait(picture);
            var words = under.Box("paper-words");
            if (m.Name != "") words.Text($"By {m.Name}", "paper-by");
            words.Text(m.Text, "paper-lead");
            // The rest of it is there and nobody reads it.
            var rest = words.Box("paper-columns");
            var dice = new System.Random(m.Title.Length);
            for (var c = 0; c < 2; c++)
            {
                var column = rest.Box("paper-column");
                for (var i = 0; i < 11; i++) column.Box("paper-line").style.width = Length.Percent(i % 5 == 4 ? 40 + dice.Next(30) : 92 + dice.Next(8));
            }
            _moves = age =>
            {
                paper.style.rotate = new Rotate(Angle.Degrees(-2.2f + age * 0.05f));
                Push(on, age, 1.0f, 1.09f, 12, 0.5f, 0.35f);
            };
        }

        // ------------------------------------------------------------------ a television, and a telephone

        /// <summary>The light of a television on the wall behind it.</summary>
        private static VisualElement Glow(VisualElement on)
        {
            var glow = on.Box("bus-lights");
            glow.generateVisualContent += ctx =>
            {
                var (p, mid) = (ctx.painter2D, glow.contentRect.size / 2);
                for (var i = 0; i < 22; i++)
                {
                    var (w, h, r) = (640 + i * 22f, 350 + i * 20f, 40 + i * 14f);
                    p.fillColor = new Color(0.22f, 0.38f, 0.72f, 0.018f);
                    p.BeginPath();
                    p.Arc(mid + new Vector2(w - r, h - r), r, 0, 90);
                    p.Arc(mid + new Vector2(r - w, h - r), r, 90, 180);
                    p.Arc(mid + new Vector2(r - w, r - h), r, 180, 270);
                    p.Arc(mid + new Vector2(w - r, r - h), r, 270, 360);
                    p.ClosePath();
                    p.Fill();
                }
            };
            return glow;
        }

        private void Television(VisualElement on, CareerPage d)
        {
            var glow = Glow(on);
            var set = on.Box("tv");
            var head = set.Box("tv-head");
            head.Text("Deadline day", "tv-title");
            var clock = head.Text("", "tv-clock");
            head.Text("Mute", "tv-mute");
            var list = set.Box("tv-list");
            var news = d.Wire.Take(6).Select(x => (x, false)).ToList();
            if (d.Career.Life?.Clocks.Any(x => x.Id == "trade") == true) news.Insert(Math.Min(2, news.Count), ($"{d.Team.City} are taking calls on {d.Me.FirstName} {d.Me.LastName}", true));
            var rows = new List<VisualElement>();
            foreach (var (text, his) in news)
            {
                var row = list.Box("tv-row" + (his ? " his" : ""));
                row.Text(his ? "Talk" : "Trade", "tv-kind");
                row.Text(text, "tv-text");
                row.style.opacity = 0;
                rows.Add(row);
            }
            var tick = set.Box("tv-ticker").Text(string.Join("     ", d.Teams.Values.OrderBy(t => t.City, StringComparer.Ordinal).Select(t => t.City.ToUpperInvariant())), "tv-ticking");
            _moves = age =>
            {
                Push(on, age, 1, 1.06f, 14);
                clock.text = $"2:{41 + (int)(age / 4) % 19:00}";
                for (var i = 0; i < rows.Count; i++) rows[i].style.opacity = Mathf.Clamp01((age - 0.8f - i * 1.15f) * 5);
                tick.style.translate = new Translate(-age * 70, 0);
                // The light of it on the wall changes with the picture.
                glow.style.opacity = 0.55f + 0.25f * Mathf.PerlinNoise(age * 2.3f, 0.4f);
            };
        }

        /// <summary>The same television, two summers ago: every name there is, faster and faster, and then there are none left.</summary>
        private void DraftDay(VisualElement on, CareerPage d)
        {
            var picked = d.Me.Draft != null;
            var last = picked ? (int)d.Class[^1].Pick : 224;
            // (Three names don't take as long to read out as sixty.)
            const float From = 1.2f;
            var Read = Mathf.Min(8.5f, 1.6f + d.Class.Count * 0.9f);
            var glow = Glow(on);
            var set = on.Box("tv");
            var head = set.Box("tv-head");
            head.Text("The draft", "tv-title");
            var round = head.Text("Round 1", "tv-clock");
            var list = set.Box("tv-list");
            var rows = d.Class.Select((x, i) =>
            {
                var row = list.Box("tv-row" + (picked && i == d.Class.Count - 1 ? " his" : ""));
                row.Text(Words.N(x.Pick), "tv-kind");
                row.Text($"{x.Team} take {x.Name}", "tv-text");
                row.Show(false);
                return row;
            }).ToList();
            var over = list.Box("tv-row");
            over.Text("That's everybody. Good night.", "tv-text");
            over.Show(false);
            var clock = set.Box("tv-ticker").Text("Any minute now", "tv-left");
            _moves = age =>
            {
                Push(on, age, 1, 1.12f, 16);
                var t = Mathf.Clamp01((age - From) / Read);
                // (The first ones are read out one at a time. After that it's a list.)
                var pace = rows.Count < 8 ? t : Mathf.Pow(t, 2.1f);
                var at = age < From ? -1 : Mathf.Min(rows.Count - 1, (int)(pace * rows.Count));
                var done = !picked && age > From + Read + 0.7f;
                // The newest is at the bottom, and seven of them fit.
                for (var i = 0; i < rows.Count; i++) rows[i].Show(!done && i <= at && i > at - 7);
                over.Show(done);
                glow.style.opacity = (done ? 0.45f : 0.6f) + (done ? 0.05f : 0.25f) * Mathf.PerlinNoise(age * 2.3f, 0.4f);
                round.text = done ? "" : $"Round {1 + (int)(d.Class[Mathf.Max(0, at)].Pick - 1) / 32}";
                clock.text = done ? "" : at < 0 ? "Any minute now" : picked && at == rows.Count - 1 ? "" : $"{Mathf.Max(0, 224 - (int)d.Class[at].Pick)} still to come";
            };
        }

        private void Phone(VisualElement on, CareerPage d)
        {
            on.Box("phone-table");
            var phone = on.Box("phone");
            phone.Text("6:12", "phone-time");
            phone.Text(d.Career.Life?.Names.Or("gm", "The office") ?? "The office", "phone-who");
            phone.Text("calling", "phone-what");
            var keys = phone.Box("phone-keys");
            keys.Box("phone-key no");
            keys.Box("phone-key yes");
            _moves = age =>
            {
                Push(on, age, 1, 1.12f, 12);
                // It walks about on the table: twice, and a pause.
                var beat = age % 2.6f;
                var on_ = beat < 0.55f || beat is > 0.8f and < 1.35f;
                phone.style.translate = new Translate(on_ ? Mathf.Sin(age * 190) * 2.2f : 0, 0);
                phone.style.rotate = new Rotate(Angle.Degrees(-7 + (on_ ? Mathf.Sin(age * 160) * 0.35f : 0)));
            };
        }

        // ------------------------------------------------------------------ a letter

        /// <summary>The front of his sweater from as near as you'd hold it, with a piece of felt sewn on that wasn't there.</summary>
        private void Letter(VisualElement on, CareerPage d, Moment m)
        {
            var design = Room.DesignOf(d.Team);
            var kit = new Kit(Designs.Parts, design, design.Home, d.Team.Name);
            var artist = new Artist(Designs.Parts, design.Palette);
            var crest = design.Home.Jersey.Crest;
            // On his left, over the crest: the picture is the cloth round it.
            var (cx, cy) = (Kit.Front + 12.5, Math.Max(6, crest.Y - crest.Size * 0.42 - 1.2));
            const double wide = 32, high = 18, Down = 7.6;
            var (x, y) = (cx - 22, cy - Down);
            static void Cloth(Raster r, Drawing body, double x, double y) => r.Draw(body, -x * r.W / wide, -y * r.H / high, body.W * r.W / wide, body.H * r.H / high, 0, 0, r.W);
            // (What it's sewn on: the cloth as it is there, whatever it's made up of.)
            var body = kit.Body();
            var bare = new Raster(64, 36);
            Cloth(bare, body, x, y);
            var cloth = bare.Average(0.62, 0.32, 0.76, 0.53);
            var (felt, edge) = Tone.Luminance(cloth) < 0.4 ? ("#f4f6fa", design.Palette.FirstOrDefault(c => Tone.Apart(Tone.Parse(c), cloth) > 0.25) ?? "#14171b") : (design.Palette.OrderBy(c => Tone.Luminance(Tone.Parse(c))).First(), "#f4f6fa");
            var (path, width) = artist.Write(m.Name, "oswald", 6, 0);
            const double tall = 5;
            var k = tall / 100;
            var shape = path.Mapped(new Affine(k, 0, 0, k, 22 - width * k / 2, Down - tall / 2));
            var letter = new List<DrawItem> { new DrawItem { Path = shape, Fill = Match.Design.Paint.Plain(felt) } };
            var patch = new Drawing(wide, high);
            patch.Items.AddRange(artist.Around(letter, new DesignLine { Color = edge, Width = 0.5 }));
            patch.Items.AddRange(letter);
            for (var i = 0; i < patch.Items.Count; i++) patch.Items[i].Sewn = patch.Items[i].SewnLine = Needle.Twill + (i < patch.Items.Count - 1 ? 0 : Needle.Layer);
            var (sewn, felted) = (Needle.Sew(body), Needle.Sew(patch));
            _printing = Work.Run(() =>
            {
                var r = new Raster(1920, 1080) { Cloth = new byte[1920 * 1080] };
                Cloth(r, sewn, x, y);
                r.Draw(felted, 0, 0, r.W, r.H);
                Knit(r);
                r.Cloth = null; // (or it goes into the picture, as what you can see through)
                return r;
            });
            _moves = age => Push(on, age, 1.05f, 1.6f, 9, 0.69f, 0.422f);
        }

        /// <summary>The cloth under it all: rows of stitches, and light from one side.</summary>
        private static void Knit(Raster r)
        {
            for (var y = 0; y < r.H; y++)
                for (var x = 0; x < r.W; x++)
                {
                    var i = (y * r.W + x) * 4;
                    var sewn = r.Cloth![y * r.W + x] > 40;
                    var stitch = sewn ? 0.97 + 0.03 * Math.Sin((x + y) * 0.9) : 0.86 + 0.14 * Math.Sin(x * 0.62 + Math.Sin(y * 0.62) * 0.9) * Math.Sin(y * 0.62);
                    var fold = 1 + 0.10 * Math.Sin(x * 0.0041 + y * 0.0019 + 1.1) + 0.06 * Math.Sin(x * 0.0093 - y * 0.0046);
                    var light = stitch * fold * (1.08 - 0.5 * Math.Pow(Math.Abs(x / (double)r.W - 0.72), 1.4) - 0.22 * y / r.H);
                    for (var c = 0; c < 3; c++) r.Pixels[i + c] = (byte)Math.Max(0, Math.Min(255, r.Pixels[i + c] * light + 13 * stitch * fold));
                }
        }

        // ------------------------------------------------------------------ a bus at night

        private void Bus(VisualElement on, CareerPage d)
        {
            var outside = on.Box("bus-outside");
            var glass = outside.Box("bus-lights");
            var face = outside.Box("bus-face");
            Portrait(face);
            on.Box("bus-pillar left");
            on.Box("bus-pillar right");
            on.Box("bus-seat");
            var dice = new System.Random((int)d.Number + 5);
            var lamps = Enumerable.Range(0, 34).Select(i =>
            {
                var far = (float)dice.NextDouble();
                var c = dice.Next(5) switch { 0 => new Color(1, 0.32f, 0.22f), 1 => new Color(0.75f, 0.88f, 1), _ => new Color(1, 0.72f, 0.38f) };
                return (X: (float)dice.NextDouble(), Y: 0.40f + (1 - far) * 0.30f * (float)dice.NextDouble() + far * 0.02f, R: Mathf.Lerp(46, 9, far), Speed: Mathf.Lerp(0.34f, 0.035f, far), Colour: c);
            }).ToArray();
            var now = 0f;
            glass.generateVisualContent += ctx =>
            {
                var (p, size) = (ctx.painter2D, glass.contentRect.size);
                foreach (var l in lamps)
                {
                    var x = (Mathf.Repeat(l.X - now * l.Speed, 1.2f) - 0.1f) * size.x;
                    // Out of focus: a disc a little brighter at its rim.
                    for (var ring = 0; ring < 3; ring++)
                    {
                        p.fillColor = new Color(l.Colour.r, l.Colour.g, l.Colour.b, 0.11f);
                        p.BeginPath();
                        p.Arc(new Vector2(x, l.Y * size.y), l.R * (1.12f - ring * 0.12f), 0, 360);
                        p.Fill();
                    }
                }
            };
            _moves = age =>
            {
                now = age;
                glass.MarkDirtyRepaint();
                on.style.translate = new Translate(0, (Mathf.PerlinNoise(age * 3.1f, 0.2f) - 0.5f) * 5);
                Push(on, age, 1.03f, 1.08f, 14);
                // (A lamp goes by, and there he is in the window.)
                face.style.opacity = 0.16f + 0.22f * Mathf.Pow(Mathf.PerlinNoise(age * 0.9f, 3.3f), 2);
            };
        }

        // ------------------------------------------------------------------ looking up

        /// <summary>On his back on the ice: the lamps in the roof, twice over, until they come together.</summary>
        private void Lights(VisualElement on)
        {
            var roof = on.Box("bus-lights");
            var now = 0f;
            roof.generateVisualContent += ctx =>
            {
                var (p, size) = (ctx.painter2D, roof.contentRect.size);
                var apart = 95 * Mathf.Exp(-now * 0.38f) + 6 * Mathf.Sin(now * 1.3f);
                var blur = 1 + 1.3f * Mathf.Exp(-now * 0.45f);
                for (var eye = -1; eye <= 1; eye += 2)
                    for (var row = 0; row < 4; row++)
                        for (var k = 0; k < 7; k++)
                        {
                            var at = new Vector2((k - 3) * (0.135f + row * 0.014f) * size.x, (row - 1.5f) * 0.235f * size.y);
                            var roll = 0.12f * Mathf.Sin(now * 0.5f) + 0.1f;
                            at = new Vector2(at.x * Mathf.Cos(roll) - at.y * Mathf.Sin(roll), at.x * Mathf.Sin(roll) + at.y * Mathf.Cos(roll)) + size / 2 + new Vector2(eye * apart, eye * apart * 0.18f);
                            for (var ring = 0; ring < 16; ring++)
                            {
                                // (Many thin ones: light falls off, it hasn't an edge.)
                                var wide = 1 - ring / 16f;
                                p.fillColor = new Color(1, 0.96f, 0.88f, Mathf.Lerp(0.2f, 0.004f, Mathf.Sqrt(wide)));
                                p.BeginPath();
                                p.Arc(at, blur * (14 + 92 * wide * wide), 0, 360);
                                p.Fill();
                            }
                        }
            };
            _moves = age =>
            {
                now = age;
                roof.MarkDirtyRepaint();
                // His eyes close, and open again.
                var shut = Mathf.Max(Mathf.Clamp01(1 - Mathf.Abs(age - 2.1f) / 0.5f), Mathf.Clamp01(1 - Mathf.Abs(age - 4.3f) / 0.3f));
                _shade!.style.opacity = Mathf.Max(Mathf.Clamp01(1 - age / 1.4f), shut * 0.96f);
            };
        }
    }
}
