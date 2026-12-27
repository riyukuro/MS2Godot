#!/usr/bin/env python3
"""The GodotSharp.dll an export ships is the engine's own, not the stock package's:

    python3 -I tools/release/godotsharp-check.py <GodotSharp.dll of the engine> <export folder or .apk>

Compared by module id (MVID): the compiler makes a new one for every other source, and the ReadyToRun image an export ships
keeps the one of the file it was compiled from, where the bytes differ. An Android package holds one dll per processor type;
every one must match. Exit code: 0 when they do, 1 when one does not or none is there, 2 for a wrong call."""
import os
import struct
import sys
import uuid
import zipfile

NAME = "GodotSharp.dll"


def mvid(b):
    """The module id of a managed dll: the first GUID of its metadata's #GUID stream (ECMA-335 II.24-25)."""
    u16 = lambda at: struct.unpack_from("<H", b, at)[0]
    u32 = lambda at: struct.unpack_from("<I", b, at)[0]
    try:
        pe = u32(0x3C)
        if b[:2] != b"MZ" or b[pe:pe + 4] != b"PE\0\0":
            raise ValueError("not a dll")
        opt = pe + 24
        sections = opt + u16(pe + 20)
        dirs = opt + (96 if u16(opt) == 0x10B else 112)

        def at(rva):
            for i in range(u16(pe + 6)):
                size, start, raw_size, raw = struct.unpack_from("<4I", b, sections + i * 40 + 8)
                if start <= rva < start + max(size, raw_size):
                    return rva - start + raw
            raise ValueError("address outside the sections")

        cli = u32(dirs + 14 * 8)
        if not cli:
            raise ValueError("no managed code")
        md = at(u32(at(cli) + 8))
        p = md + 16 + u32(md + 12)
        streams, p = u16(p + 2), p + 4
        for _ in range(streams):
            offset, end = u32(p), b.index(b"\0", p + 8)
            if b[p + 8:end] == b"#GUID":
                return uuid.UUID(bytes_le=b[md + offset:md + offset + 16])
            p = p + 8 + (end - p - 8 + 4) // 4 * 4
    except (struct.error, IndexError) as e:
        raise ValueError(f"cut short ({e})") from None
    raise ValueError("no #GUID stream")


def shipped(path):
    """(name, bytes) of every GodotSharp.dll in an export folder or an .apk"""
    if os.path.isfile(path):
        with zipfile.ZipFile(path) as z:
            for n in sorted(z.namelist()):
                if n.rsplit("/", 1)[-1] == NAME:
                    yield n, z.read(n)
        return
    for folder, dirs, files in os.walk(path):
        dirs.sort()
        if NAME in files:
            f = os.path.join(folder, NAME)
            with open(f, "rb") as h:
                yield os.path.relpath(f, path), h.read()


def main(argv):
    if len(argv) != 2:
        print(__doc__, file=sys.stderr)
        return 2
    try:
        with open(argv[0], "rb") as f:
            want = mvid(f.read())
    except (OSError, ValueError) as e:
        print(f"godotsharp-check: {argv[0]}: {e}", file=sys.stderr)
        return 2
    found = bad = 0
    try:
        for name, data in shipped(argv[1]):
            found += 1
            try:
                got = mvid(data)
            except ValueError as e:
                got = e
            if got != want:
                bad += 1
                print(f"godotsharp-check: {name} is not the engine's: {got}, the engine's is {want}", file=sys.stderr)
    except (OSError, zipfile.BadZipFile) as e:
        print(f"godotsharp-check: {argv[1]}: {e}", file=sys.stderr)
        return 1
    if not found:
        print(f"godotsharp-check: no {NAME} in {argv[1]}", file=sys.stderr)
    if bad or not found:
        return 1
    print(f"GodotSharp: the engine's own ({want}, {found} file{'s' if found > 1 else ''})")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
