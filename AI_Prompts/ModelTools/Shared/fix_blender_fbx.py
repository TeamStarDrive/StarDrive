"""Fix a binary FBX exported straight from Blender so the game loads its textures.

    py -I fix_blender_fbx.py <model.fbx> [--check] [--texture-folder <folder>]

- Texture RelativeFilename -> bare file name (the game prepends the FBX folder; an absolute path fails to load).
  With --texture-folder, for textures shared from another model folder: a texture not next to the model but found
  in <folder> becomes <folder>\<file name>, for example --texture-folder ..\Battleship as the base game's Terran
  hulls use; a texture next to the model stays its own.
- A texture missing next to the FBX whose .dds is there (a mesh built from the work-folder OBJs points at the PNGs)
  -> the .dds, in RelativeFilename and FileName both. A texture with neither is reported.
- The specular texture connection SpecularFactor -> SpecularColor (the game reads the spec map from SpecularColor).
Everything else is copied byte for byte. The first run that changes the file keeps the original as <model>.fbx.bak;
a .bak already there is left as it is. --check only reports.
"""
import os, shutil, struct, sys

SENTINEL_32 = 13
SENTINEL_64 = 25


class Node:
    def __init__(self, name, props, children, has_sentinel):
        self.name, self.props, self.children, self.has_sentinel = name, props, children, has_sentinel


def parse(data):
    version = struct.unpack_from("<I", data, 23)[0]
    wide = version >= 7500
    hdr = 25 if wide else 13

    def prop_end(p):
        t = chr(data[p])
        size = {"Y": 2, "C": 1, "I": 4, "F": 4, "D": 8, "L": 8}.get(t)
        if size:
            return p + 1 + size
        if t in "SR":
            return p + 5 + struct.unpack_from("<I", data, p + 1)[0]
        if t in "fdlib":
            return p + 13 + struct.unpack_from("<I", data, p + 9)[0]
        raise ValueError(f"property type {t!r} at {p}")

    def node(p):
        if wide:
            end, nprops, plen = struct.unpack_from("<QQQ", data, p)
            p += 24
        else:
            end, nprops, plen = struct.unpack_from("<III", data, p)
            p += 12
        nlen = data[p]
        name = data[p + 1:p + 1 + nlen]
        p += 1 + nlen
        if end == 0:
            return None, p
        props = []
        for _ in range(nprops):
            q = prop_end(p)
            props.append(data[p:q])
            p = q
        children = []
        while end - p > hdr:
            c, p = node(p)
            children.append(c)
        has_sentinel = end - p == hdr
        assert end - p in (0, hdr), f"node {name} ends unexpectedly"
        return Node(name, props, children, has_sentinel), end

    p = 27
    top = []
    while True:
        n, p = node(p)
        if n is None:
            break
        top.append(n)
    return version, wide, top, data[p:]


def write(version, wide, top, footer_id):
    hdr = SENTINEL_64 if wide else SENTINEL_32
    out = bytearray(b"Kaydara FBX Binary  \x00\x1a\x00" + struct.pack("<I", version))

    def emit(n):
        start = len(out)
        out.extend(b"\0" * (24 if wide else 12))
        out.append(len(n.name))
        out.extend(n.name)
        props = b"".join(n.props)
        out.extend(props)
        for c in n.children:
            emit(c)
        if n.has_sentinel:
            out.extend(b"\0" * hdr)
        fmt = "<QQQ" if wide else "<III"
        struct.pack_into(fmt, out, start, len(out), len(n.props), len(props))

    for n in top:
        emit(n)
    out.extend(b"\0" * hdr)
    out.extend(footer_id)
    out.extend(b"\0" * 4)
    ofs = len(out) & 0x0F
    pad = ((ofs + 15) & ~0x0F) - ofs
    out.extend(b"\0" * (pad or 16))
    out.extend(struct.pack("<I", version))
    out.extend(b"\0" * 120)
    out.extend(b"\xf8\x5a\x8c\x6a\xde\xf5\xd9\x7e\xec\xe9\x0c\xe3\x75\x8f\x29\x0b")
    return bytes(out)


def string_prop(raw):
    return raw[5:].decode("utf-8", "replace") if raw[:1] == b"S" else None


def make_string(s):
    b = s.encode("utf-8")
    return b"S" + struct.pack("<I", len(b)) + b


def walk(nodes):
    for n in nodes:
        yield n
        yield from walk(n.children)


def fix(nodes, log, folder, texture_folder=""):
    changes = 0
    shared_dir = os.path.normpath(os.path.join(folder, texture_folder)) if texture_folder else None
    for n in walk(nodes):
        if n.name in (b"Texture", b"Video"):
            for c in n.children:
                if c.name == b"RelativeFilename" and c.props:
                    rel = string_prop(c.props[0])
                    base = os.path.basename(rel.replace("\\", "/"))
                    dds = os.path.splitext(base)[0] + ".dds"
                    # a texture next to the model stays its own; only one found in the shared folder points there
                    found = None
                    for name in (base, dds):
                        for where, prefix in ((folder, ""), (shared_dir, texture_folder + "\\")):
                            if found is None and where and os.path.exists(os.path.join(where, name)):
                                found = (where, prefix, name)
                    if found is None:
                        log(f"  WARNING {n.name.decode()} texture {base!r} is not in {folder}"
                            + (f" or {shared_dir}" if shared_dir else "") + " and has no .dds there")
                        where, prefix = folder, ""
                    else:
                        where, prefix, name = found
                        if name != base:
                            base = name
                            for f in n.children:
                                if f.name in (b"FileName", b"Filename") and f.props:
                                    log(f"  {n.name.decode()} {f.name.decode()} {string_prop(f.props[0])!r} -> the .dds")
                                    f.props[0] = make_string(os.path.join(where, name))
                                    changes += 1
                    wanted = prefix + base
                    if rel != wanted:
                        log(f"  {n.name.decode()} RelativeFilename {rel!r} -> {wanted!r}")
                        c.props[0] = make_string(wanted)
                        changes += 1
        if n.name == b"C" and len(n.props) == 4 and string_prop(n.props[0]) == "OP" \
                and string_prop(n.props[3]) == "SpecularFactor":
            log("  texture connection SpecularFactor -> SpecularColor")
            n.props[3] = make_string("SpecularColor")
            changes += 1
    return changes


def main():
    if len(sys.argv) < 2 or sys.argv[1].startswith("--") or "--texture-folder" == sys.argv[-1]:
        raise SystemExit(__doc__)
    path = sys.argv[1]
    if not os.path.isfile(path):
        raise SystemExit(f"{path}: file not found")
    check = "--check" in sys.argv
    # --texture-folder ..\Battleship: textures that sit in another model folder, as the vanilla Terran hulls share theirs
    texture_folder = sys.argv[sys.argv.index("--texture-folder") + 1] if "--texture-folder" in sys.argv else ""
    data = open(path, "rb").read()
    assert data[:21] == b"Kaydara FBX Binary  \x00", "not a binary FBX"
    version, wide, top, tail = parse(data)
    footer_id = tail[:16]
    rebuilt = write(version, wide, top, footer_id)
    if rebuilt != data:
        raise SystemExit(f"{path}: the writer does not reproduce the file byte for byte; not touching it")
    changes = fix(top, print, os.path.dirname(os.path.abspath(path)), texture_folder)
    if not changes:
        print(f"{os.path.basename(path)}: nothing to fix")
        return
    if check:
        print(f"{os.path.basename(path)}: {changes} fixes needed (--check, file untouched)")
        return
    kept = not os.path.exists(path + ".bak")
    if kept:
        shutil.copyfile(path, path + ".bak")
    open(path, "wb").write(write(version, wide, top, footer_id))
    print(f"{os.path.basename(path)}: {changes} fixes written, " + (f"original kept as {os.path.basename(path)}.bak" if kept
          else f"the {os.path.basename(path)}.bak already there kept as it is"))


if __name__ == "__main__":
    main()
