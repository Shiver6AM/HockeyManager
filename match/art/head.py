"""
A man's head as one formula: how far any point is from his skin, in millimetres.

The numbers are the usual ones for grown men (head 196 long, 153 wide, 230 from chin to crown, 139 across the cheekbones,
33 between the inner corners of the eyes, a nose 36 wide and 53 long, a mouth 52 wide). `Face` holds what differs from man to
man. build_heads.py turns it into meshes, and hair and beards use it to grow out of the skin and not through it.

x is out to his left (it's the same both sides), y the way he faces, z up; the middle is between his ears, level with his pupils.
"""
from dataclasses import dataclass
import numpy as np


@dataclass
class Face:
    wide: float = 1.0        # the whole head, side to side
    jaw: float = 1.0         # how square: the width of the jaw's corners
    chin: float = 0.0        # further out (mm)
    chin_wide: float = 1.0
    long: float = 0.0        # longer from nose to chin (mm)
    nose: float = 1.0        # how far it stands out
    nose_wide: float = 1.0
    nose_long: float = 0.0
    bridge: float = 0.0      # a bump on it (mm)
    bent: float = 0.0        # broken once: to one side (mm)
    brow: float = 1.0        # how heavy
    deep: float = 0.0        # eyes set further back (mm)
    lids: float = 1.0        # how open
    lips: float = 1.0        # how full
    mouth: float = 1.0       # how wide
    cheek: float = 1.0       # cheekbones
    full: float = 0.0        # weight in the cheeks and under the jaw (mm)
    ears: float = 1.0        # how far out


EYE = (32.0, 74.5, 0.0)  # the middle of the eyeball
BALL = 12.2


def smooth_min(a, b, k):
    h = np.clip(.5 + .5 * (b - a) / k, 0, 1)
    return b + (a - b) * h - k * h * (1 - h)


def smooth_max(a, b, k):
    return -smooth_min(-a, -b, k)


def bump(t):
    """1 at nought, falling smoothly to nothing at one."""
    t = np.clip(np.abs(t), 0, 1)
    return (1 - t * t) ** 2


def step(a, b, t):
    t = np.clip((t - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def ellipsoid(p, c, r, turn=None):
    x, y, z = p[0] - c[0], p[1] - c[1], p[2] - c[2]
    if turn is not None:
        axis, a = turn
        s, k = np.sin(np.radians(a)), np.cos(np.radians(a))
        if axis == "x":
            y, z = k * y + s * z, -s * y + k * z
        elif axis == "y":
            x, z = k * x + s * z, -s * x + k * z
        else:
            x, y = k * x + s * y, -s * x + k * y
    a = np.sqrt((x / r[0]) ** 2 + (y / r[1]) ** 2 + (z / r[2]) ** 2)
    b = np.sqrt((x / r[0] ** 2) ** 2 + (y / r[1] ** 2) ** 2 + (z / r[2] ** 2) ** 2)
    return a * (a - 1) / np.maximum(b, 1e-6)


def rod(p, a, b, ra, rb):
    """From a to b, as thick as ra at one end and rb at the other."""
    a, b = np.array(a, np.float32), np.array(b, np.float32)
    d = b - a
    x, y, z = p[0] - a[0], p[1] - a[1], p[2] - a[2]
    t = np.clip((x * d[0] + y * d[1] + z * d[2]) / max(1e-6, float(d @ d)), 0, 1)
    return np.sqrt((x - t * d[0]) ** 2 + (y - t * d[1]) ** 2 + (z - t * d[2]) ** 2) - (ra + (rb - ra) * t)


def curve(points, n=20):
    """A smooth line through points (each any number of numbers)."""
    pts = np.array(points, np.float32)
    k = len(pts)
    ext = np.vstack([2 * pts[0] - pts[1], pts, 2 * pts[-1] - pts[-2]])
    out = []
    for t in np.linspace(0, k - 1, n):
        i = min(int(t), k - 2)
        f = t - i
        a, b, c, d = ext[i], ext[i + 1], ext[i + 2], ext[i + 3]
        out.append(.5 * (2 * b + (c - a) * f + (2 * a - 5 * b + 4 * c - d) * f * f + (3 * b - a - 3 * c + d) * f ** 3))
    return np.array(out, np.float32)


def rope(p, points, n=14):
    """Along a curve of (x, y, z, thickness)."""
    pts, d = curve(points, n), None
    for a, b in zip(pts, pts[1:]):
        r = rod(p, a[:3], b[:3], a[3], b[3])
        # Rounder the further off, or the bends would leave a crease in whatever it's blended with.
        d = r if d is None else smooth_min(d, r, .05 + .22 * np.maximum(np.minimum(d, r), 0))
    return d


def along(z, at, v):
    """A smooth line through values at heights (heights going up)."""
    at, v = np.array(at, np.float64), np.array(v, np.float64)
    m = np.zeros_like(v)
    s = np.diff(v) / np.diff(at)
    m[1:-1] = np.where(s[1:] * s[:-1] > 0, 2 * s[1:] * s[:-1] / (s[1:] + s[:-1] + 1e-12 * np.sign(s[1:] + s[:-1] + 1e-30)), 0)
    m[0], m[-1] = s[0], s[-1]
    z = np.clip(z, at[0], at[-1])
    i = np.clip(np.searchsorted(at, z, side="right") - 1, 0, len(at) - 2)
    h = at[i + 1] - at[i]
    t = (z - at[i]) / h
    return ((1 + 2 * t) * (1 - t) ** 2 * v[i] + t * (1 - t) ** 2 * h * m[i] + t * t * (3 - 2 * t) * v[i + 1] + t * t * (t - 1) * h * m[i + 1]).astype(np.float32)


def face_front(p, f):
    """The front half without its nose, eyes and lips: a slice at every height, round in front and as wide as it is there."""
    x, y, z = p
    # Squeeze or stretch everything under the nose.
    low = 1 + f.long / 66
    zz = np.where(z < -52, -52 + (z + 52) / low, z)
    Z = [-126, -119, -112, -104, -94, -84, -72, -58, -44, -30, -14, 0, 14, 26, 40, 56, 74, 92, 106, 116]
    front = along(zz, Z, [58, 74, 85, 90.5, 88.5, 89.5, 93, 94, 90, 86.5, 84.5, 84.5, 88, 92.0, 92.5, 88.5, 79, 62, 44, 34])
    front = front + f.chin * bump((zz + 106) / 24)
    side = along(zz, Z, [15, 22, 28.5, 35.5, 43, 49.5, 56, 61, 64.8, 67, 68, 68, 67.5, 67, 66.5, 64.5, 58, 45, 31, 22])
    side = side * f.wide + (f.jaw - 1) * 60 * bump((zz + 82) / 46) + f.full * bump((zz + 66) / 50)
    back = along(zz, Z, [22, 20, 17, 14, 11, 9, 7, 6, 5, 4, 4, 4, 4, 2, 0, -2, -3, -3, -3, -3])
    n = along(zz, Z, [2.0, 2.0, 2.05, 2.1, 2.1, 2.1, 2.1, 2.1, 2.1, 2.1, 2.15, 2.2, 2.22, 2.25, 2.25, 2.25, 2.2, 2.1, 2.05, 2.0])
    u, v = np.abs(x) / side, np.maximum(y - back, 0) / (front - back)
    r = (u ** n + v ** n + 1e-9) ** (1 / n)
    # How far off, roughly: along the way out, less for how steeply the slices change.
    size = np.sqrt(x * x + np.maximum(y - back, 0) ** 2) / np.maximum(r, .05)
    d = (r - 1) * np.minimum(size, 95) * .82
    return smooth_max(smooth_max(np.maximum(d, -126.0 - zz), z - 98, 22), -y - 6, 30)


def ear(p, f):
    """Its own shape, then stood off the side of the head and tipped back."""
    x, y, z = p
    out = np.radians(18 * f.ears + 3)
    x0, y0, z0 = 71.0 * f.wide, -5.0, -17.0
    a, b, c = x - x0, y - y0, z - z0
    t = np.radians(-9)
    b, c = np.cos(t) * b + np.sin(t) * c, -np.sin(t) * b + np.cos(t) * c
    # u: from its front edge back; w: out from the head
    u, w = -b * np.cos(out) + a * np.sin(out), b * np.sin(out) + a * np.cos(out)
    q = (u, w, c)
    plate = ellipsoid(q, (13, 1.0, 3), (17.5, 2.6, 27))
    rim = rope(q, [(3, .5, 6, 2.2), (0.5, 2.6, 16, 2.6), (6, 4.2, 28.5, 3.0), (17, 5.2, 31.5, 3.2), (27, 5.4, 22, 3.2), (29.5, 5.0, 8, 2.9), (26, 4.2, -8, 2.6), (19, 3.2, -20, 2.8)], 22)
    inner = rope(q, [(12, 3.0, 22, 1.6), (19, 4.6, 14, 2.6), (20.5, 5.4, 2, 2.9), (16.5, 5.2, -10, 2.8), (10.5, 5.0, -14.5, 2.9)], 14)
    lobe = ellipsoid(q, (10.0, 2.4, -22.5), (7.8, 3.2, 8.0))
    tragus = rope(q, [(-3.5, .8, -1, 2.6), (0.2, 3.0, -4.5, 2.7), (-1.5, 1.4, -10, 2.4)], 10)
    d = smooth_min(plate, rim, 2.0)
    d = smooth_min(d, inner, 2.4)
    d = smooth_min(d, lobe, 5.0)
    bowl = ellipsoid(q, (8.8, 6.0, -3), (8.8, 5.0, 11.5))
    d = smooth_max(d, -bowl, 2.0)
    d = smooth_min(d, tragus, 3.6)
    d = smooth_max(d, -ellipsoid(q, (24.4, 6.2, 9), (1.6, 2.4, 14)), 1.5)
    return d


def lid_lines(x, f):
    """The upper and lower edges of the opening of the eye, by how far out from the middle of the ball."""
    u = np.clip((x - EYE[0] - .6) / 15.2, -1, 1)  # -1 the inner corner, 1 the outer
    tilt = 1.3 * u
    up = 4.2 * f.lids * np.maximum(1 - np.abs(u + .08) ** 2.3, 0) ** .82
    down = -4.2 * np.maximum(1 - np.abs(u - .12) ** 2.5, 0) ** .9
    return up + tilt, down + tilt, u


def head(p, f=Face(), eyes=True, parts=None):
    x = np.sqrt(p[0] ** 2 + .5).astype(np.float32)
    y, z = p[1], p[2]
    mid = p[0]
    q = (x, y, z)
    skull = ellipsoid(q, (0, -4, 23), (76.5 * f.wide, 95, 91))
    d = smooth_min(skull, face_front(q, f), 16)
    # neck: a column leaning forward, the cords down its sides, his Adam's apple
    neck = rod(q, (0, -20, -20), (0, -34, -190), 52, 60)
    neck = smooth_min(neck, rod(q, (46, -14, -48), (16, 20, -176), 11, 9), 14)
    neck = smooth_min(neck, ellipsoid(q, (0, 24, -146), (9, 11, 13)), 12)
    neck = smooth_min(neck, rod(q, (22, -56, -40), (40, -66, -190), 24, 34), 20)
    d = smooth_min(d, neck, 15)
    d = smooth_min(d, ellipsoid(q, (0, 40, -112), (34, 34, 10)), 14) if f.full > 2 else d
    low = f.long
    # temples, a little hollow; the line the jaw makes; the hollow under the cheekbone
    d = smooth_max(d, -ellipsoid(q, (88 * f.wide, 62, 26), (21, 44, 40)), 28)
    d = smooth_min(d, rod(q, (51 * f.wide * f.jaw, 10, -66), (25 * f.jaw, 63, -101 - low), 7, 8), 22)
    d = smooth_min(d, rod(q, (57 * f.wide, 10, -24), (50.5 * f.wide * f.jaw, 12, -68), 6.5, 6.5), 28)  # and the muscle up from its corner
    d = smooth_min(d, rope(q, [(36 * f.wide, 70, -27, 7 * f.cheek), (49 * f.wide, 57.5, -22, 7.5 * f.cheek), (59 * f.wide, 38, -18, 6), (63 * f.wide, 16, -17, 5)], 10), 16)
    d = smooth_max(d, -ellipsoid(q, (97 * f.wide, 74, -58), (27 - f.full, 52, 46)), 36)
    # the brow, heavier over the outside of the eye
    d = smooth_min(d, rope(q, [(4, 86.0, 15.5, 6.0), (17, 87.0, 17, 6.6 * f.brow), (32, 83.5, 18.5, 6.8 * f.brow), (44, 73.5, 15.5, 5.8 * f.brow), (50, 63.5, 7, 4.2)], 12), 9)
    # the sockets
    d = smooth_max(d, -ellipsoid(q, (31, 94, 3), (18.5, 15.5 + f.deep, 12.0)), 9)
    d = smooth_max(d, -ellipsoid(q, (17.5, 92, 3), (6.5, 9.5, 10)), 7)
    # the soft of the cheek, and the muscle round the mouth: the fold from the nose runs where they meet
    cheeks = ellipsoid(q, (33, 61, -37), (24, 22.5, 26), ("y", -18))
    d = smooth_min(d, cheeks, 18)
    # and the flat of the cheek from there back to the corner of the jaw
    d = smooth_min(d, rod(q, (43, 50, -44), (42.5 * f.wide, 22, -72), 9.5, 9.5), 20)
    muzzle = ellipsoid(q, (0, 60, -70 - low * .6), (39, 33.5, 27))
    d = smooth_min(d, muzzle, 9)
    # chin
    d = smooth_min(d, ellipsoid(q, (0, 79 + f.chin, -105 - low), (19 * f.chin_wide, 15.5, 13)), 13)
    d = smooth_max(d, -rope(q, [(17, 91, -91 - low * .8, 2.0), (9, 97.0, -90.5 - low * .8, 2.6), (0, 99.0, -90 - low * .8, 3.0)], 8), 9)

    # ---- the nose
    s, w, nl = f.nose, f.nose_wide, f.nose_long
    nx = np.sqrt((mid - f.bent * bump((z + 14) / 26)) ** 2 + .3)
    n = (nx, y, z)
    tip = 84 + 23 * s
    ridge = [(0, 83.5, 14, 4.6), (0, 86.0 + 1.5 * s, 3, 5.0), (0, 84 + 11 * s + f.bridge, -12, 5.6), (0, 84 + 17.5 * s + f.bridge * .4, -24 - nl * .6, 6.4), (0, tip - 2.5, -35 - nl, 7.6)]
    nose = rope(n, ridge, 14)
    nose = smooth_min(nose, rod(n, (8.0, 80.5, -8), (11.5 * w, 86.5, -37 - nl), 6.0, 8.6), 10)  # its sides
    nose = smooth_min(nose, rod(n, (0, 78, 4), (0, 92, -38 - nl), 7.0, 10.5 * w), 6)
    ball = ellipsoid(n, (3.2, tip - .6, -38.0 - nl), (8.2 * w, 8.0, 7.8))
    nose = smooth_min(nose, ball, 8)
    wing = ellipsoid(n, (12.0 * w, 94.0, -42.5 - nl), (5.8, 10.4, 7.0), ("z", 16))
    nose = smooth_min(nose, wing, 5.0)
    nose = smooth_min(nose, rod(n, (0, tip + 1, -44 - nl), (0, 92, -52 - nl * .5), 3.4, 4.0), 3.5)
    d = smooth_min(d, nose, 6.5)
    hole = ellipsoid(n, (7.0 * w, 98.0 + 3 * (s - 1), -49.5 - nl), (3.3, 6.0, 5.6), ("z", 20))
    d = smooth_max(d, -hole, 1.6)

    # ---- the mouth
    m = f.mouth * 1.0
    zl = -72.5 - low * .5
    d = smooth_max(d, -rod(q, (0, 101.6, -54 - nl * .5), (0, 100.0, zl + 9.5), 2.3, 3.2), 3.5)  # under the nose
    full = f.lips * .78
    # (The muzzle is round: a lip has to keep outside it all the way to the corner, or only its middle shows and he's blowing a kiss.)
    top = rope(q, [(26.0 * m, 83.4, zl - 1.6, 1.2), (19.5 * m, 87.6, zl + .6, 3.1 * full), (11 * m, 91.6, zl + 2.7, 3.9 * full), (4.5, 93.4, zl + 3.9, 4.1 * full), (0, 93.3, zl + 2.9, 4.2 * full)], 14)
    bottom = rope(q, [(25.5 * m, 83.0, zl - 2.4, 1.2), (18.5 * m, 86.8, zl - 4.0, 3.5 * full), (9 * m, 90.8, zl - 6.0, 5.2 * full), (0, 91.8, zl - 6.6, 5.6 * full)], 14)
    d = smooth_min(d, top, 3.4)
    d = smooth_min(d, bottom, 4.2)
    seam = rope(q, [(27.0 * m, 86.0, zl - 1.8, .3), (19 * m, 91.6, zl - .8, .5), (10 * m, 96.2, zl - .9, .7), (4, 97.9, zl - 1.5, .8), (0, 97.7, zl - 1.9, .8)], 14)
    d = smooth_max(d, -seam, 2.2)
    d = smooth_max(d, -ellipsoid(q, (28.5 * m, 90.5, zl - 2.2), (1.9, 2.6, 2.4)), 6)  # the corners, tucked in
    # the fold from the wing of the nose out past the corner of the mouth
    d = smooth_max(d, -rope(q, [(22.5 * w, 90.0, -46 - nl, .2), (26, 88.0, -54, .5), (31, 84.0, -63, .7), (34.5, 79.5, -73, .3)], 10), 5.5)

    # ---- the eyes
    ex, ey, ez = EYE
    ey = ey - f.deep
    r = np.sqrt((x - ex) ** 2 + (y - ey) ** 2 + (z - ez) ** 2)
    up, down, u = lid_lines(x, f)
    lids = np.maximum(r - (BALL + 2.0), ey - 2 - y)
    d = smooth_min(d, lids, 3.2)
    d = smooth_min(d, rope(q, [(15.5, 80.5 - f.deep, -1.2, 1.6), (19, 82 - f.deep, -1.0, 1.4)], 3), 2.4)  # the inner corner
    # the fold of skin that hangs from the brow over the outside of it
    d = smooth_min(d, rope(q, [(27, 85.5 - f.deep, 12.6, 2.0), (33, 84.5 - f.deep, 12.2, 2.8), (40, 80.5 - f.deep, 10.0, 3.2), (49, 71.5 - f.deep, 4.0, 2.6)], 10), 5.5)
    # the crease over the upper lid, and the softer one under the lower
    d = smooth_max(d, -rope(q, [(18.5, 88 - f.deep, 4.6, .5), (25, 90.8 - f.deep, 8.4, .9), (33, 91.0 - f.deep, 9.6, 1.0), (41, 87.2 - f.deep, 8.0, .9), (48.5, 80 - f.deep, 3.0, .5)], 12), 2.6)
    d = smooth_max(d, -rope(q, [(20, 88.5 - f.deep, -7.6, .6), (28, 90.5 - f.deep, -10.6, .8), (38, 87.5 - f.deep, -10.4, .7), (46, 81 - f.deep, -6.6, .4)], 10), 4.0)
    inside = np.minimum(up - (z - ez), (z - ez) - down)
    gap = (inside - np.maximum(np.abs(x - ex - .6) - 15.2, 0)) * .85
    opening = np.maximum(-gap, ey - y)
    d = smooth_max(d, -opening, 1.1)
    if eyes:
        d = np.maximum(d, -(r - (BALL + .25)))  # room for the ball

    e = ear(q, f)
    d = smooth_min(d, e, 2.2)
    if parts is not None:
        parts.update(lips=np.minimum(top, bottom), nose=nose, ear=e, lids=lids, opening=opening, hole=hole)
    return d


def cells(p, size, seed=0):
    """Smooth noise from -1 to 1: lumps about this big (mm)."""
    q = [k / size + 37.7 * seed for k in p]
    i = [np.floor(k).astype(np.int64) for k in q]
    f = [k - np.floor(k) for k in q]
    f = [k * k * (3 - 2 * k) for k in f]
    out = 0
    for a in (0, 1):
        for b in (0, 1):
            for c in (0, 1):
                h = (i[0] + a) * 374761393 + (i[1] + b) * 668265263 + (i[2] + c) * 1274126177 + seed * 9176
                h = (h ^ (h >> 13)) * 1103515245 & 0x7fffffff
                v = ((h ^ (h >> 16)) & 0xffff) / 32767.5 - 1
                out = out + v * (f[0] if a else 1 - f[0]) * (f[1] if b else 1 - f[1]) * (f[2] if c else 1 - f[2])
    return out


def brow_at(x, f=Face()):
    """How high the middle of an eyebrow is, this far out."""
    return along(x, [6, 14, 24, 34, 44, 54], [15.7, 16.4, 17.8, 19.1, 18.4, 14.9])


def beard_zone(p, f=Face()):
    """How much hair grows on his face here: 1 where a beard is full, nought where he'd never need to shave."""
    x, y, z = np.abs(p[0]), p[1], p[2]
    zl = -72.5 - f.long * .5
    # The top edge runs from the sideburn along the cheek to the corner of the lip.
    top = along(x, [0, 10, 26, 38, 52, 60, 66], [-51, -52, -58, -50, -40, -18, 6])
    cheek = step(8, -13, z - top - 3.5 * cells([p[0], 0 * y, z], 7, 31) - 2.5 * cells([p[0], 0 * y, z], 2.5, 32))  # it thins out: no line across his cheek
    throat = step(-150, -122, z + np.maximum(0, (30 - y)) * .35)
    front = step(6, 24, y + np.maximum(0, -40 - z) * .55)
    lip = step(.6, 2.6, np.sqrt((x / 4.6) ** 2 + ((z - zl) * .42) ** 2) - 3.6) * 1.0
    lip = np.where((y > 80) & (x < 27), step(5.6, 7.4, np.abs(z - zl + 1.5) + np.maximum(x - 12, 0) * .42), 1)
    under = 1 - .55 * bump((x - 15) / 7) * bump((z - zl + 16) / 7)
    return cheek * throat * front * lip * under


def paint(p, f, parts):
    """The colour of an ordinary fair skin here, before the shader tints it (linear light, 0-1)."""
    x, y, z = np.abs(p[0]), p[1], p[2]
    base = np.array([.56, .325, .225], np.float32)
    c = np.repeat(base[None], x.size, 0).reshape(x.shape + (3,)).astype(np.float32)

    def tint(to, how):
        nonlocal c
        c = c * (1 - how[..., None]) + np.array(to, np.float32) * how[..., None]
    red = (.60, .22, .15)
    tint(red, .30 * np.exp(-((x - 40) / 18) ** 2 - ((z + 34) / 16) ** 2) * step(20, 50, y) * (1 + .8 * cells(p, 7, 8)).clip(0, 2))
    tint(red, .30 * np.exp(-(x / 15) ** 2 - ((z + 38) / 12) ** 2) * step(92, 104, y))
    tint(red, .32 * step(3, -.5, parts["ear"]))
    tint(red, .20 * np.exp(-(x / 16) ** 2 - ((z + 104) / 10) ** 2) * step(70, 85, y))
    tint((.62, .42, .28), .35 * step(20, 55, z) * step(20, 60, y))                 # paler up top
    tint((.40, .20, .17), .45 * np.exp(-((x - 30) / 14) ** 2 - ((z + 11) / 5.5) ** 2) * step(66, 78, y))  # under the eyes
    tint((.42, .19, .15), .40 * step(4, .5, parts["lids"]) * step(60, 75, y))
    zl = -72.5 - f.long * .5
    lip = step(2.6, .9, parts["lips"]) * step(76, 82, y) * step(27.5 * f.mouth, 24 * f.mouth, x)
    tint((.43, .185, .145), .60 * lip)
    tint((.16, .035, .03), .75 * lip * bump((z - zl + 1.0) / 2.0))
    tint((.20, .05, .04), .8 * step(1.0, -2.0, parts["hole"]))
    blot = .5 * cells(p, 14, 1) + .3 * cells(p, 6, 2) + .2 * cells(p, 2.5, 3)
    # blood near the surface comes and goes over a few millimetres, and more over the cheeks, chin and throat than the brow
    flush = .6 * cells(p, 9, 5) + .4 * cells(p, 3.2, 6)
    c = c * (1 - .20 * (np.clip(flush, -.2, 1) * step(45, -5, z))[..., None] * np.array([.10, 1.0, .95], np.float32))
    c = c * (1 + .17 * blot[..., None] * np.array([.6, 1.1, 1.2], np.float32))
    return np.clip(c, 0, 1)


# ---------------------------------------------------------------- what makes one man look different from the next

def gauss(p, c, r, both=True):
    """How near a point is to a spot: 1 there, fading over r (mm; one number or three)."""
    r = np.broadcast_to(np.array(r, np.float32), 3)
    x = np.abs(p[0]) if both else p[0]
    return np.exp(-(((x - c[0]) / r[0]) ** 2 + ((p[1] - c[1]) / r[1]) ** 2 + ((p[2] - c[2]) / r[2]) ** 2))


def spread(p, c, r, by):
    """Pushed apart from (or into) the middle line round a spot."""
    return gauss(p, c, r) * by


def _x(p, v):
    return np.stack([np.sign(p[0]) * np.minimum(1, np.abs(p[0]) / 4) * v, 0 * v, 0 * v], -1)


def _y(p, v):
    return np.stack([0 * v, v, 0 * v], -1)


def _z(p, v):
    return np.stack([0 * v, 0 * v, v], -1)


def _blink(p):
    """The upper lid drawn down over the ball."""
    ex, ey, ez = EYE
    x, y, z = np.abs(p[0]) - ex, p[1] - ey, p[2] - ez
    r = np.sqrt(x * x + y * y + z * z)
    near = step(BALL + 8.5, BALL + 3.4, r) * step(0, 5, y) * step(16.5, 13, np.abs(x))
    a = np.degrees(np.arctan2(z, np.maximum(y, .1)))
    turn = np.radians(np.where(a > -4, 38 * step(62, 24, a), 0) * near) * step(-6, 2, a)
    c, s = np.cos(turn), np.sin(turn)
    return np.stack([0 * x, y * c + z * s - y, -y * s + z * c - z], -1)


def _socket(p):
    """1 at the eyeball and its lids, all moving as one, fading out by the bridge of the nose and the temple."""
    r = np.sqrt((np.abs(p[0]) - EYE[0]) ** 2 + (p[1] - EYE[1]) ** 2 * .5 + (p[2] - EYE[2]) ** 2)
    return step(38, 17, r) * step(3, 14, np.abs(p[0]))


def _low(p):
    return step(-48, -112, p[2]) * step(-40, 20, p[1])


SHAPES = {
    "Wide": lambda p: _x(p, .072 * np.abs(p[0]) * step(-150, -100, p[2])),
    "Jaw": lambda p: _x(p, gauss(p, (52, 16, -76), (30, 34, 26)) * 8.5),
    "Chin": lambda p: _y(p, gauss(p, (0, 90, -106), (24, 26, 17)) * 8),
    "ChinWide": lambda p: _x(p, gauss(p, (15, 82, -106), (18, 30, 16)) * 5),
    "Long": lambda p: _z(p, -10 * step(-46, -104, p[2]) * step(-30, 15, p[1]) * step(-190, -135, p[2])),
    "Nose": lambda p: _y(p, gauss(p, (0, 112, -34), (13, 24, 24)) * 8.5),
    "NoseWide": lambda p: _x(p, gauss(p, (12, 98, -40), (10, 16, 13)) * 5),
    "NoseLong": lambda p: _z(p, gauss(p, (0, 106, -44), (17, 22, 17)) * -7),
    "Bridge": lambda p: _y(p, gauss(p, (0, 100, -13), (9, 16, 12)) * 5.6),
    "Bent": lambda p: np.stack([gauss(p, (0, 104, -22), (15, 18, 20)) * 4, 0 * p[0], 0 * p[0]], -1),
    "Brow": lambda p: _y(p, gauss(p, (24, 90, 17), (24, 20, 9)) * 5.6),
    "Lips": lambda p: _y(p, gauss(p, (0, 94, -73), (27, 16, 9)) * 2.2) + _z(p, gauss(p, (0, 94, -66.5), (24, 14, 5)) * 1.7 - gauss(p, (0, 94, -81), (23, 14, 6)) * 1.9),
    "Mouth": lambda p: _x(p, gauss(p, (24, 88, -73), (15, 16, 10)) * 5.5),
    "Cheek": lambda p: _x(p, gauss(p, (54, 48, -22), (22, 30, 15)) * 6.5) + _y(p, gauss(p, (46, 62, -22), (20, 24, 14)) * 2.5),
    "Full": lambda p: _x(p, gauss(p, (52, 48, -62), (26, 34, 28)) * 7.5) + _y(p, gauss(p, (18, 60, -122), (34, 34, 18)) * 7) + _z(p, gauss(p, (10, 45, -122), (34, 34, 16)) * -5),
    "Ears": lambda p: _x(p, step(66, 82, np.abs(p[0])) * gauss(p, (78, -16, -18), (40, 26, 40)) * 6),
    "Lids": lambda p: _blink(p) * .17,
    "BrowHigh": lambda p: _z(p, gauss(p, (28, 88, 21), (34, 20, 13)) * 4.0),
    "Slope": lambda p: _y(p, gauss(p, (0, 78, 62), (60, 34, 26)) * -6),
    "Apart": lambda p: _x(p, _socket(p) * 2.6),
    "Tilt": lambda p: _z(p, _socket(p) * np.clip(np.abs(p[0]) - EYE[0], -18, 18) * .11 * step(74, 84, p[1])),
    "Corners": lambda p: _z(p, gauss(p, (27, 86, -75), (10, 16, 10)) * 2.6),
    "MouthLow": lambda p: _z(p, gauss(p, (0, 94, -74), (36, 34, 16)) * -3.2),
    "Fold": lambda p: _y(p, gauss(p, (27, 88, -57), (5, 14, 15)) * -1.7 + gauss(p, (36, 76, -44), (11, 18, 14)) * 1.8),
    "Tip": lambda p: _z(p, gauss(p, (0, 107, -40), (13, 15, 13)) * 4.0),
    "Bags": lambda p: _y(p, gauss(p, (31, 86, -14.5), (12, 12, 3.6)) * 1.5 - gauss(p, (31, 86, -21), (13, 12, 3.4)) * .9),
    "BrowArch": lambda p: _z(p, gauss(p, (40, 82, 19), (14, 20, 10)) * 3.0),
    "BrowInner": lambda p: _z(p, gauss(p, (13, 92, 16), (12, 20, 10)) * 2.6),
    "BrowThick": lambda p: _z(p, (p[2] - brow_at(np.abs(p[0]))) * .42 * np.exp(-((p[2] - 18) / 7) ** 2) * step(50, 70, p[1]) * step(62, 54, np.abs(p[0]))),
    "Blink": _blink,
}


# ---------------------------------------------------------------- where hair grows on top

def hairline(turn):
    """How low hair grows, by the way round his head: 0 is his face, 180 the back (degrees)."""
    return along(np.abs(turn), [0, 12, 24, 34, 42, 50, 57, 64, 71, 80, 87, 96, 108, 118, 132, 150, 180],
                 [65, 67, 71, 73, 70, 60, 45, 26, -2, -14, 16, 27, 18, -16, -58, -74, -80])


def scalp_zone(p):
    x, y, z = p
    turn = np.degrees(np.arctan2(np.abs(x), y))
    wander = 2.6 * cells([x, y, 0 * z], 9, 5) + 2.4 * cells([x, y, 0 * z], 3, 6)
    # It thins out toward the edge: nobody's hair starts at a line, and at the temples it starts gradually.
    side = np.exp(-((turn - 46) / 20) ** 2)
    return step(-6 - 5 * side, 11 + 8 * side, z - hairline(turn) - wander * (1 + .6 * side))
