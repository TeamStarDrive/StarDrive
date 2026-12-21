"""Top-down drawing (camera at -z, nose up) of models, each triangle flat-colored by its group and shaded by facing,
with group labels. Groups: 'objects' (the model's objects, labeled by part number) or 'pieces' (connected pieces,
labeled by index) or a json {"objects": [name per triangle]}. Quote each title=model|group argument: | is a pipe in
the shell.
usage: py -I render_top.py <out.png> <px per unit> <title>=<model.fbx>|<objects, pieces or assign.json> ..."""
import colorsys, json, math, os, sys
from PIL import Image, ImageDraw, ImageFont
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bc_lib as b

if len(sys.argv) < 4 or any("=" not in s or "|" not in s for s in sys.argv[3:]):
    raise SystemExit(__doc__)
out, ppu = sys.argv[1], float(sys.argv[2])
font = ImageFont.load_default()
panels = []
for spec in sys.argv[3:]:
    title, rest = spec.split("=", 1)
    path, mode = rest.split("|", 1)
    tris = b.triangles(path)
    if mode == "objects":
        names = [o for o, _ in tris]
    elif mode == "pieces":
        names = [None] * len(tris)
        for k, g in enumerate(b.pieces(tris)):
            for i in g: names[i] = str(k)
    else:
        names = json.load(open(mode))["objects"]
    xs = [p[0] for _, t in tris for p in t]; ys = [p[1] for _, t in tris for p in t]
    lo_x, hi_x, lo_y, hi_y = min(xs), max(xs), min(ys), max(ys)
    W, H = int((hi_x - lo_x) * ppu) + 40, int((hi_y - lo_y) * ppu) + 60
    im = Image.new("RGB", (W, H), (18, 20, 26))
    d = ImageDraw.Draw(im)
    uniq = sorted(set(names), key=lambda n: (len(n), n))
    def col(n, shade):
        if mode == "objects":
            pid = b.c.part_id(n)
            if pid == 0:
                return tuple(int(v * shade) for v in (150, 150, 150))
            h = (pid * 0.618) % 1.0
        elif mode == "pieces":
            h = (int(n) * 0.618) % 1.0
        else:
            if n.startswith("00_"):
                return tuple(int(v * shade) for v in (150, 150, 150))
            h = (b.c.part_id(n) * 0.618) % 1.0
        r, g, bl = colorsys.hsv_to_rgb(h, 0.65, 0.95)
        return (int(r * 255 * shade), int(g * 255 * shade), int(bl * 255 * shade))
    order = sorted(range(len(tris)), key=lambda i: -sum(p[2] for p in tris[i][1]))
    lab = {}
    for i in order:
        t = tris[i][1]
        u = [t[1][j] - t[0][j] for j in range(3)]; v = [t[2][j] - t[0][j] for j in range(3)]
        n = (u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0])
        ln = math.sqrt(sum(x * x for x in n)) or 1
        shade = 0.45 + 0.55 * abs(n[2] / ln)
        poly = [((p[0] - lo_x) * ppu + 20, (p[1] - lo_y) * ppu + 40) for p in t]
        d.polygon(poly, fill=col(names[i], shade))
    vis = {}
    for i in order:
        t = tris[i][1]
        vis.setdefault(names[i], []).append(((sum(p[0] for p in t) / 3 - lo_x) * ppu + 20, (sum(p[1] for p in t) / 3 - lo_y) * ppu + 40, -sum(p[2] for p in t)))
    for n, pts in vis.items():
        top = sorted(pts, key=lambda q: q[2])[len(pts) // 2:]
        x = sum(q[0] for q in top) / len(top); y = sum(q[1] for q in top) / len(top)
        label = str(b.c.part_id(n)) if mode != "pieces" else n
        d.text((x - 4, y - 5), label, fill=(255, 255, 255), font=font, stroke_width=2, stroke_fill=(0, 0, 0))
    d.text((8, 8), title, fill=(230, 230, 230), font=font)
    panels.append(im)
H = max(p.height for p in panels); W = sum(p.width for p in panels) + 10 * (len(panels) - 1)
sheet = Image.new("RGB", (W, H), (40, 40, 46))
x = 0
for p in panels:
    sheet.paste(p, (x, 0)); x += p.width + 10
sheet.save(out)
print(out, sheet.size)