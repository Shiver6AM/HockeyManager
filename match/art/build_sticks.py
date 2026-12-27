"""
Builds the sticks in Blender: a skater's and a goalie's.

    blender -b -P match/art/build_sticks.py -- <out dir> [preview dir]

Each lies along -Y from the butt (0, 0, 0) to the heel, and the blade runs on from there toward +X at its lie, in metres. The wide
faces of the shaft are in line with the blade, as on a real one, so it bends across its thin side when it's leaned on.

Every part that could one day be somebody's choice is a material of its own:
    Stick      the shaft (and a goalie's paddle)
    StickTrim  what's printed on it: the maker's mark, the flash above the neck, the line on the blade
    Blade      the blade, up to where it goes into the shaft
    Tape       the tape on the blade
    Grip       the knob and the tape under the top hand

What can be left off is an object of its own, shown or not by the game (PlayerModel.Dressed): Mark and Flash (what's printed), TapeHeel, TapeMid,
TapeFront and TapeToe (the blade's tape, in four lengths), GripTape and GripLong (the tape below the knob, and more of it).
"""
import math
import os
import sys

import bpy
from mathutils import Vector

sys.path.append(os.path.dirname(os.path.abspath(__file__)))
import build_models as models  # noqa: E402
from build_models import LETTERS, OUT, PREVIEW, X, Z, Body, band, export  # noqa: E402

models.COLOURS.update({"Stick": (0.05, 0.05, 0.05), "Tape": (0.8, 0.8, 0.78), "StickTrim": (0.75, 0.76, 0.78), "Blade": (0.05, 0.05, 0.055), "Grip": (0.85, 0.85, 0.83)})
LIE = math.radians(48)
ALONG = Vector((math.sin(LIE), -math.cos(LIE), 0))  # flat on the ice when the shaft stands at its lie
UP = Vector((math.cos(LIE), math.sin(LIE), 0))
SHAFT = Vector((0, 1, 0))  # back up the shaft
NONE = {}


def smooth(a, b, t):
    t = min(1, max(0, (t - a) / (b - a)))
    return t * t * (3 - 2 * t)


def bez(a, c, b, t):
    return a * (1 - t) ** 2 + c * (2 * t * (1 - t)) + b * t ** 2


class Shape:
    """What one of them measures: half widths (in line with the blade) and half thicknesses, all metres."""

    def __init__(self, goalie):
        self.goalie = goalie
        self.long = 1.18 if goalie else 1.36
        self.wide, self.thin = (0.0445, 0.0105) if goalie else (0.0150, 0.0100)  # where it meets the blade
        self.size = 0.385 if goalie else 0.305
        self.tall = 0.0500 if goalie else 0.0365
        self.curve = 0.026 if goalie else 0.036
        self.neck = 0.105 if goalie else 0.120  # how far up the shaft the blade starts
        self.heel = Vector((0, -self.long, 0))

    def shaft(self, y):
        """Half width and half thickness this far down from the butt."""
        if self.goalie:
            k = smooth(0.560, 0.640, y)
            return 0.0145 + (self.wide - 0.0145) * k, 0.0100 + (self.thin - 0.0100) * k
        k = smooth(self.long - 0.30, self.long - self.neck, y)  # (it tapers toward the neck)
        return 0.0150, 0.0100 - 0.0012 * k

    def edges(self):
        """The outline of the blade from the neck to the toe: pairs of points, on the back or bottom edge and the front or top one."""
        w, tall = self.wide, self.tall
        low = lambda t: -tall + 0.0040 * (2 * t / self.size - 1) ** 2  # a little rocker
        # (lowest at the heel, tallest two thirds of the way along)
        high = lambda t: tall * (0.70 + 0.30 * smooth(0, 0.62, t / self.size))
        at = lambda t, u: self.heel + ALONG * t + UP * u
        down = lambda side, s: self.heel + SHAFT * s + X * (side * w)

        def corner(side, u):
            s = (u - side * w * X.dot(UP)) / SHAFT.dot(UP)
            return s, down(side, s)
        (sb, back), (sf, front) = corner(-1, low(0.02)), corner(1, high(0.03))
        rb, rf = (0.034, 0.040) if self.goalie else (0.026, 0.034)
        start = (back - self.heel).dot(ALONG) + rb
        tf = (front - self.heel).dot(ALONG) + rf
        b0, t0 = down(-1, sb + rb), down(1, max(sf + rf, sb + rb))
        out = [(down(-1, self.neck), down(1, self.neck))]
        for k in (0.35, 0.7):
            out.append((down(-1, self.neck + (sb + rb - self.neck) * k), down(1, self.neck + ((t0 - self.heel).dot(SHAFT) - self.neck) * k)))
        for k in (0, .15, .3, .45, .6, .75, .9, 1):
            out.append((bez(b0, back, at(start, low(start)), k), bez(t0, front, at(tf, high(tf)), k)))
        begin = max(start, tf)
        for k in (.10, .2, .32, .44, .56, .67, .76):
            t = begin + (self.size - begin) * k
            out.append((at(t, low(t)), at(t, high(t))))
        # the toe, round, a little fuller at the top
        t0_ = begin + (self.size - begin) * .76
        for a in (12, 24, 36, 47, 57, 66, 74, 81, 87):
            c, s = math.cos(math.radians(a)), math.sin(math.radians(a))
            t = t0_ + (self.size - t0_) * s
            mid, lo, hi = (low(t0_) * .42 + high(t0_) * .58), low(t0_), high(t0_)
            out.append((at(t, mid + (lo - mid) * c ** .85), at(t, mid + (hi - mid) * c ** .85)))
        return out

    def ring(self, low, high, fat=0.0):
        """A ring of the blade between two edge points, with its curve and how thick it is there."""
        way = lambda p: max(0, (p - self.heel).dot(ALONG) / self.size)
        curved = lambda p: p + Z * (self.curve * way(p) ** 2.0)
        mid = (low + high) / 2
        t, up = way(mid), max(0, (mid - self.heel).dot(SHAFT))
        neck = self.thin - (0 if self.goalie else 0.0012)
        if t < 0.10:
            d = 0.0058 + (neck - 0.0058) * smooth(0, self.neck * .8, up)
        else:
            d = 0.0058 - 0.0026 * smooth(0.10, 1, t)
        low, high = curved(low), curved(high)
        across = (high - low) / 2
        return (low + high) / 2, across.normalized() * (across.length + fat), Z, 1.0, d + fat, 0.80 if t > .1 else 0.92, NONE


def between(edges, k):
    i = min(int(k), len(edges) - 2)
    f = k - i
    return tuple(a + (b - a) * f for a, b in zip(edges[i], edges[i + 1]))


def turns(length, wide, rise, over):
    """Tape wound on: where each turn begins and ends, and how far it stands out. Each lies over the edge of the one before."""
    out, at = [], 0.0
    while at < length - 1e-6:
        end = min(length, at + wide)
        out += [(at, rise + over), (end - 0.0008, rise)]
        at = end
    return out


def printed(b, words, middle, face, long, tall, bold):
    """Words printed down a face, reading toward the blade; face is +1 or -1, middle how far down and how far out."""
    each = long / (len(words) * 1.30 - .30)
    down, out = middle
    for i, ch in enumerate(words):
        for line in LETTERS[ch]:
            at = [((i * 1.30 + x) * each - long / 2 + .22 * (y - .5) * tall, (y - .5) * tall) for x, y in line]
            band(b, [Vector((y * face, -down - x, face * out)) for x, y in at], [Z * face] * len(at), bold, .0003, "StickTrim", NONE)


def stick(name, goalie=False):
    s = Shape(goalie)
    made = []

    def piece(called):
        p = Body(called)
        p.vert = lambda at, weights: p.bm.verts.new(at)
        made.append(p)
        return p
    b = piece(name)
    down = lambda y: Vector((0, -y, 0))
    n = 12

    # the shaft, with rings all the way down: the game bends it when he leans on a shot
    end = s.long - s.neck
    ys = [0, .30, .54, .56, .575, .59, .605, .62, .64, .80, .95, end] if goalie else [k * .065 for k in range(int(end / .065) + 1)] + [end]
    b.loft([(down(y), X, Z, *s.shaft(y), 0.95, NONE) for y in ys], "Stick", n=n, cap=(True, False))

    # the blade, in one with the neck
    edges = s.edges()
    b.loft([s.ring(*e) for e in edges], "Blade", n=n, cap=(False, True))
    # where the two are joined
    w, d = s.shaft(end)
    b.loft([(down(y), X, Z, w + f, d + f, 0.95, NONE) for y, f in ((end - .0030, .0001), (end - .0022, .0006), (end + .0022, .0006), (end + .0030, .0001))], "StickTrim", n=n, cap=(False, False))

    # tape on the blade, heel to toe with the toe left bare, each turn over the last and leaning a little
    first, last = 9.0, len(edges) - 2.6
    path = [between(edges, first + (last - first) * k / 60) for k in range(61)]
    far = [0.0]
    for p, q in zip(path, path[1:]):
        far.append(far[-1] + ((q[0] + q[1]) / 2 - (p[0] + p[1]) / 2).length)

    def spot(x):
        i = next((i for i in range(60) if far[i + 1] >= x), 59)
        f = (x - far[i]) / max(1e-6, far[i + 1] - far[i])
        return tuple(a + (c - a) * f for a, c in zip(path[i], path[i + 1]))
    # (the top edge a little ahead of the bottom one)
    ahead = .005
    wide = .0185
    full = round((far[-1] - (.040 if goalie else .034)) / wide)  # this many turns, and then the toe
    cuts = [0, round(full / 3), round(full * 2 / 3), full]
    wound = turns(far[-1], wide, .0006, .0008)
    for called, a, z in (("TapeHeel", cuts[0], cuts[1]), ("TapeMid", cuts[1], cuts[2]), ("TapeFront", cuts[2], cuts[3]), ("TapeToe", cuts[3], None)):
        # (each begins under the end of the one before, so that nothing shows between them)
        part = wound[max(0, a * 2 - 1):None if z is None else z * 2]
        rings = [s.ring(spot(max(0, x - ahead))[0], spot(min(far[-1], x + ahead))[1], f) for x, f in part]
        if z is None:
            # round the toe it follows the edge itself
            rings = rings[:2] + [s.ring(*e, .0011) for e in edges[next(i for i, e in enumerate(edges) if i > 9 and (sum(e, Vector()) / 2 - sum(path[0], Vector()) / 2).length > part[1][0] + .008):]]
        piece(called).loft(rings, "Tape", n=n, cap=(False, z is None))

    # the grip: a knob on the butt, then tape down to under the hand
    long = .165 if not goalie else .130
    w, d = s.shaft(0)
    knob = ((-.0150, .0052), (-.0140, .0090), (-.0080, .0112), (.0080, .0114), (.0150, .0098), (.0200, .0050))
    if goalie:
        knob = tuple((y * 1.35, f * 1.45) for y, f in knob)
    b.loft([(down(y), X, Z, w * .80 + f, d * .80 + f, .35, NONE) for y, f in knob], "Grip", n=n)
    skew = lambda y: Vector((1, -.30, 0))
    taped = turns(long * 2, .0165, .0007, .0011)
    for called, some in (("GripTape", taped[:20 if not goalie else 16]), ("GripLong", taped[19 if not goalie else 15:])):
        piece(called).loft([(down(.014 + y), skew(y), Z, w + f, d + f, .85, NONE) for y, f in some], "Grip", n=n)

    # printed on: the maker's mark along both faces, and a slanted flash above the neck
    mark, sweep = piece("Mark"), piece("Flash")
    for q in (1, -1):
        if goalie:
            printed(mark, "HGM", (.86, s.thin + .0001), q, .22, .046, .0110)
        else:
            printed(mark, "HGM", (.80, s.shaft(.80)[1] + .0001), q, .150, .0180, .0050)
    lean = Vector((1, -1.5, 0))
    flash = ((.685, .012), (.705, .006), (1.020, .006), (1.034, .016)) if goalie else ((.655, .008), (.672, .020), (.925, .020), (.954, .008), (1.02, .070), (1.105, .020), (1.140, .008))
    for y, long_ in flash:
        k = (.0004, .0004)
        rings = [y, y + long_] if long_ < .03 else [y, y + long_ / 2, y + long_]
        sweep.loft([(down(r), lean if not goalie else Vector((1, -.55, 0)), Z, s.shaft(r)[0] + k[0], s.shaft(r)[1] + k[1], 0.95, NONE) for r in rings], "StickTrim", n=n, cap=(False, False))
    return [p.finish(None) for p in made]


def pictures(sticks):
    sc = bpy.context.scene
    os.makedirs(PREVIEW, exist_ok=True)
    sc.render.engine = "CYCLES"
    sc.cycles.samples = 32
    sc.cycles.use_denoising = True
    sc.view_settings.view_transform = "Standard"
    world = sc.world = bpy.data.worlds.new("Sky")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.75, 0.82, 0.9, 1)
    world.node_tree.nodes["Background"].inputs[1].default_value = 0.6
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy = 2.5
    sun.rotation_euler = (math.radians(35), math.radians(20), 0)
    sc.collection.objects.link(sun)
    bpy.ops.mesh.primitive_plane_add(size=8, location=(0, 0, -.06))
    floor = bpy.context.object
    m = bpy.data.materials.new("Floor")
    m.use_nodes = True
    m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.42, 0.46, 0.5, 1)
    floor.data.materials.append(m)
    for o in sticks[1]:
        o.location.x = .55
    shots = {"whole": ((.35, -.68, 0), (.35, -.68, 3.1), (900, 1500), 60), "blade": ((.10, -1.42, 0), (.02, -1.95, .62), (1400, 900), 50), "grip": ((0, -.12, 0), (.22, -.32, .34), (1200, 900), 50),
             "goalie": ((.66, -1.20, 0), (.60, -1.95, .85), (1400, 1000), 50), "edge": ((.10, -1.45, 0), (.9, -2.0, .10), (1400, 700), 60)}
    for name, (target, at, size, lens) in shots.items():
        models.render(os.path.join(PREVIEW, name + ".png"), target, at, size, lens)


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    os.makedirs(OUT, exist_ok=True)
    sticks = [stick("SkaterStick"), stick("GoalieStick", True)]
    for parts in sticks:
        # (The pieces are called the same on both, which is how the game finds them.)
        for o in parts:
            o.name = o.data.name = o.name.split(".")[0]
        export(parts[0].name, parts)
        for o in parts:
            o.name = o.data.name = "exported"
    if PREVIEW:
        pictures(sticks)


if __name__ == "__main__":
    main()
