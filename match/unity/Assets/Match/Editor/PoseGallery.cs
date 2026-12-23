#nullable enable
using System;
using System.IO;
using HockeyGM.Match.Maths;
using HockeyGM.Match.Physics;
using HockeyGM.Match.Sim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace HockeyGM.Game.Editor
{
    /// <summary>
    /// Photographs every motion as a strip of moments, to look at the animation without playing: one picture
    /// per motion in the folder after -gallery (or Builds/gallery).
    /// </summary>
    public static class PoseGallery
    {
        /// <summary>Only the strips whose names have one of these words in them; all of them if there are none.</summary>
        public static string[] Only = Array.Empty<string>();
        private const int Frames = 6, Wide = 300, High = 340;

        [MenuItem("HockeyGM/Pose gallery")]
        public static void Shoot()
        {
            var args = Environment.GetCommandLineArgs();
            var at = Array.IndexOf(args, "-gallery");
            var dir = at >= 0 ? args[at + 1] : "Builds/gallery";
            Directory.CreateDirectory(dir);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.6f, 0.66f);
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.1f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(50, 160, 0);
            Shapes.Primitive(PrimitiveType.Cube, "Ice", new GameObject("Rink").transform, Mats.Solid(new Color(0.86f, 0.91f, 0.95f))).transform.SetLocalPositionAndRotation(new Vector3(0, -0.5f, 0), Quaternion.identity);
            GameObject.Find("Ice").transform.localScale = new Vector3(60, 1, 60);
            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.6f, 0.65f, 0.7f);
            cam.fieldOfView = 30;

            var ready = new Vector3(-(float)Stick.ReadySide, 0, (float)Stick.ReadyAhead) * 1.6f; // an ordinary reach
            MotionInput Skate(Vector3 v, Vector3 push, bool drive = true) => new MotionInput { Velocity = v, Push = push, Driving = drive, Blade = ready };
            // Standing about with one hand on it, waiting for a pass with both, and moving the puck.
            MotionInput Free(MotionInput i, bool all = false) { i.HandOff = 1; i.Hustle = all; return i; }
            MotionInput Puck(MotionInput i, float t, float wide) { i.Carrying = true; i.Blade = new Vector3(-0.28f * 1.6f + wide * Mathf.Sin(t * 8.5f), 0, ready.z - 0.05f); return i; }
            Strip(dir, "stand-easy", cam, false, 0.1f, _ => Free(Skate(Vector3.zero, Vector3.zero, false)));
            Strip(dir, "stand-ready", cam, false, 0.1f, _ => Skate(Vector3.zero, Vector3.zero, false));
            Strip(dir, "stand-handling", cam, false, 0.12f, t => Puck(Skate(Vector3.zero, Vector3.zero, false), t, 0.42f));
            // His hands, close to, from in front and from the side of the one on the knob.
            Strip(dir, "hands-easy", cam, false, 0.1f, _ => Free(Skate(Vector3.zero, Vector3.zero, false)), near: true);
            Strip(dir, "hands-handling", cam, false, 0.12f, t => Puck(Skate(Vector3.zero, Vector3.zero, false), t, 0.42f), near: true);
            Strip(dir, "skate-easy", cam, false, 0.25f, _ => Free(Skate(new Vector3(0, 0, 5.5f), new Vector3(0, 0, 0.4f))));
            Strip(dir, "skate-ready", cam, false, 0.25f, _ => Skate(new Vector3(0, 0, 5.5f), new Vector3(0, 0, 0.4f)));
            Strip(dir, "skate-handling", cam, false, 0.12f, t => { var i = Puck(Skate(new Vector3(0, 0, 5.5f), new Vector3(0, 0, 0.4f)), t * 0.7f, 0.2f); i.Blade.z += 0.12f; return i; });
            Strip(dir, "sprint", cam, false, 0.12f, _ => Free(Skate(new Vector3(0, 0, 9), new Vector3(0, 0, 1.5f)), true));
            Strip(dir, "sprint-start", cam, false, 0.10f, _ => Free(Skate(new Vector3(0, 0, 3), new Vector3(0, 0, 6)), true));
            Strip(dir, "sprint-puck", cam, false, 0.12f, t => { var i = Puck(Free(Skate(new Vector3(0, 0, 8.5f), new Vector3(0, 0, 1.2f)), true), t * 0.4f, 0.1f); i.Blade.z += 0.35f; return i; });
            Strip(dir, "glide", cam, false, 0.1f, _ => Skate(new Vector3(0, 0, 6), Vector3.zero, false));
            Strip(dir, "stride-start", cam, false, 0.1f, _ => Skate(new Vector3(0, 0, 3), new Vector3(0, 0, 6)));
            Strip(dir, "stride-speed", cam, false, 0.13f, _ => Skate(new Vector3(0, 0, 8.5f), new Vector3(0, 0, 0.5f)));
            Strip(dir, "crossover-left", cam, false, 0.12f, _ => Skate(new Vector3(0, 0, 7), new Vector3(-8, 0, 0.5f)));
            Strip(dir, "tight-turn", cam, false, 0.1f, _ => Skate(new Vector3(0, 0, 6), new Vector3(10, 0, 0), false));
            Strip(dir, "stop", cam, false, 0.06f, t => t < 0.06f ? Skate(new Vector3(0, 0, 7), Vector3.zero) : Skate(new Vector3(0, 0, 7 - 10 * t), new Vector3(0, 0, -14)), 0.0f);
            Strip(dir, "backward", cam, false, 0.13f, _ => Skate(new Vector3(0, 0, -5), new Vector3(0, 0, -0.5f)));
            Strip(dir, "slap-shot", cam, false, 0, _ => default, 0.5f, ActionKind.SlapShot);
            Strip(dir, "wrist-shot", cam, false, 0, _ => default, 0.5f, ActionKind.WristShot);
            Strip(dir, "one-timer", cam, false, 0, _ => default, 0.5f, ActionKind.OneTimer);
            Strip(dir, "pass", cam, false, 0, _ => default, 0.5f, ActionKind.ForehandPass);
            // The same shots from a standstill and at full stride: he sets his feet for one and skates through the other.
            foreach (var (tag, pace) in new[] { ("standing", 0f), ("in-stride", 7.5f) })
            {
                Strip(dir, "wrist-shot-" + tag, cam, false, 0, _ => default, 0.5f, ActionKind.WristShot, pace: pace);
                Strip(dir, "snap-shot-" + tag, cam, false, 0, _ => default, 0.5f, ActionKind.SnapShot, pace: pace);
            }
            Strip(dir, "backhand-shot", cam, false, 0, _ => default, 0.5f, ActionKind.Backhand);
            Strip(dir, "one-timer-standing", cam, false, 0, _ => default, 0.5f, ActionKind.OneTimer, pace: 0);
            // About the zone without the puck: drifting, looking for it, a push now and then.
            Strip(dir, "zone-watching", cam, false, 0.3f, t => { var i = Skate(new Vector3(1.2f * Mathf.Sin(t * 1.3f), 0, 2.8f), new Vector3(1.5f * Mathf.Cos(t * 1.3f), 0, 0.2f)); i.Watch = Quaternion.Euler(0, 95 * Mathf.Sin(t * 1.7f), 0) * new Vector3(0, 0, 8); return i; });
            Strip(dir, "body-check", cam, false, 0, _ => default, 0.5f, ActionKind.BodyCheck);
            Strip(dir, "shot-block", cam, false, 0, _ => default, 0.5f, ActionKind.ShotBlock);
            Strip(dir, "poke", cam, false, 0, _ => default, 0.5f, ActionKind.PokeCheck);
            MotionInput One(MotionInput i, Vector3? blade = null, Vector3? fend = null) { i.HandOff = 1; i.Fend = fend; if (blade is Vector3 b) i.Blade = b; return i; }
            Strip(dir, "one-hand-glide", cam, false, 0.1f, _ => One(Skate(new Vector3(0, 0, 6), Vector3.zero, false)));
            Strip(dir, "one-hand-stride", cam, false, 0.13f, _ => One(Skate(new Vector3(0, 0, 8.5f), new Vector3(0, 0, 0.5f))));
            Strip(dir, "one-hand-backward", cam, false, 0.13f, _ => One(Skate(new Vector3(0, 0, -5), new Vector3(0, 0, -0.5f)), new Vector3(0.1f, 0, 1.5f)));
            Strip(dir, "one-hand-reach", cam, false, 0.1f, t => One(Skate(new Vector3(0, 0, 3), Vector3.zero, false), Quaternion.Euler(0, -70 + 280 * t, 0) * new Vector3(0, 0, 1.9f)));
            Strip(dir, "one-hand-fend", cam, false, 0.13f, _ => One(Skate(new Vector3(0, 0, 5), new Vector3(0, 0, 1)), null, new Vector3(-0.9f, 0, 0.2f)));
            Strip(dir, "hand-off-and-on", cam, false, 0.05f, t => { var i = Skate(new Vector3(0, 0, 6), Vector3.zero, false); i.HandOff = Mathf.PingPong(t * 6.6f, 1); return i; }, 0.0f);
            Strip(dir, "fall", cam, false, 0.08f, t => { var i = Skate(new Vector3(0, 0, 4), Vector3.zero, false); i.Down = t > 0.02f; return i; }, 0.0f);
            // A toe drag: out wide, hooked and pulled in, held there, then taken across.
            MotionInput Drag(float t)
            {
                var from = new Vector3(-1.28f, 0, 0.58f);
                var feet = new Vector3(-0.35f, 0, 0.44f);
                var at_ = t < 0.2f ? from : t < 0.5f ? Vector3.MoveTowards(from, feet, 6 * (t - 0.2f)) : Vector3.MoveTowards(feet, new Vector3(0.85f, 0, 0.62f), 6 * (t - 0.5f));
                return new MotionInput { Velocity = new Vector3(0, 0, 4), Blade = at_, Carrying = true, Toe = t >= 0.2f && t < 0.55f, Watch = new Vector3(0, 0, 6) };
            }
            Strip(dir, "toe-drag", cam, false, 0.07f, Drag, 0.17f, near: true);
            // Knocks: swayed, off his feet, and flattened, from each side, then getting up.
            MotionInput Knock(float t, KnockKind kind, Vector3 push, float after, float lasts, Vector3 v, float lift = 0, float spin = 0, float wall = 20)
            {
                var hit = t > 0.05f;
                var slow = Mathf.Max(0, 1 - 0.35f * (t - 0.05f));
                return new MotionInput
                {
                    Velocity = hit ? (v + push) * slow : v, Blade = ready, Down = hit && kind >= KnockKind.Fall && t < lasts, DownLeft = lasts - t, Stumbling = hit && t < 0.4f,
                    Knock = hit ? new Knock { Kind = kind, Ticks = (int)((t - 0.05f) * 60), Lift = lift, Spin = spin } : default, KnockPush = push, Wall = Vector3.left, WallOff = wall,
                };
            }
            Strip(dir, "knock-bump", cam, false, 0.10f, t => Knock(t, KnockKind.Bump, new Vector3(-2.2f, 0, 0), 0, 0, new Vector3(0, 0, 5)), 0.0f);
            Strip(dir, "knock-stumble", cam, false, 0.10f, t => Knock(t, KnockKind.Stumble, new Vector3(3.7f, 0, 0), 0, 0, new Vector3(0, 0, 5)), 0.0f);
            Strip(dir, "knock-fall", cam, false, 0.12f, t => Knock(t, KnockKind.Fall, new Vector3(4.6f, 0, -2), 0, 9, new Vector3(0, 0, 4), 0.3f, 2), 0.0f);
            Strip(dir, "knock-flat-front", cam, false, 0.12f, t => Knock(t, KnockKind.Ragdoll, new Vector3(0, 0, -7.5f), 0, 9, new Vector3(0, 0, 6), 1.4f, 1), 0.0f);
            Strip(dir, "knock-flat-side", cam, false, 0.12f, t => Knock(t, KnockKind.Ragdoll, new Vector3(-7, 0, 1), 0, 9, new Vector3(0, 0, 4), 1.4f, 4), 0.0f);
            Strip(dir, "knock-flat-back", cam, false, 0.12f, t => Knock(t, KnockKind.Ragdoll, new Vector3(1, 0, 7), 0, 9, new Vector3(0, 0, 2), 1.2f), 0.0f);
            Strip(dir, "knock-boards", cam, false, 0.12f, t => { var i = Knock(t, KnockKind.Ragdoll, new Vector3(7, 0, 1), 0, 9, new Vector3(0, 0, 3), 1.2f, 0, 0.55f); if (t > 0.1f) i.Velocity.x = 0; return i; }, 0.0f);
            Strip(dir, "knock-get-up", cam, false, 0.20f, t => Knock(t, KnockKind.Fall, new Vector3(4.6f, 0, -2), 0, 1.5f, new Vector3(0, 0, 4), 0.3f, 2), 0.75f);
            // Goalies: the stances the match can put him in, the moves between them, and the ways he holds a puck.
            MotionInput Goalie(GoalieStance stance, float down, int side = 0, Vector3 v = default, GoalieMove move = GoalieMove.Set, Vec3? glove = null, HoldKind hold = HoldKind.None, float kick = 0)
            {
                var (stood, stoodB) = GoalieGear.Hands(GoalieStance.Stand, 0);
                var (set, setB) = GoalieGear.Hands(stance, side);
                var k = new GoalieBody { Stance = stance, Side = side, Down = down, Move = move, Kick = kick, Hold = hold };
                (k.Glove, k.Blocker) = (glove ?? stood + (set - stood) * down, stoodB + (setB - stoodB) * down);
                return new MotionInput { Blade = new Vector3(0, 0, 0.6f), Velocity = v, Keeper = k, Watch = new Vector3(side * -4, 0, side == 0 ? 6 : 0.5f) };
            }
            Strip(dir, "goalie-stance", cam, true, 0.12f, _ => Goalie(GoalieStance.Stand, 0));
            Strip(dir, "goalie-shuffle", cam, true, 0.12f, _ => Goalie(GoalieStance.Stand, 0, 0, new Vector3(1.4f, 0, 0), GoalieMove.Shuffle));
            Strip(dir, "goalie-tpush", cam, true, 0.12f, _ => Goalie(GoalieStance.Stand, 0, 0, new Vector3(-3.6f, 0, 0), GoalieMove.Push));
            Strip(dir, "goalie-butterfly", cam, true, 0.05f, t => Goalie(GoalieStance.Butterfly, Mathf.Clamp01(t / 0.2f)), 0.0f);
            Strip(dir, "goalie-slide", cam, true, 0.08f, _ => Goalie(GoalieStance.Butterfly, 1, 0, new Vector3(2.8f, 0, 0), GoalieMove.Slide));
            Strip(dir, "goalie-pad", cam, true, 0.05f, t => Goalie(GoalieStance.Butterfly, Mathf.Clamp01(t / 0.2f), kick: -0.35f * Mathf.Clamp01(t / 0.2f)), 0.0f);
            Strip(dir, "goalie-recover", cam, true, 0.1f, t => Goalie(GoalieStance.Butterfly, Mathf.Clamp01(1 - t / 0.55f), move: GoalieMove.Recover), 0.0f);
            Strip(dir, "goalie-rvh-left", cam, true, 0.06f, t => Goalie(GoalieStance.Rvh, Mathf.Clamp01(t / 0.2f), 1), 0.0f);
            Strip(dir, "goalie-rvh-right", cam, true, 0.06f, t => Goalie(GoalieStance.Rvh, Mathf.Clamp01(t / 0.2f), -1), 0.0f);
            // The puck behind the net: he stays on his post, square to the ice, and looks back over that shoulder.
            foreach (var p in new[] { 1, -1 })
                Strip(dir, p > 0 ? "goalie-behind-left" : "goalie-behind-right", cam, true, 0.12f, t => { var i = Goalie(GoalieStance.Rvh, Mathf.Clamp01(t / 0.2f), p); i.Watch = new Vector3(-p * 2.2f + p * 2.6f * t, 0, -1.4f); return i; }, 0.0f);
            Strip(dir, "goalie-vh", cam, true, 0.06f, t => Goalie(GoalieStance.Vh, Mathf.Clamp01(t / 0.2f), 1), 0.0f);
            Strip(dir, "goalie-glove", cam, true, 0.05f, t => Goalie(GoalieStance.Stand, 0, glove: new Vec3(0.34, 0.46 + 0.3 * Mathf.Clamp01(t / 0.15f), 0.8 + 0.25 * Mathf.Clamp01(t / 0.15f))), 0.0f);
            Strip(dir, "goalie-swallow", cam, true, 0.05f, t => Goalie(GoalieStance.Butterfly, Mathf.Clamp01(t / 0.2f), glove: new Vec3(0.34, 0.12, 0.42), hold: HoldKind.Body), 0.0f);
            Strip(dir, "goalie-cover", cam, true, 0.05f, t => Goalie(GoalieStance.Butterfly, 1, glove: new Vec3(0.34, 0.52, 0.56) + (new Vec3(0.75, 0.20, 0.07) - new Vec3(0.34, 0.52, 0.56)) * Mathf.Clamp01(t / 0.2f), hold: t > 0.1f ? HoldKind.Cover : HoldKind.None), 0.0f);
            Debug.Log("GALLERY done");
        }

        /// <param name="settle">Seconds of the motion before the first picture.</param>
        private static void Strip(string dir, string name, Camera cam, bool goalie, float every, Func<float, MotionInput> at, float settle = 1.2f, ActionKind action = ActionKind.None, bool near = false, float pace = 4)
        {
            if (Only.Length > 0 && !Array.Exists(Only, name.Contains)) return;
            // A shot is over in half a second: twice as many pictures, from his stick side and from in front.
            var shot = ActionSpec.Of(action).IsShot;
            var Frames = shot ? 12 : PoseGallery.Frames;
            var sheet = new Texture2D(Wide * Frames, High * 2, TextureFormat.RGB24, false);
            var fig = new SkaterFigure(name, goalie, 1, 1.85f, 0.4f, new GameObject("Men").transform, null);
            var design = Designs.Parts.Default("REG", new[] { "#c8102e", "#0033a0" });
            new TeamKit(design, design.Home, "Pats").Dress(fig.Model, "Coleford", goalie ? "31" : "19", now: true);
            fig.Show(true);
            fig.Label.gameObject.SetActive(false);
            var spec = ActionSpec.Of(action);
            float clock = 0;
            var tick = 0;
            void Run(float dt)
            {
                var i = action == ActionKind.None ? at(clock) : new MotionInput { Velocity = new Vector3(0, 0, pace), Driving = pace > 5, Push = new Vector3(0, 0, pace > 5 ? 0.6f : 0), Cocked = action == ActionKind.OneTimer && tick == 0 && clock > settle - 0.4f, Blade = Acting(action, tick, spec, pace), HandOff = action == ActionKind.PokeCheck ? Mathf.Clamp01(tick / 9f) : 0 };
                if (action != ActionKind.None && clock >= settle)
                {
                    var n = spec.Windup + spec.Release + spec.Recovery;
                    if (tick < n)
                    {
                        i.Action = action;
                        i.Struck = tick >= spec.Windup + (action == ActionKind.OneTimer ? 4 : 0);
                        i.Progress = tick < spec.Windup ? tick / (float)spec.Windup : tick < spec.Windup + spec.Release ? 1 + (tick - spec.Windup) / (float)spec.Release : 2 + (tick - spec.Windup - spec.Release) / (float)spec.Recovery;
                    }
                    tick++;
                }
                i.Dt = dt;
                fig.Draw(Vector3.zero, Math.PI / 2, i);
                clock += dt;
            }
            while (clock < settle) Run(1 / 60f);
            Run(1 / 60f);
            var total = spec.Windup + spec.Release + spec.Recovery;
            // Unity skins a mesh once a frame, and these are all one frame: bake each pose instead.
            var skin = fig.Model.Skin!;
            var baked = new GameObject("Baked");
            baked.transform.SetParent(skin.transform.parent, false);
            baked.AddComponent<MeshRenderer>().sharedMaterials = skin.sharedMaterials;
            var filter = baked.AddComponent<MeshFilter>();
            skin.enabled = false;
            for (var f = 0; f < Frames; f++)
            {
                var mesh = new Mesh();
                skin.BakeMesh(mesh, true);
                filter.sharedMesh = mesh;
                baked.transform.SetPositionAndRotation(skin.transform.position, skin.transform.rotation);
                baked.transform.localScale = skin.transform.localScale;
                for (var v = 0; v < 2; v++)
                {
                    cam.transform.position = v == 0 ? new Vector3(-3.0f, 1.7f, 3.4f) : new Vector3(0.6f, 6.0f, -3.6f);
                    cam.transform.LookAt(new Vector3(0, v == 0 ? 0.85f : 0.6f, 0.15f));
                    if (shot)
                    {
                        cam.transform.position = v == 0 ? new Vector3(-5.2f, 1.2f, 0.35f) : new Vector3(-0.3f, 1.2f, 5.6f);
                        cam.transform.LookAt(new Vector3(v == 0 ? 0 : -0.3f, 0.95f, v == 0 ? 0.35f : 0));
                    }
                    if (near)
                    {
                        cam.transform.position = v == 0 ? new Vector3(-0.6f, 1.5f, 2.3f) : new Vector3(2.3f, 1.4f, 0.5f);
                        cam.transform.LookAt(new Vector3(0, 0.95f, 0.3f));
                    }
                    var rt = RenderTexture.GetTemporary(Wide, High, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB, 4);
                    cam.targetTexture = rt;
                    cam.Render();
                    RenderTexture.active = rt;
                    sheet.ReadPixels(new Rect(0, 0, Wide, High), f * Wide, v == 0 ? High : 0);
                    RenderTexture.active = null;
                    cam.targetTexture = null;
                    RenderTexture.ReleaseTemporary(rt);
                }
                if (action == ActionKind.None) for (float s = 0; s < every - 1e-4f; s += 1 / 60f) Run(1 / 60f);
                else for (var k = 0; k < Mathf.Max(1, (shot ? total + 14 : total) / Frames); k++) Run(1 / 60f);
            }
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), sheet.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(fig.Root.parent.gameObject);
        }

        /// <summary>About where the core puts the blade during an action.</summary>
        private static Vector3 Acting(ActionKind a, int tick, ActionSpec spec, float pace) =>
            a == ActionKind.PokeCheck && tick >= spec.Windup && tick < spec.Windup + spec.Release ? new Vector3(0, 0, 2.0f)
            : a == ActionKind.WristShot && pace < Stick.SetFeet && tick > 0 && tick < spec.Windup ? new Vector3(-0.75f, 0, tick < 0.55f * spec.Windup ? Mathf.Lerp(0.65f, 0.15f, tick / 6f) : Mathf.Lerp(0.15f, 0.9f, (tick - 6) / 6f))
            : a == ActionKind.Backhand ? new Vector3(0.35f, 0, 0.8f)
            : a == ActionKind.ShotBlock ? new Vector3(0, 0, 0.7f) : new Vector3(-0.6f, 0, 0.65f);
    }
}
