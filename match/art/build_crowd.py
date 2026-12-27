"""The people in the seats: sixteen figures sculpted as formulas (their heads are head.py's), each at three sizes, with
a sheet that says what every bit of them is made of, and the ways they sit, clap and jump up.

    blender -b -P match/art/build_crowd.py -- match/unity/Assets/Match/Resources/People [only]

Writes Crowd.bytes (meshes, bones, poses), CrowdZones.png (red trim, green skin, blue hair, alpha trousers; the rest is his shirt; red on
top of skin is how flushed it is, and all three at once the white of an eye) and
CrowdShape.png (which way the surface faces, and how dark it is in the folds). Millimetres here; the middle of the hips is the
origin, he faces +y, his right hand is +x. Everybody is sculpted half sitting down, so that neither sitting nor standing is far to bend.
"""
import gzip
import os
import pickle
import struct
import subprocess
import sys
import tempfile
import time
from concurrent.futures import ThreadPoolExecutor

import bpy
import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import head as H  # noqa: E402
from head import along, bump, cells, ellipsoid, rod, rope, smooth_max, smooth_min, step  # noqa: E402

ARGS = sys.argv[sys.argv.index("--") + 1:]
sys.argv = [sys.argv[0], "--"]
from build_heads import mesh_of  # noqa: E402

OUT, ONLY = ARGS[0], ARGS[1].split(",") if len(ARGS) > 1 else None
SHEET = 4096


def unit(v):
    v = np.array(v, np.float64)
    return v / np.linalg.norm(v)


THIGH, SHIN, UPPER, FORE, HAND = 430., 420., 285., 245., 95.
SIT_THIGH, SIT_SHIN = unit((.10, .70, -.70)), unit((0, 0, -1))
ARM, LOWER = unit((.60, .35, -.72)), unit((.12, .86, -.50))
NECK, SKULL = np.array((0, -8., 588.)), np.array((0, 14., 742.))

MAN, WOMAN = dict(wide=1., bust=0., belly=0.), dict(wide=.86, bust=16., belly=-6.)
LADY = H.Face(wide=.93, jaw=.84, nose=.82, brow=.35, lips=1.3, chin=-3, nose_wide=.88, cheek=1.1)
WHO = [
    dict(name="jersey", **MAN, top="jersey", hair="short", size=1.00, face=H.Face(nose=1.08, jaw=1.06, lips=.9, lids=.9), number="19"),
    dict(name="capjersey", wide=1.03, bust=0, belly=14, top="jersey", hair="cap", size=1.01, number="88", stubble=1),
    dict(name="toque", wide=1.02, bust=0, belly=6, top="jacket", hair="toque", size=1.00, beard=1, face=H.Face(nose_wide=1.15, brow=1.2)),
    dict(name="bald", wide=1.02, bust=2, belly=30, top="sweater", hair="bald", size=.98, face=H.Face(full=5, wide=1.03)),
    dict(name="hoodie", wide=1.10, bust=4, belly=42, top="hoodie", hair="cap", size=1.03, beard=1, face=H.Face(full=7, wide=1.04)),
    dict(name="longhair", **WOMAN, top="jersey", hair="long", size=.93, face=LADY, number="7"),
    dict(name="ponytail", **WOMAN, top="jacket", hair="pony", size=.92, face=LADY),
    dict(name="scarf", wide=.88, bust=18, belly=4, top="sweater", hair="bob", size=.91, face=LADY, scarf=1),
    dict(name="kid", wide=.86, bust=-8, belly=0, top="jersey", hair="toque", size=.76, face=H.Face(jaw=.86, nose=.7, brow=.3, full=4), number="9", big=1.22),
    dict(name="shaggy", **MAN, top="tee", hair="shaggy", size=1.01, stubble=1, face=H.Face(long=4, wide=.96, nose=1.1, bridge=1.5)),
    dict(name="bigbeard", wide=1.09, bust=4, belly=36, top="jersey", hair="short", size=1.03, beard=1, face=H.Face(full=6, wide=1.05, nose_wide=1.2), number="17"),
    dict(name="oldman", wide=.97, bust=0, belly=20, top="jacket", hair="bald", size=.96, face=H.Face(long=4, nose=1.18, nose_long=3, ears=1.3, brow=1.1, lids=.8, lips=.7)),
    dict(name="teen", wide=.88, bust=-3, belly=-4, top="hoodie", hair="shaggy", size=.94, face=H.Face(wide=.95, jaw=.88, nose=.86, brow=.5, lips=1.15)),
    dict(name="mum", wide=.90, bust=20, belly=6, top="jersey", hair="pony", size=.93, face=H.Face(wide=.96, jaw=.88, nose=.88, brow=.4, lips=1.15, cheek=1.2, full=3), number="10"),
    dict(name="square", wide=1.05, bust=3, belly=4, top="jacket", hair="short", size=1.02, stubble=1, face=H.Face(jaw=1.16, chin=4, chin_wide=1.15, nose=1.05, brow=1.25, lids=.85)),
    dict(name="toquewoman", **WOMAN, top="jacket", hair="long", hat="toque", size=.92, face=H.Face(wide=.92, jaw=.82, nose=.76, brow=.3, lips=1.35, chin=-2, cheek=1.2, full=2)),
]


def digits(x, z, text):
    """How far inside the strokes of a number (mm); each figure 62 wide and 120 tall, square-cornered as on a jersey."""
    on = {"0": "abcdef", "1": "bc", "7": "abc", "8": "abcdefg", "9": "abcdfg"}
    d = np.full(x.shape, 1e3, np.float32)
    w, h, t = 29., 52., 9.
    for i, k in enumerate(text):
        cx = (i - (len(text) - 1) / 2) * 84
        for s in on[k]:
            a = {"a": ((-w, h), (w, h)), "b": ((w, h), (w, 0)), "c": ((w, 0), (w, -h)), "d": ((-w, -h), (w, -h)), "e": ((-w, 0), (-w, -h)), "f": ((-w, h), (-w, 0)), "g": ((-w, 0), (w, 0))}[s]
            (x0, z0), (x1, z1) = a
            d = np.minimum(d, np.maximum(np.abs(x - cx - (x0 + x1) / 2) - abs(x1 - x0) / 2, np.abs(z - (z0 + z1) / 2) - abs(z1 - z0) / 2) - t)
    return d


class Fig:
    def __init__(self, **k):
        self.k = k
        self.face = k.get("face", H.Face())
        self.top = k["top"]
        self.big = k.get("big", 1.)       # a child's head is large for him
        self.skull = SKULL + (0, 0, (self.big - 1) * 115)
        self.hip = np.array((92. * (.5 + .5 * k["wide"]), 0, 0))
        self.knee = self.hip + THIGH * SIT_THIGH
        self.ankle = self.knee + SHIN * SIT_SHIN
        self.shoulder = np.array((176. * k["wide"], -12, 488))
        self.elbow = self.shoulder + UPPER * ARM
        self.wrist = self.elbow + FORE * LOWER

    # ---- the body

    def parts(self, p):
        k, x, y, z = self.k, np.abs(p[0]), p[1], p[2]
        q = (x, y, z)
        w, loose = k["wide"], {"jersey": 10, "hoodie": 12, "jacket": 16, "sweater": 4, "tee": 0}[self.top]
        a = along(z, [-110, 0, 120, 300, 420, 490, 545, 590, 640], np.array([178, 176, 160, 176, 188, 160, 98, 66, 62]) * w + np.array([loose + max(k["belly"], 0) * .4] * 4 + [loose, loose * .4, 0, 0, 0]))
        b = along(z, [-110, 0, 120, 300, 420, 490, 545, 590, 640], [122 + loose, 122 + loose + k["belly"] * .5, 112 + loose + k["belly"], 116 + loose + k["bust"] + k["belly"] * .3, 108 + loose, 88, 72, 62, 60])
        mid = along(z, [-110, 0, 120, 300, 420, 545, 640], [0, 0, 4 + k["belly"] * .45, 2, -4, -12, -10])
        r = np.sqrt((x / a) ** 2.0 + ((y - mid) / b) ** 2.0 + 1e-6)
        torso = (r - 1) * np.minimum(a, b) * .9
        hem = {"jersey": -95, "hoodie": -40, "jacket": -70, "sweater": -45, "tee": -50}[self.top]
        torso = smooth_max(torso, hem - z, 12)
        torso = smooth_max(torso, z - 596, 14)
        # A cloth hangs from the chest: a crease under it, and gathers above the hem.
        t = np.clip(((q[0] - self.shoulder[0]) * ARM[0] + (y - self.shoulder[1]) * ARM[1] + (z - self.shoulder[2]) * ARM[2]) / UPPER, 0, 1)
        fat = loose * .6
        sleeve = smooth_min(rod(q, self.shoulder - (26, 0, -4), self.elbow, 62 * (.4 + .6 * w) + fat, 48 + fat), rod(q, self.elbow, self.wrist - 18 * LOWER, 48 + fat, 34 + fat * .7), 16)
        arm = smooth_min(rod(q, self.shoulder - (26, 0, 0), self.elbow, 50, 38), rod(q, self.elbow, self.wrist, 38, 25), 12)
        if self.top == "tee":
            sleeve = smooth_max(rod(q, self.shoulder - (26, 0, -4), self.elbow, 62, 54), (t - .62) * UPPER, 6)
        folds = 3.4 * cells((x * .7, y * .7, z), 46, 3) + 1.6 * cells(p, 21, 4)
        at = ((q[0] - self.elbow[0]) * ARM[0] + (y - self.elbow[1]) * ARM[1] + (z - self.elbow[2]) * ARM[2])
        crease = 3.2 * np.sin(at / 7.5 + 2.2 * cells(p, 40, 6)) * np.exp(-(at / 62) ** 2)
        cloth = 1. if self.top != "jacket" else 1.5
        torso = torso + folds * cloth * step(560, 500, z) + 2.4 * np.sin(z / 11 + 3 * cells(p, 70, 7)) * bump((z - 60) / 120)
        if self.top != "tee":
            sleeve = sleeve + folds * cloth * .8 + crease
        if self.top == "jacket":  # quilted, with a collar
            torso = torso + 4.5 * np.abs(np.sin(z / 24)) ** .5 * step(520, 470, z) - 4
            sleeve = sleeve + 3.5 * (1 - np.abs(np.sin(t * 15 + at / 60)) ** .5)
            torso = smooth_min(torso, np.maximum(np.abs(np.sqrt((x / 74) ** 2 + ((y + 10) / 78) ** 2) - 1) * 70 - 9, np.abs(z - 588) - 40), 12)
        if self.top == "hoodie":
            torso = smooth_min(torso, rope(q, [(0, 62, 535, 13), (62, 40, 560, 17), (84, -30, 575, 24), (50, -88, 560, 32), (0, -104, 545, 36)], 8), 16)
            torso = torso - 6 * step(6, -2, np.maximum(x - 105, np.abs(z - 85) - 70)) * step(20, 60, y)
        if k.get("scarf"):
            torso = smooth_min(torso, rope(q, [(0, 74, 545, 24), (56, 48, 556, 24), (80, -20, 568, 24), (44, -74, 574, 24), (0, -86, 575, 24)], 8) + 1.5 * np.sin((x + z) / 6), 7)
            torso = smooth_min(torso, rod(p, (28, 92, 535), (36, 142, 330), 17, 24) + 1.2 * np.sin(z / 7), 6)
        # his hand: a palm, four fingers a little bent, a thumb
        wr, d = self.wrist, LOWER
        side = unit(np.cross(d, (0, 0, 1)))  # across the palm
        down = unit(np.cross(side, d))
        hand = rod(q, wr - 8 * d, wr + 42 * d, 23, 26)
        flat = np.abs((x - wr[0]) * down[0] + (y - wr[1]) * down[1] + (z - wr[2]) * down[2]) - 13.5
        hand = smooth_max(hand, flat, 8)
        for i in range(4):
            o = wr + 44 * d + side * ((i - 1.5) * 15.5)
            hand = smooth_min(hand, rod(q, o, o + 27 * d - 3 * down, 9, 8.4), 3.5)
            hand = smooth_min(hand, rod(q, o + 27 * d - 3 * down, o + 44 * d - 16 * down, 8.4, 7), 2)
        hand = smooth_min(hand, rod(q, wr + 8 * d - side * 20, wr + 46 * d - side * 38 - down * 6, 11, 8.5), 6)
        # trousers, hips to shoe
        legs = smooth_min(rod(q, self.hip, self.knee, 88 * (.4 + .6 * w), 60), rod(q, self.knee, self.ankle + (0, 0, 20), 59, 49), 18)
        seat = ellipsoid(q, (0, -14, -8), (166 * w, 116, 96))
        legs = smooth_min(legs, seat, 34)
        kn = z - self.knee[2]
        legs = legs + folds * .8 + 2.6 * np.sin(kn / 8 + 2 * cells(p, 40, 9)) * np.exp(-(kn / 70) ** 2) + 2.2 * np.sin(z / 9 + 2 * cells(p, 45, 8)) * bump((z - self.ankle[2] - 40) / 80)
        an = self.ankle
        shoe = smooth_min(ellipsoid(q, an + (0, 62, -52), (43, 108, 34)), ellipsoid(q, an + (0, -6, -34), (39, 50, 52)), 20)
        shoe = smooth_max(shoe, an[2] - 78 - z, 4)
        return dict(torso=torso, sleeve=sleeve, arm=arm if self.top == "tee" else hand, hand=hand, legs=legs, shoe=shoe), t

    def body(self, p):
        d, _ = self.parts(p)
        out = smooth_min(d["torso"], d["sleeve"], 30)
        out = smooth_min(out, d["legs"], 10)
        out = np.minimum(out, smooth_min(d["arm"], d["hand"], 8))
        return smooth_min(out, d["shoe"], 4)

    # ---- the head, with his hair or his hat

    def head_parts(self, p):
        g = self.big
        q = tuple(((p[i] - self.skull[i]) / g).astype(np.float32) for i in range(3))
        x, y, z = np.abs(q[0]), q[1], q[2]
        more = {}
        skin = H.head(q, self.face, eyes=False, parts=more)
        style, hatted = self.k["hair"], self.k.get("hat", self.k["hair"])
        line = along(y, [-115, -50, -28, -6, 18, 27, 33, 44, 60, 110], [-84, -72, -26, 14, 12, -16, 20, 44, 58, 64]) + 3 * cells(q, 9, 2)
        thick = {"short": 9, "cap": 6, "toque": 5, "bald": 1.6, "long": 13, "pony": 7, "bob": 15, "shaggy": 17}[style] * (.45 if hatted != style else 1)
        curls = {"shaggy": 5., "bob": 2., "long": 2.}.get(style, 1.6)
        strands = curls * cells((q[0], q[1], q[2] * .35), 9, 5) + .8 * cells((q[0], q[1], q[2] * .3), 4, 6)
        top = thick * (.62 + .38 * step(-20, 70, z))
        if style == "bald":
            line = line + 200 * step(20, 34, z)
        hair = smooth_max(skin - top - strands, (line - z) * .75, 5)
        if style in ("long", "bob", "shaggy"):
            low = {"long": -230, "bob": -92, "shaggy": -78}[style]
            wide = {"long": 27, "bob": 30, "shaggy": 24}[style]
            fall = rope(q, [(48, 26, 72, wide * .8), (72, 6, 20, wide), (77, -8, (low + 20) / 2, wide), (70, -8 if style != "long" else 6, low, wide * .75)], 10)
            back = ellipsoid(q, (0, -62, (low + 60) / 2), (78, 52, (60 - low) / 2 + 22))
            fall = smooth_min(fall, back, 22)
            hair = smooth_min(hair, smooth_max(fall + strands * 1.5, y - 40 + .0 * z, 8), 12)
        if style == "pony":
            hair = smooth_min(hair, rope(q, [(0, -96, 44, 15), (0, -124, 30, 24), (0, -132, -30, 25), (0, -118, -110, 9)], 8) + strands, 6)
        hat = np.full(x.shape, 1e3, np.float32)
        if hatted == "cap":
            dome = smooth_max(ellipsoid(q, (0, -5, 34), (84 * self.face.wide, 102, 88)), 34 + .10 * y - z, 5)
            seam = .8 * np.abs(np.sin(np.arctan2(q[0], q[1] + 5) * 3)) ** .3
            brim = np.maximum((np.sqrt((x / 72) ** 2 + ((y - 74) / 78) ** 2) - 1) * 70, np.abs(z - (52 - .0042 * x * x - .10 * (y - 90))) - 2.6)
            brim = np.maximum(brim, 62 - y)
            hat = smooth_min(dome - seam, brim, 5)
        if hatted == "toque":
            dome = smooth_max(ellipsoid(q, (0, -8, 40), (87 * self.face.wide, 104, 96)), 26 + .12 * y - z, 5) + 1.0 * np.sin(np.arctan2(q[0], q[1] + 8) * 44)
            cuff = smooth_max(ellipsoid(q, (0, -8, 40), (93 * self.face.wide, 110, 104)), np.abs(z - 44 - .12 * y) - 22, 6) + 1.0 * np.sin(np.arctan2(q[0], q[1] + 8) * 44)
            hat = np.minimum(dome, cuff)
            hat = smooth_min(hat, ellipsoid(q, (0, -12, 150), (27, 27, 25)) + 5 * cells(q, 9, 8), 3)
        beard = np.full(x.shape, 1e3, np.float32)
        if self.k.get("beard"):
            z0 = H.beard_zone(q, self.face)
            beard = skin - (z0 * 11 - 2.5) - strands * .8 * z0
            beard = smooth_min(beard, smooth_max(ellipsoid(q, (0, 70, -112), (38, 34, 36)) + strands, (z + 84) * .8, 8), 12)
        return q, dict(skin=skin * g, hair=hair * g, hat=hat * g, beard=beard * g), more

    def skull_of(self, p):
        _, d, _ = self.head_parts(p)
        return np.minimum(np.minimum(d["skin"], d["hair"]), np.minimum(d["hat"], d["beard"]))

    def all(self, p):
        return np.minimum(self.body(p), self.skull_of(p))

    # ---- what it's made of: trim, skin, hair, trousers (the rest is shirt), and how light

    def zones_body(self, p):
        d, t = self.parts(p)
        x, y, z = p[0], p[1], p[2]
        names = ["torso", "sleeve", "hand", "legs", "shoe"] + (["arm"] if self.top == "tee" else [])
        near = np.argmin(np.stack([d[n] for n in names]), 0)
        at = {n: near == i for i, n in enumerate(names)}
        trim, skin, hair, legs = (np.zeros(x.shape, np.float32) for _ in range(4))
        light = np.ones(x.shape, np.float32)
        skin[at["hand"] | at.get("arm", at["hand"])] = 1
        legs[at["legs"]] = 1
        legs[at["shoe"]] = 1
        light[at["shoe"]] = np.where(z[at["shoe"]] < self.ankle[2] - 66, 1.7, .55)
        ax = np.abs(x)
        fore = np.clip(((ax - self.elbow[0]) * LOWER[0] + (y - self.elbow[1]) * LOWER[1] + (z - self.elbow[2]) * LOWER[2]) / FORE, 0, 1)
        band = lambda v, a, b, s: step(a - s, a + s, v) * step(b + s, b - s, v)
        if self.top == "jersey":
            s = at["torso"] * band(z, -62, -18, 3) + at["torso"] * band(z, 2, 14, 2) + at["sleeve"] * band(fore, .34, .60, .015) + at["sleeve"] * band(fore, .68, .75, .012)
            s = np.maximum(s, at["torso"] * step(3, -3, digits(x, z - 300, self.k["number"])) * (y < -30))
            s = np.maximum(s, at["torso"] * step(3, -3, digits(x * 2.4, (z - 445) * 2.4, "808")) * (y < -30) * .9)
            s = np.maximum(s, at["torso"] * step(562, 568, z + (np.abs(y) * .1)))
            trim = np.clip(s, 0, 1).astype(np.float32)
        if self.top == "jacket":
            light = light * np.where(at["torso"] & (ax < 5) & (y > 0), .35, 1)
            trim = np.maximum(trim, at["torso"] * band(z, 395, 440, 3) * .9 + at["sleeve"] * band(t, .2, .32, .02) * .9).astype(np.float32)
        if self.top == "hoodie":
            # (The crest is the team's own, put on by the shader.)
            light = light * np.where(at["torso"] & (np.abs(ax - 24) < 3.5) & (y > 0) & (z > 380) & (z < 520), 1.6, 1)
        if self.k.get("scarf"):
            q = (np.abs(x), y, z)
            wrap = np.minimum(rope(q, [(0, 74, 545, 24), (56, 48, 556, 24), (80, -20, 568, 24), (44, -74, 574, 24), (0, -86, 575, 24)], 8), rod(p, (28, 92, 535), (36, 142, 330), 17, 24))
            on = step(5, 0, wrap)
            bars = np.where(z > 520, np.sin(np.arctan2(x, y) * 7), np.sin(z / 14)) > 0
            trim = np.maximum(trim * (1 - on), on * bars)
        light = light * (1 + .10 * cells(p, 60, 11) + .05 * cells(p, 14, 12))
        return trim, skin, hair, legs, light

    def zones_head(self, p):
        q, d, more = self.head_parts(p)
        x, y, z = np.abs(q[0]), q[1], q[2]
        names = ["skin", "hair", "hat", "beard"]
        near = np.argmin(np.stack([d[n] for n in names]), 0)
        skin, hair = (near == 0).astype(np.float32), ((near == 1) | (near == 3)).astype(np.float32)
        trim = np.zeros(x.shape, np.float32)
        light = np.ones(x.shape, np.float32)
        light = np.where(near == 1, 1 + .28 * cells((q[0], q[1], q[2] * .3), 5, 6), light)
        light = np.where(near == 3, .95 + .22 * cells((q[0], q[1], q[2] * .4), 5, 6), light)
        hat = near == 2
        if self.k["hair"] == "cap":
            trim = np.where(hat & ((np.sqrt(q[0] ** 2 + ((z - 78) * 1.1) ** 2) < 24) & (y > 40) | (y > 84) & (z < 62)), 1., trim).astype(np.float32)
        if self.k.get("hat", self.k["hair"]) == "toque":
            trim = np.where(hat & ((np.abs(z - 44 - .12 * y) < 22) | (z > 128)), 1., trim).astype(np.float32)
        # The face: eyes, brows, lips, and what's left of a shave.
        up, down, u = H.lid_lines(x, self.face)
        ex, ey, ez = H.EYE
        front = step(60, 66, y)
        eye = step(-.6, .8, np.minimum(np.minimum(up - (z - ez), (z - ez) - down), 15.5 - np.abs(x - ex))) * front * skin
        iris = step(5.9, 5.0, np.sqrt((x - ex) ** 2 + (z - ez - .4) ** 2))
        light = np.where(eye > .5, 1.05 - .85 * iris, light)
        lash = bump((z - ez - up) / 2.6) * step(16.5, 14.5, np.abs(x - ex)) * front
        light = light * (1 - .75 * lash * skin)
        brow = bump((z - H.brow_at(x, self.face)) / 5.0) * step(9, 14, x) * step(54, 46, x) * front * skin
        hair = np.maximum(hair, .8 * brow)
        lips = step(1.4, .2, more["lips"]) * step(79, 85, y) * step(31, 26, x)
        light = light * (1 - .12 * lips * skin)
        light = light * (1 - .55 * step(1, -2, more["hole"]) * skin)
        zl = -72.5 - self.face.long * .5
        light = light * (1 - .55 * step(1.6, .4, np.abs(z - zl + 1)) * step(27, 24, x) * step(80, 86, y) * skin)
        if self.k.get("stubble"):
            hair = np.maximum(hair, .42 * H.beard_zone(q, self.face) * skin)
        # Skin isn't one colour: warmer cheeks and nose come out a touch darker.
        light = light * (1 - .10 * np.exp(-((x - 40) / 17) ** 2 - ((z + 34) / 15) ** 2) * step(20, 50, y) * skin)
        skin = np.clip(skin - np.where(near == 0, hair, 0), 0, 1)
        flush = .22 * np.exp(-((x - 40) / 18) ** 2 - ((z + 32) / 17) ** 2) * step(20, 50, y) + .30 * np.exp(-(x / 13) ** 2 - ((z + 34) / 13) ** 2) * step(84, 96, y) + .26 * step(70, 78, x) * step(26, 14, np.abs(z + 12))
        flush = np.maximum(flush, .85 * lips) * (near == 0) * (1 - hair)
        trim = np.where(near == 0, np.clip(flush, 0, 1), trim).astype(np.float32)
        trim, skin, hair = (np.where(eye > .5, 1, c).astype(np.float32) for c in (trim, skin, hair))
        return trim, skin, hair, np.zeros(x.shape, np.float32), light

    # ---- bones: 0 hips, 1 chest, 2 head, 3-4 upper arms (right, left), 5-6 forearms, 7-8 thighs, 9-10 shins

    def bones(self, v, head):
        """The two bones each corner follows, and how much of him is the second's."""
        p = [v[:, i].astype(np.float32) for i in range(3)]
        a, b, w = np.zeros(len(v), int), np.zeros(len(v), int), np.zeros(len(v))
        if head:
            a[:], b[:] = 1, 2
            w[:] = step(NECK[2] - 45, NECK[2] + 35, p[2]) if self.k["hair"] != "long" else np.where(p[1] < -20, 1, step(NECK[2] - 45, NECK[2] + 35, p[2]))
            return a, b, w
        d, _ = self.parts(p)
        x, y, z = np.abs(p[0]), p[1], p[2]
        left = (p[0] < 0).astype(int)
        limb = np.argmin(np.stack([d["torso"], np.minimum(d["sleeve"], np.minimum(d["hand"], d["arm"])), np.minimum(d["legs"], d["shoe"])]), 0)
        # up the back
        a[:], b[:], w[:] = 0, 1, step(40, 240, z)
        # an arm: from the chest into the upper arm, then into the forearm
        s = (x - self.shoulder[0]) * ARM[0] + (y - self.shoulder[1]) * ARM[1] + (z - self.shoulder[2]) * ARM[2]
        near = np.minimum(d["sleeve"], np.minimum(d["hand"], d["arm"])) - d["torso"]
        grip = np.maximum(step(-50, 45, s) * step(30, -12, near), 0)
        arm = (limb == 1) | (grip > .02) & (z > 250) & (s < 90)
        bend = unit(ARM + LOWER)
        e = (x - self.elbow[0]) * bend[0] + (y - self.elbow[1]) * bend[1] + (z - self.elbow[2]) * bend[2]
        lower = arm & (e > -45) & (s > 120)
        a = np.where(arm, 1, a)
        b = np.where(arm, 3 + left, b)
        w = np.where(arm, grip, w)
        a, b, w = np.where(lower, 3 + left, a), np.where(lower, 5 + left, b), np.where(lower, step(-45, 45, e), w)
        # a leg: from the hips, then the knee
        s = (y - self.hip[1]) * SIT_THIGH[1] + (z - self.hip[2]) * SIT_THIGH[2]
        leg = limb == 2
        bend = unit(SIT_THIGH + SIT_SHIN)
        e = (y - self.knee[1]) * bend[1] + (z - self.knee[2]) * bend[2]
        low = leg & (e > -55)
        a, b, w = np.where(leg, 0, a), np.where(leg, 7 + left, b), np.where(leg, step(-20, 110, s), w)
        a, b, w = np.where(low, 7 + left, a), np.where(low, 9 + left, b), np.where(low, step(-55, 55, e), w)
        # the hem goes along with his thighs a little
        hem = (limb == 0) & (z < 60)
        a, b, w = np.where(hem, 0, a), np.where(hem, 7 + left, b), np.where(hem, .25 * step(60, -80, z) * step(20, 80, y) * step(10, 60, x), w)
        return a, b, w


# ---------------------------------------------------------------- the ways to sit and stand

def turn(a, b):
    """The shortest turn that takes one direction to another."""
    a, b = unit(a), unit(b)
    v, c = np.cross(a, b), float(a @ b)
    k = np.array([[0, -v[2], v[1]], [v[2], 0, -v[0]], [-v[1], v[0], 0]])
    return np.eye(3) + k + k @ k / (1 + c + 1e-9)


def euler(lean, twist, tip):
    """Leaning forward, turned to his left, tipped to his right (degrees)."""
    a, b, c = np.radians([-lean, twist, tip])
    rx = np.array([[1, 0, 0], [0, np.cos(a), -np.sin(a)], [0, np.sin(a), np.cos(a)]])
    rz = np.array([[np.cos(b), -np.sin(b), 0], [np.sin(b), np.cos(b), 0], [0, 0, 1]])
    ry = np.array([[np.cos(c), 0, np.sin(c)], [0, 1, 0], [-np.sin(c), 0, np.cos(c)]])
    return rz @ rx @ ry


SITTING, STANDING = ((.13, .98, -.10), (.02, -.05, -1)), ((.09, .06, -1), (.02, -.04, -1))
LAP = ((.22, .30, -.95), (-.42, .88, -.16))
# name: standing?, chest (lean, twist, tip), head (the same, on its own), right arm (upper, lower), left arm
POSES = [
    ("lap", 0, (-9, 0, 0), (4, 0, 0), LAP, LAP),
    ("elbows", 0, (30, 0, 0), (-4, 0, 0), ((.10, .62, -.80), (-.38, .80, -.10)), ((.10, .62, -.80), (-.38, .80, -.22))),
    ("folded", 0, (-7, 0, 1), (2, 0, 0), ((.30, .34, -.90), (-.93, .36, .10)), ((.30, .36, -.90), (-.93, .30, .22))),
    ("chin", 0, (12, 4, 3), (6, 0, 3), ((.12, .72, -.66), (-.30, .12, .95)), LAP),
    ("talking", 0, (-4, -14, 4), (3, -46, 4), ((.34, .30, -.90), (-.10, .86, .32)), LAP),
    ("listening", 0, (-6, 10, -4), (3, 42, -3), LAP, ((.24, .36, -.92), (-.62, .74, -.05))),
    ("forward", 0, (16, 0, 0), (-6, 0, 0), ((.20, .40, -.90), (-.50, .80, -.24)), ((.20, .40, -.90), (-.50, .80, -.24))),
    ("clap open", 0, (4, 0, 0), (0, 0, 0), ((.34, .44, -.82), (-.18, .86, .52)), ((.34, .44, -.82), (-.18, .86, .52))),
    ("clap shut", 0, (4, 0, 0), (0, 0, 0), ((.22, .50, -.82), (-.52, .76, .46)), ((.22, .50, -.82), (-.52, .76, .46))),
    ("up", 1, (-8, 0, 0), (-10, 0, 0), ((.52, .16, .84), (.16, .02, .98)), ((.56, .12, .82), (.22, .06, .97))),
    ("up bent", 1, (-2, 0, 0), (-4, 0, 0), ((.78, .28, .50), (-.10, .24, .96)), ((.76, .30, .52), (-.06, .20, .97))),
    ("up clap open", 1, (-3, 0, 0), (-6, 0, 0), ((.46, .66, .36), (-.06, .40, .90)), ((.46, .66, .36), (-.06, .40, .90))),
    ("up clap shut", 1, (-3, 0, 0), (-6, 0, 0), ((.30, .74, .36), (-.42, .36, .82)), ((.30, .74, .36), (-.42, .36, .82))),
    ("fist", 1, (-6, 12, -6), (-6, 6, 0), ((.40, .30, .86), (.02, .12, .99)), ((.30, .10, -.94), (-.10, .80, .30))),
    ("fist low", 1, (4, 4, -2), (2, 0, 0), ((.62, .50, .10), (-.10, .34, .92)), ((.30, .10, -.94), (-.10, .80, .20))),
    ("standing", 1, (0, 0, 0), (2, 0, 0), ((.22, .02, -.97), (-.06, .42, -.90)), ((.22, .04, -.97), (-.10, .46, -.88))),
    # with something in his hands (the last number turns the palm in)
    ("cup", 0, (-7, 0, 0), (3, 0, 0), ((.20, .34, -.92), (-.30, .94, .12), 80), LAP),
    ("drink", 0, (-10, 0, 0), (-14, 0, 0), ((.30, .74, -.52), (-.62, .10, .78), 60), LAP),
    ("phone", 0, (2, 0, 0), (16, 0, 0), ((.12, .62, -.78), (-.42, .66, .62), 70), ((.12, .60, -.80), (-.52, .80, .30), 40)),
    ("eat", 0, (0, 0, 0), (6, 0, 0), ((.26, .66, -.70), (-.66, .10, .74), 40), ((.20, .30, -.95), (-.52, .84, -.10), 60)),
    ("foam rest", 0, (-5, 0, 0), (3, 0, 0), ((.26, .50, -.83), (.10, .30, .95), 30), LAP),
    ("sign", 0, (-4, 0, 0), (0, 0, 0), ((.40, .66, .10), (-.12, .20, .97), 60), ((.40, .66, .10), (-.12, .20, .97), 60)),
    ("sign up", 1, (-4, 0, 0), (0, 0, 0), ((.40, .66, .10), (-.12, .20, .97), 60), ((.40, .66, .10), (-.12, .20, .97), 60)),
    ("shout", 0, (8, 0, 0), (-4, 0, 0), ((.42, .66, -.62), (-.68, .22, .70), 100), ((.42, .66, -.62), (-.68, .22, .70), 100)),
]


def about(axis, degrees):
    x, y, z = unit(axis)
    a = np.radians(degrees)
    k = np.array([[0, -z, y], [z, 0, -x], [-y, x, 0]])
    return np.eye(3) + np.sin(a) * k + (1 - np.cos(a)) * k @ k


def frames(f, pose):
    """How each bone is turned, and where it's put (millimetres, before he's made his own size)."""
    _, stand, chest, head, right, left = pose
    legs = STANDING if stand else SITTING
    seat = np.array((0, 0, (THIGH + SHIN + 78) if stand else 520 / f.k["size"] * (1 if f.k["size"] > .85 else .97)))
    if stand:
        seat = seat + (0, 200, -4)
    m = [None] * 11

    def put(i, r, pivot, to):
        m[i] = (r, to - r @ pivot)

    def at(i, p):
        r, t = m[i]
        return r @ p + t
    zero = np.zeros(3)
    hips = euler(-6 if not stand else 0, 0, 0)
    put(0, hips, zero, seat)
    waist = np.array((0, -10., 110.))
    c = euler(*chest)
    put(1, c, waist, at(0, waist))
    put(2, euler(*head), NECK, at(1, NECK))
    for k, (side, arm) in enumerate(((1, right), (-1, left))):
        flip = np.array((side, 1, 1))
        u = turn(c @ (ARM * flip), np.array(arm[0]) * flip) @ c
        put(3 + k, u, f.shoulder * flip, at(1, f.shoulder * flip))
        lo = turn(u @ (LOWER * flip), np.array(arm[1]) * flip) @ u
        if len(arm) > 2:
            lo = about(np.array(arm[1]) * flip, arm[2] * side) @ lo
        put(5 + k, lo, f.elbow * flip, at(3 + k, f.elbow * flip))
        t = turn(hips @ (SIT_THIGH * flip), np.array(legs[0]) * flip) @ hips
        put(7 + k, t, f.hip * flip, at(0, f.hip * flip))
        sh = turn(t @ SIT_SHIN, np.array(legs[1]) * flip) @ t
        put(9 + k, sh, f.knee * flip, at(7 + k, f.knee * flip))
    return m


def matrices(f, pose):
    """Where each bone takes what hangs from it: figure space in metres (right, up, forwards)."""
    s = f.k["size"] / 1000
    swap = np.array([[1, 0, 0], [0, 0, 1], [0, 1, 0]], float)
    out = []
    for r, t in frames(f, pose):
        rr, tt = swap @ r @ swap, swap @ t * s
        out.append(np.concatenate([rr * f.k["size"], tt[:, None]], 1))
    return np.array(out, np.float32)  # taking metres of a man of size 1 (already swapped) to figure space


# ---------------------------------------------------------------- what they hold and wear

# What it's coloured: the shader knows these by number.
PAPER, TEAM, TRIM, BLACK, SCREEN, POPCORN, BOARD = range(7)


class Thing:
    """Something in a fan's hands, built where it is in a pose and hung on a bone. The shader leaves it out for whoever hasn't one."""

    def __init__(self, f, kind, bone, pose=None):
        self.kind, self.bone, self.v, self.n, self.u = kind, bone, [], [], []
        self.m = frames(f, next(p for p in POSES if p[0] == pose)) if pose else None

    def face(self, pts, colour, uv=None, light=1.):
        pts = [np.array(p, float) for p in pts]
        n = np.cross(pts[1] - pts[0], pts[2] - pts[0])
        n = n / (np.linalg.norm(n) + 1e-9)
        for i in range(1, len(pts) - 1):
            for j in (0, i, i + 1):
                self.v.append(pts[j])
                self.n.append(n)
                self.u.append((colour + (.02 + .96 * uv[j][0] if uv else .5), uv[j][1] if uv else light))

    def tube(self, a, b, ra, rb, colour, n=10, stripe=None, cap=None, light=1.):
        a, b = np.array(a, float), np.array(b, float)
        d = unit(b - a)
        s = unit(np.cross(d, (.3, .9, .1)))
        o = np.cross(d, s)
        ring = lambda c, r: [c + r * (np.cos(t) * s + np.sin(t) * o) for t in np.linspace(0, 2 * np.pi, n, endpoint=False)]
        p, q = ring(a, ra), ring(b, rb)
        for i in range(n):
            j = (i + 1) % n
            self.face((p[i], p[j], q[j], q[i]), colour if stripe is None or i % 2 else stripe, light=light)
        self.face(q, colour if cap is None else cap, light=light)
        self.face(p[::-1], colour, light=.6)

    def slab(self, outline, normal, deep, colour, back=None, uv=None, edge=None):
        """A flat shape with some thickness; its outline goes round to the left seen from the front."""
        off = unit(normal) * deep / 2
        pts = [np.array(p, float) for p in outline]
        self.face([p + off for p in pts], colour, uv)
        self.face([p - off for p in pts][::-1], colour if back is None else back)
        for i in range(len(pts)):
            a, b = pts[i], pts[(i + 1) % len(pts)]
            self.face((a - off, b - off, b + off, a + off), colour if edge is None else edge, light=.8)

    def done(self):
        """As the meshes want it: places, normals, colours, bones."""
        v, n, u = np.array(self.v), np.array(self.n), np.array(self.u)
        if self.m:
            r, t = self.m[self.bone]
            v, n = (v - t) @ r, n @ r
        k = np.zeros((len(v), 3))
        k[:, 0], k[:, 1] = 20 * self.kind + self.bone, self.bone
        if self.bone == 2:
            k[:, 0], k[:, 2] = 20 * self.kind + 1, 1
        return v[:, [0, 2, 1]] / 1000, n[:, [0, 2, 1]], u, k


def palm(f, pose):
    """The middle of his right palm in a pose, the way out of it, and the way his fingers go."""
    r, t = frames(f, next(p for p in POSES if p[0] == pose))[5]
    side = unit(np.cross(LOWER, (0, 0, 1)))
    out = -unit(np.cross(side, LOWER))
    return r @ (f.wrist + 48 * LOWER + 13 * out) + t, r @ out, r @ LOWER


def things(f, lod):
    """1 a cup of beer, 2 a phone, 3 popcorn, 4 a foam finger, 5 a sign, 6 glasses."""
    out, up, n = [], np.array((0, 0, 1.)), 12 if lod == 0 else 7
    if lod < 2:
        c = Thing(f, 1, 5, "cup")
        at, way, _ = palm(f, "cup")
        way = unit(way * (1, 1, 0))
        at = at + way * 36
        c.tube(at - 55 * up, at + 62 * up, 28, 39, PAPER, n, cap=TRIM)
        c.tube(at - 14 * up, at + 34 * up, 33.5, 37.5, TEAM, n)
        out.append(c)
        c = Thing(f, 2, 5, "phone")
        at, way, along_ = palm(f, "phone")
        eyes = frames(f, next(p for p in POSES if p[0] == "phone"))[2]
        to = unit(eyes[0] @ f.skull + eyes[1] - at)
        high = unit(up - to * (up @ to))
        right = np.cross(high, to)
        at = at + unit(along_) * 25 + to * 10
        c.slab([at - 37 * right - 76 * high, at + 37 * right - 76 * high, at + 37 * right + 76 * high, at - 37 * right + 76 * high], to, 9, BLACK)
        c.face([at + 5.2 * to + a * right + b * high for a, b in ((-33, -70), (33, -70), (33, 70), (-33, 70))], SCREEN, uv=((0, 0), (1, 0), (1, 1), (0, 1)))
        out.append(c)
        c = Thing(f, 3, 0, "lap")
        r, t = frames(f, POSES[0])[0]
        at = r @ np.array((0, 175 + f.k["belly"] * .8, 40.)) + t
        c.tube(at - 75 * up, at + 75 * up, 55, 74, PAPER, 14 if lod == 0 else 8, stripe=TEAM, cap=POPCORN)
        rng = np.random.default_rng(3)
        for _ in range(26 if lod == 0 else 9):
            a, d = rng.uniform(0, 2 * np.pi), 62 * rng.uniform() ** .5
            o = at + (d * np.cos(a), d * np.sin(a), 80 + 22 * (1 - (d / 66) ** 2))
            w = rng.uniform(9, 14)
            tips = [o + w * unit(rng.normal(size=3) + np.array(q)) for q in ((1.6, 0, 0), (-.8, 1.4, 0), (-.8, -1.4, 0), (0, 0, 1.6))]
            for q in ((0, 1, 3), (1, 2, 3), (2, 0, 3)):
                c.face([tips[k] for k in q], POPCORN, light=rng.uniform(.8, 1.1))
        out.append(c)
    # The foam finger goes over his right hand and stands straight on from his arm.
    c = Thing(f, 4, 5)
    d = LOWER
    side = unit(np.cross(d, (0, 0, 1)))
    flat = unit(np.cross(side, d))
    o = f.wrist + 10 * d
    shape = [(-70, 0), (70, 0), (92, 60), (92, 150), (74, 176), (28, 184), (28, 330), (16, 356), (-8, 356), (-22, 332), (-26, 190), (-62, 178), (-82, 140), (-120, 128), (-124, 96), (-84, 84)]
    c.slab([o + a * side + b * d for a, b in shape], np.cross(side, d), 62, TEAM, edge=TRIM)
    c.face([o + a * side + b * d + 32.5 * flat for a, b in ((-60, 30), (74, 30), (74, 164), (-60, 164))], BOARD, uv=((0, 0), (1, 0), (1, 1), (0, 1)))
    c.face([o + a * side + b * d - 32.5 * flat for a, b in ((74, 30), (-60, 30), (-60, 164), (74, 164))], BOARD, uv=((0, 0), (1, 0), (1, 1), (0, 1)))
    out.append(c)
    c = Thing(f, 5, 1, "sign")
    m = frames(f, next(p for p in POSES if p[0] == "sign"))
    hands = [m[5 + k][0] @ (f.wrist * (s, 1, 1) + 60 * LOWER * (s, 1, 1)) + m[5 + k][1] for k, s in enumerate((1, -1))]
    at, tall, wide = (hands[0] + hands[1]) / 2 + (0, 22, 150), 215, 340
    away = unit((0, 1, .12))
    high = np.cross(np.array((1., 0, 0)), away)
    corner = lambda a, b: at + np.array((a * wide, 0, 0)) + b * tall * high
    # (He faces forwards, so whoever reads it has his right hand on their left.)
    c.slab([corner(1, -1), corner(-1, -1), corner(-1, 1), corner(1, 1)], away, 6, PAPER)
    c.slab([corner(a, b) + 4 * away for a, b in ((.96, .72), (-.96, .72), (-.96, .94), (.96, .94))], away, 2, TEAM)
    c.slab([corner(a, b) + 4 * away for a, b in ((.96, -.94), (-.96, -.94), (-.96, -.72), (.96, -.72))], away, 2, TEAM)
    q = .60 * tall / wide
    for mid in (-.62, 0, .62):
        c.face([corner(mid + a * q, b) + 6 * away for a, b in ((1, -.64), (-1, -.64), (-1, .64), (1, .64))], BOARD, uv=((0, 0), (1, 0), (1, 1), (0, 1)))
    out.append(c)
    if lod == 0:
        c = Thing(f, 6, 2)
        ex, ey, ez = H.EYE
        put = lambda x, y, z: f.skull + np.array((x, y, z)) * f.big
        for s in (-1, 1):
            rim = [(ex + 21 * np.cos(a) * (1.05 if abs(np.cos(a)) > .5 else 1), 15.5 * np.sin(a)) for a in np.linspace(0, 2 * np.pi, 12, endpoint=False)]
            at = [put(s * x, 96 - .010 * x * x, ez + z - 1) for x, z in rim]
            for i in range(12):
                a, b = at[i], at[(i + 1) % 12]
                c.tube(a, b, 1.7, 1.7, BLACK, 4)
            c.tube(put(s * 53, 68, ez + 2), put(s * 80 * f.face.wide, -8, ez + 1), 1.8, 1.8, BLACK, 4)
        c.tube(put(-11, 95, ez + 2), put(11, 95, ez + 2), 1.5, 1.5, BLACK, 4)
        out.append(c)
    return [t.done() for t in out]


# ---------------------------------------------------------------- meshes and sheets

def slimmer(o, faces, name):
    c = o.copy()
    c.data = o.data.copy()
    c.name = name
    bpy.context.scene.collection.objects.link(c)
    m = c.modifiers.new("d", "DECIMATE")
    c.data.calc_loop_triangles()
    m.ratio = min(1, faces / max(1, len(c.data.loop_triangles)))
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(c.evaluated_get(dg))
    c.modifiers.clear()
    c.data = me
    return c


def unwrapped(o):
    bpy.ops.object.select_all(action="DESELECT")
    o.select_set(True)
    bpy.context.view_layer.objects.active = o
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=np.radians(66), island_margin=.012, area_weight=.2, scale_to_bounds=False)
    bpy.ops.object.mode_set(mode="OBJECT")
    me = o.data
    me.calc_loop_triangles()
    v = np.empty(len(me.vertices) * 3)
    me.vertices.foreach_get("co", v)
    uv = np.empty(len(me.loops) * 2)
    me.uv_layers.active.data.foreach_get("uv", uv)
    n = len(me.loop_triangles)
    t, l = np.empty(n * 3, int), np.empty(n * 3, int)
    me.loop_triangles.foreach_get("vertices", t)
    me.loop_triangles.foreach_get("loops", l)
    uv = uv.reshape(-1, 2)
    uv = (uv - uv.min(0)) / (uv.max(0) - uv.min(0)).max()
    return v.reshape(-1, 3) * 1000, t.reshape(-1, 3), uv[l].reshape(-1, 3, 2)


def spots(tris, uv, n):
    """Which bit of which triangle each spot of an n by n sheet shows, and the spots round the edges too."""
    who, bary, far = np.full((n, n), -1), np.zeros((n, n, 3)), np.full((n, n), 1e9)
    for i, c in enumerate(uv * n - .5):
        lo, hi = np.maximum(np.floor(c.min(0) - 2), 0).astype(int), np.minimum(np.ceil(c.max(0) + 2), n - 1).astype(int)
        if (hi < lo).any():
            continue
        gx, gy = np.meshgrid(np.arange(lo[0], hi[0] + 1), np.arange(lo[1], hi[1] + 1))
        (x0, y0), (x1, y1), (x2, y2) = c
        d = (y1 - y2) * (x0 - x2) + (x2 - x1) * (y0 - y2)
        if abs(d) < 1e-9:
            continue
        a = ((y1 - y2) * (gx - x2) + (x2 - x1) * (gy - y2)) / d
        b = ((y2 - y0) * (gx - x2) + (x0 - x2) * (gy - y2)) / d
        w = np.stack([a, b, 1 - a - b], -1)
        # outside it: the nearest bit of it will do
        k = np.clip(w, 0, None)
        k /= k.sum(-1, keepdims=True)
        away = np.hypot((k @ c)[..., 0] - gx, (k @ c)[..., 1] - gy)
        s = (slice(lo[1], hi[1] + 1), slice(lo[0], hi[0] + 1))
        better = (away < far[s]) & (away < 2.6)
        far[s] = np.where(better, away, far[s])
        who[s] = np.where(better, i, who[s])
        bary[s] = np.where(better[..., None], k, bary[s])
    return who, bary


def slope(fn, p, e):
    g = [fn([p[j] + (e if i == j else 0) for j in range(3)]) - fn([p[j] - (e if i == j else 0) for j in range(3)]) for i in range(3)]
    g = np.stack(g, -1)
    return g / (np.linalg.norm(g, axis=-1, keepdims=True) + 1e-9)


def painted(f, v, t, uv, n, head):
    who, bary = spots(t, uv, n)
    ys, xs = np.nonzero(who >= 0)
    at = np.einsum("ij,ijk->ik", bary[ys, xs], v[t[who[ys, xs]]])
    fn = f.skull_of if head else f.body
    zones, shape = np.zeros((n, n, 4), np.float32), np.zeros((n, n, 4), np.float32)
    shape[...] = (.5, .5, 1, .5)

    def some(k):
        s = slice(k, k + 6000)
        p = [at[s, i].astype(np.float32) for i in range(3)]
        for _ in range(3):
            d = np.clip(fn(p), -25, 25)
            g = slope(fn, p, 3)
            p = [p[i] - d * g[:, i] * .9 for i in range(3)]
        g = slope(fn, p, 1.2 if head else 2.5)
        dark = np.ones(len(p[0]))
        for r, w in ((8, .28), (22, .26), (55, .24), (120, .22)):
            dark -= w * np.clip(1 - f.all([p[i] + g[:, i] * r for i in range(3)]) / r, 0, 1)
        trim, skin, hair, legs, light = (f.zones_head if head else f.zones_body)(p)
        if head:  # an eye is wet, not hollow
            dark = np.where((skin > .5) & ((light > 1.3) | (light < .45)) & (np.abs(p[2] - f.skull[2]) < 12), np.maximum(dark, .85), dark)
        zones[ys[s], xs[s]] = np.stack([trim, skin, hair, legs], -1)
        shape[ys[s], xs[s]] = np.concatenate([g * .5 + .5, np.clip(np.clip(dark, .12, 1) * light * .5, 0, 1)[:, None]], 1)
    with ThreadPoolExecutor(3) as pool:
        list(pool.map(some, range(0, len(ys), 6000)))
    return zones, shape


LODS = ((1700, 2700, 800), (240, 460, 256), (54, 140, 128))


def tile(lod, i):
    """Where a figure's sheet goes on the whole one, in spots from the bottom left."""
    if lod == 0:
        return (i % 5) * 800, (i // 5) * 800
    if lod == 1:
        return i * 256, 3200
    return i * 128, 3456


def save(name, a):
    img = bpy.data.images.new(name, a.shape[1], a.shape[0], alpha=True, is_data=True)
    img.alpha_mode = "CHANNEL_PACKED"
    img.pixels.foreach_set(np.clip(a, 0, 1).astype(np.float32).ravel())
    img.filepath_raw = os.path.join(OUT, name + ".png")
    img.file_format = "PNG"
    img.save()


def figure(i):
    """One of them: the bytes of his meshes and poses, and his places on the sheets."""
    f, places = Fig(**WHO[i]), []
    body = mesh_of(f.body, (-520, -230, -900), (520, 640, 640), 6.5, "body")
    c = f.skull
    skull = mesh_of(f.skull_of, c + (-150, -190, -260), c + (150, 190, 215), 3.0, "skull")
    out = b"".join(matrices(f, p).tobytes() for p in POSES)
    for lod, (hn, bn, size) in enumerate(LODS):
        ox, oy = tile(lod, i)
        half = size * 7 // 16
        vs, ns, us, bs, ts, base = [], [], [], [], [], 0
        for head, src, faces in ((True, skull, hn), (False, body, bn)):
            o = slimmer(src, faces, "x")
            v, t, uv = unwrapped(o)
            # Heads get the top right of the sheet, bodies the bottom left: the body's the larger square.
            n = half if head else size - half
            at = size - half if head else 0
            places.append((ox + at, oy + at, *painted(f, v, t, uv, n, head)))
            # A corner for each place it has on the sheet.
            key = np.concatenate([t.reshape(-1, 1), np.round(uv.reshape(-1, 2) * 4096)], 1).astype(int)
            uniq, first, back = np.unique(key, axis=0, return_index=True, return_inverse=True)
            vv = v[uniq[:, 0]]
            g = slope(f.skull_of if head else f.body, [vv[:, j].astype(np.float32) for j in range(3)], 6)
            vs.append(vv[:, [0, 2, 1]] / 1000)
            ns.append(g[:, [0, 2, 1]])
            us.append((uv.reshape(-1, 2)[first] * n + (at + ox, at + oy)) / SHEET)
            bs.append(np.stack(f.bones(vv, head), 1))
            ts.append(np.asarray(back).ravel().reshape(-1, 3) + base)
            base += len(uniq)
            bpy.data.objects.remove(o)
        for v, g, u, b in things(f, lod):
            for l, more in ((vs, v), (ns, g), (us, u), (bs, b)):
                l.append(more)
            ts.append(np.arange(len(v)).reshape(-1, 3)[:, ::-1] + base)
            base += len(v)
        v, g, u, b, t = map(np.concatenate, (vs, ns, us, bs, ts))
        assert len(v) < 65536
        out += struct.pack("<2i", len(v), t.size)
        out += np.concatenate([v, g, u, b], 1).astype("<f4").tobytes() + t.astype("<u2").tobytes()
    return out, places


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    if ONLY:  # one of the helpers
        for i in map(int, ONLY):
            t0 = time.time()
            with open(os.path.join(OUT, f"{i}.part"), "wb") as file:
                pickle.dump(figure(i), file)
            print("FIGURE", WHO[i]["name"], round(time.time() - t0, 1), "s", flush=True)
        return
    # A few at a time, each in a Blender of its own.
    with tempfile.TemporaryDirectory() as room:
        jobs = [subprocess.Popen([bpy.app.binary_path, "-b", "--python-use-system-env", "--factory-startup", "-P", os.path.abspath(__file__), "--", room, ",".join(map(str, range(k, len(WHO), 8)))]) for k in range(8)]
        assert all(j.wait() == 0 for j in jobs)
        done = [pickle.load(open(os.path.join(room, f"{i}.part"), "rb")) for i in range(len(WHO))]
    zones, shape = np.zeros((SHEET, SHEET, 4), np.float32), np.zeros((SHEET, SHEET, 4), np.float32)
    shape[...] = (.5, .5, 1, .5)
    for _, places in done:
        for x, y, z, s in places:
            zones[y:y + len(z), x:x + len(z)], shape[y:y + len(z), x:x + len(z)] = z, s
    os.makedirs(OUT, exist_ok=True)
    with open(os.path.join(OUT, "Crowd.bytes"), "wb") as file:
        file.write(gzip.compress(struct.pack("<4i", 0x43524F57, len(WHO), len(POSES), len(LODS)) + b"".join(d for d, _ in done), 9, mtime=0))
    save("CrowdZones", zones)
    save("CrowdShape", shape)


main()
