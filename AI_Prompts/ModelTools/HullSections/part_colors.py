"""Top-down view of a cut model, each part flat-colored and numbered, nearest surface on top. Plain Python + Pillow.
usage: py -I part_colors.py <model.fbx> <out.png> [size]"""
import colorsys, math, os, sys
from PIL import Image, ImageDraw
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Shared"))
import check_cut_fbx as c

if len(sys.argv) < 3 or not os.path.isfile(sys.argv[1]):
    raise SystemExit(__doc__)
model, out = sys.argv[1], sys.argv[2]
S = int(sys.argv[3]) if len(sys.argv) > 3 else 900
objs, _ = c.load(model)
tris = []
for o in objs:
    pid = c.part_id(o["name"])
    pid = 0 if pid < 0 or pid > 31 else pid
    for poly in o["polygons"]:
        pts = [c.game(o["verts"][vi]) for _, vi in poly]
        for i in range(1, len(pts) - 1):
            tris.append((pid, (pts[0], pts[i], pts[i + 1])))
xs = [p[0] for _, t in tris for p in t]
ys = [p[1] for _, t in tris for p in t]
span = max(max(xs) - min(xs), max(ys) - min(ys)) * 1.06
cx, cy = (max(xs) + min(xs)) / 2, (max(ys) + min(ys)) / 2
sc = S / span
img = Image.new("RGB", (S, S), (18, 18, 24))
d = ImageDraw.Draw(img)


def color(pid):
    if pid == 0:
        return (120, 120, 128)
    h = (pid * 0.618) % 1.0
    r, g, b = colorsys.hsv_to_rgb(h, 0.65, 0.95)
    return int(r * 255), int(g * 255), int(b * 255)


for pid, t in sorted(tris, key=lambda e: -sum(p[2] for p in e[1])):  # far (positive z) first, camera at -z
    ux, uy, uz = (t[1][k] - t[0][k] for k in range(3))
    vx, vy, vz = (t[2][k] - t[0][k] for k in range(3))
    nz = ux * vy - uy * vx
    nl = math.sqrt((uy * vz - uz * vy) ** 2 + (uz * vx - ux * vz) ** 2 + nz ** 2) or 1
    shade = 0.45 + 0.55 * abs(nz / nl)
    col = tuple(int(ch * shade) for ch in color(pid))
    d.polygon([((p[0] - cx) * sc + S / 2, (p[1] - cy) * sc + S / 2) for p in t], fill=col)
centers = {}
for pid, t in tris:
    for p in t:
        centers.setdefault(pid, []).append(p)
for pid, ps in centers.items():
    if pid == 0:
        continue
    mx = sum(p[0] for p in ps) / len(ps)
    my = sum(p[1] for p in ps) / len(ps)
    x, y = (mx - cx) * sc + S / 2, (my - cy) * sc + S / 2
    d.rectangle((x - 9, y - 7, x + 9, y + 7), fill=(0, 0, 0))
    d.text((x - 6, y - 6), str(pid), fill=(255, 255, 255))
img.save(out)
print("wrote", out)
