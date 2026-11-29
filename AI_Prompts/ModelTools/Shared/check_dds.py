"""Checks DDS textures the way StarDrive BlackBox loads them, and fixes a bad header.

Usage:  py -I check_dds.py <texture.dds>... [--fix-header]

Per file: size, format, mip levels, and whether the game keeps it compressed on the GPU.
- ERROR: not a DDS, a DX10 header (how most tools save BC4, BC5 and BC7) or another format the game does not read
  (it refuses the file), or less image data than the top level needs (refused too).
- WARN: not DXT1 (the game decodes it to 32 bits a texel, eight times the memory of DXT1, and multiplies RGB by
  alpha), sides not a multiple of 4 (decoded too), or a header whose size field is wrong (Pillow writes a pitch
  there; older game builds crashed on it).
- Notes: mip levels (the game reads the top level only) and sides that are not a power of two.
--fix-header writes the right size field and clears the RGB bit count Pillow sets, keeping the original as <file>.bak
when no .bak is there yet.
Plain Python, no packages; exit code 1 when any ERROR is found.
"""
import os
import shutil
import struct
import sys

DDSD_MIPMAPCOUNT = 0x20000
DDSD_LINEARSIZE = 0x80000
DDPF_FOURCC = 0x4
BLOCK_BYTES = {b"DXT1": 8, b"DXT2": 16, b"DXT3": 16, b"DXT4": 16, b"DXT5": 16, b"ATI1": 8, b"ATI2": 16, b"RXGB": 16}
FLOAT_TEXEL_BYTES = {36: 8, 111: 2, 112: 4, 113: 8, 114: 4, 115: 8, 116: 16}  # numeric FourCCs the game also reads


def check(path, fix):
    if not os.path.isfile(path):
        return ["file not found"], [], [], None
    data = bytearray(open(path, "rb").read())
    errors, warns, notes = [], [], []
    if len(data) < 128 or data[:4] != b"DDS " or struct.unpack_from("<I", data, 4)[0] != 124:
        return [f"not a DDS file"], [], [], None
    flags, height, width, size_field, depth, mips = struct.unpack_from("<IIIIII", data, 8)
    pf_flags, fourcc, bit_count = struct.unpack_from("<I4sI", data, 80)
    mips = mips if flags & DDSD_MIPMAPCOUNT and mips > 0 else 1
    data_start = 128
    if pf_flags & DDPF_FOURCC:
        fmt = fourcc.decode("ascii", "replace")
        if fourcc == b"DX10":
            errors.append("DX10 header (BC4/BC5/BC7 or another newer format): the game cannot read it; save as DXT1")
            return errors, warns, notes, f"{width}x{height} {fmt}"
        block = BLOCK_BYTES.get(fourcc)
        texel = FLOAT_TEXEL_BYTES.get(struct.unpack("<I", fourcc)[0])
        if block is not None:
            base = max(1, (width + 3) // 4) * max(1, (height + 3) // 4) * block
        elif texel is not None:
            fmt = f"float format {struct.unpack('<I', fourcc)[0]}"
            base = width * height * texel
        else:
            errors.append(f"format {fmt!r} is not one the game reads: it refuses the file; save as DXT1")
            return errors, warns, notes, f"{width}x{height} {fmt}"
    else:
        fmt = f"uncompressed {bit_count}-bit"
        base = width * height * bit_count // 8
    have = len(data) - data_start
    if have < base:
        errors.append(f"holds {have} bytes of image data, the {width}x{height} top level needs {base}: the game refuses it")
    if fmt != "DXT1":
        warns.append(f"{fmt}: the game decodes it to 32 bits a texel ({width * height * 4 // 1024} KB on the GPU); "
                     f"DXT1 would stay compressed ({width * height // 2 // 1024} KB)")
    if width % 4 or height % 4:
        warns.append(f"sides {width}x{height} are not multiples of 4: the game decodes it instead of keeping it compressed")
    if width & (width - 1) or height & (height - 1):
        notes.append("sides are not powers of two")
    if mips > 1:
        notes.append(f"{mips} mip levels: the game reads only the top level, the rest is wasted file size")
    bad_size = flags & DDSD_LINEARSIZE and pf_flags & DDPF_FOURCC and size_field != base
    bad_bits = pf_flags & DDPF_FOURCC and bit_count != 0
    if bad_size:
        warns.append(f"header size field is {size_field}, the top level is {base} bytes (Pillow writes a pitch "
                     f"there; older game builds crashed on it): run with --fix-header")
    if bad_bits:
        notes.append(f"header RGB bit count is {bit_count} for a compressed format (Pillow writes 24): --fix-header clears it")
    if fix and (bad_size or bad_bits):
        if not os.path.exists(path + ".bak"):
            shutil.copy2(path, path + ".bak")
        if bad_size:
            struct.pack_into("<I", data, 20, base)
        if bad_bits:
            struct.pack_into("<I", data, 88, 0)
        open(path, "wb").write(data)
        notes.append("header fixed, original kept as .bak (a .bak already there is left as it is)")
    return errors, warns, notes, f"{width}x{height} {fmt}, {mips} level{'s' if mips > 1 else ''}"


def main():
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    if not args:
        raise SystemExit(__doc__)
    fix = "--fix-header" in sys.argv
    failed = False
    for path in args:
        errors, warns, notes, summary = check(path, fix)
        print(f"{path}: {summary or ''}")
        for e in errors:
            print(f"  ERROR {e}")
        for w in warns:
            print(f"  WARN  {w}")
        for n in notes:
            print(f"  note  {n}")
        failed |= bool(errors)
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
