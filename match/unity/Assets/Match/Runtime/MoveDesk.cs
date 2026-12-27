#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using HockeyGM.Match.Sim;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>
    /// Changing how a man moves, one moment at a time: what the animation studio's handles, rings and dials do. Everything here is as it's seen
    /// on him: metres and degrees in his own space, his own left and right, whichever way he shoots.
    /// </summary>
    public sealed class MoveDesk
    {
        public static readonly (ActionKind Kind, string Name, string Title)[] ShotKinds =
        {
            (ActionKind.SlapShot, "Slap", "Slap shot"), (ActionKind.WristShot, "Wrist", "Wrist shot"), (ActionKind.SnapShot, "Snap", "Snap shot"), (ActionKind.Backhand, "Backhand", "Backhand"),
        };

        private readonly PlayerModel _skater, _goalie;
        private readonly Action<MoveSheet>? _keep;
        private readonly List<(MoveSheet Sheet, string Name)> _past = new List<(MoveSheet, string)>(), _next = new List<(MoveSheet, string)>();
        private string _what = "";

        public MoveSheet Sheet { get; private set; }
        public MoveGroup Group { get; private set; } = MoveGroup.Shot;
        public string Name { get; private set; } = "Slap";
        /// <summary>+1 shoots left.</summary>
        public int Hand { get; private set; } = 1;
        public float Pace { get; private set; }
        public bool WithPuck { get; private set; }
        /// <summary>A change is made to all of the movement, not only this moment.</summary>
        public bool Whole;
        public IMoveRig Rig { get; private set; } = null!;
        public PlayerModel Man => Group == MoveGroup.Save ? _goalie : _skater;

        /// <param name="keep">Called with the movements each time they've changed.</param>
        public MoveDesk(PlayerModel skater, PlayerModel goalie, MoveSheet sheet, Action<MoveSheet>? keep)
        {
            (_skater, _goalie, _keep) = (skater, goalie, keep);
            Sheet = MoveSheet.Now = sheet;
            Open(MoveGroup.Shot, "Slap");
        }

        public Move Move => Sheet.Get(Group, Name);

        /// <summary>The movements there are of one kind: what they're called here, and to the studio.</summary>
        public IReadOnlyList<(string Name, string Title)> List(MoveGroup group) => group switch
        {
            MoveGroup.Shot => ShotKinds.Select(k => (k.Name, k.Title)).ToList(),
            MoveGroup.Pass => MoveSheet.Passes.Select(k => (k.Name, k.Name)).ToList(),
            MoveGroup.Skate => MoveSheet.Skating.Select(k => (k, k)).ToList(),
            _ => Sheet.Saves.Select(k => (k.Name, k.Name)).ToList(),
        };

        // ------------------------------------------------------------------ what's showing

        public float At => Rig.At;
        public float From => Rig.From;
        public float To => Rig.To;
        /// <summary>One frame, as this movement's moments are timed.</summary>
        public float Frame => ShotRig.Frame * (To - From) / Mathf.Max(0.05f, Rig.Length);
        public int Frames => Mathf.Max(1, Mathf.RoundToInt((To - From) / Frame));
        public int On => Mathf.Clamp(Mathf.RoundToInt((At - From) / Frame), 0, Frames);
        /// <summary>Which moment this frame is, or -1 if it's on the way from one to the next.</summary>
        public int Moment => Move.Find(At, Frame * 0.51f);

        public void Open(MoveGroup group, string name, int? hand = null, float? pace = null, bool? puck = null)
        {
            var same = Rig != null && group == Group && name == Name;
            var at = same ? At : 0;
            if (group == MoveGroup.Save && Sheet.Find(group, name) == null) name = Sheet.Saves.FirstOrDefault()?.Name ?? New(new Vector2(-0.6f, 0.9f), false).Name;
            (Group, Name, Hand, Pace, WithPuck, _what) = (group, name, hand ?? Hand, pace ?? Pace, puck ?? WithPuck, "");
            Make();
            Go(same ? at : Rig!.From);
        }

        private void Make()
        {
            switch (Group)
            {
                case MoveGroup.Save: Rig = new SaveRig(_goalie, Move); break;
                case MoveGroup.Skate: Rig = new SkateRig(_skater, Hand, Array.IndexOf(MoveSheet.Skating, Name), WithPuck); break;
                default:
                    var rig = new ShotRig(_skater, Hand);
                    rig.Take(Group == MoveGroup.Shot ? ShotKinds.First(k => k.Name == Name).Kind : MoveSheet.Passes.First(k => k.Name == Name).Kind, Pace);
                    Rig = rig;
                    break;
            }
        }

        public void Go(float at) => Rig.Go(Mathf.Clamp(at, From, To));

        public void Step(int by)
        {
            var to = On + by;
            if (Rig.Round) to = (to % Frames + Frames) % Frames;
            Go(From + to * Frame);
        }

        /// <summary>To the next moment or the one before.</summary>
        public void Hop(int by)
        {
            var some = Move.Moments.Select(m => m.At).Where(t => t > From - 0.001f && t < To + 0.001f && (by > 0 ? t > At + Frame * 0.6f : t < At - Frame * 0.6f)).ToList();
            Go(some.Count > 0 ? by > 0 ? some.Min() : some.Max() : by > 0 ? Rig.Round ? From : To : From);
        }

        // ------------------------------------------------------------------ his nodes

        /// <summary>The nodes this man has.</summary>
        public IEnumerable<Node> Nodes => ((Node[])Enum.GetValues(typeof(Node))).Where(n => Group == MoveGroup.Save || n != Node.LeftPad && n != Node.RightPad);

        public static bool Turns(Node n) => n != Node.TopElbow && n != Node.LowElbow && n != Node.LeftKnee && n != Node.RightKnee && n != Node.Blade;

        /// <summary>A hand that's on the stick only goes up and down it: it's put anywhere else by moving the stick.</summary>
        public bool OnStick(Node n) => n == Node.LowHand && Group != MoveGroup.Save && Get(MovePose.Off) < 0.5f;

        public Vector3 Place(Node n) => Posing.Where(Man, Group == MoveGroup.Save ? 1 : Hand, n, Rig.Motion.BladeAt);

        /// <summary>The way the stick runs, from his top hand to the blade.</summary>
        public Vector3 Shaft => Man.Stick.localRotation * Vector3.forward;

        private bool Other => Group != MoveGroup.Save && Hand < 0;

        /// <summary>Where a number seen on him is kept, and whether it's the other way about there.</summary>
        private (int K, float Sign) Kept(int k)
        {
            if (Group == MoveGroup.Save)
            {
                // Where a goalie's hands are is kept as places, not as how far they've moved.
                int glove = MovePose.At(Node.LowHand), blocker = MovePose.At(Node.TopHand);
                if (k >= glove && k < glove + 3) return (MovePose.Glove + k - glove, 1);
                if (k >= blocker && k < blocker + 3) return (MovePose.Blocker + k - blocker, 1);
                return (k, 1);
            }
            if (!Other || k >= MovePose.Slide) return (k, 1);
            var (n, axis) = ((Node)(k / 6), k % 6);
            n = n switch
            {
                Node.LeftKnee => Node.RightKnee, Node.RightKnee => Node.LeftKnee, Node.LeftSkate => Node.RightSkate, Node.RightSkate => Node.LeftSkate, _ => n,
            };
            return (MovePose.At(n) + axis, axis == 0 || axis == 4 || axis == 5 ? -1 : 1);
        }

        private readonly MovePose _now = new MovePose();

        /// <summary>One of his numbers as he is at this frame (<see cref="MovePose"/>).</summary>
        public float Get(int k)
        {
            Move.At(At, _now);
            var (at, sign) = Kept(k);
            return _now.V[at] * sign;
        }

        public Vector3 Moved(Node n) => new Vector3(Get(MovePose.At(n)), Get(MovePose.At(n) + 1), Get(MovePose.At(n) + 2));
        public Vector3 Turned(Node n) => new Vector3(Get(MovePose.At(n) + 3), Get(MovePose.At(n) + 4), Get(MovePose.At(n) + 5));

        // ------------------------------------------------------------------ changing them

        /// <summary>Take hold of something. What follows is one step to undo, and so is the same thing again if nothing else was done between.</summary>
        public void Hold(string what)
        {
            if (what != "" && what == _what) return;
            _past.Add((Sheet.Copy(), Name));
            if (_past.Count > 200) _past.RemoveAt(0);
            _next.Clear();
            _what = what;
        }

        public void Set(int k, float value) => Set((k, value));

        public void Set(params (int K, float Value)[] some)
        {
            var move = Move;
            Seed(move);
            var at = move.Hold(At, Frame * 0.51f);
            foreach (var (k, value) in some)
            {
                var (kept, sign) = Kept(k);
                var by = value * sign - move.Moments[at].Pose.V[kept];
                for (var j = 0; j < move.Moments.Count; j++)
                    if (Whole || j == at) move.Moments[j].Pose.V[kept] += by;
            }
            Again();
        }

        public void Put(Node n, Vector3 moved) => Set((MovePose.At(n), moved.x), (MovePose.At(n) + 1, moved.y), (MovePose.At(n) + 2, moved.z));

        public void Turn(Node n, Vector3 turned)
        {
            float Near(float a) => Mathf.DeltaAngle(0, a);
            Set((MovePose.At(n) + 3, Near(turned.x)), (MovePose.At(n) + 4, Near(turned.y)), (MovePose.At(n) + 5, Near(turned.z)));
        }

        /// <summary>
        /// The low hand of a man with both on his stick, pulled this far: along the shaft it slides, across it, it steers, and the stick goes
        /// round his top hand.
        /// </summary>
        public void Steer(float slide, Vector3 blade, Vector3 by, Vector3 shaft, float apart)
        {
            var along = Vector3.Dot(by, shaft);
            var to = blade + (by - shaft * along) * (SkaterMotion.StickLength / Mathf.Max(0.2f, apart));
            var k = MovePose.At(Node.Blade);
            Set((MovePose.Slide, slide + along), (k, to.x), (k + 1, to.y), (k + 2, to.z));
        }

        /// <summary>What's changed is kept.</summary>
        public void Release() => _keep?.Invoke(Sheet);

        /// <summary>The first change to a movement: it's to be only about now, so everything either side is held as it is.</summary>
        private void Seed(Move move)
        {
            if (move.Moments.Count > 0) return;
            var some = new List<float>();
            if (move.Round) some.AddRange(new[] { 0, 0.25f, 0.5f, 0.75f });
            else
            {
                if (move.Group == MoveGroup.Shot) some.AddRange(Shots.Sheet[move.Name].Moments.Select(m => m[0]).Where(t => t > From + 0.02f && t < To - 0.02f));
                else some.AddRange(new[] { From * 0.5f, 0, To * 0.35f });
                some.Insert(0, From);
                some.Add(To);
            }
            foreach (var t in some) move.Hold(t);
        }

        private void Again()
        {
            var at = At;
            Make();
            Rig.Go(at);
        }

        public bool CanUndo => _past.Count > 0;
        public bool CanRedo => _next.Count > 0;
        public void Undo() => Back(_past, _next);
        public void Redo() => Back(_next, _past);

        private void Back(List<(MoveSheet Sheet, string Name)> from, List<(MoveSheet, string)> to)
        {
            if (from.Count == 0) return;
            to.Add((Sheet, Name));
            var (sheet, name) = from[from.Count - 1];
            from.RemoveAt(from.Count - 1);
            Sheet = MoveSheet.Now = sheet;
            Open(Group, Group == MoveGroup.Save && sheet.Find(Group, Name) == null ? name : Name);
            Release();
        }

        public bool CanDrop => Moment >= 0 && Move.Moments.Count > (Group == MoveGroup.Save ? 2 : 1);

        /// <summary>Take this moment out: he goes straight from the one before to the one after.</summary>
        public void Drop()
        {
            if (!CanDrop) return;
            Hold("");
            Move.Moments.RemoveAt(Moment);
            Again();
            Release();
        }

        /// <summary>Make this frame a moment, as he is.</summary>
        public void Keep()
        {
            Hold("");
            Seed(Move);
            Move.Hold(At, Frame * 0.51f);
            Release();
        }

        /// <summary>Whether this movement is as the game came with it.</summary>
        public bool Original => MoveSheet.Same(Sheet.Find(Group, Name), MoveSheet.Built().Find(Group, Name));

        /// <summary>This movement back to how the game came with it. It can be undone.</summary>
        public void Reset()
        {
            var built = MoveSheet.Built().Find(Group, Name);
            if (Group == MoveGroup.Save && built == null) return;
            Hold("");
            var move = Move;
            move.Moments.Clear();
            if (built != null)
            {
                move.Moments.AddRange(built.Moments.Select(m => m.Copy()));
                (move.Aim, move.With, move.Used) = (built.Aim, built.With, built.Used);
            }
            Again();
            Release();
        }

        // ------------------------------------------------------------------ saves

        /// <summary>What he'd stop one there with, if nobody says otherwise.</summary>
        public static StopWith Stops(Vector2 aim) =>
            aim.y < 0.10f && Mathf.Abs(aim.x) < 0.45f ? StopWith.Stick : aim.y < 0.32f ? aim.x < 0 ? StopWith.LeftPad : StopWith.RightPad
            : Mathf.Abs(aim.x) < 0.26f ? StopWith.Body : aim.x < 0 ? StopWith.Glove : StopWith.Blocker;

        /// <summary>A new save for a puck coming there, starting from what he'd do about it anyway.</summary>
        public Move New(Vector2 aim, bool down)
        {
            Hold("");
            var n = 1;
            while (Sheet.Find(MoveGroup.Save, "Save " + n) != null) n++;
            var move = Begun("Save " + n, aim, down);
            Sheet.All.Add(move);
            (Group, Name) = (MoveGroup.Save, move.Name);
            Make();
            Go(0);
            Release();
            return move;
        }

        /// <summary>Him going from his stance to that puck and back, plainly.</summary>
        public static Move Begun(string name, Vector2 aim, bool down)
        {
            Vector3 gloveUp = new Vector3(-0.46f, 0.80f, 0.36f), boardUp = new Vector3(0.42f, 0.64f, 0.36f), gloveLow = new Vector3(-0.53f, 0.46f, 0.34f), boardLow = new Vector3(0.48f, 0.46f, 0.34f);
            var move = new Move(MoveGroup.Save, name) { Aim = aim, With = Stops(aim) };
            var drops = down || aim.y < 0.75f ? 1f : 0;
            var pad = move.With == StopWith.LeftPad || move.With == StopWith.RightPad ? Mathf.Sign(aim.x) * Mathf.Clamp(Mathf.Abs(aim.x) - 0.65f, 0, 0.35f) : 0;
            var spot = new Vector3(aim.x, aim.y, 0.42f);
            foreach (var (at, share) in new[] { (-0.40f, 0f), (-0.14f, 0.45f), (0f, 1f), (0.22f, 0.9f), (0.70f, 0f) })
            {
                var m = new Move.Moment(at);
                var low = down ? 1 : at < -0.2f ? 0 : at < -0.01f ? 0.55f * drops : drops;
                m.Pose.V[MovePose.Down] = low;
                m.Pose.V[MovePose.Pad] = pad * share;
                m.Pose.Put(MovePose.Glove, Vector3.Lerp(Vector3.Lerp(gloveUp, gloveLow, low), spot, move.With == StopWith.Glove ? share : 0));
                m.Pose.Put(MovePose.Blocker, Vector3.Lerp(Vector3.Lerp(boardUp, boardLow, low), spot, move.With == StopWith.Blocker ? share : 0));
                if (move.With == StopWith.Stick) m.Pose.Put(MovePose.At(Node.Blade), new Vector3(aim.x * share, 0, 0));
                move.Moments.Add(m);
            }
            return move;
        }

        /// <summary>The same save again, to make another from.</summary>
        public void Copy(bool mirrored)
        {
            if (Group != MoveGroup.Save) return;
            Hold("");
            var n = 1;
            while (Sheet.Find(MoveGroup.Save, "Save " + n) != null) n++;
            var o = Move.Copy("Save " + n);
            if (mirrored) Flip(o);
            Sheet.All.Add(o);
            Name = o.Name;
            Make();
            Go(0);
            Release();
        }

        /// <summary>A save on the other side of him. His glove and his blocker aren't the same thing, so only where they go is swapped.</summary>
        private static void Flip(Move o)
        {
            o.Aim.x = -o.Aim.x;
            o.With = o.With switch { StopWith.Glove => StopWith.Blocker, StopWith.Blocker => StopWith.Glove, StopWith.LeftPad => StopWith.RightPad, StopWith.RightPad => StopWith.LeftPad, _ => o.With };
            foreach (var m in o.Moments)
            {
                m.Pose.Mirror();
                m.Pose.V[MovePose.Pad] *= -1;
                var (glove, board) = (m.Pose.Place(MovePose.Glove), m.Pose.Place(MovePose.Blocker));
                m.Pose.Put(MovePose.Glove, new Vector3(-board.x, board.y, board.z));
                m.Pose.Put(MovePose.Blocker, new Vector3(-glove.x, glove.y, glove.z));
                foreach (var (a, b) in new[] { (Node.TopShoulder, Node.LowShoulder), (Node.TopElbow, Node.LowElbow), (Node.TopHand, Node.LowHand) })
                {
                    var (ma, ta) = (m.Pose.Move(a), m.Pose.Turn(a));
                    m.Pose.Put(MovePose.At(a), m.Pose.Move(b));
                    m.Pose.Put(MovePose.At(a) + 3, m.Pose.Turn(b));
                    m.Pose.Put(MovePose.At(b), ma);
                    m.Pose.Put(MovePose.At(b) + 3, ta);
                }
            }
        }

        public bool Rename(string name)
        {
            name = name.Replace("|", "").Trim();
            if (Group != MoveGroup.Save || name == "" || name == Name || Sheet.Find(MoveGroup.Save, name) != null || MoveSheet.Built().Find(MoveGroup.Save, Name) != null) return false;
            Hold("");
            (Move.Name, Name) = (name, name);
            Release();
            return true;
        }

        /// <summary>One of the game's own is only put away; one made here is gone (until it's undone).</summary>
        public void Remove()
        {
            if (Group != MoveGroup.Save) return;
            Hold("");
            if (MoveSheet.Built().Find(MoveGroup.Save, Name) != null) Move.Used = !Move.Used;
            else
            {
                Sheet.All.Remove(Move);
                Open(MoveGroup.Save, "");
            }
            Release();
        }

        public void AimAt(Vector2 aim)
        {
            if (Group != MoveGroup.Save) return;
            Move.Aim = aim;
            Again();
        }

        public void StopIt(StopWith with)
        {
            Hold("");
            Move.With = with;
            Again();
            Release();
        }

        /// <summary>What's wrong with him at this frame, if anything.</summary>
        public string Trouble()
        {
            var gap = Rig.Motion.PoseGap;
            if (gap < 0.035f || !Rig.Motion.Posed) return "";
            return $"That's further than he goes: {Called(Rig.Motion.PoseShort).ToLowerInvariant()} is {gap * 100:0} cm short of it";
        }

        /// <summary>What a node is called on this man.</summary>
        public string Called(Node n) => n switch
        {
            Node.TopHand when Group == MoveGroup.Save => "Blocker", Node.LowHand when Group == MoveGroup.Save => "Glove",
            Node.TopElbow when Group == MoveGroup.Save => "Blocker elbow", Node.LowElbow when Group == MoveGroup.Save => "Glove elbow",
            Node.TopShoulder when Group == MoveGroup.Save => "Blocker shoulder", Node.LowShoulder when Group == MoveGroup.Save => "Glove shoulder",
            Node.TopHand => "Top hand", Node.LowHand => "Low hand", Node.TopElbow => "Top elbow", Node.LowElbow => "Low elbow", Node.TopShoulder => "Top shoulder", Node.LowShoulder => "Low shoulder",
            Node.LeftKnee => "Left knee", Node.RightKnee => "Right knee", Node.LeftSkate => "Left skate", Node.RightSkate => "Right skate", Node.LeftPad => "Left pad", Node.RightPad => "Right pad",
            _ => n.ToString(),
        };
    }
}
