"""Sets a model's SpecularFactor (its shine) in a binary FBX, for every material or one.

Usage:  py -I set_spec_factor.py <model.fbx> <value> [--material <name>]

The game's highlight power is 16 + 48 f and its strength 6 f; a value of 0 counts as unset (strength 1 at power 16).
Blender caps SpecularFactor at 0.5 on export, so a model whose original was higher comes back duller from Blender:
set it back to the original's value with this. check_model.py prints each material's value; --material sets only
the material of that name. Everything else is copied byte for byte. The first run keeps the original as
<model>.fbx.bak; a .bak already there (from fix_blender_fbx.py, say) is left as it is.
"""
import os
import shutil
import struct
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from fix_blender_fbx import parse, write, walk, string_prop  # noqa: E402

args = sys.argv[1:]
material = args[args.index("--material") + 1] if "--material" in args and args.index("--material") + 1 < len(args) else None
if "--material" in args and material is None:
    raise SystemExit(__doc__)
plain = [a for i, a in enumerate(args) if not a.startswith("--") and (i == 0 or args[i - 1] != "--material")]
if len(plain) != 2:
    raise SystemExit(__doc__)
path = plain[0]
try:
    value = float(plain[1])
except ValueError:
    raise SystemExit(f"{plain[1]!r} is not a number")
if not os.path.isfile(path):
    raise SystemExit(f"{path}: file not found")
data = open(path, "rb").read()
version, wide, top, tail = parse(data)
if write(version, wide, top, tail[:16]) != data:
    raise SystemExit(f"{path}: this file does not round-trip through the FBX writer; nothing changed")
changed = 0
for n in walk(top):
    if n.name != b"Material":
        continue
    name = string_prop(n.props[1]).split("\x00")[0] if len(n.props) > 1 else ""
    if material is not None and name != material:
        continue
    for p70 in n.children:
        if p70.name == b"Properties70":
            for p in p70.children:
                if p.props and string_prop(p.props[0]) == "SpecularFactor" and p.props[4][:1] == b"D":
                    old = struct.unpack("<d", p.props[4][1:9])[0]
                    p.props[4] = b"D" + struct.pack("<d", value)
                    print(f"{name}: SpecularFactor {old:.4f} -> {value:.4f}")
                    changed += 1
if not changed:
    raise SystemExit(f"{path}: no {'material ' + repr(material) + ' with a' if material else 'material has a'} "
                     f"SpecularFactor; nothing changed")
if not os.path.exists(path + ".bak"):
    shutil.copy2(path, path + ".bak")
open(path, "wb").write(write(version, wide, top, tail[:16]))
