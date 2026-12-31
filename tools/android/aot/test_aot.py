"""python3 -m unittest tools/android/aot/test_aot.py"""
import lzma
import os
import stat
import struct
import subprocess
import sys
import tempfile
import unittest
import unittest.mock

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import aotprofile as ap   # noqa: E402
import compile as aot   # noqa: E402
import record   # noqa: E402

INT = ("System.Private.CoreLib", "System.Int32", None)
CODE = ("Ms2.UiCode", "Ui.Bag", None)
LIST = ("System.Private.CoreLib", "System.Collections.Generic.List`1", (INT,))
GAME = ("MS2Godot", "Ms2Godot.Field", None)
A = ap.Method(GAME, "Load", "void (int)", 1, None)
B = ap.Method(LIST, "Add", "void (int)", 1, None)
C = ap.Method(GAME, "Get", "T (string)", 1, (LIST,))
OF_CODE = ap.Method(("System.Private.CoreLib", "System.Collections.Generic.List`1", (("System.Private.CoreLib", "System.Lazy`1", (CODE,)),)), "Add", "void (T)", 1, None)


class ProfileTest(unittest.TestCase):
    def test_what_is_written_reads_back(self):
        self.assertEqual([A, B, C], ap.read(ap.write([A, B, C])))
        self.assertEqual([], ap.read(ap.write([])))

    def test_the_records_are_monos(self):
        """The bytes of mono/profiler/aot.c for one method: magic, version, image (name, version id), type, method, end."""
        n, t = (lambda v: struct.pack("<i", v)), (lambda s: struct.pack("<i", len(s)) + s)
        self.assertEqual(b"AOTPROFILE" + n(0x10000) + b"\1" + n(0) + t(b"MS2Godot") + t(b"") + b"\2" + n(1) + b"\x12" + n(0) + n(-1) + t(b"Ms2Godot.Field")
                         + b"\4" + n(2) + n(1) + n(-1) + n(1) + t(b"Load") + t(b"void (int)") + b"\0" + n(0), ap.write([A]))

    def test_a_merge_holds_each_method_once_and_nothing_of_what_is_left_out(self):
        got = ap.merge([[A, B], [C, B, OF_CODE], [ap.Method(CODE, "Open", "void ()", 0, None)]], ["Ms2.UiCode"])
        self.assertEqual({A, B, C}, set(got))
        self.assertEqual(3, len(got))
        self.assertEqual(got, ap.merge([[C], [B, A]]))

    def test_a_damaged_profile_is_refused(self):
        good = ap.write([A, B, C])
        for bad in (b"", b"MZ" + good, good[:40], good[:-5], good.replace(b"AOTPROFILE\0\0\1\0", b"AOTPROFILE\0\0\2\0")):
            with self.assertRaises(ValueError):
                ap.read(bad)

    def test_the_kept_profile_holds_the_apps_own_code_and_nothing_made_from_the_game(self):
        methods = ap.read(ap.load(os.path.join(HERE, "client.aotprofile.xz")))
        used = set().union(*map(ap.assemblies, methods))
        self.assertGreater(sum(m.type[0] == "MS2Godot" for m in methods), 10000)
        self.assertLessEqual({"MS2Godot", "GodotSharp", "Ms2.Ui", "System.Private.CoreLib"}, used)
        self.assertNotIn("Ms2.UiCode", used)
        self.assertEqual(methods, ap.merge([methods]))


# stands in for mono-aot-cross: writes the library its options name, or fails for the assembly FAIL names
COMPILER = """#!/usr/bin/env python3
import os, sys
o = dict(p.split("=", 1) for p in sys.argv[2][6:].split(",") if "=" in p)
name = os.path.basename(sys.argv[3])
print("Compiled: 7/9")
if name == "MS2Godot.dll" and os.environ.get("GONE"):
    print("Unable to load method 'Load' from class 'Ms2Godot.Field', not found.\\nUnable to load method 'Get' because its class 'Ms2Godot.Field' is not loaded.")
print("Unable to load method 'Add' because its class 'System.Collections.Generic.List`1' is not loaded.")
if name == os.environ.get("FAIL"): sys.exit("cannot")
assert "profile-only" in sys.argv[2] and open(o["profile"], "rb").read(10) == b"AOTPROFILE" and os.environ["MONO_PATH"] == os.path.dirname(sys.argv[3])
assert all(os.access(o["tool-prefix"] + o[t], os.X_OK) for t in ("as-name", "ld-name"))
open(o["outfile"], "wb").write(b"code")
"""


class CompileTest(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory(prefix="aot-test-")
        self.addCleanup(tmp.cleanup)
        self.out, self.ndk = os.path.join(tmp.name, "publish"), os.path.join(tmp.name, "ndk")
        clang = os.path.join(self.ndk, "toolchains", "llvm", "prebuilt", "linux-x86_64", "bin")
        os.makedirs(self.out)
        os.makedirs(clang)
        for n in ("MS2Godot.dll", "System.Private.CoreLib.dll", "Unused.dll"):
            open(os.path.join(self.out, n), "w").close()
        open(os.path.join(clang, "clang"), "w").close()
        self.compiler, self.profile = os.path.join(tmp.name, "mono-aot-cross"), os.path.join(tmp.name, "p.xz")
        with open(self.compiler, "w") as f:
            f.write(COMPILER)
        os.chmod(self.compiler, os.stat(self.compiler).st_mode | stat.S_IXUSR)
        with lzma.open(self.profile, "wb") as f:
            f.write(ap.write([A, B, ap.Method(("Gone", "X.Y", None), "Z", "void ()", 0, None)]))

    def run_it(self, **env):
        return subprocess.run([sys.executable, "-I", os.path.join(HERE, "compile.py"), self.out, "--rid", "android-arm64", "--compiler", self.compiler,
                               "--ndk", self.ndk, "--profile", self.profile], capture_output=True, text=True, env={**os.environ, **env})

    def libraries(self):
        return sorted(n for n in os.listdir(self.out) if n.endswith(".so"))

    def test_each_assembly_with_methods_in_the_profile_gets_its_library(self):
        r = self.run_it()
        self.assertEqual(0, r.returncode, r.stderr)
        self.assertEqual(["libMS2Godot.dll.so", "libSystem.Private.CoreLib.dll.so"], self.libraries())
        self.assertIn("AOT: 14 methods in 2 libraries", r.stdout)

    def test_a_failure_names_the_assembly_and_fails_the_export(self):
        r = self.run_it(FAIL="System.Private.CoreLib.dll")
        self.assertEqual(1, r.returncode)
        self.assertIn("System.Private.CoreLib.dll: rc 1", r.stderr)

    def test_without_the_game_or_the_ndk_it_says_so(self):
        os.remove(os.path.join(self.out, "MS2Godot.dll"))
        self.assertIn("no MS2Godot.dll", self.run_it().stderr)
        self.ndk += "-none"
        open(os.path.join(self.out, "MS2Godot.dll"), "w").close()
        r = self.run_it()
        self.assertNotEqual(0, r.returncode)
        self.assertIn("engine/android-sdk.sh", r.stderr)

    def test_an_export_says_when_the_recording_has_fallen_behind(self):
        self.assertNotIn("new recording", self.run_it().stdout)
        r = self.run_it(GONE="1")
        self.assertEqual(0, r.returncode)
        self.assertIn("AOT profile: make a new recording, 2 of its 1 methods of our own code are gone", r.stdout)

    def test_generated_names_follow_the_present_numbers(self):
        def call(cls, name):
            return ap.Method(("MS2Godot", cls, None), f"<GetGodotPropertyTrampolines>g__trampoline_{name}", "void ()", 0, None)
        with open(os.path.join(self.out, "MS2Godot.dll"), "wb") as f:
            f.write(b"\0".join(b"<GetGodotPropertyTrampolines>g__trampoline_" + n for n in (b"get_a|1_12", b"get_a|1_7", b"get_ab|1_3", b"get_a|0_4")) + b"\0")
        methods, names = aot.renumbered([A, call("X", "get_a|1_11"), call("X", "get_gone|1_5")], self.out)
        self.assertEqual([A, call("X", "get_a|1_12"), call("X", "get_a|1_7"), call("X", "get_gone|1_5")], methods)
        self.assertEqual({call("X", "get_a|1_12").name, call("X", "get_a|1_7").name}, names)

    def test_what_makes_a_recording_stale(self):
        self.assertIsNone(aot.stale(50, 1000, 30))
        self.assertIsNone(aot.stale(0, 0, None))
        self.assertIn("51 of its 1000", aot.stale(51, 1000, None))
        self.assertEqual("it is 31 days old", aot.stale(0, 1000, 31))

    def test_the_age_is_that_of_the_commit(self):
        days = aot.recorded_days_ago(self.profile)
        self.assertIsNone(days)
        git = lambda *a, **env: subprocess.run(["git", "-C", self.out, "-c", "user.name=t", "-c", "user.email=t@t", *a], check=True, capture_output=True, env={**os.environ, **env})
        git("init", "-q")
        git("add", "Unused.dll")
        git("commit", "-qm", "x", GIT_COMMITTER_DATE="2020-01-01T00:00:00Z")
        self.assertGreater(aot.recorded_days_ago(os.path.join(self.out, "Unused.dll")), 2000)
        git("commit", "-qm", "later", "--allow-empty")
        shallow = self.out + "-shallow"
        subprocess.run(["git", "clone", "-q", "--depth", "1", "file://" + self.out, shallow], check=True, capture_output=True)
        self.assertIsNone(aot.recorded_days_ago(os.path.join(shallow, "Unused.dll")), "its one commit would make every file new")

    def test_the_ndk_is_the_pinned_one(self):
        r = subprocess.run([sys.executable, "-I", os.path.join(HERE, "compile.py"), self.out, "--rid", "android-arm64", "--compiler", self.compiler,
                            "--profile", self.profile], capture_output=True, text=True, env={**os.environ, "ANDROID_HOME": "/nonexistent/sdk"})
        self.assertRegex(r.stderr, r"/nonexistent/sdk/ndk/\d+\.\d+\.\d+/toolchains/")


class RecordTest(unittest.TestCase):
    """The steps of record.py against a stand-in for adb that keeps what it is told."""

    # what the client says up to the first map, in its order
    LOG = ("recording to /data/x\nflow: Launcher -> Launcher\naudio: bgm cue 15 seg 35 -> A\ncharacter select: field B (map 4)\n"
           "live: RequestFieldEnter map 7\nloading screen closed (process frame 675)\n")

    def play(self, old=(), new=(A, B, OF_CODE), log=LOG, warps=(7, 8), said=None):
        tmp = tempfile.TemporaryDirectory(prefix="record-test-")
        self.addCleanup(tmp.cleanup)
        out, told = os.path.join(tmp.name, "p.xz"), []
        if old:
            ap.save(out, list(old))
        with open(os.path.join(tmp.name, "pw"), "w") as f:
            f.write("it's a secret\n")

        def run(device, *args, stdin=None, timeout=0):
            told.append((args, stdin or ""))
            if args[0] == "logcat":
                return log + "".join(f"ResponseFieldEnter sent, portal -1, map {m}, x\n" * s.count(f"/warp%s{m}") for m in warps for _, s in told)
            if args[0] == "pull":
                with open(args[2], "wb") as f:
                    f.write(ap.write(list(new)))
            return {"wm size\n": "Physical size: 1440x3120", f"ls {record.OUT} 2>/dev/null || true\n": record.OUT}.get(stdin, "1")

        old_argv, sys.argv = sys.argv, ["record.py", "x.apk", "--user", "me", "--password-file", os.path.join(tmp.name, "pw"), "--maps", "7,8", "--out", out]
        with unittest.mock.patch.object(record.Device, "run", run), unittest.mock.patch.object(record.time, "sleep"), \
                unittest.mock.patch.object(record, "install"), unittest.mock.patch("builtins.print", said or unittest.mock.Mock()):
            try:
                record.main()
            finally:
                sys.argv = old_argv
                self.told = told
        return ap.read(ap.load(out))

    def test_it_plays_the_steps_and_keeps_what_ran(self):
        self.assertEqual({A, B}, set(self.play(old=[A, C])))
        said = "".join(s for _, s in self.told)
        self.assertIn("input text 'it'\"'\"'s%sa%ssecret'", said)
        self.assertLess(said.index("input swipe 1560 902"), said.index("input swipe 2738 1328"), "the question about the last run goes first")
        self.assertLess(said.index("input text me"), said.index("/warp%s7"))
        self.assertLess(said.index("/warp%s7"), said.index("/warp%s8"))
        self.assertFalse(any("secret" in x for args, _ in self.told for x in args), "the password stands in no command line")
        self.assertIn(f"setprop wrap.{record.APP} ''", said)

    def test_an_account_without_warp_still_makes_a_recording(self):
        with unittest.mock.patch.object(record.time, "monotonic", side_effect=range(0, 100000, 50)):
            self.assertEqual({A, B}, set(self.play(warps=())))
        said = "".join(s for _, s in self.told)
        self.assertIn("/warp%s7", said)
        self.assertNotIn("/warp%s8", said)

    def test_a_recorder_that_does_not_load_is_noticed_at_once(self):
        with self.assertRaisesRegex(RuntimeError, "not in the log after 60 s: recording to"):
            with unittest.mock.patch.object(record.time, "monotonic", side_effect=range(0, 100000, 50)):
                self.play(log=self.LOG.replace("recording to", ""))
        self.assertFalse(any("input" in s for _, s in self.told))

    def test_a_login_that_is_refused_is_named(self):
        with self.assertRaisesRegex(RuntimeError, "character select: field .*login: refused, state 8"):
            with unittest.mock.patch.object(record.time, "monotonic", side_effect=range(0, 100000, 50)):
                self.play(log="recording to x\nflow: Launcher -> Launcher\nbgm cue 15 seg 35\nlogin: refused, state 8\n")

    def test_the_app_it_leaves_has_no_compiled_code_and_it_says_so(self):
        with unittest.mock.patch("builtins.print") as said:
            self.play(said=said)
        self.assertIn("install the APK again", said.call_args[0][0])

    def test_a_session_that_missed_a_part_replaces_nothing(self):
        with self.assertRaisesRegex(RuntimeError, "nothing written"):
            self.play(old=[A, B, C], new=[A])
        with self.assertRaisesRegex(RuntimeError, "not in the log|has ended"):
            with unittest.mock.patch.object(record.time, "monotonic", side_effect=range(0, 100000, 50)):
                self.play(log="")


if __name__ == "__main__":
    unittest.main()
