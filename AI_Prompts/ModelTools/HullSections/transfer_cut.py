"""Transfers a cut model's plates onto another uncut model of the same ship (a retextured, re-exported or mirrored copy
whose mesh differs a little): each target triangle takes the part of the nearest cut triangle, and the target's own
geometry, normals and UVs are written into the cut file's part objects (the cut file keeps its nodes, materials and
links; it must round-trip through fix_blender_fbx's writer). The target's normals and UVs may be per vertex (the game
exporter's layout) or per corner (a Blender export); a target's own materials are not read. Texture renames old=new
and --spec set the material to the target's.
--keep-cut-new: target triangles the cut re-made (none of its triangles on their three points) give way to the cut's
own new ones, whose corners take the normal and UV of the target's surface under them.
--assign <file.json>: {"objects": [the object for each target triangle, polygons fanned in file order], "add": {new
object: the cut object it copies}, "rename": {cut object: new name}} in place of the nearest-triangle assignment (for a
target that is the cut ship reworked, with geometry of its own); objects are named as they end up.
--normals-to-front: a target corner normal that points behind the side the game draws its polygon from (the side its
winding faces; the game culls the other) is mirrored across the polygon's plane, so the drawn side is lit from the front.
usage: py -I transfer_cut.py <cut.fbx> <target.fbx> <out.fbx> [--mirror-x] [--keep-cut-new] [--assign file.json] [--spec V] [--shininess V] [--normals-to-front] [old=new ...]"""
import copy, json, math, os, struct, sys, zlib
from collections import defaultdict
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Shared"))
import fix_blender_fbx as f
import check_cut_fbx as c

args = sys.argv[1:]
if len(args) < 3 or any(a.startswith("--") for a in args[:3]):
    raise SystemExit(__doc__)
cut_path, target_path, out_path = args[:3]
for p in (cut_path, target_path):
    if not os.path.isfile(p):
        raise SystemExit(f"{p}: file not found")
if os.path.abspath(out_path).lower() in (os.path.abspath(cut_path).lower(), os.path.abspath(target_path).lower()):
    raise SystemExit("the output must be a new file, not the cut or the target")
mirror = "--mirror-x" in args
keep_new = "--keep-cut-new" in args
spec = float(args[args.index("--spec") + 1]) if "--spec" in args else None
shininess = float(args[args.index("--shininess") + 1]) if "--shininess" in args else None
assign_path = args[args.index("--assign") + 1] if "--assign" in args else None
renames = [a.split("=", 1) for a in args[3:] if "=" in a and not a.startswith("--")]

# the target, as the game reads it: raw points, triangles, per-vertex normals and UVs
tnodes = c.read_fbx(target_path)
geos = [g for g in c.find(tnodes, "Geometry") if c.child(g, "Vertices") is not None]
assert len(geos) == 1, f"the target has {len(geos)} meshes; one expected"
g = geos[0]
flat = list(c.child(g, "Vertices")["props"][0])
tv = [tuple(flat[i:i + 3]) for i in range(0, len(flat), 3)]
pvi = list(c.child(g, "PolygonVertexIndex")["props"][0])
polys, cur = [], []
for raw in pvi:
    cur.append(~raw if raw < 0 else raw)
    if raw < 0:
        polys.append(cur)
        cur = []
def corner_layer(name, values, index_name, width):
    lay = c.child(g, name)
    mapping = c.text(c.child(lay, "MappingInformationType")["props"][0])
    ref = c.text(c.child(lay, "ReferenceInformationType")["props"][0])
    assert mapping in ("ByVertice", "ByPolygonVertex") and ref in ("Direct", "IndexToDirect"), f"{name}: {mapping}/{ref} not handled"
    arr = list(c.child(lay, values)["props"][0])
    idx = c.child(lay, index_name)
    idx = list(idx["props"][0]) if idx is not None and ref == "IndexToDirect" else None
    def at(corner, vertex):
        k = corner if mapping == "ByPolygonVertex" else vertex
        if idx is not None:
            k = idx[k]
        return tuple(arr[k * width:(k + 1) * width])
    return at
normal_at = corner_layer("LayerElementNormal", "Normals", "NormalsIndex", 3)
uv_at = corner_layer("LayerElementUV", "UV", "UVIndex", 2)
normals_to_front = "--normals-to-front" in args
turned = 0


def front_of(p):
    """the unit normal of the side the game draws a polygon from: against its winding, as check_cut_fbx counts it"""
    s = [0.0, 0.0, 0.0]
    p0 = tv[p[0]]
    for i in range(1, len(p) - 1):
        a, b = tv[p[i]], tv[p[i + 1]]
        e1 = (a[0] - p0[0], a[1] - p0[1], a[2] - p0[2]); e2 = (b[0] - p0[0], b[1] - p0[1], b[2] - p0[2])
        s = [s[0] - (e1[1] * e2[2] - e1[2] * e2[1]), s[1] - (e1[2] * e2[0] - e1[0] * e2[2]), s[2] - (e1[0] * e2[1] - e1[1] * e2[0])]
    n = math.sqrt(s[0] * s[0] + s[1] * s[1] + s[2] * s[2])
    return [x / n for x in s] if n > 1e-12 else None


def to_front(nrm, front):
    """a corner normal pointing behind the drawn side, mirrored across the polygon's plane so it points in front"""
    d = sum(a * b for a, b in zip(nrm, front))
    return tuple(a - 2 * d * b for a, b in zip(nrm, front)) if d < 0 else nrm


# one target vertex per distinct point, normal and UV, as the game exporter stores them
vertex_of, flat_v, tn, tuv, corner_polys, corner = {}, [], [], [], [], 0
for p in polys:
    corners = list(zip(p, range(corner, corner + len(p))))
    corner += len(p)
    # with --normals-to-front each polygon is split into the triangles the game fans it into, each lit from its own side
    groups = [[corners[0], corners[i], corners[i + 1]] for i in range(1, len(p) - 1)] if normals_to_front else [corners]
    for grp in groups:
        front = front_of([vi for vi, _ in grp]) if normals_to_front else None
        q = []
        for vi, ci in grp:
            nrm = normal_at(ci, vi)
            if front is not None:
                fixed = to_front(nrm, front)
                turned += fixed is not nrm
                nrm = fixed
            k = (vi, nrm, uv_at(ci, vi))
            if k not in vertex_of:
                vertex_of[k] = len(flat_v)
                flat_v.append(tv[vi])
                tn.append(k[1])
                tuv.append(k[2])
            q.append(vertex_of[k])
        corner_polys.append(q)
tv, polys = flat_v, corner_polys
if normals_to_front:
    print(f"--normals-to-front: {turned} corner normals pointed behind the side the game draws; mirrored to its front")
tris = []
for p in polys:
    for k in range(1, len(p) - 1):
        tris.append((p[0], p[k], p[k + 1]))

# the cut: its triangles' centers per part, in raw coords
cobjs, _ = c.load(cut_path)
centers = []  # each cut triangle's center and its object, so a part of two objects and an empty object stay as cut
for o in cobjs:
    for poly in o["polygons"]:
        vs = [o["verts"][vi] for _, vi in poly]
        for k in range(1, len(vs) - 1):
            a, b, d = vs[0], vs[k], vs[k + 1]
            centers.append((tuple((a[i] + b[i] + d[i]) / 3 for i in range(3)), o["name"]))
cut_names = {o["name"]: len(o["verts"]) for o in cobjs}
cut_points = [v for o in cobjs for v in o["verts"]]

def flip(p):
    return (-p[0], p[1], p[2]) if mirror else p

# fit the target onto the cut: per axis scale and shift, from the bounds, then refined on nearest point pairs
def bounds(ps):
    return [min(p[i] for p in ps) for i in range(3)], [max(p[i] for p in ps) for i in range(3)]
tlo, thi = bounds([flip(p) for p in tv])
clo, chi = bounds(cut_points)
scale = [(chi[i] - clo[i]) / (thi[i] - tlo[i]) for i in range(3)]
shift = [clo[i] - tlo[i] * scale[i] for i in range(3)]
CELL = 4.0
cgrid = defaultdict(list)
for p in cut_points:
    cgrid[tuple(int(math.floor(x / CELL)) for x in p)].append(p)
def nearest_point(p):
    k = tuple(int(math.floor(x / CELL)) for x in p)
    best, bd = None, float("inf")
    for dx in (-1, 0, 1):
        for dy in (-1, 0, 1):
            for dz in (-1, 0, 1):
                for q in cgrid.get((k[0] + dx, k[1] + dy, k[2] + dz), ()):
                    d = math.dist(p, q)
                    if d < bd:
                        best, bd = q, d
    return best, bd
def place(p):
    q = flip(p)
    return tuple(q[i] * scale[i] + shift[i] for i in range(3))
for _ in range(0 if assign_path else 3):
    pairs = [(flip(p), nearest_point(place(p))[0]) for p in tv]
    pairs = [(a, b) for a, b in pairs if b is not None]
    for i in range(3):
        xs, ys = [a[i] for a, _ in pairs], [b[i] for _, b in pairs]
        mx, my = sum(xs) / len(xs), sum(ys) / len(ys)
        sxx = sum((x - mx) ** 2 for x in xs)
        sxy = sum((x - mx) * (y - my) for x, y in zip(xs, ys))
        scale[i] = sxy / sxx if sxx else 1.0
        shift[i] = my - scale[i] * mx
if not assign_path:
    dists = sorted(nearest_point(place(p))[1] for p in tv)
    print(f"fit: scale {[round(s, 5) for s in scale]} shift {[round(s, 3) for s in shift]}{' mirrored in x' if mirror else ''}; "
          f"point gaps median {dists[len(dists) // 2]:.3f} max {dists[-1]:.3f}")

# each target triangle takes the object of the cut triangle on the same three points in the same order (so back to
# back faces stay apart), else of the nearest cut triangle center; report the close calls of the second kind
def tri_key(ps):
    r = [tuple(round(x / 0.05) for x in p) for p in ps]
    return min((r[i], r[(i + 1) % 3], r[(i + 2) % 3]) for i in range(3))
exact = {}
for o in cobjs:
    for poly in o["polygons"]:
        vs = [o["verts"][vi] for _, vi in poly]
        for k in range(1, len(vs) - 1):
            exact.setdefault(tri_key((vs[0], vs[k], vs[k + 1])), o["name"])
ccell = 8.0
tgrid = defaultdict(list)
for ctr, part in centers:
    tgrid[tuple(int(math.floor(x / ccell)) for x in ctr)].append((ctr, part))
assign, close = [], []
exact_hits = 0
for t in ([] if assign_path else tris):
    placed = [place(tv[v]) for v in t]
    hit = exact.get(tri_key(placed[::-1] if mirror else placed))
    if hit is not None:
        assign.append(hit)
        exact_hits += 1
        continue
    ctr = place(tuple(sum(tv[v][i] for v in t) / 3 for i in range(3)))
    k = tuple(int(math.floor(x / ccell)) for x in ctr)
    best = {}
    for r in range(0, 4):
        for dx in range(-r, r + 1):
            for dy in range(-r, r + 1):
                for dz in range(-r, r + 1):
                    if max(abs(dx), abs(dy), abs(dz)) != r:
                        continue
                    for q, part in tgrid.get((k[0] + dx, k[1] + dy, k[2] + dz), ()):
                        d = math.dist(ctr, q)
                        if d < best.get(part, float("inf")):
                            best[part] = d
        if best and min(best.values()) <= r * ccell:
            break
    ranked = sorted(best.items(), key=lambda kv: kv[1])
    assign.append(ranked[0][0])
    if len(ranked) > 1 and ranked[1][1] - ranked[0][1] < 1.0:
        close.append((ranked[0], ranked[1]))
if assign_path:
    given = json.load(open(assign_path))["objects"]
    assert len(given) == len(tris), f"--assign has {len(given)} objects for {len(tris)} target triangles"
    assign, close, exact_hits = list(given), [], 0
if keep_new:
    pkey = lambda p: tuple(round(x / 0.05) for x in p)
    def unplace(q):
        return flip(tuple((q[i] - shift[i]) / scale[i] for i in range(3)))
    cut_tris = []
    for o in cobjs:
        for poly in o["polygons"]:
            vs = [o["verts"][vi] for _, vi in poly]
            for k in range(1, len(vs) - 1):
                cut_tris.append((o["name"], (vs[0], vs[k], vs[k + 1])))
    cut_sets = {frozenset(pkey(p) for p in tri) for _, tri in cut_tris}
    target_sets = {frozenset(pkey(place(tv[v])) for v in t) for t in tris}
    replaced = [i for i, t in enumerate(tris) if frozenset(pkey(place(tv[v])) for v in t) not in cut_sets]
    new = [(name, tri) for name, tri in cut_tris if frozenset(pkey(p) for p in tri) not in target_sets]
    def surface_at(q):
        """the normal and UV of the replaced target triangle under target point q, interpolated"""
        for i in replaced:
            a, b, d = (tv[v] for v in tris[i])
            u = [b[j] - a[j] for j in range(3)]
            w = [d[j] - a[j] for j in range(3)]
            n = (u[1] * w[2] - u[2] * w[1], u[2] * w[0] - u[0] * w[2], u[0] * w[1] - u[1] * w[0])
            nn = math.sqrt(sum(x * x for x in n))
            if nn < 1e-9:
                continue
            r = [q[j] - a[j] for j in range(3)]
            if abs(sum(r[j] * n[j] for j in range(3)) / nn) > 0.05:
                continue
            uu, uw, ww = sum(x * x for x in u), sum(x * y for x, y in zip(u, w)), sum(x * x for x in w)
            ru, rw = sum(x * y for x, y in zip(r, u)), sum(x * y for x, y in zip(r, w))
            den = uu * ww - uw * uw
            s1, s2 = (ww * ru - uw * rw) / den, (uu * rw - uw * ru) / den
            if min(s1, s2, 1 - s1 - s2) < -1e-4:
                continue
            bary = (1 - s1 - s2, s1, s2)
            corners = tris[i]
            nrm = [sum(bary[k] * tn[corners[k]][j] for k in range(3)) for j in range(3)]
            ln = math.sqrt(sum(x * x for x in nrm)) or 1.0
            uv = tuple(sum(bary[k] * tuv[corners[k]][j] for k in range(3)) for j in range(2))
            return tuple(x / ln for x in nrm), uv
        return None
    area = lambda a, b, d: 0.5 * math.sqrt(sum(x * x for x in (
        (b[1] - a[1]) * (d[2] - a[2]) - (b[2] - a[2]) * (d[1] - a[1]),
        (b[2] - a[2]) * (d[0] - a[0]) - (b[0] - a[0]) * (d[2] - a[2]),
        (b[0] - a[0]) * (d[1] - a[1]) - (b[1] - a[1]) * (d[0] - a[0]))))
    old_area = sum(area(*(tv[v] for v in tris[i])) for i in replaced)
    # a new triangle filling a gap of the target takes its mirror twin's corners (x the other way), if the target has one
    by_point = defaultdict(list)
    for t in tris:
        for v in t:
            by_point[pkey(tv[v])].append(v)
    twin_of = {frozenset(pkey(tv[v]) for v in t): t for t in tris}
    added, from_twin = [], 0
    for name, tri in new:
        qs = [unplace(p) for p in tri]
        got = [surface_at(q) for q in qs]
        if any(x is None for x in got):
            twin = twin_of.get(frozenset(pkey((-q[0], q[1], q[2])) for q in qs))
            if twin is None:
                raise SystemExit(f"--keep-cut-new: the cut's new triangle in {name} at {[tuple(round(x, 2) for x in p) for p in tri]} "
                                 f"is over no re-made target triangle and has no mirror twin")
            twin_at = {pkey(tv[v]): v for v in twin}
            got = []
            for q in qs:
                v = twin_at[pkey((-q[0], q[1], q[2]))]
                got.append(((-tn[v][0], tn[v][1], tn[v][2]), tuv[v]))
            from_twin += 1
        corners = []
        for q, (nrm, uv) in zip(qs, got):
            tv.append(q)
            tn.append(nrm)
            tuv.append(uv)
            corners.append(len(tv) - 1)
        added.append((tuple(corners[::-1]) if mirror else tuple(corners), name))
    if from_twin:
        print(f"--keep-cut-new: {from_twin} new triangles fill a gap of the target and take their mirror twin's normals and UVs")
    new_area = sum(area(*(tv[v] for v in t)) for t, _ in added)
    replaced_set = set(replaced)
    keep = [i for i in range(len(tris)) if i not in replaced_set]
    tris = [tris[i] for i in keep] + [t for t, _ in added]
    assign = [assign[i] for i in keep] + [n for _, n in added]
    print(f"--keep-cut-new: {len(replaced)} target triangles (area {old_area:.1f}) give way to the cut's {len(added)} new ones (area {new_area:.1f})")
counts = defaultdict(int)
for p in assign:
    counts[p] += 1
print(f"{len(tris)} target triangles ({exact_hits} on a cut triangle exactly, the rest by nearest center): "
      + ", ".join(f"{p} {n}" for p, n in sorted(counts.items())) + f"; {len(close)} within 1 unit of another object's triangle")
for (p1, d1), (p2, d2) in close[:12]:
    print(f"    close call: part {p1} at {d1:.2f}, part {p2} at {d2:.2f}")

# rebuild each part's geometry in the cut's layout: normals ByPolygonVertex Direct, UVs ByPolygonVertex IndexToDirect
def doubles(values):
    packed = zlib.compress(struct.pack(f"<{len(values)}d", *values))
    return b"d" + struct.pack("<III", len(values), 1, len(packed)) + packed
def ints(values):
    packed = zlib.compress(struct.pack(f"<{len(values)}i", *values))
    return b"i" + struct.pack("<III", len(values), 1, len(packed)) + packed
def part_arrays(part):
    remap, verts, uvs, pv, normals, uvindex, edges, seen = {}, [], [], [], [], [], [], set()
    for t, p in zip(tris, assign):
        if p != part:
            continue
        corner_start = len(pv)
        for j, v in enumerate(t):
            if v not in remap:
                remap[v] = len(remap)
                verts += tv[v]
                uvs += tuv[v]
            idx = remap[v]
            pv.append(~idx if j == 2 else idx)
            normals += tn[v]
            uvindex.append(idx)
        for j in range(3):
            a, b = remap[t[j]], remap[t[(j + 1) % 3]]
            e = (min(a, b), max(a, b))
            if e not in seen:
                seen.add(e)
                edges.append(corner_start + j)
    return verts, pv, edges, normals, uvs, uvindex

data = open(cut_path, "rb").read()
version, wide, top, tail = f.parse(data)
footer_id = tail[:16]
if f.write(version, wide, top, footer_id) != data:
    raise SystemExit("the cut file does not round-trip through the writer; not touching it")
ident = lambda n: struct.unpack("<q", n.props[0][1:9])[0]
plan = json.load(open(assign_path)) if assign_path else {}
if plan.get("add") or plan.get("rename"):
    # new objects copy a template object of the cut (its node, geometry, links and material), and objects may be renamed
    lid = lambda raw: struct.unpack("<q", raw[1:9])[0]
    objects_node = next(n for n in top if n.name == b"Objects")
    conns_node = next(n for n in top if n.name == b"Connections")
    by_id = {lid(n.props[0]): n for n in objects_node.children if n.props and n.props[0][:1] == b"L"}
    mesh_models = {f.string_prop(n.props[1]).split("\x00")[0]: n for n in objects_node.children
                   if n.name == b"Model" and len(n.props) > 2 and f.string_prop(n.props[2]) == "Mesh"}
    next_id = max(by_id) + 1
    for new_name, template in plan.get("add", {}).items():
        tm = mesh_models[template]
        tid = lid(tm.props[0])
        links = [cc for cc in conns_node.children if f.string_prop(cc.props[0]) == "OO" and tid in (lid(cc.props[1]), lid(cc.props[2]))]
        geo = next(by_id[lid(cc.props[1])] for cc in links if lid(cc.props[2]) == tid and by_id.get(lid(cc.props[1])) is not None
                   and by_id[lid(cc.props[1])].name == b"Geometry")
        gid = lid(geo.props[0])
        new_mid, new_gid = next_id, next_id + 1
        next_id += 2
        nm, ng = copy.deepcopy(tm), copy.deepcopy(geo)
        nm.props[0] = b"L" + struct.pack("<q", new_mid)
        nm.props[1] = f.make_string(new_name + "\x00\x01Model")
        ng.props[0] = b"L" + struct.pack("<q", new_gid)
        ng.props[1] = f.make_string(new_name + "\x00\x01Geometry")
        objects_node.children.insert(objects_node.children.index(tm) + 1, nm)
        objects_node.children.insert(objects_node.children.index(geo) + 1, ng)
        swap = {tid: new_mid, gid: new_gid}
        for cc in links:
            dup = copy.deepcopy(cc)
            for k in (1, 2):
                old = lid(dup.props[k])
                if old in swap:
                    dup.props[k] = b"L" + struct.pack("<q", swap[old])
            conns_node.children.append(dup)
        for lay in (ch for ch in ng.children if ch.name == b"LayerElementMaterial"):
            mapping = next(ch for ch in lay.children if ch.name == b"MappingInformationType")
            assert f.string_prop(mapping.props[0]) == "AllSame", "a per-polygon material layer would need rebuilding"
        mesh_models[new_name] = nm
    defs = next(n for n in top if n.name == b"Definitions")
    for d in defs.children:
        kind = f.string_prop(d.props[0]) if d.name == b"ObjectType" else None
        if kind in ("Model", "Geometry"):
            cnt = next(ch for ch in d.children if ch.name == b"Count")
            assert cnt.props[0][:1] == b"I", "a Definitions count that is not an int32"
            cnt.props[0] = b"I" + struct.pack("<i", struct.unpack("<i", cnt.props[0][1:5])[0] + len(plan.get("add", {})))
    for old, new in plan.get("rename", {}).items():
        mesh_models[old].props[1] = f.make_string(new + "\x00\x01Model")
model_part = {}
for n in f.walk(top):
    if n.name == b"Model" and len(n.props) > 2 and f.string_prop(n.props[2]) == "Mesh":
        model_part[ident(n)] = f.string_prop(n.props[1]).split("\x00")[0]
owner = {}
for n in f.walk(top):
    if n.name == b"Connections":
        for cc in n.children:
            if f.string_prop(cc.props[0]) == "OO":
                owner[struct.unpack("<q", cc.props[1][1:9])[0]] = struct.unpack("<q", cc.props[2][1:9])[0]
def kid(node, name):
    return next(ch for ch in node.children if ch.name == name)
done = set()
for n in f.walk(top):
    if n.name != b"Geometry":
        continue
    part = model_part.get(owner.get(ident(n)))
    if part is None:
        continue
    verts, pv, edges, normals, uvs, uvindex = part_arrays(part)
    if not pv:
        if cut_names.get(part, 0) > 0:
            raise SystemExit(f"object {part} gets no target triangle")
        done.add(part)  # an object empty in the cut stays empty
        continue
    kid(n, b"Vertices").props[0] = doubles(verts)
    kid(n, b"PolygonVertexIndex").props[0] = ints(pv)
    kid(n, b"Edges").props[0] = ints(edges)
    ln = kid(n, b"LayerElementNormal")
    assert f.string_prop(kid(ln, b"MappingInformationType").props[0]) == "ByPolygonVertex"
    kid(ln, b"Normals").props[0] = doubles(normals)
    ln.children = [ch for ch in ln.children if ch.name != b"NormalsW"]
    lu = kid(n, b"LayerElementUV")
    assert f.string_prop(kid(lu, b"ReferenceInformationType").props[0]) == "IndexToDirect"
    kid(lu, b"UV").props[0] = doubles(uvs)
    kid(lu, b"UVIndex").props[0] = ints(uvindex)
    done.add(part)
missing = set(assign) - done
assert not missing, f"target triangles went to parts the cut file has no object for: {missing}"

for n in f.walk(top):
    for i, raw in enumerate(n.props):
        s = f.string_prop(raw)
        if s is None:
            continue
        t = s
        for old, new in renames:
            if t == old or t.endswith("\\" + old) or t.endswith("/" + old):
                t = t[: len(t) - len(old)] + new
        if t != s:
            n.props[i] = f.make_string(t)
    if n.name == b"Material":
        for p70 in n.children:
            if p70.name == b"Properties70":
                for p in p70.children:
                    key = f.string_prop(p.props[0]) if p.props else None
                    if key == "SpecularFactor" and spec is not None:
                        p.props[4] = b"D" + struct.pack("<d", spec)
                    if key in ("Shininess", "ShininessExponent") and shininess is not None:
                        p.props[4] = b"D" + struct.pack("<d", shininess)
if os.path.exists(out_path):
    if not os.path.exists(out_path + ".bak"):
        import shutil
        shutil.copy2(out_path, out_path + ".bak")
        print(f"the earlier {out_path} is kept as {out_path}.bak")
    else:
        print(f"{out_path} is replaced; {out_path}.bak, already there, keeps an older one")
open(out_path, "wb").write(f.write(version, wide, top, footer_id))
print(f"written {out_path}: parts {sorted(done)}")
