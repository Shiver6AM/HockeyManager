"""
Builds the match's players in Blender: a skater, a goalie and their sticks, rigged, with one material
per piece of gear so each can be coloured on its own.

    blender -b -P match/art/build_models.py -- <out dir> [preview dir]

Everything is measured in metres for a man of 1.85 m, standing upright on his skates with his arms out
at 45 degrees. He faces -Y in Blender (Unity's +Z), his left is +X. Pieces are lofts: rings along a line,
each ring an ellipse that can be squared off, carrying its own bone weights, so joints bend smoothly.

Texture layout, as match/core/Design/Kit.cs paints it: u runs round a piece by its real length, left to right
as you look at it from outside, and v up it. The jersey shares one picture: the body fills v 0 to 0.6 (hem to
collar; the middle of the back is at u 0.25, of the front at 0.75), the left sleeve v 0.62 to 1 at u 0 to 0.5,
the right sleeve at u 0.5 to 1 (cuff at the bottom, the outside of the arm down the middle). The front of the
pads, blocker, mask and socks, and the outside of the pants, are at u 0.5.
"""
import math
import os
import sys

import bmesh
import bpy
from mathutils import Vector

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else ["."]
OUT = os.path.abspath(ARGS[0])
PREVIEW = os.path.abspath(ARGS[1]) if len(ARGS) > 1 else None
ROUND = 20  # corners in a ring
FAR = False  # building the lighter model that stands in from playing distance

COLOURS = {
    "Jersey": (0.62, 0.03, 0.05), "Pants": (0.03, 0.05, 0.16), "Socks": (0.62, 0.03, 0.05), "Gloves": (0.03, 0.05, 0.16),
    "Helmet": (0.03, 0.05, 0.16), "Visor": (0.55, 0.7, 0.8), "Hair": (0.05, 0.03, 0.02), "Lips": (0.45, 0.22, 0.18), "Skin": (0.72, 0.5, 0.38), "Skates": (0.03, 0.03, 0.035),
    "Steel": (0.7, 0.72, 0.75), "Trim": (0.85, 0.85, 0.85), "Pads": (0.85, 0.85, 0.85), "Blocker": (0.85, 0.85, 0.85),
    "Trapper": (0.85, 0.85, 0.85), "Mask": (0.85, 0.85, 0.85), "Cage": (0.6, 0.62, 0.65), "Stick": (0.05, 0.05, 0.05),
    "Tape": (0.8, 0.8, 0.78), "Holders": (0.85, 0.85, 0.85), "Cuffs": (0.62, 0.03, 0.05), "Rolls": (0.03, 0.05, 0.16), "Palm": (0.05, 0.05, 0.055),
    "Eyes": (0.85, 0.85, 0.84), "Straps": (0.80, 0.75, 0.62),
}


def material(name):
    m = bpy.data.materials.get(name)
    if m:
        return m
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes.get("Principled BSDF")
    b.inputs["Base Color"].default_value = (*COLOURS[name], 1)
    b.inputs["Roughness"].default_value = {"Steel": 0.25, "Visor": 0.1, "Helmet": 0.35, "Mask": 0.35, "Skates": 0.45}.get(name, 0.8)
    b.inputs["Metallic"].default_value = 1.0 if name in ("Steel", "Cage") else 0.0
    if name == "Visor":
        b.inputs["Alpha"].default_value = 0.35
    m.diffuse_color = (*COLOURS[name], 1)
    return m


class Body:
    """Collects pieces into one skinned mesh."""

    def __init__(self, name):
        self.name = name
        self.bm = bmesh.new()
        self.uv = self.bm.loops.layers.uv.new("UV")
        self.deform = self.bm.verts.layers.deform.new()
        self.groups = []
        self.mats = []

    def group(self, bone):
        if bone not in self.groups:
            self.groups.append(bone)
        return self.groups.index(bone)

    def slot(self, mat):
        if mat not in self.mats:
            self.mats.append(mat)
        return self.mats.index(mat)

    def vert(self, at, weights):
        v = self.bm.verts.new(at)
        total = sum(weights.values())
        for bone, w in weights.items():
            if w > 0:
                v[self.deform][self.group(bone)] = w / total
        return v

    def face(self, verts, uvs, mat, smooth=True):
        if len(set(verts)) < 3:
            return
        try:
            f = self.bm.faces.new(verts)
        except ValueError:
            return
        f.material_index = self.slot(mat)
        f.smooth = smooth
        for loop, uv in zip(f.loops, uvs):
            loop[self.uv].uv = uv

    def loft(self, rings, mat, area=(0, 0, 1, 1), n=ROUND, cap=(True, True), flip=False, smooth=True, along=None, mid=None, bump=None):
        """rings: (centre, side axis, front axis, half width, half depth, squareness, weights).
        u starts at the +side and follows the ring by its real length, turned round if need be so that writing on it
        reads from outside. mid: "front" or "side" (+side) puts that in the middle of the area.
        weights may also be worked out from where a point is.
        bump: how far the surface stands out at (angle from +side toward the front, how far along 0-1): folds in cloth."""
        u0, v0, u1, v1 = area
        if FAR:
            n = max(4, 2 * round(n * 0.29)) if n > 5 else 3
        loops = []
        length = [0.0]
        for a, b in zip(rings, rings[1:]):
            length.append(length[-1] + max(1e-5, (Vector(b[0]) - Vector(a[0])).length))
        for i, (c, side, front, rx, ry, sq, w) in enumerate(rings):
            c, side, front = Vector(c), Vector(side), Vector(front)
            row = []
            for k in range(n):
                t = 2 * math.pi * k / n
                x, y = math.cos(t), math.sin(t)
                p = 2.0 / (2.0 + 3.0 * sq)  # 0: an ellipse, 1: nearly a box
                x = math.copysign(abs(x) ** p, x)
                y = math.copysign(abs(y) ** p, y)
                out = side * (rx * x) + front * (ry * y)
                if bump:
                    out += out.normalized() * bump(t, length[i] / length[-1])
                row.append(self.vert(c + out, w(c + out) if callable(w) else w))
            loops.append(row)
        total = length[-1]
        arcs = []
        for row in loops:
            s = [0.0]
            for k in range(n):
                s.append(s[-1] + (row[(k + 1) % n].co - row[k].co).length)
            arcs.append([a / max(s[-1], 1e-9) for a in s] if s[-1] > 1e-6 else [k / n for k in range(n + 1)])
        up, side0, front0 = Vector(rings[-1][0]) - Vector(rings[0][0]), Vector(rings[0][1]), Vector(rings[0][2])
        backward = -side0.dot(up.cross(front0)) < 0
        shift = {None: 0.0, "front": -0.25 if backward else 0.25, "side": 0.5}[mid]

        def round_(a, b):
            if backward:
                a, b = 1 - a, 1 - b
            a, b = a + shift, b + shift
            if min(a, b) < -1e-6:
                a, b = a + 1, b + 1
            if max(a, b) > 1 + 1e-6:
                a, b = a - 1, b - 1
            return u0 + (u1 - u0) * a, u0 + (u1 - u0) * b
        for i in range(len(loops) - 1):
            va = v0 + (v1 - v0) * (along[i] if along else length[i] / total)
            vb = v0 + (v1 - v0) * (along[i + 1] if along else length[i + 1] / total)
            for k in range(n):
                q = [loops[i][k], loops[i][(k + 1) % n], loops[i + 1][(k + 1) % n], loops[i + 1][k]]
                (a0, a1), (b0, b1) = round_(arcs[i][k], arcs[i][k + 1]), round_(arcs[i + 1][k], arcs[i + 1][k + 1])
                uvs = [(a0, va), (a1, va), (b1, vb), (b0, vb)]
                if flip:
                    q.reverse()
                    uvs.reverse()
                self.face(q, uvs, mat, smooth)
        for end, on in ((0, cap[0]), (-1, cap[1])):
            if not on:
                continue
            ring = loops[end]
            c = rings[end]
            mid = self.vert(Vector(c[0]), c[6])
            v = v0 + (v1 - v0) * (0.02 if end == 0 else 0.98)  # (at the very edge of the picture it would run into the other edge)
            for k in range(n):
                tri = [mid, ring[(k + 1) % n], ring[k]] if (end == 0) != flip else [mid, ring[k], ring[(k + 1) % n]]
                uu = u0 + (u1 - u0) * (k + 0.5) / n
                self.face(tri, [(uu, v)] * 3, mat, smooth)

    def tube(self, points, radii, mat, weights, n=8, squash=1.0, sq=0.0, tall=False):
        """A round tube along points (for laces of a cage, a stick, a blade holder)."""
        rings = []
        pts = [Vector(p) for p in points]
        for i, p in enumerate(pts):
            d = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
            side = d.cross(Vector((0, 0, 1)))
            side = Vector((1, 0, 0)) if side.length < 1e-3 else side.normalized()
            front = side.cross(d).normalized()
            r = radii[i] if isinstance(radii, (list, tuple)) else radii
            rings.append((p, side, front, r * squash if tall else r, r if tall else r * squash, sq, weights[i] if isinstance(weights, list) else weights))
        self.loft(rings, mat, n=n)

    def box(self, centre, size, mat, weights, axes=None, round_=0.25, area=(0, 0, 1, 1), mid=None):
        """A slab with soft edges. axes: side, front, up."""
        side, front, up = axes or (Vector((1, 0, 0)), Vector((0, -1, 0)), Vector((0, 0, 1)))
        side, front, up, centre = Vector(side), Vector(front), Vector(up), Vector(centre)
        sx, sy, sz = (s / 2 for s in size)
        e = min(sx, sy, sz) * round_ * 2
        rings = []
        for z, k in ((-sz, 1.0), (-sz + e * 0.3, 0.3), (-sz + e, 0), (sz - e, 0), (sz - e * 0.3, 0.3), (sz, 1.0)):
            rings.append((centre + up * z, side, front, sx - e * k, sy - e * k, 0.8, weights))
        self.loft(rings, mat, area=area, mid=mid)

    def finish(self, rig):
        self.bm.normal_update()
        bmesh.ops.recalc_face_normals(self.bm, faces=[f for f in self.bm.faces])
        me = bpy.data.meshes.new(self.name)
        self.bm.to_mesh(me)
        ob = bpy.data.objects.new(self.name, me)
        bpy.context.collection.objects.link(ob)
        for m in self.mats:
            me.materials.append(material(m))
        for g in self.groups:
            ob.vertex_groups.new(name=g)
        if rig:
            ob.parent = rig
            mod = ob.modifiers.new("Armature", "ARMATURE")
            mod.object = rig
        return ob


X, F, Z = Vector((1, 0, 0)), Vector((0, -1, 0)), Vector((0, 0, 1))

# ---------------------------------------------------------------- the skeleton

JOINTS = {
    "Hips": (0, 0, 1.00), "Spine": (0, 0, 1.12), "Chest": (0, 0, 1.30), "Neck": (0, 0.01, 1.60), "Head": (0, -0.01, 1.69),
}
SHOULDER = Vector((0.200, 0.0, 1.480))
ARM = Vector((math.sin(math.radians(45)), 0, -math.cos(math.radians(45))))
ELBOW = SHOULDER + ARM * 0.30
WRIST = ELBOW + ARM * 0.27
PAD_X, PAD_Y, PAD_KNEE = 0.125, 0.145, 0.50  # a goalie pad's own bone: out from the middle, ahead of the leg, how high
HIP, KNEE, ANKLE, TOE = Vector((0.105, 0, 0.97)), Vector((0.115, -0.01, 0.56)), Vector((0.115, 0.01, 0.17)), Vector((0.115, -0.17, 0.09))


def mirror(p):
    return Vector((-p[0], p[1], p[2]))


def skeleton(name, pads=False):
    arm = bpy.data.armatures.new(name)
    rig = bpy.data.objects.new(name, arm)
    bpy.context.collection.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode="EDIT")

    def bone(n, head, tail, parent=None):
        b = arm.edit_bones.new(n)
        b.head, b.tail = head, tail
        if parent:
            b.parent = arm.edit_bones[parent]

    bone("Hips", JOINTS["Hips"], JOINTS["Spine"])
    bone("Spine", JOINTS["Spine"], JOINTS["Chest"], "Hips")
    bone("Chest", JOINTS["Chest"], JOINTS["Neck"], "Spine")
    bone("Neck", JOINTS["Neck"], JOINTS["Head"], "Chest")
    bone("Head", JOINTS["Head"], (0, -0.01, 1.93), "Neck")
    for s, side in (("L", lambda p: Vector(p)), ("R", mirror)):
        bone("Shoulder." + s, side((0.03, 0, 1.50)), side(SHOULDER), "Chest")
        bone("UpperArm." + s, side(SHOULDER), side(ELBOW), "Shoulder." + s)
        # what a sleeve hangs on: they go where the arm goes, but don't turn about themselves with it (PlayerModel.Sleeve)
        bone("Yoke." + s, side(SHOULDER), side(SHOULDER + ARM * 0.08), "Shoulder." + s)
        bone("Sleeve." + s, side(SHOULDER), side(SHOULDER + ARM * 0.10), "Shoulder." + s)
        bone("SleeveLow." + s, side(ELBOW), side(ELBOW + ARM * 0.10), "Sleeve." + s)
        bone("Forearm." + s, side(ELBOW), side(WRIST), "UpperArm." + s)
        bone("Hand." + s, side(WRIST), side(WRIST + ARM * 0.16), "Forearm." + s)
        # a glove's cuff goes round the forearm more than it follows the hand: the game turns it part of the way
        bone("Cuff." + s, side(WRIST), side(WRIST - ARM * 0.10), "Hand." + s)
        bone("Thigh." + s, side(HIP), side(KNEE), "Hips")
        bone("Shin." + s, side(KNEE), side(ANKLE), "Thigh." + s)
        bone("Foot." + s, side(ANKLE), side(TOE), "Shin." + s)
        if pads:  # a pad is one stiff slab strapped on loosely: it turns round the leg, it doesn't bend with the knee
            bone("Pad." + s, side((PAD_X, -PAD_Y, PAD_KNEE)), side((PAD_X, -PAD_Y, 0.10)), "Shin." + s)
    bpy.ops.object.mode_set(mode="OBJECT")
    return rig


def blend(t, a, b):
    """Weights sliding from bone a to bone b as t goes 0 to 1."""
    t = max(0.0, min(1.0, t))
    t = t * t * (3 - 2 * t)
    return {a: 1 - t, b: t}


def spine(z):
    if z < 1.0:
        return {"Hips": 1}
    if z < 1.2:
        return blend((z - 1.0) / 0.2, "Hips", "Spine")
    if z < 1.4:
        return blend((z - 1.2) / 0.2, "Spine", "Chest")
    return {"Chest": 1}


# ---------------------------------------------------------------- gear both men wear

# The sweater's body: height, half width, half depth, how far forward, squareness. Loose over the pads, straight down to a hem that covers
# the top of the pants; the shoulders slope from the root of the neck out to the point of the shoulder.
TORSO = [
    (0.835, 0.246, 0.202, -0.006, 0.44), (0.850, 0.259, 0.215, -0.006, 0.44), (0.92, 0.250, 0.205, -0.002, 0.38),  # (square at the front corners, where the pants are)
    (1.00, 0.232, 0.180, 0.006, 0.28), (1.10, 0.230, 0.174, 0.010, 0.27), (1.20, 0.236, 0.175, 0.012, 0.28), (1.30, 0.243, 0.177, 0.012, 0.30),
    (1.38, 0.249, 0.175, 0.009, 0.30), (1.45, 0.254, 0.167, 0.005, 0.28), (1.50, 0.253, 0.156, 0.001, 0.24), (1.533, 0.243, 0.144, -0.002, 0.18),
    (1.556, 0.212, 0.131, -0.001, 0.08), (1.575, 0.168, 0.119, 0.004, 0.02), (1.590, 0.128, 0.109, 0.010, 0.0),
]
# The collar: a band of ribbed knit close round the neck, whose middle is well forward of the shoulders'.
COLLAR = [(1.6005, 0.1010, 0.1010, 0.016), (1.6040, 0.0985, 0.0990, 0.016), (1.6120, 0.0925, 0.0945, 0.017), (1.6200, 0.0875, 0.0905, 0.018), (1.6222, 0.0850, 0.0880, 0.018), (1.6200, 0.0820, 0.0850, 0.018), (1.6000, 0.0815, 0.0845, 0.018)]
ARMPIT, SHOULDER_TOP = 1.300, 1.533
CUFF_END, SLEEVE_LONG = 0.487, 0.607  # down the arm from the shoulder joint; and how much of the arm the sleeve's picture is of


def between(table, x):
    """A row of a table of numbers, smoothly between those it has."""
    k = max(0, min(len(table) - 2, sum(1 for r in table[1:] if r[0] < x)))
    a, c = table[k], table[k + 1]
    f = max(0.0, min(1.0, (x - a[0]) / (c[0] - a[0])))

    def slope(i, q):
        lo, hi = table[max(i - 1, 0)], table[min(i + 1, len(table) - 1)]
        return (hi[q] - lo[q]) / (hi[0] - lo[0])
    h = c[0] - a[0]
    return tuple((2 * f ** 3 - 3 * f * f + 1) * a[q] + (f ** 3 - 2 * f * f + f) * h * slope(k, q) + (3 * f * f - 2 * f ** 3) * c[q] + (f ** 3 - f * f) * h * slope(k + 1, q) for q in range(1, len(a)))


def neck_tilt(z):
    return math.radians(17) * step(1.530, 1.600, z)


def jersey(b, wide=1.0, deep=1.0):
    """One piece of cloth: the body is a tube with a hole in each side, and the sleeves grow out of the holes' own edges, so there's
    nothing to see where they join but the seam. Four bones to a shoulder carry it (see arm_weights), as the arm alone would
    fold it in two at the armpit and push the front of the shoulder out into the chest."""
    n, hole = (24, 2) if FAR else (56, 5)
    low = [0.835, 0.850, 0.92, 1.00, 1.10, 1.20, ARMPIT] if FAR else [0.835, 0.842, 0.850, 0.872, 0.90, 0.935, 0.97, 1.005, 1.04, 1.075, 1.11, 1.145, 1.18, 1.21, 1.24, 1.27, ARMPIT]
    side_ = [1.42, SHOULDER_TOP] if FAR else [1.334, 1.368, 1.402, 1.436, 1.469, 1.502, SHOULDER_TOP]
    high = [1.560, 1.590] if FAR else [1.547, 1.560, 1.572, 1.582, 1.590]
    heights = low + side_ + high
    a_row, z_row = len(low) - 1, len(low) + len(side_) - 1  # the rows at the bottom and the top of the hole
    collar = COLLAR[::3] if FAR else COLLAR

    def drape(t, z):
        """The body of a loose sweater: pleats that open toward the hem, pulls from the armpits down to the waist and across the chest."""
        v = (z - 0.835) / 0.795
        low_ = max(0.0, 1 - v / 0.55)
        side = abs(math.cos(t)) ** 2
        hem = 0.0065 * low_ ** 1.3 * math.sin(9 * t + 0.8 * math.sin(3 * t))
        pull = 0.0045 * side * math.sin(34 * v + 3.0 * math.sin(t)) * max(0.0, 1 - abs(v - 0.42) / 0.30)
        seat = 0.016 * max(0.0, -math.sin(t)) ** 0.7 * max(0.0, 1 - v / 0.16)  # room for the leg that's behind him
        return hem + pull + seat

    rows, arcs = [], []
    for z in heights + [None] * len(collar):
        if z is None:
            z, w, d, y = collar[len(rows) - len(heights)]
            sq, w, d = 0.0, w * (1 + (wide - 1) * 0.25), d * (1 + (deep - 1) * 0.25)
            lean = neck_tilt(1.6)
        else:
            w, d, y, sq = between(TORSO, z)
            grow = 1 - 0.75 * step(1.52, 1.60, z)
            w, d, lean = w * (1 + (wide - 1) * grow), d * (1 + (deep - 1) * grow), neck_tilt(z)
        front = Vector((0, -math.cos(lean), -math.sin(lean)))
        row = []
        for k in range(n):
            t = 2 * math.pi * k / n
            q = 2.0 / (2.0 + 3.0 * sq)
            cx, cy = math.copysign(abs(math.cos(t)) ** q, math.cos(t)), math.copysign(abs(math.sin(t)) ** q, math.sin(t))
            out = X * (w * cx) + front * (d * cy)
            out += out.normalized() * drape(t, z)
            row.append(Vector((0, -y, z)) + out)
        rows.append(row)
        s = [0.0]
        for k in range(n):
            s.append(s[-1] + (row[(k + 1) % n] - row[k]).length)
        arcs.append([a / s[-1] for a in s])
    along = [(z - 0.835) / 0.795 for z in heights] + ([0.9667, 0.9840, 0.9800] if FAR else [0.9667, 0.9700, 0.9840, 0.9970, 1.0, 0.9990, 0.9800])
    in_hole = lambda k, m: min((k - (0 if m > 0 else n // 2)) % n, ((0 if m > 0 else n // 2) - k) % n)

    # which way each sleeve leaves its hole, all round: from the middle of the top, over the front and under the arm to the back
    sides = {}
    for s, m in (("L", 1), ("R", -1)):
        col = lambda j: j % n if m > 0 else (n // 2 - j) % n
        loop = [(z_row, col(j)) for j in range(0, hole + 1)] + [(r, col(hole)) for r in range(z_row - 1, a_row, -1)] + [(a_row, col(j)) for j in range(hole, -hole - 1, -1)]
        loop += [(r, col(-hole)) for r in range(a_row + 1, z_row)] + [(z_row, col(-j)) for j in range(hole, 0, -1)]
        sides[s] = (m, loop)

    made = {}

    def body_weights(p):
        w = dict(spine(p.z))
        share = max(0.0, min(1.0, (0.955 - p.z) / 0.105))
        if share > 0:
            # the hem hangs with the legs, each side with its own: with the two averaged, the leg behind pushed its pants through the back of it
            left = step(-0.08, 0.08, p.x)
            own = share * (0.55 - 0.27 * step(-0.05, 0.12, p.y))  # in front it rides up on the thigh; behind, more than this pulls it into the seat of his pants when he bends
            return {"Hips": 1 - own, "Thigh.L": own * left, "Thigh.R": own * (1 - left)}
        share = arm_share(p)
        return arm_weights(share, w, "L" if p.x > 0 else "R", p) if share > 0 else w

    for i, row in enumerate(rows):
        for k, p in enumerate(row):
            if a_row < i < z_row and min(in_hole(k, 1), in_hole(k, -1)) < hole:
                continue  # inside a hole
            made[i, k] = b.vert(p, body_weights(p) if i < len(heights) else {"Chest": 0.75, "Neck": 0.25})
    u_at = lambda a: 1 - a  # (his left side first, round by the front, is right to left as you look at him)
    for i in range(len(rows) - 1):
        for k in range(n):
            if a_row <= i < z_row and max(in_hole(k, 1), in_hole((k + 1) % n, 1)) <= hole or a_row <= i < z_row and max(in_hole(k, -1), in_hole((k + 1) % n, -1)) <= hole:
                continue
            c = (k + 1) % n
            uvs = [(u_at(arcs[i][k]), 0.6 * along[i]), (u_at(arcs[i][k + 1]), 0.6 * along[i]), (u_at(arcs[i + 1][k + 1]), 0.6 * along[i + 1]), (u_at(arcs[i + 1][k]), 0.6 * along[i + 1])]
            b.face([made[i, k], made[i, c], made[i + 1, c], made[i + 1, k]], uvs, "Jersey")
    # what he wears under it, snug round his neck and just showing over the collar
    lean = Vector((0, -math.cos(neck_tilt(1.6)), -math.sin(neck_tilt(1.6))))
    b.loft([((0, -y, z), X, lean, w, d, 0, {"Chest": 1 - k, "Neck": k}) for z, w, d, y, k in ((1.575, .1000, .0960, .016, 0), (1.602, .0815, .0840, .018, .2), (1.622, .0785, .0815, .020, .38), (1.6385, .0765, .0790, .022, .52), (1.6405, .0745, .0770, .022, .52), (1.6200, .0725, .0750, .022, .45))], "Palm", n=36, cap=(False, False))

    for s, u in (("L", 0.0), ("R", 0.5)):
        m, loop = sides[s]
        side = (lambda p: Vector(p)) if m > 0 else mirror
        d, up = side(ARM), side(Vector((math.cos(math.radians(45)), 0, math.sin(math.radians(45)))))
        origin = side(SHOULDER)
        N = len(loop)
        # down the arm, radius across, radius front to back: over the biceps, the elbow pad, then loose to the glove
        prof = [(0.17, 0.103, 0.108), (0.24, 0.101, 0.106), (0.30, 0.101, 0.105), (0.35, 0.096, 0.100), (0.41, 0.090, 0.093), (0.455, 0.0875, 0.0915), (0.480, 0.0885, 0.0925)]
        # a goalie's sleeves are fuller, but they still go inside his cuffs
        full = lambda t: wide if wide == 1 else wide + (0.60 - wide) * max(0.0, min(1.0, (t - 0.30) / 0.10))

        def ring(t, r, q):
            # under the arm the seam is already well down the sleeve, so there the rings start further along
            slant = lambda a: 0.070 * max(0.0, -math.cos(a)) ** 1.5 * (1 - step(0.17, 0.38, t))
            return [origin + d * (t + slant(2 * math.pi * k / N)) + up * (r * full(t) * math.cos(2 * math.pi * k / N)) + F * (q * full(t) * math.sin(2 * math.pi * k / N)) for k in range(N)]
        first = [rows[i][k] for i, k in loop]
        t1 = 0.17
        last = ring(t1, prof[0][1], prof[0][2])
        rings, down = [], []
        steps = 2 if FAR else 6
        for j in range(1, steps):
            f = j / steps
            row = []
            for k in range(N):
                a = 2 * math.pi * k / N
                top = max(0.0, math.cos(a))
                under = max(0.0, -math.cos(a))
                long = (last[k] - first[k]).length
                leave = (X * m * (1.0 - 0.45 * under) - Z * (0.30 + 0.75 * under)).normalized() * long * (1.05 + 0.25 * top)
                arrive = d * long * (0.95 + 0.35 * top)
                p = first[k] * (2 * f ** 3 - 3 * f * f + 1) + leave * (f ** 3 - 2 * f * f + f) + last[k] * (3 * f * f - 2 * f ** 3) + arrive * (f ** 3 - f * f)
                row.append(p)
            rings.append(row)
        for t, r, q in ([(t1, *prof[0][1:]), (0.30, *prof[2][1:]), (0.41, *prof[4][1:]), prof[-1]] if FAR else resample(prof, 21)) + [(CUFF_END, 0.087, 0.091), (0.480, 0.070, 0.074)]:
            rings.append(ring(t, r, q))

        def folds(a, t):
            """Creases inside the elbow, the slack that gathers above the glove, and what runs out from the armpit."""
            inside = max(0.0, math.sin(a)) ** 1.5
            elbow = 0.0065 * inside * math.cos((t - 0.29) * 2 * math.pi / 0.052) * math.exp(-((t - 0.29) / 0.085) ** 2)
            cuff = 0.0045 * math.sin((t - 0.42) * 2 * math.pi / 0.040 + 2.2 * math.sin(a + 1)) * math.exp(-((t - 0.415) / 0.050) ** 2)
            upper = 0.0042 * math.sin(5 * a + t * 22) * math.exp(-((t - 0.13) / 0.06) ** 2) * (0.35 + 0.65 * max(0.0, -math.cos(a)))
            return 0 if FAR else elbow + cuff + upper
        verts = [[made[i, k] for i, k in loop]]
        begun = [arm_share(rows[i][k]) for i, k in loop]
        gone, before = [0.0] * N, first
        for j, row in enumerate(rings):
            out = []
            for k, p in enumerate(row):
                t = (p - origin).dot(d)
                away = p - origin - d * t
                if j < len(rings) - 1:
                    p = p + away.normalized() * folds(2 * math.pi * k / N, t)
                gone[k] += (row[k] - before[k]).length
                share = begun[k] + (1 - begun[k]) * step(-0.03, 0.20, gone[k])
                fore = step(0.21, 0.41, t)
                w = {bone: v * (1 - fore) for bone, v in arm_weights(share, {"Chest": 1}, s, row[k]).items()} if fore < 1 else {}
                w["SleeveLow." + s] = fore
                out.append(b.vert(p, w))
            before = row
            verts.append(out)
        level = lambda v: 0.62 + 0.38 * max(0.0, min(1.0, (CUFF_END - (v.co - origin).dot(d)) / SLEEVE_LONG))
        across = lambda k: u + 0.25 - m * 0.5 * (k / N if k <= N / 2 else k / N - 1)
        for a, c in zip(verts, verts[1:]):
            for k in range(N):
                q = (k + 1) % N
                ua, ub = across(k), across(k + 1)
                if k == N // 2:  # under the arm, where the picture's two edges meet
                    ua = u + 0.25 + m * 0.25
                f = [a[k], a[q], c[q], c[k]]
                uvs = [(ua, level(a[k])), (ub, level(a[q])), (ub, level(c[q])), (ua, level(c[k]))]
                b.face(f, uvs, "Jersey")


def arm_share(p):
    """How much of the arm's swing the cloth of the body takes: none well in, about two fifths at the seam of the sleeve."""
    q = Vector((abs(p.x), p.y, p.z))
    return min(0.45, 0.65 * step(0.150, 0.300, q.x) * step(1.12, 1.36, q.z))


def arm_weights(share, base, s, p):
    """How the cloth round a shoulder follows the arm: first a bone that goes half the way with it (Yoke), then one that goes all the way (Sleeve)."""
    chain = [None, "Yoke." + s, "Sleeve." + s]
    k = min(1, int(share * 2))
    f = share * 2 - k
    if k:
        return {chain[k]: 1 - f, chain[k + 1]: f}
    girdle = (1 - f) * 0.5 * step(0.09, 0.20, abs(p.x)) * step(1.36, 1.46, p.z)
    out = {bone: w * (1 - f - girdle) for bone, w in base.items()}
    out["Shoulder." + s] = girdle
    out[chain[1]] = f
    return out


def pants(b, wide=1.0):
    """Padded shells: a belt, a hip, and two wide legs with a break across the thigh, square at the hem."""
    rings = [((0, 0.002, z), X, F, w * wide, d * wide, 0.35, {"Hips": 1}) for z, w, d in ((1.02, 0.150, 0.112), (0.99, 0.168, 0.124), (0.965, 0.188, 0.140), (0.93, 0.202, 0.150), (0.88, 0.206, 0.156))]
    b.loft(rings, "Pants", area=(0, 0.7, 1, 1), n=28)
    for s, m in (("L", 1), ("R", -1)):
        prof = [(0.975, 0.086, 0.100, 0.0), (0.945, 0.104, 0.126, 0.05), (0.90, 0.119, 0.146, 0.25), (0.853, 0.126, 0.159, 0.5), (0.845, 0.1215, 0.154, 0.55), (0.837, 0.1265, 0.159, 0.6), (0.79, 0.1265, 0.156, 0.85),
                (0.743, 0.1245, 0.151, 0.95), (0.735, 0.1200, 0.146, 1.0), (0.727, 0.1240, 0.150, 1.0), (0.68, 0.1200, 0.146, 1.0), (0.640, 0.1175, 0.143, 1.0), (0.605, 0.1150, 0.139, 1.0), (0.589, 0.1135, 0.1365, 1.0), (0.584, 0.108, 0.130, 1.0), (0.596, 0.095, 0.113, 1.0)]
        rings = [((m * (0.103 + (0.99 - z) * 0.03) * wide, -0.006, z), X * m, F, w * wide, d * wide, 0.50, {"Hips": 1 - k, "Thigh." + s: k}) for z, w, d, k in prof]
        rings.reverse()
        b.loft(rings, "Pants", area=(0, 0, 1, 0.7), n=24, mid="side", bump=lambda t, v: 0.0012 * math.cos(4 * t) * math.sin(math.pi * v))


def legs(b):
    """Socks over shin pads: a round cap on the knee, a flat hard front below it, the calf full behind, tucked into the boot."""
    for s, m in (("L", 1), ("R", -1)):
        prof = [(0.700, 0.080, 0.082, 0.000, 0.0), (0.640, 0.081, 0.088, 0.008, 0.2), (0.600, 0.079, 0.094, 0.016, 0.42), (0.560, 0.077, 0.096, 0.020, 0.62), (0.520, 0.073, 0.090, 0.015, 0.85), (0.485, 0.0715, 0.084, 0.007, 0.95),
                (0.430, 0.0725, 0.084, 0.000, 1.0), (0.370, 0.0695, 0.080, -0.003, 1.0), (0.310, 0.0620, 0.073, -0.005, 1.0), (0.268, 0.0550, 0.065, -0.008, 1.0), (0.228, 0.0440, 0.056, -0.016, 1.0)]
        rings = [((m * 0.115, -y, z), X * m, F, w, d, 0.18, {"Thigh." + s: 1 - k, "Shin." + s: k}) for z, w, d, y, k in resample(prof, 20)]
        rings.reverse()

        def cap(t, v):
            front = max(0.0, math.sin(t))
            z = 0.228 + 0.472 * v
            knee = math.exp(-((z - 0.560) / 0.045) ** 2) * front ** 3 * 0.007
            under = -math.exp(-((z - 0.497) / 0.016) ** 2) * front ** 2 * 0.005
            shin = -0.004 * front * (1 - abs(math.cos(t))) * (1 if z < 0.48 else 0)
            slack = 0.0022 * math.sin(z * 210 + 2 * t) * math.exp(-((z - 0.30) / 0.06) ** 2) * (1 - 0.6 * front)
            return knee + under + shin + slack
        b.loft(rings, "Socks", n=24, mid="front", bump=cap)


# The boot, measured off a Bauer Vapor from the side and behind. Rows go round from the toe (first) to the heel (last), each up from the sole.
BOOT = [
    [(0, -.200, .058), (0, -.206, .076), (0, -.196, .098), (0, -.150, .114), (0, -.094, .138), (0, -.056, .176), (0, -.044, .211), (0, -.048, .238)],
    [(.030, -.186, .058), (.035, -.190, .076), (.033, -.178, .097), (.030, -.141, .110), (.027, -.088, .131), (.025, -.051, .171), (.028, -.037, .210), (.031, -.038, .240)],
    [(.041, -.130, .060), (.048, -.130, .078), (.047, -.126, .095), (.042, -.106, .108), (.037, -.064, .126), (.035, -.032, .165), (.039, -.017, .207), (.042, -.015, .243)],
    [(.035, -.057, .066), (.041, -.057, .082), (.043, -.052, .098), (.043, -.042, .115), (.042, -.020, .135), (.042, .001, .168), (.044, .013, .207), (.046, .016, .245)],
    [(.033, .018, .074), (.039, .020, .088), (.042, .023, .104), (.044, .024, .122), (.047, .028, .143), (.045, .034, .172), (.044, .044, .207), (.045, .048, .246)],
    [(.025, .068, .078), (.031, .074, .092), (.033, .076, .108), (.032, .075, .126), (.031, .072, .146), (.029, .068, .174), (.029, .070, .208), (.030, .075, .245)],
    [(0, .080, .079), (0, .087, .093), (0, .090, .108), (0, .089, .126), (0, .084, .148), (0, .079, .176), (0, .080, .208), (0, .086, .243)],
]


def skates(b, goalie=False):
    for s, m in (("L", 1), ("R", -1)):
        foot = {"Foot." + s: 1}
        ankle = lambda p: foot if p.z < 0.15 else {"Foot." + s: 1 - 0.45 * min(1, (p.z - 0.15) / 0.09), "Shin." + s: 0.45 * min(1, (p.z - 0.15) / 0.09)}
        x = m * 0.115
        at = Vector((x, 0, 0))
        tree = moulded(b, BOOT, "Skates", ankle, (0, 0, 0.13), along=((0, 3, 7, 0.0),), across=((0, 0, 6, 0.9), (1, 0, 6, 0.35)), levels=2, thick=0.005, lining="Palm", shift=at)
        near = lambda p: tree.find_nearest(p)[0]
        rim = [[near(at + Vector((q * row[0][0], row[0][1], row[0][2] + 0.004))) for row in BOOT for q in (1, -1)]]
        rim.append([p + (p - at - Vector((0, -.05, p.z))) * -0.03 - Z * 0.008 for p in rim[0]])
        edge = [[b.vert(p, foot) for p in ring] for ring in rim]
        for k in range(len(BOOT) - 1):
            b.face([edge[1][2 * k], edge[1][2 * k + 1], edge[1][2 * k + 3], edge[1][2 * k + 2]], [(0, 0)] * 4, "Palm")
            for q in (0, 1):
                b.face([edge[0][2 * k + q], edge[1][2 * k + q], edge[1][2 * k + 2 + q], edge[0][2 * k + 2 + q]], [(0, 0)] * 4, "Palm")
        seam = [Vector((q * wide, -.1290 - (z - .09) * 0.7, z)) for q, z, wide in ((1, .060, .042), (1, .078, .049), (1, .096, .046), (1, .107, .036), (1, .1125, .018), (1, .1140, 0), (-1, .1125, .018), (-1, .107, .036), (-1, .096, .046), (-1, .078, .049), (-1, .060, .042))]
        b.tube([tree.find_nearest(at + p)[0] for p in curved(seam, 3)], 0.0014, "Palm", foot, n=5)
        # the facing the laces go through, and the laces
        face = []
        for r, k in ((1, 3.2), (1, 4), (1, 5), (1, 6), (1, 6.8)):
            a, f = BOOT[r], k - int(k)
            face.append(Vector(a[int(k)]).lerp(Vector(a[min(int(k) + 1, 7)]), f))
        for q in (1, -1):
            line = [tree.find_nearest(at + Vector((q * p.x * 0.92, p.y, p.z)))[0] for p in curved(face, 4)]
            b.tube([p + Vector((0, -0.0005, 0.0005)) for p in line], 0.0034, "Palm", foot, n=6, squash=0.7)
        spine_ = curved([BOOT[0][3], BOOT[0][4], BOOT[0][5], BOOT[0][6]], 6)
        for k in range(1, 9):
            f = k / 9 * (len(spine_) - 1)
            p = spine_[int(f)].lerp(spine_[min(int(f) + 1, len(spine_) - 1)], f - int(f))
            up = 1 if k % 2 else -1
            line = []
            for a in (-1, -0.5, 0, 0.5, 1):
                hit, nn, _, _ = tree.find_nearest(at + Vector((a * 0.027, p.y, p.z + up * a * 0.0045)))
                nn = nn if nn.dot(Vector((0, -1, 0.8))) > 0 else -nn
                line.append(hit + nn * (0.0042 if abs(a) < 1 else 0.0022))
            b.tube(line, 0.0027, "Eyes", ankle(Vector((0, p.y, p.z))), n=5, squash=0.8)
        # the tongue, standing up out of it, and the guard over the tendon
        shin = {"Foot." + s: 0.5, "Shin." + s: 0.5}
        for inside, mat in ((0.0, "Skates"), (0.0075, "Palm")):
            rows = []
            for y, z, wide in ((-.049, .200, .028), (-.056, .235, .034), (-.066, .268, .036), (-.077, .294, .031), (-.081, .3005, .020)):
                rows.append([(q * wide, y + inside + 0.018 * abs(q) ** 2, z - 0.006 * abs(q) ** 3) for q in (0, .35, .7, 1)])
            moulded(b, [list(r) for r in zip(*rows)][::1], mat, shin, (0, .05, .25), levels=1, shift=at)
        if not goalie:
            rows = []
            for y, z, wide in ((.0860, .232, .026), (.0835, .258, .027), (.0790, .285, .026), (.0800, .308, .022), (.0880, .319, .013)):
                rows.append([(q * wide, y - 0.012 * abs(q) ** 2, z) for q in (0, .4, .75, 1)])
            moulded(b, [list(r) for r in zip(*rows)], "Skates", shin, (0, 0, .27), levels=2, thick=0.006, lining="Palm", shift=at)
        # the holder: two towers joined by a rail, and the runner in it
        for spots in (((-.116, .062, .030, .058), (-.117, .053, .021, .058), (-.121, .044, .0125, .062), (-.126, .034, .0085, .071), (-.126, .024, .0070, .071)),
                      ((.044, .080, .026, .036), (.045, .068, .020, .037), (.045, .054, .0125, .040), (.044, .040, .0090, .047), (.043, .024, .0070, .051))):
            b.loft([(at + Vector((0, y, z)), X * m, F, wx, wy, 0.5, foot) for y, z, wx, wy in reversed(spots)], "Holders", n=14)
        b.loft([(at + Vector((0, y, z)), X * m, Z, wx, wz, 0.5, foot) for y, z, wx, wz in ((-.197, .031, .006, .005), (-.188, .029, .0072, .0085), (-.05, .0285, .0072, .0065), (.075, .0285, .0072, .0080), (.092, .031, .006, .005))], "Holders", n=10)
        b.tube([at + Vector((0, -.062, .056)), at + Vector((0, -.020, .057)), at + Vector((0, .012, .068))], [.012, .009, .012], "Holders", foot, n=8, squash=0.5)
        b.tube([at + Vector((0, -.045, .054)), at + Vector((0, -.028, .032))], .0068, "Holders", foot, n=8, squash=0.8)
        steel = []
        for k in range(17):
            a = -1 + k / 8
            y = -.053 + .149 * math.copysign(abs(a) ** 0.72, a)
            roll = max(0.0, (abs(y + .053) - .105) / .044)
            low, high = .0250 * roll ** 2.2, .0275 + .0015 * roll
            steel.append((at + Vector((0, y, (low + high) / 2)), X * m, Z, 0.0021, max(0.0012, (high - low) / 2), 0.7, foot))
        b.loft(steel, "Steel", n=8)


def head(b, goalie=False):
    """Only what's on it: his head, hair and beard are build_people.py's."""
    if not goalie:
        helmet(b, {"Head": 1})


# The helmet, measured off a Bauer Re-Akt from the side. Each row runs from the bottom edge up to the middle of the crown, the rows
# going round from the forehead (first) to the back of the head (last). Per row: the edge; the widest line of the band above it;
# how high the band's top is; how far the crown is set in above it; and where on the middle line it ends.
HELMET = [
    ((0, -.1445, 1.8000), (0, -.1475), 1.856, .0085, -.086), ((.045, -.1370, 1.8000), (.046, -.1400), 1.856, .0085, -.081), ((.0755, -.1115, 1.7990), (.0775, -.1140), 1.857, .0085, -.069),
    ((.0915, -.0830, 1.7960), (.0945, -.0815), 1.859, .0080, -.054), ((.0940, -.0750, 1.7440), (.0990, -.0640), 1.861, .0070, -.041), ((.0960, -.0480, 1.7400), (.1020, -.0440), 1.862, .0060, -.025),
    ((.1000, -.0350, 1.7820), (.1035, -.0220), 1.861, .0050, -.009), ((.1020, .0000, 1.7930), (.1035, .0060), 1.856, .0030, .009), ((.1000, .0320, 1.7790), (.1015, .0340), 1.847, .0020, .026),
    ((.0940, .0450, 1.7300), (.0965, .0580), 1.836, .0010, .041), ((.0760, .0790, 1.7270), (.0810, .0860), 1.830, 0, .056), ((.0430, .0960, 1.7320), (.0470, .1080), 1.826, 0, .068), ((0, .1015, 1.7340), (0, .1160), 1.824, 0, .075),
]
CROWN = [(-.1295, 1.8720), (-.0995, 1.9000), (-.0445, 1.9290), (.0055, 1.9350), (.0605, 1.9175), (.0955, 1.8850), (.1105, 1.8450)]


def crown(y):
    for (ya, za), (yb, zb) in zip(CROWN, CROWN[1:]):
        if y <= yb:
            return za + (zb - za) * max(0, (y - ya) / (yb - ya))
    return CROWN[-1][1]


def step(a, c, x):
    t = max(0.0, min(1.0, (x - a) / (c - a)))
    return t * t * (3 - 2 * t)


def fitted(p):
    """The shell as measured was a size too big: this brings it in to the padding's thickness off the skull (22 mm in front and
    behind, 29 over the crown), with a raised panel down the middle of the crown that narrows toward the back."""
    x, y, z = p
    on = step(1.66, 1.73, z)
    y += on * ((-.0135 + (y + .0135) * .915) - y)
    x += on * (x * .965 - x)
    if z > 1.80:
        z = 1.80 + (z - 1.80) * .84
    if z > 1.845:
        edge = .046 - .16 * (y + .05)
        up = .0034 * step(1.848, 1.866, z) * step(edge + .006, edge - .003, abs(x)) * step(.085, .055, y)
        out = Vector((x, y + .0135, (z - 1.80) * 1.2)).normalized() * up
        x, y, z = x + out.x, y + out.y, z + out.z
    return Vector((x, y, z))


def helmet(b, w):
    b.bm.verts.index_update()
    before = set(b.bm.verts)
    bare_helmet(b, w)
    for v in b.bm.verts:
        if v not in before:
            v.co = fitted(v.co)
    visor(b, w)


def bare_helmet(b, w):
    rows = []
    for (ex, ey, ez), (px, py), top, inset, end in HELMET:
        edge, wide = Vector((ex, ey, ez)), Vector((px, py, 0))
        out = Vector((px, py + 0.0155, 0)).normalized()
        row = [edge, edge.lerp(Vector((px, py, ez + (top - ez) * 0.45)), 0.45), Vector((px, py, ez + (top - ez) * 0.62)), wide + Z * top]
        base = wide - out * inset + Z * (top + 0.0015 + inset * 0.3)
        row.append(base)
        high = crown(end)
        for t in (0.24, 0.50, 0.76, 1.0):
            c, q = math.cos(t * math.pi / 2), math.sin(t * math.pi / 2)
            row.append(Vector((base.x * c, end + (base.y - end) * c, base.z + (high - base.z) * q + (0.0025 if t == 0.50 else 0))))
        row[-1].x = 0
        rows.append([tuple(p) for p in row])
    tree = moulded(b, rows, "Helmet", w, (0, 0, 1.80), across=((3, 0, 8, 0.95), (4, 0, 7, 0.8), (2, 0, 5, 0.35)), thick=0.004, lining="Palm")

    def at(m, y, z):
        """A spot near the side of the helmet."""
        x = 0.1035 * (1 - min(1, abs((y + 0.0155) / 0.1315)) ** 2.3) ** (1 / 2.3)
        return (m * x, y, z)
    for m in (1, -1):
        for shape in ([(-.137, 1.8475), (-.098, 1.8490), (-.070, 1.8480), (-.073, 1.8425), (-.100, 1.8425), (-.137, 1.8415)],  # slots in the band
                      [(-.139, 1.8330), (-.098, 1.8340), (-.078, 1.8330), (-.081, 1.8275), (-.100, 1.8275), (-.138, 1.8270)],
                      [(.082, 1.8400), (.0980, 1.8000), (.0880, 1.8060), (.074, 1.8320)]):  # and at the back
            patch(b, tree, [at(m, y, z) for y, z in shape], w)
        # the vents in the crown: three long ones either side of the raised panel, and two pairs in it
        for shape in ([(.064, -.098, 1.880), (.054, -.066, 1.906), (.061, -.060, 1.904), (.072, -.090, 1.876)],
                      [(.056, -.046, 1.915), (.050, -.012, 1.924), (.057, -.008, 1.920), (.065, -.040, 1.908)],
                      [(.050, .016, 1.920), (.046, .052, 1.908), (.053, .056, 1.902), (.060, .022, 1.912)],
                      [(.014, -.108, 1.893), (.011, -.078, 1.912), (.019, -.076, 1.912), (.025, -.104, 1.893)],
                      [(.010, .022, 1.931), (.010, .056, 1.918), (.018, .054, 1.918), (.020, .022, 1.930)]):
            patch(b, tree, [(m * x, y, z) for x, y, z in shape], w)
        # where the two halves of the shell meet
        seam = [tree.find_nearest(p)[0] for p in curved([(0, -.030, 1.94), (m * .030, -.032, 1.935), (m * .058, -.034, 1.918), (m * .080, -.036, 1.895), (m * .095, -.037, 1.870)], 5)]
        b.tube(seam, 0.0013, "Palm", w, n=4)
        for y, z in ((-.0625, 1.7830), (-.0625, 1.7640), (.0600, 1.7680)):  # screws
            q, out = on_shell(tree, m, y, z, 0.0)
            b.tube([q, q + out * 0.0022], [0.0042, 0.0034], "Palm", w, n=8)
        # the clear loop round the ear
        loop = [(-.032, 1.779), (-.012, 1.791), (.014, 1.789), (.030, 1.770), (.024, 1.735), (-.004, 1.722), (-.030, 1.738)]
        for grow, thick in ((1.0, 0.0045), (0.72, 0.0030)):
            c = Vector((m * .098, 0, 1.759))
            b.tube([c + (Vector((m * .098, y, z)) - c) * grow for y, z in loop + loop[:1]], thick, "Visor", w, n=6)
        # its straps, down to the chin
        b.tube([(m * .0930, -.0600, 1.7440), (m * .0830, -.0580, 1.7100), (m * .0700, -.0600, 1.6760), (m * .0520, -.0680, 1.6480), (m * .0300, -.0740, 1.6340), (0, -.0770, 1.6290)], 0.0050, "Palm", w, n=6, squash=0.4)
        b.tube([(m * .0920, .0460, 1.7340), (m * .0830, .0120, 1.7050), (m * .0710, -.0560, 1.6790)], 0.0050, "Palm", w, n=6, squash=0.4)
    for x in (-.036, .036):
        hit = tree.find_nearest(Vector((x, -.145, 1.812)))[0]
        b.tube([hit, hit + F * 0.0022], [0.0040, 0.0032], "Palm", w, n=8)


def visor(b, w):
    """A clear shield bolted to the temples: it follows the brow of the helmet, leans out a little to clear his nose, and is cut
    away toward the ears."""
    n, rows = 32, []
    for v in range(9):
        f = v / 8
        row = []
        for k in range(n + 1):
            a = -1 + 2 * k / n
            t = math.radians(90) * a
            x = (0.1008 - .0015 * f) * math.copysign(abs(math.sin(t)) ** 0.88, a)
            y = -0.062 - (0.0815 + 0.0085 * f) * abs(math.cos(t)) ** 0.82
            low = 1.7170 + 0.012 * abs(a) ** 3 + 0.044 * step(.80, 1.0, abs(a)) - 0.003 * math.cos(3 * t)
            high = 1.8200 + 0.004 * abs(a)
            row.append(b.vert((x, y, high + (low - high) * f), w))
        rows.append(row)
    for i in range(8):
        for k in range(n):
            b.face([rows[i][k], rows[i][k + 1], rows[i + 1][k + 1], rows[i + 1][k]], [(0, 0)] * 4, "Visor")
    # its polished lower edge catches the light
    b.tube([v.co.copy() for v in rows[-1]], 0.0011, "Visor", w, n=4)


def hand_axes(m):
    side = (lambda p: Vector(p)) if m > 0 else mirror
    d = side(ARM)
    up = side(Vector((math.cos(math.radians(45)), 0, math.sin(math.radians(45)))))
    return side, d, up


GRIP = 0.075  # where the shaft crosses the palm, out from the wrist (SkaterMotion.Palm)


def gloves(b, sides=("L", "R"), under=False):
    """A fist closed round a shaft that runs along F: a flared cuff, a roll at the wrist, padded back, and each finger in three blocks.
    under: the plain glove sewn inside a goalie's blocker."""
    for s in sides:
        m = 1 if s == "L" else -1
        side, d, up = hand_axes(m)
        w, cuff = {"Hand." + s: 1}, {"Cuff." + s: 1}
        neck = blend(.62, "Hand." + s, "Cuff." + s)
        o = side(WRIST)

        def at(t, f, h):
            return o + d * t + F * f + up * h
        # the cuff, wide and square, open at the arm
        rings = [(at(t, f, h), F, up, rf, rh, 0.45, k) for t, f, h, rf, rh, k in
                 ((-.100, 0, .004, .066, .058, cuff), (-.108, 0, .005, .072, .064, cuff), (-.100, 0, .006, .077, .069, cuff), (-.060, 0, .004, .072, .062, cuff), (-.036, 0, .003, .067, .055, cuff), (-.018, 0, .002, .062, .050, neck), (.004, 0, .002, .058, .045, w))]
        b.loft(rings, "Cuffs", n=20, cap=(False, False))
        b.loft([(at(-.092, 0, .004), F, up, .065, .057, 0.45, cuff), (at(-.090, 0, .004), F, up, .064, .056, 0.45, cuff)], "Palm", n=20, cap=(False, True))
        # the back of the hand over the shaft, and the palm under it
        b.loft([(at(t, f, h), F, up, rf, rh, 0.45, w) for t, f, h, rf, rh in ((-.004, 0, .004, .057, .042), (.020, -.004, .012, .058, .038), (.050, -.007, .020, .060, .030), (.082, -.008, .022, .058, .024), (.094, -.008, .018, .054, .015))], "Gloves", n=18)
        pad(b, at(.026, -.006, -.026), (.092, .026, .070), "Palm", w, (F, up, d))
        axes = (F, up, d)
        if under:
            b.loft([(at(t, 0, .012), F, up, rf, .040, 0.5, cuff) for t, rf in ((-.09, .060), (-.02, .058))], "Palm", n=12)
        pad(b, at(-.034, 0, .055), (.132, .030, .050), "Cuffs", cuff, (F, (up + d * 0.18).normalized(), (d - up * 0.18).normalized()), n=14)
        for f, wide in () if under else ((.030, .050), (-.030, .062)):
            pad(b, at(.012, f, .050), (wide, .028, .036), "Rolls", w, axes)
        for f, wide in () if under else ((.034, .040), (-.006, .036), (-.045, .038)):
            pad(b, at(.050, f, .050), (wide, .026, .036), "Rolls", w, axes)
        # the fingers, from the index on the thumb's side to the little one
        for f, big in ((.0355, 1.0), (.0070, 1.04), (-.0215, 1.0), (-.0485, 0.90)):
            reach = 0.004 * (big - 0.95) / 0.05
            pad(b, at(.090 + reach, f, .036), (.0275, .029 * big, .040), "Rolls", w, (F, (up + d * 0.55).normalized(), (d - up * 0.55).normalized()))
            pad(b, at(.1155 + reach, f, .003), (.0270, .028 * big, .042), "Gloves", w, (F, (d + up * 0.10).normalized(), (-up + d * 0.10).normalized()))
            pad(b, at(.0945 + reach, f, -.0275), (.0260, .025 * big, .038), "Gloves", w, (F, (-up + d * 0.45).normalized(), (-d - up * 0.30).normalized()))
        # the thumb: one stiff piece from the wrist, lying along the shaft's near side and closing under it
        t_axes = lambda bend: ((up - F * 0.25).normalized(), (F + up * 0.25).normalized(), (d - up * bend).normalized())
        pad(b, at(.026, .057, .004), (.044, .034, .066), "Gloves", w, t_axes(0.1), n=14)
        pad(b, at(.024, .0735, .009), (.036, .014, .056), "Rolls", w, t_axes(0.1))
        pad(b, at(.074, .058, -.012), (.038, .032, .058), "Gloves", w, t_axes(0.5), n=14)
        pad(b, at(.073, .0735, -.008), (.030, .012, .044), "Rolls", w, t_axes(0.5))


def stick(name, goalie=False):
    """Along -Y from the butt end (0,0,0) to the heel; the blade runs on from there toward +X at its lie (48 degrees); metres."""
    b = Body(name)
    none = {}
    long = 1.36 if not goalie else 1.18
    b.vert = lambda at, weights: b.bm.verts.new(at)
    if goalie:
        b.loft([((0, -y, 0), X, Z, w, d, 0.85, none) for y, w, d in ((0, 0.0125, 0.010), (0.60, 0.0125, 0.010), (0.635, 0.022, 0.0105), (0.665, 0.040, 0.0105), (0.69, 0.0445, 0.0105), (1.13, 0.0445, 0.0105), (1.165, 0.041, 0.010), (long, 0.036, 0.009))], "Stick", n=16)
    else:
        # rings all the way down: the game bends the shaft when he leans on a shot
        shaft = [(k * 0.06, 0.0100, 0.0148) for k in range(16)] + [(0.96, 0.0099, 0.0149), (1.02, 0.0098, 0.0151), (1.08, 0.0097, 0.0152), (1.14, 0.0096, 0.0154), (1.20, 0.0095, 0.0155), (1.25, 0.0088, 0.0167), (1.30, 0.0080, 0.0180), (long, 0.0068, 0.0215)]
        b.loft([((0, -y, 0), X, Z, w, d, 0.9, none) for y, w, d in shaft], "Stick", n=12)
    # a knob of tape on the butt, then a few turns down the shaft
    b.loft([((0, -y, 0), X, Z, w * 0.9, w * 1.15, 0.5, none) for y, w in ((-0.014, 0.010), (-0.012, 0.0175), (0.004, 0.0195), (0.016, 0.0180), (0.021, 0.0148), (0.150, 0.0146), (0.152, 0.0135))], "Tape", n=12)
    size = 0.31 if not goalie else 0.39
    tall = 0.0345 if not goalie else 0.044
    lie = math.radians(48)
    toe = Vector((math.sin(lie), -math.cos(lie), 0))  # flat on the ice when the shaft stands at its lie
    up_ = Vector((math.cos(lie), math.sin(lie), 0))
    heel = Vector((0, -long, 0))
    rings = []
    for t in (0, .06, .14, .25, .38, .52, .66, .78, .87, .93, .965, .985, .997):
        curve = (0.040 if not goalie else 0.026) * t ** 2.2
        grow = 0.80 + 0.20 * min(1, t / 0.55)          # shorter at the heel, tallest past the middle
        end = max(0.0, (t - 0.84) / 0.16)
        h = tall * grow * math.sqrt(max(0.02, 1 - end ** 2.4))  # and a round toe
        rocker = 0.0035 * (2 * t - 1) ** 2
        rings.append((heel + toe * (size * t - 0.012) + up_ * ((h - tall) * (0.9 - 0.35 * end) + rocker) + Z * curve, up_, Z, h, 0.0042 - 0.0012 * t, 0.85, none))
    b.loft(rings, "Stick", n=12)
    b.loft([(c, s_, f_, w * 1.015 + 0.0006, d + 0.0011, q, k) for c, s_, f_, w, d, q, k in rings[2:10]], "Tape", n=12, bump=lambda t, v: 0.0004 * math.sin(v * 95))
    return b.finish(None)


# ---------------------------------------------------------------- goalie gear

def goalie_gear(b):
    leg_pads(b)
    blocker(b)
    trapper(b)
    mask(b)


# A leg pad from the side (Vaughn, CCM): how far forward its middle is, how high, half its width, half its thickness, and how much it goes with the shin.
PAD = [(0.266, 0.050, 0.118, 0.018, "foot"), (0.258, 0.062, 0.130, 0.024, "foot"), (0.222, 0.112, 0.136, 0.026, "foot"), (0.176, 0.168, 0.139, 0.027, "foot"), (0.151, 0.210, 0.140, 0.027, 1), (0.139, 0.250, 0.140, 0.027, 1),
       (0.139, 0.350, 0.140, 0.027, 1), (0.143, 0.440, 0.140, 0.027, 1), (0.146, 0.468, 0.140, 0.0275, 1), (0.146, 0.476, 0.140, 0.0245, 1), (0.147, 0.484, 0.140, 0.0275, 1), (0.152, 0.560, 0.140, 0.0275, 0.95),
       (0.155, 0.618, 0.1395, 0.0270, 0.85), (0.156, 0.626, 0.1390, 0.0240, 0.85), (0.157, 0.634, 0.1385, 0.0268, 0.8), (0.166, 0.720, 0.134, 0.0250, 0.6), (0.186, 0.790, 0.128, 0.0215, 0.5), (0.193, 0.822, 0.122, 0.0185, 0.5), (0.195, 0.836, 0.112, 0.0120, 0.5)]


def leg_pads(b):
    """A thin square slab the height of the leg, kicked forward over the skate, with the wraps for the calf and knee behind it."""
    for s, m in (("L", 1), ("R", -1)):
        x = m * PAD_X
        shin = {"Pad." + s: 1}  # the pad with its wraps and straps: all of it turns together

        def goes(k):
            return shin
        at = [Vector((x, -y, z)) for y, z, *_ in PAD]
        rings, front = [], []
        for i, (y, z, w, t, k) in enumerate(PAD):
            up = (at[min(i + 1, len(at) - 1)] - at[max(i - 1, 0)]).normalized()
            face = up.cross(X).normalized()
            face = face if face.y < 0 else -face
            front.append(face)
            rings.append((at[i], X * m, face, w, t, 0.86, goes(k)))
        b.loft(rings, "Pads", n=32, mid="front", bump=lambda t, v: 0.0045 * max(0.0, math.sin(t)) ** 6 * math.sin(math.pi * v))
        # the seams of the binding down both edges, and the roll on the outside
        for q in (1, -1):
            b.tube([at[i] + X * (q * (PAD[i][2] - 0.0025)) + front[i] * (PAD[i][3] - 0.002) for i in range(1, len(PAD) - 1)], 0.0042, "Trim", [goes(PAD[i][4]) for i in range(1, len(PAD) - 1)], n=5)
        # behind: a wrap each side of the calf, the block he kneels on inside the knee, and a smaller one outside
        for q in (1, -1):
            inner = q == -1
            wall = [(0.150, 0.030, 0.026), (0.165, 0.046, 0.031), (0.260, 0.062, 0.033), (0.400, 0.066, 0.033), (0.452, 0.064, 0.032), (0.464, 0.050, 0.027)]
            b.loft([(Vector((x + m * q * (0.095 if inner else 0.103), -(0.112 - d), z)), X, F, w * 0.92, d, 0.72, shin) for z, d, w in wall], "Trim", n=14)
            top = [(0.478, 0.048, 0.030), (0.488, 0.062, 0.035), (0.560, 0.066, 0.036), (0.632, 0.060, 0.034), (0.644, 0.046, 0.028)] if inner else [(0.480, 0.032, 0.024), (0.490, 0.044, 0.029), (0.600, 0.044, 0.029), (0.612, 0.030, 0.024)]
            b.loft([(Vector((x + m * q * (0.094 if inner else 0.104), -(0.120 - d), z)), X, F, w * 0.92, d, 0.72, shin) for z, d, w in top], "Pads" if inner else "Trim", n=14, area=(0.02, 0.02, 0.06, 0.06))
        for z, back in ((0.235, 0.078), (0.330, 0.092), (0.425, 0.090), (0.540, 0.080)):
            strap = [(m * 0.128, 0.004), (m * 0.112, back * 0.55), (m * 0.060, back), (0, back + 0.006), (-m * 0.060, back), (-m * 0.112, back * 0.55), (-m * 0.128, 0.004)]
            b.tube(curved([(x + h, y, z + 0.012 * h / 0.12 * m) for h, y in strap], 3), 0.0115, "Palm", shin, n=6, squash=0.22, tall=True)
            b.loft([(Vector((x + m * 0.104, back * 0.72 + 0.010 * k, z + 0.012)), X, Z, 0.016 - 0.004 * abs(k), 0.014 - 0.004 * abs(k), 0.6, shin) for k in (-0.6, 0.6)], "Steel", n=8)
        # the lace that ties its toe to the skate
        b.tube([(x - m * 0.020, -.236, .062), (m * .115, -.196, .046), (x + m * 0.020, -.236, .062)], 0.004, "Straps", {"Foot." + s: 0.5, "Pad." + s: 0.5}, n=5)


def blocker(b):
    """A board on the back of the stick hand, both ends curving away from it, a shield down the thumb side, and the glove sewn behind."""
    side, d, up = hand_axes(-1)
    at = side(WRIST)
    w = arm = {"Hand.R": 1}
    board = lambda t: at + d * t + up * (0.093 + 0.95 * max(0.0, abs(t - 0.01) - 0.075) ** 2 * (1.5 if t > 0 else 0.9))
    spots = [-.192, -.188, -.178, -.140, -.095, -.050, 0, .050, .095, .140, .178, .188, .192]
    rings = []
    for i, t in enumerate(spots):
        run = (board(spots[min(i + 1, len(spots) - 1)]) - board(spots[max(i - 1, 0)])).normalized()
        out = (up - run * up.dot(run)).normalized()
        end = 0.80 if i in (0, 12) else 0.95 if i in (1, 11) else 1
        rings.append((board(t), F, out, 0.1015 * (0.93 + 0.07 * end if end < 1 else 1), 0.0165 * end * (0.7 if i in (0, 12) else 1), 0.82, w))
    b.loft(rings, "Blocker", n=28, mid="front", bump=lambda t, v: 0.003 * max(0.0, math.sin(t)) ** 6 * math.sin(math.pi * v))
    for q in (1, -1):
        b.tube([board(t) + F * (q * 0.0990) + up * 0.0135 for t in spots[2:-2]], 0.0038, "Trim", w, n=5)
    # the shield: tall over the thumb, cut away to the fingers and the cuff
    outline = [(-.178, .008), (-.150, .040), (-.112, .086), (-.096, .095), (.000, .108), (.036, .110), (.056, .104), (.112, .058), (.150, .026), (.174, .008)]
    rows = []
    for t, deep in outline:
        rows.append([[b.vert(board(t) + F * (0.0985 + lean * 0.10 * f * deep / 0.12 * 0.35 - thick) - up * (0.004 + deep * f), w) for f in (0, .35, .7, .93, 1.0)] for thick, lean in ((0.0, 1), (0.017, 1))])
    for a, c in zip(rows, rows[1:]):
        for j in range(4):
            b.face([a[0][j], c[0][j], c[0][j + 1], a[0][j + 1]], [(0, 0)] * 4, "Trim")
            b.face([a[1][j + 1], c[1][j + 1], c[1][j], a[1][j]], [(0, 0)] * 4, "Palm")
        b.face([a[0][4], c[0][4], c[1][4], a[1][4]], [(0, 0)] * 4, "Trim")
    b.tube([board(t) + F * (0.0985 + 0.035 * deep / 0.12 - 0.0085) - up * (0.004 + deep) for t, deep in outline], 0.0090, "Cuffs", w, n=8)
    # padding over the fingers, and the cuff
    pad(b, at + d * .118 + up * .048, (.140, .034, .060), "Trim", w, (F, (up + d * 0.2).normalized(), (d - up * 0.2).normalized()), n=14)
    pad(b, at - d * .070 + up * .068, (.150, .030, .090), "Cuffs", arm, (F, up, d), n=14)
    gloves(b, ("R",), under=True)


# The catcher seen from in front, fingers up: across toward the thumb, up from the wrist, and how far its rim curls forward.
CATCHER = [(.092, -.010, .046), (.128, .040, .058), (.146, .100, .066), (.150, .158, .070), (.138, .214, .070), (.104, .258, .066), (.056, .284, .064), (.000, .294, .066), (-.056, .284, .070),
           (-.106, .254, .074), (-.142, .206, .076), (-.158, .146, .074), (-.152, .086, .068), (-.128, .032, .058), (-.088, -.008, .046), (0, -.024, .038)]


def trapper(b):
    """A catching glove: a deep dish curling forward round a laced pocket between thumb and fingers, and the thumb and cuff in one stiff piece."""
    side, d, up = hand_axes(1)
    at = side(WRIST)
    w = cuff = {"Hand.L": 1}
    spot = lambda h, t, f: at + d * t + up * h + F * f

    def uv(v):  # laid flat, as you look at the back of the glove, with the fingers at the top
        p = v.co - at
        return (0.5 - p.dot(up) / 0.36, 0.40 + p.dot(d) / 0.52)
    rim = [Vector(p) for p in curved(CATCHER + CATCHER[:1], 2)][:-1]
    n = len(rim)
    mid = Vector((.012, .130, 0))
    steps = (1.0, .985, .90, .74, .55, .32, .0)
    pocket = Vector((.060, .195, 0))

    def dish(p, k, off):
        """A point k of the way out to the rim: deepest under the pocket."""
        q = mid.lerp(p, k)
        deep = 0.088 * (1 - k ** 3.2) * (0.80 + 0.35 * math.exp(-((q.x - pocket.x) ** 2 + (q.y - pocket.y) ** 2) / 0.010))
        return spot(q.x * (1 - off * 0.4) + mid.x * off * 0.4, q.y * (1 - off * 0.4) + mid.y * off * 0.4, p.z * k ** 2.2 - deep + off * 0.19)
    # the pocket is the gap between the thumb and the first finger, from the rim in to the palm
    gap = [k for k in range(n) if math.radians(26) < math.atan2(rim[k].y + rim[(k + 1) % n].y - 2 * mid.y, rim[k].x + rim[(k + 1) % n].x - 2 * mid.x) < math.radians(104)]
    shells = []
    for off, mat in ((0.0, "Trapper"), (0.075, "Trapper")):
        rows = [[b.vert(dish(p, k, off), w) for p in rim] for k in steps[:-1]]
        middle = b.vert(dish(rim[0], 0, off), w)
        shells.append(rows)
        for i in range(len(rows) - 1):
            for k in range(n):
                if k in gap and i in (1, 2, 3, 4):
                    continue
                q = [rows[i][k], rows[i][(k + 1) % n], rows[i + 1][(k + 1) % n], rows[i + 1][k]]
                q = q if off == 0 else q[::-1]
                b.face(q, [uv(v) for v in q], mat)
        for k in range(n):
            q = [rows[-1][k], rows[-1][(k + 1) % n], middle]
            q = q if off == 0 else q[::-1]
            b.face(q, [uv(v) for v in q], mat)
    # the web: two bars down the pocket and laces across
    wall = lambda k, f: dish(rim[int(k) % n].lerp(rim[(int(k) + 1) % n], k - int(k)), f, 0.035)
    first, last = gap[0], gap[-1] + 1
    for k in range(first, last + 1):
        thick = k in (first, last)
        b.tube([wall(k, f) for f in (.97, .86, .74, .62, .48, .31)], 0.0050 if thick else 0.0095 if (k - first) % 3 == 1 else 0.0024, "Cuffs" if not thick and (k - first) % 3 == 1 else "Straps", w, n=5, squash=0.6)
    for f in (.40, .48, .56, .64, .72, .80, .88):
        b.tube([wall(first + (last - first) * q / 8, f) for q in range(9)], 0.0024, "Straps", w, n=4)
    # the rolled edge and its lacing
    loop = [dish(p, 1.0, 0.037) for p in rim]
    b.tube(loop + loop[:1], 0.0165, "Cuffs", w, n=8)
    centre = sum(loop, Vector()) / n
    for k in range(0 if FAR else n):
        run = (loop[(k + 1) % n] - loop[k - 1]).normalized()
        out = (loop[k] - centre).normalized()
        over = run.cross(out).normalized()
        b.tube([loop[k] + (out * math.cos(a) + over * math.sin(a)) * 0.0175 + run * 0.006 * math.sin(a / 2 + 0.4) for a in (-1.7, -0.85, 0, 0.85, 1.7)], 0.0021, "Straps", w, n=4)
    # thumb and cuff in one slab in front, running up beside the pocket
    line = [(-.004, -.168, .092, .096, cuff), (-.004, -.160, .092, .102, cuff), (-.002, -.080, .088, .103, cuff), (.006, -.025, .082, .098, cuff), (.034, .020, .080, .076, w), (.070, .062, .082, .056, w), (.100, .110, .086, .044, w), (.120, .160, .088, .036, w), (.126, .200, .086, .025, w)]
    rings = []
    for i, (h, t, f, half, k) in enumerate(line):
        run = (spot(*line[min(i + 1, 8)][:3]) - spot(*line[max(i - 1, 0)][:3])).normalized()
        across = (up - run * up.dot(run)).normalized()
        front = run.cross(across).normalized()
        front = front if front.dot(F) > 0 else -front
        rings.append((spot(h, t, f), across, front, half, 0.016 if 0 < i < 8 else 0.009, 0.72, k))
    first_face = len(b.bm.faces)
    b.loft(rings, "Trapper", n=20)
    layer = b.uv
    b.bm.faces.ensure_lookup_table()
    for face in b.bm.faces[first_face:]:
        for corner in face.loops:
            corner[layer].uv = uv(corner.vert)
    b.tube([spot(h + q * (half - .004), t, f + .015) for q, part in ((1, line[1:-1]),) for h, t, f, half, _ in part], 0.0036, "Trim", w, n=5)
    # the cuff goes round the arm behind it
    pad(b, spot(-.004, -.075, -.090), (.130, .022, .060), "Trim", cuff, (up, F, d), n=12)
    b.loft([(spot(-.004, t, f), up, F, rh, rf, 0.55, cuff) for t, f, rh, rf in ((-.150, -.010, .082, .070), (-.166, -.010, .088, .076), (-.160, -.010, .098, .081), (-.080, -.010, .098, .080), (-.015, -.012, .092, .066), (.022, -.074, .078, .036), (.065, -.098, .052, .020), (.095, -.102, .026, .008))], "Cuffs", n=22, cap=(False, True))


# The goalie's mask: a fibreglass shell open at the back, a back plate held on by straps, and a wire cage bolted on outside.
# The shell is a net of control points measured off photographs of modern masks (side and front on), smoothed by subdivision.
# Each row is one line over the left half of the shell, from the edge of the face opening out to the back or bottom edge;
# the rows go round from the middle of the forehead (first), past the temple and the ear, to the middle of the chin (last).
SHELL = [
    # the middle: brow, forehead, the ridge over the crown, the back edge
    [(0, -.1455, 1.811), (0, -.1490, 1.822), (0, -.1475, 1.834), (0, -.1360, 1.868), (0, -.1080, 1.917), (0, -.0600, 1.9400), (0, .008, 1.9465), (0, .074, 1.9430)],
    # the valley beside it
    [(.022, -.1445, 1.811), (.022, -.1480, 1.822), (.022, -.1465, 1.834), (.022, -.1300, 1.8645), (.0205, -.0975, 1.9045), (.0215, -.0520, 1.9255), (.0255, .010, 1.934), (.030, .075, 1.934)],
    [(.044, -.1380, 1.8105), (.046, -.1415, 1.822), (.0465, -.1405, 1.834), (.0445, -.1215, 1.8595), (.0420, -.0890, 1.8945), (.0455, -.0450, 1.9150), (.052, .014, 1.920), (.056, .077, 1.917)],
    # the side ridge, from over the eye to the back
    [(.065, -.1235, 1.809), (.069, -.1275, 1.8215), (.070, -.1270, 1.834), (.0695, -.1110, 1.863), (.0685, -.0810, 1.8975), (.072, -.0350, 1.9115), (.078, .021, 1.9065), (.082, .079, 1.895)],
    [(.080, -.0950, 1.8065), (.088, -.0985, 1.820), (.0915, -.0990, 1.834), (.089, -.0820, 1.853), (.089, -.0500, 1.870), (.094, -.0100, 1.877), (.099, .034, 1.874), (.103, .081, 1.863)],
    # above the step over the ear, and below it
    [(.088, -.0705, 1.802), (.0975, -.0690, 1.819), (.103, -.0670, 1.834), (.1035, -.0500, 1.8415), (.105, -.0190, 1.847), (.1075, .016, 1.8485), (.110, .049, 1.848), (.1115, .084, 1.846)],
    [(.0915, -.0575, 1.789), (.102, -.0480, 1.806), (.1085, -.0380, 1.824), (.1105, -.0180, 1.834), (.1145, .010, 1.838), (.119, .040, 1.839), (.1235, .070, 1.8385), (.127, .102, 1.836)],
    # the ear
    [(.0915, -.0550, 1.767), (.101, -.0450, 1.772), (.108, -.0320, 1.777), (.1115, -.0120, 1.780), (.1155, .014, 1.781), (.1195, .043, 1.781), (.1235, .072, 1.780), (.1265, .101, 1.778)],
    [(.086, -.0625, 1.741), (.0945, -.0550, 1.738), (.101, -.0430, 1.735), (.1055, -.0230, 1.731), (.110, .004, 1.726), (.114, .033, 1.723), (.118, .063, 1.722), (.121, .095, 1.722)],
    # its lower edge, then the jaw: from below it runs straight in to the chin
    [(.075, -.0800, 1.719), (.083, -.0780, 1.713), (.089, -.0720, 1.706), (.0890, -.0520, 1.697), (.0945, -.0240, 1.689), (.1000, .004, 1.688), (.1060, .031, 1.693), (.1110, .058, 1.700)],
    [(.061, -.0975, 1.7085), (.0685, -.0980, 1.701), (.0720, -.0945, 1.692), (.0675, -.0790, 1.680), (.0675, -.0550, 1.671), (.0705, -.0320, 1.666), (.0755, -.0100, 1.667), (.0810, .012, 1.673)],
    [(.046, -.1115, 1.7025), (.052, -.1130, 1.694), (.0545, -.1125, 1.684), (.0535, -.1040, 1.670), (.0535, -.0880, 1.658), (.0550, -.0690, 1.650), (.0580, -.0490, 1.645), (.0615, -.0300, 1.643)],
    # the chin: it drops nearly straight down, and from below it's a round U
    [(.032, -.1205, 1.6985), (.0365, -.1225, 1.690), (.0395, -.1235, 1.679), (.0400, -.1210, 1.662), (.0405, -.1140, 1.645), (.0415, -.1030, 1.631), (.0430, -.0900, 1.622), (.0450, -.0740, 1.617)],
    [(.020, -.1260, 1.6965), (.0235, -.1285, 1.688), (.0265, -.1300, 1.676), (.0280, -.1305, 1.658), (.0290, -.1285, 1.638), (.0300, -.1240, 1.620), (.0305, -.1165, 1.607), (.0305, -.1060, 1.600)],
    [(.010, -.1285, 1.6955), (.012, -.1310, 1.687), (.0135, -.1325, 1.675), (.015, -.1330, 1.656), (.016, -.1325, 1.636), (.017, -.1300, 1.616), (.017, -.1250, 1.600), (.016, -.1160, 1.594)],
    [(0, -.1290, 1.6950), (0, -.1315, 1.6865), (0, -.1330, 1.6745), (0, -.1338, 1.655), (0, -.1335, 1.635), (0, -.1315, 1.614), (0, -.1270, 1.598), (0, -.1180, 1.592)],
]
# Lines kept crisp when it's smoothed: (row, from point, to point, how crisp).
CREASES_ALONG = [(0, 3, 6, 0.35), (3, 3, 6, 0.32), (5, 3, 7, 0.75), (6, 3, 7, 0.75), (9, 2, 5, 0.45)]
CREASES_ACROSS = [(2, 0, 5, 0.70), (2, 9, 15, 0.45)]  # (point, from row, to row, how crisp): the brow and the lip of the chin
MASK_TOP, MASK_BOTTOM = 1.945, 1.592


def smoothed(verts, faces, creases, levels, mid=(0, 0, 1.77)):
    """Subdivide a net of control points. Returns points, their normals (away from mid) and faces."""
    bm = bmesh.new()
    vs = [bm.verts.new(v) for v in verts]
    for f in faces:
        bm.faces.new([vs[k] for k in f])
    layer = bm.edges.layers.float.new("crease_edge")
    for (a, c), sharp in creases.items():
        e = bm.edges.get((vs[a], vs[c]))
        if e:
            e[layer] = sharp
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new("net")
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new("net", me)
    bpy.context.collection.objects.link(ob)
    mod = ob.modifiers.new("Smooth", "SUBSURF")
    mod.levels = mod.render_levels = max(1, levels - 1) if FAR else levels
    done = ob.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh()
    out = [v.co.copy() for v in done.vertices], [v.normal.copy() for v in done.vertices], [tuple(q.vertices) for q in done.polygons]
    bpy.data.objects.remove(ob)
    mid = Vector(mid)
    if sum(1 for p, n in zip(out[0], out[1]) if (p - mid).dot(n) > 0) < len(out[0]) / 2:
        out = out[0], [-n for n in out[1]], [tuple(reversed(f)) for f in out[2]]
    return out


def mirrored(rows):
    """The whole net from its left half; rows whose x is 0 are the seam."""
    index, verts = {}, []
    for m in (1, -1):
        for r, row in enumerate(rows):
            for k, (x, y, z) in enumerate(row):
                if m < 0 and x == 0:
                    index[m, r, k] = index[1, r, k]
                    continue
                index[m, r, k] = len(verts)
                verts.append((m * x, y, z))
    faces = []
    for m in (1, -1):
        for r in range(len(rows) - 1):
            for k in range(len(rows[0]) - 1):
                f = [index[m, r, k], index[m, r, k + 1], index[m, r + 1, k + 1], index[m, r + 1, k]]
                faces.append(f if m > 0 else f[::-1])
    return verts, faces, index


def moulded(b, rows, mat, w, mid, along=(), across=(), levels=2, thick=0.0, lining=None, shift=(0, 0, 0)):
    """A moulded shell from a net of its left half. mat and w may be functions of a spot. along: (row, from point, to point, how crisp);
    across: (point, from row, to row, how crisp). thick turns its rims in; lining is what's inside. Returns a tree to lay things on it."""
    from mathutils.bvhtree import BVHTree
    shift = Vector(shift)
    of = mat if callable(mat) else (lambda p: mat)
    on = w if callable(w) else (lambda p: w)
    verts, faces, index = mirrored(rows)
    creases = {}
    for m in (1, -1):
        for r, a, c, sharp in along:
            for k in range(a, c):
                creases[index[m, r, k], index[m, r, k + 1]] = sharp
        for k, a, c, sharp in across:
            for r in range(a, c):
                creases[index[m, r, k], index[m, r + 1, k]] = sharp
    points, normals, quads = smoothed(verts, faces, creases, levels, mid)
    points = [p + shift for p in points]
    outer = [b.vert(p, on(p - shift)) for p in points]
    for f in quads:
        b.face([outer[k] for k in f], [(0, 0)] * len(f), of(sum((points[k] for k in f), Vector()) / len(f) - shift))
    if thick:
        rim = {}
        for a, c in edges_of(quads):
            for k in (a, c):
                if k not in rim:
                    rim[k] = b.vert(points[k] - normals[k] * thick, on(points[k] - shift))
            b.face([outer[a], outer[c], rim[c], rim[a]], [(0, 0)] * 4, of(points[a] - shift), smooth=False)
    if lining and not (FAR and shift.length):  # down inside a skate, nobody sees it from there
        ip, inormals, iq = smoothed(verts, faces, {}, 1, mid)
        inner = [b.vert(p + shift - n * (thick + 0.0015), on(p)) for p, n in zip(ip, inormals)]
        for f in iq:
            b.face([inner[k] for k in reversed(f)], [(0, 0)] * len(f), lining)
    return BVHTree.FromPolygons([tuple(p) for p in points], quads)


def pad(b, centre, size, mat, w, axes, soft=0.72, n=12):
    """A small stuffed block with round edges. axes: side, front, up."""
    side, front, up = (Vector(a) for a in axes)
    sx, sy, sz = (v / 2 for v in size)
    if FAR:
        b.loft([(Vector(centre) + up * (sz * t), side, front, sx * k, sy * k, 0.45, w) for t, k in ((-1, 0.62), (-0.6, 0.98), (0.6, 0.98), (1, 0.62))], mat, n=n)
        return
    b.loft([(Vector(centre) + up * (sz * t), side, front, sx * k, sy * k, 0.45, w) for t, k in ((-1, 0.50), (-0.5 - soft / 2, 0.86), (-soft + 0.12, 0.98), (soft - 0.12, 0.98), (0.5 + soft / 2, 0.86), (1, 0.50))], mat, n=n)


def patch(b, tree, points, w, mat="Palm", lift=0.0014, about=(0, 0, 1.77)):
    """A flat shape laid on a surface: a vent, a badge."""
    def lay(p):
        hit, n, _, _ = tree.find_nearest(p)
        return hit + (n if n.dot(hit - Vector(about)) > 0 else -n) * lift
    pts = [Vector(p) for p in points]
    fine = 1 if FAR else 4
    edge = [a.lerp(c, i / fine) for a, c in zip(pts, pts[1:] + pts[:1]) for i in range(fine)]
    c = sum(pts, Vector()) / len(pts)
    mid = b.vert(lay(c), w)
    rings = [[b.vert(lay(c.lerp(p, f)), w) for p in edge] for f in (0.5, 1.0)]
    for k in range(len(edge)):
        q = (k + 1) % len(edge)
        b.face([mid, rings[0][k], rings[0][q]], [(0, 0)] * 3, mat)
        b.face([rings[0][k], rings[1][k], rings[1][q], rings[0][q]], [(0, 0)] * 4, mat)


def resample(prof, n):
    """A profile (tuples of numbers) as n smooth steps."""
    n = round(n * 0.6) if FAR else n
    q = [prof[0]] + list(prof) + [prof[-1]]
    out = []
    for i in range(n):
        f = i / (n - 1) * (len(prof) - 1)
        k = min(int(f), len(prof) - 2)
        f -= k
        out.append(tuple(0.5 * (2 * c + (d - a) * f + (2 * a - 5 * c + 4 * d - e) * f * f + (3 * c - a - 3 * d + e) * f ** 3) for a, c, d, e in zip(*q[k:k + 4])))
    return out


def mask_uv(p):
    """The mask's sheet: u round it with the front in the middle, v up it."""
    return 0.5 + math.atan2(p.x, -(p.y + 0.012)) / (2 * math.pi), (p.z - MASK_BOTTOM) / (MASK_TOP - MASK_BOTTOM)


def painted(b, points, faces, w):
    vs = [b.vert(p, w) for p in points]
    for f in faces:
        uvs = [mask_uv(points[k]) for k in f]
        if max(u for u, _ in uvs) - min(u for u, _ in uvs) > 0.5:  # across the seam at the back
            uvs = [(u + 1 if u < 0.5 else u, v) for u, v in uvs]
        b.face([vs[k] for k in f], uvs, "Mask")
    return vs


def edges_of(faces):
    """The edges only one face has: the rims."""
    seen = {}
    for f in faces:
        for a, c in zip(f, f[1:] + f[:1]):
            seen[frozenset((a, c))] = None if frozenset((a, c)) in seen else (a, c)
    return [e for e in seen.values() if e]


def shell(b, w):
    from mathutils.bvhtree import BVHTree
    verts, faces, index = mirrored(SHELL)
    creases = {}
    for m in (1, -1):
        for r, a, c, sharp in CREASES_ALONG:
            for k in range(a, c):
                creases[index[m, r, k], index[m, r, k + 1]] = sharp
        for k, a, c, sharp in CREASES_ACROSS:
            for r in range(a, c):
                creases[index[m, r, k], index[m, r + 1, k]] = sharp
    points, normals, quads = smoothed(verts, faces, creases, 2)
    outer = painted(b, points, quads, w)
    # it's 5 mm thick at its rims, and lined with dark foam
    rim = {}
    for a, c in edges_of(quads):
        for k in (a, c):
            if k not in rim:
                rim[k] = b.vert(points[k] - normals[k] * 0.005, w)
        ua, uc = mask_uv(points[a]), mask_uv(points[c])
        b.face([outer[a], outer[c], rim[c], rim[a]], [ua, uc, uc, ua], "Mask", smooth=False)
    ip, inormals, iq = smoothed(verts, faces, {}, 1)
    lining = [b.vert(p - n * 0.0065, w) for p, n in zip(ip, inormals)]
    for f in iq:
        b.face([lining[k] for k in reversed(f)], [(0, 0)] * len(f), "Palm")
    return BVHTree.FromPolygons([tuple(p) for p in points], quads)


def on_shell(tree, m, y, z, off):
    """The spot on the side of the shell at this depth and height, and the way out from there."""
    hit, n, _, _ = tree.ray_cast(Vector((m * 0.4, y, z)), Vector((-m, 0, 0)))
    if hit is None:
        hit, n, _, _ = tree.find_nearest(Vector((m * 0.12, y, z)))
    if n.dot(Vector((m, 0, 0))) < 0:
        n = -n
    return hit + n * off, n


def vent(b, tree, at, w, size, turn=0.0):
    """A hole through the shell: a dark oval with a shallow bevel, laid on its surface."""
    hit, n, _, _ = tree.find_nearest(Vector(at))
    if n.dot(hit - Vector((0, 0, 1.77))) < 0:
        n = -n
    side = Vector((0, 0, 1)).cross(n).normalized()
    up = n.cross(side)
    side, up = side * math.cos(turn) + up * math.sin(turn), up * math.cos(turn) - side * math.sin(turn)
    ring = []
    for k in range(14):
        a = 2 * math.pi * k / 14
        p = hit + side * (size[0] * math.cos(a)) + up * (size[1] * math.sin(a))
        q, qn, _, _ = tree.find_nearest(p)
        ring.append(b.vert(q + n * 0.0006, w))
    mid = b.vert(hit + n * 0.0006, w)
    for k in range(14):
        b.face([mid, ring[k], ring[(k + 1) % 14]], [(0, 0)] * 3, "Palm")


def band(b, points, normals, wide, thick, mat, w, up=None):
    """A flat strap through these points, lying on a surface with these normals."""
    rows = []
    for i, (p, n) in enumerate(zip(points, normals)):
        way = (points[min(i + 1, len(points) - 1)] - points[max(i - 1, 0)]).normalized()
        n = (n - way * n.dot(way)).normalized()
        side = way.cross(n).normalized() * (wide / 2)
        rows.append([b.vert(p + side, w), b.vert(p + side + n * thick, w), b.vert(p - side + n * thick, w), b.vert(p - side, w)])
    for a, c in zip(rows, rows[1:]):
        for k in range(4):
            b.face([a[k], a[(k + 1) % 4], c[(k + 1) % 4], c[k]], [(0, 0)] * 4, mat, smooth=False)
    for r in (rows[0], rows[-1]):
        b.face(r, [(0, 0)] * 4, mat, smooth=False)


def back_plate(b, w):
    """The cap over the back of the head: a net like the shell's, wide in the middle and rounded off top and bottom."""
    rows = []
    for x, front, back, top, bottom in ((0, .048, .1275, 1.912, 1.668), (.030, .049, .124, 1.909, 1.669), (.060, .052, .113, 1.893, 1.673), (.084, .056, .092, 1.866, 1.688), (.096, .060, .070, 1.828, 1.715)):
        row = []
        for k in range(7):
            f = k / 6
            z = top + (bottom - top) * f
            bulge = math.sin(math.pi * (0.12 + 0.80 * f)) ** 0.6
            row.append((x * (1 if k not in (0, 6) else 0.92), front + (back - front) * bulge, z))
        rows.append(row)
    verts, faces, _ = mirrored(rows)
    points, normals, quads = smoothed(verts, faces, {}, 1)
    outer = painted(b, points, quads, w)
    rim = {}
    for a, c in edges_of(quads):
        for k in (a, c):
            if k not in rim:
                rim[k] = b.vert(points[k] - normals[k] * 0.005, w)
        ua, uc = mask_uv(points[a]), mask_uv(points[c])
        b.face([outer[a], outer[c], rim[c], rim[a]], [ua, uc, uc, ua], "Mask", smooth=False)
    from mathutils.bvhtree import BVHTree
    return BVHTree.FromPolygons([tuple(p) for p in points], quads)


# ---- the cage ----

# Measured off a cat-eye cage photographed from the side and from the front. Seen from the side every wire is a straight line;
# seen from the front the frame is flat along the top, straight down the sides and drawn in to a soft point under the mouth.
CAGE_TOP = [(0, -.150, 1.8335), (.025, -.149, 1.8335), (.048, -.1435, 1.8335), (.067, -.1345, 1.8335), (.088, -.112, 1.8335), (.101, -.086, 1.833), (.109, -.050, 1.832), (.1125, -.020, 1.8305)]
CAGE_SIDE = [(.1125, -.020, 1.8305), (.110, -.0245, 1.800), (.107, -.030, 1.770), (.1025, -.0375, 1.726)]
CAGE_LOW = [(.1025, -.0375, 1.726), (.090, -.062, 1.7125), (.0765, -.0855, 1.7025), (.060, -.105, 1.695), (.040, -.1205, 1.690), (.020, -.1285, 1.688), (0, -.1325, 1.6875)]
CAGE_BARS = [
    # over the eyes, then straight back and down to the lower corner
    [(0, -.1515, 1.8052), (.032, -.1500, 1.8045), (.050, -.1460, 1.802), (.072, -.1350, 1.794), (.089, -.1180, 1.782), (.099, -.0960, 1.7665), (.1035, -.0690, 1.7475), (.1025, -.0375, 1.726)],
    # under them, standing out in front of the nose, and up to the top bar
    [(0, -.1565, 1.7465), (.025, -.1525, 1.749), (.049, -.1430, 1.757), (.0735, -.1285, 1.774), (.0865, -.1165, 1.791), (.0945, -.1040, 1.810), (.1005, -.0880, 1.8330)],
    # over the mouth
    [(0, -.1460, 1.7350), (.025, -.1425, 1.732), (.044, -.1310, 1.722), (.055, -.1170, 1.7100), (.0595, -.1050, 1.6960)],
    # under it, and up behind the eye to the top bar
    [(0, -.1375, 1.7070), (.030, -.1300, 1.711), (.050, -.1180, 1.7205), (.076, -.0985, 1.7415), (.093, -.0825, 1.761), (.1035, -.0650, 1.789), (.1100, -.0450, 1.8318)],
    # the bracket under the brow
    [(0, -.1525, 1.8130), (.042, -.1490, 1.8130), (.0505, -.1455, 1.8145), (.057, -.1420, 1.8210), (.0665, -.1350, 1.8335)],
]
CAGE_NOSE = [(.0138, -.1530, 1.8345), (.0088, -.1545, 1.8215), (.0050, -.1555, 1.8100), (.0036, -.1550, 1.8000), (.0036, -.1530, 1.7700), (.0036, -.1500, 1.7370), (.0036, -.1425, 1.7130), (.0036, -.1335, 1.6860)]


def curved(points, steps=8):
    """A smooth line through these points."""
    steps = max(1, steps // 2) if FAR else steps
    q = [Vector(p) for p in points]
    q = [q[0] * 2 - q[1]] + q + [q[-1] * 2 - q[-2]]
    out = []
    for p0, p1, p2, p3 in zip(q, q[1:], q[2:], q[3:]):
        for i in range(steps):
            f = i / steps
            out.append(0.5 * (2 * p1 + (p2 - p0) * f + (2 * p0 - 5 * p1 + 4 * p2 - p3) * f * f + (3 * p1 - p0 - 3 * p2 + p3) * f ** 3))
    return out + [q[-2]]


def cage(b, tree, w):
    thin, thick = 0.0020, 0.0024

    def flip(p, m):
        return Vector((m * p[0], p[1], p[2]))

    def both(points):
        """A line from the middle out, as one wire across both halves."""
        line = curved([flip(p, -1) for p in reversed(points[1:])] + [Vector(p) for p in points])
        return line

    def lying(line, off=0.0046):
        """The same line, kept just off the shell."""
        out = []
        for p in line:
            hit, n, _, _ = tree.find_nearest(p)
            n = n if n.dot(hit - Vector((0, 0.02, 1.77))) > 0 else -n
            out.append(hit + n * off)
        for _ in range(12):  # wire doesn't follow every dip
            out = out[:1] + [(a + c * 2 + d) / 4 for a, c, d in zip(out, out[1:], out[2:])] + out[-1:]
        return out
    b.tube(lying(both(CAGE_TOP), 0.0052), thick, "Cage", w, n=6)
    b.tube(lying(both(CAGE_LOW[::-1])), thick, "Cage", w, n=6)
    for bar in CAGE_BARS:
        line = both(bar)
        for p in line:  # never through the shell
            hit, n, _, _ = tree.find_nearest(p)
            n = n if n.dot(hit - Vector((0, 0.02, 1.77))) > 0 else -n
            short = 0.0040 - (p - hit).dot(n)
            if (p - hit).length < 0.012 and short > 0:
                p += n * short
        b.tube(line, thin, "Cage", w, n=6)
    for m in (1, -1):
        b.tube(lying(curved([flip(p, m) for p in CAGE_SIDE], 4)), thick, "Cage", w, n=6)
        b.tube(curved([flip(p, m) for p in CAGE_NOSE], 4), thick, "Cage", w, n=6)
        # what holds it on: a clip and a screw over the brow and under the lip, and one at each side behind the frame
        for x, y, z, up in ((.026, -.150, 1.8335, 1), (.026, -.127, 1.6885, -1)):
            at = lying([Vector((m * x, y, z))])[0]
            tip = lying([at + Vector((0, 0, up * 0.0125))], 0.0010)[0]
            hit, n, _, _ = tree.find_nearest(tip)
            n = n if n.y < 0 else -n
            b.tube([at + n * 0.001, tip + n * 0.0015], 0.0058, "Steel", w, n=8, squash=0.4)
            b.tube([tip, tip + n * 0.0040], [0.0062, 0.0050], "Steel", w, n=10)
        p, out = on_shell(tree, m, -.0105, 1.8125, 0.0)
        b.tube([p, p + out * 0.0042], [0.0062, 0.0050], "Steel", w, n=10)
        b.tube([p + out * 0.0012, lying([flip((.111, -.0225, 1.8125), m)])[0]], 0.0045, "Steel", w, n=6, squash=0.4)


def mask(b):
    """A modern mask with a cat-eye cage, painted on one sheet (see Kit.Mask in match/core/Design)."""
    w = {"Head": 1}
    tree = shell(b, w)
    plate = back_plate(b, w)
    cage(b, tree, w)
    for m in (1, -1):
        for at, size, turn in (((m * .045, -.068, 1.915), (.0105, .0060), 0), ((m * .080, .0065, 1.912), (.0105, .0075), 0), ((m * .098, -.0405, 1.868), (.0105, .0085), 0),
                               ((m * .13, .034, 1.812), (.0105, .0105), 0), ((m * .13, .0215, 1.762), (.0105, .0105), 0), ((m * .075, -.065, 1.664), (.0100, .0100), 0),
                               ((m * .035, .125, 1.848), (.0085, .0095), 0)):
            vent(b, tree if at[1] < 0.1 else plate, at, w, size, turn)
        # straps: from the temple and from the jaw back to the plate, each through a buckle
        for spots, off in ((((-.020, 1.862), (.000, 1.865), (.022, 1.867), (.046, 1.868)), 0.0012), (((-.058, 1.690), (-.038, 1.689), (-.014, 1.690), (.014, 1.693)), 0.0045)):
            pts, ns = zip(*[on_shell(tree, m, y, z, off) for y, z in spots])
            band(b, list(pts), list(ns), 0.028, 0.003, "Straps", w)
            q, qn = on_shell(tree, m, (spots[1][0] + spots[2][0]) / 2, (spots[1][1] + spots[2][1]) / 2, off + 0.0028)
            band(b, [q + Vector((0, -0.011, 0)), q + Vector((0, -0.0085, 0))], [qn, qn], 0.035, 0.0022, "Eyes", w)
            band(b, [q + Vector((0, 0.0085, 0)), q + Vector((0, 0.011, 0))], [qn, qn], 0.035, 0.0022, "Eyes", w)
        band(b, [Vector((m * .090, .066, 1.858)), Vector((m * .088, .088, 1.850)), Vector((m * .060, .122, 1.822)), Vector((0, .1310, 1.798))], [Vector((m, .3, 0)), Vector((m, 1, 0)), Vector((m * .5, 1, 0)), Vector((0, 1, 0))], 0.028, 0.003, "Straps", w)
        band(b, [Vector((m * .092, .040, 1.694)), Vector((m * .088, .064, 1.698)), Vector((m * .062, .106, 1.708)), Vector((0, .1270, 1.716))], [Vector((m, 0, 0)), Vector((m, .5, 0)), Vector((m * .5, 1, 0)), Vector((0, 1, 0))], 0.026, 0.003, "Straps", w)
    # the strap over the top, down the middle of the plate
    top = [Vector(p) for p in ((0, .016, 1.9470), (0, .046, 1.9465), (0, .076, 1.9440), (0, .096, 1.9150), (0, .125, 1.860), (0, .1315, 1.798), (0, .1275, 1.716))]
    band(b, top, [Vector((0, .1, 1)), Vector((0, .1, 1)), Vector((0, .6, 1)), Vector((0, 1, .8)), Vector((0, 1, .3)), Vector((0, 1, 0)), Vector((0, 1, -.1))], 0.030, 0.003, "Straps", w)
    b.box((0, .028, 1.9515), (0.038, 0.013, 0.006), "Eyes", w)
    # a chin strap
    b.tube([(-.062, -.055, 1.668), (-.050, -.058, 1.636), (0, -.062, 1.618), (.050, -.058, 1.636), (.062, -.055, 1.668)], 0.006, "Palm", w, n=6, squash=0.4)


# ---------------------------------------------------------------- putting them together

def skater():
    rig = skeleton("Skater")

    def wear(b):
        jersey(b)
        pants(b)
        legs(b)
        skates(b)
        gloves(b)
        head(b)
    return rig, *near_and_far("SkaterBody", rig, wear)


def goalie():
    rig = skeleton("Goalie", True)

    def wear(b):
        jersey(b, 1.16, 1.18)
        pants(b, 1.14)
        legs(b)
        skates(b, True)
        goalie_gear(b)
        head(b, True)
    return rig, *near_and_far("GoalieBody", rig, wear)


def near_and_far(name, rig, wear):
    """The same man twice: in full, and lighter for when he's small on the screen (PlayerModel swaps them)."""
    global FAR
    made = []
    for FAR in (False, True):
        b = Body(name + ("Far" if FAR else ""))
        wear(b)
        made.append(b.finish(rig))
    FAR = False
    made[1].hide_render = True
    return made


def export(name, objects):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objects:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, name + ".fbx"), use_selection=True, apply_scale_options="FBX_SCALE_UNITS", axis_forward="-Z", axis_up="Y",
                             add_leaf_bones=False, bake_anim=False, mesh_smooth_type="OFF", use_armature_deform_only=True, bake_space_transform=False)
    tris = [sum(len(p.vertices) - 2 for p in o.data.polygons) for o in objects if o.type == "MESH"]
    print(f"BUILT {name}: {tris} triangles, {[m.name for o in objects if o.type == 'MESH' for m in o.data.materials]}")


def bend(rig, bone, axis, degrees):
    """Turn a bone about a world axis, for the preview."""
    from mathutils import Matrix
    bpy.context.view_layer.update()
    p = rig.pose.bones[bone]
    head_ = p.head.copy()
    p.matrix = Matrix.Translation(head_) @ Matrix.Rotation(math.radians(degrees), 4, Vector(axis)) @ Matrix.Translation(-head_) @ p.matrix
    bpy.context.view_layer.update()


def ready(rig, goalie_=False):
    """Knees and hips bent, arms forward: roughly how he'll stand in the game."""
    knee = 62 if goalie_ else 55
    bend(rig, "Hips", (1, 0, 0), 28)
    bend(rig, "Chest", (1, 0, 0), 8)
    bend(rig, "Head", (1, 0, 0), -30)
    for s, m in (("L", 1), ("R", -1)):
        bend(rig, "Thigh." + s, (1, 0, 0), -28 - 38)
        bend(rig, "Thigh." + s, (0, 1, 0), -m * (18 if goalie_ else 8))
        bend(rig, "Shin." + s, (1, 0, 0), knee)
        bend(rig, "Foot." + s, (1, 0, 0), -(knee - 38))
        bend(rig, "UpperArm." + s, (0, 1, 0), m * 25)
        bend(rig, "UpperArm." + s, (1, 0, 0), -45)
        bend(rig, "Forearm." + s, (1, 0, 0), -40)


def render(path, target, at, size=(900, 1000), lens=55):
    sc = bpy.context.scene
    cam = bpy.data.objects.get("Cam") or bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    if cam.name not in sc.collection.objects:
        sc.collection.objects.link(cam)
    cam.data.lens = lens
    cam.location = at
    cam.rotation_euler = (Vector(target) - Vector(at)).to_track_quat("-Z", "Y").to_euler()
    sc.camera = cam
    sc.render.resolution_x, sc.render.resolution_y = size
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)


def previews(men):
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    sc.cycles.samples = 24
    sc.cycles.use_denoising = True
    world = bpy.data.worlds.new("Sky")
    sc.world = world
    world.use_nodes = True
    sc.view_settings.view_transform = "Standard"
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.75, 0.82, 0.9, 1)
    world.node_tree.nodes["Background"].inputs[1].default_value = 0.5
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy = 2.2
    sun.rotation_euler = (math.radians(40), math.radians(15), math.radians(30))
    sc.collection.objects.link(sun)
    bpy.ops.mesh.primitive_plane_add(size=20)
    ice = bpy.context.object
    m = bpy.data.materials.new("Ice")
    m.use_nodes = True
    m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.8, 0.86, 0.9, 1)
    m.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.3
    ice.data.materials.append(m)
    for (rig, *_), x in zip(men, (-0.75, 0.75)):
        rig.location.x = x
    render(os.path.join(PREVIEW, "rest-front.png"), (0, 0, 0.95), (0, -5.2, 1.5), (1300, 950))
    for name, at in (("quarter", (1.70, -1.85, 1.98)), ("side", (2.95, -0.03, 1.77)), ("front", (0.75, -2.2, 1.80)), ("back", (0.75, 2.2, 1.85))):
        render(os.path.join(PREVIEW, f"mask-{name}.png"), (0.75, -0.03, 1.765), at, (800, 800), 200)
    for (rig, *_), g in zip(men, (False, True)):
        ready(rig, g)
        rig.location.z = -0.0
    bpy.context.view_layer.update()
    for rig, body, _ in men:  # stand them on the ice
        dg = bpy.context.evaluated_depsgraph_get()
        ev = body.evaluated_get(dg)
        low = min((ev.matrix_world @ v.co).z for v in ev.data.vertices)
        rig.location.z -= low
    render(os.path.join(PREVIEW, "ready-front.png"), (0, 0, 0.75), (1.6, -4.6, 1.7), (1300, 950))
    render(os.path.join(PREVIEW, "ready-back.png"), (0, 0, 0.75), (-1.8, 4.6, 1.9), (1300, 950))
    render(os.path.join(PREVIEW, "ready-above.png"), (0, 0, 0.6), (0, 3.2, 5.5), (1300, 950))


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    os.makedirs(OUT, exist_ok=True)
    men = [skater(), goalie()]
    export("Skater", men[0])
    export("Goalie", men[1])
    sticks = [stick("SkaterStick"), stick("GoalieStick", True)]
    for o in sticks:
        export(o.name, [o])
        o.hide_render = True
    if PREVIEW:
        os.makedirs(PREVIEW, exist_ok=True)
        previews(men)


if __name__ == "__main__":
    main()
