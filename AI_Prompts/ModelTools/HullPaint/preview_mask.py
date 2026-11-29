"""Previews an empire color mask: paints a model's color map in empire colors with the game's own paint formula.

Usage:  py -I preview_mask.py <color map .dds> --out <preview.png> [--color R,G,B]... [--mask <mask.dds>]
                              [--lift <0..0.95> | --lift-file <HullPaintLift.yaml>...] [--size <pixels>]

Draws, side by side in texture space: the color map, the mask, and the color map painted in each --color
(0-255 each; default a red, a green and a blue). The paint follows game/Content/Effects/MeshLighting.fx: the red
channel marks how much is painted, the texel keeps its own OKLab lightness lifted toward the color's (the lift
from --lift, or from the HullPaintLift.yaml files given base game first, default 0.85), and takes the color's hue
at the strength the mask gives. There is no
lighting, glow or spec here: look at the ship in game for those. The mask defaults to the one the game would find
next to the color map. --size is the width of each panel (default 768).
Needs Pillow: pip install pillow (not with --user: python -I skips per-user packages).
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import check_mask as cm  # noqa: E402
from PIL import Image  # noqa: E402

DEFAULT_COLORS = [(200, 40, 40), (40, 170, 60), (40, 90, 210)]


def srgb(c):
    return c * 12.92 if c <= 0.0031308 else 1.055 * c ** (1.0 / 2.4) - 0.055


def linear_of_oklab(L, a, b):
    l_ = L + 0.3963377774 * a + 0.2158037573 * b
    m_ = L - 0.1055613458 * a - 0.0638541728 * b
    s_ = L - 0.0894841775 * a - 1.2914855480 * b
    l_, m_, s_ = l_ ** 3, m_ ** 3, s_ ** 3
    return (4.0767416621 * l_ - 3.3077115913 * m_ + 0.2309699292 * s_,
            -1.2684380046 * l_ + 2.6097574011 * m_ - 0.3413193965 * s_,
            -0.0041960863 * l_ - 0.7034186147 * m_ + 1.7076147010 * s_)


def shown_chroma(lightness, hue, chroma):
    """the shader's PaintAt search: the most of the color's chroma the screen shows at this lightness"""
    shown = 0.0
    for i in range(7):
        tried = shown + chroma * 2.0 ** (-1 - i)
        c = linear_of_oklab(lightness, hue[0] * tried, hue[1] * tried)
        if min(c) >= 0.0 and max(c) <= 1.0:
            shown = tried
    return shown


class Paint:
    def __init__(self, color, paint_lightness, lift):
        r, g, b = (cm.LINEAR_OF_BYTE[v] for v in color)
        self.L, a, bb = cm.oklab_of_linear(r, g, b)
        chroma = math.hypot(a, bb)
        self.hue = (a / chroma, bb / chroma) if chroma > 0.0001 else (0.0, 0.0)
        self.chroma = chroma
        pl = paint_lightness if paint_lightness >= 0.01 else 1.0
        target = lift * self.L
        self.k = math.log(1.0 - target) / math.log(1.0 - pl) if target > pl else 1.0
        self.done = {}

    def texel(self, r, g, b, red):
        """MeshLighting.fx's tint map paint for one texel, cached by its inputs (8-bit texels repeat a lot)"""
        key = (r, g, b, red)
        out = self.done.get(key)
        if out is None:
            out = self.done[key] = self.paint(r, g, b, red)
        return out

    def paint(self, r, g, b, red):
        paint = red / 255.0
        if paint <= 0.0:
            return r, g, b
        grayed = min(1.0, paint * 2.0)
        lightness = min(1.0, max(0.0, cm.lightness_of_bytes(r, g, b)))
        lightness += ((1.0 - (1.0 - lightness) ** self.k) - lightness) * grayed
        shown = shown_chroma(lightness, self.hue, self.chroma)
        s = shown * max(paint, 0.0) ** 0.6
        c = linear_of_oklab(lightness, self.hue[0] * s, self.hue[1] * s)
        c = [srgb(min(1.0, max(0.0, v))) * 255.0 for v in c]
        return (round(r + (c[0] - r) * grayed), round(g + (c[1] - g) * grayed), round(b + (c[2] - b) * grayed))


def main():
    args = sys.argv[1:]
    if not args or args[0].startswith("--") or "--out" not in args:
        raise SystemExit(__doc__)

    def opt(name, default=None):
        return args[args.index(name) + 1] if name in args else default

    if any(args[i] in ("--out", "--mask", "--lift", "--lift-file", "--size", "--color") for i in (len(args) - 1,)):
        raise SystemExit(__doc__)
    diffuse_path = args[0]
    if not os.path.isfile(diffuse_path):
        raise SystemExit(f"{diffuse_path}: file not found")
    mask_path = opt("--mask") or cm.mask_file_of(diffuse_path)
    if not mask_path or not os.path.isfile(mask_path):
        raise SystemExit(f"no mask found for {diffuse_path}; pass --mask")
    try:
        colors = [tuple(int(v) for v in args[i + 1].split(",")) for i, a in enumerate(args) if a == "--color"] or DEFAULT_COLORS
        if any(len(c) != 3 or not all(0 <= v <= 255 for v in c) for c in colors):
            raise ValueError
    except ValueError:
        raise SystemExit("--color takes R,G,B with each from 0 to 255")
    lift_files = [args[i + 1] for i, a in enumerate(args) if a == "--lift-file"]
    default, shares = cm.read_lifts(lift_files, warn=lambda text: print(f"WARN  {text}"))
    try:
        lift = float(opt("--lift", shares.get(os.path.basename(mask_path).lower(), default)))
        width = int(opt("--size", 768))
    except ValueError:
        raise SystemExit("--lift takes a number and --size a whole number")
    if not 0.0 <= lift <= cm.MAX_LIFT:
        raise SystemExit(f"--lift must be from 0 to {cm.MAX_LIFT}, as in HullPaintLift.yaml")
    if width < 16:
        raise SystemExit("--size must be at least 16 pixels")

    try:
        diffuse_full = cm.load_rgba(diffuse_path)
        mask_full = cm.load_rgba(mask_path)
    except Exception as ex:
        raise SystemExit(f"Pillow cannot read the color map or the mask ({ex}): save them as DXT1 .dds")
    pl = cm.paint_lightness(diffuse_full, mask_full)
    height = max(1, round(width * diffuse_full.height / diffuse_full.width))
    diffuse = diffuse_full.resize((width, height), Image.BILINEAR).convert("RGB")
    mask = mask_full.resize((width, height), Image.BILINEAR)
    reds = mask.tobytes()[0::4]
    rgb = diffuse.tobytes()
    texels = [tuple(rgb[i:i + 3]) for i in range(0, len(rgb), 3)]

    panels = [diffuse, mask.convert("L").convert("RGB")]
    for color in colors:
        painter = Paint(color, pl, lift)
        out = Image.new("RGB", (width, height))
        out.putdata([painter.texel(r, g, b, red) for (r, g, b), red in zip(texels, reds)])
        panels.append(out)
    sheet = Image.new("RGB", (width * len(panels) + 8 * (len(panels) - 1), height), (24, 24, 28))
    for i, p in enumerate(panels):
        sheet.paste(p, (i * (width + 8), 0))
    sheet.save(opt("--out"))
    print(f"{opt('--out')}: color map, mask, then {', '.join(str(c) for c in colors)}; "
          f"paint lightness {pl:.3f}, lift {lift:.2f}")


if __name__ == "__main__":
    main()
