#!/usr/bin/env python3
"""Makes and checks the files with the tool for server data (tools/server-data) that lie beside the client's in a release.

    python3 -I tools/release/package-tool.py make <linux|windows> <out dir> <commit>
    python3 -I tools/release/package-tool.py pack <linux|windows> <published dir> <out dir> <commit>
    python3 -I tools/release/package-tool.py check <commit> <archive>...
    python3 -I tools/release/package-tool.py try <commit> <archive>

<commit> is the full commit that is checked out; another word ("abc123456", "0.900") makes a trial package of that name, as in
package.py. The archives have the names of release_name.py ("tools") and hold one folder: the program (one file, no .NET needed),
README.txt (from tool-readme.txt), LICENSE.txt, THIRD-PARTY-NOTICES.txt, docs/server-data.md, the two example packs and nifxml/.

make: publishes the project for that system, packs, checks and, on that system, tries the result. Only an archive that passed comes
into <out dir>. It needs the .NET 10 SDK and external/nifxml.
pack: only packs what "dotnet publish" left.
check: the archive holds exactly those files. The examples and the page are those of this tree, byte for byte, nif.xml is the pinned one.
The program is of this commit and for that system. What is packed inside it is read too: only our own assemblies, those that
ASSEMBLIES names with their notice, and .NET's; none is a game file, has a test hook or a private key, and ours name no folder of a developer's machine.
try: runs the program of an archive: help, version and the exit codes. It needs no game.
Exit code 0 when all is well, 1 when not (each finding is printed), 2 on a usage error.
"""
import hashlib
import importlib.util
import io
import lzma
import os
import re
import shutil
import stat
import struct
import subprocess
import sys
import tarfile
import tempfile
import time
import xml.etree.ElementTree as ET
import zipfile
import zlib

HERE = os.path.dirname(os.path.abspath(__file__))
sys.dont_write_bytecode = True
sys.path.insert(0, HERE)
import package  # noqa: E402
import release_name  # noqa: E402

spec = importlib.util.spec_from_file_location("package_check", os.path.join(HERE, "package-check.py"))
package_check = importlib.util.module_from_spec(spec)
spec.loader.exec_module(package_check)

REPO = package.REPO
PROJECT = "tools/server-data/ServerData.csproj"
EXAMPLE = "tools/server-data/example"
PAGE = "docs/server-data.md"
# platform -> what .NET calls it, the published program, its name in the package
SYSTEMS = {"linux": ("linux-x64", "ServerData", "server-data"), "windows": ("win-x64", "ServerData.exe", "server-data.exe")}
MAPLE_FILE = ("Maple2.File.Parser, Maple2.File.IO, Maple2.File.Flat (NuGet package Maple2.File.Parser.Tadeucci), GPL-3.0-or-later:\n"
              "https://github.com/AngeloTadeucci/Maple2.File")
# the assemblies of others that the program may hold -> their notice
ASSEMBLIES = {
    "Maple2.File.Parser.dll": MAPLE_FILE, "Maple2.File.IO.dll": MAPLE_FILE, "Maple2.File.Flat.dll": MAPLE_FILE,
    "Maple2.PacketLib.dll": "Maple2.PacketLib, GPL-3.0: https://github.com/kOchirasu/Maple2.PacketLib",
    "K4os.Compression.LZ4.dll": "K4os.Compression.LZ4, MIT licence: https://github.com/MiloszKrajewski/K4os.Compression.LZ4\n"
                                "  Copyright (c) 2017 Milosz Krajewski",
}
NOTICES = """The tool for server data is a part of MS2Godot, which is licensed under the GNU Affero General Public License v3.0
(LICENSE.txt). The program also holds the components below, each under its own licence. Their source and full licence texts
are at the addresses given.

.NET 10 runtime and libraries, MIT licence: https://github.com/dotnet/runtime/blob/main/LICENSE.TXT and
https://github.com/dotnet/runtime/blob/main/THIRD-PARTY-NOTICES.TXT
  Copyright (c) .NET Foundation and Contributors

@ASSEMBLIES@

Beside the program: niftools nif.xml (nifxml/nif.xml, full licence text in nifxml/LICENSE), GPL-3.0 (compatible with and
combined under MS2Godot's AGPL-3.0 per section 13): https://github.com/niftools/nifxml
(commit 970a6238218a106daaeb89a61bcda0eeaf9d08c4)

The text of the MIT licence:

  Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated
  documentation files (the "Software"), to deal in the Software without restriction, including without limitation the
  rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit
  persons to whom the Software is furnished to do so, subject to the following conditions:

  The above copyright notice and this permission notice shall be included in all copies or substantial portions of the
  Software.

  THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE
  WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR
  COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR
  OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
"""
# what stands before the place of the file list in every program of one file (.NET: src/native/corehost/apphost/bundle_marker.cpp)
BUNDLE = bytes.fromhex("8b1202b96a612038727b930214d7a03213f5b9e6efae3318ee3b2dce24b36aae")
CONFIG = ["ServerData.runtimeconfig.json", "ServerData.deps.json"]
# of .NET, beside System.*
DOTNET = re.compile(r"System(\.[A-Za-z0-9]+)*\.dll|Microsoft\.(CSharp|VisualBasic|VisualBasic\.Core|Win32\.(Primitives|Registry|SystemEvents))\.dll|"
                    r"(mscorlib|netstandard|WindowsBase)\.dll")
# an option of this tool that the client's test scenes have too: no test hook here
SAME_WORD = "ServerData.dll: hook name in the assembly: --out"
KEY = re.compile(rb"-----BEGIN [A-Z ]*PRIVATE KEY-----")
MAX_SIZE = 64 << 20     # of anything unpacked here


class Wrong(Exception):
    pass


def archive_name(platform, commit):
    return release_name.tools(package.release_tag(commit))[platform]


def number(commit):
    return release_name.number_at(commit, REPO) if len(commit) == 40 else commit


def read(*path):
    with open(os.path.join(*path), "rb") as f:
        return f.read()


def bundled(data):
    """{name: bytes} of the files inside a program of one file."""
    try:
        at = data.find(BUNDLE)
        if at < 8 or data.find(BUNDLE, at + 1) >= 0:
            raise Wrong("not a .NET program of one file")
        p, = struct.unpack_from("<q", data, at - 8)
        if not 0 < p < len(data):
            raise Wrong("a .NET program without its files")
        major, _, count = struct.unpack_from("<IIi", data, p)
        if major != 6:
            raise Wrong(f"its list of files has version {major}, which is not read here")
        p += 12

        def text(p):
            n = shift = 0
            while True:
                b = data[p]
                p, n, shift = p + 1, n | (b & 127) << shift, shift + 7
                if b < 128:
                    if p + n > len(data):
                        raise IndexError("it ends in a name")
                    return data[p:p + n].decode("utf-8"), p + n
        _, p = text(p)
        p += 40     # where the two settings files are (they are in the list too), and flags
        out = {}
        for _ in range(count):
            start, size, packed = struct.unpack_from("<qqq", data, p)
            name, p = text(p + 25)
            if packed:
                raise Wrong(f"{name} in it is compressed, which is not read here")
            if min(start, size) < 0 or start + size > len(data) or name in out:
                raise Wrong(f"its list of files is damaged at {name}")
            out[name] = data[start:start + size]
        return out
    except (struct.error, IndexError, UnicodeDecodeError) as e:
        raise Wrong(f"its list of files cannot be read ({e})") from e


def own_assemblies(project=PROJECT):
    """The project and all it refers to."""
    todo, seen = [os.path.join(REPO, *project.split("/"))], set()
    while todo:
        path = os.path.normpath(todo.pop())
        if path not in seen:
            seen.add(path)
            todo += [os.path.join(os.path.dirname(path), r.get("Include").replace("\\", "/")) for r in ET.parse(path).iter("ProjectReference")]
    return {os.path.splitext(os.path.basename(p))[0] + ".dll" for p in seen}


def work_folder():
    """A folder for a while. On Windows the compiler's server or a virus scanner may still hold a file of it: that is no fault of the archive."""
    return tempfile.TemporaryDirectory(ignore_cleanup_errors=True)


def hook_scan(name, body):
    with work_folder() as d:
        path = os.path.join(d, name)
        with open(path, "wb") as f:
            f.write(body)
        r = subprocess.run([sys.executable, "-I", os.path.join(REPO, "tools", "hooks", "scan-assembly.py"), "--quiet", "--repo", REPO, path],
                           capture_output=True, text=True)
    found = [f"{name}: {line}" for line in (r.stdout + r.stderr).splitlines()] or ([f"{name}: not scanned for test hooks"] if r.returncode else [])
    return [f for f in found if f != SAME_WORD]


def program_findings(data, platform, commit):
    """What is wrong with the program, and the files inside it."""
    if platform == "linux":
        right = data[:5] == b"\x7fELF\x02" and data[18:20] == b"\x3e\x00"
    else:
        pe = struct.unpack_from("<I", data, 60)[0] if data[:2] == b"MZ" and len(data) > 64 else 0
        right = pe and data[pe:pe + 6] == b"PE\0\0\x64\x86"
    if not right:
        return [f"not a program for {platform} x86_64"], {}
    try:
        inside = bundled(data)
    except Wrong as e:
        return [str(e)], {}
    own = own_assemblies()
    bad = [f"no {name} in it" for name in ["ServerData.dll", "Ms2.Formats.dll", "System.Private.CoreLib.dll", *CONFIG] if name not in inside]
    for name, body in sorted(inside.items()):
        if name in CONFIG:
            continue
        if name not in own and name not in ASSEMBLIES and not DOTNET.fullmatch(name):
            bad.append(f"{name} in it is not in the list of what we ship (ASSEMBLIES in package-tool.py)")
            continue
        why = package_check.game_like(name, body[:64])
        if why or body[:2] != b"MZ":
            bad.append(f"{name} in it: {why or 'not an assembly'}")
        if name in own:
            folder = package_check.OWN_FOLDER.search(body)
            if folder:
                bad.append(f"{name} in it names a folder of the machine that built it ({folder[0].decode()})")
            bad += hook_scan(name, body)
        if name in own or name in ASSEMBLIES:
            if KEY.search(body) or KEY.search(body.replace(b"\0", b"")):
                bad.append(f"{name} in it has a private key")
    main = inside.get("ServerData.dll", b"")
    # AssemblyMetadata: each word with its length before it
    for key, value in (("ClientNumber", number(commit)), ("ClientCommit", commit[:9])):
        if b"".join(bytes([len(w)]) + w.encode() for w in (key, value)) not in main:
            bad.append(f"the program does not say that it is of {value} ({key})")
    return bad, inside


def notices(inside):
    return NOTICES.replace("@ASSEMBLIES@", "\n\n".join(dict.fromkeys(ASSEMBLIES[n] for n in ASSEMBLIES if n in inside)))


def readme(platform, commit):
    text = read(HERE, "tool-readme.txt").decode("utf-8").replace("\r\n", "\n")
    name = archive_name(platform, commit)
    words = {"NAME": number(commit), "SHA": commit, "PLATFORM": platform.capitalize()}
    if platform == "windows":
        words |= {"TERMINAL": "command prompt", "RUN": "server-data.exe", "EXAMPLE": "example\\gms2", "DATA": "C:\\Game\\Data",
                  "SUM": f"certutil -hashfile {name} SHA256", "SUMSAYS": "prints the sum; it must be the one in that line."}
    else:
        words |= {"TERMINAL": "terminal", "RUN": "./server-data", "EXAMPLE": "example/gms2", "DATA": "/path/to/Data",
                  "SUM": "sha256sum -c --ignore-missing SHA256SUMS.txt", "SUMSAYS": f"must print \"{name}: OK\"."}
    for key, value in words.items():
        text = text.replace(f"@{key}@", value)
    return text


def examples():
    """path in the package -> path in the tree: what git has, so nothing that lies there by chance."""
    r = subprocess.run(["git", "-C", REPO, "ls-files", "-z", "--", EXAMPLE], capture_output=True, text=True, encoding="utf-8", check=True)
    return {p[len("tools/server-data/"):]: p for p in r.stdout.split("\0") if p}


def texts(platform, commit, inside):
    """Every file of the package but the program and nifxml/."""
    made = {"README.txt": readme(platform, commit).encode("utf-8"), "LICENSE.txt": read(REPO, "LICENSE"),
            "THIRD-PARTY-NOTICES.txt": notices(inside).encode("utf-8")}
    if platform == "windows":
        made = {k: v.replace(b"\r\n", b"\n").replace(b"\n", b"\r\n") for k, v in made.items()}
    return made | {PAGE: read(REPO, *PAGE.split("/"))} | {k: read(REPO, *p.split("/")) for k, p in examples().items()}


def pack(platform, published, out, commit):
    _, built, program = SYSTEMS[platform]
    nifxml = {f"nifxml/{n}" for n in package.NIFXML_FILES}
    there = {e.path for e in package_check.entries(published)} if os.path.isdir(published) else set()
    if missing := (nifxml | {built}) - there:
        raise Wrong(f"{published} lacks {', '.join(sorted(missing))} (nifxml/ comes from external/nifxml: git submodule update --init external/nifxml)")
    if more := there - nifxml - {built}:
        raise Wrong(f"{published} has other files than {built} and nifxml/: {', '.join(sorted(more))}")
    data = read(published, built)
    bad, inside = program_findings(data, platform, commit)
    if bad:
        raise Wrong("\n".join(f"{program}: {b}" for b in bad))
    files = {program: data} | texts(platform, commit, inside) | {n: read(published, n).replace(b"\r\n", b"\n") for n in sorted(nifxml)}
    path = os.path.join(out, archive_name(platform, commit))
    top = os.path.basename(path).removesuffix(".zip").removesuffix(".tar.xz")
    when = package.commit_time(commit) or int(time.time())
    os.makedirs(out, exist_ok=True)
    if platform == "windows":
        with zipfile.ZipFile(path, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
            for name, body in files.items():
                z.writestr(zipfile.ZipInfo(f"{top}/{name}", time.gmtime(when)[:6]), body, zipfile.ZIP_DEFLATED, 9)
    else:
        with tarfile.open(path, "w:xz") as t:
            for name, body in files.items():
                ti = tarfile.TarInfo(f"{top}/{name}")
                ti.size, ti.mode, ti.mtime = len(body), 0o755 if name == program else 0o644, when
                t.addfile(ti, io.BytesIO(body))
    return path


def check(path, commit):
    """What is wrong with an archive."""
    platform = next((p for p in SYSTEMS if os.path.basename(path) == archive_name(p, commit)), None)
    if platform is None:
        return [f"not a name of the tool's files at {commit}"]
    program = SYSTEMS[platform][2]
    try:
        entries = package_check.entries(path)
        bad = [f"{e.path}: not a plain file in the package's folder" for e in entries if getattr(e, "link", False) or getattr(e, "unsafe", False)]
        bad += [f"{e.path}: too large" for e in entries if e.size > MAX_SIZE]
        names = [e.path for e in entries]
        bad += [f"{n}: there twice" for n in sorted({n for n in names if names.count(n) > 1})]
        if bad:
            return bad
        files = {e.path: e.data() for e in entries}
    except (SystemExit, OSError, EOFError, ValueError, RuntimeError, tarfile.TarError, zipfile.BadZipFile, zlib.error, lzma.LZMAError) as e:
        return [f"cannot be read: {e}"]
    found, inside = program_findings(files[program], platform, commit) if program in files else ([], {})
    bad = [f"{program}: {b}" for b in found]
    want = texts(platform, commit, inside)
    allowed = {program, package_check.NIFXML_FILE, package_check.NIFXML_LICENSE, *want}
    bad += [f"{n}: missing" for n in sorted(allowed - set(files))]
    bad += [f"{n}: not in the list of what the tool's package holds" for n in sorted(set(files) - allowed)]
    bad += [f"{n}: differs from what this tree makes" for n in sorted(set(want) & set(files)) if files[n] != want[n]]
    nif = files.get(package_check.NIFXML_FILE)
    if nif is not None and hashlib.sha256(nif).hexdigest() != package_check.NIFXML_SHA256:
        bad.append(f"{package_check.NIFXML_FILE}: not the pinned one")
    licence = files.get(package_check.NIFXML_LICENSE)
    if licence is not None and not all(t.encode() in licence for t in package_check.NIFXML_LICENSE_TEXT):
        bad.append(f"{package_check.NIFXML_LICENSE}: not the GPL-3.0 text")
    return bad


def unpack(path, folder):
    """An archive that passed check()."""
    if path.endswith(".zip"):
        with zipfile.ZipFile(path) as z:
            z.extractall(folder)
    else:
        with tarfile.open(path) as t:
            t.extractall(folder, filter="data")
    return os.path.join(folder, os.listdir(folder)[0])


def try_out(path, commit, before=()):
    """Runs the program. before: what starts it, where it is another system's."""
    bad = []
    platform = next(p for p in SYSTEMS if os.path.basename(path) == archive_name(p, commit))
    with work_folder() as d:
        folder = unpack(path, d)
        program = os.path.join(folder, SYSTEMS[platform][2])
        if platform == "linux" and not os.stat(program).st_mode & stat.S_IXUSR:
            bad.append("the program is not executable")
        # with no .NET of the machine: the program brings its own
        env = {k: v for k, v in os.environ.items() if not k.upper().startswith(("DOTNET_", "MS2_"))} | {"DOTNET_ROOT": os.path.join(d, "none")}
        for args, code, says in (
                (["--version"], 0, f"server-data {number(commit)} ({commit[:9]})"),
                (["--help"], 0, "server-data check <folder> --data <game folder>"),
                (["check", "--help"], 0, "Example: server-data check"),
                ([], 2, "server-data build"),
                (["check", "example/gms2", "--data", "none"], 1, "not a client Data folder")):
            try:
                r = subprocess.run([*before, program, *args], cwd=folder, env=env, capture_output=True, timeout=120)
            except (OSError, subprocess.TimeoutExpired) as e:
                bad.append(f"server-data {' '.join(args)}: {e}")
                continue
            said = (r.stdout + r.stderr).decode("utf-8", "replace")
            if r.returncode != code or says not in said:
                bad.append(f"server-data {' '.join(args)}: exit code {r.returncode}, not {code} with \"{says}\": {said.strip()[:400]}")
    return bad


def publish(platform, out, commit):
    """Two folders in out: what the build leaves, and the published files, which are returned."""
    to = os.path.join(out, "published")
    subprocess.run(["dotnet", "publish", os.path.join(REPO, *PROJECT.split("/")), "-c", "Release", "-r", SYSTEMS[platform][0], "-p:ServerDataRelease=true",
                    "-p:DebugType=none",     # for all projects: a debug file's path names the folder it was built in
                    f"-p:ClientNumber={number(commit)}", f"-p:ClientCommit={commit[:9]}", "--artifacts-path", os.path.join(out, "build"), "-o", to],
                   check=True, stdout=sys.stderr)
    return to


def make(platform, out, commit):
    with work_folder() as d:
        path = pack(platform, publish(platform, d, commit), os.path.join(d, "packed"), commit)
        bad = check(path, commit)
        if not bad and platform == ("windows" if os.name == "nt" else "linux"):
            bad = try_out(path, commit)
        if bad:
            raise Wrong("\n".join(f"{os.path.basename(path)}: {b}" for b in bad))
        os.makedirs(out, exist_ok=True)
        return shutil.copy(path, out)


def main(argv):
    try:
        if len(argv) == 4 and argv[0] == "make" and argv[1] in SYSTEMS:
            print(make(*argv[1:]))
        elif len(argv) == 5 and argv[0] == "pack" and argv[1] in SYSTEMS:
            print(pack(*argv[1:]))
        elif len(argv) >= 3 and argv[0] == "check" or len(argv) == 3 and argv[0] == "try":
            bad = 0
            for path in argv[2:]:
                found = check(path, argv[1])
                if argv[0] == "try" and not found:
                    found = try_out(path, argv[1])
                print("\n".join(f"{path}: {b}" for b in found) or f"{path}: OK")
                bad += len(found)
            return 1 if bad else 0
        else:
            print(__doc__, file=sys.stderr)
            return 2
    except (Wrong, release_name.Wrong, OSError, subprocess.CalledProcessError) as e:
        print(f"package-tool: {e}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
