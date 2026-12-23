"""Where hair grows on the scanned head: on his scalp, his face and his brows. Points are in the scans' own centimetres on the ordinary
head (x to his left, y up, z the way he faces), so what's painted (skins.py) and what's grown (build_people.py) agree."""
import numpy as np


def ease(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def waves(p, size, seed):
    """Smooth unevenness from -1 to 1 or so, about this big (cm): a few waves crossing, none lined up with another."""
    r = np.random.default_rng(seed)
    out = 0
    for _ in range(6):
        d = r.normal(size=3)
        d /= np.linalg.norm(d)
        out = out + np.sin((p @ d) * (6.283 / size) * r.uniform(.7, 1.4) + r.uniform(0, 6.283))
    return out / 2.6


def inside(p):
    """How far inside the edge of his hair a spot is (cm; less than nought is outside), and that edge goes back at his temples first."""
    x, y, z = np.abs(p[..., 0]), p[..., 1], p[..., 2]
    turn = np.degrees(np.arctan2(x, z))
    line = np.interp(turn, [0, 14, 26, 36, 45, 52, 58, 66, 74, 84, 95, 112, 122, 135, 180], [9.35, 9.35, 9.5, 9.5, 8.9, 7.7, 6.2, 3.6, 1.2, .9, .9, .2, -1.2, -3.4, -4.6])
    # Round the ear, and never on it.
    ear = 1.4 * (np.hypot((z + .75 - (y - 2) * .12) / 1.5, (y - 1.35) / 2.95) - 1.0)
    ear = np.where(x > 4.2, ear, 9)
    d = np.minimum(y - line, ear)
    return np.where((y < 5) & (x > 8.15), -1, d) + .10 * waves(p, 1.5, 3) + .07 * waves(p, .6, 4)


def scalp(p):
    """1 where his hair is full: it comes in thin over the first centimetre."""
    return ease(-.45, 1.0, inside(p))


def temple(p):
    """How safe a spot is from a hairline going back: 0 outside the edge; by a half, all that goes on a man who's lost as much as anybody
    here can has gone. It goes at the temples first."""
    x, y, z = np.abs(p[..., 0]), p[..., 1], p[..., 2]
    turn = np.degrees(np.arctan2(x, z))
    deep = (1.1 + 2.7 * np.exp(-((turn - 38) / 16) ** 2)) * ease(75, 55, turn) + 1.5 * ease(95, 125, turn)  # (and at the nape it's clippered away to nothing)
    return np.clip((inside(p) + .5) / (2 * deep + .5), 0, 1)


def beard(p):
    """1 where a full beard grows."""
    x, y, z = np.abs(p[..., 0]), p[..., 1], p[..., 2]
    top = np.interp(x, [0, 1.0, 2.6, 3.8, 4.8, 5.8, 6.6, 7.2], [-1.9, -2.0, -2.9, -2.7, -1.9, -.5, 1.4, 2.6])  # from under the nose along the cheek to the sideburn
    cheek = ease(1.15, -1.15, y - top - .35 * waves(p, 1.6, 7) - .18 * waves(p, .6, 8))  # nobody's stops at a line
    over = np.interp(x, [0, 1.2, 2.2, 3.4, 4.2], [-1.75, -1.7, -2.0, -2.75, -3.3])  # a moustache slopes away from under his nose
    lip = ease(4.2, 2.8, x) * ease(.3, -.45, y - over) * ease(-3.9, -3.2, y) * ease(8, 9, z)
    face = np.where((y > -3.0 - np.maximum(x - 2.3, 0) * .8) & (x < 4.2), np.maximum(lip, cheek), cheek)
    throat = ease(-9.9, -7.9, y + np.maximum(0, 3 - z) * .3 + .25 * waves(p, 1.6, 9))
    front = ease(-.3, 1.0, z + np.maximum(0, -4 - y) * .4)
    bare = 1 - .22 * np.exp(-(((x - 1.7) / .7) ** 2 + ((y + 5.0) / .55) ** 2))  # it's thin beside the tuft under his lip
    lobe = np.where(y > -3.2, ease(1.2, 2.3, z), 1)                              # none on his ear
    half = np.where(y > -3.45 - .10 * x, .84, .70) * np.clip(1 - (x / 2.6) ** 2, 0, 1) ** .6                        # nor on his lips
    lips = np.where((x < 2.75) & (z > 7.5), ease(-.04, .10, np.abs(y + 3.45 + .10 * x) - half), 1)
    return np.clip(face * throat * front * bare * lobe * lips, 0, 1) * ease(8.1, 7.7, x)


BROW_X, BROW_Y, BROW_H = [.9, 1.6, 2.6, 3.6, 4.6, 5.5, 6.1], [5.02, 5.25, 5.45, 5.6, 5.55, 5.2, 4.8], [.26, .38, .38, .34, .26, .17, .06]


def brow(p):
    x, y, z = np.abs(p[..., 0]), p[..., 1], p[..., 2]
    return ease(1.2, .35, np.abs(y - np.interp(x, BROW_X, BROW_Y)) / np.interp(x, BROW_X, BROW_H)) * ease(.8, 1.9, x) * ease(6.2, 5.7, x) * (z > 4)
