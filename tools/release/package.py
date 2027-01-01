#!/usr/bin/env python3
"""Makes the release archive of one client export.

    python3 tools/release/package.py <linux|windows|android> <export dir> <out dir> <commit>
    python3 tools/release/package.py copy-scripts <out dir>

<commit> is the full commit that is checked out: the archive then has the name its release needs (tools/release/release_name.py).
Another word makes a trial package of that name: "abc123456", or a number, "0.900".
The archive is <out dir>/MS2Godot-<number or short commit>-<platform>-x86_64.tar.xz (Linux, keeps the executable bits) or .zip
(Windows). It holds a single folder of the same name: the export (tools/release/export.sh), LICENSE.txt,
THIRD-PARTY-NOTICES.txt, README.txt (which names the GC: Satori, or stock when MS2_GC=stock; and webview/ only when
it is in the package), and nifxml/
(niftools nif.xml and its GPL-3.0 LICENSE from external/nifxml). It also holds the
denoiser-setup/ folder: our scripts that fetch NVIDIA's DLSS SDK on the player's machine and build the optional Ray
Reconstruction plugin (docs/dlss-ray-reconstruction.md), with the plugin source. No NVIDIA file goes in. A Linux
package also holds the webview/ folder when MS2_WEBHOST names a built page renderer (engine/webhost/build.sh): the
renderer, its CEF pin and setup-webview.sh, which fetches CEF on the player's machine for the optional in-client web
pages. No CEF file goes in. Every package holds the two files of the game's update of itself (tools/release/update_pack.py): the
switch pack and MS2Godot-files.txt, the list of all its files. The list names the repository only when MS2_RELEASE_REPOSITORY
does (owner/name; set by the release job alone, .github/workflows/client.yml): only such a package looks for a new version by
itself and can install one. For Android the result is <out dir>/MS2Godot-<short commit>-android-arm64-unsigned.apk: the export's APK
with LICENSE.txt and THIRD-PARTY-NOTICES.txt in its assets/licences/ folder and a list of these two in assets/, for tools/release/sign-apk.sh. Prints the archive path. tools/release/package-check.py checks the result.
copy-scripts puts tools/android/copy-game-files.bat and .sh into <out dir>, for the release that carries the APK: a player
copies the game files with them and needs nothing else of this repository. Each gets the line ends of its system.
"""
import hashlib
import io
import os
import re
import shutil
import subprocess
import sys
import tarfile
import zipfile

# the GC the export ran with (MS2_GC, as for tools/release/export.sh)
GC_SATORI = """This build runs on the Satori garbage collector. The GC is chosen when the build is made, so the build cannot switch
to the stock .NET GC. No stock-GC build is published; to get one, build the client from source with MS2_GC=stock
(docs/satori-gc.md)."""
GC_STOCK = """This build runs on the stock .NET garbage collector: the Satori GC files could not be fetched when it was made
(docs/satori-gc.md)."""
# the web pages paragraph of README.txt: the setup script is named only in a package that holds webview/
WEB_PAGES = """The game's web pages (the web browser, notice and visitors book windows) open in your system browser."""
WEB_PAGES_SETUP = """Optional: the game's web pages (the web browser, notice and visitors book windows) open in your system browser. To
show them inside the game, run webview/setup-webview.sh: it downloads the Chromium Embedded Framework (about 330 MB,
checked against a pinned SHA-256) into the game's user folder. It needs a system that lets programs make user
namespaces (Chromium's sandbox); the pages never run without the sandbox. webview/setup-webview.sh --uninstall removes
it again."""
HERE = os.path.dirname(os.path.abspath(__file__))
sys.dont_write_bytecode = True
sys.path.insert(0, HERE)
import release_name  # noqa: E402
import update_pack  # noqa: E402
REPO = os.path.dirname(os.path.dirname(HERE))
# denoiser-setup/: engine/denoiser files, same relative layout so build.sh runs unchanged. The list is the allow-list of
# tools/release/package-check.py (DENOISER_SETUP); the scripts are programs.
DENOISER_SETUP = ["setup-denoiser.sh", "setup-denoiser.ps1", "sdk-pin.txt", "build.sh", "pt_denoiser_api.h",
                  "ngx/pt_denoiser_ngx.cpp", "ngx/LICENSE-EXCEPTION.txt"]
# nifxml/: niftools nif.xml and its GPL-3.0 licence from the external/nifxml submodule (package-check.py's NIFXML_FILES)
NIFXML_FILES = ["nif.xml", "LICENSE"]
# tools/android: the scripts published beside the APK (package-check.py's COPY_SCRIPTS)
COPY_SCRIPTS = {"copy-game-files.bat": b"\r\n", "copy-game-files.sh": b"\n"}
# webview/ (Linux): engine/webhost files beside the built renderer; package-check.py's WEBVIEW is the whole folder
WEBVIEW_SETUP = ["cef-pin.txt", "setup-webview.sh"]


def release_repository():
    """The repository whose release job makes this package, None anywhere else."""
    return os.environ.get("MS2_RELEASE_REPOSITORY") or None


def release_tag(sha):
    """The tag of the release the package is of, or of a trial package's name."""
    if re.fullmatch("[0-9a-f]{40}", sha):
        return release_name.tag_at(sha, REPO)
    return ("version-" if release_name.is_number(sha) else "client-") + sha


def commit_time(sha):
    """When the commit was made, None for a name git does not know (a trial package)."""
    r = subprocess.run(["git", "-C", REPO, "show", "-s", "--format=%ct", sha + "^{commit}"], capture_output=True, text=True)
    return int(r.stdout) if r.returncode == 0 and r.stdout.strip().isdigit() else None


def listed(sha, files, texts, programs):
    """MS2Godot-files.txt for (path on disk, path in the package) and the texts made here."""
    rows = []
    for full, rel in files:
        with open(full, "rb") as f:
            rows.append((rel, os.path.getsize(full), hashlib.file_digest(f, "sha256").hexdigest(), rel in programs))
    rows += [(k, len(v), hashlib.sha256(v).hexdigest(), False) for k, v in texts.items()]
    return update_pack.list_text(release_tag(sha), rows, release_repository(), commit_time(sha)).encode("ascii")


def android(export, out, sha):
    apk = os.path.join(export, "MS2Godot.apk")
    if not os.path.isfile(apk):
        print(f"package.py: {export}: no MS2Godot.apk", file=sys.stderr)
        return 1
    os.makedirs(out, exist_ok=True)
    path = os.path.join(out, f"MS2Godot-{sha[:9]}-android-arm64-unsigned.apk")
    shutil.copyfile(apk, path)
    # added behind the export's files, which keep their places (the libraries are aligned)
    with zipfile.ZipFile(path, "a", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
        own = [(os.path.join(REPO, "LICENSE"), "licences/LICENSE.txt"),
               (os.path.join(HERE, "THIRD-PARTY-NOTICES.txt"), "licences/THIRD-PARTY-NOTICES.txt")]
        for full, rel in own:
            z.write(full, "assets/" + rel)
        # an app is not updated by itself; the list only says whose build it is
        z.writestr("assets/" + update_pack.LIST, listed(sha, own, {}, ()))
    print(path)
    return 0


def copy_scripts(out):
    os.makedirs(out, exist_ok=True)
    for name, end in COPY_SCRIPTS.items():
        with open(os.path.join(REPO, "tools", "android", name), "rb") as f:
            text = f.read().replace(b"\r\n", b"\n").replace(b"\n", end)
        path = os.path.join(out, name)
        with open(path, "wb") as f:
            f.write(text)
        os.chmod(path, 0o755)
        print(path)
    return 0


def main():
    if len(sys.argv) == 3 and sys.argv[1] == "copy-scripts":
        return copy_scripts(sys.argv[2])
    if len(sys.argv) != 5 or sys.argv[1] not in ("linux", "windows", "android"):
        print(__doc__, file=sys.stderr)
        return 2
    platform, export, out, sha = sys.argv[1:]
    if platform == "android":
        return android(export, out, sha)
    name = f"MS2Godot-{release_tag(sha).split("-", 1)[1]}-{platform}-x86_64"
    exe = "MS2Godot.exe" if platform == "windows" else "MS2Godot.x86_64"
    if not os.path.isfile(os.path.join(export, exe)):
        print(f"package.py: {export}: no {exe}", file=sys.stderr)
        return 1
    with open(os.path.join(HERE, "package-readme.txt"), encoding="utf-8") as f:
        readme = f.read().replace("@NAME@", release_name.number_at(sha, REPO) if len(sha) == 40 else sha).replace("@SHA@", sha).replace("@PLATFORM@", platform.capitalize()).replace("@EXE@", exe)
    readme = readme.replace("@GC@", GC_STOCK if os.environ.get("MS2_GC") == "stock" else GC_SATORI)
    host = os.environ.get("MS2_WEBHOST", "") if platform == "linux" else ""
    readme = readme.replace("@WEBVIEW@", WEB_PAGES_SETUP if host else WEB_PAGES)
    texts = {"LICENSE.txt": open(os.path.join(REPO, "LICENSE"), "rb").read(),
             "THIRD-PARTY-NOTICES.txt": open(os.path.join(HERE, "THIRD-PARTY-NOTICES.txt"), "rb").read(),
             "README.txt": readme.encode("utf-8")}
    if platform == "windows":  # the Windows text files read best with CRLF line ends
        texts = {k: v.replace(b"\r\n", b"\n").replace(b"\n", b"\r\n") for k, v in texts.items()}
    # nifxml/ stays LF on every platform so nifxml/nif.xml matches its pinned SHA-256 in package-check.py even when a
    # Windows checkout applies external/nifxml/.gitattributes (*.xml text)
    for rel in NIFXML_FILES:
        full = os.path.join(REPO, "external", "nifxml", rel)
        if not os.path.isfile(full):
            print(f"package.py: {full}: missing (run git submodule update --init external/nifxml)", file=sys.stderr)
            return 1
        with open(full, "rb") as f:
            texts[f"nifxml/{rel}"] = f.read().replace(b"\r\n", b"\n")
    files = []
    for d, dirs, fs in os.walk(export):
        dirs.sort()
        for f in sorted(fs):
            full = os.path.join(d, f)
            files.append((full, os.path.relpath(full, export).replace(os.sep, "/")))
    setup = []
    for rel in DENOISER_SETUP:
        full = os.path.join(REPO, "engine", "denoiser", rel)
        if not os.path.isfile(full):
            print(f"package.py: {full}: missing", file=sys.stderr)
            return 1
        setup.append((full, f"denoiser-setup/{rel}"))
    if host:
        for full, rel in [(host, "ms2-webhost")] + [(os.path.join(REPO, "engine", "webhost", r), r) for r in WEBVIEW_SETUP]:
            if not os.path.isfile(full):
                print(f"package.py: {full}: missing", file=sys.stderr)
                return 1
            setup.append((full, f"webview/{rel}"))
    programs = set()
    for full, rel in files:
        with open(full, "rb") as f:
            if platform == "linux" and f.read(4) == b"\x7fELF" and not rel.endswith(".so"):
                programs.add(rel)
    if platform == "linux":
        programs.update(rel for _, rel in setup if rel.endswith((".sh", "/ms2-webhost")))
    if release_repository() and commit_time(sha) is not None:
        # a game without the time of its commit is never signed (update_text.py), so its release would have no Update button
        dll = os.path.join(export, update_pack.DATA_DIR[platform], "MS2Godot.dll")
        with open(dll, "rb") as f:
            if update_pack.stamp(commit_time(sha)) not in f.read():
                print(f"package.py: {dll} does not name the time of commit {sha} (game/MS2Godot.csproj, Ms2UpdateMetadata)", file=sys.stderr)
                return 1
    texts[update_pack.SWITCH] = update_pack.switch_pack()
    texts[update_pack.LIST] = listed(sha, files + setup, texts, programs)
    os.makedirs(out, exist_ok=True)
    if platform == "windows":
        path = os.path.join(out, name + ".zip")
        with zipfile.ZipFile(path, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
            for full, rel in files:
                z.write(full, f"{name}/{rel}")
            for full, rel in setup:
                z.write(full, f"{name}/{rel}")
            for k, v in texts.items():
                z.writestr(f"{name}/{k}", v)
    else:
        path = os.path.join(out, name + ".tar.xz")
        with tarfile.open(path, "w:xz") as t:
            for full, rel in files:
                ti = t.gettarinfo(full, f"{name}/{rel}")
                ti.uid = ti.gid = 0
                ti.uname = ti.gname = ""
                # Godot's export copies the .NET folder without the executable bits; the programs in it (createdump,
                # crossgen2) get them back here, so a read-only install can still run the per-install compile
                ti.mode = 0o755 if rel in programs else 0o644
                with open(full, "rb") as f:
                    t.addfile(ti, f)
            for full, rel in setup:
                ti = t.gettarinfo(full, f"{name}/{rel}")
                ti.uid = ti.gid = 0
                ti.uname = ti.gname = ""
                ti.mode = 0o755 if rel in programs else 0o644
                with open(full, "rb") as f:
                    t.addfile(ti, f)
            for k, v in texts.items():
                ti = tarfile.TarInfo(f"{name}/{k}")
                ti.size, ti.mode = len(v), 0o644
                t.addfile(ti, io.BytesIO(v))
    print(path)
    return 0


if __name__ == "__main__":
    sys.exit(main())
