"""Shared helpers: a model's triangles (object, three game-space points, fan order as transfer_cut reads them) and its
connected pieces (triangles sharing a point)."""
import math, os, sys
from collections import defaultdict
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Shared"))
import check_cut_fbx as c

key = lambda p: tuple(round(x / 0.05) for x in p)


def triangles(path):
    out = []
    for o in c.load(path)[0]:
        for poly in o["polygons"]:
            pts = [c.game(o["verts"][vi]) for _, vi in poly]
            for i in range(1, len(pts) - 1):
                out.append((o["name"], (pts[0], pts[i], pts[i + 1])))
    return out


def pieces(tris):
    parent = list(range(len(tris)))
    def find(a):
        while parent[a] != a:
            parent[a] = parent[parent[a]]; a = parent[a]
        return a
    owner = {}
    for i, (_, t) in enumerate(tris):
        for p in t:
            k = key(p)
            if k in owner:
                ra, rb = find(i), find(owner[k])
                if ra != rb: parent[ra] = rb
            else:
                owner[k] = i
    groups = defaultdict(list)
    for i in range(len(tris)):
        groups[find(i)].append(i)
    out = sorted(groups.values(), key=lambda g: (sum(p[1] for i in g for p in tris[i][1]) / (3 * len(g)), sum(p[0] for i in g for p in tris[i][1])))
    return out


def center(tris, g):
    pts = [p for i in g for p in tris[i][1]]
    lo = [min(p[j] for p in pts) for j in range(3)]; hi = [max(p[j] for p in pts) for j in range(3)]
    return [(lo[j] + hi[j]) / 2 for j in range(3)], lo, hi