"""
Builds the design library that team logos and uniforms are made from: shapes, the league's 32 marks, letters,
patterns, yokes, pad styles, colour schemes and ready-made kits. The web app and Unity read the same file.

    npx tsx --tsconfig packages/web/tsconfig.json tools/logo-svgs.tsx <logos.json>
    python match/art/build_parts.py <logos.json>

Every outline is written as absolute M, L, C and Z commands, y down, so a reader needs no more than that.
Shapes sit in a 100 x 100 box and are stretched to the layer's size; letters have capitals 100 tall.
A font may be another one leaning over ("of" and "slant").
"""
import json
import math
import os
import re
import sys
import unicodedata
import xml.etree.ElementTree as ET

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from icons import make  # noqa: E402
from lettering import all_fonts  # noqa: E402

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT = [os.path.join(ROOT, p) for p in ("match/unity/Assets/Match/Resources/Design/parts.json", "packages/sim-core/src/design-parts.json")]

# ---------------------------------------------------------------- outlines: lists of (command, numbers)


def compose(m, n):
    a, b, c, d, e, f = m
    g, h, i, j, k, l = n
    return (a * g + c * h, b * g + d * h, a * i + c * j, b * i + d * j, a * k + c * l + e, b * k + d * l + f)


def apply(m, path):
    a, b, c, d, e, f = m
    out = []
    for cmd, v in path:
        out.append((cmd, [w for i in range(0, len(v), 2) for w in (a * v[i] + c * v[i + 1] + e, b * v[i] + d * v[i + 1] + f)]))
    return out


def fmt(path, digits=1):
    def num(v):
        s = f"{round(v, digits):.{digits}f}"
        s = s.rstrip("0").rstrip(".") if "." in s else s
        return "0" if s in ("-0", "") else s
    return "".join(c + " ".join(num(v) for v in vs) for c, vs in path)


def bounds(path):
    xs = [v for _, vs in path for v in vs[0::2]]
    ys = [v for _, vs in path for v in vs[1::2]]
    return min(xs), min(ys), max(xs), max(ys)


def fit(path):
    """Into the 100 x 100 box, with its natural width over height."""
    x0, y0, x1, y1 = bounds(path)
    return apply((100 / (x1 - x0), 0, 0, 100 / (y1 - y0), -x0 * 100 / (x1 - x0), -y0 * 100 / (y1 - y0)), path), (x1 - x0) / (y1 - y0)


def arc(x0, y0, rx, ry, rot, large, sweep, x1, y1):
    """An SVG arc as cubics."""
    if rx == 0 or ry == 0 or (x0 == x1 and y0 == y1):
        return [("L", [x1, y1])]
    phi = math.radians(rot)
    cp, sp = math.cos(phi), math.sin(phi)
    dx, dy = (x0 - x1) / 2, (y0 - y1) / 2
    xp, yp = cp * dx + sp * dy, -sp * dx + cp * dy
    rx, ry = abs(rx), abs(ry)
    lam = xp * xp / (rx * rx) + yp * yp / (ry * ry)
    if lam > 1:
        rx, ry = rx * math.sqrt(lam), ry * math.sqrt(lam)
    num = rx * rx * ry * ry - rx * rx * yp * yp - ry * ry * xp * xp
    k = math.sqrt(max(0, num / (rx * rx * yp * yp + ry * ry * xp * xp))) * (-1 if large == sweep else 1)
    cxp, cyp = k * rx * yp / ry, -k * ry * xp / rx
    cx, cy = cp * cxp - sp * cyp + (x0 + x1) / 2, sp * cxp + cp * cyp + (y0 + y1) / 2
    t0 = math.atan2((yp - cyp) / ry, (xp - cxp) / rx)
    t1 = math.atan2((-yp - cyp) / ry, (-xp - cxp) / rx)
    d = t1 - t0
    if sweep and d < 0:
        d += 2 * math.pi
    if not sweep and d > 0:
        d -= 2 * math.pi
    n = max(1, math.ceil(abs(d) / (math.pi / 2) - 1e-9))
    out = []
    for i in range(n):
        a, b = t0 + d * i / n, t0 + d * (i + 1) / n
        h = 4 / 3 * math.tan((b - a) / 4)

        def p(t, off=0.0):
            x, y = math.cos(t) - off * math.sin(t), math.sin(t) + off * math.cos(t)
            return [cp * rx * x - sp * ry * y + cx, sp * rx * x + cp * ry * y + cy]
        out.append(("C", p(a, h) + p(b, -h) + p(b)))
    return out


def parse(d):
    tokens = re.findall(r"[a-zA-Z]|-?(?:\d+\.?\d*|\.\d+)(?:e-?\d+)?", d)
    out, i, cmd = [], 0, ""
    x = y = sx = sy = 0.0
    last = None  # the previous control point, for S and T
    while i < len(tokens):
        if tokens[i].isalpha():
            cmd = tokens[i]
            i += 1
        rel = cmd.islower()
        c = cmd.upper()

        def take(n):
            nonlocal i
            v = [float(t) for t in tokens[i:i + n]]
            i += n
            return v
        if c == "Z":
            out.append(("Z", []))
            x, y, last = sx, sy, None
            continue
        if c == "A":
            # arc flags may run together ("0 01-1 2"): split them by hand
            rx, ry, rot = take(3)
            flags = []
            while len(flags) < 2:
                t = tokens[i]
                flags.append(int(t[0]))
                if len(t) > 1:
                    tokens[i] = t[1:]
                else:
                    i += 1
            ex, ey = take(2)
            if rel:
                ex, ey = ex + x, ey + y
            out += arc(x, y, rx, ry, rot, flags[0], flags[1], ex, ey)
            x, y, last = ex, ey, None
            continue
        n = {"M": 2, "L": 2, "H": 1, "V": 1, "C": 6, "S": 4, "Q": 4, "T": 2}[c]
        v = take(n)
        if c == "H":
            v = [v[0] + (x if rel else 0), y]
        elif c == "V":
            v = [x, v[0] + (y if rel else 0)]
        elif rel:
            v = [w + (x if k % 2 == 0 else y) for k, w in enumerate(v)]
        if c == "M":
            out.append(("M", v))
            sx, sy, last = v[0], v[1], None
            cmd = "l" if rel else "L"
        elif c in "LHV":
            out.append(("L", v))
            last = None
        elif c in "CS":
            if c == "S":
                a = [2 * x - last[1][0], 2 * y - last[1][1]] if last and last[0] == "C" else [x, y]
                v = a + v
            out.append(("C", v))
            last = ("C", v[2:4])
        else:
            q = v[:2] if c == "Q" else ([2 * x - last[1][0], 2 * y - last[1][1]] if last and last[0] == "Q" else [x, y])
            e = v[-2:]
            out.append(("C", [x + (q[0] - x) * 2 / 3, y + (q[1] - y) * 2 / 3, e[0] + (q[0] - e[0]) * 2 / 3, e[1] + (q[1] - e[1]) * 2 / 3] + e))
            last = ("Q", q)
        x, y = out[-1][1][-2:]
    return out


def poly(*pts):
    return [("M" if i == 0 else "L", list(p)) for i, p in enumerate(pts)] + [("Z", [])]


def circle(cx, cy, r, hole=False):
    s = 0 if hole else 1
    return parse(f"M{cx - r} {cy}A{r} {r} 0 1 {s} {cx + r} {cy}A{r} {r} 0 1 {s} {cx - r} {cy}Z")


def polar(n, radii, rot=-90, cx=50, cy=50):
    k = len(radii)
    return poly(*[(cx + radii[i % k] * math.cos(math.radians(rot + 360 * i / (n * k))), cy + radii[i % k] * math.sin(math.radians(rot + 360 * i / (n * k)))) for i in range(n * k)])


def rev(pts):
    return list(reversed(pts))


# ---------------------------------------------------------------- shapes

def bar(x0, y0, x1, y1, w):
    dx, dy = x1 - x0, y1 - y0
    k = w / 2 / math.hypot(dx, dy)
    return poly((x0 - dy * k, y0 + dx * k), (x0 + dy * k, y0 - dx * k), (x1 + dy * k, y1 - dx * k), (x1 - dy * k, y1 + dx * k))


def snowflake():
    out = []
    for i in range(6):
        m = compose((1, 0, 0, 1, 50, 50), (math.cos(i * math.pi / 3), math.sin(i * math.pi / 3), -math.sin(i * math.pi / 3), math.cos(i * math.pi / 3), 0, 0))
        for b in (bar(0, 0, 0, -48, 7), bar(0, -24, 15, -38, 6), bar(0, -24, -15, -38, 6), bar(0, -12, 9, -20, 5), bar(0, -12, -9, -20, 5)):
            out += apply(m, b)
    return out


def gear(n=10):
    pts = []
    for i in range(n):
        for a, r in ((-0.30, 38), (-0.20, 49), (0.20, 49), (0.30, 38)):
            t = 2 * math.pi * (i + a) / n
            pts.append((50 + r * math.cos(t), 50 + r * math.sin(t)))
    return poly(*pts) + circle(50, 50, 16, True)


def saw(n=16):
    pts = []
    for i in range(n):
        for a, r in ((0, 38), (0.75, 49)):
            t = 2 * math.pi * (i + a) / n
            pts.append((50 + r * math.cos(t), 50 + r * math.sin(t)))
    return poly(*pts) + circle(50, 50, 10, True)


def rays(n=12):
    out = []
    for i in range(n):
        a, b = 2 * math.pi * i / n, 2 * math.pi * (i + 0.5) / n
        out += poly((50, 50), (50 + 50 * math.cos(a), 50 + 50 * math.sin(a)), (50 + 50 * math.cos(b), 50 + 50 * math.sin(b)))
    return out


def stick_():
    return parse("M14 2L22 0L62 76C64 80 68 82 72 82H94C99 82 99 94 94 94H64C58 94 54 91 51 86Z")


def paw():
    p = parse("M50 48C66 48 80 64 80 78C80 90 70 94 62 90C54 86 46 86 38 90C30 94 20 90 20 78C20 64 34 48 50 48Z")
    for x, y, r in ((16, 44, 11), (36, 22, 12), (64, 22, 12), (84, 44, 11)):
        p += circle(x, y, r)
    return p


def claws():
    out = []
    for dx in (0, 24, 48):
        out += apply((1, 0, 0, 1, dx, 0), parse("M44 0C50 2 50 8 47 14C38 36 26 62 6 98C4 101 0 100 1 96C10 62 24 30 38 4C39 1 41 -1 44 0Z"))
    return out


SHAPES = [  # id, name, group, outline
    ("square", "Square", "Basic", poly((0, 0), (100, 0), (100, 100), (0, 100))),
    ("round-square", "Rounded square", "Basic", parse("M18 0H82A18 18 0 0 1 100 18V82A18 18 0 0 1 82 100H18A18 18 0 0 1 0 82V18A18 18 0 0 1 18 0Z")),
    ("circle", "Circle", "Basic", circle(50, 50, 50)),
    ("ring", "Ring", "Basic", circle(50, 50, 50) + circle(50, 50, 38, True)),
    ("thin-ring", "Thin ring", "Basic", circle(50, 50, 50) + circle(50, 50, 46, True)),
    ("half", "Half circle", "Basic", parse("M0 50A50 50 0 0 1 100 50Z")),
    ("quarter", "Quarter", "Basic", parse("M0 100V0A100 100 0 0 1 100 100Z")),
    ("triangle", "Triangle", "Basic", poly((50, 0), (100, 100), (0, 100))),
    ("wedge", "Right triangle", "Basic", poly((0, 0), (100, 100), (0, 100))),
    ("diamond", "Diamond", "Basic", poly((50, 0), (100, 50), (50, 100), (0, 50))),
    ("slant", "Slanted bar", "Basic", poly((30, 0), (100, 0), (70, 100), (0, 100))),
    ("trapezoid", "Trapezoid", "Basic", poly((20, 0), (80, 0), (100, 100), (0, 100))),
    ("pentagon", "Pentagon", "Basic", polar(5, [50])),
    ("hexagon", "Hexagon", "Basic", polar(6, [50])),
    ("octagon", "Octagon", "Basic", polar(8, [50], -67.5)),
    ("cross", "Cross", "Basic", poly((35, 0), (65, 0), (65, 35), (100, 35), (100, 65), (65, 65), (65, 100), (35, 100), (35, 65), (0, 65), (0, 35), (35, 35))),
    ("frame", "Square frame", "Basic", poly((0, 0), (100, 0), (100, 100), (0, 100)) + poly((10, 10), (10, 90), (90, 90), (90, 10))),
    ("arch", "Arch", "Basic", parse("M0 100V50A50 50 0 0 1 100 50V100H74V50A24 24 0 0 0 26 50V100Z")),
    ("star", "Star", "Stars", polar(5, [50, 20])),
    ("star-fat", "Bold star", "Stars", polar(5, [50, 27])),
    ("star-4", "Four points", "Stars", polar(4, [50, 14])),
    ("star-6", "Six points", "Stars", polar(6, [50, 28])),
    ("star-8", "Compass star", "Stars", polar(4, [50, 13, 30, 13])),
    ("burst", "Burst", "Stars", polar(16, [50, 38])),
    ("rays", "Rays", "Stars", rays()),
    ("chevron", "Chevron", "Marks", poly((0, 0), (50, 60), (100, 0), (100, 40), (50, 100), (0, 40))),
    ("arrow", "Arrow", "Marks", poly((0, 32), (55, 32), (55, 5), (100, 50), (55, 95), (55, 68), (0, 68))),
    ("arrowhead", "Arrowhead", "Marks", poly((50, 0), (100, 100), (50, 74), (0, 100))),
    ("bolt", "Lightning bolt", "Marks", poly((62, 0), (12, 56), (44, 56), (28, 100), (88, 38), (54, 38), (78, 0))),
    ("swoosh", "Speed stripe", "Marks", parse("M0 100C20 50 55 18 100 0C72 30 60 46 52 62C36 58 16 74 0 100Z")),
    ("speed", "Speed lines", "Marks", poly((30, 0), (100, 0), (94, 18), (24, 18)) + poly((8, 41), (86, 41), (80, 59), (2, 59)) + poly((22, 82), (72, 82), (66, 100), (16, 100))),
    ("claws", "Claw marks", "Marks", claws()),
    ("heart", "Heart", "Marks", parse("M50 100C20 74 0 54 0 28C0 10 13 0 27 0C38 0 46 6 50 16C54 6 62 0 73 0C87 0 100 10 100 28C100 54 80 74 50 100Z")),
    ("crescent", "Crescent", "Marks", parse("M75 6.7A50 50 0 1 0 75 93.3A46 46 0 0 1 75 6.7Z")),
    ("shield", "Heater shield", "Shields", parse("M0 0H100V42C100 72 76 90 50 100C24 90 0 72 0 42Z")),
    ("shield-point", "Pointed shield", "Shields", parse("M50 0C62 8 82 12 100 10V50C100 78 74 92 50 100C26 92 0 78 0 50V10C18 12 38 8 50 0Z")),
    ("shield-notch", "Notched shield", "Shields", parse("M14 0H86C86 10 92 16 100 18C94 34 96 48 96 58C94 80 72 92 50 100C28 92 6 80 4 58C4 48 6 34 0 18C8 16 14 10 14 0Z")),
    ("shield-flat", "Modern shield", "Shields", poly((8, 0), (92, 0), (100, 12), (92, 66), (50, 100), (8, 66), (0, 12))),
    ("banner", "Banner", "Shields", poly((0, 22), (18, 22), (18, 0), (82, 0), (82, 22), (100, 22), (90, 61), (100, 100), (72, 100), (72, 78), (28, 78), (28, 100), (0, 100), (10, 61))),
    ("ribbon", "Curved ribbon", "Shields", parse("M0 30C30 -4 70 -4 100 30L92 100C66 70 34 70 8 100Z")),
    ("pennant", "Pennant", "Shields", poly((0, 0), (100, 50), (0, 100))),
    ("stick", "Hockey stick", "Hockey", stick_()),
    ("puck", "Puck", "Hockey", parse("M0 26C0 11 22 0 50 0C78 0 100 11 100 26V74C100 89 78 100 50 100C22 100 0 89 0 74ZM8 26C8 36 26 43 50 43C74 43 92 36 92 26C92 16 74 9 50 9C26 9 8 16 8 26Z")),
    ("skate", "Skate", "Hockey", parse("M12 0L48 4L52 34C62 42 78 44 90 50C98 54 100 62 98 72H8C6 48 14 26 12 0ZM14 78H26V86H74V78H86V86H98C98 94 94 100 88 100H8C4 100 2 94 2 88L14 86Z")),
    ("mask", "Goalie mask", "Hockey", parse("M50 0C80 0 96 20 96 46C96 70 86 80 74 88C68 96 58 100 50 100C42 100 32 96 26 88C14 80 4 70 4 46C4 20 20 0 50 0Z"
                                             "M28 38C24 38 22 41 22 45C24 52 36 56 45 53V44C40 40 34 38 28 38ZM72 38C66 38 60 40 55 44V53C64 56 76 52 78 45C78 41 76 38 72 38ZM32 64V70H46V64ZM54 64V70H68V64ZM36 76V82H64V76Z")),
    ("net", "Net", "Hockey", poly((0, 0), (100, 0), (100, 100), (90, 100), (90, 12), (10, 12), (10, 100), (0, 100)) + poly((10, 38), (90, 38), (90, 42), (10, 42)) + poly((10, 66), (90, 66), (90, 70), (10, 70))
     + poly((34, 12), (38, 12), (38, 100), (34, 100)) + poly((62, 12), (66, 12), (66, 100), (62, 100))),
    ("crown", "Crown", "Symbols", poly((0, 20), (24, 50), (50, 0), (76, 50), (100, 20), (88, 80), (12, 80)) + poly((12, 86), (88, 86), (88, 100), (12, 100))),
    ("flame", "Flame", "Symbols", parse("M52 0C58 22 92 38 92 66C92 88 74 100 50 100C26 100 8 86 8 64C8 48 18 40 22 26C30 32 34 38 34 46C44 36 52 20 52 0ZM50 92C62 92 70 84 70 74C70 62 58 58 54 44C48 58 32 62 32 76C32 86 40 92 50 92Z")),
    ("drop", "Drop", "Symbols", parse("M50 0C62 28 90 44 90 66C90 86 72 100 50 100C28 100 10 86 10 66C10 44 38 28 50 0Z")),
    ("wave", "Wave", "Symbols", parse("M0 100C0 50 26 6 66 0C92 -2 104 24 94 42C88 52 72 50 72 38C72 30 80 28 82 32C82 22 72 16 62 20C40 28 40 62 66 72C80 78 92 74 100 70V100Z")),
    ("mountain", "Mountains", "Symbols", poly((0, 100), (36, 14), (52, 48), (66, 26), (100, 100)) + poly((36, 26), (30, 44), (37, 40), (42, 48), (45, 44))),
    ("snowflake", "Snowflake", "Symbols", snowflake()),
    ("pine", "Pine tree", "Symbols", poly((50, 0), (76, 32), (64, 32), (86, 58), (72, 58), (100, 88), (58, 88), (58, 100), (42, 100), (42, 88), (0, 88), (28, 58), (14, 58), (36, 32), (24, 32))),
    ("leaf", "Maple leaf", "Symbols", poly((50, 0), (60, 18), (71, 13), (67, 38), (80, 27), (84, 35), (100, 33), (94, 48), (100, 53), (76, 72), (78, 80), (54, 77), (55, 100), (45, 100), (46, 77), (22, 80), (24, 72), (0, 53), (6, 48), (0, 33), (16, 35), (20, 27), (33, 38), (29, 13), (40, 18))),
    ("fleur", "Fleur-de-lis", "Symbols", parse("M50 0C62 16 66 28 62 44C60 52 58 56 58 60H64C64 48 74 34 86 36C98 38 104 54 96 64C92 58 84 56 80 60C76 64 76 68 74 72H58C58 84 62 92 50 100C38 92 42 84 42 72H26C24 68 24 64 20 60C16 56 8 58 4 64C-4 54 2 38 14 36C26 34 36 48 36 60H42C42 56 40 52 38 44C34 28 38 16 50 0Z")),
    ("anchor", "Anchor", "Symbols", parse("M50 0A13 13 0 0 1 56 24V32H74V42H56V84C70 82 80 74 83 62L74 66L88 44L100 68L92 65C88 86 70 98 50 100C30 98 12 86 8 65L0 68L12 44L26 66L17 62C20 74 30 82 44 84V42H26V32H44V24A13 13 0 0 1 50 0ZM50 7A6 6 0 0 0 50 19A6 6 0 0 0 50 7Z")),
    ("trident", "Trident", "Symbols", poly((50, 0), (60, 18), (55, 18), (55, 44), (78, 44), (78, 24), (72, 24), (82, 6), (92, 24), (86, 24), (86, 54), (55, 54), (55, 100), (45, 100), (45, 54), (14, 54), (14, 24), (8, 24), (18, 6), (28, 24), (22, 24), (22, 44), (45, 44), (45, 18), (40, 18))),
    ("sword", "Sword", "Symbols", poly((50, 0), (57, 10), (57, 68), (78, 68), (78, 76), (55, 76), (55, 92), (60, 92), (60, 100), (40, 100), (40, 92), (45, 92), (45, 76), (22, 76), (22, 68), (43, 68), (43, 10))),
    ("axe", "Axe", "Symbols", parse("M44 0H54V14C66 4 82 2 96 4C92 22 92 34 96 52C82 54 66 52 54 40V100H44Z")),
    ("hammer", "Hammer", "Symbols", poly((14, 0), (86, 0), (92, 8), (92, 28), (86, 36), (57, 36), (57, 100), (43, 100), (43, 36), (14, 36), (8, 28), (8, 8))),
    ("gear", "Gear", "Symbols", gear()),
    ("saw", "Saw blade", "Symbols", saw()),
    ("wing", "Wing", "Animals", parse("M0 70C4 34 40 6 100 0C96 14 84 22 72 25C82 27 90 26 94 24C88 40 74 46 60 46C68 49 76 49 80 47C72 62 58 66 46 65C52 69 58 69 62 68C52 82 38 84 26 82C16 86 8 92 4 100C0 90 -1 80 0 70Z")),
    ("feather", "Feather", "Animals", parse("M100 0C66 2 32 20 20 52C16 62 15 72 14 78L0 96L6 100L20 84C28 84 40 83 50 78L42 74C52 74 62 70 70 62L60 60C70 58 80 50 86 40L76 40C88 32 98 16 100 0Z")),
    ("paw", "Paw", "Animals", paw()),
    ("horns", "Horns", "Animals", parse("M0 0C2 30 14 46 36 50C40 40 60 40 64 50C86 46 98 30 100 0C108 40 92 72 66 74C62 90 56 100 50 100C44 100 38 90 34 74C8 72 -8 40 0 0Z")),
    ("wolf", "Wolf head", "Animals", parse("M12 0L34 22C44 18 56 18 66 22L88 0L92 40L100 58L84 66L72 88L58 100H42L28 88L16 66L0 58L8 40ZM24 46L30 56L44 58L40 50ZM76 46L60 50L56 58L70 56ZM42 80L50 88L58 80Z")),
    ("hawk", "Hawk head", "Animals", parse("M0 30C14 8 40 -2 64 2C84 6 98 22 100 44C94 38 86 36 78 38C86 44 88 52 86 60C80 54 72 52 66 54C68 66 60 80 46 86C48 78 46 72 42 68C38 82 24 94 8 100C20 86 24 72 20 58C14 54 6 44 0 30ZM52 24L70 30C68 36 58 36 52 24Z")),
    ("skull", "Skull", "Animals", parse("M50 0C80 0 100 18 100 44C100 60 92 68 84 72V88C84 94 78 100 72 100H28C22 100 16 94 16 88V72C8 68 0 60 0 44C0 18 20 0 50 0ZM28 38C18 38 14 46 16 54C18 62 30 64 36 58C42 52 40 38 28 38ZM72 38C60 38 58 52 64 58C70 64 82 62 84 54C86 46 82 38 72 38ZM50 60L42 74H58ZM36 82V94H41V82ZM48 82V94H53V82ZM60 82V94H65V82Z")),
    ("eye", "Fierce eye", "Animals", parse("M0 20C30 20 66 34 100 64C74 84 38 90 12 66C22 60 24 50 18 42ZM44 46C40 60 48 70 58 68C66 66 68 58 66 54Z")),
]

# ---------------------------------------------------------------- letters

PUNCT = " -.'&!#/"
UPPER = "ABCDEFGHIJKLMNOPQRSTUVWXYZ"
ACCENTS = "ÀÁÂÃÄÅÆÇÈÉÊËÌÍÎÏÑÒÓÔÕÖØÙÚÛÜÝ"


def font_file(name, path, lower=False):
    from fontTools.pens.basePen import BasePen
    from fontTools.ttLib import TTFont
    f = TTFont(font_at(path))
    glyphs, cmap = f.getGlyphSet(), f.getBestCmap()

    class Pen(BasePen):
        def __init__(self, gs):
            super().__init__(gs)
            self.out = []

        def _moveTo(self, p):
            self.out.append(("M", list(p)))

        def _lineTo(self, p):
            self.out.append(("L", list(p)))

        def _curveToOne(self, a, b, c):
            self.out.append(("C", [*a, *b, *c]))

        def _closePath(self):
            self.out.append(("Z", []))

    def outline(ch):
        pen = Pen(glyphs)
        glyphs[cmap[ord(ch)]].draw(pen)
        return pen.out
    _, y0, _, y1 = bounds(outline("H"))
    k = 100 / (y1 - y0)
    out = {}
    for ch in "0123456789" + UPPER + (UPPER.lower() if lower else "") + PUNCT + ACCENTS:
        if ord(ch) not in cmap:
            continue
        out[ch] = f"{round(glyphs[cmap[ord(ch)]].width * k)}|" + fmt(apply((k, 0, 0, -k, 0, 100), outline(ch)), 0)
    return {"name": name, "glyphs": out}


def offset(pts, half, closed):
    """Both sides of a thick line with mitred corners: what makes varsity letters."""
    n = len(pts)

    def side(sign):
        out = []
        for i, (x, y) in enumerate(pts):
            dirs = []
            for a, b in ((i - 1, i), (i, i + 1)):
                if not closed and (a < 0 or b >= n):
                    continue
                (x0, y0), (x1, y1) = pts[a % n], pts[b % n]
                d = math.hypot(x1 - x0, y1 - y0)
                dirs.append(((x1 - x0) / d, (y1 - y0) / d))
            nx = sum(-d[1] for d in dirs)
            ny = sum(d[0] for d in dirs)
            m = math.hypot(nx, ny)
            nx, ny = nx / m, ny / m
            k = half / (nx * -dirs[0][1] + ny * dirs[0][0])
            out.append((x + sign * nx * k, y + sign * ny * k))
        return out
    return side(1), side(-1)


def area(pts):
    return sum(a[0] * b[1] - b[0] * a[1] for a, b in zip(pts, pts[1:] + pts[:1])) / 2


def strokes(c=10):
    """The lines block capitals with cut corners are drawn along, on a grid: x 0 to 60, y 0 to 100."""
    L, R, T, B, M = 10, 50, 10, 90, 50

    def oval(t, b, l=L, r=R):
        return ([(l + c, t), (r - c, t), (r, t + c), (r, b - c), (r - c, b), (l + c, b), (l, b - c), (l, t + c)], True)
    return {
        "0": [oval(T, B)], "O": [oval(T, B)], "Q": [oval(T, B), [(32, 66), (56, 96)]],
        "1": [[(12, 26), (30, 12), (30, 100)], [(8, B), (52, B)]],
        "2": [[(L, 34), (L, T + c), (L + c, T), (R - c, T), (R, T + c), (R, 40), (L, 78), (L, B), (60, B)]],
        "3": [[(L, 32), (L, T + c), (L + c, T), (R - c, T), (R, T + c), (R, M - c), (R - c, M), (24, M)], [(24, M), (R - c, M), (R, M + c), (R, B - c), (R - c, B), (L + c, B), (L, B - c), (L, 68)]],
        "4": [[(40, 100), (40, 6), (9, 66), (60, 66)]],
        "5": [[(56, T), (L, T), (L, 44), (R - c, 44), (R, 44 + c), (R, B - c), (R - c, B), (L + c, B), (L, B - c), (L, 70)]],
        "6": [oval(46, B), [(L, 60), (L, T + c), (L + c, T), (R - c, T), (R, T + c), (R, 30)]],
        "7": [[(0, T), (R, T), (R, 26), (26, 66), (26, 100)]],
        "8": [oval(T, M), oval(M, B)],
        "9": [oval(T, 54), [(R, 40), (R, B - c), (R - c, B), (L + c, B), (L, B - c), (L, 70)]],
        "A": [[(L, 100), (L, 30), (30, 9), (50, 30), (50, 100)], [(L, 64), (R, 64)]],
        "B": [([(L, T), (R - c, T), (R, T + c), (R, M - c), (R - c, M), (L, M)], True), ([(L, M), (R - c, M), (R, M + c), (R, B - c), (R - c, B), (L, B)], True)],
        "C": [[(R, 34), (R, T + c), (R - c, T), (L + c, T), (L, T + c), (L, B - c), (L + c, B), (R - c, B), (R, B - c), (R, 66)]],
        "D": [([(L, T), (R - c, T), (R, T + c), (R, B - c), (R - c, B), (L, B)], True)],
        "E": [[(56, T), (L, T), (L, B), (56, B)], [(L, M), (46, M)]],
        "F": [[(56, T), (L, T), (L, 100)], [(L, M), (46, M)]],
        "G": [[(R, 32), (R, T + c), (R - c, T), (L + c, T), (L, T + c), (L, B - c), (L + c, B), (R - c, B), (R, B - c), (R, 56), (30, 56)]],
        "H": [[(L, 0), (L, 100)], [(R, 0), (R, 100)], [(L, M), (R, M)]],
        "I": [[(20, 0), (20, 100)], [(2, T), (38, T)], [(2, B), (38, B)]],
        "J": [[(R, 0), (R, B - c), (R - c, B), (L + c, B), (L, B - c), (L, 66)]],
        "K": [[(L, 0), (L, 100)], [(52, 1), (18, 50), (52, 99)]],
        "L": [[(L, 0), (L, B), (56, B)]],
        "M": [[(L, 100), (L, 8), (36, 52), (62, 8), (62, 100)]],
        "N": [[(L, 0), (L, 100)], [(R, 0), (R, 100)], [(9, 8), (51, 92)]],
        "P": [([(L, T), (R - c, T), (R, T + c), (R, 48), (R - c, 58), (L, 58)], True), [(L, 40), (L, 100)]],
        "R": [([(L, T), (R - c, T), (R, T + c), (R, 44), (R - c, 54), (L, 54)], True), [(L, 40), (L, 100)], [(30, 50), (50, 100)]],
        "S": [[(R, 32), (R, T + c), (R - c, T), (L + c, T), (L, T + c), (L, M - c), (L + c, M), (R - c, M), (R, M + c), (R, B - c), (R - c, B), (L + c, B), (L, B - c), (L, 68)]],
        "T": [[(30, 0), (30, 100)], [(0, T), (60, T)]],
        "U": [[(L, 0), (L, B - c), (L + c, B), (R - c, B), (R, B - c), (R, 0)]],
        "V": [[(9, 0), (30, 82), (51, 0)]], "W": [[(9, 0), (20, 84), (38, 30), (56, 84), (67, 0)]],
        "X": [[(9, 0), (51, 100)], [(51, 0), (9, 100)]], "Y": [[(9, 0), (30, 48), (51, 0)], [(30, 44), (30, 100)]],
        "Z": [[(2, T), (48, T), (12, B), (58, B)]],
        "-": [[(4, M), (36, M)]], ".": [[(12, 80), (12, 100)]], "'": [[(12, 0), (12, 30)]], "&": [[(12, 30), (48, 100)], [(48, 60), (12, 100)], oval(T, 44, 14, 40)],
        "!": [[(12, 0), (12, 64)], [(12, 80), (12, 100)]], "#": [[(20, 0), (14, 100)], [(46, 0), (40, 100)], [(0, 32), (60, 32)], [(0, 68), (60, 68)]], "/": [[(46, 0), (8, 100)]],
    }


def varsity():
    """Block capitals, 20 thick."""
    W = 10
    out = {" ": "34|"}
    for ch, lines in strokes().items():
        path = []
        for line in lines:
            pts, closed = line if isinstance(line, tuple) else (line, False)
            a, b = offset(pts, W, closed)
            if closed:
                big, small = (a, b) if abs(area(a)) > abs(area(b)) else (b, a)
                path += poly(*(big if area(big) > 0 else rev(big))) + poly(*(small if area(small) < 0 else rev(small)))
            else:
                ring = a + rev(b)
                path += poly(*(ring if area(ring) > 0 else rev(ring)))
        x0, y0, x1, y1 = bounds(path)
        # mitres on slanted letters run past the line: trim by squashing back to the cap height
        if y0 < -0.5 or y1 > 100.5:
            t, b = max(y0, 0) if y0 > 0 else 0, min(y1, 100)
            path = apply((1, 0, 0, (b - t) / (y1 - y0), 0, t - y0 * (b - t) / (y1 - y0)), path)
        out[ch] = f"{round(x1 - x0 + 10)}|" + fmt(apply((1, 0, 0, 1, -x0 + 5, 0), path))
    return {"name": "Varsity", "glyphs": out}


# ---------------------------------------------------------------- the web app's marks

def matrix(text):
    m = (1, 0, 0, 1, 0, 0)
    for name, args in re.findall(r"(\w+)\(([^)]*)\)", text or ""):
        v = [float(a) for a in re.split(r"[ ,]+", args.strip())]
        if name == "translate":
            n = (1, 0, 0, 1, v[0], v[1] if len(v) > 1 else 0)
        elif name == "scale":
            n = (v[0], 0, 0, v[1] if len(v) > 1 else v[0], 0, 0)
        elif name == "rotate":
            t = math.radians(v[0])
            n = (math.cos(t), math.sin(t), -math.sin(t), math.cos(t), 0, 0)
            if len(v) == 3:
                n = compose(compose((1, 0, 0, 1, v[1], v[2]), n), (1, 0, 0, 1, -v[1], -v[2]))
        elif name == "skewX":
            n = (1, 0, math.tan(math.radians(v[0])), 1, 0, 0)
        else:
            raise ValueError(name)
        m = compose(m, n)
    return m


def at(path, f):
    """The point and direction (radians) f of the way along a path (flattened)."""
    pts = flatten(path)
    seg = [math.dist(a, b) for a, b in zip(pts, pts[1:])]
    d = f * sum(seg)
    for (a, b), s in zip(zip(pts, pts[1:]), seg):
        if d <= s and s > 0:
            return a[0] + (b[0] - a[0]) * d / s, a[1] + (b[1] - a[1]) * d / s, math.atan2(b[1] - a[1], b[0] - a[0])
        d -= s
    return (*pts[-1], math.atan2(pts[-1][1] - pts[-2][1], pts[-1][0] - pts[-2][0]))


def flatten(path, n=40):
    pts = []
    for c, v in path:
        if c == "C":
            x0, y0 = pts[-1]
            for i in range(1, n + 1):
                t = i / n
                u = 1 - t
                pts.append((u ** 3 * x0 + 3 * u * u * t * v[0] + 3 * u * t * t * v[2] + t ** 3 * v[4], u ** 3 * y0 + 3 * u * u * t * v[1] + 3 * u * t * t * v[3] + t ** 3 * v[5]))
        elif v:
            pts.append((v[0], v[1]))
        else:
            pts.append(pts[0])
    return pts


def dashes(path, pattern):
    total = sum(math.dist(a, b) for a, b in zip(flatten(path), flatten(path)[1:]))
    out, d, k = [], 0.0, 0
    while d < total:
        e = min(total, d + pattern[k % len(pattern)])
        if k % 2 == 0:
            pts = [at(path, (d + (e - d) * i / 4) / total)[:2] for i in range(5)]
            out += [("M" if i == 0 else "L", list(p)) for i, p in enumerate(pts)]
        d, k = e, k + 1
    return out


def marks(logos, fonts):
    ns = "{http://www.w3.org/2000/svg}"
    family = {"Oswald": "oswald", "'Alfa": "slab", "Yellowtail": "script", "Cinzel": "roman"}
    out = {}
    for abbr, logo in logos.items():
        root = ET.fromstring(logo["svg"].replace("<svg ", '<svg xmlns="http://www.w3.org/2000/svg" ', 1))
        parts, ids = [], {}

        def colour(c):
            c = (c or "#000000").lower()
            return {"#000001": "p", "#000002": "s"}.get(c, c)

        def emit(path, e, m, opacity):
            path = apply(m, path)
            scale = math.sqrt(abs(m[0] * m[3] - m[1] * m[2]))
            fill, line = e.get("fill"), e.get("stroke")
            w = float(e.get("stroke-width", 1)) * scale if line and line != "none" else 0
            o = opacity * float(e.get("opacity", 1))
            if w and e.get("stroke-dasharray"):
                path = dashes(path, [float(v) * scale for v in re.split(r"[ ,]+", e.get("stroke-dasharray"))])
            item = {"d": fmt(path, 2)}
            if o < 1:
                item["o"] = round(o, 3)
            filled = fill != "none"
            behind = e.get("paint-order") == "stroke"
            cap = {} if e.get("stroke-linecap") == "round" or not w else {"cap": 1}
            if filled:
                item["f"] = colour(fill)
            if w and (behind or not filled):
                item.update({"l": colour(line), "w": round(w, 2)}, **cap)
            parts.append(item)
            if w and filled and not behind:
                top = {"d": item["d"], "l": colour(line), "w": round(w, 2), **cap}
                if o < 1:
                    top["o"] = round(o, 3)
                parts.append(top)

        def text(e, m, opacity, run, line=None):
            f = fonts[family[e.get("font-family").split(",")[0].split()[0]]]["glyphs"]
            size, ls = float(e.get("font-size")), float(e.get("letter-spacing", 0))
            k = size * CAP[family[e.get("font-family").split(",")[0].split()[0]]] / 100
            chars = [(float(g.split("|")[0]), g.split("|")[1]) for g in (f.get(ch) or f[unicodedata.normalize("NFD", ch)[0]] for ch in run)]
            adv = [g[0] * k + ls for g in chars]
            width = sum(adv)
            if line is None:
                sx = float(e.get("textLength")) / width if e.get("textLength") else 1
                a = {"middle": -width * sx / 2, "end": -width * sx, "start": 0, None: 0}[e.get("text-anchor")]
                x, y = float(e.get("x", 0)) + a, float(e.get("y", 0))
                path = []
                for g, w in zip(chars, adv):
                    path += apply((k * sx, 0, 0, k, x, y - 100 * k), parse(g[1]))
                    x += w * sx
                t = e.get("transform")
                if t:  # the skewed ones turn about their own middle (transform-box: fill-box)
                    x0, y0, x1, y1 = bounds(path)
                    c = ((x0 + x1) / 2, (y0 + y1) / 2)
                    path = apply(compose(compose((1, 0, 0, 1, *c), matrix(t)), (1, 0, 0, 1, -c[0], -c[1])), path)
            else:
                total = sum(math.dist(a, b) for a, b in zip(flatten(line), flatten(line)[1:]))
                s, path = total / 2 - width / 2, []
                for g, w in zip(chars, adv):
                    x, y, t = at(line, (s + w / 2) / total)
                    turn = compose((1, 0, 0, 1, x, y), (math.cos(t), math.sin(t), -math.sin(t), math.cos(t), 0, 0))
                    path += apply(compose(turn, (k, 0, 0, k, -w / 2, -100 * k)), parse(g[1]))
                    s += w
            emit(path, e, m, opacity)

        def walk(e, m, opacity):
            tag = e.tag.replace(ns, "")
            if tag in ("defs", "title"):
                return
            if tag == "text":
                tp = e.find(ns + "textPath")
                if tp is not None:
                    text(e, m, opacity, tp.text, ids[tp.get("href")[1:]])
                else:
                    text(e, m, opacity, e.text)
                return
            m = compose(m, matrix(e.get("transform")))
            if tag in ("svg", "g"):
                for ch in e:
                    walk(ch, m, opacity * (float(e.get("opacity", 1)) if tag == "g" else 1))
            elif tag == "path":
                if e.get("id"):
                    ids[e.get("id")] = parse(e.get("d"))
                    return
                emit(parse(e.get("d")), e, m, opacity)
            elif tag == "circle":
                emit(circle(float(e.get("cx")), float(e.get("cy")), float(e.get("r"))), e, m, opacity)
            elif tag == "rect":
                x, y, w, h, r = (float(e.get(k, 0)) for k in ("x", "y", "width", "height", "rx"))
                emit(parse(f"M{x + r} {y}H{x + w - r}A{r} {r} 0 0 1 {x + w} {y + r}V{y + h - r}A{r} {r} 0 0 1 {x + w - r} {y + h}H{x + r}A{r} {r} 0 0 1 {x} {y + h - r}V{y + r}A{r} {r} 0 0 1 {x + r} {y}Z"), e, m, opacity)
            else:
                raise ValueError(tag)
        walk(root, (1, 0, 0, 1, 0, 0), 1)
        out[abbr] = {"name": logo["name"], "parts": parts}
    return out


CAP = {}


def caps():
    """How tall a capital is in each font, as a share of its size."""
    from fontTools.ttLib import TTFont
    for key, path in FILES.items():
        f = TTFont(font_at(path))
        gs = f.getGlyphSet()
        from fontTools.pens.boundsPen import BoundsPen
        p = BoundsPen(gs)
        gs[f.getBestCmap()[ord("H")]].draw(p)
        CAP[key] = (p.bounds[3] - p.bounds[1]) / f["head"].unitsPerEm


FILES = {"oswald": "oswald/files/oswald-latin-700-normal.woff", "slab": "alfa-slab-one/files/alfa-slab-one-latin-400-normal.woff",
         "roman": "cinzel/files/cinzel-latin-700-normal.woff", "script": "yellowtail/files/yellowtail-latin-400-normal.woff",
         "light": "oswald/files/oswald-latin-400-normal.woff", "empire": "cinzel/files/cinzel-latin-900-normal.woff",
         "sans": "DejaVuSans-Bold.ttf", "serif": "DejaVuSerif-Bold.ttf"}
FONTS = os.path.join(ROOT, "match", "art", "fonts")


def font_at(path):
    """A font from the web app's packages, or one kept beside this script."""
    own = os.path.join(FONTS, path)
    return own if os.path.exists(own) else os.path.join(ROOT, "node_modules/@fontsource", path)


# ---------------------------------------------------------------- patterns: one tile each, in centimetres


def camo():
    import random
    rng = random.Random(12)
    out = []
    for _ in range(9):
        cx, cy, n = rng.uniform(0, 24), rng.uniform(0, 24), 9
        r = [rng.uniform(1.8, 4.6) for _ in range(n)]
        pts = [(cx + 1.5 * r[i] * math.cos(2 * math.pi * i / n), cy + r[i] * math.sin(2 * math.pi * i / n)) for i in range(n)]
        mid = [((a[0] + b[0]) / 2, (a[1] + b[1]) / 2) for a, b in zip(pts, pts[1:] + pts[:1])]
        blob = [("M", list(mid[-1]))]
        for i in range(n):
            (x0, y0), q, e = mid[i - 1], pts[i], mid[i]
            blob.append(("C", [x0 + (q[0] - x0) * 2 / 3, y0 + (q[1] - y0) * 2 / 3, e[0] + (q[0] - e[0]) * 2 / 3, e[1] + (q[1] - e[1]) * 2 / 3, *e]))
        blob.append(("Z", []))
        for dx in (-24, 0, 24):
            for dy in (-24, 0, 24):
                x0, y0, x1, y1 = bounds(apply((1, 0, 0, 1, dx, dy), blob))
                if x1 > 0 and x0 < 24 and y1 > 0 and y0 < 24:
                    out += apply((1, 0, 0, 1, dx, dy), blob)
    return out


def small(path, k, x=0, y=0):
    return apply((k, 0, 0, k, x, y), path)


S = {k: p for k, _, _, p in SHAPES}
PATTERNS = {
    "pinstripe": ("Pinstripes", 5, 5, poly((2.1, 0), (2.9, 0), (2.9, 5), (2.1, 5))),
    "stripes": ("Wide stripes", 8, 8, poly((0, 0), (4, 0), (4, 8), (0, 8))),
    "checks": ("Checkerboard", 8, 8, poly((0, 0), (4, 0), (4, 4), (0, 4)) + poly((4, 4), (8, 4), (8, 8), (4, 8))),
    "argyle": ("Diamonds", 7, 11, poly((3.5, 0), (7, 5.5), (3.5, 11), (0, 5.5))),
    "lattice": ("Lattice", 8, 8, poly((4, 0), (4.7, 0), (8, 3.3), (8, 4), (8, 4.7), (4.7, 8), (4, 8), (3.3, 8), (0, 4.7), (0, 3.3), (3.3, 0)) + poly((4, 0.9), (0.9, 4), (4, 7.1), (7.1, 4))),
    "zigzag": ("Zigzag", 8, 7, poly((0, 0), (4, 3.5), (8, 0), (8, 3), (4, 6.5), (0, 3))),
    "honeycomb": ("Honeycomb", 6, 10.392, poly((3, 0.25), (5.75, 1.86), (5.75, 5.07), (3, 6.68), (0.25, 5.07), (0.25, 1.86)) + poly((0, 5.45), (2.75, 7.05), (2.75, 10.26), (0, 11.87)) + poly((6, 5.45), (3.25, 7.05), (3.25, 10.26), (6, 11.87))
                  + poly((0, -4.94), (2.75, -3.34), (2.75, -0.13), (0, 1.48)) + poly((6, -4.94), (3.25, -3.34), (3.25, -0.13), (6, 1.48))),
    "dots": ("Dots", 5, 5, circle(1.25, 1.25, 0.9) + circle(3.75, 3.75, 0.9)),
    "plaid": ("Plaid", 14, 14, poly((0, 0), (5, 0), (5, 14), (0, 14)) + poly((5, 0), (14, 0), (14, 5), (5, 5)) + poly((8.8, 5), (9.8, 5), (9.8, 14), (8.8, 14)) + poly((5, 8.8), (8.8, 8.8), (8.8, 9.8), (5, 9.8)) + poly((9.8, 8.8), (14, 8.8), (14, 9.8), (9.8, 9.8))),
    "bricks": ("Bricks", 10, 8, poly((0.2, 0.2), (9.8, 0.2), (9.8, 3.8), (0.2, 3.8)) + poly((0, 4.2), (4.8, 4.2), (4.8, 7.8), (0, 7.8)) + poly((5.2, 4.2), (10, 4.2), (10, 7.8), (5.2, 7.8))),
    "scales": ("Scales", 8, 8, parse("M0 0A4 4 0 0 0 8 0L7.2 0A3.2 3.2 0 0 1 0.8 0ZM-4 4A4 4 0 0 0 4 4L3.2 4A3.2 3.2 0 0 1 -3.2 4ZM4 4A4 4 0 0 0 12 4L11.2 4A3.2 3.2 0 0 1 4.8 4Z")),
    "waves": ("Waves", 12, 7, parse("M0 2C3 -0.6 3 -0.6 6 2C9 4.6 9 4.6 12 2V4.4C9 7 9 7 6 4.4C3 1.8 3 1.8 0 4.4Z")),
    "camo": ("Camouflage", 24, 24, camo()),
    "shards": ("Ice shards", 16, 16, poly((0, 0), (7, 0), (4, 6)) + poly((9, 0), (16, 3), (12, 9), (7, 5)) + poly((0, 5), (5, 9), (2, 16), (0, 14)) + poly((7, 8), (13, 12), (8, 16), (5, 13)) + poly((14, 9), (16, 7), (16, 14), (13, 15))),
    "stars": ("Stars", 12, 12, small(S["star"], 0.045, 0.75, 0.75) + small(S["star"], 0.045, 6.75, 6.75)),
    "bolts": ("Bolts", 9, 12, small(S["bolt"], 0.05, 0, 0.5) + small(S["bolt"], 0.05, 4.5, 6.5)),
    "flakes": ("Snowflakes", 16, 16, small(S["snowflake"], 0.065, 0.75, 0.75) + small(S["snowflake"], 0.05, 9.5, 9)),
    "carbon": ("Carbon weave", 4, 4, poly((0, 0), (1.8, 0), (1.8, 1.9), (0, 1.9)) + poly((2, 2), (3.8, 2), (3.8, 3.9), (2, 3.9))),
}

# ---------------------------------------------------------------- jersey yokes: over the body (138 x 80) and each sleeve (60 x 62), cm

FB = (34.5, 103.5)  # the middle of the back and of the front


def across(top, low, sides):
    """A band over the shoulders whose lower edge sits at `sides` under the arms and at `low` in the middle of the front and back."""
    pts = [(0, top), (138, top), (138, sides)]
    for c in rev(FB):
        pts += [(c, low)] + ([(69, sides)] if c == FB[1] else [])
    return poly(*(pts + [(0, sides)]))


YOKES = {
    "shoulders": ("Shoulders", poly((0, 0), (138, 0), (138, 17), (0, 17)), poly((0, 0), (60, 0), (60, 13), (0, 13))),
    "deep": ("Deep yoke", poly((0, 0), (138, 0), (138, 25), (0, 25)), poly((0, 0), (60, 0), (60, 20), (0, 20))),
    "point": ("Pointed yoke", across(0, 31, 13), poly((0, 0), (60, 0), (60, 8), (0, 8))),
    "wings": ("Winged yoke", across(0, 11, 27), poly((0, 0), (60, 0), (60, 14), (30, 26), (0, 14))),
    "western": ("Scalloped yoke", parse("M0 0H138V18C126 18 112 22 103.5 30C95 22 81 18 69 18C57 18 43 22 34.5 30C26 22 12 18 0 18Z"), poly((0, 0), (60, 0), (60, 12), (0, 12))),
    "sleeves": ("Shoulders to cuffs", poly((0, 0), (138, 0), (138, 14), (0, 14)), poly((0, 0), (60, 0), (60, 62), (0, 62))),
    "sides": ("Side panels", poly((0, 20), (9, 20), (13, 80), (0, 80)) + poly((129, 20), (138, 20), (138, 80), (125, 80)) + poly((60, 20), (78, 20), (82, 80), (56, 80)), ""),
    "split": ("Split", poly((34.5, 0), (103.5, 0), (103.5, 80), (34.5, 80)), ""),
}


# ---------------------------------------------------------------- goalie gear: layers over the pad (78 x 72, face 25 to 53), the blocker (49 x 38, face 14 to 35) and the trapper (40 x 40)

def lay(shape, x, y, w, h, c, r=0, **more):
    return {"shape": shape, "x": x, "y": y, "w": w, "h": h, "c": c, **({"r": r} if r else {}), **more}


PADS = {
    "plain": ("Plain", [], [], []),
    "classic": ("Classic rolls", [lay("square", 39, y, 40, 4, "a") for y in (12, 24, 36)] + [lay("square", 39, 58, 40, 9, "b")], [lay("square", 24.5, 19, 22, 14, "a")], [lay("ring", 20, 20, 34, 34, "a")]),
    "bars": ("Side bars", [lay("square", 29, 36, 8, 72, "a"), lay("square", 34.5, 36, 2, 72, "b")], [lay("square", 17, 19, 7, 38, "a"), lay("square", 21.8, 19, 1.8, 38, "b")], [lay("half", 20, 10, 40, 20, "a")]),
    "chevron": ("Chevrons", [lay("chevron", 39, 20, 30, 16, "a"), lay("chevron", 39, 33, 30, 12, "b"), lay("chevron", 39, 52, 30, 16, "a")], [lay("chevron", 24.5, 19, 22, 14, "a")], [lay("chevron", 20, 22, 30, 18, "a")]),
    "speed": ("Speed", [lay("swoosh", 39, 24, 30, 44, "a"), lay("swoosh", 41, 52, 26, 30, "b")], [lay("swoosh", 24.5, 18, 22, 30, "a")], [lay("swoosh", 20, 20, 32, 28, "a")]),
    "split": ("Two-tone", [lay("wedge", 39, 36, 30, 72, "a"), lay("slant", 39, 36, 14, 80, "b", 20)], [lay("wedge", 24.5, 19, 22, 38, "a")], [lay("wedge", 20, 20, 40, 40, "a")]),
    "bolts": ("Bolts", [lay("bolt", 39, 34, 24, 56, "a"), lay("square", 39, 67, 40, 8, "b")], [lay("bolt", 24.5, 19, 16, 30, "a")], [lay("bolt", 20, 20, 20, 30, "a")]),
}

# ---------------------------------------------------------------- colour schemes and ready-made kits

SCHEMES = [
    ("Red, white and blue", "#c8102e #0b2a5b #ffffff #101820"), ("Navy and gold", "#10254a #ffb81c #ffffff #0a1428"), ("Forest", "#0b4f3a #c69214 #f4f1e6 #0b1f18"), ("Black and gold", "#111111 #ffb81c #ffffff #4b4f54"),
    ("Teal", "#006d75 #ea7200 #ffffff #101820"), ("Royal and orange", "#00468b #f47d30 #ffffff #0c1c33"), ("Crimson and cream", "#7a0019 #f2e6c9 #c5a05a #1c0a0e"), ("Purple", "#3c1a78 #a2aaad #ffffff #111111"),
    ("Ice", "#a5d8f0 #0b2545 #ffffff #13315c"), ("Sunset", "#ff5a36 #ffc145 #2b1055 #ffffff"), ("Neon", "#101014 #39ff88 #ff2e93 #ffffff"), ("Copper", "#5b2c16 #d98e4a #f6ead7 #1b120d"),
    ("Storm", "#263645 #8fd6e1 #ffffff #0d141b"), ("Heritage", "#7c2529 #cba052 #e9dfc7 #22313f"), ("Silver and black", "#0b0b0c #a5acaf #ffffff #5b6770"), ("Kelly", "#007a3d #ffffff #111111 #ffd100"),
]


def stripes(on, *rows):
    return [{"on": on, "at": a, "size": s, "fill": {"kind": "solid", "a": c}} for a, s, c in rows]


def solid(c):
    return {"kind": "solid", "a": c}


def kit(base, one, two, name, *, yoke=None, body=(), sleeves=(), socks=None, pants=None, crest="logo", number=None, font="varsity", dark=True, pattern=None, sleeve_base=None):
    """base, one, two: palette slots of the cloth, the main accent and the second."""
    j = {
        "base": solid(base), "collar": one, "stripes": stripes("body", *body) + stripes("sleeves", *sleeves), "crest": {"art": crest, "size": 29, "y": 34, **({"line": {"color": "2", "width": 0.8}} if dark else {})},
        "shoulders": {"art": "none", "size": 9}, "number": {"font": font, "fill": solid(number or two), "line": {"color": one if (number or two) != one else base, "width": 1.4}, "size": 27, "sleeves": True},
        "name": {"font": "oswald", "fill": number or two, "size": 6.5},
    }
    if yoke:
        j["yoke"] = {"style": yoke[0], "fill": solid(yoke[1])}
    if sleeve_base:
        j["sleeves"] = solid(sleeve_base)
    if pattern:
        j["pattern"] = pattern
    return {
        "name": name, "jersey": j, "socks": {"base": solid(base), "stripes": stripes("body", *(socks if socks is not None else sleeves))},
        "pants": {"base": solid(pants or one)}, "gloves": {"base": pants or one, "cuff": base if base != "2" else one, "rolls": pants or one}, "helmet": base if dark else "2", "skates": "3", "holders": "2", "stick": {"shaft": "3", "tape": "2"},
        "goalie": {"style": "classic", "base": "2", "one": base if dark else one, "two": one if dark else two, "cage": "#c4c9cf", "mask": {"base": solid(base if dark else one), "chin": one if dark else two, "art": "logo"}},
    }


# Palette: 0 the team's first colour, 1 its second, 2 white, 3 near black.
HOOPS = ((18, 7, "2"), (18, 3.4, "1"))
THREE = ((6, 3, "1"), (12, 4, "2"), (18, 3, "1"))
KITS = {
    "classic": ("Classic", kit("0", "1", "2", "Home", body=HOOPS, sleeves=((34, 9, "2"), (34, 4.4, "1")), socks=((55, 11, "2"), (55, 5, "1"))),
                kit("2", "0", "1", "Away", dark=False, number="0", body=((18, 7, "0"), (18, 3.4, "1")), sleeves=((34, 9, "0"), (34, 4.4, "1")), socks=((55, 11, "0"), (55, 5, "1")), pants="1"),
                kit("1", "0", "2", "Third", body=((18, 7, "0"),), sleeves=((34, 9, "0"),))),
    "shoulders": ("Yoke and bands", kit("0", "1", "2", "Home", yoke=("shoulders", "1"), body=THREE, sleeves=((10, 3, "1"), (17, 4, "2"), (24, 3, "1"))),
                  kit("2", "0", "1", "Away", dark=False, number="0", yoke=("shoulders", "0"), body=((6, 3, "1"), (12, 4, "0"), (18, 3, "1")), sleeves=((10, 3, "1"), (17, 4, "0"), (24, 3, "1")), pants="0"),
                  kit("3", "0", "2", "Third", yoke=("point", "0"), body=((8, 4, "1"),), sleeves=((14, 5, "1"),))),
    "barber": ("Barber pole", kit("0", "1", "2", "Home", body=((8, 6, "2"), (22, 6, "1"), (36, 6, "2")), sleeves=((14, 6, "2"), (28, 6, "1"), (42, 6, "2")), socks=((30, 6, "2"), (50, 6, "1"), (70, 6, "2"))),
               kit("2", "0", "1", "Away", dark=False, number="0", body=((8, 6, "0"), (22, 6, "1")), sleeves=((14, 6, "0"), (28, 6, "1")), pants="0"),
               kit("1", "0", "2", "Third", yoke=("deep", "0"), body=((6, 5, "2"),), sleeves=((12, 5, "2"),))),
    "modern": ("Modern", kit("0", "1", "2", "Home", font="speed", yoke=("wings", "1"), body=((3, 5, "1"),), sleeves=((5, 8, "1"), (13, 1.5, "2")), socks=((50, 6, "1"),)),
               kit("2", "0", "1", "Away", dark=False, number="0", font="speed", yoke=("wings", "0"), body=((3, 5, "0"),), sleeves=((5, 8, "0"), (13, 1.5, "1")), pants="0"),
               kit("3", "0", "2", "Third", font="speed", pattern={"id": "shards", "on": "body", "size": 1.4, "angle": 0, "fill": {"kind": "linear", "a": "0", "b": "0", "angle": 90, "aOpacity": 0, "bOpacity": 0.7}}, sleeves=((6, 8, "0"),))),
    "chest": ("Chest band", kit("0", "1", "2", "Home", body=((55, 25, "1"), (71, 2, "2"), (39, 2, "2"), (5, 5, "1")), sleeves=((40, 12, "1"), (51, 2, "2"), (29, 2, "2"))),
              kit("2", "0", "1", "Away", dark=False, number="0", body=((55, 25, "0"), (71, 2, "1"), (39, 2, "1"), (5, 5, "0")), sleeves=((40, 12, "0"), (51, 2, "1"), (29, 2, "1")), pants="0"),
              kit("1", "0", "2", "Third", body=((6, 5, "0"),), sleeves=((12, 6, "0"),))),
    "clean": ("Clean", kit("0", "1", "2", "Home", font="oswald", body=((4, 7, "1"),), sleeves=((7, 9, "1"),), socks=((50, 9, "1"),)),
              kit("2", "0", "1", "Away", dark=False, number="0", font="oswald", body=((4, 7, "0"),), sleeves=((7, 9, "0"),), pants="0"),
              kit("1", "0", "2", "Third", font="oswald", sleeve_base="0")),
}


def main():
    caps()
    fonts = {"varsity": varsity(), "oswald": font_file("Condensed", FILES["oswald"]), "speed": {"name": "Speed", "of": "oswald", "slant": 0.21}, "block-speed": {"name": "Varsity speed", "of": "varsity", "slant": 0.21}, "slab": font_file("Slab", FILES["slab"]),
             "roman": font_file("Roman", FILES["roman"]), "script": font_file("Script", FILES["script"], lower=True),
             "slab-speed": {"name": "Slab speed", "of": "slab", "slant": 0.21}, "light": font_file("Condensed light", FILES["light"]), "empire": font_file("Empire", FILES["empire"]),
             "sans": font_file("Sans", FILES["sans"]), "sans-speed": {"name": "Sans speed", "of": "sans", "slant": 0.21}, "serif": font_file("Serif", FILES["serif"]),
             **all_fonts(strokes, offset, fmt, poly), "wide-speed": {"name": "Wide speed", "of": "wide", "slant": 0.21}, "tall-speed": {"name": "Tall speed", "of": "tall", "slant": 0.21}}
    more = make(parse, circle, polar, poly, bar, compose, apply, flatten, stick_())
    order = ["Basic", "Stars", "Marks", "Shields", "Hockey", "Symbols", "Animals"]
    shapes = {}
    for key, name, group, path in sorted(SHAPES + more, key=lambda s: order.index(s[2])):
        assert key not in shapes, key
        path, ratio = fit(path)
        shapes[key] = {"name": name, "group": group, "ratio": round(ratio, 3), "d": fmt(path)}
    parts = {
        "version": 1, "shapes": shapes, "marks": marks(json.load(open(sys.argv[1], encoding="utf-8")), fonts), "fonts": fonts,
        "patterns": {k: {"name": n, "w": w, "h": h, "d": fmt(p, 2)} for k, (n, w, h, p) in PATTERNS.items()},
        "yokes": {k: {"name": n, "body": fmt(b), "sleeve": fmt(s) if s else ""} for k, (n, b, s) in YOKES.items()},
        "pads": {k: {"name": n, "pad": p, "blocker": b, "trapper": t} for k, (n, p, b, t) in PADS.items()},
        "schemes": [{"name": n, "colors": c.split()} for n, c in SCHEMES],
        "kits": {k: {"name": n, "home": h, "away": a, "third": t} for k, (n, h, a, t) in KITS.items()},
    }
    text = json.dumps(parts, ensure_ascii=False, separators=(",", ":")) + "\n"
    for path in OUT:
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "w", encoding="utf-8", newline="\n") as f:
            f.write(text)
    print(f"{len(text) // 1024} KB:", {k: len(v) for k, v in parts.items() if hasattr(v, "__len__")})


main()
