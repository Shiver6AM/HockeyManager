"""
Heads, eyes, hair and beards for the players, as one file the game reads (Resources/People/People.bytes) and the pictures that go on them.

    blender -b -P match/art/build_people.py -- <out dir> [all | meshes | pictures]

The head comes from the formula in head.py. Hair is strands grown out of it one step at a time: each leans the way it's combed, hangs, curls,
is kept off the skin, and is kept inside the helmet or the goalie's mask until it comes out underneath. Each strand is drawn as a narrow
ribbon with a lock of fine hairs painted on it.

Lengths here are millimetres in the head's own space (x to his right, y the way he faces, z up, the middle level with his pupils); the file
is in metres in the player's space as Unity has it (x right, y up, z forward).
"""
import gzip
import math
import os
import struct
import sys
import time
from concurrent.futures import ThreadPoolExecutor

import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import build_heads as BH  # noqa: E402
import build_models as BM  # noqa: E402
import head as H  # noqa: E402

UP, OUT = 1.770, .015  # where the middle of his head is on the man: how high, and how far forward
POOL = ThreadPoolExecutor(10)
f32 = np.float32


def spread_out(fn, p, size=60000):
    """fn over many points, on all the cores."""
    n = p.shape[0]
    parts = list(POOL.map(lambda a: fn(p[a:a + size]), range(0, n, size)))
    return np.concatenate(parts)


def far(p):
    """How far from the skin (N x 3)."""
    return spread_out(lambda q: H.head([q[:, 0], q[:, 1], q[:, 2]], eyes=False), p.astype(f32))


def out_of(p, e=.35):
    """Which way is out from the skin."""
    g = np.stack([far(p + np.eye(3, dtype=f32)[k] * e) - far(p - np.eye(3, dtype=f32)[k] * e) for k in range(3)], -1)
    return g / np.maximum(np.linalg.norm(g, axis=1, keepdims=True), 1e-6)


class Near:
    """The same distances off a grid, for growing hair: a hundred times quicker, and good to a tenth of a millimetre or so."""
    LO, MM, N = np.array([-150.0, -170, -230]), 2.0, (151, 171, 186)
    grid = None

    @classmethod
    def far(cls, p):
        if cls.grid is None:
            ax = [cls.LO[k] + cls.MM * np.arange(cls.N[k]) for k in range(3)]
            cls.grid = far(np.stack(np.meshgrid(*ax, indexing="ij"), -1).reshape(-1, 3)).reshape(cls.N)
        q = np.clip((p - cls.LO) / cls.MM, 0, np.array(cls.N) - 1.001)
        i = q.astype(int)
        f = (q - i).astype(f32)
        g, (a, b, c), (x, y, z) = cls.grid, i.T, f.T
        lo = (g[a, b, c] * (1 - x) + g[a + 1, b, c] * x) * (1 - y) + (g[a, b + 1, c] * (1 - x) + g[a + 1, b + 1, c] * x) * y
        hi = (g[a, b, c + 1] * (1 - x) + g[a + 1, b, c + 1] * x) * (1 - y) + (g[a, b + 1, c + 1] * (1 - x) + g[a + 1, b + 1, c + 1] * x) * y
        return lo * (1 - z) + hi * z

    @classmethod
    def out(cls, p, e=1.5):
        step = np.eye(3, dtype=f32) * e
        return unit(np.stack([cls.far(p + step[k]) - cls.far(p - step[k]) for k in range(3)], -1))


def unit(v):
    return v / np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-6)


# ---------------------------------------------------------------- the sheet his face is painted on

def axis(z):
    """The line the sheet is wrapped round: up through his head, leaning back down the neck."""
    return -28 * H.step(-60, -200, z)


def to_sheet(p):
    x, y, z = p.T
    turn = np.arctan2(x, y - axis(z)) / np.pi  # -1 to 1, his face at nought
    u = .5 + .5 * (turn + .30 * np.sin(np.pi * turn) / np.pi) / 1.0
    flat = np.hypot(x, y)
    v = np.where(z > 0, .62 + .38 * np.arctan2(z, flat) / (np.pi / 2), .62 * (1 + z / 215))
    return np.stack([u, v], -1)


def from_sheet(n):
    """For every spot on an n x n sheet: the skin there, and whether there is any."""
    u, v = np.meshgrid((np.arange(n) + .5) / n, (np.arange(n) + .5) / n)
    u, v = u.ravel(), v.ravel()
    t = np.linspace(-1, 1, 4001)
    turn = np.interp(u, .5 + .5 * (t + .30 * np.sin(np.pi * t) / np.pi), t) * np.pi
    up = np.clip((v - .62) / .38, 0, 1) * np.pi / 2
    z0 = np.minimum(v / .62 - 1, 0) * 215
    way = np.stack([np.sin(turn) * np.cos(up), np.cos(turn) * np.cos(up), np.sin(up)], -1).astype(f32)
    base = np.stack([0 * z0, axis(z0), z0], -1).astype(f32)
    r = np.full(len(u), 150, f32)
    for _ in range(16):
        d = far(base + way * r[:, None])
        r = np.clip(r - d * .82, 5, 170)
        if np.abs(d).max() < .15:
            break
    return base + way * r[:, None]


# ---------------------------------------------------------------- meshes

class Out:
    """Collects meshes and writes them."""

    def __init__(self):
        self.all = []

    def add(self, name, at, normal, uv, colour, tangent, tris, shapes=None):
        def turned(v):
            return np.stack([v[:, 0], v[:, 2], v[:, 1]], -1)  # to Unity's axes
        place = turned(at) / 1000 + np.array([0, UP, OUT])
        self.all.append((name, place, turned(normal), uv, colour, turned(tangent), np.asarray(tris)[:, ::-1], [(k, turned(d) / 1000, turned(dn)) for k, d, dn in shapes or []]))
        print(f"MADE {name}: {len(at)} corners, {len(tris)} triangles", flush=True)

    def write(self, path):
        self.all.sort(key=lambda m: m[0])
        b = bytearray(struct.pack("<ii", 0x4C504548, len(self.all)))
        for name, at, normal, uv, colour, tangent, tris, shapes in self.all:
            n = name.encode()
            b += struct.pack("<i", len(n)) + n + struct.pack("<iii", len(at), len(tris), len(shapes))
            low, size = at.min(0), at.max(0) - at.min(0)
            b += low.astype("<f4").tobytes() + size.astype("<f4").tobytes() + np.round((at - low) / size * 65535).astype("<u2").tobytes()
            b += np.round(np.clip(normal, -1, 1) * 127).astype("i1").tobytes() + np.round(np.clip(uv, 0, 1.99) * 32768).astype("<u2").tobytes()
            b += np.round(np.clip(colour, 0, 1) * 255).astype("u1").tobytes() + np.round(np.clip(tangent, -1, 1) * 127).astype("i1").tobytes() + tris.astype("<i4").tobytes()
            for k, d, dn in shapes:
                k = k.encode()
                moved = np.nonzero(np.abs(d).max(1) > (2e-5 if name.startswith("Head") else 3e-4))[0]
                b += struct.pack("<i", len(k)) + k + struct.pack("<i", len(moved)) + moved.astype("<i4").tobytes()
                b += np.round(np.clip(d[moved], -.03, .03) * 1e6).astype("<i2").tobytes() + np.round(np.clip(dn[moved], -1, 1) * 127).astype("i1").tobytes()
        with open(path, "wb") as f:
            f.write(gzip.compress(bytes(b), 6, mtime=0))
        print("WROTE", path, os.path.getsize(path) // 1024, "KB")


def bent(p, normal, names):
    """How each way a face can differ moves these points, and turns their normals."""
    out = []
    q = [p[:, k] for k in range(3)]
    for k in names:
        fn = H.SHAPES[k]
        d = fn(q)
        if np.abs(d).max() < .02:
            continue
        # The normal turns by the inverse of how the space is stretched there.
        j = np.stack([(fn([p[:, m] + (.5 if m == a else 0) for m in range(3)]) - fn([p[:, m] - (.5 if m == a else 0) for m in range(3)])) for a in range(3)], -1) + np.eye(3)
        bent_n = unit(np.linalg.solve(np.swapaxes(j, 1, 2), normal[..., None])[..., 0])
        out.append((k, d.astype(f32), bent_n - normal))
    return out


def hollow(p, n):
    """How shut in a spot is: 1 in the open, less in the corner of an eye or behind an ear."""
    o = np.ones(len(p), f32)
    for reach, w in ((3, .35), (8, .35), (18, .30)):
        o -= w * np.clip(1 - far(p + n * reach) / reach, 0, 1)
    return np.clip(o, 0, 1)


def head_mesh(out):
    t0 = time.time()
    fine = BH.mesh_of(lambda p: H.head(p, H.Face(), eyes=False), (-105, -125, -216), (105, 125, 122), 1.0, "Fine")
    print("fine", len(fine.data.vertices), round(time.time() - t0, 1))
    p = np.empty(len(fine.data.vertices) * 3, f32)
    fine.data.vertices.foreach_get("co", p)
    p = p.reshape(-1, 3) * 1000
    # Keep more of it where it matters: eyes, nose, mouth, ears; less over the top and down the neck.
    q = [p[:, k] for k in range(3)]
    care = .17 + .83 * np.maximum.reduce([H.gauss(q, (32, 84, 0), (20, 22, 13)), H.gauss(q, (0, 104, -38), (22, 26, 20)), H.gauss(q, (0, 94, -73), (34, 26, 15)), .75 * H.gauss(q, (82, -16, -18), (20, 26, 40))])
    care = np.maximum(care, .30 * H.gauss(q, (0, 70, -50), (75, 60, 75), False))
    for name, size in (("Head", 20000), ("HeadFar", 1300)):
        o = fine.copy()
        o.data = fine.data.copy()
        bpy.context.scene.collection.objects.link(o)
        g = o.vertex_groups.new(name="care")
        for a in range(0, 100, 4):  # Decimate wants few of what's marked, once it's turned round
            hit = np.nonzero((care * 100 >= a) & (care * 100 < a + 4))[0]
            if len(hit):
                g.add([int(k) for k in hit], a / 100 + .02, "REPLACE")
        m = o.modifiers.new("D", "DECIMATE")
        tris = sum(len(f.vertices) - 2 for f in o.data.polygons)
        m.ratio, m.vertex_group, m.invert_vertex_group, m.vertex_group_factor = size / tris, "care", True, 3.0 if name == "Head" else 1.2
        m.use_collapse_triangulate = True
        me = o.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh()
        me.calc_loop_triangles()
        v = np.array([k.co for k in me.vertices], f32) * 1000
        f = np.array([k.vertices for k in me.loop_triangles], int)
        for _ in range(3):  # back onto the skin exactly
            v -= out_of(v) * far(v)[:, None]
        n = out_of(v)
        # the triangles look out
        away = np.cross(v[f[:, 1]] - v[f[:, 0]], v[f[:, 2]] - v[f[:, 0]])
        wrong = (away * (n[f].sum(1))).sum(1) < 0
        f[wrong] = f[wrong][:, ::-1]
        uv = to_sheet(v)
        # Cut it up the back, where the sheet's edges meet.
        a = uv[f, 0]
        over = (a.max(1) - a.min(1)) > .5
        extra, twin = [], {}
        for t in np.nonzero(over)[0]:
            for c in range(3):
                k = f[t, c]
                if uv[k, 0] < .5:
                    if k not in twin:
                        twin[k] = len(v) + len(extra)
                        extra.append(k)
                    f[t, c] = twin[k]
        if extra:
            v, n = np.concatenate([v, v[extra]]), np.concatenate([n, n[extra]])
            uv = np.concatenate([uv, uv[extra] + [1, 0]])
        side = unit(np.cross(np.array([0, 0, 1.0]), n) * -1)
        c = np.ones((len(v), 4), f32)
        c[:, 0] = hollow(v, n)
        out.add(name, v, n, uv, c, side, f, bent(v, n, H.SHAPES) if name == "Head" else bent(v, n, ["Wide", "Jaw", "Long", "Nose", "Full"]))
    bpy.data.objects.remove(fine)
    print("heads", round(time.time() - t0, 1), "s")


def eyes(out):
    """Each ball: the white, and a cornea standing out in front. The shader paints the iris by how far a spot is from the middle."""
    at, normal, uv, tris, c = [], [], [], [], []
    for m in (1, -1):
        mid = np.array([m * H.EYE[0], H.EYE[1], H.EYE[2]])
        base, rows, n = len(at), 15, 28
        for i in range(rows):
            a = math.radians(100) * (i / (rows - 1)) ** 1.25  # from the middle of the pupil back
            for k in range(n):
                t = 2 * math.pi * k / n
                way = np.array([math.sin(a) * math.cos(t), math.cos(a), math.sin(a) * math.sin(t)])
                r = H.BALL + .75 * max(0, 1 - (math.degrees(a) / 31) ** 2) ** 1.0
                at.append(mid + way * r)
                normal.append(way)
                uv.append((.5 + .5 * way[0], .5 + .5 * way[2]))
                c.append((1, 1, 1, 1))
        for i in range(rows - 1):
            for k in range(n):
                q = [base + i * n + k, base + i * n + (k + 1) % n, base + (i + 1) * n + (k + 1) % n, base + (i + 1) * n + k]
                tris += [(q[0], q[2], q[1]), (q[0], q[3], q[2])]
    at, normal, tris = np.array(at), np.array(normal), np.array(tris)
    away = np.cross(at[tris[:, 1]] - at[tris[:, 0]], at[tris[:, 2]] - at[tris[:, 0]])
    wrong = (away * normal[tris].sum(1)).sum(1) < 0
    tris[wrong] = tris[wrong][:, ::-1]
    out.add("Eyes", at, normal, np.array(uv), np.array(c), np.tile([1.0, 0, 0], (len(at), 1)), tris, bent(at.astype(f32), normal.astype(f32), ["Apart"]))


# ---------------------------------------------------------------- what hair has to stay inside, and outside

def tree_of(build):
    """Gear from build_models.py, in the head's own space."""
    b = BM.Body("t")
    build(b)
    b.bm.verts.ensure_lookup_table()
    v = [(-k.co.x * 1000, -k.co.y * 1000 - OUT * 1000, (k.co.z - UP) * 1000) for k in b.bm.verts]
    index = {k: i for i, k in enumerate(b.bm.verts)}
    return BVHTree.FromPolygons(v, [[index[k] for k in f.verts] for f in b.bm.faces])


TURNS, HEIGHTS = np.arange(-180, 181, 5.0), np.arange(-420, 185, 8.0)


class Wall:
    """How far out from the middle a thing is, by the way round and the height. Inside gear, the nearest of it; outside cloth, the furthest."""

    def __init__(self, tree, inside=True, near=2):
        g = np.full((len(TURNS), len(HEIGHTS)), np.nan)
        for i, a in enumerate(np.radians(TURNS)):
            way = Vector((math.sin(a), math.cos(a), 0))
            for j, z in enumerate(HEIGHTS):
                if inside:
                    hit = tree.ray_cast(Vector((0, 0, z)), way, 400)
                    if hit[0]:
                        g[i, j] = hit[3]
                else:
                    hit = tree.ray_cast(Vector((0, 0, z)) + way * 600, -way, 600)
                    if hit[0]:
                        g[i, j] = 600 - hit[3]
        self.has = ~np.isnan(g)
        # Close the gaps between bars: the tightest thing near by.
        big = np.where(self.has, g, 1e3 if inside else 0)
        best = big.copy()
        for di in range(-near, near + 1):
            for dj in range(-near, near + 1):
                k = np.roll(np.roll(big, di, 0), dj, 1)
                best = np.minimum(best, k) if inside else np.maximum(best, k)
        self.g = best
        self.inside = inside
        # The lowest edge of it, each way round.
        self.edge = np.array([HEIGHTS[np.nonzero(row)[0][0]] if row.any() else 1e3 for row in self.has])

    def at(self, p):
        a = np.degrees(np.arctan2(p[:, 0], p[:, 1]))
        i = np.clip((a + 180) / 5, 0, len(TURNS) - 1.001)
        j = np.clip((p[:, 2] - HEIGHTS[0]) / 8, 0, len(HEIGHTS) - 1.001)
        i0, j0 = i.astype(int), j.astype(int)
        s, t = i - i0, j - j0
        g = self.g
        return (g[i0, j0] * (1 - s) + g[i0 + 1, j0] * s) * (1 - t) + (g[i0, j0 + 1] * (1 - s) + g[i0 + 1, j0 + 1] * s) * t

    def low(self, p):
        a = np.degrees(np.arctan2(p[:, 0], p[:, 1]))
        return np.interp(a, TURNS, self.edge)


# ---------------------------------------------------------------- growing hair

def roots(zone, n, rng, z=(-160, 118), spread=1.0):
    """n spots on the skin, as thick as zone says."""
    got = np.empty((0, 3), f32)
    while len(got) < n:
        k = n * 6
        a, w = rng.uniform(-np.pi, np.pi, k), rng.uniform(np.sin(np.radians(-75)), 1, k)
        way = np.stack([np.sin(a) * np.sqrt(1 - w * w), np.cos(a) * np.sqrt(1 - w * w), w], -1).astype(f32)
        base = np.array([0, 0, -20], f32)
        r = np.full(k, 190, f32)
        for k_ in range(16):
            r = np.clip(r - (Near.far if k_ < 13 else far)(base + way * r[:, None]) * .85, 5, 200)
        p = base + way * r[:, None]
        ok = np.abs(far(p)) < .8
        p = p[ok]
        want = zone([p[:, 0], p[:, 1], p[:, 2]])
        # Even over the skin, not over the ball it was thrown from.
        n_ = out_of(p)
        slant = np.clip((n_ * way[ok]).sum(1), .25, 1)
        area = (r[ok] / 100) ** 2 / slant
        got = np.concatenate([got, p[rng.uniform(0, 1, len(p)) * 1.6 < want * area]])
    return got[:n]


def grow(p, way, length, steps, rng, hang=0.0, lift=0.0, stiff=.6, comb=None, curl=(0, 60), frizz=0.0, clear=1.0, walls=(), cloth=None, clump=0.0, lie=None):
    """Strands from these roots. way: which way each sets off; length: mm each; comb(p, t): which way hair is combed there;
    curl: (how wide, mm; mm from turn to turn). Returns N x (steps + 1) x 3."""
    n = len(p)
    h = (length / steps)[:, None]
    d = unit(way)
    at = [p - Near.out(p) * 1.0]
    q = p.copy()
    phase, kind = rng.uniform(0, 2 * np.pi, n), rng.uniform(.75, 1.3, n)
    wild = unit(rng.normal(size=(n, 3)))
    keep = clear + rng.uniform(0, 1, n) ** 1.5 * (lie if lie is not None else 0)
    for s in range(steps):
        t = (s + 1) / steps
        go = d * stiff + np.array([0, 0, -1]) * hang * (t ** .6)
        if comb is not None:
            go = go + comb(q, t)
        if frizz:
            wild = unit(wild + rng.normal(size=(n, 3)) * .8)
            go = go + wild * frizz
        d = unit(go)
        step_ = d * h
        if curl[0]:
            a = phase + 2 * np.pi * (s + 1) * h[:, 0] / (curl[1] * kind)
            e1 = unit(np.cross(d, np.array([.31, .17, .93])))
            e2 = np.cross(d, e1)
            step_ = step_ + (e1 * np.cos(a)[:, None] + e2 * np.sin(a)[:, None]) * (curl[0] * 2 * np.pi * h / curl[1] / kind[:, None]) * .5
        q = (q + step_).astype(f32)
        for _ in range(2):
            short = (keep * min(1, (s + 1) / 2) - Near.far(q))
            q = np.where(short[:, None] > 0, q + Near.out(q) * short[:, None], q).astype(f32)
        for w in walls:
            r = np.hypot(q[:, 0], q[:, 1])
            most = np.maximum(w.at(q) - 5, 20)
            over = (r > most) & (q[:, 2] > w.low(q) - 4)
            q[over, :2] *= (most[over] / r[over])[:, None]
        if cloth is not None:
            r = np.hypot(q[:, 0], q[:, 1])
            least = cloth.at(q) + 3 + 5 * kind
            under = (r < least) & (q[:, 2] < (np.minimum(-118, walls[0].low(q) - 3) if walls else -118))
            # Where the shoulder spreads out below him it lands and piles up, rather than run out flat along it.
            push = least - r
            lands = under & (push > 7)
            q[under, :2] *= ((r + np.minimum(push, 7))[under] / np.maximum(r[under], 1))[:, None]
            q[lands, 2] = at[-1][lands, 2] - .06 * h[lands, 0]
        at.append(q.copy())
        d = unit(at[-1] - at[-2]) * .75 + d * .25
    at = np.stack(at, 1)
    if clump:
        # Locks: each strand leans to a neighbour's line the nearer its end.
        lead = rng.integers(0, n, max(4, n // 9))
        near = np.argmin(((p[:, None] - p[lead][None]) ** 2).sum(-1), 1)
        t = np.linspace(0, 1, steps + 1)[None, :, None] ** 1.3
        at = at + (at[lead[near]] - at) * t * clump
    return at


def ribbons(name, out, strands, width, rng, columns=(0, 4), shapes=None, thin=.35, roll=30, loose=.25):
    """Strands as ribbons lying along the head, each with a lock of hairs from one column of the picture."""
    n, m, _ = strands.shape
    width = np.broadcast_to(width, n)
    d = np.gradient(strands, axis=1)
    d = unit(d)
    flat = strands.reshape(-1, 3).astype(f32)
    face = Near.out(flat).reshape(n, m, 3)
    side = unit(np.cross(d, face))
    a = np.radians(rng.normal(0, roll, n))[:, None, None]
    side = unit(side * np.cos(a) + np.cross(d, side) * np.sin(a))
    t = np.linspace(0, 1, m)[None, :, None]
    w = width[:, None, None] * (1 - thin * t ** 2) * .5
    left, right = strands - side * w, strands + side * w
    at = np.stack([left, right], 2).reshape(-1, 3)
    # Lit as part of the whole head of hair, a little as itself.
    n_ = unit(face * (1 - loose) + np.cross(side, d) * loose)
    normal = np.stack([unit(n_ - side * .45), unit(n_ + side * .45)], 2).reshape(-1, 3)
    col = rng.integers(columns[0], columns[1], n)
    flip = rng.integers(0, 2, n)
    u0, u1 = (col + np.where(flip, .97, .03)) / 8, (col + np.where(flip, .03, .97)) / 8
    v = np.linspace(0, 1, m)
    uv = np.stack([np.stack([np.broadcast_to(u0[:, None], (n, m)), np.broadcast_to(v, (n, m))], -1), np.stack([np.broadcast_to(u1[:, None], (n, m)), np.broadcast_to(v, (n, m))], -1)], 2).reshape(-1, 2)
    # Deep inside it's dark: how much of the hair is further out than this.
    depth = Near.far(flat).reshape(n, m)
    outside = np.clip(depth / np.maximum(np.percentile(depth, 80), 1.5), 0, 1)
    shade = .60 + .40 * outside ** .7
    c = np.stack([np.broadcast_to(rng.uniform(0, 1, n)[:, None], (n, m)), np.broadcast_to(v, (n, m)), shade, np.broadcast_to(np.clip(np.linalg.norm(np.diff(strands, axis=1), axis=-1).sum(1) / 400, .01, 1)[:, None], (n, m))], -1)  # the last: how long it is
    c = np.repeat(c[:, :, None], 2, 2).reshape(-1, 4)
    along = np.repeat(d[:, :, None], 2, 2).reshape(-1, 3)
    i = (np.arange(n)[:, None] * m + np.arange(m - 1)[None]).ravel() * 2
    tris = np.concatenate([np.stack([i, i + 1, i + 3], -1), np.stack([i, i + 3, i + 2], -1)])
    out.add(name, at, normal, uv, c, along, tris, bent(at.astype(f32), normal, shapes) if shapes else None)


def out_from(strands, wall, spare=1):
    """Only what comes out below a helmet's edge, starting a little way up inside it."""
    n, m, _ = strands.shape
    low = wall.low(strands.reshape(-1, 3)).reshape(n, m)
    hid = strands[..., 2] > low + 3
    last = np.where(hid.any(1), m - 1 - np.argmax(hid[:, ::-1], 1), 0)
    keep = last < m - 2
    s, last = strands[keep], last[keep]
    out = np.empty_like(s)
    t = np.linspace(0, 1, m)
    for k in range(len(s)):  # the same number of steps over what's left
        a = max(0, last[k] - spare)
        x = a + t * (m - 1 - a)
        for c in range(3):
            out[k, :, c] = np.interp(x, np.arange(m), s[k, :, c])
    return out


def hair_and_beards(out):
    t0 = time.time()
    helmet = Wall(tree_of(lambda b: BM.helmet(b, {"Head": 1})), near=1)
    mask = Wall(tree_of(lambda b: BM.mask(b)))
    shirt, big_shirt = (Wall(tree_of(lambda b: BM.jersey(b, *size)), inside=False, near=0) for size in ((), (1.16, 1.18)))  # a goalie's is cut for his pads
    print("walls", round(time.time() - t0, 1))
    face = [k for k in H.SHAPES if k != "Blink"]
    Near.far(np.zeros((1, 3), f32))
    hang_on = ["Wide", "Jaw", "Chin", "Long", "Full"]  # what moves a beard enough to see
    jobs = ThreadPoolExecutor(8)
    waiting = []
    later = lambda fn, *a, **k: waiting.append(jobs.submit(fn, *a, **k))

    def zone(p):
        parts = {}
        H.head(p, eyes=False, parts=parts)
        turn_ = np.degrees(np.arctan2(np.abs(p[0]), p[1]))
        return H.scalp_zone(p) * H.step(.5, 2.5, parts["ear"]) * (.62 + .38 * H.step(16, 4, p[2] - H.hairline(turn_)))

    def beard(p):
        parts = {}
        H.head(p, eyes=False, parts=parts)
        return H.beard_zone(p) * H.step(.5, 2, parts["ear"]) * H.step(-134, -118, p[2])  # his collar rubs off what grows lower

    def turned(p):
        return np.degrees(np.arctan2(np.abs(p[:, 0]), p[:, 1]))

    # ---- on top
    def crown_way(p):
        """Away from the whorl at the back of the crown, along the skin."""
        w = p - np.array([8, -52, 96])
        return unit(w)

    def style(name, seed, count, long, steps, width, **how):
        """long(turn, p): how long by the way round. Grown bare-headed, then again inside a helmet and a mask."""
        columns, thin, roll, lift = how.pop("columns", (0, 4)), how.pop("thin", .35), how.pop("roll", 28), how.pop("up", .5)
        comb0, zone_, tame, loose = how.pop("comb"), how.pop("zone", zone), how.pop("tame", {}), how.pop("loose", .25)
        fringe = how.pop("fringe", 700)
        for kind, wall in (("", None), ("Helmet", helmet), ("Mask", mask)):
            rng = np.random.default_rng(seed)
            p = roots(zone_, count, rng)
            length = long(turned(p), p) * rng.uniform(.8, 1.12, len(p))
            n = Near.out(p)
            use = dict(how)
            wide = np.full(len(p), width, f32)
            if wall is None and fringe:
                # The front edge, thick with short fine hair: you look straight in at the roots there.
                front = roots(lambda q: zone_(q) * edge(np.stack(q, -1), 20), fringe, rng)
                p = np.concatenate([p, front])
                whole = long(turned(front), front)
                length = np.concatenate([length, np.minimum(rng.uniform(14, 34, fringe) + np.clip(whole - 60, 0, 150) * rng.uniform(.15, .75, fringe), whole)])  # long hair's front goes back with the rest
                wide = np.concatenate([wide, np.full(fringe, 3.2, f32)])
                n = Near.out(p)
            if wall is not None:
                use.update(tame)
                use["lie"] = min(use.get("lie", 4), 5)
            up_ = np.where(wide > 3.3, lift, .35)[:, None] if wall is None else .1
            s = grow(p, n * up_ + comb0(p, 0), length, steps, rng, comb=lambda q, t: comb0(q, t), cloth=big_shirt if wall is mask else shirt, walls=(wall,) if wall else (), **use)
            # Nothing hangs in front of his eyes.
            across = ((s[..., 1] > 58) & (s[..., 2] < 50) & (np.abs(s[..., 0]) < 62)).any(1)
            s, wide = s[~across], wide[~across]
            if wall is not None:
                s = out_from(s, wall)
                if len(s) < 25:
                    print("  nothing of", name, "shows under", kind)
                    continue
            ribbons("Hair" + name + kind, out, s, wide if wall is None else width, rng, columns, thin=thin, roll=roll, loose=loose)

    def edge(p, deep):
        """1 along the front of his hairline, nought this far (mm) behind it and round the sides."""
        a = turned(p)
        return H.step(deep, deep * .4, p[:, 2] - H.hairline(a)) * H.step(72, 50, a)

    # Up off the forehead first: combed straight back from the temples it would lie along the hairline, across his brow.
    back = lambda p: np.stack([.10 * np.clip(p[:, 0] / 20, -1, 1), np.full(len(p), -1.0), 1.3 * edge(p, 26)], -1)
    down = lambda p, k=1.0: np.stack([0 * p[:, 0], 0 * p[:, 0], np.full(len(p), -k)], -1)
    upper = lambda p: H.step(35, 80, p[:, 2])[:, None]

    def crop(p, t):
        return crown_way(p) * .55 + np.where(p[:, 2:3] < 40, down(p, .5), 0)

    def swept(p, t):
        return back(p) * (.35 + .65 * upper(p)) + down(p, .75) * (1 - upper(p)) + np.stack([.10 * p[:, 0] / 70, 0 * p[:, 0], 0 * p[:, 0]], -1)

    def wings(p, t):
        """Back off the face, over and behind the ears, turning out at the ends."""
        out_ = np.stack([p[:, 0], p[:, 1] - 10, 0 * p[:, 0]], -1)
        return back(p) * .55 * (.35 + .65 * upper(p)) + down(p, .8) * (1 - .8 * upper(p)) + unit(out_) * .75 * max(0, t - .62) / .38 * H.step(-20, -70, p[:, 2])[:, None]

    def fall(p, t):
        return back(p) * .30 * (1 - t) + down(p, .55) * (1 - .8 * upper(p))

    def any_way(p, t):
        return unit(p - np.array([0, -8, 10])) * .55

    later(style, "Crop", 1, 6800, lambda a, p: 8 + 12 * H.step(30, 85, p[:, 2]), 4, 3.5, comb=crop, columns=(4, 6), up=.62, stiff=.7, clear=.6, lie=5, frizz=.20, roll=40, thin=.25, fringe=1200)
    later(style, "Swept", 2, 2300, lambda a, p: 24 + 46 * H.step(30, 85, p[:, 2]), 6, 8.0, comb=swept, up=.8, stiff=.75, hang=.05, clear=.8, lie=11, clump=.25, frizz=.10)
    later(style, "Flow", 3, 2000, lambda a, p: 78 + 70 * H.step(-40, 80, p[:, 2]) + 20 * H.step(100, 150, a), 11, 10.0, comb=wings, up=.55, stiff=.85, hang=.25, clear=1, lie=13, clump=.30, curl=(3.5, 95), frizz=.05)
    later(style, "Long", 4, 1900, lambda a, p: 230 + 80 * H.step(-40, 80, p[:, 2]), 16, 12.0, comb=fall, up=.5, stiff=.9, hang=.65, clear=1, lie=15, clump=.30, curl=(4, 130), frizz=.05)
    later(style, "Mullet", 5, 2300, lambda a, p: np.where(a < 112, 15 + 14 * H.step(40, 90, p[:, 2]), 105 + 45 * H.step(-60, 40, p[:, 2])), 9, 8.5, comb=wings, up=.7, stiff=.8, hang=.25, clear=.8, lie=9, clump=.25, curl=(3, 80), frizz=.08)
    later(style, "Curls", 6, 2100, lambda a, p: 40 + 34 * H.step(10, 80, p[:, 2]), 11, 8.0, comb=any_way, up=1.0, stiff=.5, hang=.08, clear=1, lie=10, curl=(6.5, 26), frizz=.25, columns=(4, 6), roll=60, tame=dict(hang=.5))
    later(style, "Wild", 7, 2300, lambda a, p: 120 + 70 * H.step(-30, 80, p[:, 2]), 14, 9.0, comb=lambda p, t: any_way(p, t) * (.62 - .5 * t) + back(p) * .30, up=1.0, stiff=.65, hang=.55, clear=1, lie=22, curl=(8, 55), frizz=.26, columns=(4, 6), roll=50, clump=.22, tame=dict(hang=.7))

    # ---- on his face
    fwd = lambda p: unit(np.stack([p[:, 0] * .35, np.maximum(p[:, 1] - 20, 0), 0 * p[:, 0]], -1))
    lip_at = -72.5

    def lip(p):
        """The moustache: from under the nose out and down past the corners of the mouth."""
        return (np.abs(p[:, 0]) < 36) & (p[:, 2] > lip_at + 3 - np.maximum(np.abs(p[:, 0]) - 25, 0) * 1.6) & (p[:, 1] > 60) & (p[:, 2] < -44)

    chin = lambda p: H.step(-88, -112, p[:, 2]) * H.step(10, 60, p[:, 1])

    def face_hair(name, seed, count, long, steps, width, where=None, hang=.5, curl=(1.5, 40), frizz=.12, lie=6, columns=(4, 6), stiff=.7, clump=.2, roll=40, thin=.5, forward=.25, gather=0.0):
        for kind, wall in (("", None), ("Mask", mask)):
            rng = np.random.default_rng(seed)
            grown = beard if where is None else (lambda q: beard(q) * where(np.stack(q, -1)))
            p = roots(grown, count, rng)
            n = Near.out(p)
            m = lip(p)
            side = np.sign(p[:, 0])[:, None] * np.array([1.0, 0, 0])
            comb_m = side * (.25 + np.abs(p[:, :1]) / 30) + np.array([0, .25, -.55])
            comb_b = np.array([0, 0, -1.0]) * .8 + fwd(p) * forward
            comb = np.where(m[:, None], comb_m, comb_b)
            length = long(p) * rng.uniform(.72, 1.12, count) * (1 + .25 * (wall is not None) * chin(p))
            s = grow(p, n * .55 + comb * .8, np.where(m, np.minimum(length, 30), length), steps, rng, hang=hang, stiff=stiff, comb=lambda q, t: comb * .35 * (1 - t), curl=curl, frizz=frizz,
                     clear=.8, lie=lie, walls=(wall,) if wall else (), cloth=big_shirt if wall is mask else shirt, clump=clump)
            # A long one draws in toward its end, as a heavy beard does.
            if gather:
                low = H.step(-105, -270, s[..., 2])
                s[..., 0] *= 1 - gather * low
                s[..., 0] *= 1 - .3 * H.step(70, 150, np.abs(s[..., 0]))
            # Nothing over his lips: a moustache that long is trimmed.
            ribbons("Beard" + name + kind, out, s, np.where(m, np.minimum(width, 5.0), width), rng, columns, shapes=hang_on, thin=thin, roll=roll, loose=.3)

    only_lip = lambda p: lip(p) * 1.0
    goat = lambda p: np.maximum(lip(p), H.step(30, 22, np.abs(p[:, 0])) * (p[:, 1] > 55)) * 1.0
    chops = lambda p: np.maximum(H.step(26, 34, np.abs(p[:, 0])), 0) * H.step(-118, -100, p[:, 2])
    later(face_hair, "Short", 11, 6500, lambda p: 6 + 5 * chin(p), 3, 3.4, hang=.3, curl=(0, 40), lie=2, clump=0, roll=45, thin=.3, columns=(4, 6))
    later(face_hair, "Full", 12, 4200, lambda p: 15 + 24 * chin(p), 5, 5.4, columns=(5, 8), lie=7)
    later(face_hair, "Big", 13, 2500, lambda p: 32 + 78 * chin(p), 9, 9.0, lie=16, curl=(3, 55), frizz=.13, forward=.35, gather=.30)
    later(face_hair, "Mountain", 14, 2700, lambda p: 52 + 175 * chin(p), 13, 12.0, lie=26, curl=(5, 75), frizz=.15, hang=.65, forward=.45, clump=.30, gather=.42)
    later(face_hair, "Moustache", 15, 900, lambda p: 17 + 6 * np.abs(p[:, 0]) / 20, 4, 3.6, columns=(6, 8), where=only_lip, curl=(0, 40), lie=4, frizz=.05)
    later(face_hair, "Horseshoe", 16, 1300, lambda p: 16 + 0 * p[:, 0], 4, 3.8, columns=(6, 8), where=lambda p: np.maximum(lip(p), (np.abs(np.abs(p[:, 0]) - 31) < 6.5) * (p[:, 1] > 50) * (p[:, 2] < -60)) * 1.0, lie=4, frizz=.08)
    later(face_hair, "Goatee", 17, 1700, lambda p: 14 + 20 * chin(p), 5, 4.2, columns=(6, 8), where=goat, lie=6)
    later(face_hair, "Chops", 18, 2100, lambda p: 17 + 0 * p[:, 0], 4, 4.4, columns=(6, 8), where=chops, lie=7)

    # ---- eyebrows and lashes
    rng = np.random.default_rng(20)

    def brows(p):
        x, z = np.abs(p[0]), p[2]
        mid = H.brow_at(x)
        tall = H.along(x, [7, 14, 30, 46, 55], [2.2, 3.1, 2.9, 2.0, .7])
        return H.step(1.1, .55, np.abs(z - mid) / tall) * H.step(6, 9, x) * H.step(55, 51, x) * (p[1] > 45)
    p = roots(brows, 640, rng)
    s_ = np.sign(p[:, 0])
    slope = np.where(np.abs(p[:, 0]) < 38, .32, -.35)
    way = np.stack([s_ * (.35 + .65 * H.step(8, 26, np.abs(p[:, 0]))), 0 * s_, slope + .3 * H.step(20, 8, np.abs(p[:, 0]))], -1)
    s = grow(p, Near.out(p) * .35 + way, rng.uniform(5, 8, len(p)), 3, rng, comb=lambda q, t: way * .5, stiff=.5, clear=.35, lie=1.4)
    ribbons("Brows", out, s, 1.15, rng, (6, 8), shapes=face, thin=.5, roll=25)
    lashes = []
    for m in (1, -1):
        for upper_ in (True, False):
            for u in np.linspace(-.90, .97, 44 if upper_ else 22):
                x = H.EYE[0] + .6 + 15.2 * u
                up, dn, _ = H.lid_lines(np.array([x]), H.Face())
                z = (up if upper_ else dn)[0]
                r = H.BALL + 1.7
                y = H.EYE[1] + math.sqrt(max(0, r * r - (x - H.EYE[0]) ** 2 - z * z))
                l = (5.4 if upper_ else 2.2) * (.75 + .25 * u)
                k = rng.normal(0, .12)
                rise = 1 if upper_ else -1
                pts = [(x, y, z), (x + l * .22 * (u + k), y + l * .50, z - rise * l * .02), (x + l * .42 * (u + k), y + l * .82, z + rise * l * .24), (x + l * .55 * (u + k), y + l * .92, z + rise * l * .52)]
                lashes.append([(m * a, b, c) for a, b, c in pts])
    ribbons("Lashes", out, np.array(lashes, f32), np.tile(np.repeat([.75, .35], [44, 22]), 2), rng, (6, 8), shapes=[k for k in H.SHAPES], thin=.7, roll=5)
    for w in waiting:
        w.result()
    print("hair", round(time.time() - t0, 1), "s")


# ---------------------------------------------------------------- pictures

def save(path, a):
    """An array (rows up from the bottom, 0-1) as a PNG."""
    n, w, k = a.shape
    if k == 3:
        a = np.concatenate([a, np.ones((n, w, 1))], -1)
    im = bpy.data.images.new("x", w, n, alpha=True)
    im.alpha_mode = "CHANNEL_PACKED"
    im.colorspace_settings.name = "Non-Color"
    im.pixels.foreach_set(np.clip(a, 0, 1).astype(f32).ravel())
    im.filepath_raw, im.file_format = path, "PNG"
    im.save()
    bpy.data.images.remove(im)
    print("DREW", os.path.basename(path), w, n)


def doubled(a):
    """Twice the size, smoothly."""
    n, w = a.shape[:2]
    y, x = (np.arange(2 * n) + .5) / 2 - .5, (np.arange(2 * w) + .5) / 2 - .5
    y0, x0 = np.floor(y).astype(int), np.floor(x).astype(int)
    fy, fx = (y - y0).astype(f32), (x - x0).astype(f32)
    fy, fx = fy.reshape(-1, *([1] * (a.ndim - 1))), fx.reshape(1, -1, *([1] * (a.ndim - 2)))
    r = lambda i, m: np.clip(i, 0, m - 1)
    a0 = a[r(y0, n)] * (1 - fy) + a[r(y0 + 1, n)] * fy
    return a0[:, r(x0, w)] * (1 - fx) + a0[:, r(x0 + 1, w)] * fx


def pictures(folder):
    t0 = time.time()
    n = 1024
    p = from_sheet(n)
    print("sheet", round(time.time() - t0, 1))

    def dress(q):
        parts = {}
        k = [q[:, 0], q[:, 1], q[:, 2]]
        H.head(k, eyes=False, parts=parts)
        colour = H.paint(k, H.Face(), parts)
        zl = -72.5
        lips = H.step(2.6, .9, parts["lips"]) * H.step(76, 82, q[:, 1]) * H.step(29, 25.5, np.abs(q[:, 0]))
        x = np.abs(q[:, 0])
        tall = H.along(x, [7, 14, 30, 46, 55], [2.2, 3.1, 2.9, 2.0, .7])
        brow = H.step(1.25, .4, np.abs(q[:, 2] - H.brow_at(x)) / tall) * H.step(5, 10, x) * H.step(56, 49, x) * (q[:, 1] > 45)
        scalp = H.scalp_zone(k) * H.step(.5, 3, parts["ear"])
        beard = H.beard_zone(k) * H.step(.5, 2.5, parts["ear"])
        return np.concatenate([colour, np.stack([beard, brow, lips, scalp], -1), np.stack([parts["ear"], parts["lips"], parts["lids"]], -1)], -1).astype(f32)
    all_ = spread_out(dress, p)
    colour, masks, near = (all_[:, a:b].reshape(n, n, -1) for a, b in ((0, 3), (3, 7), (7, 10)))
    print("dressed", round(time.time() - t0, 1))
    P = doubled(p.reshape(n, n, 3))
    colour, masks, near = doubled(colour), doubled(masks), doubled(near)
    m = 2 * n
    q = [P[..., k] for k in range(3)]
    by_rows = lambda fn: np.concatenate(list(POOL.map(lambda a: fn([k[a:a + 64] for k in q], slice(a, a + 64)), range(0, m, 64))))
    rng = np.random.default_rng(5)

    # Skin up close: pores, the fine net between them, creases; hairs under the skin where he shaves.
    def texture(k, rows):
        x, y, z = k
        pore = H.cells(k, .85, 21)
        pore = -np.maximum(pore - .30, 0) * 1.5
        net = 1 - np.abs(H.cells(k, 1.9, 22))
        lump = H.cells(k, 5, 23)
        oily = np.maximum(H.gauss(k, (0, 104, -36), (22, 30, 22)), H.gauss(k, (30, 80, -30), (20, 30, 18)))
        h = .15 * pore * (.55 + oily) + .040 * net + .16 * lump + .35 * H.cells(k, 14, 27)
        # creases: across the forehead, out from the eyes, down from the nose, and round the neck
        ax = np.abs(x)
        for z0, deep in ((38, .05), (50, .06), (61, .035)):
            h = h - deep * np.exp(-((z - z0 - 3 * np.cos(ax / 16) - 1.5 * H.cells([x, 0 * y, 0 * z + z0], 16, 24)) / 1.1) ** 2) * H.step(52, 30, ax) * (y > 30)
        for tilt in (-.55, -.1, .35):
            h = h - .05 * np.exp(-((z + 1 - (ax - 50) * tilt) / .8) ** 2) * H.step(49, 52, ax) * H.step(68, 58, ax) * (y > 20)
        for z0 in (-138, -158):
            h = h - .14 * np.exp(-((z - z0 - .10 * y) / 1.6) ** 2) * H.step(-20, 10, y)
        lip = H.step(2.2, 1.0, near[rows, :, 1]) * H.step(76, 82, y) * H.step(29, 25, ax)
        groove = H.cells([x * 1.0, 0 * y, z * .12], .9, 25)
        return h * (1 - lip) + lip * .09 * groove
    height = by_rows(texture)
    size_u = np.linalg.norm(np.roll(P, -1, 1) - np.roll(P, 1, 1), axis=-1) + 1e-3
    size_v = np.linalg.norm(np.roll(P, -1, 0) - np.roll(P, 1, 0), axis=-1) + 1e-3
    # Across an ear or under the nose the sheet jumps: no slope there.
    su, sv = np.where(size_u > 3, 1e6, size_u), np.where(size_v > 3, 1e6, size_v)
    gu, gv = (np.roll(height, -1, 1) - np.roll(height, 1, 1)) / su, (np.roll(height, -1, 0) - np.roll(height, 1, 0)) / sv
    nm = np.stack([-gu, -gv, np.ones_like(gu)], -1)
    nm /= np.linalg.norm(nm, axis=-1, keepdims=True)
    save(os.path.join(folder, "FaceBump.png"), nm * .5 + .5)
    print("bump", round(time.time() - t0, 1))

    # Hairs drawn one by one on the masks: a stroke for each, as long as it shows.
    def strokes(mask, count, long, way, wide=1.0, soft=.35):
        got = np.zeros((m, m), f32)
        cand = np.argwhere(mask > .02)
        take = cand[rng.integers(0, len(cand), count * 3)]
        take = take[rng.uniform(0, 1, len(take)) < mask[take[:, 0], take[:, 1]]][:count]
        at = P[take[:, 0], take[:, 1]]
        d = way(at)
        d = d + rng.normal(0, .25, d.shape)
        d /= np.maximum(np.linalg.norm(d, axis=1, keepdims=True), 1e-6)
        ln = long * rng.uniform(.6, 1.2, len(at))
        for s in np.linspace(0, 1, 14):
            u = (take[:, 1] + d[:, 0] * ln * s * 4.2)
            v = (take[:, 0] + d[:, 1] * ln * s * 4.6)
            for du in (0, 1):
                for dv in (0, 1):
                    i, j = np.floor(v).astype(int) + dv, np.floor(u).astype(int) + du
                    w = (1 - np.abs(v - i)) * (1 - np.abs(u - j))
                    ok = (i >= 0) & (i < m)
                    np.maximum.at(got, (i[ok], j[ok] % m), (w * wide * (1 - soft * s))[ok].astype(f32))
        return np.clip(got, 0, 1)
    sgn = lambda a: np.where(a[:, 0] >= 0, 1.0, -1.0)
    brow = strokes(masks[..., 1], 3400, 5.5, lambda a: np.stack([sgn(a) * (.3 + H.step(8, 26, np.abs(a[:, 0]))), .45 * H.step(26, 8, np.abs(a[:, 0])) - .25 * H.step(36, 48, np.abs(a[:, 0])) + .25], -1))
    shave = strokes(masks[..., 0], 60000, .55, lambda a: np.stack([0 * a[:, 0], 0 * a[:, 0] - 1], -1), 1.0)
    scalp = strokes(masks[..., 3], 90000, .8, lambda a: np.stack([0 * a[:, 0], 0 * a[:, 0] - 1], -1), 1.0)
    packed = np.stack([masks[..., 0] * (.38 + .62 * shave), masks[..., 1] * .35 + .65 * brow * H.step(0, .3, masks[..., 1]), masks[..., 2], masks[..., 3] * (.72 + .28 * scalp)], -1)
    save(os.path.join(folder, "FaceMask.png"), packed)
    # freckles and small marks
    mark = by_rows(lambda k, rows: np.maximum(H.cells(k, 3.4, 31) - .62, 0) * 2.2 * H.gauss(k, (0, 80, -20), (90, 60, 45), False))
    colour = colour * (1 - .22 * np.clip(mark, 0, 1)[..., None] * np.array([.5, 1, 1.2], f32))
    srgb = np.where(colour < .0031308, colour * 12.92, 1.055 * np.maximum(colour, 1e-6) ** (1 / 2.4) - .055)
    save(os.path.join(folder, "Face.png"), srgb)
    strands(os.path.join(folder, "Strands.png"))
    print("pictures", round(time.time() - t0, 1), "s")


def strands(path):
    """Eight locks side by side, roots at the bottom. Red: each hair's own shade; green: which lies on top; alpha: where there's hair."""
    W, T = 256, 1024
    rng = np.random.default_rng(9)
    sheet = np.zeros((T, W * 8, 4), f32)
    for c in range(8):
        a, shade, over = np.zeros((T, W), f32), np.full((T, W), .5, f32), np.zeros((T, W), f32)
        count = (40, 36, 30, 20, 30, 24, 9, 7)[c]
        bold = 1 if c < 6 else 3.4
        wave = (2, 3, 5, 6, 13, 18, 4, 6)[c]
        y = np.arange(T) / T
        for k in range(count):
            x0 = rng.normal(W / 2, W * .20) if c < 6 else W * (.10 + .80 * (k + rng.uniform(.2, .8)) / count)
            x1 = W / 2 + (x0 - W / 2) * rng.uniform(.5, 1.5) + rng.normal(0, 8)
            ends = rng.uniform(.62, .995)
            ph, fr = rng.uniform(0, 6.3), rng.uniform(.7, 1.6) * (2.6 if c in (4, 5) else 1)
            x = x0 + (x1 - x0) * y + wave * np.sin(ph + fr * 6.28 * y) * y ** .5 + wave * .4 * np.sin(ph * 2 + fr * 15 * y)
            x = np.clip(x, 5, W - 6)
            wide = bold * rng.uniform(1.5, 2.7) * np.clip((ends - y) / (.30 if c < 6 else .75), 0, 1) ** .8
            z, tone = rng.uniform(0, 1), rng.uniform(.25, 1)
            for off in range(-9, 10):
                j = np.clip(np.round(x).astype(int) + off, 0, W - 1)
                cover = np.clip(wide / 2 + .5 - np.abs(j - x), 0, 1) * (y < ends)
                i = np.arange(T)
                top = (cover > .35) & (z >= over[i, j])
                a[i, j] = np.maximum(a[i, j], cover)
                shade[i[top], j[top]], over[i[top], j[top]] = tone, z
        # Bleed each hair's shade into the gaps, so small versions of the picture don't go grey.
        s, w = shade * a, a.copy()
        for r in (1, 2, 4, 8, 16):
            s = s + np.roll(s, r, 1) * .5 + np.roll(s, -r, 1) * .5
            w = w + np.roll(w, r, 1) * .5 + np.roll(w, -r, 1) * .5
        shade = np.where(a > .3, shade, s / np.maximum(w, 1e-4))
        sheet[:, c * W:(c + 1) * W] = np.stack([shade, over, np.zeros_like(a), a], -1)
    save(path, sheet)


def main():
    args = sys.argv[sys.argv.index("--") + 1:]
    folder, what = os.path.abspath(args[0]), args[1] if len(args) > 1 else "all"
    os.makedirs(folder, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    if what in ("all", "pictures"):
        pictures(folder)
    if what in ("all", "meshes"):
        out = Out()
        head_mesh(out)
        eyes(out)
        hair_and_beards(out)
        out.write(os.path.join(folder, "People.bytes"))


if __name__ == "__main__":
    main()
