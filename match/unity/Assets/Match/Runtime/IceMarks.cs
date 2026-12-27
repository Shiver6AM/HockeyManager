#nullable enable
using System.Collections.Generic;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Rink;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using UnityEngine;
using UnityEngine.Rendering;
using CoreMatch = HockeyGM.Match.Sim.Match;

namespace HockeyGM.Game
{
    /// <summary>
    /// What a pro career's skills let him see, drawn on the ice: where he's pointing and where he has sent a man, where a loose puck will stop, the
    /// pass that's coming, the man he owes one, and which way a defenseman turns badly. Only for him, and only while it's so.
    /// </summary>
    public sealed class IceMarks
    {
        private const int N = 40, Unmirrored = 5;
        private const float Up = 0.03f;
        public static readonly Color Mine = new Color(1f, 0.82f, 0.1f, 1f), Puck = new Color(0.15f, 0.55f, 1f, 1f), Danger = new Color(0.95f, 0.18f, 0.12f, 1f);

        private readonly Transform _root;
        private readonly List<LineRenderer> _lines = new List<LineRenderer>();
        private readonly Material? _ink;
        private int _used;
        private Vector3? _bounce;

        /// <summary>How many are drawn now (tests read this).</summary>
        public int Count => _used;

        public IceMarks(Transform parent)
        {
            _root = new GameObject("Ice marks").transform;
            _root.SetParent(parent, false);
            _ink = Mats.Of("Mark");
            if (_ink == null) _ink = Mats.Lines();
        }

        private LineRenderer Line(Color colour, float width, bool loop)
        {
            if (_used == _lines.Count)
            {
                var made = new GameObject("Mark").AddComponent<LineRenderer>();
                made.gameObject.layer = Unmirrored;
                made.transform.SetParent(_root, false);
                made.transform.rotation = Quaternion.Euler(90, 0, 0); // flat on the ice
                made.sharedMaterial = _ink;
                made.useWorldSpace = true;
                made.alignment = LineAlignment.TransformZ;
                made.shadowCastingMode = ShadowCastingMode.Off;
                made.receiveShadows = false;
                _lines.Add(made);
            }
            var l = _lines[_used++];
            if (!l.gameObject.activeSelf) l.gameObject.SetActive(true);
            l.loop = loop;
            l.startWidth = l.endWidth = width;
            l.startColor = l.endColor = colour;
            return l;
        }

        private void Ring(Vector3 at, float radius, Color colour, float width = 0.07f)
        {
            var l = Line(colour, width, true);
            l.positionCount = N;
            for (var k = 0; k < N; k++) l.SetPosition(k, new Vector3(at.x + Mathf.Cos(k * 2 * Mathf.PI / N) * radius, Up, at.z + Mathf.Sin(k * 2 * Mathf.PI / N) * radius));
        }

        /// <summary>From here to there, with a head on it.</summary>
        private void Arrow(Vector3 from, Vector3 to, Color colour, float width = 0.09f, float head = 0.55f)
        {
            var way = to - from;
            way.y = 0;
            if (way.magnitude < 0.3f) return;
            var on = way.normalized;
            var side = new Vector3(-on.z, 0, on.x);
            (from.y, to.y) = (Up, Up);
            var shaft = Line(colour, width, false);
            shaft.positionCount = 2;
            shaft.SetPosition(0, from);
            shaft.SetPosition(1, to);
            var tip = Line(colour, width, false);
            tip.positionCount = 3;
            tip.SetPosition(0, to - on * head + side * head * 0.6f);
            tip.SetPosition(1, to);
            tip.SetPosition(2, to - on * head - side * head * 0.6f);
        }

        /// <param name="man">Where a player is drawn now.</param>
        public void Show(CoreMatch? m, int him, CallMenu? calls, System.Func<int, Vector3> man, Vector3 puck, float dt)
        {
            _used = 0;
            if (m != null && him >= 0 && m.Players[him].OnIce)
            {
                var me = m.Players[him];
                Vector3 On(Vec2 at) => Coords.ToUnity(at, 0);
                if (calls?.Pointing is Vec2 pointing)
                {
                    Ring(On(pointing), 0.75f, Mine);
                    Ring(On(pointing), 0.12f, Mine, 0.12f);
                    Arrow(man(him), On(pointing) - (On(pointing) - man(him)).normalized * 0.75f, new Color(Mine.r, Mine.g, Mine.b, 0.35f), 0.05f, 0);
                }
                foreach (var p in m.Players)
                {
                    if (!p.OnIce) continue;
                    if (p.Side == me.Side)
                    {
                        if (me.Feats.Going > 0 && me.Feats.GoMan == p.Index + 1) Arrow(man(p.Index), On(new Vec2(me.Feats.GoX, me.Feats.GoY)), Mine);
                        continue;
                    }
                    if (me.Feats.Foe == p.Index + 1) Ring(man(p.Index), 0.8f, Danger, 0.1f);
                    var turn = m.Puck.Carrier == him && me.Can(Skill.FilmRoom) ? CoreMatch.BadTurn(p) : 0;
                    if (turn == 0 || Vec2.Distance(p.Position, me.Position) > 13) continue;
                    var left = Vec2.FromAngle(p.Facing);
                    var way = Coords.ToUnity(new Vec2(-left.Y, left.X) * turn, 0);
                    Arrow(man(p.Index) + way * 0.55f, man(p.Index) + way * 1.7f, Mine, 0.13f, 0.45f);
                }
                if (m.Sees(me) is (var from, var to)) Arrow(m.Puck.Carrier == from.Index ? puck : man(from.Index), Coords.ToUnity(to.Blade, 0), Danger, 0.16f, 0.8f);
                if (m.Bounces(me) is Vec2 stops)
                {
                    _bounce = _bounce is Vector3 was ? Vector3.Lerp(was, On(stops), 1 - Mathf.Exp(-14 * dt)) : On(stops);
                    Ring(_bounce.Value, 0.45f, Puck);
                    Ring(_bounce.Value, 0.09f, Puck, 0.1f);
                }
                else _bounce = null;
                // Where the film says to shoot, once he's near enough to.
                var g = m.Players[m.Opponent(me.Side).Goalie];
                if (m.Puck.Carrier == him && me.Can(Skill.FilmRoom) && CoreMatch.WeakSpot(g) is var spot && spot > 0 && m.InAttackingZone(me))
                {
                    var attack = m.AttackSign(me.Side);
                    var (y, z) = CoreMatch.Spot(spot, attack);
                    var centre = Coords.ToUnity(new Vec3(attack * (RinkGeometry.GoalLineX - 0.1), y, z));
                    var l = Line(Mine, 0.06f, true);
                    l.alignment = LineAlignment.View;
                    l.positionCount = N;
                    for (var k = 0; k < N; k++) l.SetPosition(k, centre + new Vector3(0, Mathf.Sin(k * 2 * Mathf.PI / N), Mathf.Cos(k * 2 * Mathf.PI / N)) * 0.16f);
                }
            }
            for (var k = 0; k < _lines.Count; k++)
            {
                if (k >= _used && _lines[k].gameObject.activeSelf) _lines[k].gameObject.SetActive(false);
                if (k >= _used) _lines[k].alignment = LineAlignment.TransformZ;
            }
        }
    }
}
