using System;

namespace HockeyGM.Match.Sound
{
    public enum Sfx
    {
        SlapShot,
        WristShot,
        Pass,
        Receive,
        Pad,
        Glove,
        Post,
        Crossbar,
        Boards,
        Glass,
        Net,
        Hit,
        /// <summary>Pads and shoulders brushing: two men who ran into each other.</summary>
        Bump,
        /// <summary>A hit that puts him into the boards.</summary>
        Crash,
        Block,
        Stop,
        Stride,
        Drop,
        Whistle,
        Buzzer,
        Horn,
        /// <summary>The crowd: round and round.</summary>
        Murmur,
        Cheer,
        Ooh,
        Groan,
        /// <summary>The building, when the home side scores.</summary>
        Roar,
        Boo,
        GoalSong,
        OrganUp,
        OrganWalk,
        Click,
        /// <summary>Stick on stick.</summary>
        Clash,
        /// <summary>A stick lifted: a light knock under the shaft, and the higher one of it coming off the ice.</summary>
        Lift,
        /// <summary>What's played while the home team comes out in the dark.</summary>
        Entrance,
        /// <summary>Something has come for you in a league: an offer, a note, your turn to pick.</summary>
        Chime,
    }

    /// <summary>What a sound's volume setting is.</summary>
    public enum SoundGroup
    {
        Rink,
        Crowd,
        Music,
    }

    /// <summary>
    /// Every sound in the game, made from nothing (<see cref="Synth"/>). The tunes were written for this, and the pads, glove,
    /// net and buzzer are heard as they are here; most others have recordings now (Unity's <c>Resources/Sounds</c>, cut by
    /// <c>match/art/build_sounds.py</c>), and these stand in where there are none.
    /// </summary>
    public static class SoundBank
    {
        public static readonly Sfx[] All = (Sfx[])Enum.GetValues(typeof(Sfx));

        public static bool Loops(Sfx s) => s == Sfx.Murmur || s == Sfx.Cheer;

        public static SoundGroup Group(Sfx s) => s switch
        {
            Sfx.Murmur or Sfx.Cheer or Sfx.Ooh or Sfx.Groan or Sfx.Roar or Sfx.Boo => SoundGroup.Crowd,
            Sfx.GoalSong or Sfx.OrganUp or Sfx.OrganWalk or Sfx.Entrance => SoundGroup.Music,
            _ => SoundGroup.Rink,
        };

        public static float[] Make(Sfx s) => Build(s).Data;

        private static Synth Build(Sfx s)
        {
            switch (s)
            {
                case Sfx.SlapShot: return Shot(1, 1).Echo(0.26).Finish(0.9);
                case Sfx.WristShot: return Shot(0.55, 1.35).Echo(0.22).Finish(0.6);
                case Sfx.Pass: return Tap(900, 0.35, 0.05).Echo(0.14).Finish(0.4);
                case Sfx.Clash: return Tap(1150, 0.6, 0.03).Echo(0.12).Finish(0.45);
                case Sfx.Lift:
                {
                    var lift = Tap(980, 0.55, 0.03);
                    lift.Mix(Tap(1720, 0.7, 0.05), 0.055);
                    return lift.Echo(0.12).Finish(0.6);
                }
                case Sfx.Receive: return Tap(620, 0.5, 0.035).Echo(0.12).Finish(0.35);
                case Sfx.Pad: return Thud(150, 0.12, 900, 0.07).Echo(0.2).Finish(0.75);
                case Sfx.Glove: return Thud(210, 0.05, 1900, 0.045).Echo(0.2).Finish(0.65);
                case Sfx.Post: return Post(1260, 1).Echo(0.3).Finish(0.85);
                case Sfx.Crossbar: return Post(880, 1.5).Echo(0.3).Finish(0.85);
                case Sfx.Boards: return Boards(1).Echo(0.24).Finish(0.8);
                case Sfx.Glass: return Glass().Echo(0.26).Finish(0.75);
                case Sfx.Net: return NetSound().Echo(0.12).Finish(0.45);
                case Sfx.Hit: return Hit().Echo(0.26).Finish(0.9);
                case Sfx.Bump: return Thud(105, 0.07, 520, 0.05).Echo(0.12).Finish(0.5);
                case Sfx.Crash:
                {
                    var crash = Hit();
                    crash.Mix(Boards(1), 0.02);
                    return crash.Echo(0.3).Finish(0.95);
                }
                case Sfx.Block: return Thud(120, 0.09, 600, 0.05).Echo(0.18).Finish(0.65);
                case Sfx.Stop: return Scrape(0.34, 4200, 0.03).Echo(0.1).Finish(0.5);
                case Sfx.Stride: return Scrape(0.17, 3000, 0.05).Echo(0.06).Finish(0.25);
                case Sfx.Drop: return Tap(520, 0.8, 0.06).Echo(0.2).Finish(0.45);
                case Sfx.Chime:
                {
                    var bell = new Synth(1.5);
                    foreach (var (at, key) in new[] { (0.0, 76), (0.13, 83) })
                    {
                        bell.Ping(at, Key(key), 0.7, 0.42);
                        bell.Ping(at, Key(key) * 2.76, 0.12, 0.12);
                    }
                    return bell.Echo(0.12, 0.7).Finish(0.4);
                }
                case Sfx.Whistle: return Whistle(0.62).Echo(0.22).Finish(0.55);
                case Sfx.Buzzer: return Buzzer().Echo(0.3).Finish(0.7);
                case Sfx.Horn: return Horn(new[] { 155.6, 196, 233.1 }, 3.0, 1700).Echo(0.34, 2.2).Finish(0.9);
                case Sfx.Murmur: return Murmur().Loop(1.2).Finish2(0.5);
                case Sfx.Cheer: return Cheer().Loop(1.2).Finish2(0.8);
                case Sfx.Ooh: return Crowd(1.7, 70, 150, 330, Oo, (t, u) => 1 + 0.16 * Math.Sin(Math.PI * Math.Min(1, u * 1.3)) - 0.10 * u, 0.12, 0.9).Echo(0.3).Finish(0.7);
                case Sfx.Groan: return Crowd(2.0, 70, 130, 290, Aw, (t, u) => 1.12 - 0.34 * u, 0.10, 1.2).Echo(0.3).Finish(0.65);
                case Sfx.Roar: return Crowd(3.2, 90, 170, 380, Aw, (t, u) => 1 + 0.12 * Math.Sin(Math.PI * u), 0.2, 1).Echo(0.3).Finish(0.85);
                case Sfx.Boo: return Crowd(2.6, 60, 110, 220, Oo, (t, u) => 1 - 0.12 * u, 0.2, 1).Echo(0.3).Finish(0.55);
                case Sfx.GoalSong: return Song().Echo(0.16).Finish(0.85);
                case Sfx.Entrance: return March().Echo(0.24, 1.6).Finish(0.85);
                case Sfx.OrganUp: return Organ(OrganUpNotes, 0.15).Echo(0.32).Finish(0.6);
                case Sfx.OrganWalk: return Organ(OrganWalkNotes, 0.21).Echo(0.32).Finish(0.6);
                default: return Tap(1500, 0.1, 0.02).Finish(0.3);
            }
        }

        // ---------------------------------------------------------------- sticks, pucks and bodies

        /// <summary>The blade hits the ice just behind the puck: a crack, the knock of the stick, a thump underneath.</summary>
        private static Synth Shot(double weight, double bright)
        {
            var s = new Synth(1.1);
            s.Burst(0, Filter.Band(2600 * bright, 0.6), 0.9, 0.05, then: Filter.High(500));
            s.Burst(0, Filter.High(5000, 0.5), 0.35 * bright, 0.022);
            s.Ping(0, 430, 0.35, 0.07);
            s.Ping(0, 1180, 0.22, 0.045);
            s.Ping(0, 165, 0.75 * weight, 0.14 * weight, 55);
            return s;
        }

        private static Synth Tap(double f, double body, double decay)
        {
            var s = new Synth(0.5);
            s.Burst(0, Filter.Band(f * 2.4, 0.9), 0.7, decay * 0.7);
            s.Ping(0, f, 0.45, decay);
            s.Ping(0, f * 0.42, 0.5 * body, decay * 1.6);
            return s;
        }

        private static Synth Thud(double f, double decay, double slap, double slapDecay)
        {
            var s = new Synth(0.7);
            s.Ping(0, f, 0.9, decay * 1.6, f * 0.55);
            s.Burst(0, Filter.Band(slap, 0.7), 0.8, slapDecay);
            s.Burst(0, Filter.Low(400), 0.6, decay);
            return s;
        }

        /// <summary>A steel pipe struck by rubber: partials that don't line up into a chord, the high ones dying first.</summary>
        private static Synth Post(double f0, double ring)
        {
            var s = new Synth(1.6 * Math.Max(1, ring));
            foreach (var (ratio, amp, decay) in new[] { (1.0, 1.0, 0.85), (2.76, 0.55, 0.5), (5.4, 0.3, 0.28), (8.93, 0.16, 0.16) })
            {
                s.Ping(0, f0 * ratio, 0.3 * amp, decay * ring);
                s.Ping(0, f0 * ratio * 1.004, 0.15 * amp, decay * ring * 0.9); // shimmer
            }
            s.Burst(0, Filter.High(3500, 0.5), 0.4, 0.012);
            s.Ping(0, 210, 0.35, 0.04, 120); // the puck itself
            return s;
        }

        private static Synth Boards(double heavy)
        {
            var s = new Synth(1.3);
            s.Burst(0, Filter.Low(420, 0.9), 0.9 * heavy, 0.2);
            s.Ping(0, 92, 0.8 * heavy, 0.32, 60);
            s.Ping(0, 240, 0.25, 0.12);
            s.Burst(0, Filter.Band(1500, 1.2), 0.3, 0.05);
            return s;
        }

        /// <summary>The panes shake in their posts.</summary>
        private static Synth Glass()
        {
            var s = new Synth(1.2);
            s.Burst(0, Filter.Band(1900, 1.5), 0.7, 0.05);
            s.Ping(0, 138, 0.7, 0.26, 110);
            s.Ping(0, 311, 0.3, 0.2);
            foreach (var (t, l) in new[] { (0.035, 0.4), (0.075, 0.28), (0.12, 0.18), (0.17, 0.1) }) s.Burst(t, Filter.Band(1300, 2), l, 0.035);
            return s;
        }

        private static Synth NetSound()
        {
            var s = new Synth(0.7);
            s.Burst(0, Filter.Band(700, 0.7), 0.7, 0.14, 0.012);
            s.Burst(0.02, Filter.High(3200), 0.18, 0.1, 0.01);
            return s;
        }

        private static Synth Hit()
        {
            var s = Boards(1.1);
            s.Ping(0, 74, 0.9, 0.24, 46);
            s.Burst(0, Filter.Band(480, 0.6), 0.8, 0.09);
            foreach (var (t, l) in new[] { (0.05, 0.3), (0.1, 0.2), (0.16, 0.12) }) s.Burst(t, Filter.Band(1250, 2), l, 0.04);
            return s;
        }

        /// <summary>Steel shaving ice.</summary>
        private static Synth Scrape(double seconds, double f, double attack)
        {
            var s = new Synth(seconds + 0.4);
            var band = Filter.Band(f, 0.6);
            var high = Filter.High(1400);
            var n = (int)(seconds * Synth.Rate);
            double grain = 1;
            for (var i = 0; i < n; i++)
            {
                if (i % 90 == 0) grain = 0.45 + 0.55 * Math.Abs(s.Noise());
                var t = i / (double)Synth.Rate;
                var env = Math.Min(1, t / attack) * Math.Pow(1 - i / (double)n, 1.6);
                s.Add(i, high.Next(band.Next(s.Noise())) * env * grain);
            }
            return s;
        }

        // ---------------------------------------------------------------- whistle, buzzer, horn

        /// <summary>One piercing tone that warbles as the pea crosses the air stream, plus breath.</summary>
        private static Synth Whistle(double dur)
        {
            var s = new Synth(dur + 0.9);
            const double f = 2950;
            var breath = Filter.Band(f, 4);
            double p = 0, p2 = 0;
            for (var i = 0; i < (int)((dur + 0.07) * Synth.Rate); i++)
            {
                var t = i / (double)Synth.Rate;
                var pea = Math.Sin(2 * Math.PI * 41 * t);
                var pitch = f * (t < 0.045 ? 0.9 + 0.1 * t / 0.045 : t > dur - 0.05 ? 1 - 0.07 * Math.Min(1, (t - dur + 0.05) / 0.1) : 1) + 95 * pea;
                p += pitch / Synth.Rate;
                p2 += f * 2.01 / Synth.Rate;
                var env = t < 0.012 ? t / 0.012 : t < dur ? 1 : Math.Pow(0.001, (t - dur) / 0.07);
                s.Add(i, env * ((Math.Sin(2 * Math.PI * p) + 0.12 * Math.Sin(2 * Math.PI * p2)) * (0.62 + 0.38 * pea) + 0.22 * breath.Next(s.Noise())));
            }
            return s;
        }

        private static Synth Buzzer()
        {
            var s = new Synth(2.6);
            var phase = new double[3];
            var notes = new[] { 233.0, 235.5, 311.0 };
            const double dur = 1.5;
            for (var i = 0; i < (int)((dur + 0.05) * Synth.Rate); i++)
            {
                var t = i / (double)Synth.Rate;
                var v = 0.0;
                for (var k = 0; k < 3; k++)
                {
                    phase[k] += notes[k] / Synth.Rate;
                    v += phase[k] % 1 < 0.5 ? 0.33 : -0.33;
                }
                s.Add(i, v * Math.Min(1, t / 0.01) * Math.Min(1, (dur + 0.05 - t) / 0.05));
            }
            return s.Through(Filter.Low(2400)).Through(Filter.High(160));
        }

        /// <summary>Reeds a third or so apart, each slightly out of tune with itself, pushed hard. The pitch sags as the air comes on and is cut.</summary>
        private static Synth Horn(double[] notes, double dur, double cutoff)
        {
            var s = new Synth(dur + 2.2);
            var air = Filter.Band(900, 0.6);
            var phase = new double[notes.Length * 3];
            for (var i = 0; i < (int)((dur + 0.32) * Synth.Rate); i++)
            {
                var t = i / (double)Synth.Rate;
                var sag = t < 0.14 ? -55 * (1 - t / 0.14) : t > dur - 0.05 ? -70 * Math.Min(1, (t - dur + 0.05) / 0.35) : 0;
                var v = 0.0;
                for (var k = 0; k < notes.Length; k++)
                {
                    for (var d = 0; d < 2; d++)
                    {
                        phase[k * 3 + d] += notes[k] * Math.Pow(2, ((d == 0 ? -7 : 6) + sag) / 1200) / Synth.Rate;
                        v += 2 * (phase[k * 3 + d] % 1) - 1;
                    }
                    phase[k * 3 + 2] += notes[k] / 2 / Synth.Rate;
                    v += phase[k * 3 + 2] % 1 < 0.5 ? 0.22 : -0.22;
                }
                s.Add(i, (v + 0.05 * air.Next(s.Noise())) / notes.Length);
            }
            s.Drive(2.6).Through(Filter.Low(cutoff, 0.8)).Through(Filter.High(70));
            for (var i = 0; i < s.Data.Length; i++)
            {
                var t = i / (double)Synth.Rate;
                s.Data[i] *= (float)(t < 0.07 ? t / 0.07 : t < dur ? 1 : Math.Pow(0.0002, (t - dur) / 0.32));
            }
            return s;
        }

        // ---------------------------------------------------------------- the crowd

        private static readonly (double F, double Q, double Level)[] Ah = { (720, 5, 1), (1150, 6, 0.7), (2600, 6, 0.3) };
        private static readonly (double F, double Q, double Level)[] Oo = { (360, 5, 1), (780, 6, 0.6), (2300, 6, 0.08) };
        private static readonly (double F, double Q, double Level)[] Aw = { (540, 5, 1), (880, 6, 0.7), (2400, 6, 0.12) };

        /// <summary>Many throats through one shape of mouth.</summary>
        private static Synth Mouths(Synth voices, (double F, double Q, double Level)[] mouth)
        {
            var o = new Synth(voices.Seconds);
            foreach (var (f, q, level) in mouth)
            {
                var b = Filter.Band(f, q * 0.35);
                for (var i = 0; i < o.Data.Length; i++) o.Data[i] += (float)(b.Next(voices.Data[i]) * level);
            }
            return o;
        }

        /// <summary>One voice: a buzz with a wavering pitch, from <paramref name="t"/> for <paramref name="len"/> seconds.</summary>
        private static void Voice(Synth s, double t, double len, double f, Func<double, double> bend, double level)
        {
            var phase = (s.Noise() + 1) / 2;
            double waver = s.Between(4, 7), off = s.Between(0, 6);
            var start = (int)(t * Synth.Rate);
            var n = (int)(len * Synth.Rate);
            var pitch = f;
            for (var i = 0; i < n; i++)
            {
                var u = i / (double)n;
                if (i % 64 == 0) pitch = f * bend(u) * (1 + 0.012 * Math.Sin(off + 2 * Math.PI * waver * i / Synth.Rate));
                phase += pitch / Synth.Rate;
                if (phase >= 1) phase -= 1;
                var env = Math.Min(1, u / 0.12) * Math.Min(1, (1 - u) / 0.3);
                s.Add(start + i, (2 * phase - 1) * env * level);
            }
        }

        /// <summary>Everyone at once, near enough: an "ooh" or a groan.</summary>
        private static Synth Crowd(double seconds, int people, double low, double high, (double, double, double)[] mouth, Func<double, double, double> bend, double late, double tail)
        {
            var s = new Synth(seconds + tail);
            for (var k = 0; k < people; k++)
            {
                var t = s.Between(0, late) + (k % 5 == 0 ? s.Between(0, 0.25) : 0);
                var woman = k % 3 == 0;
                Voice(s, t, seconds * s.Between(0.7, 1), (woman ? 1.55 : 1) * s.Between(low, high * 0.65), u => bend(0, u), s.Between(0.4, 1));
            }
            var o = Mouths(s, mouth);
            var band = Filter.Band(900, 0.5);
            for (var i = 0; i < o.Data.Length; i++)
            {
                var u = i / (seconds * Synth.Rate);
                if (u < 1) o.Add(i, band.Next(s.Noise()) * 2.2 * Math.Sin(Math.PI * Math.Sqrt(u)));
            }
            return o;
        }

        /// <summary>Four thousand people talking: no word of it to be made out.</summary>
        private static Synth Murmur()
        {
            const double seconds = 9.2;
            var s = new Synth(seconds, 777);
            for (var k = 0; k < 420; k++)
            {
                var len = s.Between(0.12, 0.42); // a syllable or two
                var up = s.Between(-0.12, 0.12);
                Voice(s, s.Between(-0.2, seconds), len, s.Between(95, 240), u => 1 + up * u, s.Between(0.15, 0.7));
            }
            var o = Mouths(s, Ah);
            o.Mix(Mouths(s, Oo), 0, 0.7);
            var low = Filter.Low(650);
            var band = Filter.Band(480, 0.5);
            for (var i = 0; i < o.Data.Length; i++) o.Add(i, low.Next(band.Next(s.Noise())) * 5.5);
            return o;
        }

        /// <summary>On their feet: long shouts, clapping, and a few who can whistle.</summary>
        private static Synth Cheer()
        {
            const double seconds = 7.2;
            var s = new Synth(seconds, 4242);
            for (var k = 0; k < 190; k++)
            {
                var len = s.Between(0.7, 2.0);
                var rise = s.Between(0.05, 0.3);
                Voice(s, s.Between(-0.6, seconds), len, s.Between(170, 430), u => 1 + rise * Math.Sin(Math.PI * u), s.Between(0.3, 1));
            }
            var o = Mouths(s, Ah);
            var roar = Filter.Band(1000, 0.45);
            for (var i = 0; i < o.Data.Length; i++) o.Add(i, roar.Next(s.Noise()) * 9);
            for (var k = 0; k < 500; k++) o.Burst(s.Between(0, seconds), Filter.Band(s.Between(1100, 2300), 1.6), s.Between(0.8, 3), 0.022);
            for (var k = 0; k < 7; k++)
            {
                double t = s.Between(0, seconds - 0.8), f = s.Between(1900, 2700), p = 0;
                var n = (int)(0.5 * Synth.Rate);
                for (var i = 0; i < n; i++)
                {
                    var u = i / (double)n;
                    p += f * (1 + 0.25 * Math.Sin(Math.PI * u)) / Synth.Rate;
                    o.Add((int)(t * Synth.Rate) + i, Math.Sin(2 * Math.PI * p) * Math.Sin(Math.PI * u) * 0.8);
                }
            }
            return o;
        }

        /// <summary>To a level by how loud it is on the whole, for sounds that play round and round.</summary>
        private static Synth Finish2(this Synth s, double peak)
        {
            var most = 1e-9;
            foreach (var v in s.Data) most = Math.Max(most, Math.Abs(v));
            for (var i = 0; i < s.Data.Length; i++) s.Data[i] = (float)(s.Data[i] / most * peak);
            return s;
        }

        // ---------------------------------------------------------------- tunes

        private static double Key(int midi) => 440 * Math.Pow(2, (midi - 69) / 12.0);

        // (note, length in steps); 0 rests.
        private static readonly (int, double)[] OrganUpNotes = { (55, 1), (59, 1), (62, 1), (64, 2), (62, 1), (64, 1), (67, 4) };
        private static readonly (int, double)[] OrganWalkNotes = { (57, 1), (60, 1), (62, 1.5), (60, 0.5), (57, 1), (55, 1), (57, 2), (0, 1), (57, 1), (60, 1), (62, 1.5), (64, 0.5), (62, 1), (60, 1), (57, 3) };

        /// <summary>Drawbars out, through a tired loudspeaker in the rafters.</summary>
        private static Synth Organ((int Note, double Steps)[] tune, double step)
        {
            var total = 0.0;
            foreach (var (_, n) in tune) total += n * step;
            var s = new Synth(total + 1.6);
            var t = 0.0;
            foreach (var (note, steps) in tune)
            {
                var len = steps * step;
                if (note > 0)
                    foreach (var (up, level) in new[] { (0, 1.0), (-12, 0.6) })
                    {
                        var f = Key(note + 12 + up);
                        var n = (int)((len * 0.92 + 0.03) * Synth.Rate);
                        for (var i = 0; i < n; i++)
                        {
                            var at = i / (double)Synth.Rate;
                            var w = 2 * Math.PI * f * at + 0.35 * Math.Sin(2 * Math.PI * 6.2 * (t + at));
                            var v = Math.Sin(w) + 0.7 * Math.Sin(2 * w) + 0.5 * Math.Sin(3 * w) + 0.25 * Math.Sin(4 * w) + 0.18 * Math.Sin(6 * w);
                            s.Add((int)(t * Synth.Rate) + i, v * level * Math.Min(1, at / 0.008) * Math.Min(1, (n - i) / (0.03 * Synth.Rate)));
                        }
                    }
                t += len;
            }
            return s.Drive(0.5).Through(Filter.Low(4200)).Through(Filter.High(180));
        }

        // The hook, in sixteenths, two bars each: (step, note, length).
        private static readonly (int At, int Note, int Len)[] HookA = { (0, 76, 3), (3, 79, 3), (6, 76, 2), (10, 74, 2), (12, 71, 4), (16, 76, 3), (19, 79, 3), (22, 83, 2), (26, 81, 2), (28, 79, 4) };
        private static readonly (int At, int Note, int Len)[] HookB = { (0, 76, 3), (3, 79, 3), (6, 76, 2), (10, 74, 2), (12, 71, 4), (16, 74, 3), (19, 71, 3), (22, 69, 2), (24, 71, 8) };
        private static readonly int[] Roots = { 40, 40, 36, 38 }; // E, E, C, D

        /// <summary>Eight bars to shout along to.</summary>
        private static Synth Song()
        {
            const double beat = 60 / 132.0, step = beat / 4;
            const int bars = 8;
            var s = new Synth(bars * 4 * beat + 1.8);
            for (var bar = 0; bar < bars; bar++)
            {
                var t0 = bar * 4 * beat;
                for (var b = 0; b < 4; b++)
                {
                    s.Ping(t0 + b * beat, 130, 1.5, 0.26, 42);
                    s.Burst(t0 + b * beat, Filter.Band(3000), 0.3, 0.012);
                    if (b % 2 == 1)
                        foreach (var d in new[] { 0, 0.011, 0.023 }) s.Burst(t0 + b * beat + d, Filter.Band(1500, 0.9), 1.1, d > 0.02 ? 0.16 : 0.02);
                    s.Burst(t0 + (b + 0.5) * beat, Filter.High(7000), 0.4, 0.05);
                }
                var root = Roots[bar % 4];
                for (var k = 0; k < 8; k++) Reed(s, t0 + k * beat / 2, beat * 0.42, Key(root + (k % 4 == 3 ? 12 : 0)), 0.75, 700, 1);
                foreach (var n in new[] { 0, 7, 12 }) Reed(s, t0, beat * 1.4, Key(root + 24 + n), 0.26, 2200, 2);
            }
            for (var k = 0; k < bars / 2; k++)
                foreach (var (at, note, len) in k % 2 == 0 ? HookA : HookB) Reed(s, k * 8 * beat + at * step, len * step * 0.95, Key(note), 0.42, 3800, 2);
            // "Hey!" on the last beat of every other bar.
            for (var bar = 1; bar < bars; bar += 2)
                s.Mix(Crowd(0.24, 34, 190, 330, Ah, (t, u) => 1.1 - 0.15 * u, 0.02, 0.1).Finish(1), (bar * 4 + 3) * beat, 0.8);
            return s.Drive(0.55);
        }

        /// <summary>Fourteen bars in the dark: a drum and one low note, then more of both every other bar, and chords over it at the end.</summary>
        private static Synth March()
        {
            const double beat = 60 / 122.0;
            const int bars = 14;
            var s = new Synth(bars * 4 * beat + 2.2);
            var roots = new[] { 33, 33, 29, 31 }; // A, A, F, G
            for (var bar = 0; bar < bars; bar++)
            {
                var (t0, root) = (bar * 4 * beat, roots[bar / 2 % 4]);
                for (var b = 0; b < 4; b++)
                {
                    s.Ping(t0 + b * beat, 118, 1.6, 0.30, 38);
                    s.Burst(t0 + b * beat, Filter.Band(2400), 0.22, 0.010);
                    if (bar >= 2 && b % 2 == 1)
                        foreach (var d in new[] { 0, 0.012, 0.026 }) s.Burst(t0 + b * beat + d, Filter.Band(1300, 0.8), 1.2, d > 0.02 ? 0.22 : 0.02);
                    if (bar >= 4) s.Burst(t0 + (b + 0.5) * beat, Filter.High(7500), 0.32, 0.045);
                }
                // The low note goes on like an engine, in eighths, with the fourth of them up an octave.
                for (var k = 0; k < 8; k++) Reed(s, t0 + k * beat / 2, beat * 0.40, Key(root + (k % 4 == 3 ? 12 : 0)), 0.85, bar < 4 ? 420 : 760, 2);
                // Tom-toms into every other bar.
                if (bar % 2 == 1)
                    for (var k = 0; k < 4; k++) s.Ping(t0 + (3 + k * 0.25) * beat, 210 - k * 28, 0.9, 0.16, 90);
                if (bar >= 6)
                    foreach (var n in new[] { 0, 7, 12, 19 }) Reed(s, t0, beat * (bar % 2 == 0 ? 3.7 : 2.8), Key(root + 24 + n), 0.20, bar < 10 ? 1500 : 2600, 2);
                if (bar >= 10)
                    foreach (var (at, up) in new[] { (0.0, 24), (1.5, 27), (3.0, 22) }) Reed(s, t0 + at * beat, beat * 0.9, Key(root + 12 + up), 0.26, 3200, 2);
            }
            // It arrives: a wind up to the seventh bar, where the chords come in.
            s.Mix(Crowd(2 * beat, 24, 160, 300, Ah, (t, u) => 0.8 + 0.5 * u, 0.6, 0.1).Finish(0.7), (6 * 4 - 2) * beat, 0.7);
            return s.Drive(0.5);
        }

        private static void Reed(Synth s, double t, double len, double f, double level, double cutoff, int voices)
        {
            var filter = Filter.Low(cutoff, 0.9);
            double a = 0, b = 0.31;
            var n = (int)(len * Synth.Rate);
            for (var i = 0; i < n; i++)
            {
                a += f * 0.996 / Synth.Rate;
                b += f * 1.005 / Synth.Rate;
                var v = 2 * (a % 1) - 1;
                if (voices > 1) v = (v + 2 * (b % 1) - 1) * 0.6;
                var env = Math.Min(1, i / (0.006 * Synth.Rate)) * Math.Min(1, (n - i) / (0.03 * Synth.Rate));
                s.Add((int)(t * Synth.Rate) + i, filter.Next(v) * env * level);
            }
        }
    }
}
