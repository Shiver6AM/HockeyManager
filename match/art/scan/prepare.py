"""
Makes scan.npz, the head everybody's face starts from, out of two downloads. Its result is kept in the repository, so this is only
needed to change what's in it (plain Python with numpy and scipy, about a minute):

    python prepare.py <ICT-FaceKit folder> <out folder>

The shapes are the ICT Face Model Light's (USC Institute for Creative Technologies, MIT licence, beside this file): a hundred ways real
scanned faces differ. From them this makes one ordinary man, thirty-two men who differ from him as people do, and a slider for each
feature: how the scans change as, say, a nose widens, kept to the nose. The skins (skins.py) are MakeHuman's (CC0).

Lengths are millimetres in the head's own space as build_people.py has it: x to his right, y the way he faces, z up, the middle level with
his pupils.
"""
import glob
import os
import sys
from concurrent.futures import ThreadPoolExecutor

import numpy as np
from scipy.interpolate import LinearNDInterpolator
from scipy.spatial import cKDTree

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from thin import thin  # noqa: E402

SCALE = 9.3           # the model's centimetres to our millimetres: so that an ordinary skull fits our helmet as a real one does
EYE = 74.5            # how far forward the middle of the eyeballs is
MANLY = 1.5           # how far the ordinary man is from the middle of everybody scanned, men and women
SKIN, SCLERA, LASH = 11248, ((21451, 22221, 22221, 23021), (23021, 23791, 23791, 24591)), (25351, 26719)
MARKS = [1225, 1888, 1052, 367, 1719, 1722, 2199, 1447, 966, 3661, 4390, 3927, 3924, 2608, 3272, 4088, 3443, 268, 493, 1914, 2044, 1401, 3615, 4240, 4114, 2734, 2509, 978, 4527, 4942,
         4857, 1140, 2075, 1147, 4269, 3360, 1507, 1542, 1537, 1528, 1518, 1511, 3742, 3751, 3756, 3721, 3725, 3732, 5708, 5695, 2081, 0, 4275, 6200, 6213, 6346, 6461, 5518, 5957, 5841,
         5702, 5711, 5533, 6216, 6207, 6470, 5517, 5966]
f32 = np.float32


def ease(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def points(path):
    with open(path) as f:
        return np.array([line.split()[1:4] for line in f if line.startswith("v ")], float)


def model(folder):
    v, vt, f, ft = [], [], [], []
    with open(os.path.join(folder, "generic_neutral_mesh.obj")) as file:
        for line in file:
            a = line.split()
            if not a:
                continue
            if a[0] == "v":
                v.append([float(k) for k in a[1:4]])
            elif a[0] == "vt":
                vt.append([float(k) for k in a[1:3]])
            elif a[0] == "f":
                q = [k.split("/") for k in a[1:]]
                f.append([int(k[0]) - 1 for k in q])
                ft.append([int(k[1]) - 1 for k in q])
    return np.array(v), np.array(vt), f, ft


def fans(faces):
    return np.array([(q[0], q[i], q[i + 1]) for q in faces for i in range(1, len(q) - 1)])


def main(source, out):
    folder = os.path.join(source, "FaceXModel")
    with ThreadPoolExecutor(8) as pool:
        rest = pool.submit(model, folder)
        ways = list(pool.map(points, sorted(glob.glob(os.path.join(folder, "identity*.obj")))))
        names = ["eyeBlink_L", "eyeBlink_R", "mouthSmile_L", "mouthSmile_R", "cheekSquint_L", "cheekSquint_R", "mouthDimple_L", "mouthDimple_R", "browDown_L", "browDown_R", "mouthClose", "jawOpen"]
        poses = dict(zip(names, pool.map(lambda n: points(os.path.join(folder, n + ".obj")), names)))
    v0, vt, faces, corners = rest.result()
    ways = np.stack(ways) - v0
    poses = {k: p - v0 for k, p in poses.items()}
    rng = np.random.default_rng(7)

    # ---- what can be measured on a face
    m = np.array(MARKS)
    span = lambda V, a, b: np.linalg.norm(V[..., m[a], :] - V[..., m[b], :], axis=-1)
    y, z = (lambda V, *k: V[..., m[list(k)], 1].mean(-1)), (lambda V, *k: V[..., m[list(k)], 2].mean(-1))
    at = lambda V, k, c: V[..., k, c]
    neck = np.where(np.abs(v0[:SKIN, 1] + 9.5) < .4)[0]
    x_, y_, z_ = np.abs(v0[:, 0]), v0[:, 1], v0[:, 2]

    def spot(c, r):
        return np.exp(-(((x_ - c[0]) / r[0]) ** 2 + ((y_ - c[1]) / r[1]) ** 2 + ((z_ - c[2]) / r[2]) ** 2))

    def flat(c, r):
        """1 for a good way round a spot, then fading."""
        d = np.sqrt(((x_ - c[0]) / r[0]) ** 2 + ((y_ - c[1]) / r[1]) ** 2 + ((z_ - c[2]) / r[2]) ** 2)
        return ease(1.45, .55, d)
    eye, nose, tip = flat((3.1, 3.5, 9.0), (2.6, 1.9, 3.2)), flat((0, 1.2, 11.8), (2.2, 3.3, 3.2)), flat((0, .1, 12.6), (1.6, 1.4, 1.8))
    lips, chin = flat((0, -3.4, 11), (3.4, 1.5, 2.8)), flat((0, -6.8, 10), (3.0, 2.2, 3.2))
    ear = ease(7.3, 8.1, x_) * ease(6.0, 4.8, y_) * ease(-3.4, -2.2, y_) * ease(2.3, 1.4, z_)
    down = ease(1.0, -3.5, y_) * ease(-1.5, 3.5, z_) * (.25 + .75 * ease(-13, -8, y_))
    sliders = {
        "Long": (lambda V: y(V, 33) - y(V, 8), down),
        "Wide": (lambda V: span(V, 0, 16), ease(-13, -7, y_)),
        "Full": (lambda V: at(V, 3874, 0) - at(V, 1667, 0) - .6 * span(V, 0, 16) - .8 * at(V, 1819, 1), np.maximum(flat((5.4, -3.6, 6.5), (3.0, 3.8, 4.4)), .9 * flat((0, -9, 6.5), (5, 2.4, 4.5))) * (1 - lips)),
        "Cheek": (lambda V: at(V, 3419, 0) - at(V, 1201, 0) + at(V, 3419, 2) + at(V, 1201, 2) - .8 * span(V, 3, 13), flat((5.6, 1.2, 7.8), (2.9, 1.7, 3.6))),
        "Jaw": (lambda V: span(V, 4, 12) - .5 * span(V, 0, 16), flat((6.0, -4.8, 4.5), (3.0, 3.4, 4.5))),
        "Chin": (lambda V: z(V, 8, 7, 9) - z(V, 57), chin),
        "ChinWide": (lambda V: span(V, 6, 10) - .35 * span(V, 0, 16), flat((1.8, -7, 9.6), (2.8, 2, 3))),
        "ChinLong": (lambda V: y(V, 57) - y(V, 8), ease(-3.9, -6.2, y_) * ease(4, 8, z_) * ease(-11, -8.6, y_)),
        "Slope": (lambda V: at(V, 2015, 2) - at(V, 1851, 2), ease(5.6, 8.0, y_) * ease(1, 6, z_)),
        "Brow": (lambda V: z(V, 19, 24) - z(V, 37, 44), flat((2.6, 5.3, 10), (4.2, 1.15, 2.6))),
        "BrowHigh": (lambda V: y(V, 18, 19, 24, 25) - y(V, 37, 38, 43, 44), flat((3.0, 5.4, 10), (4.4, 1.5, 3))),
        "EyeOpen": (lambda V: y(V, 37, 38, 43, 44) - y(V, 40, 41, 46, 47), flat((3.1, 3.5, 9.3), (2.3, 1.3, 2.5))),
        "Apart": (lambda V: at(V, m[42], 0) - at(V, m[39], 0) + at(V, m[45], 0) - at(V, m[36], 0) - .25 * span(V, 0, 16), eye),
        "EyeDeep": (lambda V: z(V, 27) - V[..., 21451:23021, 2].mean(-1), eye),
        "Tilt": (lambda V: y(V, 36, 45) - y(V, 39, 42), flat((3.1, 3.5, 9.3), (2.5, 1.4, 2.5))),
        "Nose": (lambda V: 2 * z(V, 30) - z(V, 27) - z(V, 33), nose),
        "NoseWide": (lambda V: span(V, 31, 35), flat((1.2, -.1, 11.2), (1.7, 1.7, 2.6))),
        "NoseLong": (lambda V: y(V, 27) - y(V, 33), flat((0, .2, 11.8), (2.2, 2.5, 3))),
        "Tip": (lambda V: y(V, 30) - y(V, 33), tip),
        "Bridge": (lambda V: z(V, 28, 29) - z(V, 27, 30), flat((0, 2.2, 11.6), (1.4, 1.7, 2))),
        "BridgeWide": (lambda V: -(at(V, 3525, 2) + at(V, 1308, 2)) / 2 + z(V, 27, 28), flat((.7, 2.6, 10.8), (1.7, 2.0, 2))),
        "Mouth": (lambda V: span(V, 48, 54), flat((1.6, -3.4, 10.8), (2.6, 1.7, 2.6))),
        "Lips": (lambda V: y(V, 50, 51, 52) - y(V, 56, 57, 58), lips),
        "MouthLow": (lambda V: y(V, 33) - y(V, 51), lips * ease(-.9, -1.7, y_)),
        "Corners": (lambda V: y(V, 48, 54) - y(V, 62, 66), flat((2.3, -3.5, 10.4), (1.5, 1.1, 2))),
        "EarBig": (lambda V: at(V, 6844, 1) - at(V, 6720, 1), ear),
        "EarOut": (lambda V: at(V, 6893, 0) - .5 * span(V, 0, 16), ear),
        "Neck": (lambda V: np.ptp(V[..., neck, 0], axis=-1), ease(-6.5, -9.5, y_) * ease(10, 7, z_)),
    }

    # ---- the ordinary man: as far along what tells men's faces from women's as men are
    manly = dict(size=(lambda V: span(V, 0, 16), 1), jaw=(lambda V: span(V, 4, 12) / span(V, 0, 16), 1), chin=(lambda V: y(V, 57) - y(V, 8), .8), lower=(lambda V: (y(V, 33) - y(V, 8)) / span(V, 0, 16), .6),
                 brow=(sliders["Brow"][0], 1.4), brows=(lambda V: -sliders["BrowHigh"][0](V), 1), nose=(sliders["Nose"][0], .6), long=(sliders["NoseLong"][0], .8), eyes=(lambda V: -sliders["EyeOpen"][0](V), .4),
                 lips=(lambda V: -sliders["Lips"][0](V), .4), neck=(sliders["Neck"][0], 1.4))
    many = rng.normal(size=(900, len(ways)))
    crowd = v0[None] + np.tensordot(many, ways, 1)
    score = sum(w * (lambda a: (a - a.mean()) / a.std())(fn(crowd)) for fn, w in manly.values())
    way = np.linalg.lstsq(many, score - score.mean(), rcond=None)[0]
    way /= np.linalg.norm(way)
    ordinary = v0 + np.tensordot(MANLY * way, ways, 1)

    def placed(V):
        """Into our space, his eyes where ours are, and his neck drawn in to go down inside a collar."""
        eyes = V[..., SCLERA[0][0]:LASH[0], :].mean(-2, keepdims=True)
        V = V - eyes * [0, 1, 1]
        low = ease(-8.2, -13.0, v0[:, 1])
        back = -9.4 - low * .6
        off = np.hypot(V[..., 0], V[..., 2] - back)
        most = 7.4 - 1.3 * low
        k = np.where((low > 0) & (off > most), 1 - low * (1 - most / np.maximum(off, 1e-6)), 1)
        X, Z = V[..., 0] * k, back + (V[..., 2] - back) * k
        return np.stack([-X * SCALE, Z * SCALE + EYE, V[..., 1] * SCALE], -1)
    base = placed(ordinary)

    # ---- sliders: how the scans change with each measure, on average, where it matters
    # Nothing may show where a slider stops: its edge is spread over the skin round it, and none moves him further than people differ.
    a_, b_ = np.concatenate([[(q[i], q[(i + 1) % len(q)]) for i in range(len(q))] for q in faces]).T
    links = np.bincount(np.concatenate([a_, b_]), minlength=len(v0))

    def spread(w, times):
        for _ in range(times):
            near = np.bincount(np.concatenate([a_, b_]), weights=np.concatenate([w[b_], w[a_]]), minlength=len(v0)) / np.maximum(links, 1)
            w = np.where(links > 0, .5 * w + .5 * near, w)
        return w
    most = dict(Long=8.5, Wide=7.5, Full=7.0, Cheek=4.0, Jaw=5.0, Chin=5.5, ChinWide=4.5, ChinLong=5.5, Slope=4.0, Brow=4.2, BrowHigh=2.8, Lips=4.0, MouthLow=2.8, Corners=1.9, Mouth=3.8, Neck=6.0, EarOut=7.0, BridgeWide=4.0)
    wide = dict(Full=70, Jaw=60, Neck=60, Slope=60, Cheek=40, Chin=40, ChinWide=40, ChinLong=40, Brow=30, Corners=25, MouthLow=25, Mouth=25, Lips=18)
    turns, shapes = {}, {}
    for name, (measure, where) in sliders.items():
        a = measure(crowd)
        slope = many.T @ (a - a.mean()) / len(a)
        slope /= np.linalg.norm(slope)
        moved = np.tensordot(slope * 2.3, ways, 1)
        moved = (moved + moved[MIRROR] * [-1, 1, 1]) / 2 if MIRROR is not None else moved
        moved = moved * spread(where, wide.get(name, 12))[:, None]
        reach = np.linalg.norm(moved[:SKIN], axis=1).max() * SCALE
        moved *= min(1, most.get(name, 99) / reach)
        shapes[name] = (placed(ordinary + moved) - base).astype(f32)
        turns[name] = float(np.abs(shapes[name]).max())
    bent = spot((0, 1.6, 11.8), (1.9, 1.9, 2.2)) * 4.6 - spot((0, -.2, 12.4), (1.8, 1.2, 2)) * 1.6
    shapes["Bent"] = np.stack([bent, 0 * bent, 0 * bent], -1).astype(f32)
    print("sliders, the most each moves anything (mm):", {k: round(a, 1) for k, a in turns.items()})

    # ---- thirty-two men, as unlike each other as men are
    gap = lambda V: y(V, 62) - y(V, 66)
    a = gap(crowd)
    slope = many.T @ (a - a.mean()) / len(a)
    shut = np.tensordot(slope / np.linalg.norm(slope), ways, 1) * lips[:, None]
    per = gap(v0 + shut) - gap(v0)
    some = rng.normal(size=(5000, len(ways)))
    some -= np.outer(some @ way, way)
    far = np.linalg.norm(some[:, :25] * np.sqrt((ways[:25] ** 2).sum((1, 2)))[None], axis=1)
    keep = some[np.argsort(far)[:3800]]                          # the strangest quarter are nobody's idea of an ordinary man
    keep = keep * .92 + way * rng.normal(0, .45, len(keep))[:, None]
    weigh = np.sqrt((ways[:, :9409][:, x_[:9409] < 7.5] ** 2).sum((1, 2)))
    q = (keep * weigh)[:, :40]
    chosen = [int(np.argmin(np.linalg.norm(q, axis=1)))]
    near = np.linalg.norm(q - q[chosen[0]], axis=1)
    inside = np.linalg.norm(q, axis=1) < np.quantile(np.linalg.norm(q, axis=1), .80)
    while len(chosen) < 32:
        k = int(np.argmax(near * inside))
        chosen.append(k)
        near = np.minimum(near, np.linalg.norm(q - q[k], axis=1))
    men = []
    for k in chosen:
        V = ordinary + np.tensordot(keep[k], ways, 1)
        V = V + shut * np.clip((gap(ordinary) * .6 - gap(V)) / per, -6, 6)
        men.append((placed(V) - base).astype(f32))
    men = np.stack(men)

    pose = lambda **k: (placed(ordinary + sum(w * poses[n] for n, w in k.items())) - base).astype(f32)
    shapes["Blink"] = pose(eyeBlink_L=1, eyeBlink_R=1)
    shapes["Smile"] = pose(mouthSmile_L=.75, mouthSmile_R=.75, cheekSquint_L=.7, cheekSquint_R=.7, mouthDimple_L=.3, mouthDimple_R=.3)
    shapes["Scowl"] = pose(browDown_L=.8, browDown_R=.8)

    # ---- the mesh: a corner for each place it has on the picture
    key, tris = {}, []
    for q_, t_ in zip(faces, corners):
        if max(q_) >= SKIN or v0[q_][:, 1].mean() < -16.6:
            continue
        c = [key.setdefault((a, b), len(key)) for a, b in zip(q_, t_)]
        tris += [(c[0], c[i], c[i + 1]) for i in range(1, len(c) - 1)]
    tris = np.array(tris)
    src, uv = np.array([a for a, _ in key]), vt[np.array([b for _, b in key])]
    first = np.bincount(tris.ravel(), weights=np.repeat(np.floor(uv[tris][:, :, 0].mean(1) - 1e-6), 3), minlength=len(src)) / np.bincount(tris.ravel(), minlength=len(src)) > .5
    # Both of the model's sheets on one: his face two thirds of the way across, the back of his head in a corner.
    uv = np.where(first[:, None], np.stack([2 / 3 + (uv[:, 0] - 1) / 3, uv[:, 1] / 2], -1), np.stack([uv[:, 0] * 2 / 3, uv[:, 1]], -1))

    # ---- lighter heads for further off: more kept where people look
    points_ = base[:SKIN]
    care = 1 + 14 * np.maximum.reduce([eye, .9 * nose, .9 * lips, .35 * ear])[:SKIN] + 1.5 * flat((0, -1, 9), (7, 9, 8))[:SKIN]
    mid, low, least = thin(points_, src, uv, tris, (7000, 2400, 900), care)
    print("thinned to", len(mid), len(low), len(least))

    # ---- eyes: the whites (the clear of the eye is part of them), and where the iris sits
    balls = []
    for a_, b_, c_, d_ in SCLERA:
        t = fans([q for q in faces if min(q) >= a_ and max(q) < b_])
        balls.append((a_, b_, t, [c_, d_]))
    lash = [q for q in faces if min(q) >= LASH[0]]
    lash_uv = {a: vt[b] for q, t in zip(faces, corners) if min(q) >= LASH[0] for a, b in zip(q, t)}

    # ---- his lashes: each of the model's cards of them, combed out into hairs, root to tip
    lashes, uppers = [], []
    comb = np.random.default_rng(12)
    for a_, m_ in ((LASH[0], 0), (LASH[0] + 684, 1)):
        rows = [q for q in lash if a_ <= min(q) < a_ + 684]
        parent = {}

        def root(k):
            while parent.setdefault(k, k) != k:
                k = parent[k]
            return k
        for q in rows:
            for k in q[1:]:
                parent[root(k)] = root(q[0])
        cards = {}
        for k in parent:
            cards.setdefault(root(k), []).append(k)
        middle = v0[SCLERA[m_][0]:SCLERA[m_][3]].mean(0)
        for card in cards.values():
            card = np.array(card)
            u = np.array([lash_uv[k] for k in card])
            off = np.linalg.norm(v0[card] - middle, axis=1)
            fit = [np.corrcoef(u[:, k], off)[0, 1] for k in (0, 1)]
            j = int(np.argmax(np.abs(fit)))
            w = np.stack([u[:, 1 - j], u[:, j] * np.sign(fit[j])], 1)
            w = (w - w.min(0)) / np.ptp(w, axis=0)
            top = v0[card][:, 1].mean() > 3.35
            n = 24 if top else 13
            steps = np.linspace(0, 1, 4)
            want = np.stack([np.clip(comb.uniform(.02, .98, n)[:, None] + comb.normal(0, .03, n)[:, None] * steps, .01, .99), np.broadcast_to(steps * .92 + .02, (n, 4))], -1)
            p = LinearNDInterpolator(w, base[card])(want)
            lost = np.isnan(p).any(-1)
            p[lost] = base[card][cKDTree(w).query(want[lost])[1]]
            lashes.append(p)
            uppers += [top] * n

    # ---- how far any spot is from his skin, for growing hair
    t3 = src[tris]
    P = base[:SKIN]
    a, b, c = P[t3[:, 0]], P[t3[:, 1]], P[t3[:, 2]]
    flat_n = np.cross(b - a, c - a)
    if (flat_n * (a - [0, 0, 20])).sum() < 0:
        flat_n = -flat_n
    area = np.linalg.norm(flat_n, axis=1) / 2
    normal = np.zeros((SKIN, 3))
    for k in range(3):
        np.add.at(normal, t3[:, k], flat_n)
    normal /= np.maximum(np.linalg.norm(normal, axis=1, keepdims=True), 1e-9)
    n = np.clip((area * 1.2).astype(int), 4, 200)
    i = np.repeat(np.arange(len(t3)), n)
    w = rng.dirichlet((1, 1, 1), len(i))
    dots, dots_n = (P[t3[i]] * w[..., None]).sum(1), (normal[t3[i]] * w[..., None]).sum(1)
    tree = cKDTree(dots)
    lo, mm, count = np.array([-150.0, -171, -231]), 3.0, (101, 115, 125)
    grid = np.stack(np.meshgrid(*[lo[k] + mm * np.arange(count[k]) for k in range(3)], indexing="ij"), -1).reshape(-1, 3)
    d, j = tree.query(grid, 6, workers=-1)
    way_ = grid[:, None] - dots[j]
    side = (way_ * dots_n[j]).sum(-1)
    plane = np.abs(side[:, 0])
    dist = np.where(d[:, 0] < 4, np.minimum(plane, d[:, 0]), d[:, 0]) * np.where((side / np.maximum(d, 1e-6)).mean(1) >= 0, 1, -1)

    pack = dict(at=base[:SKIN].astype(f32), neutral=v0[:SKIN].astype(f32), normal=normal.astype(f32), src=src.astype(np.int32), tris=tris.astype(np.int32), uv=uv.astype(f32), marks=m, far=np.round(np.clip(dist, -120, 120) * 100).astype(np.int16), far_lo=lo, far_mm=mm, far_n=np.array(count))
    small = lambda a: np.round(a * 500).astype(np.int16)  # to a five-hundredth of a millimetre
    eyes_at, eyes_t, iris = [], [], []
    for a_, b_, t, (c_, d_) in balls:
        eyes_t.append(t - a_ + sum(len(k) for k in eyes_at))
        eyes_at.append(np.arange(a_, b_))
        iris.append(base[c_:d_].mean(0))
    eyes_at = np.concatenate(eyes_at)
    pack.update(eyes=base[eyes_at].astype(f32), eye_tris=np.concatenate(eyes_t).astype(np.int32), iris=np.array(iris, f32), lashes=np.concatenate(lashes).astype(f32), lash_upper=np.array(uppers))
    pack["men"], pack["men_eyes"] = small(men[:, :SKIN]), small(men[:, eyes_at])
    pack.update(mid=mid.astype(np.int32), low=low.astype(np.int32), least=least.astype(np.int32))
    pack["names"] = np.array(list(shapes))
    pack["shapes"], pack["shapes_eyes"] = small(np.stack([s[:SKIN] for s in shapes.values()])), small(np.stack([s[eyes_at] for s in shapes.values()]))
    os.makedirs(out, exist_ok=True)
    np.savez_compressed(os.path.join(out, "scan.npz"), **pack)
    print("MADE", len(src), "corners,", len(tris), "triangles;", os.path.getsize(os.path.join(out, "scan.npz")) // 1024, "KB; skull", base[:SKIN].min(0).round(), base[:SKIN].max(0).round())


def mirror(folder):
    """Which point is across from which, so that a slider moves both sides of him alike."""
    v = points(os.path.join(folder, "FaceXModel", "generic_neutral_mesh.obj"))
    d, k = cKDTree(v).query(v * [-1, 1, 1])
    return k if np.quantile(d, .999) < .05 else None


if __name__ == "__main__":
    MIRROR = mirror(sys.argv[1])
    print("mirrored" if MIRROR is not None else "not mirrored")
    main(sys.argv[1], sys.argv[2])
