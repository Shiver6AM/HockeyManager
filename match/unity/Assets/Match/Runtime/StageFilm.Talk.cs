#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.Design;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>
    /// Two of them in the dressing room, in their stalls, still in their gear. Our faces can't say words, so while somebody's talking the
    /// picture is over his shoulder, on whoever has to hear it; and when he has said it, on him, waiting.
    /// </summary>
    public sealed partial class StageFilm
    {
        public sealed class Talk
        {
            /// <summary>Who he's talking with, and his place in the match.</summary>
            public string WithId = "";
            internal int With = -1;
            public string Title = "";
            /// <summary>What's said, and whether it's the other man who says it.</summary>
            public List<(bool His, string Text)> Lines = new List<(bool, string)>();
        }

        /// <summary>What's written under it now, when that changes as it goes.</summary>
        public (string Title, string Text)? Line { get; private set; }

        private const float Opens = 2.8f, Ends = 2.6f, Bay = 0.96f, Bench = 0.47f;
        private readonly Talk _talk;
        private readonly List<(float From, float To, bool His, string Text)> _said = new List<(float, float, bool, string)>();
        private readonly List<Mesh> _hung = new List<Mesh>();
        // How each of them sits now: trunk, head, how far it hangs, how far he's bent, how much his hand talks, and how gladly he looks.
        private readonly float[,] _sits = new float[2, 5], _goes = new float[2, 5];

        /// <summary>As long as it takes to read, and never so long that anybody waits for the end of it.</summary>
        private float Plan()
        {
            var at = Opens;
            foreach (var (his, text) in _talk.Lines)
            {
                var takes = Mathf.Clamp(1.3f + text.Length / 15f, 2.6f, 9.5f);
                _said.Add((at, at + takes, his, text));
                at += takes + 0.35f;
            }
            return Mathf.Min(at + Ends, 38);
        }

        /// <summary>Beside each other on the bench, each turned a little to the other.</summary>
        private (Vector3, Vector3, Vector3) Place(int k)
        {
            var turn = (k == 0 ? 1 : -1) * 17 * Mathf.Deg2Rad;
            return (new Vector3(TunnelX + k * Bay, 0, 0.27f), new Vector3(Mathf.Sin(turn), 0, Mathf.Cos(turn)), Vector3.zero);
        }

        /// <summary>Which line is being said, or -1.</summary>
        private int Now => _said.FindIndex(l => Age >= l.From - 0.15f && Age < l.To);

        private void Seated(float dt)
        {
            var now = Now;
            var his = now >= 0 && _said[now].His;
            var waits = _said.Count > 0 && Age >= _said[^1].To;
            var desk = Kind == "office";
            if (_boss != null)
            {
                _boss.Draw(_boss.Root.position, -Math.PI / 2, new MotionInput { Blade = _boss.Root.position + new Vector3(-0.1f, 0, -0.55f), Dt = Mathf.Max(dt, 1e-4f) });
                _boss.Marker.gameObject.SetActive(false);
                var beat = Mathf.Repeat(Age + 1.3f, 3.9f);
                _boss.Model.Head.Blink(beat < 0.16f ? Mathf.Sin(beat / 0.16f * Mathf.PI) : 0);
            }
            for (var k = 0; k < 2; k++)
            {
                var side = k == 0 ? 1 : -1; // the other one's on this side of him
                var says = k == 1 && his;
                // Nobody stares at the man beside him the whole time: he looks down at his hands, and up again when it matters.
                var away = Mathf.PerlinNoise(Age * 0.42f, k * 7.3f + _him) > (k == 0 ? now >= 0 ? 0.66f : 0.50f : says ? 0.58f : 0.42f);
                var looks = !away && Age > (k == 0 ? Opens - 0.6f : Opens - 1.5f) || waits;
                Span<float> to = stackalloc float[]
                {
                    desk ? side * 2 : side * (looks ? 16 : 5), desk ? looks ? 0 : side * 9 : side * (looks ? 40 : 6), looks ? 2 : 27, desk ? k == 0 ? 0.45f : says ? 0.25f : 0.4f : k == 0 ? 0.85f : says ? 0.45f : 0.75f,
                    says && !away ? 0.5f + 0.5f * Mathf.PerlinNoise(Age * 0.8f, 3.1f) : 0,
                };
                for (var j = 0; j < to.Length; j++)
                {
                    if (dt <= 0) (_sits[k, j], _goes[k, j]) = (to[j], 0);
                    else _sits[k, j] = Mathf.SmoothDamp(_sits[k, j], to[j], ref _goes[k, j], j == 0 ? 0.45f : j < 3 ? 0.24f : 0.5f, 400, dt);
                }
                // (A nod now and then from whoever's listening.)
                var nod = looks && !says && now >= 0 ? 4 * Mathf.Max(0, Mathf.Sin(Age * 5.2f)) * Mathf.InverseLerp(0.62f, 0.75f, Mathf.PerlinNoise(Age * 0.6f, 11 + k)) : 0;
                var f = Sitter(k);
                f.Motion.Sit(Age + k * 2.1f, _sits[k, 0], _sits[k, 1], _sits[k, 2] + nod, _sits[k, 3], _sits[k, 4]);
                f.Model.Head.Gaze(looks ? new Vector2(desk ? 0 : side * 0.75f, 0) : new Vector2(0, -0.6f));
                f.Model.Head.Scowl(k == 0 ? 0.25f : 0.15f);
            }
        }

        /// <summary>Him, and whoever he's with.</summary>
        public SkaterFigure Sitter(int k) => k == 0 ? _view.Figure(_him) : _boss ?? _view.Figure(_talk.With);
        private SkaterFigure? _boss;

        /// <summary>The same across a desk. The camera stays on one side of them, so that each keeps to his side of the picture.</summary>
        private void Across(Camera camera, float dt, bool film)
        {
            (Buzz, Cheer) = (0, 0);
            Black = Mathf.Clamp01(Mathf.Max(1 - Age / 1.1f, (Age - (Seconds - 1.1f)) / 0.9f));
            var now = Now;
            var waits = _said.Count > 0 && Age >= _said[^1].To;
            Line = (_talk.Title, now >= 0 ? _said[now].Text : waits ? _said[^1].Text : "");
            var (his, coach) = (Head, _boss!.Model.Where(Bone.Head));
            var middle = new Vector3(TunnelX + 0.1f, 1.02f, 0.85f);
            Watched = middle;
            if (!film) return;
            var bob = new Vector3(0, 0.005f * Mathf.Sin(Age * 1.3f), 0.006f * Mathf.Sin(Age * 0.9f));
            if (Age < Opens - 0.15f) Shoot(camera, 0, middle + new Vector3(-2.35f + Age * 0.05f, 0.38f, -0.25f), middle, 50, 60, dt);
            else if (now >= 0 && _said[now].His)
            {
                Watched = his;
                Shoot(camera, 1 + now * 4, coach + new Vector3(-0.42f, 0.10f, 0.42f) + bob, his + new Vector3(0.04f, -0.10f, 0), 28, 30, dt);
            }
            else if (now >= 0) Shoot(camera, 2 + now * 4, middle + new Vector3(-2.2f, 0.25f, 0.35f), middle + new Vector3(0, 0.12f, 0), 42, 60, dt);
            else if (waits)
            {
                Watched = coach;
                Shoot(camera, 900, his + new Vector3(-0.42f, 0.12f, -0.45f) + bob, coach + new Vector3(0.04f, -0.10f, 0), 28 - (Age - _said[^1].To) * 0.7f, 30, dt);
            }
            else if (_cut > 0) Shoot(camera, _cut, _eye, _look, camera.fieldOfView, 60, dt);
        }

        private void Between(Camera camera, float dt, bool film)
        {
            (Buzz, Cheer) = (0, 0);
            Black = Mathf.Clamp01(Mathf.Max(1 - Age / 1.1f, (Age - (Seconds - 1.1f)) / 0.9f));
            var now = Now;
            Line = (_talk.Title, now >= 0 ? _said[now].Text : _said.Count > 0 && Age >= _said[^1].To ? _said[^1].Text : "");
            var (his, other) = (Head, _view.Figure(_talk.With).Model.Where(Bone.Head));
            Watched = his;
            if (!film) return;
            var bob = new Vector3(0.006f * Mathf.Sin(Age * 0.9f), 0.005f * Mathf.Sin(Age * 1.3f), 0);
            var middle = new Vector3(TunnelX + Bay / 2, 0.98f, 0.3f);
            if (Age < Opens - 0.15f)
            {
                Watched = middle;
                Shoot(camera, 0, middle + new Vector3(-0.75f + Age * 0.03f, 0.30f, 3.15f - Age * 0.05f), middle, 36, 60, dt);
            }
            // Over his shoulder, on you.
            else if (now >= 0 && _said[now].His) Shoot(camera, 1 + now * 4, other + new Vector3(0.42f, 0.10f, 0.52f) + bob, his + new Vector3(0.10f, -0.05f, 0.05f), 33, 30, dt);
            else if (now >= 0)
            {
                Watched = middle;
                Shoot(camera, 2 + now * 4, middle + new Vector3(0.95f, 0.22f, 2.3f), middle + new Vector3(0, 0.08f, 0), 32, 60, dt);
            }
            else if (_said.Count > 0 && Age >= _said[^1].To)
            {
                // He has said it. It's your turn.
                Watched = other;
                Shoot(camera, 900, his + new Vector3(-0.40f, 0.10f, 0.50f) + bob, other + new Vector3(-0.08f, -0.05f, 0.05f), 31 - (Age - _said[^1].To) * 0.7f, 30, dt);
            }
            else if (_cut > 0) Shoot(camera, _cut, _eye, _look, camera.fieldOfView, 60, dt);
        }

        // ------------------------------------------------------------------ the room

        private void Hats()
        {
            foreach (var i in new[] { _him, _talk.With })
            {
                if (i < 0) continue;
                var man = _view.Figure(i).Model;
                man.Bare(false);
                man.Head.Settle(false);
                man.Face(Look.Of(_m.Players[i].Setup));
                man.Stick.gameObject.SetActive(true);
            }
            foreach (var mesh in _hung)
                if (Application.isPlaying) UnityEngine.Object.Destroy(mesh);
                else UnityEngine.Object.DestroyImmediate(mesh);
        }

        /// <summary>A row of stalls in the club's colour, whoever's not here hung up in his: a bench, a shelf with a helmet on it, and one good lamp.</summary>
        private void Stalls(TeamKit kit)
        {
            Bareheaded(_him);
            Bareheaded(_talk.With);
            Color.RGBToHSV(kit.Cloth, out var h, out var s, out var v);
            var paint = Mats.Hard(Color.HSVToRGB(h, s * 0.9f, Mathf.Clamp(v, 0.14f, 0.34f)), 0.25f);
            var wood = Mats.Hard(new Color(0.30f, 0.20f, 0.13f), 0.38f);
            var dark = Mats.Hard(new Color(0.16f, 0.11f, 0.08f), 0.34f);
            var floor = Mats.Hard(new Color(0.07f, 0.072f, 0.08f), 0.10f);
            var plaster = Mats.Hard(new Color(0.55f, 0.55f, 0.54f), 0.08f);
            var steel = Mats.Hard(new Color(0.6f, 0.61f, 0.63f), 0.6f, 0.8f);
            void Box(string name, Material? m, float x0, float x1, float y0, float y1, float z0, float z1)
            {
                var o = Shapes.Primitive(PrimitiveType.Cube, name, _set.transform, m);
                o.transform.localPosition = new Vector3(TunnelX + (x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2);
                o.transform.localScale = new Vector3(x1 - x0, y1 - y0, z1 - z0);
            }
            const float left = -4.5f * Bay, right = 5.5f * Bay, high = 2.7f;
            Box("Floor", floor, left - 0.5f, right + 0.5f, -0.05f, 0, -0.3f, 6);
            Box("Roof", plaster, left - 0.5f, right + 0.5f, high, high + 0.1f, -0.3f, 6);
            Box("Wall", plaster, left - 0.5f, right + 0.5f, 0, high, -0.35f, -0.22f);
            Box("End", plaster, left - 0.6f, left, 0, high, -0.3f, 6);
            Box("Other end", plaster, right, right + 0.6f, 0, high, -0.3f, 6);
            Box("Band", paint, left, left + 0.012f, 1.25f, 1.7f, -0.3f, 6);
            Box("Other band", paint, right - 0.012f, right, 1.25f, 1.7f, -0.3f, 6);
            Box("Back", paint, left, right, 0, 2.3f, -0.22f, -0.18f);
            Box("Seat", wood, left, right, Bench - 0.05f, Bench, -0.18f, 0.50f);
            Box("Skirt", dark, left, right, 0, Bench - 0.05f, 0.30f, 0.33f);
            Box("Shelf", wood, left, right, 1.78f, 1.815f, -0.18f, 0.26f);
            Box("Top", wood, left, right, 2.28f, 2.32f, -0.18f, 0.30f);
            Box("Rail", steel, left, right, 1.70f, 1.715f, 0.01f, 0.025f);
            for (var k = -4; k <= 6; k++)
            {
                var x = (k - 0.5f) * Bay;
                Box("Side", wood, x - 0.018f, x + 0.018f, Bench, 2.3f, -0.18f, 0.20f);
            }
            // Whoever has gone home already.
            var gone = _m.Players.Where(p => p.Side == _m.Players[_him].Side && !p.IsGoalie && p.Index != _him && p.Index != _talk.With).Select(p => p.Index).ToList();
            var at = 0;
            for (var bay = -4; bay <= 5 && at < gone.Count; bay++)
            {
                var man = _view.Figure(gone[at++]);
                var stand = new Vector3(TunnelX + bay * Bay, 0, -0.02f);
                if (bay is not (0 or 1)) Hung(man, stand, new Vector3(0.92f, 1, 0.45f), 0.06f, w => w == "Jersey");
                if (bay is not 1) Hung(man, stand + new Vector3(0.14f * Mathf.Sin(bay * 2.1f), 0, 0.08f), Vector3.one, 0, w => w is "Helmet" or "Visor");
            }
            // Down the row, warm, and one over the two of them.
            foreach (var x in new[] { -3.2f, 0.5f, 4.2f })
            {
                Box("Lamp", Mats.Glow(new Color(1, 0.90f, 0.74f), 1.8f), x - 0.6f, x + 0.6f, high - 0.04f, high - 0.01f, 1.5f, 1.7f);
                Down(new Vector3(x, high - 0.1f, 1.6f), new Vector3(x, 0.8f, 0.1f), x == 0.5f ? 19 : 17, 84);
            }
            Down(new Vector3(-2.4f, 2.2f, 2.6f), new Vector3(0.5f, 1.1f, 0.3f), 7, 50);
        }

        private void Bareheaded(int i)
        {
            var man = _view.Figure(i).Model;
            man.Bare(true);
            man.Face(Look.Of(_m.Players[i].Setup), People.Hat.None);
            man.Head.Sweat(0.5f);
            man.Head.Settle(true);
            man.Stick.gameObject.SetActive(false);
        }

        /// <summary>The coach's: a desk with a lamp on it, last night's lines on the board behind him, and a door that's shut.</summary>
        private void Office(TeamKit kit)
        {
            Bareheaded(_him);
            _boss = new SkaterFigure("Coach", false, 1, 1.80f, 0.45f, _set.transform, null, faced: false);
            _boss.Root.position = new Vector3(TunnelX + 0.12f, 0, 1.78f);
            _boss.Label.gameObject.SetActive(false);
            _boss.Track.enabled = false;
            _boss.Model.Stick.gameObject.SetActive(false);
            _boss.Model.Bare(true);
            // (Every coach is grey, or getting there: the players are the young ones.)
            var look = Look.Of(_talk.Title, 54);
            (look.Grey, look.Age) = (Math.Max(look.Grey, 0.35 + 0.5 * look.Brows), 1);
            _boss.Model.Face(look, People.Hat.None);
            _boss.Model.Head.Settle(true);
            foreach (var piece in new[] { "Jersey", "Pants", "Socks", "Cuffs", "Rolls", "Gloves" }) _boss.Model.Paint(piece, new Color(0.075f, 0.085f, 0.12f));

            Color.RGBToHSV(kit.Cloth, out var h, out var s, out var v);
            var paint = Mats.Hard(Color.HSVToRGB(h, s * 0.85f, Mathf.Clamp(v, 0.14f, 0.32f)), 0.2f);
            var plaster = Mats.Hard(new Color(0.46f, 0.45f, 0.43f), 0.08f);
            var wood = Mats.Hard(new Color(0.27f, 0.18f, 0.12f), 0.4f);
            var dark = Mats.Hard(new Color(0.09f, 0.09f, 0.10f), 0.3f);
            var steel = Mats.Hard(new Color(0.55f, 0.56f, 0.58f), 0.6f, 0.8f);
            var white = Mats.Hard(new Color(0.86f, 0.87f, 0.88f), 0.6f);
            var paper = Mats.Hard(new Color(0.80f, 0.79f, 0.75f), 0.05f);
            var (red, blue) = (Mats.Hard(new Color(0.62f, 0.10f, 0.11f), 0.4f), Mats.Hard(new Color(0.10f, 0.20f, 0.52f), 0.4f));
            GameObject Box(string name, Material? m, float x0, float x1, float y0, float y1, float z0, float z1)
            {
                var o = Shapes.Primitive(PrimitiveType.Cube, name, _set.transform, m);
                o.transform.localPosition = new Vector3(TunnelX + (x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2);
                o.transform.localScale = new Vector3(x1 - x0, y1 - y0, z1 - z0);
                return o;
            }
            void Disc(string name, Material? m, Vector3 at, float r, float deep, bool wall)
            {
                var o = Shapes.Primitive(PrimitiveType.Cylinder, name, _set.transform, m);
                o.transform.localPosition = new Vector3(TunnelX, 0, 0) + at;
                o.transform.localRotation = wall ? Quaternion.Euler(90, 0, 0) : Quaternion.identity;
                o.transform.localScale = new Vector3(2 * r, deep / 2, 2 * r);
            }
            const float x0 = -2.7f, x1 = 1.7f, z0 = -1.35f, z1 = 2.75f, high = 2.5f;
            Box("Floor", dark, x0, x1, -0.05f, 0, z0, z1);
            Box("Roof", plaster, x0, x1, high, high + 0.1f, z0, z1);
            foreach (var (name, a, b, c, d) in new[] { ("Near", x0 - 0.1f, x0, z0, z1), ("Far", x1, x1 + 0.1f, z0, z1), ("Behind", x0, x1, z0 - 0.1f, z0), ("Front", x0, x1, z1, z1 + 0.1f) })
            {
                Box(name, plaster, a, b, 1.05f, high, c, d);
                Box(name + " paint", paint, a, b, 0, 1.05f, c, d);
            }
            // His desk, and what's on it.
            Box("Desk", wood, -0.85f, 1.0f, 0.73f, 0.77f, 0.62f, 1.46f);
            Box("Front", wood, -0.80f, 0.95f, 0.05f, 0.73f, 0.68f, 0.71f);
            foreach (var x in new[] { -0.80f, 0.92f }) Box("Leg", wood, x, x + 0.03f, 0, 0.73f, 0.66f, 1.42f);
            Box("Sheet", paper, -0.12f, 0.10f, 0.77f, 0.772f, 0.98f, 1.28f).transform.localRotation = Quaternion.Euler(0, 9, 0);
            Box("Sheets", paper, -0.62f, -0.38f, 0.77f, 0.80f, 0.90f, 1.22f).transform.localRotation = Quaternion.Euler(0, -14, 0);
            Disc("Mug", white, new Vector3(-0.22f, 0.815f, 0.88f), 0.04f, 0.09f, false);
            Disc("Foot", dark, new Vector3(0.62f, 0.78f, 1.10f), 0.09f, 0.02f, false);
            Disc("Stem", steel, new Vector3(0.62f, 0.95f, 1.10f), 0.008f, 0.34f, false);
            Disc("Shade", Mats.Glow(new Color(1, 0.86f, 0.62f), 1.4f), new Vector3(0.62f, 1.15f, 1.10f), 0.10f, 0.12f, false);
            // The board: a rink, and the lines on it as magnets.
            const float wall = z1 - 0.03f;
            Box("Board", white, -1.15f, 0.95f, 1.12f, 2.12f, wall, z1);
            foreach (var x in new[] { -0.45f, 0.25f }) Box("Blue", blue, x - 0.012f, x + 0.012f, 1.16f, 2.08f, wall - 0.004f, wall);
            Box("Red", red, -0.112f, -0.088f, 1.16f, 2.08f, wall - 0.004f, wall);
            foreach (var y in new[] { 1.10f, 2.12f }) Box("Frame", steel, -1.17f, 0.97f, y, y + 0.02f, wall - 0.012f, z1);
            for (var k = 0; k < 14; k++)
                Disc("Magnet", k % 5 == 3 ? red : blue, new Vector3(-0.98f + 0.15f * (k % 7) + (k > 6 ? 0.9f : 0), 1.78f - 0.26f * (k / 7) + 0.05f * Mathf.Sin(k * 2.7f), wall - 0.008f), 0.032f, 0.012f, true);
            // A shelf of film nobody will watch again, and the door behind him.
            foreach (var y in new[] { 0.06f, 0.52f, 0.98f, 1.44f, 1.90f }) Box("Shelf", wood, 1.36f, x1, y, y + 0.03f, 0.35f, 2.25f);
            foreach (var z in new[] { 0.32f, 1.285f, 2.25f }) Box("Upright", wood, 1.36f, x1, 0, 1.93f, z, z + 0.03f);
            Box("Back", dark, x1 - 0.02f, x1, 0, 1.93f, 0.32f, 2.28f);
            var spines = new[] { paint, dark, red, dark, paper, paint, dark, blue };
            for (var y = 0; y < 4; y++)
                for (var (z, k) = (0.38f + 0.09f * y, y * 5); z < 2.16f; k++)
                {
                    var thick = 0.045f + 0.012f * (k * 7 % 4);
                    // (A gap here and there, where something was taken out and never put back.)
                    if (k * 5 % 9 != 4 && (z + thick < 1.28f || z > 1.32f)) Box("Binder", spines[k * 3 % 8], 1.42f + 0.012f * (k * 5 % 3), x1 - 0.03f, 0.09f + 0.46f * y, 0.09f + 0.46f * y + 0.29f + 0.03f * (k * 11 % 4), z, z + thick - 0.004f);
                    z += thick;
                }
            Box("Door", wood, -0.5f, 0.45f, 0, 2.08f, z0, z0 + 0.03f);
            Box("Glass", Mats.Glow(new Color(0.55f, 0.68f, 0.85f), 0.55f), 0.0f, 0.28f, 1.15f, 1.85f, z0 + 0.03f, z0 + 0.035f);
            // Two chairs.
            Box("Seat", dark, -0.26f, 0.26f, 0.42f, Bench, -0.25f, 0.22f);
            Box("Chair", dark, -0.25f, 0.25f, 0.55f, 0.95f, -0.33f, -0.29f);
            Box("His seat", dark, -0.16f, 0.40f, 0.42f, Bench, 1.56f, 2.05f);
            Box("His chair", dark, -0.13f, 0.37f, 0.55f, 1.12f, 2.04f, 2.09f);
            foreach (var x in new[] { -0.13f, 0.35f }) Box("Two magnets", x < 0 ? blue : red, x * 0.2f, x * 0.2f + 0.03f, 0.772f, 0.78f, 0.90f, 0.93f);

            Down(new Vector3(-0.3f, high - 0.05f, 0.75f), new Vector3(0.05f, 0.9f, 0.85f), 15, 118);
            var lamp = new GameObject("Desk lamp").AddComponent<Light>();
            lamp.transform.SetParent(_set.transform, false);
            lamp.transform.localPosition = new Vector3(TunnelX + 0.50f, 1.12f, 1.08f);
            (lamp.type, lamp.color, lamp.intensity, lamp.range, lamp.shadows) = (LightType.Point, new Color(1, 0.80f, 0.55f), 1.7f, 3.2f, LightShadows.None);
        }

        private void Down(Vector3 from, Vector3 to, float power, float angle)
        {
            var l = new GameObject("Lamp").AddComponent<Light>();
            l.transform.SetParent(_set.transform, false);
            l.transform.localPosition = new Vector3(TunnelX, 0, 0) + from;
            l.transform.localRotation = Quaternion.LookRotation(to - from);
            (l.type, l.color, l.intensity, l.range, l.spotAngle, l.innerSpotAngle, l.shadows) = (LightType.Spot, new Color(1, 0.94f, 0.85f), power, 9, angle, angle * 0.4f, LightShadows.Soft);
        }

        /// <summary>A piece of what he wears without him in it, his back to the room.</summary>
        private void Hung(SkaterFigure man, Vector3 at, Vector3 flat, float up, Func<string, bool> piece)
        {
            if (man.Model.Skin is not { } skin) return;
            man.Motion.Walk(0, 0, 0);
            var whole = new Mesh();
            skin.BakeMesh(whole, true);
            var to = man.Model.Root.worldToLocalMatrix * skin.transform.localToWorldMatrix;
            var (points, normals) = (whole.vertices, whole.normals);
            var (mats, tris) = (new List<Material>(), new List<int[]>());
            for (var k = 0; k < whole.subMeshCount; k++)
            {
                if (!piece(skin.sharedMaterials[k].name.Replace(" (Instance)", ""))) continue;
                mats.Add(skin.sharedMaterials[k]);
                tris.Add(whole.GetTriangles(k));
            }
            if (mats.Count == 0) return;
            // (A helmet stands on the shelf by its lowest point.)
            var low = piece("Helmet") ? tris.SelectMany(t => t).Min(i => to.MultiplyPoint3x4(points[i]).y) : 0;
            for (var i = 0; i < points.Length; i++) (points[i], normals[i]) = (to.MultiplyPoint3x4(points[i]) - Vector3.up * low, to.MultiplyVector(normals[i]));
            (whole.vertices, whole.normals, whole.subMeshCount) = (points, normals, mats.Count);
            for (var k = 0; k < mats.Count; k++) whole.SetTriangles(tris[k], k);
            whole.RecalculateBounds();
            _hung.Add(whole);
            var o = new GameObject("Hung");
            o.transform.SetParent(_set.transform, false);
            o.transform.localPosition = at + Vector3.up * (low > 0 ? 1.815f : up);
            o.transform.localRotation = Quaternion.Euler(0, low > 0 ? 25 * Mathf.Sin(at.x * 3) : 180, 0);
            o.transform.localScale = flat;
            o.AddComponent<MeshFilter>().sharedMesh = whole;
            o.AddComponent<MeshRenderer>().sharedMaterials = mats.ToArray();
        }
    }
}
