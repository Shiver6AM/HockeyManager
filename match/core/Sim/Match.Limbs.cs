using System;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Rink;

namespace HockeyGM.Match.Sim
{
    // Sticks, legs and arms that meet (stage 15.25). A stick can't go through another stick, a leg or a body: it's stopped, or
    // the stronger hands push the other one aside. Struck hard it jars the hands that hold it, and a puck may come off it. A skate
    // catches on a stick or another skate; an arm against a man leans on him and slows him. How much all of it does is the
    // game's own slider (Sliders.Contact): 1 as it is here, 0 not at all.
    public sealed partial class Match
    {
        /// <summary>How much sticks, legs and arms do to each other: 1 is normal, 0 lets them pass through, 2 is the most.</summary>
        public double Contact => Math.Max(0, Math.Min(2, Setup.Rules.Sliders.Contact ?? 1));

        /// <summary>Two sticks meeting slower than this (m/s) only rest on each other; at <see cref="ClashFull"/> it's as hard as it gets.</summary>
        public const double ClashAt = 2.5, ClashFull = 14;
        /// <summary>The chance the hardest clash takes the puck off an average carrier's stick.</summary>
        public const double ClashLoses = 0.20;
        /// <summary>A leg has to come onto a stick at least this fast, m/s, to catch on it, and how likely it then is to put him off balance.</summary>
        public const double CatchAt = 3.0, CatchTrips = 0.038;
        /// <summary>The same for two skates.</summary>
        public const double WheelsAt = 2.0, WheelsTangle = 0.08;
        /// <summary>The most one man's arms push another with, newtons, and how much of his speed past them they take in a second.</summary>
        public const double ArmPush = 150, ArmDrag = 0.7;
        /// <summary>Ticks before the same man's stick, or legs, can be caught again.</summary>
        public const int ClashTicks = 24, PushedTicks = 6, CatchTicks = 45;

        /// <summary>Sticks that met, legs caught on a stick, skates that tangled, men put off balance or down by either, and ticks of a man leaning on another (for tests and the harness).</summary>
        public int Clashes { get; private set; }
        public int Caught { get; private set; }
        public int Tangles { get; private set; }
        public int LimbStumbles { get; private set; }
        public int LimbFalls { get; private set; }
        public int Leaning { get; private set; }

        /// <summary>Two sticks met this tick: where, and how hard, 0 to 1 (0 if none did).</summary>
        public Vec2 ClashPlace { get; private set; }
        public double ClashForce { get; private set; }

        /// <summary>Everybody's sticks, legs and arms against everybody else's, once the sticks have moved.</summary>
        private void Limb()
        {
            ClashForce = 0;
            foreach (var p in _players)
            {
                if (p.StickWait > 0) p.StickWait--;
                if (p.LegWait > 0) p.LegWait--;
                p.Jarred = p.Jarred < 0.01 ? 0 : p.Jarred * JarFades;
            }
            var much = Contact;
            if (much <= 0) return;
            for (var i = 0; i < _players.Count && Phase == MatchPhase.Play; i++)
            {
                var a = _players[i];
                if (!a.OnIce) continue;
                for (var j = i + 1; j < _players.Count; j++)
                {
                    var b = _players[j];
                    if (!b.OnIce || (a.IsGoalie && b.IsGoalie)) continue;
                    var apart = (b.Position - a.Position).LengthSquared;
                    if (apart > 25) continue;
                    var skaters = !a.IsGoalie && !b.IsGoalie;
                    if (skaters && a.Side != b.Side && a.DownTicks == 0 && b.DownTicks == 0)
                    {
                        Sticks(a, b, much);
                        if (apart < 2.5) Arms(a, b, much);
                    }
                    if (skaters && apart < 1.5) Skates(a, b, much);
                    // Last, so that wherever a stick has been pushed it isn't in somebody.
                    if (!a.IsGoalie) StickOn(a, b, much);
                    if (!b.IsGoalie) StickOn(b, a, much);
                }
            }
        }

        /// <summary>What's left of a jarred pair of hands a tick later: most of it's gone in a third of a second.</summary>
        private const double JarFades = 0.90;

        /// <summary>His stick as it was a tick ago, carried along with him.</summary>
        private static Limbs.Shaft Before(PlayerState p)
        {
            var blade = p.Blade - p.BladeVelocity * CoreInfo.Dt;
            return new Limbs.Shaft(Limbs.Hand(p, p.Position, blade), blade);
        }

        private static Limbs.Shaft Now(PlayerState p) => new Limbs.Shaft(Limbs.Hand(p, p.Position, p.Blade), p.Blade);

        /// <summary>Move his blade, his hands with it.</summary>
        private static void Shift(PlayerState p, Vec2 by)
        {
            var was = p.Blade;
            p.Blade = RinkGeometry.ClampInside(p.Position + (p.Blade + by - p.Position).ClampLength(p.Reach + 0.6), PuckState.Radius);
            p.Blade = RinkGeometry.Net(p.Blade.X > 0 ? 1 : -1).KeepStickOut(p.Blade, PuckState.Radius);
            p.BladeVelocity += (p.Blade - was) / CoreInfo.Dt;
        }

        /// <summary>Two sticks. They go the way both of them push, and the firmer hands count for more.</summary>
        private void Sticks(PlayerState a, PlayerState b, double much)
        {
            if (a.LiftedTicks > 0 || b.LiftedTicks > 0) return; // one is off the ice, over the other
            var (sa, sb) = (Now(a), Now(b));
            var crossed = Limbs.Cross(sa, sb, out var ta, out var tb, out var over);
            Vec2 n;
            var touch = crossed && Math.Abs(over) < Limbs.Shafts;
            if (crossed && !touch && Limbs.Cross(Before(a), Before(b), out _, out _, out var was)) touch = was * over < 0; // one has gone through the other
            if (touch) n = Limbs.Press(sa, sb);
            else
            {
                // Blade to blade, at their nearest over the tick.
                var (gap, rel) = (sb.Blade - sa.Blade, b.BladeVelocity + b.Velocity - a.BladeVelocity - a.Velocity);
                if (Passed(gap, rel) > Limbs.Blades) return;
                (ta, tb) = (1, 1);
                n = (gap - rel * CoreInfo.Dt).Normalized();
            }
            if (n.LengthSquared < 0.5) return;
            var (va, vb) = (a.Velocity + a.BladeVelocity * ta, b.Velocity + b.BladeVelocity * tb);
            var meet = Vec2.Dot(va - vb, n);
            // From here on they move together, across each other; along each other they still slide.
            var (fa, fb) = (Limbs.Firm(a), Limbs.Firm(b));
            var give = Math.Min(1, much) * meet * CoreInfo.Dt;
            Shift(a, n * (-give * fb / (fa + fb) / Math.Max(0.4, ta)));
            Shift(b, n * (give * fa / (fa + fb) / Math.Max(0.4, tb)));
            var hard = Math.Min(1, (Math.Abs(meet) - ClashAt) / (ClashFull - ClashAt));
            if (hard <= 0 || a.StickWait > 0 || b.StickWait > 0)
            {
                // Pushed aside, a stick comes back by itself: that's no sweep at the puck.
                (a.StickWait, b.StickWait) = (Math.Max(a.StickWait, PushedTicks), Math.Max(b.StickWait, PushedTicks));
                return;
            }
            (a.StickWait, b.StickWait) = (ClashTicks, ClashTicks);
            Clashes++;
            if (hard > ClashForce) (ClashForce, ClashPlace) = (hard, sa.At(ta));
            // A puck is knocked off by the other man's stick coming at it, not by its own carrier moving it into one that's there.
            double Struck(Vec2 stick, PlayerState p) => much * Math.Max(0, Math.Min(hard, (Math.Abs(Vec2.Dot(stick - p.Velocity, n)) - ClashAt) / (ClashFull - ClashAt)));
            var (onA, onB) = (Struck(vb, a), Struck(va, b));
            Jar(a, much * hard * fb / (fa + fb) * 1.6, b, onA);
            Jar(b, much * hard * fa / (fa + fb) * 1.6, a, onB);
        }

        /// <summary>His stick's been struck: his hands feel it for a moment, and he may lose the puck.</summary>
        private void Jar(PlayerState p, double by, PlayerState who, double hard)
        {
            p.Jarred = Math.Min(1, p.Jarred + by);
            if (Puck.Carrier != p.Index || hard <= 0 || SafeHands(p) || p.Can(Skill.ThePuckIsYours)) return;
            var hands = ActionSpec.Scale(p.Ratings?.Handling ?? 50);
            if (_rng.Chance(ClashLoses * hard * (1.4 - 0.8 * hands) * (p.Intent.Has(IntentButtons.Protect) ? 0.5 : 1))) KnockLoose(p.Velocity + who.BladeVelocity.ClampLength(2.5), who.Index);
        }

        /// <summary>One man's stick against another's legs and body: the stick stops, and a leg that comes onto it fast may catch.</summary>
        private void StickOn(PlayerState p, PlayerState man, double much)
        {
            if (p.DownTicks > 0 || (p.Position - man.Position).LengthSquared > 9) return;
            var lying = man.DownTicks > 0;
            for (var k = 0; k < 3; k++)
            {
                var body = k == 2;
                if (lying && !body) continue;
                var at = body ? man.Position : Limbs.Skate(man, k);
                var (radius, low, high) = lying ? (0.3, 0, 0.35) : body ? (man.IsGoalie ? 0.3 : Limbs.Trunk, Limbs.KneeHigh, Limbs.ShoulderHigh) : (Limbs.Leg, 0, Limbs.KneeHigh);
                var s = Now(p);
                var in_ = Limbs.Against(s, at, radius, low, high, out var t, out var way, out var deep);
                // Quick hands take a stick from one side of a leg to the other in a tick: it's stopped on the side it came from.
                if (Limbs.Through(Before(p), at - (man.Velocity - p.Velocity) * CoreInfo.Dt, s, at, radius, low, high, out var t_, out var back, out var past)) (t, way, deep) = (t_, back, past);
                else if (!in_) continue;
                if (t < 0.12) continue; // his hands: that's arms, not his stick
                var stick = p.Velocity + p.BladeVelocity * t;
                var onto = Math.Min(Vec2.Dot(man.Velocity, way), Vec2.Dot(man.Velocity - stick, way)); // he skated onto it, not it onto him
                Shift(p, way * (Math.Min(1, much) * Math.Min(deep / Math.Max(0.35, t), 0.45)));
                if (p.Side == man.Side || lying || man.IsGoalie || man.LegWait > 0 || onto < CatchAt) continue;
                man.LegWait = CatchTicks;
                Caught++;
                // A stick in both hands stays where it is; one held out in one hand is knocked away.
                p.Jarred = Math.Min(1, p.Jarred + 0.25 * much);
                Trod(man, p, body ? 0.3 : 1, much * CatchTrips * Math.Min(1.5, (onto - CatchAt) / 4) * Limbs.Firm(p), true);
            }
        }

        /// <summary>Two men's skates, wheel to wheel.</summary>
        private void Skates(PlayerState a, PlayerState b, double much)
        {
            if (a.DownTicks > 0 || b.DownTicks > 0 || a.LegWait > 0 || b.LegWait > 0) return;
            var rel = (a.Velocity - b.Velocity).Length;
            if (rel < WheelsAt) return;
            var near = double.MaxValue;
            for (var k = 0; k < 4; k++) near = Math.Min(near, Vec2.Distance(Limbs.Skate(a, k & 1), Limbs.Skate(b, k >> 1)));
            if (near > 2 * Limbs.Leg + 0.30) return; // they stride out past where they stand
            (a.LegWait, b.LegWait) = (CatchTicks, CatchTicks);
            Tangles++;
            // Teammates mind each other's feet.
            var chance = much * WheelsTangle * Math.Min(1.5, rel / 5) * (a.Side == b.Side ? 0.25 : 1);
            Trod(a, b, 0.6, chance, false);
            Trod(b, a, 0.6, chance, false);
        }

        /// <summary>His skate's been caught: he feels it, he may lose his balance, and now and then his feet.</summary>
        private void Trod(PlayerState p, PlayerState by, double share, double chance, bool stick)
        {
            p.Rocked = Math.Min(1, p.Rocked + 0.12 * share * Math.Min(1.5, Contact));
            var skating = ActionSpec.Scale(p.Ratings?.Skating ?? 50);
            if (p.StumbleTicks > 0 || BodyContact.Hitting(p) || !_rng.Chance(chance * share * (1.4 - 0.8 * skating))) return;
            var falls = _rng.Chance(0.07 * Contact);
            // His skate stops and the rest of him goes on.
            var push = p.Velocity * (falls ? 0.18 : -0.12);
            p.Knock = new Knock { Kind = falls ? KnockKind.Fall : KnockKind.Stumble, Push = push, Force = falls ? 1.02 : 0.7 };
            p.Action = ActionKind.None;
            if (falls)
            {
                LimbFalls++;
                (p.DownTicks, p.StumbleTicks) = (BodyContact.Lasts(p.Knock), 0);
                if (Puck.Carrier == p.Index) KnockLoose(p.Velocity, by.Index);
                // Over a stick that was in his way: the referee may think it was put there.
                if (stick && _rng.Chance(0.5 * FoulRate(by))) CallFoul(by, Infraction.Tripping);
            }
            else
            {
                LimbStumbles++;
                p.StumbleTicks = Math.Max(p.StumbleTicks, BodyContact.Lasts(p.Knock));
                if (by.Side != p.Side) GoesDown(p, by);
            }
        }

        /// <summary>Two men side by side, or one on the other's back: arms and elbows lean and hold, before their bodies touch.</summary>
        private void Arms(PlayerState a, PlayerState b, double much)
        {
            var off = b.Position - a.Position;
            var far = off.Length;
            var room = a.Radius + b.Radius;
            var press = Math.Min(1, (room + 2 * Limbs.Elbows - far) / (2 * Limbs.Elbows));
            if (press <= 0 || far < 1e-6) return;
            var n = off / far;
            // An arm works in front of a man and beside him, not behind.
            var (armA, armB) = (BodyContact.Sees(a, n, false), BodyContact.Sees(b, -n, false));
            if (!armA && !armB) return;
            Leaning++;
            double Arm(PlayerState p, bool there) => there ? 0.5 + BodyContact.Strength(p) : 0;
            var (sa, sb) = (Arm(a, armA), Arm(b, armB));
            var push = much * ArmPush * press * 0.5 * (sa + sb) * CoreInfo.Dt;
            // Past each other they hold on: it takes from the one who's going, and drags the other along.
            var rel = a.Velocity - b.Velocity;
            var past = rel - n * Vec2.Dot(rel, n);
            var mass = a.Mass * b.Mass / (a.Mass + b.Mass);
            var drag = past * (Math.Min(1, much * ArmDrag * press * 0.5 * (sa + sb) * CoreInfo.Dt) * mass);
            // The stronger man moves the other more than he's moved.
            var (ga, gb) = (2 * sb / (sa + sb), 2 * sa / (sa + sb));
            a.Velocity -= (n * push + drag) * (ga / a.Mass);
            b.Velocity += (n * push + drag) * (gb / b.Mass);
        }
    }
}
