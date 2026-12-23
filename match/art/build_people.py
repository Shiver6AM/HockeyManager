"""
Heads, eyes, hair and beards for the players, as one file the game reads (Resources/People/People.bytes) and the picture of hair that goes
on them.

    blender -b --python-use-system-env -P match/art/build_people.py -- <out dir> [all | meshes | pictures]

The head and the ways it can differ are scan/scan.npz (made from scans of real people: scan/prepare.py), and the skins scan/skins.py's. Hair
is strands grown out of that head one step at a time: each leans the way it's combed, hangs, curls, is kept off the skin, and is kept inside
the helmet or the goalie's mask until it comes out underneath. The game draws each as a narrow ribbon with a lock of fine hairs painted on
it. What's kept of a strand is its middle line, and for each point of it the bit of skin it belongs to, so it follows whatever face it's on.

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

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [HERE, os.path.join(HERE, "scan")]
import build_models as BM  # noqa: E402
import zones as Z  # noqa: E402

UP, OUT = 1.770, .015  # where the middle of his head is on the man: how high, and how far forward
f32 = np.float32
ease = Z.ease


def unit(v):
    return v / np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-6)


# ---------------------------------------------------------------- the head

def stout(at):
    """A hockey player's neck: an eighth thicker than those of the men who were scanned, from under the jaw and the ears down, and
    thicker still at the sides toward the collar, where it runs out into his shoulders."""
    x, y, z = at[:, 0], at[:, 1] + 14, at[:, 2]
    # Under the chin it starts lower than behind his ears.
    top = -92 - 26 * ease(10, -55, y)
    w = ease(top, top - 34, z)
    low = ease(-128, -190, z)
    side = np.abs(np.sin(np.arctan2(x, y)))
    out = at.copy()
    out[:, 0] = x * (1 + w * (.13 + .20 * low * side))
    out[:, 1] = y * (1 + w * (.09 + .10 * low)) - 14
    return out.astype(at.dtype)


def shouldered(at, faces):
    """The scan's neck ends in a ragged edge, inside a collar wider than it. Spread the last three centimetres out and down to his shoulders,
    under the shirt, so that looking down his collar there's no end to him."""
    e = np.sort(np.concatenate([faces[:, [0, 1]], faces[:, [1, 2]], faces[:, [2, 0]]]), 1)
    pairs, uses = np.unique(e, axis=0, return_counts=True)
    edge = np.unique(pairs[uses == 1])
    edge = edge[at[edge, 2] < -140]
    x, y = at[:, 0], at[:, 1] + 13
    way = np.arctan2(x, y)
    near = np.exp(-(np.angle(np.exp(1j * (way[:, None] - way[edge][None]))) / .25) ** 2)
    end = (near * at[edge, 2]).sum(1) / near.sum(1)
    w = ease(end + 32, end + 3, at[:, 2])[:, None]
    # (Inside what he wears under his jersey: BM.jersey.)
    return (at * (1 - w) + np.stack([98 * np.sin(way), 90 * np.cos(way) - 13, np.full(len(at), -228.0)], 1) * w).astype(at.dtype)


class Skull:
    """The ordinary head: its points, and how far any spot is from its skin (off a grid)."""
    d = np.load(os.path.join(HERE, "scan", "scan.npz"))
    at, normal, neutral = d["at"], d["normal"], d["neutral"]
    faces = d["src"][d["tris"]]
    lo, mm, n = d["far_lo"], float(d["far_mm"]), d["far_n"]
    grid = d["far"].reshape(n).astype(f32) / 100
    area = np.linalg.norm(np.cross(at[faces[:, 1]] - at[faces[:, 0]], at[faces[:, 2]] - at[faces[:, 0]]), axis=1) / 2
    fit = np.linalg.lstsq(np.concatenate([at, np.ones((len(at), 1))], 1)[::7], neutral[::7], rcond=None)[0]
    at = shouldered(stout(at), faces)
    tree = BVHTree.FromPolygons([Vector(p) for p in at.tolist()], faces.tolist())

    @classmethod
    def scan(cls, p):
        """A spot near his head, in the scans' own space (centimetres, as zones.py has it)."""
        return p @ cls.fit[:3] + cls.fit[3]


class Near:
    """How far from his skin, and which way is out."""

    @staticmethod
    def far(p):
        q = np.clip((p - Skull.lo) / Skull.mm, 0, Skull.n - 1.001)
        i = q.astype(int)
        f = (q - i).astype(f32)
        g, (a, b, c), (x, y, z) = Skull.grid, i.T, f.T
        lo = (g[a, b, c] * (1 - x) + g[a + 1, b, c] * x) * (1 - y) + (g[a, b + 1, c] * (1 - x) + g[a + 1, b + 1, c] * x) * y
        hi = (g[a, b, c + 1] * (1 - x) + g[a + 1, b, c + 1] * x) * (1 - y) + (g[a, b + 1, c + 1] * (1 - x) + g[a + 1, b + 1, c + 1] * x) * y
        return lo * (1 - z) + hi * z

    @staticmethod
    def out(p, e=2.0):
        step = np.eye(3, dtype=f32) * e
        return unit(np.stack([Near.far(p + step[k]) - Near.far(p - step[k]) for k in range(3)], -1))


def roots(zone, n, rng):
    """n spots on the skin, as thick as zone (of a spot in the scans' space) says. Returns where, which way is out, and where in the scans' space."""
    f = Skull.faces
    here = zone(Skull.neutral[f].mean(1)) + sum(zone(Skull.neutral[f[:, k]]) for k in range(3))
    odds = Skull.area * (here > 0)
    k = n * 8
    while True:
        t = rng.choice(len(f), k, p=odds / odds.sum())
        w = rng.dirichlet((1, 1, 1), k)[..., None]
        s = (Skull.neutral[f[t]] * w).sum(1)
        keep = np.nonzero(rng.uniform(0, 1, k) < zone(s))[0][:n]
        if len(keep) == n:
            break
        k *= 2
    return (Skull.at[f[t[keep]]] * w[keep]).sum(1).astype(f32), unit((Skull.normal[f[t[keep]]] * w[keep]).sum(1)).astype(f32), s[keep]


def held(strands, root=False):
    """The bit of skin each point of a strand goes with: the nearest, until it hangs clear of him; from there on, the last it was near."""
    n, m, _ = strands.shape
    tri, w = np.zeros((n, m), np.uint16), np.zeros((n, m, 2), np.uint8)
    find, at, faces = Skull.tree.find_nearest, Skull.at.astype(float), Skull.faces
    where = np.zeros((n, m, 3))
    for i in range(n):
        last = None
        for j in range(m):
            if last is None or not root:
                p, _, k, d = find(Vector(strands[i, j].tolist()))
                if last is None or d < 14:
                    last = (k, p)
            tri[i, j], where[i, j] = last[0], last[1]
    a, b, c = (at[faces[tri, k]] for k in range(3))
    ab, ac, ap = b - a, c - a, where - a
    dot = lambda x, y: (x * y).sum(-1)
    det = np.maximum(dot(ab, ab) * dot(ac, ac) - dot(ab, ac) ** 2, 1e-12)
    v = np.clip((dot(ac, ac) * dot(ap, ab) - dot(ab, ac) * dot(ap, ac)) / det, 0, 1)
    u = np.clip((dot(ab, ab) * dot(ap, ac) - dot(ab, ac) * dot(ap, ab)) / det, 0, 1 - v)
    return tri, np.round(np.stack([v, u], -1) * 255).astype(np.uint8)


def hidden(tree):
    """Which points of him can't be seen for what he's wearing: whichever way you look from them there's something in the way."""
    rng = np.random.default_rng(1)
    ways = unit(rng.normal(size=(40, 3)))
    got = np.zeros(len(Skull.at), bool)
    for i, (p, n) in enumerate(zip(Skull.at, Skull.normal)):
        from_ = Vector((p + n * .5).tolist())
        got[i] = all(tree.ray_cast(from_, Vector(w.tolist()), 260)[0] for w in ways[ways @ n > .08])
    return got


def open_to(reach=48.0):
    """How open each point of him is to the light: 1 in the open, less in the corner of an eye or behind an ear."""
    rng = np.random.default_rng(0)
    ways, o = unit(rng.normal(size=(48, 3))), np.zeros(len(Skull.at))
    for i, (p, n) in enumerate(zip(Skull.at, Skull.normal)):
        w = unit(ways + n)
        from_, s = Vector((p + n * .4).tolist()), 0
        for k in w.tolist():
            far = Skull.tree.ray_cast(from_, Vector(k), reach)[3]
            s += 1 if far is None else (far / reach) ** .6
        o[i] = s / len(w)
    return o


# ---------------------------------------------------------------- the file

def turned(v):
    return np.stack([v[..., 0], v[..., 2], v[..., 1]], -1)  # to Unity's axes


def placed(p):
    return turned(p) / 1000 + np.array([0, UP, OUT])


class Out:
    """Collects what's made and writes it."""

    def __init__(self):
        self.head, self.strands = b"", {}

    @staticmethod
    def boxed(at):
        """Places, each a sixteen-bit part of the way across the box they're in."""
        flat = placed(at).reshape(-1, 3)
        low, size = flat.min(0), np.maximum(np.ptp(flat, axis=0), 1e-6)
        return low.astype("<f4").tobytes() + size.astype("<f4").tobytes() + np.round((flat - low) / size * 65535).astype("<u2").tobytes()

    def skin(self, helmet, mask, walls):
        d = Skull.d
        n = len(Skull.at)
        s = Skull.neutral
        x, y, z = np.abs(s[:, 0]), s[:, 1], s[:, 2]
        ear = ease(7.9, 8.4, x) * ease(-2, -1, y) * ease(6.4, 5.8, y) * ease(2.2, 1.2, z)
        nose = np.exp(-(((x - 1.3) / .7) ** 2 + ((y + .1) / .8) ** 2 + ((z - 11.2) / 1.3) ** 2))
        middle = np.exp(-(x / 1.8) ** 2) * ease(-1.5, -.5, y) * ease(11, 8, y) * ease(6, 8, z)
        flush = np.maximum(np.exp(-(((x - 4.6) / 1.9) ** 2 + ((y - .4) / 1.7) ** 2)), .8 * np.exp(-((x / 1.3) ** 2 + ((y - .4) / 1.1) ** 2))) * ease(3, 6, z)
        colour = np.stack([.25 + .75 * open_to(), np.maximum(ear, .45 * nose), middle, flush], -1)
        b = struct.pack("<i", n) + self.boxed(Skull.at) + (hidden(helmet) * 1 + hidden(mask) * 2).astype("u1").tobytes()
        b += np.round(np.clip(colour, 0, 1) * 255).astype("u1").tobytes()
        b += struct.pack("<i", len(d["src"])) + d["src"].astype("<u2").tobytes() + np.round(np.clip(d["uv"], 0, 1) * 65535).astype("<u2").tobytes()
        for k in ("tris", "mid", "low", "least"):
            b += struct.pack("<i", len(d[k])) + d[k][:, ::-1].astype("<u2").tobytes()
        eyes = d["eyes"]
        side = np.arange(len(eyes)) >= len(eyes) // 2
        mid = np.where(side[:, None], d["iris"][1], d["iris"][0])
        ball = np.where(side[:, None], eyes[side].mean(0), eyes[~side].mean(0))
        uv = np.stack([.5 + .5 * (eyes[:, 0] - mid[:, 0]) / 11.5, np.where(eyes[:, 1] > ball[:, 1], .5 + .5 * (eyes[:, 2] - mid[:, 2]) / 11.5, 0)], -1)
        # Only the front of a ball is ever seen.
        seen = d["eye_tris"][(eyes[d["eye_tris"]][:, :, 1] > ball[d["eye_tris"][:, 0], 1][:, None] + 1).all(1)]
        b += struct.pack("<ii", len(eyes), len(seen)) + self.boxed(eyes) + np.round(np.clip(uv, 0, 1) * 65535).astype("<u2").tobytes() + seen[:, ::-1].astype("<u2").tobytes()
        b += struct.pack("<ii", len(d["men"]), len(d["names"]))
        for name in d["names"]:
            b += struct.pack("<i", len(name)) + name.encode()
        # Toward the collar everybody's neck comes to the same: the scans were cut off at all sorts of shoulders.
        neck = ease(-122, -84, d["at"][:, 2])[None, :, None]
        for moves in (d["men"] * neck, d["men_eyes"], d["shapes"] * neck, d["shapes_eyes"]):  # in five-hundredths of a millimetre, x's then y's then z's
            b += np.moveaxis(turned(moves), 2, 1).astype("<i2").tobytes()
        b += struct.pack("<iiffff", len(TURNS), len(HEIGHTS), TURNS[0], TURNS[1] - TURNS[0], HEIGHTS[0], HEIGHTS[1] - HEIGHTS[0])
        for w in walls:
            b += np.clip(w.g, 0, 999).astype("<f4").tobytes() + np.clip(w.edge, -999, 999).astype("<f4").tobytes()
        self.head = b

    def ribbons(self, name, strands, width, rng, columns=(0, 4), thin=.35, roll=30, loose=.25, bare=None, root=False):
        """Strands as ribbons lying along the head, each with a lock of hairs from one column of the picture. bare: how far his hairline
        must go back (0 to 1) before each is gone; none: never."""
        n, m, _ = strands.shape
        width = np.broadcast_to(width, n)
        d = unit(np.gradient(strands, axis=1))
        flat = strands.reshape(-1, 3).astype(f32)
        face = Near.out(flat).reshape(n, m, 3)
        side = unit(np.cross(d, face))
        a = np.radians(rng.normal(0, roll, n))[:, None, None]
        side = unit(side * np.cos(a) + np.cross(d, side) * np.sin(a))
        t = np.linspace(0, 1, m)[None, :]
        half = width[:, None] * (1 - thin * t ** 2) * .5
        # Lit as part of the whole head of hair, a little as itself.
        lit = unit(face * (1 - loose) + np.cross(side, d) * loose)
        # Deep inside it's dark: how much of the hair is further out than this.
        depth = Near.far(flat).reshape(n, m)
        outside = np.clip(depth / np.maximum(np.percentile(depth, 80), 1.5), 0, 1)
        shade = .60 + .40 * outside ** .7
        long = np.clip(np.linalg.norm(np.diff(strands, axis=1), axis=-1).sum(1) / 400, .01, 1)
        col = rng.integers(columns[0], columns[1], n) + 8 * rng.integers(0, 2, n)
        byte = lambda v: np.round(np.clip(v, 0, 1) * 255).astype("u1").tobytes()
        sign = lambda v: np.round(np.clip(turned(v), -1, 1) * 127).astype("i1").tobytes()
        tri, w = held(strands, root)
        b = struct.pack("<ii", n, m) + self.boxed(strands) + col.astype("u1").tobytes() + byte(rng.uniform(0, 1, n)) + byte(long) + byte(np.ones(n) if bare is None else bare)
        b += sign(side) + sign(lit) + byte(half / 12.5) + byte(shade) + tri.astype("<u2").tobytes() + w.tobytes()
        self.strands[name] = b
        print(f"MADE {name}: {n} strands of {m}", flush=True)

    def write(self, path):
        b = struct.pack("<i", 0x3250454C) + self.head + struct.pack("<i", len(self.strands))
        for name in sorted(self.strands):
            b += struct.pack("<i", len(name)) + name.encode() + self.strands[name]
        with open(path, "wb") as f:
            f.write(gzip.compress(b, 6, mtime=0))
        print("WROTE", path, os.path.getsize(path) // 1024, "KB, unpacked", len(b) // 1024)


# ---------------------------------------------------------------- what hair has to stay inside, and outside

def tree_of(build, clear=True):
    """Gear from build_models.py, in the head's own space. clear: with the parts you can see through."""
    b = BM.Body("t")
    build(b)
    b.bm.verts.ensure_lookup_table()
    v = [(-k.co.x * 1000, -k.co.y * 1000 - OUT * 1000, (k.co.z - UP) * 1000) for k in b.bm.verts]
    index = {k: i for i, k in enumerate(b.bm.verts)}
    return BVHTree.FromPolygons(v, [[index[k] for k in f.verts] for f in b.bm.faces if clear or b.mats[f.material_index] != "Visor"])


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

def grow(p, way, length, steps, rng, hang=0.0, lift=0.0, stiff=.6, comb=None, curl=(0, 60), frizz=0.0, clear=1.0, walls=(), cloth=None, clump=0.0, lie=None):
    """Strands from these roots. way: which way each sets off; length: mm each; comb(p, t): which way hair is combed there;
    curl: (how wide, mm; mm from turn to turn). Returns N x (steps + 1) x 3."""
    n = len(p)
    h = (length / steps)[:, None]
    d = unit(way)
    at = [p - Near.out(p) * .6]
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




def hair_and_beards(out, helmet, mask, shirt, big_shirt):
    waiting = []
    jobs = ThreadPoolExecutor(8)
    later = lambda fn, *a, **k: waiting.append(jobs.submit(fn, *a, **k))

    def turn_of(p):
        return np.degrees(np.arctan2(np.abs(p[:, 0]), p[:, 1]))

    # ---- on top
    def crown_way(p):
        """Away from the whorl at the back of the crown, along the skin."""
        return unit(p - np.array([8, -46, 86]))

    def edge(p, deep):
        """1 along the front of his hairline, nought this far (mm) behind it and round the sides."""
        s = Skull.scan(p)
        return ease(deep, deep * .4, Z.inside(s) * 9.3) * ease(72, 50, turn_of(p))

    def style(name, seed, count, long, steps, width, comb, where=Z.scalp, tame={}, loose=.25, fringe=900, stray=.05, columns=(0, 4), thin=.35, roll=28, up=.5, **how):
        """long(turn, p): how long by the way round. Grown bare-headed, then again inside a helmet and a mask."""
        for kind, wall in (("", None), ("Helmet", helmet), ("Mask", mask)):
            rng = np.random.default_rng(seed)
            p, n, s_ = roots(lambda s: where(s) * (.60 + .40 * ease(.2, 1.4, Z.inside(s))), count, rng)
            length = long(turn_of(p), p) * rng.uniform(.8, 1.12, len(p))
            use = dict(how)
            wide = np.full(len(p), width, f32)
            fine = np.zeros(len(p), bool)
            if wall is None and fringe:
                # The front edge, thick with short fine hair: you look straight in at the roots there.
                fp, fn, fs = roots(lambda s: ease(-.5, .5, Z.inside(s)) * ease(2.2, 1.0, Z.inside(s)) * (where(s) > 0) * ease(76, 60, np.degrees(np.arctan2(np.abs(s[:, 0]), s[:, 2]))) * (s[:, 2] > 0), fringe, rng)
                whole = long(turn_of(fp), fp)
                p, n, s_ = np.concatenate([p, fp]), np.concatenate([n, fn]), np.concatenate([s_, fs])
                length = np.concatenate([length, np.minimum(rng.uniform(12, 32, fringe) + np.clip(whole - 60, 0, 150) * rng.uniform(.15, .75, fringe), whole)])  # long hair's front goes back with the rest
                wide, fine = np.concatenate([wide, np.full(fringe, 3.0, f32)]), np.concatenate([fine, np.ones(fringe, bool)])
            if wall is not None:
                use.update(tame)
                use["lie"] = min(use.get("lie", 4), 5)
            else:
                # A few hairs that won't lie down.
                lost = rng.uniform(0, 1, len(p)) < stray
                fine |= lost
                wide[lost] = 3.0
                use["lie"] = use.get("lie", 4) * np.where(lost, 1.7, 1)
                length[lost] *= 1.08
            up_ = np.where(fine, np.minimum(up, .4), up)[:, None] if wall is None else .1
            s = grow(p, n * up_ + comb(p, 0), length, steps, rng, comb=comb, cloth=big_shirt if wall is mask else shirt, walls=(wall,) if wall else (), **use)
            # Nothing hangs in front of his eyes.
            across = ((s[..., 1] > 52) & (s[..., 2] < 42) & (np.abs(s[..., 0]) < 62)).any(1)
            s, wide, bare = s[~across], wide[~across], Z.temple(s_[~across])
            if wall is not None:
                s = out_from(s, wall)
                if len(s) < 25:
                    print("  nothing of", name, "shows under", kind)
                    continue
                wide, bare = width, None
            out.ribbons("Hair" + name + kind, s, wide, rng, columns, thin=thin, roll=roll, loose=loose, bare=bare)

    # Up off the forehead first: combed straight back from the temples it would lie along the hairline, across his brow.
    back = lambda p: np.stack([.10 * np.clip(p[:, 0] / 20, -1, 1), np.full(len(p), -1.0), 1.3 * edge(p, 26)], -1)
    down = lambda p, k=1.0: np.stack([0 * p[:, 0], 0 * p[:, 0], np.full(len(p), -k)], -1)
    upper = lambda p: ease(28, 70, p[:, 2])[:, None]

    def crop(p, t):
        # Forward and down over the front, as a short cut grows out from the crown.
        return crown_way(p) * .55 + np.where(p[:, 2:3] < 34, down(p, .5), 0)

    def swept(p, t):
        return back(p) * (.35 + .65 * upper(p)) + down(p, .75) * (1 - upper(p)) + np.stack([.10 * p[:, 0] / 70, 0 * p[:, 0], 0 * p[:, 0]], -1)

    def parted(p, t):
        """From a parting on his left, over to the right and back."""
        over = np.tanh((p[:, 0] + 44) / 7) * np.clip(1.15 - np.abs(p[:, 0]) / 78, 0, 1)
        return np.stack([over * .95 * upper(p)[:, 0], np.full(len(p), -.55), .8 * edge(p, 26)], -1) + down(p, .8) * (1 - upper(p))

    def wings(p, t):
        """Back off the face, over and behind the ears, turning out at the ends."""
        out_ = np.stack([p[:, 0], p[:, 1] - 10, 0 * p[:, 0]], -1)
        return back(p) * .55 * (.35 + .65 * upper(p)) + down(p, .8) * (1 - .8 * upper(p)) + unit(out_) * .75 * max(0, t - .62) / .38 * ease(-20, -70, p[:, 2])[:, None]

    def fall(p, t):
        return back(p) * .30 * (1 - t) + down(p, .55) * (1 - .8 * upper(p))

    def any_way(p, t):
        return unit(p - np.array([0, -8, 5])) * .55
    high = lambda a, b, p: ease(a, b, p[:, 2])

    later(style, "Crop", 1, 10500, lambda a, p: 8 + 12 * high(26, 75, p), 4, 2.4, crop, columns=(5, 8), up=.62, stiff=.7, clear=.5, lie=4.5, frizz=.13, roll=35, thin=.3, fringe=2200, clump=.12)
    later(style, "Fade", 8, 8600, lambda a, p: 2.5 + 24 * high(38, 74, p), 5, 2.5, lambda p, t: crop(p, t) + np.stack([0 * p[:, 0], .5 * upper(p)[:, 0], .3 * edge(p, 26)], -1), columns=(5, 8), up=.75, stiff=.7, clear=.4, lie=5.5, frizz=.12, roll=35, thin=.3, fringe=2000, clump=.15)
    later(style, "Swept", 2, 2700, lambda a, p: 24 + 44 * high(26, 75, p), 6, 7.6, swept, up=.8, stiff=.75, hang=.05, clear=.8, lie=11, clump=.25, frizz=.10)
    later(style, "Parted", 9, 2900, lambda a, p: 20 + 44 * high(26, 72, p), 7, 7.0, parted, up=.6, stiff=.7, hang=.42, clear=.8, lie=8, clump=.28, frizz=.07)
    later(style, "Flow", 3, 2200, lambda a, p: 74 + 66 * high(-36, 70, p) + 20 * ease(100, 150, a), 11, 9.5, wings, up=.55, stiff=.85, hang=.25, clear=1, lie=13, clump=.30, curl=(3.5, 95), frizz=.05)
    later(style, "Long", 4, 2100, lambda a, p: 220 + 76 * high(-36, 70, p), 16, 11.5, fall, up=.5, stiff=.9, hang=.65, clear=1, lie=15, clump=.30, curl=(4, 130), frizz=.05)
    later(style, "Mullet", 5, 2600, lambda a, p: np.where(a < 112, 15 + 14 * high(35, 80, p), 105 + 45 * high(-55, 35, p)), 9, 8.0, wings, up=.7, stiff=.8, hang=.25, clear=.8, lie=9, clump=.25, curl=(3, 80), frizz=.08)
    later(style, "Curls", 6, 2400, lambda a, p: 20 + 22 * high(9, 70, p), 9, 6.4, any_way, up=.9, stiff=.5, hang=.30, clear=1, lie=9, curl=(5.4, 18), frizz=.13, columns=(4, 6), roll=60, tame=dict(hang=.5))
    later(style, "Wild", 7, 2500, lambda a, p: 92 + 60 * high(-26, 70, p), 13, 8.2, lambda p, t: fall(p, t) * .9 + any_way(p, t) * .16 * (1 - t), up=.55, stiff=.75, hang=.8, clear=1, lie=15, curl=(6, 58), frizz=.15, columns=(4, 6), roll=50, clump=.26, tame=dict(hang=.7))

    # ---- on his face (where: in the scans' space)
    lip = lambda s: (np.abs(s[:, 0]) < 3.7) & (s[:, 1] > -3.3 - np.maximum(np.abs(s[:, 0]) - 2.6, 0) * 1.4) & (s[:, 1] < -1.3) & (s[:, 2] > 7.5)
    chin = lambda s: ease(-5.0, -7.3, s[:, 1]) * ease(1.5, 7.5, s[:, 2])

    # A long beard is longest at the chin and no shorter than it need be anywhere on the way there: there's no step in it.
    heavy = lambda s: ease(-.5, -8.0, s[:, 1]) ** 1.6 * ease(-3.0, 8.0, s[:, 2])

    def face_hair(name, seed, count, long, steps, width, where=None, hang=.5, curl=(1.5, 40), frizz=.12, lie=6, columns=(4, 6), stiff=.7, clump=.2, roll=40, thin=.5, forward=.25, gather=0.0, over=0.0):
        """over: how far a moustache may come down over his lips (mm)."""
        for kind, wall in (("", None), ("Mask", mask)):
            rng = np.random.default_rng(seed)
            grown = (lambda s: Z.beard(s) ** 1.4) if where is None else (lambda s: Z.beard(s) ** 1.4 * where(s))
            p, n, s_ = roots(lambda s: grown(s) * (1 + .8 * lip(s)), count, rng)
            m = lip(s_)
            side = np.sign(p[:, 0])[:, None] * np.array([1.0, 0, 0])
            ahead = unit(np.stack([p[:, 0] * .35, np.maximum(p[:, 1] - 20, 0), 0 * p[:, 0]], -1))
            # A moustache grows out and down from under his nose; the rest down and a little forward, back along the jaw.
            comb = np.where(m[:, None], side * (.25 + np.abs(p[:, :1]) / 30) + np.array([0, .25, -.55]), np.array([0, 0, -1.0]) * .8 + ahead * forward)
            length = long(s_) * rng.uniform(.72, 1.12, count) * (1 + .25 * (wall is not None) * chin(s_))
            # It thins out up his cheeks, shorter toward the edge.
            length = length * (.30 + .70 * np.clip(grown(s_), 0, 1) ** .8)
            trim = np.maximum(s_[:, 1] + 3.05, .15) * 9.3 / .85 + np.interp(np.abs(s_[:, 0]), [0, 1.6, 2.6, 3.4], [0, 1.5, 7, 17]) + over
            s = grow(p, n * .55 + comb * .8, np.where(m, np.minimum(length, trim), length), steps, rng, hang=hang, stiff=stiff, comb=lambda q, t: comb * .35 * (1 - t), curl=curl, frizz=frizz,
                     clear=.8, lie=np.where(m, np.minimum(lie, 6), lie), walls=(wall,) if wall else (), cloth=big_shirt if wall is mask else shirt, clump=clump)
            # A long one draws in toward its end, as a heavy beard does.
            if gather:
                low = ease(-100, -265, s[..., 2])
                s[..., 0] *= 1 - gather * low
                s[..., 0] *= 1 - .3 * ease(70, 150, np.abs(s[..., 0]))
            # Nothing grows across his mouth.
            q = Skull.scan(s)
            over_ = (np.abs(q[..., 0]) < 2.2) & (q[..., 1] < -3.15 - over * .1) & (q[..., 1] > -3.9) & (q[..., 2] > 8.5)
            keep = ~(over_.any(1) & m)
            # Finer toward the edge: a few wide locks there would look like blots.
            fine = min(.45, 2.0 / width)
            wide = np.where(m, np.minimum(width, 4.6), width) * (fine + (1 - fine) * ease(.15, .95, Z.beard(s_)))
            out.ribbons("Beard" + name + kind, s[keep], wide[keep], rng, columns, thin=thin, roll=roll, loose=.3)

    x_ = lambda s: np.abs(s[:, 0])
    goat = lambda s: np.maximum(lip(s), ease(3.4, 2.6, x_(s)) * (s[:, 2] > 5)) * 1.0
    circle = lambda s: np.maximum(lip(s), ((np.abs(x_(s) - 3.35) < .55) | (s[:, 1] < -5.6) & (x_(s) < 3.6)) * (s[:, 1] < -2.4) * (s[:, 2] > 5)) * 1.0
    chops = lambda s: ease(3.0, 3.8, x_(s)) * ease(-9.6, -7.8, s[:, 1])
    strap = lambda s: np.maximum(ease(-4.4, -5.6, s[:, 1] + np.maximum(x_(s) - 4.2, 0) * -1.1), (x_(s) > 6.2) * 1.0)
    later(face_hair, "Short", 11, 11000, lambda s: 5.5 + 4.5 * chin(s), 3, 1.9, hang=.35, curl=(0, 40), frizz=.10, lie=2.2, clump=.1, roll=30, thin=.4, columns=(6, 8), forward=.12)
    later(face_hair, "Full", 12, 7600, lambda s: 13 + 22 * chin(s), 5, 3.4, columns=(5, 8), lie=6, frizz=.10, curl=(1.2, 34))
    later(face_hair, "Big", 13, 4200, lambda s: 17 + 92 * heavy(s), 9, 7.0, lie=16, curl=(3, 55), frizz=.13, forward=.35, gather=.22, over=2)
    later(face_hair, "Mountain", 14, 4200, lambda s: 24 + 200 * heavy(s), 13, 9.0, lie=26, curl=(5, 75), frizz=.15, hang=.65, forward=.45, clump=.30, gather=.34, over=4)
    later(face_hair, "Moustache", 15, 1700, lambda s: 17 + 6 * x_(s) / 2, 4, 2.8, columns=(6, 8), where=lambda s: lip(s) * 1.0, curl=(0, 40), lie=4, frizz=.05, over=1)
    later(face_hair, "Horseshoe", 16, 1500, lambda s: 16 + 0 * s[:, 0], 4, 3.6, columns=(6, 8), where=lambda s: np.maximum(lip(s), (np.abs(x_(s) - 3.4) < .65) * (s[:, 1] < -2.4) * (s[:, 1] > -8.0) * (s[:, 2] > 4)) * 1.0, lie=4, frizz=.08, over=1)
    later(face_hair, "Goatee", 17, 1900, lambda s: 13 + 18 * chin(s), 5, 4.0, columns=(6, 8), where=goat, lie=6)
    later(face_hair, "Circle", 19, 4200, lambda s: 7 + 6 * chin(s), 4, 2.1, where=circle, lie=3, hang=.35, clump=.1, columns=(6, 8), roll=30)
    later(face_hair, "Chops", 18, 2400, lambda s: 16 + 0 * s[:, 0], 4, 4.2, columns=(6, 8), where=chops, lie=7)
    later(face_hair, "Strap", 20, 5600, lambda s: 8 + 6 * chin(s), 4, 2.2, where=strap, lie=3, hang=.35, clump=.1, columns=(6, 8), roll=30)

    # ---- eyebrows: up at the inner end, then out along the brow, the upper hairs lying down over the lower
    rng = np.random.default_rng(21)
    p, n, s_ = roots(Z.brow, 1300, rng)
    x, side = np.abs(s_[:, 0]), np.sign(p[:, 0])
    inner = ease(2.6, .9, x)
    way = np.stack([side * (1 - .65 * inner), 0 * x, .25 + .75 * inner - .75 * ease(3.6, 5.6, x) - np.where(s_[:, 1] > np.interp(x, Z.BROW_X, Z.BROW_Y), .35, -.15) * (1 - inner)], -1)
    way = way + rng.normal(0, .16, way.shape)
    way = unit(way - n * (way * n).sum(1, keepdims=True))
    long, rise, t = rng.uniform(5.2, 9, len(p)) * (1 - .35 * ease(4.6, 6, x)), rng.uniform(.5, 1.2, len(p)), np.linspace(0, 1, 4)
    s = p[:, None] - n[:, None] * .3 + way[:, None] * (long[:, None] * t)[..., None] + n[:, None] * (np.sin(t * 2.2) * rise[:, None])[..., None]
    middle = 1 - np.clip(np.abs(s_[:, 1] - np.interp(x, Z.BROW_X, Z.BROW_Y)) / np.interp(x, Z.BROW_X, Z.BROW_H), 0, 1)
    out.ribbons("Brows", s, .62, rng, (6, 8), thin=.5, roll=25, bare=np.clip(.25 + .5 * middle + rng.uniform(0, .5, len(p)), 0, 1))
    top = Skull.d["lash_upper"]
    out.ribbons("Lashes", Skull.d["lashes"], np.where(top, .55, .28), rng, (6, 8), thin=.7, roll=5, root=True)
    for w in waiting:
        w.result()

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


def strands(path):
    """Eight locks side by side, roots at the bottom. Red: each hair's own shade; green: which lies on top; alpha: where there's hair."""
    W, T = 256, 1024
    rng = np.random.default_rng(9)
    sheet = np.zeros((T, W * 8, 4), f32)
    for c in range(8):
        a, shade, over = np.zeros((T, W), f32), np.full((T, W), .5, f32), np.zeros((T, W), f32)
        count = (40, 36, 30, 20, 30, 24, 9, 4)[c]
        bold = 1 if c < 6 else 3.4 if c < 7 else 8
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
        strands(os.path.join(folder, "Strands.png"))
    if what in ("all", "meshes"):
        t0 = time.time()
        gear = [tree_of(lambda b: BM.helmet(b, {"Head": 1})), tree_of(lambda b: BM.mask(b))]
        helmet, mask = Wall(gear[0], near=1), Wall(gear[1])
        shirt, big_shirt = (Wall(tree_of(lambda b: BM.jersey(b, *size)), inside=False, near=0) for size in ((), (1.16, 1.18)))  # a goalie's is cut for his pads
        out = Out()
        out.skin(tree_of(lambda b: BM.helmet(b, {"Head": 1}), clear=False), gear[1], (helmet, mask))
        print("head", round(time.time() - t0, 1), "s")
        hair_and_beards(out, helmet, mask, shirt, big_shirt)
        out.write(os.path.join(folder, "People.bytes"))
        print("all", round(time.time() - t0, 1), "s")


if __name__ == "__main__":
    main()
