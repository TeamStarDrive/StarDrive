"""Checks empire color masks (tint maps) the way StarDrive BlackBox finds and reads them.

Usage:  py -I check_mask.py <model.fbx or color map .dds>... [--lift-file <HullPaintLift.yaml>]...

A mask sits next to a model's color map, named after it: <name>_d.dds -> <name>_t.dds, with any digits after the
d kept (ship13_d_0.dds -> ship13_t_0.dds, ship14_d2.dds -> ship14_t2.dds), or <name>-Diffuse.dds -> <name>-Tint.dds,
in any letter case. The game reads only the mask's red channel: 0 leaves the hull as it is, 255 paints it fully in
the owner's color, and from 128 up the texel loses its own hue.
For every color map of a model (each material's): whether its name can have a mask and whether the mask is there;
the mask as check_dds.py sees it; the share of the texture each red level marks; color in green or blue (ignored by
the game); marked texels on lit glow in that material's glow map; the paint's lightness as the game measures it when
the model loads; and the lift the HullPaintLift.yaml files give the mask (pass the base game's file, then the
mod's; default 0.85).
A color map with no mask, or a name that cannot have one, is a WARN: that part is never painted, which can be meant.
Needs Pillow: pip install pillow (not with --user: python -I skips per-user packages). Exit code 1 when any ERROR is
found (a mask that is there but broken, or a file not found).
"""
import os
import re
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Shared"))
import check_dds  # noqa: E402

try:
    from PIL import Image
except ImportError:
    raise SystemExit("check_mask.py needs Pillow: pip install pillow (not with --user: python -I skips per-user packages)")

DIFFUSE_SUFFIX = re.compile(r"_d(\d*(?:_\d+)?)(\.[^./\\]+)$", re.IGNORECASE)
DIFFUSE_WORD = re.compile(r"-Diffuse(\.[^./\\]+)$", re.IGNORECASE)
UNUSED_TEXEL_LUMINANCE = 0.02
DEFAULT_LIFT = 0.85
MAX_LIFT = 0.95


def mask_file_of(diffuse):
    """the game's MeshInterface.TintMapFileOf"""
    if DIFFUSE_SUFFIX.search(diffuse):
        return DIFFUSE_SUFFIX.sub(r"_t\1\2", diffuse)
    if DIFFUSE_WORD.search(diffuse):
        return DIFFUSE_WORD.sub(r"-Tint\1", diffuse)
    return None


def linear(c):
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def cbrt(x):
    return x ** (1.0 / 3.0) if x >= 0 else -((-x) ** (1.0 / 3.0))


def oklab_of_linear(r, g, b):
    l_ = cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b)
    m_ = cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b)
    s_ = cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b)
    return (0.2104542553 * l_ + 0.7936177850 * m_ - 0.0040720468 * s_,
            1.9779984951 * l_ - 2.4285922050 * m_ + 0.4505937099 * s_,
            0.0259040371 * l_ + 0.7827717662 * m_ - 0.8086757660 * s_)


LINEAR_OF_BYTE = [linear(i / 255.0) for i in range(256)]


def lightness_of_bytes(r, g, b):
    return oklab_of_linear(LINEAR_OF_BYTE[r], LINEAR_OF_BYTE[g], LINEAR_OF_BYTE[b])[0]


def load_rgba(path):
    im = Image.open(path)
    im.load()
    return im.convert("RGBA")


def paint_lightness(diffuse, mask):
    """the game's MeshInterface.MeasurePaintLightness: the paint's average OKLab lightness, weighted as the shader
    grays it, over every 8th texel of the mask, skipping the diffuse's near-black unused space; 0 when nothing counts"""
    paint, pw, ph = diffuse.load(), diffuse.width, diffuse.height
    m, w, h = mask.load(), mask.width, mask.height
    total = weight = 0.0
    for y in range(3, h, 8):
        for x in range(3, w, 8):
            grayed = min(1.0, m[x, y][0] * 2.0 / 255.0)
            if grayed <= 0.0:
                continue
            r, g, b, _ = paint[x * pw // w, y * ph // h]
            if (0.3 * r + 0.59 * g + 0.11 * b) / 255.0 <= UNUSED_TEXEL_LUMINANCE:
                continue
            total += lightness_of_bytes(r, g, b) * grayed
            weight += grayed
    return total / weight if weight > 0 else 0.0


def lift_value(text, where, warn):
    """a lift as the game takes it: a plain number from 0 to 0.95, anything else ignored"""
    try:
        v = float(text)
    except ValueError:
        v = None
    if v is None or not 0.0 <= v <= MAX_LIFT:
        warn(f"{where}: '{text}' is not a lift between 0 and {MAX_LIFT}; the game ignores it")
        return None
    return v


def read_lifts(files, warn=print):
    """HullPaintLift.yaml files read as the game reads them, the later ones merged over the earlier"""
    default, shares = DEFAULT_LIFT, {}
    for path in files:
        if not os.path.isfile(path):
            warn(f"{path}: file not found, skipped")
            continue
        in_maps = False
        for raw in open(path, encoding="utf-8-sig"):
            line = raw.split("#", 1)[0].rstrip()
            if not line.strip() or ":" not in line:
                continue
            key, value = line.rsplit(":", 1)
            key, value = key.strip(), value.strip()
            if not raw.startswith((" ", "\t")):
                in_maps = key == "TintMaps"
                if key == "Default" and value:
                    v = lift_value(value, f"{os.path.basename(path)} Default", warn)
                    if v is not None:
                        default = v
                continue
            if not in_maps:
                continue
            quoted = key[:1] in "'\"" and key[-1:] == key[:1] and len(key) > 1
            name = key[1:-1] if quoted else key
            if not quoted and name[:1].isdigit():
                warn(f"{os.path.basename(path)}: '{key}' starts with a digit and is not quoted; the game ignores it")
                continue
            v = lift_value(value, f"{os.path.basename(path)} {name}", warn)
            if v is not None:
                shares[name.lower()] = v
    return default, shares


def textures_of_model(path):
    """each material's color map and glow map, with the paths the game would load"""
    import check_cut_fbx as c
    nodes = c.read_fbx(path)
    names = {}
    for t in c.find(nodes, "Texture"):
        rel = c.child(t, "RelativeFilename")
        fn = c.child(t, "FileName")
        rel = c.text(rel["props"][0]) if rel else ""
        fn = c.text(fn["props"][0]) if fn else ""
        names[t["props"][0]] = rel or os.path.basename(fn.replace("\\", "/"))
    by_material = {}
    for conn in c.find(nodes, "Connections"):
        for cc in conn["children"]:
            if c.text(cc["props"][0]) == "OP" and cc["props"][1] in names:
                by_material.setdefault(cc["props"][2], {})[c.text(cc["props"][3])] = names[cc["props"][1]]
    folder = os.path.dirname(os.path.abspath(path))
    pairs, seen = [], set()
    for slots in by_material.values():
        diffuse = slots.get("DiffuseColor")
        if not diffuse:
            continue
        diffuse = os.path.normpath(os.path.join(folder, diffuse))
        if diffuse in seen:
            continue
        seen.add(diffuse)
        glow = slots.get("EmissiveColor")
        pairs.append((diffuse, os.path.normpath(os.path.join(folder, glow)) if glow else None))
    return pairs


def check(diffuse_path, glow_path, lifts):
    errors = 0
    print(f"{diffuse_path}")
    if not os.path.isfile(diffuse_path):
        print("  ERROR the color map itself is not there")
        return 1
    mask_path = mask_file_of(diffuse_path)
    if mask_path is None:
        print("  WARN  this color map's name cannot have a mask, so it is never painted: name it <name>_d.dds "
              "(or _d2, _d_0 ...) or <name>-Diffuse.dds, and point the model at the new name")
        return 0
    if not os.path.isfile(mask_path):
        print(f"  WARN  no mask at {os.path.basename(mask_path)}: this part of the model is never painted")
        return 0
    print(f"  mask {os.path.basename(mask_path)}")
    e, w, n, summary = check_dds.check(mask_path, fix=False)
    print(f"    {summary}")
    for x in e:
        print(f"  ERROR {x}")
        errors += 1
    for x in w:
        print(f"  WARN  {x}")
    if e:
        return errors
    try:
        mask = load_rgba(mask_path)
        diffuse = load_rgba(diffuse_path)
    except Exception as ex:
        print(f"  ERROR Pillow cannot read the mask or the color map ({ex}): save them as DXT1 .dds")
        return errors + 1
    is_dxt1 = " DXT1," in summary
    raw = mask.tobytes()
    data = [tuple(raw[i:i + 4]) for i in range(0, len(raw), 4)]
    total = len(data)
    levels = {}
    colored = alpha = 0
    for r, g, b, a in data:
        levels[r] = levels.get(r, 0) + 1
        if abs(r - g) > 8 or abs(r - b) > 8:
            colored += 1
        if a < 255:
            alpha += 1
    marked = total - levels.get(0, 0)
    print(f"  {mask.width}x{mask.height} (color map {diffuse.width}x{diffuse.height}): {marked / total:.1%} of the texture marked")
    if marked == 0:
        print("  ERROR the red channel is 0 everywhere: nothing is painted")
        errors += 1
    top = sorted(((count, r) for r, count in levels.items() if r > 0), reverse=True)[:6]
    if top:
        print("  red levels marking the most texture: " + ", ".join(f"{r} ({count / total:.1%})" for count, r in top))
        half = sum(count for r, count in levels.items() if 0 < r < 128)
        if half:
            print(f"  {half / total:.1%} of the texture is marked below 128 and keeps part of its own hue")
    if colored > total * 0.01:
        print(f"  WARN  {colored / total:.1%} of the mask has green or blue apart from red: the game reads only red; "
              "make the mask gray")
    if alpha and not is_dxt1:
        print(f"  WARN  {alpha / total:.1%} of the mask is not fully opaque: the game multiplies a decoded texture by "
              "its alpha, which weakens the mask")
    if glow_path and os.path.isfile(glow_path):
        glow = load_rgba(glow_path).resize(mask.size).tobytes()
        lit = sum(1 for k, (r, _, _, _) in enumerate(data)
                  if r > 0 and (0.3 * glow[4 * k] + 0.59 * glow[4 * k + 1] + 0.11 * glow[4 * k + 2]) > 64)
        if lit > marked * 0.02:
            print(f"  WARN  {lit / max(marked, 1):.1%} of the marked texels glow in {os.path.basename(glow_path)}: "
                  "leave lit windows and lights out of the mask, so they keep their own color under the glow")
    pl = paint_lightness(diffuse, mask)
    default, shares = lifts
    lift = shares.get(os.path.basename(mask_path).lower(), default)
    print(f"  paint lightness {pl:.3f} as the game measures it" + (" (under 0.01: no lift)" if pl < 0.01 else "")
          + f"; lift {lift:.2f}" + (" from HullPaintLift.yaml" if os.path.basename(mask_path).lower() in shares else
                                    " (the default)"))
    return errors


def main():
    args = sys.argv[1:]
    lift_files = [args[i + 1] for i, a in enumerate(args) if a == "--lift-file" and i + 1 < len(args)]
    inputs = [a for i, a in enumerate(args) if not a.startswith("--") and (i == 0 or args[i - 1] != "--lift-file")]
    if not inputs:
        raise SystemExit(__doc__)
    lifts = read_lifts(lift_files, warn=lambda text: print(f"WARN  {text}"))
    errors = 0
    for path in inputs:
        if not os.path.isfile(path):
            print(f"{path}\n  ERROR file not found")
            errors += 1
        elif path.lower().endswith(".fbx"):
            pairs = textures_of_model(path)
            if not pairs:
                print(f"{path}\n  WARN  the model has no color map (DiffuseColor), so it cannot have a mask")
            for diffuse, glow in pairs:
                errors += check(diffuse, glow, lifts)
        else:
            errors += check(path, None, lifts)
    sys.exit(1 if errors else 0)


if __name__ == "__main__":
    main()
