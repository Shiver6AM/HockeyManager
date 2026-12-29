#nullable enable
using HockeyGM.Match.Physics;
using HockeyGM.Match.Sim;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>
    /// A man's whole body at one moment of a shot. Places are from the middle of where he stands: out to his forehand, up off
    /// the ice, and ahead toward the net; angles are in degrees, turned toward his forehand.
    /// </summary>
    public struct ShotPose
    {
        /// <summary>Hips: which way they face and where they are.</summary>
        public float HipTurn;
        public Vector3 Hips;
        /// <summary>Chest: which way it faces, how far he bends over the puck, and how far he leans at the net.</summary>
        public float ChestTurn, Bend, Lean;
        /// <summary>Skates: the front one steps at the net, the back one drives and then trails. Turn is the way the toe points, Toe how far it's tipped down.</summary>
        public Vector3 Front, Back;
        public float FrontTurn, BackTurn, BackToe;
        /// <summary>The top hand, and where the middle of the blade is when it isn't at the puck; Free is how much it isn't (0 to 1).</summary>
        public Vector3 Hand, Blade;
        public float Free;
        /// <summary>How far apart his hands are, and the bend of the shaft, in metres.</summary>
        public float Spread, Bow;
        /// <summary>How far each elbow is swung from where it would hang by itself, out and up from his body, in degrees.</summary>
        public float TopElbow, LowElbow;

        public static ShotPose Mix(in ShotPose a, in ShotPose b, float t) => new ShotPose
        {
            HipTurn = Mathf.Lerp(a.HipTurn, b.HipTurn, t), Hips = Vector3.Lerp(a.Hips, b.Hips, t), ChestTurn = Mathf.Lerp(a.ChestTurn, b.ChestTurn, t),
            Bend = Mathf.Lerp(a.Bend, b.Bend, t), Lean = Mathf.Lerp(a.Lean, b.Lean, t), Front = Vector3.Lerp(a.Front, b.Front, t), Back = Vector3.Lerp(a.Back, b.Back, t),
            FrontTurn = Mathf.Lerp(a.FrontTurn, b.FrontTurn, t), BackTurn = Mathf.Lerp(a.BackTurn, b.BackTurn, t), BackToe = Mathf.Lerp(a.BackToe, b.BackToe, t),
            Hand = Vector3.Lerp(a.Hand, b.Hand, t), Blade = Vector3.Lerp(a.Blade, b.Blade, t), Free = Mathf.Lerp(a.Free, b.Free, t),
            TopElbow = Mathf.Lerp(a.TopElbow, b.TopElbow, t), LowElbow = Mathf.Lerp(a.LowElbow, b.LowElbow, t), Spread = Mathf.Lerp(a.Spread, b.Spread, t), Bow = Mathf.Lerp(a.Bow, b.Bow, t),
        };
    }

    /// <summary>
    /// How each shot goes, from slow-motion video (docs/hockey-motion-notes.md, "Shots, frame by frame"). Every shot is a list
    /// of moments timed in seconds from when the puck leaves the blade (<see cref="ShotSheet"/>), with one smooth curve through them: nothing stops
    /// and starts again in the middle of a swing. The order is what makes it a shot: he steps, his hips open, his
    /// shoulders follow, his hands last.
    /// </summary>
    public static class Shots
    {
        /// <summary>Middle of the blade to the hand on the knob.</summary>
        private const float Length = 1.47f;
        private const float StandOff = 0.10f;
        /// <summary>How far out from the line of his skates a puck on his backhand should be.</summary>
        private const float ArmsLength = 0.63f;
        /// <summary>When a stick held up for a one-timer is at the top.</summary>
        public const float Top = -0.24f;
        /// <summary>A slap shot wound up by hand: where the stick leaves the ice, and where he holds it until he swings.</summary>
        public const float Begins = -0.44f, Held = -0.20f;

        /// <summary>The moment on the way down when the blade is at this height.</summary>
        public static float Down(float height)
        {
            for (var t = Held; t < -0.04f; t += 0.01f) if (Pose(ActionKind.SlapShot, t, 0).Blade.y <= height + 0.01f) return t;
            return -0.04f;
        }

        /// <summary>The shots there are poses for; a one-timer is a slap shot at a puck that's coming.</summary>
        public static readonly string[] Names = { "Slap", "Wrist", "Snap", "Backhand" };
        private const string File = "Players/Shots";

        private static ShotSheet? _sheet;
        private static bool _played; // (the editor keeps these after a game: what's in the project is used again once it's over)

        /// <summary>The poses in use: the owner's own from the shot studio if there are any on this computer, or the game's.</summary>
        public static ShotSheet Sheet
        {
            get
            {
                if (_sheet == null || _played != Application.isPlaying) Sheet = (Application.isPlaying ? ShotSheet.Mine() : null) ?? Built();
                return _sheet!;
            }
            set => (_sheet, _played) = (value, Application.isPlaying);
        }

        /// <summary>The poses the game came with.</summary>
        public static ShotSheet Built()
        {
            var file = Resources.Load<TextAsset>(File);
            if (file == null) throw new System.InvalidOperationException("The shots' poses are missing: Resources/Players/Shots.txt");
            return ShotSheet.Read(file.text);
        }

        public static string? Name(ActionKind kind) => kind switch
        {
            ActionKind.SlapShot => "Slap", ActionKind.OneTimer => "Slap", ActionKind.WristShot => "Wrist", ActionKind.SnapShot => "Snap", ActionKind.Backhand => "Backhand", _ => null,
        };

        /// <summary>Shots that take the stick up behind him, where the blade opens on the way.</summary>
        public static bool Swung(ActionKind kind) => kind == ActionKind.SlapShot || kind == ActionKind.OneTimer;

        public static bool Has(ActionKind kind) => Name(kind) != null;

        /// <summary>When he starts to come out of it, back to skating.</summary>
        public static float Finish(ActionKind kind) => kind == ActionKind.SlapShot || kind == ActionKind.OneTimer ? 0.45f : kind == ActionKind.Backhand ? 0.27f : 0.30f;

        /// <summary>His body this many seconds after the puck left (before it, less than nothing).</summary>
        /// <param name="pace">0 standing, 1 at speed: then his skates run the way he's going, he turns less, and he finishes lower.</param>
        public static ShotPose Pose(ActionKind kind, float t, float pace, float wide = 0.72f)
        {
            var v = new float[ShotSheet.Width];
            Sheet[Name(kind) ?? "Wrist"].At(t, v);
            float V(int k) => v[k];
            var set = 1 - pace;
            var o = new ShotPose
            {
                HipTurn = V(1) * Mathf.Lerp(0.6f, 1, set), Hips = new Vector3(V(2), V(3), V(4)), ChestTurn = V(5) * Mathf.Lerp(0.8f, 1, set), Bend = V(6), Lean = V(7),
                Front = new Vector3(V(8), V(9), V(10) * Mathf.Lerp(0.75f, 1, set)), FrontTurn = V(11), Back = new Vector3(V(12), V(13), V(14) * Mathf.Lerp(0.8f, 1, set)), BackTurn = V(15), BackToe = V(16),
                Hand = new Vector3(V(17), V(18), V(19)), Blade = new Vector3(V(20), V(21), V(22)), Free = Mathf.Clamp01(V(23)), Spread = V(24), Bow = Mathf.Max(0, V(25)), TopElbow = V(26), LowElbow = V(27),
            };
            // One skate wide of the other at speed, or he'd be on a tightrope.
            o.Front.x -= 0.11f * pace;
            o.Back.x += 0.11f * pace;
            if (t > 0 && kind != ActionKind.SlapShot && kind != ActionKind.OneTimer) o.Blade.y = Mathf.Lerp(o.Blade.y, 0.55f * o.Blade.y, pace);
            // He stands this far off the puck: at the moment it's hit it's about 0.80 m out from the line of his skates.
            var off = kind == ActionKind.Backhand ? ArmsLength - Mathf.Clamp(wide, 0.45f, 1) : -StandOff;
            o.Hips.x += off;
            o.Front.x += off;
            o.Back.x += off;
            o.Hand.x += off;
            o.Blade.x += off;
            // The blade is a stick's length from the hand.
            o.Blade = o.Hand + (o.Blade - o.Hand).normalized * Length;
            o.Blade.y = Mathf.Max(0, o.Blade.y);
            return o;
        }
    }
}
