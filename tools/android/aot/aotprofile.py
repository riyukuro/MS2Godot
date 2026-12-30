#!/usr/bin/env python3
"""The list of C# methods an Android export compiles ahead of time (docs/android.md, "Compiled ahead of time").

    python3 -I tools/android/aot/aotprofile.py info <profile>
    python3 -I tools/android/aot/aotprofile.py merge <out> <profile>... [--leave-out <assembly>]...

A profile is the file Mono's own AOT profiler writes and its AOT compiler reads (mono/profiler/aot.h): the assemblies, types,
generic instances and methods a run used. record.py makes one on an emulator. merge puts every method of the given
ones once into <out>, sorted, without the assemblies left out (and what is instantiated over their types). Names ending in .xz
are packed.
"""
import argparse
import collections
import lzma
import struct
import sys

MAGIC, VERSION = b"AOTPROFILE", 1 << 16
NONE, IMAGE, TYPE, GINST, METHOD = range(5)   # AotProfRecordType
TYPE_CLASS = 0x12                             # MONO_TYPE_CLASS, the one kind of type record there is

# a type: (assembly, name, its type arguments or None); a method: (type, name, signature, number of parameters, its type arguments or None)
Method = collections.namedtuple("Method", "type name signature parameters arguments")


def load(path):
    with (lzma.open if path.endswith(".xz") else open)(path, "rb") as f:
        return f.read()


def read(data):
    """The methods of a profile, in its order. ValueError for a file that is none."""
    head = len(MAGIC) + 4
    if data[:len(MAGIC)] != MAGIC or data[len(MAGIC):head] != struct.pack("<i", VERSION):
        raise ValueError("not an AOT profile of version 1.0")
    at, images, types, instances, methods = head, {}, {}, {}, []

    def number():
        nonlocal at
        at += 4
        return struct.unpack_from("<i", data, at - 4)[0]

    def text():
        nonlocal at
        n = number()
        if n < 0 or at + n > len(data):
            raise ValueError(f"a text of {n} bytes at {at}")
        at += n
        return data[at - n:at].decode("utf-8")

    try:
        while True:
            kind = data[at]
            at += 1
            rid = number()
            if kind == NONE:
                return methods
            if kind == IMAGE:
                images[rid] = text()
                text()   # the module's version id: the compiler does not look at it
            elif kind == TYPE:
                if data[at] != TYPE_CLASS:
                    raise ValueError(f"a type record of kind {data[at]}")
                at += 1
                image, inst = number(), number()
                types[rid] = (images[image], text(), None if inst < 0 else instances[inst])
            elif kind == GINST:
                instances[rid] = tuple(types[number()] for _ in range(number()))
            elif kind == METHOD:
                owner, inst, count = number(), number(), number()
                name = text()
                methods.append(Method(types[owner], name, text(), count, None if inst < 0 else instances[inst]))
            else:
                raise ValueError(f"a record of kind {kind}")
    except (IndexError, KeyError, struct.error) as e:
        raise ValueError(f"cut off or damaged at {at} ({e})") from None


def write(methods):
    """The profile of the methods: a record of each thing they name, before its first use."""
    out, ids, count = bytearray(MAGIC + struct.pack("<i", VERSION)), {}, 0

    def number(v):
        out.extend(struct.pack("<i", v))

    def text(s):
        raw = s.encode("utf-8")
        number(len(raw))
        out.extend(raw)

    def record(kind):
        nonlocal count
        out.append(kind)
        number(count)
        count += 1
        return count - 1

    def image(name):
        if ("image", name) not in ids:
            ids["image", name] = record(IMAGE)
            text(name)
            text("")
        return ids["image", name]

    def instance(arguments):
        if arguments is None:
            return -1
        if ("instance", arguments) not in ids:
            each = [type_(t) for t in arguments]
            ids["instance", arguments] = record(GINST)
            number(len(each))
            for t in each:
                number(t)
        return ids["instance", arguments]

    def type_(t):
        if ("type", t) not in ids:
            i, inst = image(t[0]), instance(t[2])
            ids["type", t] = record(TYPE)
            out.append(TYPE_CLASS)
            number(i)
            number(inst)
            text(t[1])
        return ids["type", t]

    for m in methods:
        owner, inst = type_(m.type), instance(m.arguments)
        record(METHOD)
        number(owner)
        number(inst)
        number(m.parameters)
        text(m.name)
        text(m.signature)
    out.append(NONE)
    number(0)
    return bytes(out)


def assemblies(m):
    """The assemblies a method needs: its own and those of every type argument."""
    todo, seen = [m.type, *(m.arguments or ())], set()
    while todo:
        name, _, arguments = todo.pop()
        seen.add(name)
        todo += arguments or ()
    return seen


def merge(profiles, leave_out=()):
    out = set(leave_out)
    return sorted({m for p in profiles for m in p if not assemblies(m) & out}, key=repr)


def save(path, methods):
    data = write(methods)
    with open(path, "wb") as f:
        f.write(lzma.compress(data, preset=9 | lzma.PRESET_EXTREME) if path.endswith(".xz") else data)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = ap.add_subparsers(dest="what", required=True)
    sub.add_parser("info").add_argument("profile")
    p = sub.add_parser("merge")
    p.add_argument("out")
    p.add_argument("profile", nargs="+")
    p.add_argument("--leave-out", action="append", default=[], metavar="ASSEMBLY")
    a = ap.parse_args()
    if a.what == "merge":
        methods = merge([read(load(f)) for f in a.profile], a.leave_out)
        save(a.out, methods)
    else:
        methods = read(load(a.profile))
    per = collections.Counter(m.type[0] for m in methods)
    print(f"{len(methods)} methods of {len(per)} assemblies: " + ", ".join(f"{n} {c}" for n, c in per.most_common(12)))


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, lzma.LZMAError) as e:
        sys.exit(f"aotprofile.py: {e}")
