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

COLOURS = {
    "Jersey": (0.62, 0.03, 0.05), "Pants": (0.03, 0.05, 0.16), "Socks": (0.62, 0.03, 0.05), "Gloves": (0.03, 0.05, 0.16),
    "Helmet": (0.03, 0.05, 0.16), "Visor": (0.55, 0.7, 0.8), "Skin": (0.72, 0.5, 0.38), "Skates": (0.03, 0.03, 0.035),
    "Steel": (0.7, 0.72, 0.75), "Trim": (0.85, 0.85, 0.85), "Pads": (0.85, 0.85, 0.85), "Blocker": (0.85, 0.85, 0.85),
    "Trapper": (0.85, 0.85, 0.85), "Mask": (0.85, 0.85, 0.85), "Cage": (0.6, 0.62, 0.65), "Stick": (0.05, 0.05, 0.05),
    "Tape": (0.8, 0.8, 0.78), "Holders": (0.85, 0.85, 0.85), "Cuffs": (0.62, 0.03, 0.05), "Rolls": (0.03, 0.05, 0.16), "Palm": (0.05, 0.05, 0.055),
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

    def loft(self, rings, mat, area=(0, 0, 1, 1), n=ROUND, cap=(True, True), flip=False, smooth=True, along=None, mid=None):
        """rings: (centre, side axis, front axis, half width, half depth, squareness, weights).
        u starts at the +side and follows the ring by its real length, turned round if need be so that writing on it
        reads from outside. mid: "front" or "side" (+side) puts that in the middle of the area."""
        u0, v0, u1, v1 = area
        loops = []
        length = [0.0]
        for a, b in zip(rings, rings[1:]):
            length.append(length[-1] + max(1e-5, (Vector(b[0]) - Vector(a[0])).length))
        for c, side, front, rx, ry, sq, w in rings:
            c, side, front = Vector(c), Vector(side), Vector(front)
            row = []
            for k in range(n):
                t = 2 * math.pi * k / n
                x, y = math.cos(t), math.sin(t)
                p = 2.0 / (2.0 + 3.0 * sq)  # 0: an ellipse, 1: nearly a box
                x = math.copysign(abs(x) ** p, x)
                y = math.copysign(abs(y) ** p, y)
                row.append(self.vert(c + side * (rx * x) + front * (ry * y), w))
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
            v = v0 if end == 0 else v1
            for k in range(n):
                tri = [mid, ring[(k + 1) % n], ring[k]] if (end == 0) != flip else [mid, ring[k], ring[(k + 1) % n]]
                uu = u0 + (u1 - u0) * (k + 0.5) / n
                self.face(tri, [(uu, v)] * 3, mat, smooth)

    def tube(self, points, radii, mat, weights, n=8, squash=1.0, sq=0.0):
        """A round tube along points (for laces of a cage, a stick, a blade holder)."""
        rings = []
        pts = [Vector(p) for p in points]
        for i, p in enumerate(pts):
            d = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
            side = d.cross(Vector((0, 0, 1)))
            side = Vector((1, 0, 0)) if side.length < 1e-3 else side.normalized()
            front = side.cross(d).normalized()
            r = radii[i] if isinstance(radii, (list, tuple)) else radii
            rings.append((p, side, front, r, r * squash, sq, weights))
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
HIP, KNEE, ANKLE, TOE = Vector((0.105, 0, 0.97)), Vector((0.115, -0.01, 0.56)), Vector((0.115, 0.01, 0.17)), Vector((0.115, -0.17, 0.09))


def mirror(p):
    return Vector((-p[0], p[1], p[2]))


def skeleton(name):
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
        bone("Forearm." + s, side(ELBOW), side(WRIST), "UpperArm." + s)
        bone("Hand." + s, side(WRIST), side(WRIST + ARM * 0.16), "Forearm." + s)
        bone("Thigh." + s, side(HIP), side(KNEE), "Hips")
        bone("Shin." + s, side(KNEE), side(ANKLE), "Thigh." + s)
        bone("Foot." + s, side(ANKLE), side(TOE), "Shin." + s)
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

def jersey(b, wide=1.0, deep=1.0):
    # hem to collar: height, half width, half depth, how far forward, squareness
    prof = [
        (0.835, 0.236, 0.186, 0.000, 0.25), (0.850, 0.250, 0.200, 0.000, 0.25), (0.92, 0.244, 0.194, 0.004, 0.25),
        (1.00, 0.226, 0.176, 0.006, 0.25), (1.10, 0.224, 0.172, 0.010, 0.25), (1.20, 0.232, 0.174, 0.012, 0.28),
        (1.30, 0.245, 0.178, 0.012, 0.32), (1.40, 0.256, 0.176, 0.008, 0.36), (1.47, 0.254, 0.164, 0.004, 0.34),
        (1.515, 0.236, 0.146, 0.000, 0.25), (1.555, 0.186, 0.122, -0.004, 0.12), (1.595, 0.116, 0.096, -0.004, 0.0),
        (1.630, 0.086, 0.084, -0.002, 0.0), (1.622, 0.072, 0.070, -0.002, 0.0),
    ]
    rings = [((0, -y, z), X, F, w * wide, d * deep, sq, spine(z)) for z, w, d, y, sq in prof]
    # the hem hangs with the legs a little, so a bent hip doesn't cut through it
    for i, share in ((0, 0.35), (1, 0.32), (2, 0.18)):
        c, s, f, w, d, sq, _ = rings[i]
        rings[i] = (c, s, f, w, d, sq, {"Hips": 1 - share, "Thigh.L": share / 2, "Thigh.R": share / 2})
    along = [(z - 0.835) / (1.630 - 0.835) for z, *_ in prof]
    b.loft(rings, "Jersey", area=(0, 0, 1, 0.6), cap=(False, False), along=along, n=32)

    for s, m, u in (("L", 1, 0.0), ("R", -1, 0.5)):
        side = lambda p: Vector(p) if m > 0 else mirror(p)
        d = side(ARM)
        up = side(Vector((math.cos(math.radians(45)), 0, math.sin(math.radians(45)))))
        # distance down the arm, radius across, radius front to back
        prof = [(-0.12, 0.050, 0.080), (-0.07, 0.078, 0.104), (0.0, 0.098, 0.116), (0.07, 0.103, 0.112), (0.16, 0.097, 0.101), (0.24, 0.094, 0.098),
                (0.30, 0.097, 0.100), (0.36, 0.092, 0.094), (0.44, 0.086, 0.088), (0.49, 0.085, 0.088), (0.505, 0.084, 0.087), (0.50, 0.060, 0.060)]
        rings = []
        for t, r, q in prof:
            if t < 0.02:
                w = blend((t + 0.12) / 0.16, "Shoulder." + s, "UpperArm." + s)
            elif t < 0.20:
                w = {"UpperArm." + s: 1}
            elif t < 0.40:
                w = blend((t - 0.20) / 0.20, "UpperArm." + s, "Forearm." + s)
            else:
                w = {"Forearm." + s: 1}
            rings.append((side(SHOULDER) + d * t, up, F, r * wide, q * wide, 0.12, w))
        rings.reverse()
        along = [(0.505 - t) / 0.625 for t, *_ in reversed(prof)]
        b.loft(rings, "Jersey", area=(u, 0.62, u + 0.5, 1.0), along=[max(0, a) for a in along], flip=m > 0, n=24, cap=(False, True), mid="side")


def pants(b, wide=1.0):
    rings = [((0, 0, z), X, F, w * wide, d * wide, 0.3, {"Hips": 1}) for z, w, d in ((0.99, 0.150, 0.105), (0.97, 0.180, 0.125), (0.93, 0.202, 0.150), (0.88, 0.205, 0.163))]
    b.loft(rings, "Pants", area=(0, 0.7, 1, 1), n=28)
    for s, m in (("L", 1), ("R", -1)):
        prof = [(0.97, 0.090, 0.110, 0.0), (0.92, 0.114, 0.142, 0.15), (0.84, 0.124, 0.152, 0.5), (0.76, 0.122, 0.144, 0.9), (0.68, 0.116, 0.134, 1.0), (0.625, 0.111, 0.126, 1.0), (0.632, 0.09, 0.10, 1.0)]
        rings = [((m * (0.103 + (0.99 - z) * 0.03) * wide, -0.004, z), X * m, F, w * wide, d * wide, 0.3, {"Hips": 1 - k, "Thigh." + s: k}) for z, w, d, k in prof]
        rings.reverse()
        b.loft(rings, "Pants", area=(0, 0, 1, 0.7), n=20, mid="side")


def legs(b):
    """Socks over shin pads: the kneecap stands out, the calf is full."""
    for s, m in (("L", 1), ("R", -1)):
        prof = [(0.70, 0.078, 0.080, 0.000, 0.0), (0.64, 0.080, 0.086, 0.008, 0.2), (0.59, 0.078, 0.092, 0.016, 0.45), (0.55, 0.075, 0.092, 0.018, 0.65), (0.50, 0.072, 0.084, 0.010, 0.9),
                (0.43, 0.073, 0.083, 0.000, 1.0), (0.36, 0.069, 0.079, -0.002, 1.0), (0.28, 0.060, 0.070, -0.002, 1.0), (0.225, 0.054, 0.066, 0.0, 1.0)]
        rings = [((m * 0.115, -y, z), X * m, F, w, d, 0.15, {"Thigh." + s: 1 - k, "Shin." + s: k}) for z, w, d, y, k in prof]
        rings.reverse()
        b.loft(rings, "Socks", n=20, mid="front")


def skates(b):
    for s, m in (("L", 1), ("R", -1)):
        foot, shin = {"Foot." + s: 1}, {"Foot." + s: 0.7, "Shin." + s: 0.3}
        x = m * 0.115
        # the boot: ankle down to the sole, then forward to the toe cap
        b.loft([((x, 0.012, z), X * m, F, w * 1.12, d * 1.05, 0.2, k) for z, w, d, k in
                ((0.27, 0.050, 0.064, shin), (0.262, 0.057, 0.072, shin), (0.21, 0.055, 0.072, shin), (0.16, 0.050, 0.076, foot), (0.12, 0.047, 0.086, foot), (0.085, 0.044, 0.092, foot))], "Skates", n=18)
        b.loft([((x, y, z), X * m, Z, w * 1.12, h * 1.08, 0.35, foot) for y, z, w, h in
                ((0.092, 0.118, 0.030, 0.030), (0.070, 0.118, 0.042, 0.042), (0.0, 0.122, 0.046, 0.046), (-0.07, 0.118, 0.048, 0.044), (-0.13, 0.112, 0.047, 0.038), (-0.175, 0.106, 0.036, 0.030), (-0.192, 0.104, 0.018, 0.016))], "Skates", n=18)
        b.loft([((x, y, z), X * m, Z, w * 1.12, h * 1.08, 0.4, foot) for y, z, w, h in ((-0.115, 0.113, 0.049, 0.040), (-0.15, 0.109, 0.045, 0.036), (-0.182, 0.106, 0.032, 0.026), (-0.196, 0.104, 0.014, 0.012))], "Holders", n=18)
        # holder and runner
        b.box((x, 0.045, 0.062), (0.022, 0.07, 0.040), "Holders", foot)
        b.box((x, -0.105, 0.062), (0.022, 0.08, 0.040), "Holders", foot)
        b.box((x, -0.03, 0.046), (0.012, 0.25, 0.016), "Holders", foot)
        b.loft([((x, y, z), X * m, Z, 0.0030, h, 0.6, foot) for y, z, h in
                ((0.115, 0.034, 0.006), (0.095, 0.022, 0.017), (0.05, 0.020, 0.020), (-0.10, 0.020, 0.020), (-0.155, 0.023, 0.017), (-0.182, 0.036, 0.006))], "Steel", n=8)


def head(b, goalie=False):
    w = {"Head": 1}
    b.loft([((0, 0.0, z), X, F, r, r, 0, k) for z, r, k in ((1.56, 0.066, {"Neck": 1}), (1.62, 0.060, {"Neck": 1}), (1.70, 0.058, w))], "Skin", n=16, cap=(False, False))
    prof = [(1.655, 0.030, 0.036, 0.040), (1.665, 0.044, 0.056, 0.034), (1.69, 0.060, 0.080, 0.018), (1.73, 0.071, 0.092, 0.008), (1.78, 0.076, 0.096, 0.004), (1.83, 0.075, 0.094, 0.0), (1.88, 0.060, 0.075, -0.004), (1.905, 0.030, 0.038, -0.004)]
    b.loft([((0, -0.012 - y, z), X, F, rx, ry, 0.08, w) for z, rx, ry, y in prof], "Skin", n=20)
    b.tube([(0, -0.103, 1.755), (0, -0.122, 1.735), (0, -0.112, 1.722)], [0.007, 0.012, 0.009], "Skin", w)
    if goalie:
        return
    # a two-piece helmet: low at the back and ears, open at the brow
    shell = [(1.915, 0.034, 0.044, -0.008), (1.910, 0.056, 0.072, -0.007), (1.893, 0.078, 0.098, -0.006), (1.862, 0.093, 0.117, -0.004), (1.825, 0.099, 0.124, -0.003), (1.800, 0.100, 0.125, -0.002), (1.793, 0.095, 0.120, -0.002)]
    rings = [((0, -0.012 - y, z), X, F, rx, ry, 0.2, w) for z, rx, ry, y in shell]
    rings.reverse()
    b.loft(rings, "Helmet", n=24)
    # back and sides
    n = 24
    for lo, hi in (((1.700, 0.090, 0.112), (1.812, 0.100, 0.125)),):
        rows = []
        for z, rx, ry in ((lo[0], lo[1] * 0.92, lo[2] * 0.92), lo, (1.76, 0.099, 0.123), hi):
            row = []
            for k in range(n // 2 + 5):
                t = math.pi * (1 - 2 / (n // 2) * 1.0) + math.pi * (1 + 4 / (n // 2)) * k / (n // 2 + 4)
                row.append(b.vert((rx * math.cos(t), -0.010 - ry * math.sin(t), z + 0.03 * max(0, math.sin(t))), w))
            rows.append(row)
        for i in range(len(rows) - 1):
            for k in range(len(rows[0]) - 1):
                b.face([rows[i][k], rows[i][k + 1], rows[i + 1][k + 1], rows[i + 1][k]], [(k / 16, i / 6), ((k + 1) / 16, i / 6), ((k + 1) / 16, (i + 1) / 6), (k / 16, (i + 1) / 6)], "Helmet")
    b.box((0, 0.012, 1.915), (0.05, 0.13, 0.012), "Helmet", w)
    for m in (1, -1):
        b.box((m * 0.093, -0.02, 1.765), (0.018, 0.05, 0.06), "Holders", w)
        b.tube([(m * 0.088, -0.035, 1.75), (m * 0.066, -0.055, 1.69), (0, -0.07, 1.655)], 0.004, "Palm", w, n=6)
    visor(b, w)


def visor(b, w):
    rows = []
    n = 14
    for z, r, y in ((1.812, 0.128, 0.0), (1.775, 0.133, 0.004), (1.738, 0.134, 0.006), (1.722, 0.132, 0.006)):
        row = []
        for k in range(n + 1):
            t = math.radians(22 + 136 * k / n)
            row.append(b.vert((0.80 * r * math.cos(t), -0.014 - y - r * math.sin(t), z), w))
        rows.append(row)
    for i in range(len(rows) - 1):
        for k in range(n):
            b.face([rows[i][k], rows[i][k + 1], rows[i + 1][k + 1], rows[i + 1][k]], [(0, 0)] * 4, "Visor")


def hand_axes(m):
    side = (lambda p: Vector(p)) if m > 0 else mirror
    d = side(ARM)
    up = side(Vector((math.cos(math.radians(45)), 0, math.sin(math.radians(45)))))
    return side, d, up


def gloves(b, sides=("L", "R")):
    """A flared cuff, a padded back of the hand and rolls over the curled fingers."""
    for s in sides:
        m = 1 if s == "L" else -1
        side, d, up = hand_axes(m)
        w, cuff = {"Hand." + s: 1}, {"Hand." + s: 0.45, "Forearm." + s: 0.55}
        at = side(WRIST)
        rings = [(at + d * t, up, F, r, q, 0.35, k) for t, r, q, k in
                 ((-0.095, 0.050, 0.054, cuff), (-0.09, 0.062, 0.066, cuff), (-0.04, 0.066, 0.070, cuff), (0.0, 0.050, 0.058, w), (0.03, 0.048, 0.062, w), (0.08, 0.050, 0.064, w), (0.115, 0.046, 0.060, w), (0.13, 0.034, 0.048, w))]
        b.loft(rings[:4], "Cuffs", n=18, cap=(True, False))
        b.loft(rings[3:], "Gloves", n=18, cap=(False, True))
        for t in (0.012, 0.046, 0.080):  # rolls across the back of the hand
            b.box(at + d * (t + 0.008) + up * 0.046, (0.030, 0.108, 0.028), "Rolls", w, axes=(up, F, d), round_=0.45)
        b.box(at + d * 0.115 + up * 0.012 , (0.072, 0.112, 0.040), "Rolls", w, axes=(up, F, d), round_=0.5)
        b.tube([at + d * 0.03 + F * 0.055, at + d * 0.07 + F * 0.078 - up * 0.015, at + d * 0.10 + F * 0.070 - up * 0.035], [0.022, 0.024, 0.018], "Gloves", w, n=10)


def stick(name, goalie=False):
    """Along -Y from the butt end (0,0,0) to the heel; the blade runs on from there toward +X at its lie (48 degrees); metres."""
    b = Body(name)
    none = {}
    long = 1.36 if not goalie else 1.18
    b.vert = lambda at, weights: b.bm.verts.new(at)
    if goalie:
        b.loft([((0, -y, 0), X, Z, w, 0.012, 0.8, none) for y, w in ((0, 0.013), (0.62, 0.013), (0.66, 0.040), (0.70, 0.044), (1.16, 0.044), (long, 0.040))], "Stick", n=12)
    else:
        b.loft([((0, -y, 0), X, Z, 0.0115, 0.015, 0.8, none) for y in (0, 0.3, 0.8, 1.25, long)], "Stick", n=12)
    b.loft([((0, -y, 0), X, Z, w, w * 1.15, 0.5, none) for y, w in ((-0.012, 0.012), (-0.008, 0.019), (0.03, 0.019), (0.035, 0.015), (0.17, 0.015))], "Tape", n=12)
    size = 0.30 if not goalie else 0.38
    tall = 0.036 if not goalie else 0.044
    lie = math.radians(48)
    toe = Vector((math.sin(lie), -math.cos(lie), 0))  # flat on the ice when the shaft stands at its lie
    up_ = Vector((math.cos(lie), math.sin(lie), 0))
    heel = Vector((0, -long, 0))
    rings = []
    for k in range(9):
        t = k / 8
        curve = 0.035 * t * t
        h = tall * (1.0 if t < 0.85 else 1.0 - 0.5 * ((t - 0.85) / 0.15) ** 2)
        rings.append((heel + toe * (size * t - 0.012) + up_ * (h - tall) * 0.6 + Z * (curve * (1 if not goalie else 0.7)), up_, Z, h, 0.0045, 0.8, none))
    b.loft(rings[:3], "Stick", n=12)
    b.loft([(c, s, f, w * 1.03, d * 1.5, q, k) for c, s, f, w, d, q, k in rings[2:]], "Tape", n=12)
    return b.finish(None)


# ---------------------------------------------------------------- goalie gear

def goalie_gear(b):
    for s, m in (("L", 1), ("R", -1)):
        shin, thigh, foot = {"Shin." + s: 1}, {"Thigh." + s: 0.75, "Shin." + s: 0.25}, {"Foot." + s: 0.35, "Shin." + s: 0.65}
        x = m * 0.125
        # the leg pad: a tall flat face bent at the knee, rolls outside, a thigh rise on top
        prof = [(0.135, 0.120, 0.045, 0.135, foot), (0.15, 0.136, 0.060, 0.132, foot), (0.22, 0.142, 0.062, 0.115, shin), (0.42, 0.142, 0.062, 0.110, shin), (0.52, 0.146, 0.066, 0.125, shin),
                (0.60, 0.146, 0.066, 0.130, {"Shin." + s: 0.6, "Thigh." + s: 0.4}), (0.72, 0.136, 0.056, 0.135, thigh), (0.83, 0.122, 0.044, 0.138, thigh), (0.85, 0.10, 0.03, 0.138, thigh)]
        b.loft([((x, -y, z), X * m, F, w, d, 0.75, k) for z, w, d, y, k in prof], "Pads", n=24, mid="front")
        for z, t in ((0.47, 0.045), (0.55, 0.045), (0.63, 0.040)):
            k = shin if z < 0.5 else {"Shin." + s: 0.5, "Thigh." + s: 0.5}
            b.box((x, -0.185, z), (0.25, 0.035, t), "Trim", k, round_=0.5)
        b.box((x + m * 0.135, -0.125, 0.33), (0.035, 0.11, 0.44), "Trim", shin, round_=0.5)
    # blocker on the right hand, trapper on the left (mirrored in the game for one who catches right)
    side, d, up = hand_axes(-1)
    at = side(WRIST)
    w = {"Hand.R": 0.7, "Forearm.R": 0.3}
    b.box(at + d * 0.00 + up * 0.085, (0.20, 0.045, 0.38), "Blocker", w, axes=(F, up, -d), round_=0.4, mid="front")
    b.box(at + d * 0.10 + up * 0.112, (0.02, 0.16, 0.06), "Trim", w, axes=(up, F, d), round_=0.5)
    b.box(at - d * 0.12 + up * 0.112, (0.02, 0.16, 0.05), "Trim", w, axes=(up, F, d), round_=0.5)
    gloves(b, ("R",))
    side, d, up = hand_axes(1)
    at = side(WRIST)
    w = {"Hand.L": 1}
    cuff = {"Hand.L": 0.5, "Forearm.L": 0.5}
    b.loft([(at + d * t, up, F, r, q, 0.4, cuff) for t, r, q in ((-0.14, 0.060, 0.095), (-0.13, 0.078, 0.112), (-0.03, 0.070, 0.105), (0.02, 0.055, 0.09))], "Cuffs", n=18)
    # the pocket: a deep dish opening forward
    rows = []
    c = at + d * 0.10
    for r, deep in ((0.150, 0.0), (0.156, 0.02), (0.140, 0.065), (0.10, 0.098), (0.05, 0.112), (0.004, 0.116)):
        rows.append([b.vert(c + d * (r * 1.12 * math.cos(2 * math.pi * k / 22)) + up * (r * math.sin(2 * math.pi * k / 22)) - F * (deep - 0.04), w) for k in range(22)])
    for i in range(len(rows) - 1):
        for k in range(22):
            q = [rows[i][k], rows[i][(k + 1) % 22], rows[i + 1][(k + 1) % 22], rows[i + 1][k]]
            # laid flat, as you look at the back of the glove, with the fingers at the top
            uv = [(0.5 - (v.co - c).dot(up) / 0.32, 0.5 + (v.co - c).dot(d) / 0.36) for v in q]
            b.face(q, uv, "Trapper")
    inner = [[b.vert(v.co + F * 0.012 + (c - v.co) * 0.10, w) for v in row] for row in rows]
    for i in range(len(rows) - 1):
        for k in range(22):
            b.face([inner[i][k], inner[i + 1][k], inner[i + 1][(k + 1) % 22], inner[i][(k + 1) % 22]], [(0, 0)] * 4, "Palm")
    b.tube([c + d * (0.168 * math.cos(2 * math.pi * k / 22)) + up * (0.150 * math.sin(2 * math.pi * k / 22)) + F * 0.04 for k in range(23)], 0.016, "Cuffs", w, n=8)
    mask(b)


def mask(b):
    w = {"Head": 1}
    # a shell round the whole head, coming to a chin, with the face cut out behind a cage
    prof = [(1.640, 0.050, 0.070, 0.030), (1.655, 0.074, 0.100, 0.028), (1.69, 0.094, 0.124, 0.020), (1.74, 0.106, 0.138, 0.010), (1.79, 0.110, 0.142, 0.004), (1.84, 0.108, 0.136, 0.000), (1.885, 0.092, 0.114, -0.002), (1.915, 0.062, 0.076, -0.004), (1.927, 0.024, 0.030, -0.004)]
    n = 32
    rows = []
    for z, rx, ry, y in prof:
        rows.append([b.vert((rx * math.cos(2 * math.pi * k / n), -0.012 - y - ry * math.sin(2 * math.pi * k / n), z), w) for k in range(n)])

    def hole(i, k):
        t = 2 * math.pi * (k + 0.5) / n
        return i in (2, 3, 4) and math.sin(t) > (0.62 if i == 4 else 0.55)
    for i in range(len(rows) - 1):
        for k in range(n):
            if hole(i, k):
                continue
            ua, ub = 0.75 - k / n, 0.75 - (k + 1) / n
            if ub < -1e-6:
                ua, ub = ua + 1, ub + 1
            va, vb = ((prof[j][0] - prof[0][0]) / (prof[-1][0] - prof[0][0]) for j in (i, i + 1))
            b.face([rows[i][k], rows[i][(k + 1) % n], rows[i + 1][(k + 1) % n], rows[i + 1][k]], [(ua, va), (ub, va), (ub, vb), (ua, vb)], "Mask")
    b.face(list(reversed(rows[-1])), [(0.5, 1)] * n, "Mask")

    def on(t, z, out=0.012):
        for (za, rxa, rya, ya), (zb, rxb, ryb, yb) in zip(prof, prof[1:]):
            if za <= z <= zb:
                f = (z - za) / (zb - za)
                rx, ry, y = rxa + (rxb - rxa) * f, rya + (ryb - rya) * f, ya + (yb - ya) * f
                return ((rx + out * 0.4) * math.cos(t), -0.012 - y - (ry + out) * math.sin(t), z)
    for z in (1.705, 1.735, 1.765, 1.795, 1.825):
        b.tube([on(math.radians(28 + 124 * k / 12), z) for k in range(13)], 0.0035, "Cage", w, n=6)
    for t in (50, 72, 90, 108, 130):
        b.tube([on(math.radians(t), 1.685 + 0.155 * k / 6) for k in range(7)], 0.0035, "Cage", w, n=6)


# ---------------------------------------------------------------- putting them together

def skater():
    rig = skeleton("Skater")
    b = Body("SkaterBody")
    jersey(b)
    pants(b)
    legs(b)
    skates(b)
    gloves(b)
    head(b)
    return rig, b.finish(rig)


def goalie():
    rig = skeleton("Goalie")
    b = Body("GoalieBody")
    jersey(b, 1.16, 1.18)
    pants(b, 1.14)
    legs(b)
    skates(b)
    goalie_gear(b)
    head(b, True)
    return rig, b.finish(rig)


def export(name, objects):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objects:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, name + ".fbx"), use_selection=True, apply_scale_options="FBX_SCALE_UNITS", axis_forward="-Z", axis_up="Y",
                             add_leaf_bones=False, bake_anim=False, mesh_smooth_type="OFF", use_armature_deform_only=True, bake_space_transform=False)
    tris = sum(len(p.vertices) - 2 for o in objects if o.type == "MESH" for p in o.data.polygons)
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


def render(path, target, at, size=(900, 1000)):
    sc = bpy.context.scene
    cam = bpy.data.objects.get("Cam") or bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    if cam.name not in sc.collection.objects:
        sc.collection.objects.link(cam)
    cam.data.lens = 55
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
    for (rig, _), x in zip(men, (-0.75, 0.75)):
        rig.location.x = x
    render(os.path.join(PREVIEW, "rest-front.png"), (0, 0, 0.95), (0, -5.2, 1.5), (1300, 950))
    for (rig, _), g in zip(men, (False, True)):
        ready(rig, g)
        rig.location.z = -0.0
    bpy.context.view_layer.update()
    for rig, body in men:  # stand them on the ice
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


main()
