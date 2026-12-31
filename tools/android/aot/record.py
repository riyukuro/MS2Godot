#!/usr/bin/env python3
"""Plays the client on an emulator and records which C# methods it needs: client.aotprofile.xz, what the next exports compile ahead of time.

    python3 -I tools/android/aot/record.py <apk> --user <account> --password-file <file> [--maps 2000023,2000001] [--keep]
                                           [--out <profile>] [--device <serial>]

When: before a stable release, and when an export says "AOT profile: make a new recording". The APK is one of the present code for the
device's processor (docs/android.md, "Build it"), signed; with or without code compiled ahead of time.
What it needs: ANDROID_HOME with platform-tools and the NDK of engine/android-sdk.txt; an emulator with a system image that allows
adb root, a screen of 3120x1440, your game data already in the app and the app's setup done; a server as the first in the app's list,
reachable from the device; an account there with one character of level 10 or more, which may use /warp (without it the maps stay out).
What it plays, about four minutes: start, server list, login, character select, the first map; walk, jump, attack and the skills
of the first page; the windows of the bag, the character, the skills, the quests, the map and the options, each twice; then every
map of --maps, with the walk and the skills again. A session you play by hand counts as well: --by-hand waits for Enter instead.
The new profile replaces the old one; --keep joins the two, for a session that shows only a part of the game.
"""
import argparse
import os
import re
import shlex
import subprocess
import sys
import tempfile
import time

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import aotprofile   # noqa: E402
import compile as aot   # noqa: E402

APP, SCREEN = "org.ms2godot.client", (3120, 1440)
HERE = os.path.dirname(os.path.abspath(__file__))
FILES = f"/data/data/{APP}/files"
OUT = f"{FILES}/record.aotprofile"
CLANG = {"x86_64": "x86_64-linux-android", "arm64-v8a": "aarch64-linux-android"}
# places on the screen: the login windows, then the touch controls
CLOSE, CONNECT, USER, PASSWORD, LOGIN, START = (1560, 902), (2738, 1328), (1700, 972), (1700, 1142), (1922, 1316), (2764, 1336)
STICK, ATTACK, JUMP, SKILLS = (420, 1040), (2870, 1200), (2530, 1190), ((2750, 645), (2990, 645), (2885, 880), (2370, 930))
WINDOWS = "ICKJMO"


class Device:
    def __init__(self, serial):
        self.adb = [os.path.join(os.environ.get("ANDROID_HOME", ""), "platform-tools", "adb"), *(["-s", serial] if serial else [])]

    def run(self, *args, stdin=None, timeout=120):
        r = subprocess.run([*self.adb, *args], input=stdin, capture_output=True, text=True, errors="replace", timeout=timeout)
        if r.returncode:
            raise RuntimeError(f"adb {args[0]}: {(r.stderr or r.stdout).strip()[-300:]}")
        return r.stdout.strip()

    def shell(self, command):
        return self.run("shell", stdin=command + "\n")   # by its input: a password never stands in a command line

    def hold(self, at, ms=110, to=None):
        x, y = to or at
        self.shell(f"input swipe {at[0]} {at[1]} {x} {y} {ms}")

    def key(self, name):
        self.shell(f"input keyevent KEYCODE_{name}")

    def write(self, text):
        self.shell("input text " + shlex.quote(text.replace(" ", "%s")))

    def seen(self, pattern):
        return len(re.findall(pattern, self.run("logcat", "-d", "-s", "godot", "aotprofile")))

    def wait(self, pattern, seconds, more_than=0):
        end = time.monotonic() + seconds
        while time.monotonic() < end:
            if self.seen(pattern) > more_than:
                return
            if not self.running():
                raise RuntimeError(f"the app has ended (waiting for: {pattern})")
            time.sleep(1)
        said = re.findall(r"(?:login|flow): .*", self.run("logcat", "-d", "-s", "godot", "aotprofile"))
        raise RuntimeError(f"not in the log after {seconds} s: {pattern} (the last step there: {said[-1].strip() if said else 'none'})")

    def running(self):
        return self.shell(f"pidof {APP} || true")


def install(device, apk, ndk):
    """Installs the APK with the recorder in its library folder and without the code compiled ahead of time."""
    abi = device.shell("getprop ro.product.cpu.abi")
    device.run("install", "--no-streaming", "-r", "-d", apk, timeout=600)
    folder = device.shell(f"ls -d /data/app/*/{APP}*/lib/*").splitlines()[0]
    device.shell(f"am force-stop {APP}; rm -f {folder}/lib*.dll.so")
    with tempfile.TemporaryDirectory(prefix="ms2-record-") as tmp:
        library, mono = os.path.join(tmp, "libmono-profiler-aot.so"), os.path.join(tmp, "libmonosgen-2.0.so")
        device.run("pull", f"{folder}/libmonosgen-2.0.so", mono)   # Android finds Mono's functions only for a library that names Mono's
        subprocess.run([os.path.join(ndk, "toolchains", "llvm", "prebuilt", "linux-x86_64", "bin", "clang"), f"--target={CLANG[abi]}{aot.API}",
                        "-shared", "-fPIC", "-O2", "-Wl,--no-undefined", "-o", library, os.path.join(HERE, "record.c"), mono, "-llog"], check=True)
        device.run("push", library, f"{folder}/libmono-profiler-aot.so")
    device.shell(f"chmod 755 {folder}/libmono-profiler-aot.so; restorecon -R {folder}; rm -f {OUT} {OUT}.save; "
                 f"setprop wrap.{APP} MONO_PROFILE=aot:{OUT}")


def login(device, user, password):
    device.wait(r"flow: .*-> Launcher", 300)
    time.sleep(3)
    device.hold(CLOSE)   # the question about the run before, which was ended and not quit; an empty place of the list without it
    time.sleep(1)
    device.hold(CONNECT)
    device.wait(r"bgm cue \d+ seg", 60)   # the login page's music
    time.sleep(3)
    for place, text in (USER, user), (PASSWORD, password):
        device.hold(place)
        time.sleep(1)
        device.shell("for i in 1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 16; do input keyevent 67; done")
        device.write(text)
    device.hold(LOGIN)
    device.wait("character select: field", 120)
    time.sleep(8)
    device.hold(START)
    device.wait("loading screen closed", 180)   # the character select has none
    time.sleep(5)


def move_and_fight(device):
    for dx, dy in (300, 0), (0, -300), (-300, 0), (0, 300):
        device.hold(STICK, 1500, (STICK[0] + dx, STICK[1] + dy))
    device.hold(JUMP)
    for _ in range(2):
        device.hold(ATTACK, 1200)
        for skill in SKILLS:
            device.hold(skill)
            time.sleep(1)


def windows(device):
    for key in WINDOWS * 2:
        for _ in range(2):   # opens, closes
            device.key(key)
            time.sleep(1.5)


def warp(device, field):
    entered = rf"ResponseFieldEnter sent, portal -?\d+, map {field},"
    before = device.seen(entered)
    device.key("ENTER")
    time.sleep(1)
    device.write(f"/warp {field}")
    device.key("ENTER")
    device.wait(entered, 60, before)
    time.sleep(12)


def fetch(device, to):
    device.shell(f"touch {OUT}.save; chmod 666 {OUT}.save")
    for _ in range(60):
        time.sleep(1)
        if device.shell(f"ls {OUT} 2>/dev/null || true"):
            break
    else:
        raise RuntimeError("the recorder wrote nothing")
    device.run("pull", OUT, to)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("apk")
    ap.add_argument("--user")
    ap.add_argument("--password-file")
    ap.add_argument("--maps", default="2000023,2000001")
    ap.add_argument("--by-hand", action="store_true")
    ap.add_argument("--keep", action="store_true")
    ap.add_argument("--out", default=os.path.join(HERE, "client.aotprofile.xz"))
    ap.add_argument("--device")
    a = ap.parse_args()
    if not a.by_hand and not (a.user and a.password_file):
        ap.error("--user and --password-file, or --by-hand")
    device = Device(a.device)
    device.run("root")
    device.run("wait-for-device")
    size = tuple(map(int, re.findall(r"(\d+)x(\d+)", device.shell("wm size"))[-1]))
    if not a.by_hand and tuple(sorted(size)) != tuple(sorted(SCREEN)):
        raise RuntimeError(f"the screen is {size[0]}x{size[1]}, the steps know only {SCREEN[0]}x{SCREEN[1]}")
    install(device, a.apk, aot.pinned_ndk())
    try:
        device.run("logcat", "-c")
        device.shell(f"am start -W -n {APP}/com.godot.game.GodotAppLauncher")
        device.wait("recording to ", 60)   # the recorder's own line: without it the play is for nothing
        if a.by_hand:
            input("record.py: play, then press Enter ")
        else:
            with open(a.password_file, encoding="utf-8") as f:
                login(device, a.user, f.readline().rstrip("\r\n"))
            move_and_fight(device)
            windows(device)
            for field in filter(None, a.maps.split(",")):
                try:
                    warp(device, field)
                except RuntimeError as e:
                    if not device.running():
                        raise
                    print(f"record.py: no change of map, may the account use /warp? {e}")
                    break
                move_and_fight(device)
        with tempfile.TemporaryDirectory(prefix="ms2-record-") as tmp:
            fetch(device, os.path.join(tmp, "new"))
            new = aotprofile.read(aotprofile.load(os.path.join(tmp, "new")))
    finally:
        device.shell(f"setprop wrap.{APP} ''; am force-stop {APP}")
    old = aotprofile.read(aotprofile.load(a.out)) if os.path.isfile(a.out) else []
    # the UI code is made on the phone from the player's own files: its names stay out of git, and no library could hold it
    methods = aotprofile.merge([new, old] if a.keep else [new], ["Ms2.UiCode"])
    if len(methods) < 0.8 * len(old):
        raise RuntimeError(f"only {len(methods)} methods, the profile before has {len(old)}: nothing written (a part of the session is missing)")
    aotprofile.save(a.out, methods)
    print(f"record.py: {len(methods)} methods in {a.out} (before: {len(old)}, new: {len(set(methods) - set(old))}). "
          "The app on the device has the recorder now and no compiled code: install the APK again before you measure with it")


if __name__ == "__main__":
    try:
        main()
    except (OSError, EOFError, RuntimeError, ValueError, subprocess.SubprocessError) as e:   # EOFError: --by-hand without a terminal
        sys.exit(f"record.py: {e}")
