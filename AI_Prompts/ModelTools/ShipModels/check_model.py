"""Checks a ship or station model (binary FBX) the way StarDrive BlackBox reads it, and optionally its hull file.

Usage:  py -I check_model.py <model.fbx> [--hull <file.hull>]

The game reads only the raw points of each mesh object. Object transforms (location, rotation, scale) in the FBX
are ignored, so this reports the model as the game sees it, in game units: x right, nose toward -y, top toward -z.
- Objects: names, section numbers, transforms (ERROR when they differ: parts would sit apart in game), and objects
  parented to another object (ERROR: the game loads only objects directly under the scene root).
- Size: width (x), length (y), height (z) in game units and slot cells (16 units a cell); WARN when the model is
  taller than long (it probably faces the camera: a Blender transform was not taken into account).
- Winding: the share of triangles wound the game's way (against their normals); under 95% is an ERROR: the game
  hides the outside and draws the inside.
- UVs: ERROR for an object with none.
- Textures: which material property each one is wired to, whether it loads (ERROR for an absolute path or a
  missing file), the spec map on SpecularFactor (WARN: the game reads it only from SpecularColor), and each DDS
  as check_dds.py sees it.
- Materials: shading model and SpecularFactor (the game's shine: power 16 + 48 f, strength 6 f).
- With --hull: the model against the slot grid (MeshOffset, the C cell), its ModelPath, and each thruster against
  the model.
Plain Python, no packages; exit code 1 when any ERROR is found.
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Shared"))
import check_cut_fbx as c  # noqa: E402
import check_dds  # noqa: E402

READ_PROPERTIES = {"DiffuseColor": "color map", "NormalMap": "normal map", "EmissiveColor": "glow map",
                   "SpecularColor": "spec map", "TransparentColor": "alpha map"}


class Report:
    def __init__(self):
        self.errors = 0

    def error(self, text):
        self.errors += 1
        print(f"  ERROR {text}")

    @staticmethod
    def warn(text):
        print(f"  WARN  {text}")

    @staticmethod
    def note(text):
        print(f"  {text}")


def box(points):
    lo = [min(p[i] for p in points) for i in range(3)]
    hi = [max(p[i] for p in points) for i in range(3)]
    return lo, hi


def fmt(v):
    return "(" + ", ".join(f"{x:.1f}" for x in v) + ")"


def check_objects(r, objects):
    print("Objects")
    transforms = set()
    for o in objects:
        part = c.part_id(o["name"])
        label = f"section {part}" if part >= 0 else "no section number"
        print(f"  {o['name']!r} ({label}): {len(o['verts'])} points, {len(o['polygons'])} faces, "
              f"FBX Lcl T {fmt(o['t'])} R {fmt(o['r'])} S {fmt(o['s'])}")
        if o["nested"]:
            r.error(f"{o['name']!r} is parented to another object: the game loads only objects directly under the scene "
                    f"root, so it is left out. Unparent it in Blender (Clear Parent and Keep Transform)")
        transforms.add((tuple(round(v, 3) for v in o["t"]), tuple(round(v, 3) for v in o["r"]),
                        tuple(round(v, 3) for v in o["s"])))
    if len(transforms) > 1:
        r.error("the objects have different transforms. The game ignores transforms, so the parts sit apart in game "
                "from where Blender shows them: give them one transform (see the guide) or join them")
    if any(c.part_id(o["name"]) > 0 for o in objects):
        r.note("the model is cut into hull sections: check it with Shared/check_cut_fbx.py too")
    elif len(objects) > 1:
        r.note(f"{len(objects)} objects without section numbers all load as one piece")


def check_size(r, objects):
    points = [c.game(v) for o in objects for v in o["verts"]]
    lo, hi = box(points)
    size = [hi[i] - lo[i] for i in range(3)]
    print("Size in game units (x right, y toward the rear, z down)")
    r.note(f"width {size[0]:.0f}, length {size[1]:.0f}, height {size[2]:.0f} "
           f"({size[0] / 16:.1f} x {size[1] / 16:.1f} slot cells); box {fmt(lo)} to {fmt(hi)}")
    center = [(lo[i] + hi[i]) / 2 for i in range(3)]
    r.note(f"box center {fmt(center)}: the model's origin is the ship's center for the slot grid and turning")
    if size[2] > size[1]:
        r.warn("the model is taller than it is long: it probably faces the camera. The game ignores the object "
               "rotation Blender shows; see the guide's export settings")
    return lo, hi


def check_winding(r, objects):
    print("Winding (the game draws triangles wound against their normals)")
    for o in objects:
        if o["uv"] is None:
            r.error(f"{o['name']!r} has no UVs: its texture cannot map")
        if o["normals"] is None:
            r.error(f"{o['name']!r} has no normals")
            continue
        agree, total = c.wound_the_games_way(o)
        share = agree / total if total else 1.0
        line = f"{o['name']!r}: {agree} of {total} triangles wound the game's way ({share:.0%})"
        if share < 0.95:
            r.error(line + ": the game hides the outside and draws the inside. Reverse the faces and keep the "
                           "shading normals (blender/blender_game_winding.py) before export")
        else:
            r.note(line)


def texture_name(rel, file_name):
    """the name the game looks up in the model's folder: RelativeFilename, or with none, FileName's file name"""
    return rel or os.path.basename(file_name.replace("\\", "/"))


def check_textures(r, path, nodes):
    print("Textures")
    folder = os.path.dirname(os.path.abspath(path))
    textures = {}
    for t in c.find(nodes, "Texture"):
        rel = c.child(t, "RelativeFilename")
        fn = c.child(t, "FileName")
        textures[t["props"][0]] = texture_name(c.text(rel["props"][0]) if rel else "", c.text(fn["props"][0]) if fn else "")
    wired = []
    for conn in c.find(nodes, "Connections"):
        for cc in conn["children"]:
            if c.text(cc["props"][0]) == "OP" and cc["props"][1] in textures:
                wired.append((textures[cc["props"][1]], c.text(cc["props"][3])))
    if not wired:
        r.warn("no textures: the model draws in its flat material color")
        return
    props = {p for _, p in wired}
    checked = set()
    for name, prop in sorted(set(wired), key=lambda w: w[1]):
        use = READ_PROPERTIES.get(prop)
        line = f"{prop} -> {name!r}" + (f" ({use})" if use else " (the game does not read this slot)")
        if not use:
            if prop == "SpecularFactor" and "SpecularColor" not in props:
                r.warn(f"{prop} -> {name!r}: the game reads the spec map only from SpecularColor. Run "
                       f"Shared/fix_blender_fbx.py, or export with blender/blender_spec_remap.py")
            else:
                r.note(line)
            continue
        if not name:
            r.error(line + ": the texture has no file name")
            continue
        if os.path.isabs(name) or (len(name) > 1 and name[1] == ":"):
            r.error(line + ": an absolute path does not load in game. Export with Path Mode 'Strip Path', or run "
                           "Shared/fix_blender_fbx.py")
            continue
        file = os.path.normpath(os.path.join(folder, name))
        if not os.path.isfile(file):
            if prop == "TransparentColor":
                r.error(line + f": not found next to the model ({file}). A missing alpha map makes the whole model fail "
                               f"to load; ships draw opaque, so leave this slot empty")
            else:
                r.error(line + f": not found next to the model ({file})")
            continue
        r.note(line)
        if file.lower().endswith(".dds") and file not in checked:
            checked.add(file)
            errors, warns, notes, summary = check_dds.check(file, fix=False)
            r.note(f"    {os.path.basename(file)}: {summary}")
            for e in errors:
                r.error(f"    {e}")
            for w in warns:
                r.warn(f"    {w}")
        elif not file.lower().endswith(".dds"):
            r.warn(f"    {os.path.basename(file)} is not a .dds: ship textures are DXT1 .dds files")
    if "DiffuseColor" not in props:
        r.warn("no color map: the hull draws in its flat material color")


def check_materials(r, nodes):
    print("Materials")
    for m in c.find(nodes, "Material"):
        p = c.p70(m)
        name = c.text(m["props"][1]).split("\x00")[0]
        shading = c.child(m, "ShadingModel")
        shading = c.text(shading["props"][0]).lower() if shading else ""
        if shading and shading != "phong":
            r.warn(f"{name!r}: {shading} material: the game reads shine only from a Phong material; this one gets no "
                   f"spec map and the full shine (power 64, strength 6). Export it as Phong (Blender does)")
            continue
        f = p.get("SpecularFactor", (None,))[0]
        if f is None:
            r.note(f"{name!r}: no SpecularFactor of its own: it takes the file's default, usually 1.0, the full shine "
                   f"(power 64, strength 6)")
            continue
        line = f"{name!r}: SpecularFactor {f:.4f}"
        if f <= 0:
            line += (" counts as unset: the game uses strength 1 at power 16, shinier than most base game ships; "
                     "for a matte hull use a small value such as 0.01")
        elif f < 0.02:
            line += " (almost matte)"
        elif abs(f - 0.5) < 1e-6:
            line += " (Blender's export cap; the base game's ships use about 0.06 to 0.22)"
        r.note(line)


def read_hull(path):
    hull = dict(size=None, offset=(0.0, 0.0), center=None, cells=[], thrusters=[], model=None, rows=0, width=0,
                widths=set())
    in_slots, y = False, 0
    for raw in open(path, encoding="utf-8-sig"):
        line = raw.rstrip("\r\n")
        if in_slots:
            if not line.strip() or line.startswith("#"):  # the game skips empty and comment lines among the rows
                continue
            row = line.split("|")
            hull["rows"] += 1
            hull["width"] = max(hull["width"], len(row))
            hull["widths"].add(len(row))
            for x, cell in enumerate(row):
                cell = cell.strip()
                if cell and cell != "___":
                    hull["cells"].append((x, y))
                if "C" in cell:
                    hull["center"] = (x, y)
            y += 1
            continue
        if line.startswith("Slots"):
            in_slots = True
        elif line.startswith("MeshOffset="):
            hull["offset"] = tuple(float(v) for v in line.split("=", 1)[1].split(","))
        elif line.startswith("ModelPath="):
            hull["model"] = line.split("=", 1)[1].strip()
        elif line.startswith("Size="):
            hull["size"] = tuple(int(v) for v in line.split("=", 1)[1].split(","))
        elif line.startswith("Thruster="):
            hull["thrusters"].append(tuple(float(v) for v in line.split("=", 1)[1].split(",")))
    return hull


def check_hull(r, hull_path, model_path, lo, hi):
    print(f"Hull {os.path.basename(hull_path)}")
    hull = read_hull(hull_path)
    r.note(f"ModelPath {hull['model']}, MeshOffset {hull['offset']}, Size {hull['size']}")
    stem = os.path.splitext(os.path.basename(model_path))[0]
    if not hull["model"]:
        r.error("no ModelPath")
    elif os.path.basename(hull["model"].replace("\\", "/")).lower() != stem.lower():
        r.warn(f"ModelPath names {hull['model']!r}, not this model ({stem}). A ModelPath that points at no file stops "
               f"the game from loading")
    if hull["size"] and (hull["widths"] != {hull["size"][0]} or hull["rows"] != hull["size"][1]):
        r.warn(f"Size={hull['size'][0]},{hull['size'][1]} but the slot rows have {sorted(hull['widths'])} cells and "
               f"there are {hull['rows']} rows: the game logs an error for every row that differs")
    if hull["center"] is None:
        r.error("no cell carries C (for example IC): the game logs 'invalid GridCenter'")
        return
    if not hull["cells"]:
        r.error("no slots")
        return
    cx, cy = hull["center"]
    ox, oy = hull["offset"]
    gx0 = (min(x for x, _ in hull["cells"]) - cx) * 16
    gx1 = (max(x for x, _ in hull["cells"]) + 1 - cx) * 16
    gy0 = (min(y for _, y in hull["cells"]) - cy) * 16
    gy1 = (max(y for _, y in hull["cells"]) + 1 - cy) * 16
    mx0, mx1, my0, my1 = lo[0] + ox, hi[0] + ox, lo[1] + oy, hi[1] + oy
    r.note(f"slots span x {gx0:.0f}..{gx1:.0f}, y {gy0:.0f}..{gy1:.0f}; the model spans x {mx0:.0f}..{mx1:.0f}, "
           f"y {my0:.0f}..{my1:.0f} (with MeshOffset)")
    for axis, (g0, g1, m0, m1) in (("x", (gx0, gx1, mx0, mx1)), ("y", (gy0, gy1, my0, my1))):
        gsize, msize = g1 - g0, m1 - m0
        shift = (m0 + m1) / 2 - (g0 + g1) / 2
        if msize and not 0.7 <= gsize / msize <= 1.3:
            r.warn(f"the slots are {gsize:.0f} long on {axis}, the model {msize:.0f}: one is out of scale")
        if abs(shift) > 24:
            r.warn(f"the model's middle is {shift:+.0f} on {axis} from the slots' middle: move MeshOffset or the slots")
    for t in hull["thrusters"]:
        x, y, z = t[0] - ox, t[1] - oy, t[2]
        inside = lo[0] - 8 <= x <= hi[0] + 8 and lo[1] - 8 <= y <= hi[1] + 8 and lo[2] - 8 <= z <= hi[2] + 8
        line = f"thruster {t}: at model point ({x:.0f}, {y:.0f}, {z:.0f})"
        if inside:
            r.note(line)
        else:
            r.warn(line + ": off the model (x and y are model point + MeshOffset, +y toward the rear, -z up)")


def main():
    args = sys.argv[1:]
    if not args or args[0].startswith("--") or (args[-1] == "--hull"):
        raise SystemExit(__doc__)
    path = args[0]
    hull = args[args.index("--hull") + 1] if "--hull" in args else None
    for f in (path, hull):
        if f and not os.path.isfile(f):
            raise SystemExit(f"{f}: file not found")
    nodes = c.read_fbx(path)
    objects, _ = c.load(path)
    print(f"{path}")
    r = Report()
    if not objects:
        r.error("no mesh objects")
        sys.exit(1)
    check_objects(r, objects)
    objects = [o for o in objects if o["verts"]]
    if not objects:
        r.error("no mesh object has points")
        sys.exit(1)
    lo, hi = check_size(r, objects)
    check_winding(r, objects)
    check_textures(r, path, nodes)
    check_materials(r, nodes)
    if hull:
        check_hull(r, hull, path, lo, hi)
    print("ERRORS: " + str(r.errors) if r.errors else "No errors.")
    sys.exit(1 if r.errors else 0)


if __name__ == "__main__":
    main()
