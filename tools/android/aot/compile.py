#!/usr/bin/env python3
"""Compiles the C# of an Android export ahead of time: libX.dll.so beside each X.dll that has methods in the profile.

    python3 -I tools/android/aot/compile.py <publish folder> --rid android-arm64|android-x64 --compiler <mono-aot-cross>
                                            [--ndk <folder>] [--profile <file>] [--jobs N]

game/MS2Godot.csproj runs it after an Android publish; docs/android.md ("Compiled ahead of time") says why and how the profile is
made (record.py). The NDK is the one of engine/android-sdk.txt in ANDROID_HOME unless --ndk names another. Only the profile's methods are
compiled, the rest still is on the phone: it warns when the recording has fallen behind the code (stale). The libraries hold for exactly these X.dll and for
the runtime version of the compiler: Mono compares both and leaves a library that does not fit alone.
"""
import argparse
import concurrent.futures
import os
import re
import shutil
import subprocess
import sys
import tempfile
import time

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import aotprofile   # noqa: E402

HERE = os.path.dirname(os.path.abspath(__file__))
LOST, AGE = 0.05, 30   # stale: the share of the recorded methods of our own code that is gone, the days since the recording
OWN = re.compile(r"MS2Godot|Ms2\..+")
TARGETS = {"android-arm64": "aarch64-linux-android", "android-x64": "x86_64-linux-android"}
# a call Godot's source generators write for each method and property of a node class; the last number counts the class's members, so one more moves them all
GENERATED = re.compile(r"(<GetGodot\w+Trampolines>g__trampoline_\w+\|\d+_)\d+")
API = 29   # the least Android version of the app (engine/build.sh)


def wrapper(path, command):
    with open(path, "w") as f:
        f.write(f"#!/bin/sh\n{command}\n")
    os.chmod(path, 0o755)


def pinned_ndk():
    with open(os.path.join(HERE, "..", "..", "..", "engine", "android-sdk.txt"), encoding="utf-8") as f:
        folder = next(line.split()[2] for line in f if re.match(r"\w+ +ndk ", line))
    return os.path.join(os.environ.get("ANDROID_HOME", ""), folder.removeprefix("sdk/"))


def tools(folder, ndk, target):
    """The assembler and the linker by the names and with the options the compiler calls them with, both the NDK's clang."""
    clang = os.path.join(ndk, "toolchains", "llvm", "prebuilt", "linux-x86_64", "bin", "clang")
    if not os.path.isfile(clang):
        sys.exit(f"compile.py: no {clang}: engine/android-sdk.sh fetches the NDK into ANDROID_HOME (MS2_ANDROID_AOT=0 exports without)")
    # it passes GNU as its --64 for x64
    wrapper(os.path.join(folder, "as"), 'for a; do shift; [ "$a" = --64 ] || set -- "$@" "$a"; done\n'
            f'exec "{clang}" --target={target}{API} -c -x assembler "$@"')
    # -s: no symbol names; 16 KB pages: processors of newer phones; no relaxation: on arm64 it turns the adrp of a jump table's entry into
    # nop + adr where the target is near, and Mono, which reads the entry at its first call, aborts (tramp-arm64.c, mono_arch_patch_plt_entry)
    wrapper(os.path.join(folder, "ld"), f'exec "{clang}" --target={target}{API} -nostdlib -Wl,-Bsymbolic -Wl,--no-relax '
            '-Wl,-z,max-page-size=16384 -Wl,--build-id=none -s "$@"')


def stale(lost, own, days):
    """Why the recording should be made again, or None. New code is not in it either, which nothing counts but the days."""
    why = [f"{lost} of its {own} methods of our own code are gone"] if own and lost > own * LOST else []
    why += [f"it is {days} days old"] if days is not None and days > AGE else []
    return " and ".join(why) or None


def renumbered(methods, folder):
    """The methods with the generated names as the present assemblies number them, and those names. An assembly's names carry no class here:
    a method gets each number its name has, and the compiler passes over what its class does not have."""
    now, names, out = {}, set(), []
    for m in methods:
        g, name = GENERATED.fullmatch(m.name), m.type[0]
        if g and name not in now:
            now[name], path = {}, os.path.join(folder, name + ".dll")
            if os.path.isfile(path):
                with open(path, "rb") as f:
                    for n in re.finditer(GENERATED.pattern.encode(), f.read()):
                        now[name].setdefault(n[1].decode(), set()).add(n[0].decode())
        found = sorted(now[name].get(g[1], ())) if g else ()
        names.update(found)
        out += [m._replace(name=n) for n in found] or [m]
    return out, names


def recorded_days_ago(profile):
    """Days since the commit that changed the profile, None where git does not know: a shallow clone names its oldest commit for every file."""
    def git(*args):
        r = subprocess.run(["git", "-C", os.path.dirname(profile), *args], capture_output=True, text=True)
        return r.stdout.strip() if r.returncode == 0 else ""

    if not shutil.which("git") or git("rev-parse", "--is-shallow-repository") != "false":
        return None
    at = git("log", "-1", "--format=%ct", "--", os.path.basename(profile))
    return int((time.time() - int(at)) / 86400) if at else None


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("folder")
    ap.add_argument("--rid", required=True, choices=TARGETS)
    ap.add_argument("--compiler", required=True)
    ap.add_argument("--ndk", default=pinned_ndk())
    ap.add_argument("--profile", default=os.path.join(HERE, "client.aotprofile.xz"))
    ap.add_argument("--jobs", type=int, default=max(1, min(8, (os.cpu_count() or 2) - 1)))
    a = ap.parse_args()
    folder, compiler, target = os.path.abspath(a.folder), os.path.abspath(a.compiler), TARGETS[a.rid]
    methods = aotprofile.read(aotprofile.load(a.profile))
    names = [n for n in sorted({m.type[0] for m in methods}) if os.path.isfile(os.path.join(folder, n + ".dll"))]
    if "MS2Godot" not in names:
        sys.exit(f"compile.py: no MS2Godot.dll in {folder}, or none of its methods in {a.profile}")
    started = time.monotonic()
    wanted, generated = renumbered(methods, folder)
    with tempfile.TemporaryDirectory(prefix="ms2-aot-") as tmp:
        tools(tmp, a.ndk, target)
        profile = os.path.join(tmp, "profile")
        with open(profile, "wb") as f:
            f.write(aotprofile.write(wanted))

        def one(name):
            work = os.path.join(tmp, name)
            os.mkdir(work)
            out = os.path.join(folder, f"lib{name}.dll.so")
            options = ["asmwriter", f"mtriple={target}", f"tool-prefix={tmp}/", "as-name=as", "ld-name=ld", f"temp-path={work}",
                       f"outfile={out}", "nodebug", f"profile={profile}", "profile-only", "verbose"]
            if any("," in o for o in options):
                return name, "a comma in a path: the compiler cannot take it", 0, 0, 0
            r = subprocess.run([compiler, "-O=gsharedvt", "--aot=" + ",".join(options), os.path.join(folder, name + ".dll")],
                               env={**os.environ, "MONO_PATH": folder, "MONO_ENV_OPTIONS": ""}, stdout=subprocess.PIPE,
                               stderr=subprocess.STDOUT, text=True, errors="replace")
            if r.returncode or not os.path.isfile(out):
                return name, f"rc {r.returncode}\n" + r.stdout[-3000:], 0, 0, 0
            done = re.search(r"Compiled: (\d+)/", r.stdout)
            # it names what the profile has of the other assemblies too: only this one's own classes tell what is gone
            own = {m.type[1] for m in methods if m.type[0] == name and not m.type[2]}
            lost = sum(c in own and n not in generated for n, c in re.findall(r"^Unable to load method '(.*?)' (?:from|because its) class '(.*)'(?: is not loaded\.|, not found\.)$", r.stdout, re.M))
            return name, None, int(done[1]) if done else 0, os.path.getsize(out), lost

        with concurrent.futures.ThreadPoolExecutor(a.jobs) as pool:
            # the largest first: alone at the end it would keep the others' cores idle
            results = list(pool.map(one, sorted(names, key=lambda n: -os.path.getsize(os.path.join(folder, n + ".dll")))))
    failed = [(n, why) for n, why, *_ in results if why]
    for n, why in failed:
        print(f"compile.py: {n}.dll: {why}", file=sys.stderr)
    if failed:
        sys.exit(1)
    print(f"AOT: {sum(r[2] for r in results)} methods in {len(results)} libraries, {sum(r[3] for r in results) / 1e6:.1f} MB, "
          f"for {a.rid}, {time.monotonic() - started:.0f} s ({len(methods)} methods in the profile)")
    old = stale(sum(r[4] for r in results if OWN.fullmatch(r[0])), sum(bool(OWN.fullmatch(m.type[0])) and not m.type[2] for m in methods), recorded_days_ago(os.path.abspath(a.profile)))
    if old:
        print(f"AOT profile: make a new recording, {old} (tools/android/aot/record.py)")


if __name__ == "__main__":
    main()
