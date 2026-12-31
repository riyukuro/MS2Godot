#!/usr/bin/env python3
"""The signed text of a release, MS2Godot-update.txt, which the game asks for before it downloads an update (SignedUpdate.cs reads it).
tools/release/sign-update.sh makes it:

    python3 -I tools/release/update_text.py write <release dir> <owner/name> <tag> <commit> <commit time> <work dir>
    python3 -I tools/release/update_text.py keys <UpdateKeys.cs> <work dir>
    python3 -I tools/release/update_text.py check <signed text> <owner/name> <tag> <public key.pem>...

write: <release dir> holds what was downloaded of the release and nothing else. Each file must be one a release of this tag has, and
SHA256SUMS.txt must name it once with the right sum; the lists in the two packages must name this tag, repository and time, and their
MS2Godot.dll the time: the game holds the next release against it. Leaves the
text without its signature in <work dir>/body, and each package's MS2Godot.dll as <work dir>/linux.dll and windows.dll.
keys: the game's public keys as <work dir>/key-1.pem and key-2.pem.
check: what the game does with a signed text. Exit code 1 and a line that says why when something is wrong.
"""
import base64
import binascii
import hashlib
import os
import re
import subprocess
import sys
import tarfile
import tempfile
import zipfile

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import update_pack  # noqa: E402

NAME = "MS2Godot-update.txt"
HEAD = "MS2Godot update 1"
SUMS = "SHA256SUMS.txt"
MOST = 16 << 10
COPY_SCRIPTS = ("copy-game-files.bat", "copy-game-files.sh")
FORM = re.compile(re.escape(HEAD) + r"\nrepository ([\w.-]+/[\w.-]+)\ntag (client-([0-9a-f]{7,40}))\ncommit ([0-9a-f]{40})\ntime ([1-9][0-9]{0,17})\n"
                  r"((?:file [0-9a-f]{64} [1-9][0-9]{0,17} [^/ \n]+\n)+)", re.ASCII)


class Wrong(Exception):
    pass


def archives(tag):
    """What an update can be made of: platform -> name. The APK is not in every release."""
    short = tag.removeprefix("client-")
    return {"linux": f"MS2Godot-{short}-linux-x86_64.tar.xz", "windows": f"MS2Godot-{short}-windows-x86_64.zip", "android": f"MS2Godot-{short}-android-arm64.apk"}


def body(repository, tag, commit, time, files):
    """files: (name, size, sha256)."""
    text = f"{HEAD}\nrepository {repository}\ntag {tag}\ncommit {commit}\ntime {time}\n" + "".join(f"file {sha} {size} {name}\n" for name, size, sha in files)
    m = FORM.fullmatch(text)
    if not m or not commit.startswith(m[3]):
        raise Wrong("this is no release the game could read")
    return text


def of_package(path):
    """(the text of the package's list of files, its MS2Godot.dll)."""
    found = {}

    def take(name, read):
        name = name.split("/", 1)[-1]
        for what in (update_pack.LIST, "MS2Godot.dll"):
            if name == what or what == "MS2Godot.dll" and re.fullmatch(r"data_MS2Godot_\w+/MS2Godot\.dll", name):
                if what in found:
                    raise Wrong(f"{os.path.basename(path)} holds {what} twice")
                found[what] = read()
    if path.endswith(".zip"):
        with zipfile.ZipFile(path) as z:
            for i in z.infolist():
                take(i.filename, lambda i=i: z.read(i))
    else:
        with tarfile.open(path, "r|xz") as t:
            for m in t:
                if m.isfile():
                    take(m.name, lambda m=m: t.extractfile(m).read())
    if len(found) != 2:
        raise Wrong(f"{os.path.basename(path)} has no list of files or no MS2Godot.dll: a client from before the Update button?")
    return found[update_pack.LIST].decode("ascii", "replace"), found["MS2Godot.dll"]


def stamp(time):
    """The commit time as the game has it: the two strings of an AssemblyMetadata attribute, each after its length (game/MS2Godot.csproj)."""
    return b"".join(bytes([len(s)]) + s for s in (b"Ms2CommitUnix", str(time).encode("ascii")))


def write(folder, repository, tag, commit, time, work):
    there = {}
    for name in sorted(os.listdir(folder)):
        path = os.path.join(folder, name)
        if os.path.islink(path) or not os.path.isfile(path):
            raise Wrong(f"{name} is no file")
        with open(path, "rb") as f:
            there[name] = (os.path.getsize(path), hashlib.file_digest(f, "sha256").hexdigest())
    if SUMS not in there:
        raise Wrong(f"the release has no {SUMS}")
    named = {}
    with open(os.path.join(folder, SUMS), encoding="ascii", errors="replace", newline="") as f:
        for line in f.read().splitlines():
            m = re.fullmatch(r"([0-9a-f]{64})  (\S+)", line)
            if not m or m[2] in named:
                raise Wrong(f"{SUMS}: a line of another form or a name twice: {line!r}")
            named[m[2]] = m[1]
    ours = archives(tag)
    for name in sorted({*there, *named} - {SUMS}):
        if name not in named or name not in there:
            raise Wrong(f"{name} is only in {SUMS if name in named else 'the release'}")
        if named[name] != there[name][1]:
            raise Wrong(f"{name} has another checksum than {SUMS} says")
        if name not in ours.values() and name not in COPY_SCRIPTS:
            raise Wrong(f"{name} is no file of a release of {tag}")
    for platform in ("linux", "windows"):
        if ours[platform] not in there:
            raise Wrong(f"the release has no {ours[platform]}")
        text, dll = of_package(os.path.join(folder, ours[platform]))
        listed = update_pack.read_list(text)
        if not listed or (listed[0], listed[1], listed[3]) != (tag, repository, int(time)):
            raise Wrong(f"the list in {ours[platform]} names another tag, repository or time: {listed and (listed[0], listed[1], listed[3])}")
        if stamp(time) not in dll:
            raise Wrong(f"the game in {ours[platform]} does not name the time of its commit: it could never be updated")
        with open(os.path.join(work, platform + ".dll"), "wb") as f:
            f.write(dll)
    text = body(repository, tag, commit, time, [(n, *there[n]) for n in ours.values() if n in there])
    with open(os.path.join(work, "body"), "w", encoding="ascii", newline="") as f:
        f.write(text)


def keys(source, work):
    with open(source, encoding="utf-8") as f:
        found = re.findall(r"-----BEGIN PUBLIC KEY-----\s[\w+/=\s]+?-----END PUBLIC KEY-----", f.read())
    if len(found) != 2:
        raise Wrong(f"{os.path.basename(source)} holds {len(found)} public keys, not two")
    for i, pem in enumerate(found, 1):
        with open(os.path.join(work, f"key-{i}.pem"), "w", encoding="ascii") as f:
            f.write("".join(line.strip() + "\n" for line in pem.splitlines()))


def check(data, repository, tag, public):
    """The files of a signed text: name -> (size, sha256)."""
    if len(data) > MOST:
        raise Wrong("the text is too large")
    cut = data.rfind(b"\n", 0, -1) + 1
    m = re.fullmatch(rb"signature ([A-Za-z0-9+/]+=*)\n", data[cut:])
    if not m:
        raise Wrong("the text has no signature")
    with tempfile.TemporaryDirectory(prefix="update-text-") as tmp:
        try:
            signature = base64.b64decode(m[1], validate=True)
        except binascii.Error:
            raise Wrong("the text has no signature") from None
        if base64.b64encode(signature) != m[1]:     # last letters with bits that say nothing
            raise Wrong("the text has no signature")
        for name, part in (("body", data[:cut]), ("signature", signature)):
            with open(os.path.join(tmp, name), "wb") as f:
                f.write(part)
        if not any(subprocess.run(["openssl", "dgst", "-sha256", "-verify", key, "-signature", os.path.join(tmp, "signature"), os.path.join(tmp, "body")],
                                  capture_output=True).returncode == 0 for key in public):
            raise Wrong("the text is not signed by a key of the game")
    form = FORM.fullmatch(data[:cut].decode("ascii", "replace"))
    if not form or not form[4].startswith(form[3]) or form[1].lower() != repository.lower() or form[2] != tag:
        raise Wrong("the text is of another form, repository or release")
    rows = [line.split(" ") for line in form[6].splitlines()]
    if len({r[3] for r in rows}) != len(rows):
        raise Wrong("the text names a file twice")
    return {r[3]: (int(r[2]), r[1]) for r in rows}


def main(argv):
    try:
        if len(argv) == 7 and argv[0] == "write":
            write(*argv[1:])
        elif len(argv) == 3 and argv[0] == "keys":
            keys(*argv[1:])
        elif len(argv) > 4 and argv[0] == "check":
            with open(argv[1], "rb") as f:
                check(f.read(), argv[2], argv[3], argv[4:])
        else:
            print(__doc__, file=sys.stderr)
            return 2
    except (Wrong, OSError, tarfile.TarError, zipfile.BadZipFile) as e:
        print(f"update_text: {e}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
