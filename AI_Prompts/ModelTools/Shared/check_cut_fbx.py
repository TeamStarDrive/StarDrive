"""Checks a hull model cut into parts the way the game loads it (raw vertices and UVs, object transforms ignored).

Usage:  py -I check_cut_fbx.py <cut.fbx> [<original uncut.fbx>] [--textures-from <the game folder it goes in>]

Reports each mesh object (its part number, size, place on the ship and winding), then the checks:
part numbers, one shared transform, left/right and front/back by name, winding, texture paths, and,
with the original, that every corner of the cut sits on the original with the same UV.
Plain Python, no packages; exit code 1 when any ERROR is found.
"""
import os
import struct
import sys
import zlib
from array import array

MAX_PARTS = 32  # StaticMesh.MaxParts


def read_fbx(path):
    data = open(path, "rb").read()
    if data[:21] != b"Kaydara FBX Binary  \x00":
        raise SystemExit(f"{path}: not a binary FBX")
    version = struct.unpack_from("<I", data, 23)[0]
    wide = version >= 7500
    codes = {"f": "f", "d": "d", "l": "q", "i": "i", "b": "B"}

    def read_prop(p):
        t = chr(data[p])
        p += 1
        if t == "Y":
            return struct.unpack_from("<h", data, p)[0], p + 2
        if t == "C":
            return bool(data[p]), p + 1
        if t == "I":
            return struct.unpack_from("<i", data, p)[0], p + 4
        if t == "F":
            return struct.unpack_from("<f", data, p)[0], p + 4
        if t == "D":
            return struct.unpack_from("<d", data, p)[0], p + 8
        if t == "L":
            return struct.unpack_from("<q", data, p)[0], p + 8
        if t in "SR":
            n = struct.unpack_from("<I", data, p)[0]
            p += 4
            v = data[p:p + n]
            return (v.decode("utf-8", "replace") if t == "S" else v), p + n
        if t in codes:
            n, enc, clen = struct.unpack_from("<III", data, p)
            p += 12
            raw = data[p:p + clen]
            p += clen
            if enc == 1:
                raw = zlib.decompress(raw)
            a = array(codes[t])
            a.frombytes(raw[:n * a.itemsize])
            return a, p
        raise ValueError(f"FBX property type {t!r} at {p}")

    def read_node(p):
        if wide:
            end, nprops, _ = struct.unpack_from("<QQQ", data, p)
            p += 24
        else:
            end, nprops, _ = struct.unpack_from("<III", data, p)
            p += 12
        nlen = data[p]
        p += 1
        name = data[p:p + nlen].decode()
        p += nlen
        if end == 0:
            return None, p
        props = []
        for _ in range(nprops):
            v, p = read_prop(p)
            props.append(v)
        children = []
        sentinel = 25 if wide else 13
        while p < end and end - p != sentinel:
            c, p = read_node(p)
            if c is None:
                break
            children.append(c)
        return {"name": name, "props": props, "children": children}, end

    nodes, pos = [], 27
    while pos < len(data):
        n, pos = read_node(pos)
        if n is None:
            break
        nodes.append(n)
    return nodes


def find(nodes, name):
    for n in nodes:
        if n["name"] == name:
            yield n
        yield from find(n["children"], name)


def child(node, name):
    return next((c for c in node["children"] if c["name"] == name), None) if node else None


def text(v):
    return v.decode("utf-8", "replace") if isinstance(v, bytes) else str(v)


def p70(node):
    out = {}
    for c in node["children"]:
        if c["name"] == "Properties70":
            for p in c["children"]:
                out[p["props"][0]] = tuple(p["props"][4:])
    return out


def part_id(name):
    """the game's StaticMesh.PartIdOf: the leading number, the whole name or before an underscore, -1 for none or one not below MAX_PARTS"""
    digits = ""
    for ch in name:
        if not ch.isdigit():
            break
        digits += ch
    if not digits or int(digits) >= MAX_PARTS:
        return -1
    rest = name[len(digits):]
    if rest and not rest.startswith("_"):
        return -1
    return int(digits)


def layer(geo, layer_name, values_name, index_name, width):
    """per corner values of a layer element (UV or normals), or None"""
    el = child(geo, layer_name)
    if el is None:
        return None
    values = child(el, values_name)["props"][0]
    mapping = text(child(el, "MappingInformationType")["props"][0])
    reference = text(child(el, "ReferenceInformationType")["props"][0])
    index = child(el, index_name)
    index = index["props"][0] if index is not None and reference == "IndexToDirect" else None
    return values, mapping, index, width


def corner_value(lay, corner, vertex):
    values, mapping, index, width = lay
    k = corner if mapping == "ByPolygonVertex" else vertex
    if index is not None:
        k = index[k]
    return tuple(values[k * width:(k + 1) * width])


def load(path):
    nodes = read_fbx(path)
    models = {}
    for m in find(nodes, "Model"):
        if len(m["props"]) > 2 and text(m["props"][2]) == "Mesh":
            props = p70(m)
            models[m["props"][0]] = dict(name=text(m["props"][1]).split("\x00")[0],
                                         t=props.get("Lcl Translation", (0.0, 0.0, 0.0)),
                                         r=props.get("Lcl Rotation", (0.0, 0.0, 0.0)),
                                         s=props.get("Lcl Scaling", (1.0, 1.0, 1.0)))
    all_models = {m["props"][0] for m in find(nodes, "Model")}
    owner, parent_model = {}, {}
    for c in find(nodes, "Connections"):
        for cc in c["children"]:
            if text(cc["props"][0]) == "OO":
                owner[cc["props"][1]] = cc["props"][2]
                if cc["props"][2] == 0 or cc["props"][2] in all_models:  # not a display layer or another non-node link
                    parent_model[cc["props"][1]] = cc["props"][2]
    objects = []
    for g in find(nodes, "Geometry"):
        v = child(g, "Vertices")
        if v is None:
            continue
        model_id = owner.get(g["props"][0])
        model = models.get(model_id)
        if model is None:
            continue
        model = dict(model, nested=parent_model.get(model_id, 0) != 0)  # the game loads only mesh objects directly under the scene root
        flat = v["props"][0]
        verts = [(flat[i], flat[i + 1], flat[i + 2]) for i in range(0, len(flat), 3)]
        pvi = child(g, "PolygonVertexIndex")["props"][0]
        uv = layer(g, "LayerElementUV", "UV", "UVIndex", 2)
        nl = layer(g, "LayerElementNormal", "Normals", "NormalsIndex", 3)
        polygons, current = [], []
        for k, raw in enumerate(pvi):
            vi = ~raw if raw < 0 else raw
            current.append((k, vi))
            if raw < 0:
                polygons.append(current)
                current = []
        objects.append(dict(model, verts=verts, polygons=polygons, uv=uv, normals=nl))
    textures = []
    for t in find(nodes, "Texture"):
        rel = child(t, "RelativeFilename")
        fn = child(t, "FileName")
        textures.append((text(rel["props"][0]) if rel else "", text(fn["props"][0]) if fn else ""))
    return objects, textures


def game(v):
    """a raw FBX point in game mesh space: x right, nose toward -y"""
    return v[0], v[2], -v[1]


def wound_the_games_way(obj):
    """triangles (fanned from each polygon's first corner) wound against their corner normals, as the game draws them, and the count with a normal"""
    agree = total = 0
    if obj["normals"] is None:
        return 0, 0
    for poly in obj["polygons"]:
        n = [0.0, 0.0, 0.0]
        for k, vi in poly:
            c = corner_value(obj["normals"], k, vi)
            n = [n[0] + c[0], n[1] + c[1], n[2] + c[2]]
        p0 = obj["verts"][poly[0][1]]
        for i in range(1, len(poly) - 1):
            a, b = obj["verts"][poly[i][1]], obj["verts"][poly[i + 1][1]]
            e1 = (a[0] - p0[0], a[1] - p0[1], a[2] - p0[2])
            e2 = (b[0] - p0[0], b[1] - p0[1], b[2] - p0[2])
            f = (e1[1] * e2[2] - e1[2] * e2[1], e1[2] * e2[0] - e1[0] * e2[2], e1[0] * e2[1] - e1[1] * e2[0])
            if abs(f[0]) + abs(f[1]) + abs(f[2]) < 1e-9:
                continue
            total += 1
            agree += f[0] * n[0] + f[1] * n[1] + f[2] * n[2] < 0
    return agree, total


def key(v):
    return round(v[0], 1), round(v[1], 1), round(v[2], 1)


def near_key(table, v):
    """v's key in the table, or a neighboring key whose point is within float noise of v (a re-export can move a
    coordinate across a rounding boundary by a few thousandths)"""
    k = key(v)
    if k in table:
        return k
    for dx in (-0.1, 0.0, 0.1):
        for dy in (-0.1, 0.0, 0.1):
            for dz in (-0.1, 0.0, 0.1):
                n = (round(k[0] + dx, 1), round(k[1] + dy, 1), round(k[2] + dz, 1))
                if n in table and all(abs(v[i] - n[i]) <= 0.06 for i in range(3)):
                    return n
    return k


def main():
    args = sys.argv[1:]
    textures_from = None
    if "--textures-from" in args:
        i = args.index("--textures-from")
        if i + 1 >= len(args):
            raise SystemExit(__doc__)
        textures_from = args[i + 1]
        del args[i:i + 2]
    if not args:
        raise SystemExit(__doc__)
    cut_path = args[0]
    original_path = args[1] if len(args) > 1 else None
    for p in (cut_path, original_path):
        if p and not os.path.isfile(p):
            raise SystemExit(f"{p}: file not found")
    objects, textures = load(cut_path)
    errors, warnings = [], []
    print(f"== {cut_path}")
    if not objects:
        raise SystemExit("no mesh objects")

    for o in objects:
        if o["nested"]:
            errors.append(f"'{o['name']}' is parented to another object: the game loads only objects directly under the "
                          f"scene root, so it is left out (unparent it in Blender with Keep Transform)")
    empty = [o["name"] for o in objects if not o["verts"]]
    objects = [o for o in objects if o["verts"]]  # the game skips an object with no points when it loads the model
    if empty:
        print(f"  note: {len(empty)} empty object(s) the game skips: {', '.join(empty)}")
    if not objects:
        raise SystemExit("no mesh object has points")
    all_pts = [game(v) for o in objects for v in o["verts"]]
    mid_x = (min(p[0] for p in all_pts) + max(p[0] for p in all_pts)) / 2
    mid_y = (min(p[1] for p in all_pts) + max(p[1] for p in all_pts)) / 2
    print(f"{len(objects)} mesh objects; the model spans x {min(p[0] for p in all_pts):.0f}..{max(p[0] for p in all_pts):.0f}, "
          f"y {min(p[1] for p in all_pts):.0f}..{max(p[1] for p in all_pts):.0f} (nose toward -y)")
    by_part = {}
    for o in sorted(objects, key=lambda o: (part_id(o["name"]) if part_id(o["name"]) >= 0 else 0, o["name"])):
        pid = part_id(o["name"])
        part = pid if pid >= 0 else 0
        by_part.setdefault(part, []).append(o)
        pts = [game(v) for v in o["verts"]]
        tris = sum(len(p) - 2 for p in o["polygons"])
        agree, total = wound_the_games_way(o)
        o["wound"] = (agree, total)
        cx = (min(p[0] for p in pts) + max(p[0] for p in pts)) / 2
        cy = (min(p[1] for p in pts) + max(p[1] for p in pts)) / 2
        o["center"] = (cx, cy)
        wound = f"{100 * agree / total:.0f}%" if total else "no normals"
        print(f"  {o['name']:<24} part {part:>2}  verts {len(o['verts']):>5}  triangles {tris:>5}  "
              f"x {min(p[0] for p in pts):>5.0f}..{max(p[0] for p in pts):<5.0f} y {min(p[1] for p in pts):>5.0f}..{max(p[1] for p in pts):<5.0f}"
              f"  wound the game's way {wound}")
        if pid < 0:
            warnings.append(f"'{o['name']}' has no part number below {MAX_PARTS}, so the game puts it with the core (part 0)")

    numbered = [p for p in by_part if p > 0]
    if not numbered:
        errors.append("no object has a part number above 0: the game loads the model in one piece")
    if 0 not in by_part:
        warnings.append("no core (part 0): once every plate is lost nothing of the ship is left drawn")
    if numbered:
        missing = [p for p in range(1, max(numbered)) if p not in by_part]
        if missing:
            warnings.append(f"no object for part(s) {missing}: those parts are empty")
    for part, objs in sorted(by_part.items()):
        if len(objs) > 1:
            print(f"  note: part {part} is {len(objs)} objects ({', '.join(o['name'] for o in objs)}), drawn and lost as one")

    transforms = {(o["t"], o["r"], o["s"]) for o in objects}
    if len(transforms) > 1:
        errors.append("the objects' transforms differ, but the game ignores them: cut in place (Separate) so all keep one transform")
        for o in objects:
            print(f"    {o['name']}: T {o['t']} R {o['r']} S {o['s']}")
    elif transforms:
        t, r, s = transforms.pop()
        print(f"  one shared transform: T {tuple(round(x, 3) for x in t)} R {tuple(round(x, 3) for x in r)} S {tuple(round(x, 3) for x in s)}")

    for o in objects:
        name = o["name"].lower()
        cx, cy = o["center"]
        if "left" in name and cx > mid_x:
            warnings.append(f"'{o['name']}' is named Left but sits right of the model's middle (the ship's left is game -x)")
        if "right" in name and cx < mid_x:
            warnings.append(f"'{o['name']}' is named Right but sits left of the model's middle (the ship's left is game -x)")
        if "front" in name and cy > mid_y:
            warnings.append(f"'{o['name']}' is named Front but sits behind the model's middle (the nose is toward game -y)")
        if ("back" in name or "rear" in name) and cy < mid_y:
            warnings.append(f"'{o['name']}' is named Back but sits ahead of the model's middle (the nose is toward game -y)")
        agree, total = o["wound"]
        if total and agree < 0.95 * total:
            errors.append(f"'{o['name']}': only {agree} of {total} triangles are wound the game's way (against their normals); "
                          f"the game culls the rest from outside")

    folder = textures_from or os.path.dirname(os.path.abspath(cut_path))
    for rel, fn in sorted(set(textures)):
        if rel and (os.path.isabs(rel) or rel.startswith(("\\", "/"))):
            errors.append(f"texture '{rel}' is an absolute path, which the game will not load (the ship shows untextured): "
                          f"run fix_blender_fbx.py on the model")
            continue
        # with no RelativeFilename the game takes the file name of FileName, in the model's folder
        name = rel or os.path.basename(fn.replace("\\", "/"))
        if name and os.path.exists(os.path.join(folder, name)):
            continue
        errors.append(f"texture '{name or fn}' is not found from {folder} (the game reads RelativeFilename from the model's folder; "
                      f"for a model not yet in the game give --textures-from <its game folder>)")
    if textures:
        print(f"  textures: {', '.join(sorted({rel or os.path.basename(fn.replace(chr(92), '/')) for rel, fn in textures}))}")

    if original_path:
        original, _ = load(original_path)
        uvs_at = {}
        for o in original:
            for poly in o["polygons"]:
                for k, vi in poly:
                    uv = corner_value(o["uv"], k, vi) if o["uv"] else ()
                    uvs_at.setdefault(key(o["verts"][vi]), set()).add(tuple(round(c, 3) for c in uv))
        off = uv_changed = corners = 0
        cut_keys = set()
        for o in objects:
            for poly in o["polygons"]:
                for k, vi in poly:
                    corners += 1
                    pk = near_key(uvs_at, o["verts"][vi])
                    cut_keys.add(pk)
                    at = uvs_at.get(pk)
                    if at is None:
                        off += 1
                        continue
                    uv = tuple(round(c, 3) for c in corner_value(o["uv"], k, vi)) if o["uv"] else ()
                    uv_changed += uv not in at
        orig_tris = sum(len(p) - 2 for o in original for p in o["polygons"])
        cut_tris = sum(len(p) - 2 for o in objects for p in o["polygons"])
        lost = len(set(uvs_at) - cut_keys)
        print(f"  against the original {os.path.basename(original_path)}: {corners - off}/{corners} corners on it, "
              f"{uv_changed} with another UV, {lost} of its {len(uvs_at)} points missing; triangles {cut_tris} vs {orig_tris}")
        if off:
            errors.append(f"{off} corners are not on the original model: geometry moved or added (or the export turned or scaled it)")
        if uv_changed:
            warnings.append(f"{uv_changed} corners sit on the original but with another UV")
        if lost:
            warnings.append(f"{lost} points of the original are missing from the cut")
        if cut_tris < orig_tris:
            warnings.append(f"the cut has {cut_tris} triangles, the original {orig_tris}")

    print("Checks:")
    for e in errors:
        print(f"  ERROR {e}")
    for w in warnings:
        print(f"  WARN  {w}")
    if not errors and not warnings:
        print("  all clear")
    sys.exit(1 if errors else 0)


if __name__ == "__main__":
    main()
