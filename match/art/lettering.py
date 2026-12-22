"""
The letters drawn here rather than taken from a font file: thick lines on a grid (see build_parts.varsity), cut up,
joined and shaped with polygon arithmetic. build_parts.py calls all_fonts().
"""
import math


# ---------------------------------------------------------------- polygon arithmetic: straight edges, filled where winding isn't 0

def area(pts):
    return sum(a[0] * b[1] - b[0] * a[1] for a, b in zip(pts, pts[1:] + pts[:1])) / 2


def winding(polys, x, y):
    n = 0
    for p in polys:
        for (x0, y0), (x1, y1) in zip(p, p[1:] + p[:1]):
            if (y0 <= y) != (y1 <= y) and x0 + (y - y0) * (x1 - x0) / (y1 - y0) > x:
                n += 1 if y1 > y0 else -1
    return n


def combine(a, b, keep):
    """The outline of everywhere keep(in a, in b) holds. Polygons in, clean polygons out: outer ones one way round, holes the other."""
    edges = []
    for p in a + b:
        for u, v in zip(p, p[1:] + p[:1]):
            u, v = (round(u[0], 3), round(u[1], 3)), (round(v[0], 3), round(v[1], 3))
            if u != v:
                edges.append((u, v))
    cuts = [[] for _ in edges]
    for i, ((ax, ay), (bx, by)) in enumerate(edges):
        for j in range(i + 1, len(edges)):
            (cx, cy), (dx, dy) = edges[j]
            if max(ax, bx) < min(cx, dx) - 1e-6 or max(cx, dx) < min(ax, bx) - 1e-6 or max(ay, by) < min(cy, dy) - 1e-6 or max(cy, dy) < min(ay, by) - 1e-6:
                continue
            rx, ry, sx, sy = bx - ax, by - ay, dx - cx, dy - cy
            det = rx * sy - ry * sx
            if abs(det) > 1e-9:
                t, u = ((cx - ax) * sy - (cy - ay) * sx) / det, ((cx - ax) * ry - (cy - ay) * rx) / det
                if -1e-6 <= t <= 1 + 1e-6 and -1e-6 <= u <= 1 + 1e-6:
                    p = (round(ax + t * rx, 3), round(ay + t * ry, 3))
                    cuts[i].append(p)
                    cuts[j].append(p)
            elif abs((cx - ax) * ry - (cy - ay) * rx) < 1e-3 * math.hypot(rx, ry):  # along the same line
                cuts[i] += [(cx, cy), (dx, dy)]
                cuts[j] += [(ax, ay), (bx, by)]
    bits = set()
    for (u, v), extra in zip(edges, cuts):
        d = (v[0] - u[0], v[1] - u[1])
        n2 = d[0] ** 2 + d[1] ** 2
        on = sorted({(((p[0] - u[0]) * d[0] + (p[1] - u[1]) * d[1]) / n2, p) for p in extra})
        line = [u] + [p for t, p in on if 0 < t < 1 and p not in (u, v)] + [v]
        for p, q in zip(line, line[1:]):
            if p != q:
                bits.add((min(p, q), max(p, q)))
    out = {}
    for p, q in bits:
        mx, my = (p[0] + q[0]) / 2, (p[1] + q[1]) / 2
        k = 0.004 / math.dist(p, q)
        nx, ny = -(q[1] - p[1]) * k, (q[0] - p[0]) * k

        def filled(x, y):
            return keep(winding(a, x, y) != 0, winding(b, x, y) != 0)
        left, right = filled(mx + nx, my + ny), filled(mx - nx, my - ny)
        if left != right:  # keep the filled side on the left
            s, e = (p, q) if left else (q, p)
            out.setdefault(s, []).append(e)
    rings = []
    while out:
        start = next(iter(out))
        ring, at, came = [start], start, None
        while True:
            ways = out[at]
            if came is not None and len(ways) > 1:  # where outlines touch, turn as sharply as possible so they stay apart
                ways.sort(key=lambda w: (math.atan2(w[1] - at[1], w[0] - at[0]) - came - math.pi) % (2 * math.pi))
            to = ways.pop(-1 if came is not None else 0)
            if not ways:
                del out[at]
            came = math.atan2(to[1] - at[1], to[0] - at[0])
            if to == start or to not in out:
                break
            ring.append(to)
            at = to
        ring = tidy(ring)
        if len(ring) > 2 and abs(area(ring)) > 0.5:
            rings.append(ring)
    return rings


def tidy(ring):
    """Without the points that lie on a straight line."""
    done = False
    while not done and len(ring) > 3:
        done = True
        for i in range(len(ring)):
            a, b, c = ring[i - 1], ring[i], ring[(i + 1) % len(ring)]
            if abs((b[0] - a[0]) * (c[1] - b[1]) - (b[1] - a[1]) * (c[0] - b[0])) < 0.02 * max(1, math.dist(a, c)):
                del ring[i]
                done = False
                break
    return ring


def join(polys):
    return combine([p if area(p) > 0 else p[::-1] for p in polys], [], lambda a, b: a)


def cut(a, b):
    return combine(a, [p if area(p) > 0 else p[::-1] for p in b], lambda a, b: a and not b)


def box(x0, y0, x1, y1):
    return [(x0, y0), (x1, y0), (x1, y1), (x0, y1)]


# ---------------------------------------------------------------- ways of drawing a line

def lines(glyph):
    return [line if isinstance(line, tuple) else (line, False) for line in glyph]


def segments(glyph):
    for pts, closed in lines(glyph):
        yield from zip(pts, pts[1:] + (pts[:1] if closed else []))


def hull(pts):
    pts = sorted(set(pts))

    def half(ps):
        h = []
        for p in ps:
            while len(h) > 1 and (h[-1][0] - h[-2][0]) * (p[1] - h[-2][1]) - (h[-1][1] - h[-2][1]) * (p[0] - h[-2][0]) <= 0:
                h.pop()
            h.append(p)
        return h[:-1]
    return half(pts) + half(pts[::-1])


def pen(glyph, nib):
    """Every line drawn with a pen of this shape."""
    return join([hull([(x + dx, y + dy) for x, y in seg for dx, dy in nib]) for seg in segments(glyph)])


def disc(r, n=16):
    return [(r * math.cos(2 * math.pi * (i + 0.5) / n), r * math.sin(2 * math.pi * (i + 0.5) / n)) for i in range(n)]


def ends(glyph):
    """Where stems finish: open ends at the top or bottom of a letter, on lines that are near enough upright."""
    for pts, closed in lines(glyph):
        if closed:
            continue
        for a, b in ((pts[0], pts[1]), (pts[-1], pts[-2])):
            if abs(b[1] - a[1]) > 1.6 * abs(b[0] - a[0]) and (a[1] < 12 or a[1] > 88):
                yield a


PIXELS = {
    "A": "01110 10001 10001 11111 10001 10001 10001", "B": "11110 10001 10001 11110 10001 10001 11110", "C": "01111 10000 10000 10000 10000 10000 01111",
    "D": "11110 10001 10001 10001 10001 10001 11110", "E": "11111 10000 10000 11110 10000 10000 11111", "F": "11111 10000 10000 11110 10000 10000 10000",
    "G": "01111 10000 10000 10011 10001 10001 01111", "H": "10001 10001 10001 11111 10001 10001 10001", "I": "111 010 010 010 010 010 111",
    "J": "00111 00010 00010 00010 00010 10010 01100", "K": "10001 10010 10100 11000 10100 10010 10001", "L": "10000 10000 10000 10000 10000 10000 11111",
    "M": "10001 11011 10101 10101 10001 10001 10001", "N": "10001 11001 10101 10011 10001 10001 10001", "O": "01110 10001 10001 10001 10001 10001 01110",
    "P": "11110 10001 10001 11110 10000 10000 10000", "Q": "01110 10001 10001 10001 10101 10010 01101", "R": "11110 10001 10001 11110 10100 10010 10001",
    "S": "01111 10000 10000 01110 00001 00001 11110", "T": "11111 00100 00100 00100 00100 00100 00100", "U": "10001 10001 10001 10001 10001 10001 01110",
    "V": "10001 10001 10001 10001 10001 01010 00100", "W": "10001 10001 10001 10101 10101 11011 10001", "X": "10001 10001 01010 00100 01010 10001 10001",
    "Y": "10001 10001 01010 00100 00100 00100 00100", "Z": "11111 00001 00010 00100 01000 10000 11111",
    "0": "01110 10001 10011 10101 11001 10001 01110", "1": "010 110 010 010 010 010 111", "2": "01110 10001 00001 00110 01000 10000 11111",
    "3": "11110 00001 00001 01110 00001 00001 11110", "4": "00010 00110 01010 10010 11111 00010 00010", "5": "11111 10000 11110 00001 00001 10001 01110",
    "6": "01110 10000 10000 11110 10001 10001 01110", "7": "11111 00001 00010 00100 01000 01000 01000", "8": "01110 10001 10001 01110 10001 10001 01110",
    "9": "01110 10001 10001 01111 00001 00001 01110", "-": "000 000 000 111 000 000 000", ".": "0 0 0 0 0 0 1", "'": "1 1 0 0 0 0 0",
    "&": "01100 10010 10100 01000 10101 10010 01101", "!": "1 1 1 1 1 0 1", "#": "01010 01010 11111 01010 11111 01010 01010", "/": "001 001 001 010 100 100 100",
}

# Straight-sided capitals for the broad pen, with the breaks and spurs of black letter.
GOTHIC = {
    "A": [[(10, 88), (16, 80), (16, 22), (30, 10), (46, 22), (46, 78), (56, 88)], [(16, 54), (46, 54)], [(4, 20), (16, 12)]],
    "B": [[(12, 12), (12, 80), (24, 90), (42, 90), (52, 78), (52, 60), (40, 50), (50, 40), (50, 22), (38, 12), (4, 12)], [(12, 50), (40, 50)]],
    "C": [[(50, 24), (40, 10), (24, 14), (12, 28), (12, 74), (26, 90), (44, 86), (54, 76)], [(34, 26), (34, 74)]],
    "D": [[(4, 14), (18, 10), (40, 12), (54, 28), (54, 72), (38, 90), (18, 88), (8, 80)], [(20, 12), (20, 86)]],
    "E": [[(50, 22), (40, 10), (24, 14), (12, 28), (12, 74), (26, 90), (44, 86), (54, 76)], [(12, 50), (44, 50)]],
    "F": [[(54, 14), (40, 10), (20, 12), (18, 24), (18, 78), (8, 90)], [(4, 50), (44, 50)]],
    "G": [[(50, 22), (40, 10), (24, 14), (12, 28), (12, 74), (26, 90), (42, 88), (52, 76), (52, 52), (32, 52)]],
    "H": [[(6, 12), (16, 20), (16, 80), (8, 90)], [(16, 54), (34, 44), (50, 54), (50, 78), (42, 92)], [(48, 10), (40, 20), (44, 40)]],
    "I": [[(8, 16), (22, 12), (22, 86), (36, 84)], [(8, 88), (22, 86)], [(22, 12), (36, 10)]],
    "J": [[(18, 14), (44, 10), (42, 22), (42, 74), (28, 90), (10, 80)]],
    "K": [[(6, 12), (16, 20), (16, 80), (8, 90)], [(50, 12), (34, 30), (16, 50)], [(20, 48), (38, 58), (44, 80), (56, 88)]],
    "L": [[(8, 14), (18, 12), (18, 84), (32, 90), (54, 80)]],
    "M": [[(4, 16), (14, 12), (14, 78), (6, 90)], [(14, 20), (28, 10), (38, 20), (38, 86)], [(38, 20), (52, 10), (62, 20), (62, 78), (72, 88)]],
    "N": [[(4, 16), (14, 12), (14, 78), (6, 90)], [(14, 22), (36, 10), (50, 22), (50, 78), (60, 88)]],
    "O": [[(34, 10), (12, 26), (12, 74), (30, 90), (52, 74), (52, 26), (34, 10)]],
    "P": [[(4, 16), (16, 12), (16, 78), (6, 92)], [(16, 18), (38, 10), (52, 22), (52, 50), (38, 62), (16, 58)]],
    "Q": [[(34, 10), (12, 26), (12, 74), (30, 90), (52, 74), (52, 26), (34, 10)], [(34, 68), (58, 92)]],
    "R": [[(4, 16), (16, 12), (16, 78), (6, 90)], [(16, 18), (38, 10), (50, 20), (50, 40), (38, 50), (18, 50)], [(36, 50), (46, 78), (58, 88)]],
    "S": [[(52, 22), (38, 10), (20, 14), (12, 28), (18, 42), (44, 54), (52, 70), (42, 86), (26, 90), (8, 78)]],
    "T": [[(4, 22), (14, 12), (40, 14), (56, 8)], [(30, 14), (22, 26), (22, 74), (34, 90), (52, 80)]],
    "U": [[(4, 14), (14, 18), (14, 74), (28, 90), (48, 78)], [(48, 10), (48, 80), (60, 88)]],
    "V": [[(6, 12), (16, 18), (16, 70), (32, 90), (50, 72), (50, 24), (40, 10)]],
    "W": [[(4, 12), (14, 18), (14, 74), (26, 90), (38, 78)], [(38, 14), (38, 78), (50, 90), (62, 74), (62, 24), (54, 10)]],
    "X": [[(8, 14), (18, 14), (42, 86), (54, 86)], [(50, 12), (12, 88)], [(16, 50), (46, 50)]],
    "Y": [[(6, 12), (16, 18), (16, 44), (30, 56), (48, 46)], [(50, 10), (48, 24), (48, 72), (30, 90), (12, 84)]],
    "Z": [[(8, 20), (18, 12), (50, 12), (12, 86), (42, 88), (54, 78)], [(18, 50), (46, 50)]],
    "0": [[(32, 10), (12, 26), (12, 74), (30, 90), (50, 74), (50, 26), (32, 10)]],
    "1": [[(8, 26), (24, 12), (24, 84), (34, 88)], [(10, 90), (24, 86)]],
    "2": [[(10, 28), (24, 10), (44, 18), (46, 38), (12, 84), (40, 88), (54, 78)]],
    "3": [[(10, 20), (26, 10), (46, 20), (44, 40), (26, 50), (48, 62), (48, 78), (30, 90), (8, 80)]],
    "4": [[(42, 92), (42, 10), (8, 64), (56, 64)]],
    "5": [[(52, 12), (18, 12), (14, 46), (38, 44), (50, 58), (50, 76), (32, 90), (8, 80)]],
    "6": [[(48, 14), (30, 12), (12, 34), (12, 76), (30, 90), (50, 78), (50, 58), (34, 46), (14, 54)]],
    "7": [[(6, 22), (14, 12), (52, 12), (28, 56), (26, 90)]],
    "8": [[(30, 10), (14, 22), (16, 38), (46, 58), (50, 76), (32, 90), (12, 76), (14, 60), (44, 40), (48, 22), (30, 10)]],
    "9": [[(14, 86), (32, 88), (50, 66), (50, 24), (32, 10), (12, 22), (12, 42), (28, 54), (48, 46)]],
    "-": [[(8, 54), (30, 48)]], ".": [[(10, 88), (12, 86)]], "'": [[(12, 10), (8, 28)]], "!": [[(12, 10), (12, 62)], [(12, 86), (14, 84)]],
    "&": [[(54, 90), (14, 34), (18, 14), (34, 12), (38, 28), (12, 58), (14, 82), (32, 90), (54, 58)]], "/": [[(42, 8), (8, 92)]],
    "#": [[(20, 10), (14, 90)], [(44, 10), (38, 90)], [(4, 36), (54, 36)], [(4, 66), (54, 66)]],
}


def all_fonts(strokes, offset, fmt, poly):
    """id -> font, from the varsity letters' lines."""
    base = strokes()

    def thick(glyph, w):
        """A glyph's lines this thick, corners mitred, as clean polygons."""
        out = []
        for pts, closed in lines(glyph):
            a, b = offset(pts, w, closed)
            if closed:
                big, small = (a, b) if abs(area(a)) > abs(area(b)) else (b, a)
                out += [big if area(big) > 0 else big[::-1], small if area(small) < 0 else small[::-1]]
            else:
                ring = a + b[::-1]
                out.append(ring if area(ring) > 0 else ring[::-1])
        return combine(out, [], lambda a, b: a)

    def clip(polys):
        return combine(polys, [box(-50, 0, 200, 100)], lambda a, b: a and b)

    def font(name, glyphs, space=34, gap=5, tall=None):
        out = {" ": f"{space}|"}
        for ch, polys in glyphs.items():
            xs = [x for p in polys for x, _ in p]
            if tall is not None:  # the lines' own reach, up to a capital's height
                k = 100 / (tall[1] - tall[0])
                polys = [[(x * k, (y - tall[0]) * k) for x, y in p] for p in polys]
                xs = [x * k for x in xs]
            x0, x1 = min(xs), max(xs)
            out[ch] = f"{round(x1 - x0 + 2 * gap)}|" + fmt([c for p in polys for c in poly(*[(x - x0 + gap, y) for x, y in p])], 1)
        return {"name": name, "glyphs": out}

    def scaled(k, c=10):
        """The same letters with the lines further apart or closer, their cut corners as they were."""
        return {ch: [([(x * k, y) for x, y in pts], closed) for pts, closed in lines(g)] for ch, g in strokes(c).items()}

    solid = {ch: clip(thick(g, 10)) for ch, g in base.items()}
    middle = {ch: (min(x for p in g for x, _ in p) + max(x for p in g for x, _ in p)) / 2 for ch, g in solid.items()}

    def stencil(ch):
        g, m = solid[ch], middle[ch]
        if ch in "-.'!/#":
            return g
        if ch in "ITY1J7":
            return cut(g, [box(-20, 58, 100, 65)])
        if ch in "VWXMNKAZ24&":
            return cut(g, [box(-20, 46 if ch not in "Z2" else 60, 100, 53 if ch not in "Z2" else 67)])
        return cut(g, [box(m - 3.5, -5, m + 3.5, 105)])

    def spurs(ch):
        g = [p for p in solid[ch]]
        for x, y in ends(base[ch]):
            top = y < 50
            g.append(box(x - 17, 0 if top else 87, x + 17, 13 if top else 100))
        return join_keep(g)

    def join_keep(polys):
        return combine(polys, [], lambda a, b: a)

    def slits(ch):
        return cut(solid[ch], [box(-30, y, 130, y + h) for y, h in ((44, 2.2), (54, 3), (64, 4), (74.5, 5), (86, 6))])

    crack = [[(-20, 30), (12, 36), (22, 28), (34, 44), (48, 38), (100, 52), (100, 54.5), (47, 42.5), (33, 49), (21, 33), (12, 41), (-20, 33)],
             [(26, -10), (34, 14), (28, 26), (38, 40), (34, 42), (23, 27), (29, 14), (22, -10)], [(-10, 84), (16, 70), (26, 76), (44, 60), (60, 70), (59, 74), (44, 66), (27, 82), (16, 76), (-10, 88)],
             [(40, 110), (36, 88), (46, 76), (50, 77), (41, 89), (45, 110)]]
    nib = [(-9, 5.5), (-7, 7.5), (9, -5.5), (7, -7.5)]
    wedge_nib = [(-10, -4.5), (10, -4.5), (10, 4.5), (-10, 4.5)]

    def wedges(ch):
        g = pen(base[ch], wedge_nib)
        for x, y in ends(base[ch]):
            top = y < 50
            e = 4 if top else 96
            s = 1 if top else -1
            g = g + [(lambda t: t if area(t) > 0 else t[::-1])([(x - 19, e - 5 * s), (x + 19, e - 5 * s), (x + 10, e + 15 * s), (x - 10, e + 15 * s)])]
        return clip(join_keep(g))

    def pixels(ch):
        rows = PIXELS[ch].split()
        s = 100 / 7
        return join([box(x * s, y * s, (x + 1) * s, (y + 1) * s) for y, r in enumerate(rows) for x, on in enumerate(r) if on == "1"])

    # Round ends would run past the line: the strokes stop a pen's width short of it.
    round_ = {ch: pen([([(x, min(90, max(10, y))) for x, y in pts], closed) for pts, closed in lines(g)], disc(10)) for ch, g in base.items()}
    return {
        "ballpark": font("Ballpark", {ch: spurs(ch) for ch in base}, gap=3),
        "inline": font("Inline", {ch: cut(solid[ch], pen(g, disc(2.4, 8))) for ch, g in base.items()}),
        "stencil": font("Stencil", {ch: stencil(ch) for ch in base}),
        "stripes": font("Speed lines", {ch: slits(ch) for ch in base}),
        "cracked": font("Cracked", {ch: cut(solid[ch], crack) for ch in base}),
        "wide": font("Wide", {ch: clip(thick(g, 10)) for ch, g in scaled(1.65, 14).items()}, space=50, gap=6),
        "tall": font("Tall", {ch: clip(thick(g, 7)) for ch, g in scaled(0.68, 8).items()}, space=24, gap=4, tall=(3, 97)),
        "round": font("Rounded", round_),
        "western": font("Western", {ch: wedges(ch) for ch in base}, gap=3),
        "gothic": font("Gothic", {ch: pen(g, nib) for ch, g in GOTHIC.items()}, gap=3, tall=(3, 97)),
        "pixel": font("Pixel", {ch: pixels(ch) for ch in PIXELS}, space=57, gap=7),
    }
