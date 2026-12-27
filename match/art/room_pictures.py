"""
The pictures build_room.py hangs in the dressing room and rubs into its cloth: the game's knit, nylon and folds as heights
(the same patterns as Feel.cs), the lettering round the ceiling, the plaques, the carpet's wear.

    python match/art/room_pictures.py <work dir>
"""
import os
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFont

OUT = sys.argv[1]
HERE = os.path.dirname(os.path.abspath(__file__))
FONT = os.path.join(HERE, "../unity/Assets/Match/Resources/UI/Oswald-Bold.ttf")
os.makedirs(OUT, exist_ok=True)
face = lambda size: ImageFont.truetype(FONT, size)
rng = np.random.default_rng(4)


# ---------------------------------------------------------------- cloth, as Feel.cs draws it

def chance(x, y, s):
    m = 0xffffffff
    h = (x.astype(np.int64) * 374761393 + y.astype(np.int64) * 668265263 + s * 1274126177) & m
    h = ((h ^ (h >> 13)) * 1274126177) & m
    return ((h ^ (h >> 16)) & 0xffffff) / 0xffffff


def noise(x, y, across, up, s):
    x, y = x * across, y * up
    i, j = np.floor(x).astype(int), np.floor(y).astype(int)
    u, v = x - i, y - j

    def lean(a, b, dx, dy):
        t = chance(a % across, b % up, s) * 2 * np.pi
        return np.cos(t) * dx + np.sin(t) * dy

    ease = lambda t: t * t * t * (t * (t * 6 - 15) + 10)
    mix = lambda a, b, t: a + (b - a) * t
    su, sv = ease(u), ease(v)
    return 1.5 * mix(mix(lean(i, j, u, v), lean(i + 1, j, u - 1, v), su), mix(lean(i, j + 1, u, v - 1), lean(i + 1, j + 1, u - 1, v - 1), su), sv)


def knit(x, y):
    row = np.floor(y * 4)
    u, v = (x * 4 + np.where(row % 2 == 0, 0, .5)) % 1 - .5, y * 4 % 1 - .5
    return .35 + .18 * np.cos(x * 32 * np.pi) * np.cos(y * 16 * np.pi) - 1.3 * np.exp(-(u * u * 1.2 + v * v) * 26)


def nylon(x, y):
    over = (np.floor(x * 8) + np.floor(y * 8)) % 2 == 0
    u, v = x * 8 % 1 * np.pi, y * 8 % 1 * np.pi
    return np.where(over, np.sin(u) * (.6 + .4 * np.sin(v)), np.sin(v) * (.6 + .4 * np.sin(u))) * 1.4 - .8


def folds(x, y):
    crease = lambda n: 1 - np.sqrt(n * n * 5 + .02)
    bx = x + .10 * noise(x, y, 2, 2, 21) + .03 * noise(x, y, 5, 5, 22)
    by = y + .10 * noise(x, y, 2, 2, 23)
    return .62 * crease(noise(bx, by, 5, 2, 31)) + .34 * crease(noise(bx, by, 9, 4, 32)) + .16 * noise(bx, by, 13, 9, 33) - .35


for name, draw, size in (("knit", knit, 512), ("nylon", nylon, 512), ("folds", folds, 1024)):
    a = (np.arange(size) + .5) / size
    h = draw(*np.meshgrid(a, a))
    # (build_room.py knows how deep each one was: CLOTH there.)
    print(name, float(h.max() - h.min()))
    Image.fromarray(((h - h.min()) / (h.max() - h.min()) * 65535).astype("uint16")[::-1]).save(f"{OUT}/feel-{name}.png")

# ---------------------------------------------------------------- the carpet's wear: what a colour is multiplied by, a half being none

W, H = 2000, 2700


def blot(k, s):
    small = Image.fromarray(rng.normal(128, s, (H // k, W // k)).clip(0, 255).astype("uint8"))
    return np.asarray(small.resize((W, H), Image.BICUBIC), float) / 128 - 1


wear = 1 + .07 * rng.normal(0, 1, (H, W)) + .10 * blot(13, 45) + .10 * blot(55, 45)
Image.fromarray((wear * 127.5).clip(0, 255).astype("uint8")).save(f"{OUT}/carpet.png")

# ---------------------------------------------------------------- lettering, plaques

ring = Image.new("L", (8192, 240), 0)
for at, words in ((.27, "LEAVE IT BETTER THAN YOU FOUND IT"), (.73, "EVERY SHIFT, EVERY NIGHT, TOGETHER")):
    ImageDraw.Draw(ring).text((8192 * at, 112), words, font=face(150), fill=255, anchor="mm")
ring.save(f"{OUT}/ring.png")

FIRST = "ABEL ASH BANE BELL BOYD CARR COLE CRANE DALE DUNN EAST FINN FORD GALE GRANT HALE HART HOLT IVES KANE KERR LANE LOWE MARSH MOSS NASH NOLAN ORR PIKE POWELL QUINN REED RHODES SHAW STONE THORNE VANCE WARD WEST YORK".split()
for k in range(24):
    p = Image.new("RGB", (480, 640), (196, 190, 176))
    q = ImageDraw.Draw(p)
    q.rectangle((8, 8, 472, 632), outline=(120, 112, 95), width=4)
    year = 1971 + k * 2
    q.text((240, 48), f"{year}-{(year + 1) % 100:02d}", font=face(40), fill=(50, 46, 38), anchor="mm")
    for i, name in enumerate(rng.permutation(FIRST)[:22]):
        q.text((130 if i % 2 == 0 else 350, 100 + 24 * i), str(name), font=face(18), fill=(70, 64, 54), anchor="mm")
    p.save(f"{OUT}/plaque-{k}.png")
