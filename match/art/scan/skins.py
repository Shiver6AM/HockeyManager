"""
Paints the skins that go on the scanned head (plain Python with numpy, scipy and Pillow, about a minute and a half):

    python skins.py <MakeHuman's skins folder> <out folder>

The skins are MakeHuman's (CC0). makehuman.npz is its head laid over the scans' ordinary head, point for point, with where each point is on
a MakeHuman skin: moved by the 68 spots both have (corners of the eyes, tip of the nose...) and then drawn onto the surface a little at a
time, to within a quarter of a millimetre. Each spot on our sheet takes its colour from the nearest spot there.

Out come, for three kinds of skin, a young man's and an older one's colours (as many times the ordinary skin's: a third is once), a sheet of the
older one's lines beside the young one's, a mask of where his beard, brows, lips and scalp are, and a small square of pores to lay all over.
"""
import glob
import os
import sys
from concurrent.futures import ThreadPoolExecutor

import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from scipy.ndimage import distance_transform_edt, gaussian_filter as soften, map_coordinates, zoom
from scipy.spatial import cKDTree

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import zones as Z  # noqa: E402

W, H = 3072, 2048
KINDS = {"Fair": "caucasian", "Mid": "asian", "Dark": "african"}
f32 = np.float32
ease = Z.ease


def normals(at, tris):
    n = np.zeros_like(at)
    f = np.cross(at[tris[:, 1]] - at[tris[:, 0]], at[tris[:, 2]] - at[tris[:, 0]])
    for k in range(3):
        np.add.at(n, tris[:, k], f)
    return n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-9)


def spots(head):
    """For every dot of the sheet, the spot on his head it covers, and which way is out there."""
    uv, tris, src, at = head["uv"], head["tris"], head["src"], head["neutral"].astype(float)
    out = normals(at, src[tris])
    pos, nor, has = np.zeros((H, W, 3), f32), np.zeros((H, W, 3), f32), np.zeros((H, W), bool)
    for t in tris:
        q = np.stack([uv[t, 0] * W - .5, (1 - uv[t, 1]) * H - .5], 1)
        x0, y0 = np.maximum(np.floor(q.min(0) - 1).astype(int), 0)
        x1, y1 = np.ceil(q.max(0) + 2).astype(int)
        x, y = np.meshgrid(np.arange(x0, min(x1, W)), np.arange(y0, min(y1, H)))
        d = (q[1, 0] - q[0, 0]) * (q[2, 1] - q[0, 1]) - (q[1, 1] - q[0, 1]) * (q[2, 0] - q[0, 0])
        if abs(d) < 1e-9:
            continue
        b = ((x - q[0, 0]) * (q[2, 1] - q[0, 1]) - (y - q[0, 1]) * (q[2, 0] - q[0, 0])) / d
        c = ((y - q[0, 1]) * (q[1, 0] - q[0, 0]) - (x - q[0, 0]) * (q[1, 1] - q[0, 1])) / d
        ok = (b >= -.02) & (c >= -.02) & (b + c <= 1.02)
        w = np.stack([1 - b - c, b, c], -1)[ok]
        rows, cols = slice(y0, min(y1, H)), slice(x0, min(x1, W))
        pos[rows, cols][ok], nor[rows, cols][ok] = w @ at[src[t]], w @ out[src[t]]
        has[rows, cols] |= ok
    return pos, nor, has


def main(source, folder):
    head = np.load(os.path.join(HERE, "scan.npz"))
    theirs = np.load(os.path.join(HERE, "makehuman.npz"))
    rng = np.random.default_rng(1)
    pos, nor, has = spots(head)
    X, T, U = theirs["at"].astype(float), theirs["tris"].astype(int), theirs["uv"].astype(float)
    area = np.linalg.norm(np.cross(X[T[:, 1]] - X[T[:, 0]], X[T[:, 2]] - X[T[:, 0]]), axis=1) / 2
    i = np.repeat(np.arange(len(T)), np.clip((area / .0012).astype(int), 6, 400))
    b = rng.dirichlet((1, 1, 1), len(i))[..., None]
    dots, dots_uv, dots_n = (X[T[i]] * b).sum(1), (U[i] * b).sum(1), (normals(X, T)[T[i]] * b).sum(1)
    tree = cKDTree(dots)
    p, n = pos[has], nor[has]
    parts = [slice(a, a + 200000) for a in range(0, len(p), 200000)]

    def find(s):
        d, k = tree.query(p[s], 8)
        cost = d + ((dots_n[k] * n[s][:, None]).sum(2) < .3) * 1.5
        o = np.argsort(cost, 1)[:, :4]
        r = np.arange(len(d))[:, None]
        w, uv = 1 / (cost[r, o] + .004) ** 2, dots_uv[k[r, o]]
        w = w * (np.linalg.norm(uv - uv[:, :1], axis=2) < .006)
        return (uv * w[..., None]).sum(1) / w.sum(1, keepdims=True), d[:, 0]
    with ThreadPoolExecutor(10) as pool:
        got = list(pool.map(find, parts))
    where, off = np.concatenate([g[0] for g in got]), np.concatenate([g[1] for g in got])
    _, fill = distance_transform_edt(~has, return_indices=True)
    fill = tuple(fill)
    P = pos[fill]
    D = np.zeros((H, W), f32)
    D[has] = off
    D = D[fill]
    x, y = np.abs(P[..., 0]), P[..., 1]

    # ---- lips, by the ring of spots round them
    at_uv = {a: u for a, u in zip(head["src"].tolist(), head["uv"])}
    ring = head["marks"][48:60]
    im = Image.new("L", (W, H))
    ImageDraw.Draw(im).polygon([(at_uv[int(a)][0] * W, (1 - at_uv[int(a)][1]) * H) for a in ring], fill=255)
    lips = np.asarray(im.filter(ImageFilter.GaussianBlur(9)), f32) / 255

    # ---- the mask: beard, brows, lips, and how far back his hairline must go before a spot is bare
    beard = Z.beard(P) * (1 - np.clip(lips * 1.6, 0, 1))
    lawn = Z.temple(P)
    mask = np.stack([beard, Z.brow(P), lips, lawn], -1)
    Image.fromarray((mask.clip(0, 1) * 255).round().astype(np.uint8)).save(os.path.join(folder, "SkinMask.png"), optimize=True)

    def one(job):
        kind, age = job
        name = f"{age}_{KINDS[kind]}_male"
        im = np.asarray(Image.open(glob.glob(os.path.join(source, name, "*.png"))[0]).convert("RGB")).astype(f32)
        size, r = im.shape[0], np.random.default_rng(len(name))
        c = np.stack([map_coordinates(im[..., k], [(1 - where[:, 1]) * size - .5, where[:, 0] * size - .5], order=1, mode="nearest") for k in range(3)], 1)
        a = np.zeros((H, W, 3), f32)
        a[has] = c
        a = a[fill]
        # What an ordinary spot of it is: his cheeks and forehead.
        spot = has & ((x < 5.5) & (x > 2.6) & (y > -1) & (y < 1.5) | (x < 4) & (y > 6.4) & (y < 9)) & (P[..., 2] > 4)
        base = np.median(a[spot], 0)
        grain = soften(r.normal(size=(H, W)).astype(f32), 5)[..., None] * 18
        # Its shaved head is painted on: plain skin there, for ours to grow on.
        plain = np.maximum(np.clip(Z.ease(-1.3, .1, Z.inside(P)) * 1.2, 0, 1), ease(8.8, 10.2, y))[..., None]
        nape = ease(105, 120, np.degrees(np.arctan2(x, P[..., 2]))) * ease(8.0, 7.4, x)
        plain = np.maximum(plain, nape[..., None])  # (its cropped hair goes down his neck, and it was photographed in a shirt)
        far = (ease(.25, .7, D) * ease(-6.5, -8, y))[..., None]
        a = a * (1 - far) + (base * [.97, .93, .91] + grain * 2) * far
        a = a * (1 - plain) + (base * .985 + grain * 2.2) * plain
        lip = lips[..., None]
        if kind == "Dark":
            a = a * (1 - lip * (1 - np.array([1.12, .90, .92])))
        else:  # nobody's lips are that pink
            a = a * (1 - .55 * lip) + (base * [.84, .66, .64] * (a.mean(-1, keepdims=True) / np.maximum(soften(a.mean(-1), 30)[..., None], 1))) * .55 * lip
        brow = (ease(5.9, 6.6, y) * ease(6.5, 5, x) * (P[..., 2] > 2))[..., None]
        a = a + (base - soften(a, (26, 26, 0))) * brow * .75  # the light it was photographed in, across his forehead
        linear = np.where(a < 10.3, a / 255 / 12.92, ((np.maximum(a, 0) / 255 + .055) / 1.055) ** 2.4)
        plain_ = np.where(base < 10.3, base / 255 / 12.92, ((base / 255 + .055) / 1.055) ** 2.4)
        times = np.clip(linear / plain_ / 3, 0, 1)
        out = np.where(times < .0031308, times * 12.92, 1.055 * np.maximum(times, 1e-6) ** (1 / 2.4) - .055)
        Image.fromarray((out * 255).round().astype(np.uint8)).save(os.path.join(folder, f"Skin{kind}{'Old' if age != 'young' else ''}.jpg"), quality=93, subsampling=0)
        # Its lines and folds, by what's darker than the skin round it.
        g = a.mean(-1) / max(base.mean(), 60) * 170
        deep = (g - soften(g, 3)) * .0011 + (soften(g, 2) - soften(g, 9)) * (.0017 if age == "young" else .0026)
        deep = deep * (1 - .6 * lips) * (1 - plain[..., 0])
        gx, gy = (np.roll(deep, -1, 1) - np.roll(deep, 1, 1)) / .024, (np.roll(deep, -1, 0) - np.roll(deep, 1, 0)) / .024
        return job, np.stack([-gx, gy], -1)
    jobs = [(k, a) for k in KINDS for a in ("young", "middleage")]
    with ThreadPoolExecutor(3) as pool:
        lines = dict(pool.map(one, jobs))
    for kind in KINDS:
        both = np.concatenate([lines[kind, "young"], lines[kind, "middleage"]], -1)
        both = both.reshape(H // 2, 2, W // 2, 2, 4).mean((1, 3))
        Image.fromarray(((both.clip(-1, 1) * .5 + .5) * 255).round().astype(np.uint8)).save(os.path.join(folder, f"Lines{kind}.png"), optimize=True)

    # ---- pores: a square that meets itself, its slopes (red, green), hairs cut short (blue) and how much each spot shines (alpha)
    m = 512
    r = np.random.default_rng(3)
    q = r.uniform(0, m, (5200, 2))
    around = np.concatenate([q + [i * m, j * m] for i in (-1, 0, 1) for j in (-1, 0, 1)])
    yy, xx = np.meshgrid(np.arange(m) + .5, np.arange(m) + .5, indexing="ij")
    d, k = cKDTree(around).query(np.stack([xx.ravel(), yy.ravel()], -1), 3)
    d = d.reshape(m, m, 3)
    big = r.uniform(.5, 1, len(q))[k[:, 0] % len(q)].reshape(m, m)
    net = np.clip((d[..., 1] - d[..., 0]) / 2.6, 0, 1)                      # the fine creases between
    height = .55 * net - .85 * big * np.exp(-(d[..., 0] / 1.35) ** 2)
    gx, gy = (np.roll(height, -1, 1) - np.roll(height, 1, 1)) / 2, (np.roll(height, -1, 0) - np.roll(height, 1, 0)) / 2
    hairs = np.zeros((m, m), f32)
    for px, py in r.uniform(0, m, (2600, 2)):
        lean, long, dark = r.normal(0, .5), r.uniform(3.5, 8), r.uniform(.55, 1)
        for s in np.linspace(0, 1, 12):
            u, v = px + np.sin(lean) * long * s, py + np.cos(lean) * long * s
            for a in (0, 1):
                for b_ in (0, 1):
                    i, j = int(np.floor(v)) + a, int(np.floor(u)) + b_
                    hairs[i % m, j % m] = max(hairs[i % m, j % m], (1 - abs(v - i)) * (1 - abs(u - j)) * dark)
    fine = np.stack([-gx * .9 + .5, gy * .9 + .5, np.clip(hairs * 1.35, 0, 1), .35 + .65 * net], -1)
    Image.fromarray((fine.clip(0, 1) * 255).round().astype(np.uint8)).save(os.path.join(folder, "Pores.png"), optimize=True)
    print("DREW", {os.path.basename(f): os.path.getsize(f) // 1024 for f in glob.glob(os.path.join(folder, "Skin*")) + glob.glob(os.path.join(folder, "Lines*")) + glob.glob(os.path.join(folder, "Pores*")) if not f.endswith("meta")})


if __name__ == "__main__":
    os.makedirs(sys.argv[2], exist_ok=True)
    main(sys.argv[1], sys.argv[2])
