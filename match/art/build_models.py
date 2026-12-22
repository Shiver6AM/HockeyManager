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
    b.loft([((0, y, z), X, F, rx, ry, 0.0, w) for z, y, rx, ry in ((1.7135, -0.100, 0.004, 0.004), (1.7165, -0.103, 0.013, 0.012), (1.7225, -0.106, 0.0155, 0.0165), (1.732, -0.106, 0.012, 0.0165), (1.750, -0.103, 0.008, 0.010), (1.772, -0.100, 0.0065, 0.004))], "Skin", n=12)
    for m in (1, -1):
        e = Vector((m * 0.031, -0.1015, 1.768))
        out = Vector((m * 0.16, -1, 0)).normalized()
        across = Vector((0, 0, 1)).cross(out).normalized()
        for size, off, mat in ((0.0135, 0.0, "Eyes"), (0.0062, 0.0042, "Palm")):  # the white, then the iris
            c = e + out * off
            tall = size * (0.55 if mat == "Eyes" else 0.95)
            b.loft([(c + Z * (tall * v), across, out, size * k, 0.0065 * k, 0.0, w) for v, k in ((-1, 0.05), (-0.7, 0.7), (0, 1), (0.7, 0.7), (1, 0.05))], mat, n=10)
        b.tube([(m * 0.013, -0.1125, 1.7830), (m * 0.028, -0.1090, 1.7880), (m * 0.047, -0.0965, 1.7835)], [0.0022, 0.0034, 0.0018], "Palm", w, n=6)
        b.tube([(m * 0.014, -0.1090, 1.7755), (m * 0.031, -0.1040, 1.7775), (m * 0.047, -0.0930, 1.7730)], [0.003, 0.0050, 0.002], "Skin", w, n=6)
    b.tube([(-0.021, -0.1010, 1.6985), (0, -0.1060, 1.6975), (0.021, -0.1010, 1.6985)], [0.0022, 0.0042, 0.0022], "Skin", w, n=6)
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


def smoothed(verts, faces, creases, levels):
    """Subdivide a net of control points. Returns points, their normals and faces."""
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
    mod.levels = mod.render_levels = levels
    done = ob.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh()
    out = [v.co.copy() for v in done.vertices], [v.normal.copy() for v in done.vertices], [tuple(q.vertices) for q in done.polygons]
    bpy.data.objects.remove(ob)
    # normals out from the middle of the head
    mid = Vector((0, 0, 1.77))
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
    for (rig, _), x in zip(men, (-0.75, 0.75)):
        rig.location.x = x
    render(os.path.join(PREVIEW, "rest-front.png"), (0, 0, 0.95), (0, -5.2, 1.5), (1300, 950))
    for name, at in (("quarter", (1.70, -1.85, 1.98)), ("side", (2.95, -0.03, 1.77)), ("front", (0.75, -2.2, 1.80)), ("back", (0.75, 2.2, 1.85))):
        render(os.path.join(PREVIEW, f"mask-{name}.png"), (0.75, -0.03, 1.765), at, (800, 800), 200)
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


if __name__ == "__main__":
    main()
