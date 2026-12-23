"""Fewer triangles for the same head, using only corners it already has: so every face shape still fits, and the picture on it too."""
import heapq

import numpy as np


def thin(at, src, uv, tris, want, care):
    """
    tris (corners of the sheet), thinned to each number in want. at: the points; src: which point each corner is; care: how much each
    point matters. Points are drawn into a neighbour one at a time, whichever changes the surface least, and only where the picture's own
    edges and the open edge at the bottom stay where they are.
    """
    faces = {k: tuple(int(c) for c in t) for k, t in enumerate(tris)}
    by = [set() for _ in at]
    for k, t in faces.items():
        for c in t:
            by[src[c]].add(k)
    quad = np.zeros((len(at), 4, 4))
    for t in faces.values():
        a, b, c = (at[src[k]] for k in t)
        n = np.cross(b - a, c - a)
        size = np.linalg.norm(n)
        if size < 1e-9:
            continue
        n = np.append(n / size, -(n / size) @ a)
        for k in t:
            quad[src[k]] += np.outer(n, n) * size * care[src[k]]
    alive = np.ones(len(at), bool)
    age = np.zeros(len(at), int)
    heap = []

    def around(v):
        return {src[c] for f in by[v] for c in faces[f]} - {v}

    def try_(a, b):
        """What it costs to draw a into b, and which corner of b each of a's becomes; None if it can't be done."""
        both = by[a] & by[b]
        if not both:
            return None
        to = {}
        for f in both:
            ca = next(c for c in faces[f] if src[c] == a)
            cb = next(c for c in faces[f] if src[c] == b)
            if to.setdefault(ca, cb) != cb:
                return None
        if any(c not in to for f in by[a] for c in faces[f] if src[c] == a):
            return None  # it'd pull the picture off its edge
        open_a = [n for n in around(a) if len(by[a] & by[n]) == 1]
        if open_a and (len(both) != 1):
            return None
        for f in by[a] - both:
            p = [at[src[c]] for c in faces[f]]
            q = [at[b] if src[c] == a else at[src[c]] for c in faces[f]]
            n0, n1 = np.cross(p[1] - p[0], p[2] - p[0]), np.cross(q[1] - q[0], q[2] - q[0])
            if n0 @ n1 < .25 * np.linalg.norm(n0) * np.linalg.norm(n1) + 1e-9:
                return None
        h = np.append(at[b], 1)
        return h @ (quad[a] + quad[b]) @ h + 1e-3 * care[a] * ((at[a] - at[b]) ** 2).sum(), to

    def push(a):
        best = None
        for b in around(a):
            got = try_(a, b)
            if got and (best is None or got[0] < best[0]):
                best = (got[0], b)
        if best:
            heapq.heappush(heap, (best[0], a, best[1], age[a]))
    for a in range(len(at)):
        if by[a]:
            push(a)
    out = []
    for n in sorted(want, reverse=True):
        while len(faces) > n and heap:
            cost, a, b, when = heapq.heappop(heap)
            if not alive[a] or not alive[b] or age[a] != when:
                continue
            got = try_(a, b)
            if got is None:
                age[a] += 1
                push(a)
                continue
            if got[0] > cost * 1.05 + 1e-9:
                age[a] += 1
                push(a)
                continue
            for f in list(by[a]):
                t = faces[f]
                if any(src[c] == b for c in t):
                    for c in t:
                        by[src[c]].discard(f)
                    del faces[f]
                else:
                    faces[f] = tuple(got[1][c] if src[c] == a else c for c in t)
                    by[b].add(f)
            by[a] = set()
            alive[a] = False
            quad[b] += quad[a]
            for k in {b} | around(b):
                age[k] += 1
                push(k)
        out.append(np.array(list(faces.values())))
    return out
