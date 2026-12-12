#!/usr/bin/env python3
"""Self-test of engine/denoiser/setup-denoiser.sh (and the parse of setup-denoiser.ps1): the parts that are not NVIDIA's.

No network and no NVIDIA SDK: the "SDK" is a few dummy files served from a local folder through file:// URLs, with their
own pin file, and a stand-in build.sh. CI never downloads the real SDK. Run: python3 tools/release/test_setup_denoiser.py
"""
import functools
import hashlib
import http.server
import os
import shutil
import subprocess
import tempfile
import threading
import unittest
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
DEN = REPO / "engine" / "denoiser"

FAKE_BUILD = """#!/usr/bin/env bash
# stand-in for build.sh: same arguments, makes the two output files
while [ $# -gt 0 ]; do case "$1" in --out) out=$2; shift 2 ;; *) shift ;; esac; done
mkdir -p "$out"
echo plugin > "$out/pt_denoiser.so"
echo model > "$out/libnvidia-ngx-dlssd.so.0"
"""


def sha(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


class Fixture(unittest.TestCase):
    """A package-like folder, a served dummy "SDK" with its own pin file, and a card list."""

    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp(prefix="setup-denoiser-test-"))
        self.addCleanup(shutil.rmtree, self.tmp, ignore_errors=True)
        # a package-like layout: <game>/denoiser-setup/{setup-denoiser.sh,build.sh,sdk-pin.txt}
        self.game = self.tmp / "game"
        self.setup = self.game / "denoiser-setup"
        self.setup.mkdir(parents=True)
        (self.game / "MS2Godot.x86_64").write_text("x")
        shutil.copy(DEN / "setup-denoiser.sh", self.setup / "setup-denoiser.sh")
        (self.setup / "build.sh").write_text(FAKE_BUILD)
        # the served "SDK"
        self.served = self.tmp / "served"
        (self.served / "include").mkdir(parents=True)
        self.files = {
            "LICENSE.txt": b"FAKE LICENCE TEXT\n",
            "include/a.h": b"// dummy header\n",
            "lib/linux.a": b"dummy linux lib\n",
            "lib/windows.lib": b"dummy windows lib\n",
        }
        for name, data in self.files.items():
            p = self.served / name
            p.parent.mkdir(parents=True, exist_ok=True)
            p.write_bytes(data)
        self.pin = self.setup / "sdk-pin.txt"
        self.pin.write_text(
            "repo test/sdk\ncommit 0000\nversion 1.2.3\n"
            f"{sha(self.files['LICENSE.txt'])} all LICENSE.txt\n"
            f"{sha(self.files['include/a.h'])} all include/a.h\n"
            f"{sha(self.files['lib/linux.a'])} linux lib/linux.a\n"
            f"{sha(self.files['lib/windows.lib'])} windows lib/windows.lib\n")
        self.data = self.tmp / "data"
        self.gpus = self.tmp / "gpus.txt"
        self.gpus.write_text("NVIDIA GeForce RTX 3060, 580.95.05\n")


class SetupScript(Fixture):
    def run_script(self, *args, stdin="", gpus="default", extra_env=None):
        env = {k: v for k, v in os.environ.items() if not k.startswith("MS2_SETUP_")}
        env.update({
            "MS2_SETUP_BASE_URL": self.served.as_uri(),
            "MS2_SETUP_DATA_DIR": str(self.data),
            "MS2_SETUP_SKIP_TOOLCHAIN_CHECK": "1",
        })
        if gpus == "default":
            env["MS2_SETUP_GPU_LIST"] = str(self.gpus)
        elif gpus is not None:
            self.gpus.write_text(gpus)
            env["MS2_SETUP_GPU_LIST"] = str(self.gpus)
        env.update(extra_env or {})
        return subprocess.run(["bash", str(self.setup / "setup-denoiser.sh"), *args], input=stdin, env=env,
                              stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, timeout=120)

    # --- arguments
    def test_help_and_unknown_option(self):
        r = self.run_script("--help")
        self.assertEqual(r.returncode, 0)
        self.assertIn("--accept-nvidia-licence", r.stdout)
        r = self.run_script("--bogus")
        self.assertEqual(r.returncode, 2)
        self.assertIn("unknown option", r.stderr)
        r = self.run_script("--game-dir")
        self.assertEqual(r.returncode, 2)

    def test_game_dir_must_exist(self):
        r = self.run_script("--game-dir", str(self.tmp / "nope"))
        self.assertEqual(r.returncode, 1)
        self.assertIn("is not a folder", r.stderr)

    # --- card and driver check, before any download
    def assert_nothing_downloaded(self):
        self.assertFalse(self.data.exists(), "something was downloaded before the card check passed")

    def test_non_rtx_card_stops(self):
        r = self.run_script(gpus="NVIDIA GeForce GTX 1080, 580.95.05\n")
        self.assertEqual(r.returncode, 1)
        self.assertIn("no NVIDIA RTX card", r.stderr)
        self.assert_nothing_downloaded()

    def test_no_nvidia_card_stops(self):
        r = self.run_script(gpus="AMD Radeon RX 7800 XT, 24.1\n")
        self.assertEqual(r.returncode, 1)
        self.assertIn("no NVIDIA RTX card", r.stderr)
        self.assert_nothing_downloaded()

    def test_old_driver_stops(self):
        r = self.run_script(gpus="NVIDIA GeForce RTX 3060, 570.12\n")
        self.assertEqual(r.returncode, 1)
        self.assertIn("too old", r.stderr)
        self.assert_nothing_downloaded()

    def test_rtx_on_second_line_passes_the_check(self):
        r = self.run_script("--accept-nvidia-licence", gpus="NVIDIA GeForce GTX 1050, 580.1\nNVIDIA RTX A2000, 581.0\n")
        self.assertEqual(r.returncode, 0, r.stderr)

    # --- licence
    def test_licence_refused(self):
        for answer in ("no\n", "\n", "y\n", ""):
            with self.subTest(answer=answer):
                r = self.run_script(stdin=answer)
                self.assertEqual(r.returncode, 1)
                self.assertIn("FAKE LICENCE TEXT", r.stdout)
                self.assertIn("licence was not accepted", r.stderr)
                self.assertFalse((self.data / "sdk" / "include" / "a.h").exists())
                self.assertFalse((self.game / "denoiser").exists())

    # --- SHA mismatch
    def test_sha_mismatch_stops(self):
        (self.served / "include" / "a.h").write_bytes(b"// changed upstream\n")
        r = self.run_script("--accept-nvidia-licence")
        self.assertEqual(r.returncode, 1)
        self.assertIn("does not match the pinned value", r.stderr)
        self.assertFalse((self.data / "sdk" / "include" / "a.h").exists())
        self.assertFalse((self.data / "sdk" / "include" / "a.h.part").exists())
        self.assertFalse((self.game / "denoiser").exists())

    def test_licence_sha_mismatch_stops_before_the_prompt(self):
        (self.served / "LICENSE.txt").write_bytes(b"another text\n")
        r = self.run_script(stdin="yes\n")
        self.assertEqual(r.returncode, 1)
        self.assertIn("does not match the pinned value", r.stderr)
        self.assertNotIn("Do you accept", r.stdout)

    # --- install, rerun, uninstall
    def test_install_rerun_uninstall(self):
        r = self.run_script(stdin="yes\n")
        self.assertEqual(r.returncode, 0, r.stderr)
        den = self.game / "denoiser"
        self.assertEqual(sorted(p.name for p in den.iterdir()), ["libnvidia-ngx-dlssd.so.0", "pt_denoiser.so"])
        self.assertTrue((self.data / "sdk" / "lib" / "linux.a").exists())
        self.assertFalse((self.data / "sdk" / "lib" / "windows.lib").exists(), "a Windows-only file was downloaded")
        self.assertIn("downloading include/a.h", r.stdout)
        self.assertIn("Path tracing denoiser plugin ready", r.stdout)
        # rerun: same SDK, no new download, files replaced
        r = self.run_script("--accept-nvidia-licence")
        self.assertEqual(r.returncode, 0, r.stderr)
        self.assertNotIn("downloading", r.stdout)
        self.assertIn("replacing", r.stdout)
        # a file that is not ours stays
        (self.game / "denoiser" / "mine.txt").write_text("keep")
        r = self.run_script("--uninstall")
        self.assertEqual(r.returncode, 0, r.stderr)
        self.assertEqual([p.name for p in den.iterdir()], ["mine.txt"])
        self.assertFalse(self.data.exists())
        self.assertTrue((self.game / "MS2Godot.x86_64").exists())
        r = self.run_script("--uninstall")
        self.assertEqual(r.returncode, 0)
        self.assertIn("Nothing to remove", r.stdout)

    def test_uninstall_removes_empty_denoiser_folder(self):
        self.assertEqual(self.run_script("--accept-nvidia-licence").returncode, 0)
        self.assertEqual(self.run_script("--uninstall").returncode, 0)
        self.assertFalse((self.game / "denoiser").exists())

    def test_two_game_folders_both_uninstalled(self):
        other = self.game.parent / "game2"
        other.mkdir()
        (other / "MS2Godot.x86_64").write_text("x")
        self.assertEqual(self.run_script("--accept-nvidia-licence").returncode, 0)
        self.assertEqual(self.run_script("--accept-nvidia-licence", "--game-dir", str(other)).returncode, 0)
        self.assertTrue((other / "denoiser" / "pt_denoiser.so").exists())
        self.assertTrue((self.game / "denoiser" / "pt_denoiser.so").exists())
        self.assertEqual(self.run_script("--uninstall").returncode, 0)
        self.assertFalse((other / "denoiser").exists())
        self.assertFalse((self.game / "denoiser").exists())

    def test_uninstall_without_install_touches_nothing(self):
        (self.game / "denoiser").mkdir()
        (self.game / "denoiser" / "pt_denoiser.so").write_text("not made by the script")
        r = self.run_script("--uninstall")
        self.assertEqual(r.returncode, 0)
        self.assertTrue((self.game / "denoiser" / "pt_denoiser.so").exists())

    def test_build_failure_installs_nothing(self):
        (self.setup / "build.sh").write_text("#!/usr/bin/env bash\nexit 3\n")
        r = self.run_script("--accept-nvidia-licence")
        self.assertEqual(r.returncode, 1)
        self.assertIn("the build failed", r.stderr)
        self.assertFalse((self.game / "denoiser").exists())

    def test_game_dir_without_the_game_is_refused(self):
        empty = self.tmp / "empty"
        empty.mkdir()
        r = self.run_script("--accept-nvidia-licence", "--game-dir", str(empty))
        self.assertEqual(r.returncode, 1)
        self.assertIn("no MS2Godot.x86_64", r.stderr)
        self.assertFalse((empty / "denoiser").exists())
        r = self.run_script("--accept-nvidia-licence", "--game-dir", str(empty), extra_env={"MS2_SETUP_ANY_DIR": "1"})
        self.assertEqual(r.returncode, 0, r.stderr)
        self.assertTrue((empty / "denoiser" / "pt_denoiser.so").exists())

    def test_any_dir_override_is_exactly_1(self):
        empty = self.tmp / "empty"
        empty.mkdir()
        for v in ("yes", "0", "true"):
            r = self.run_script("--accept-nvidia-licence", "--game-dir", str(empty), extra_env={"MS2_SETUP_ANY_DIR": v})
            self.assertEqual(r.returncode, 1, v)
            self.assertIn("no MS2Godot.x86_64", r.stderr)
        self.assertFalse((empty / "denoiser").exists())

    def test_uninstall_removes_a_half_written_copy_left_by_an_interrupted_install(self):
        self.assertEqual(self.run_script("--accept-nvidia-licence").returncode, 0)
        den = self.game / "denoiser"
        (den / "pt_denoiser.so").unlink()
        (den / "pt_denoiser.so.tmp").write_text("half")   # what a Ctrl-C in the middle of a copy leaves
        r = self.run_script("--uninstall")
        self.assertEqual(r.returncode, 0, r.stderr)
        self.assertFalse(den.exists())
        self.assertFalse(self.data.exists())

    def test_uninstall_does_not_need_the_game_folder(self):
        other = self.tmp / "game2"
        other.mkdir()
        (other / "MS2Godot.x86_64").write_text("x")
        self.assertEqual(self.run_script("--accept-nvidia-licence", "--game-dir", str(other)).returncode, 0)
        shutil.rmtree(other)
        r = self.run_script("--uninstall", "--game-dir", str(other))
        self.assertEqual(r.returncode, 0, r.stderr)
        self.assertFalse(self.data.exists())

    def test_uninstall_after_a_refused_licence_removes_the_download_folder(self):
        self.assertEqual(self.run_script(stdin="no\n").returncode, 1)
        self.assertTrue((self.data / "sdk" / "LICENSE.txt").exists())
        r = self.run_script("--uninstall")
        self.assertEqual(r.returncode, 0, r.stderr)
        self.assertFalse(self.data.exists())

    def test_uninstall_after_a_failed_build_removes_the_download_folder(self):
        (self.setup / "build.sh").write_text("#!/usr/bin/env bash\nexit 3\n")
        self.assertEqual(self.run_script("--accept-nvidia-licence").returncode, 1)
        self.assertTrue(self.data.exists())
        self.assertEqual(self.run_script("--uninstall").returncode, 0)
        self.assertFalse(self.data.exists())

    def test_uninstall_leaves_a_folder_the_script_did_not_make(self):
        self.data.mkdir()
        (self.data / "mine.txt").write_text("keep")
        r = self.run_script("--uninstall")
        self.assertEqual(r.returncode, 0)
        self.assertTrue((self.data / "mine.txt").exists())

    def test_a_copy_that_stops_half_way_is_still_uninstalled(self):
        real_cp = shutil.which("cp")
        stub = self.tmp / "stubbin"
        stub.mkdir()
        # a cp that fails for the plugin file only (the model library sorts first and is copied before it)
        stub_text = ("#!/bin/bash\n"
                     'for a in "$@"; do case "$a" in */pt_denoiser.so*) exit 1 ;; esac; done\n'
                     f'exec {real_cp} "$@"\n')
        (stub / "cp").write_text(stub_text)
        (stub / "cp").chmod(0o755)
        r = self.run_script("--accept-nvidia-licence", extra_env={"PATH": f"{stub}:{os.environ['PATH']}"})
        self.assertEqual(r.returncode, 1)
        self.assertIn("cannot copy", r.stderr)
        self.assertTrue((self.game / "denoiser" / "libnvidia-ngx-dlssd.so.0").exists())
        self.assertEqual(self.run_script("--uninstall").returncode, 0)
        self.assertFalse((self.game / "denoiser").exists())
        self.assertFalse(self.data.exists())

    @unittest.skipIf(os.geteuid() == 0, "root ignores file modes")
    def test_unwritable_data_folder_and_list_are_reported(self):
        self.data.mkdir()
        self.data.chmod(0o555)
        self.addCleanup(self.data.chmod, 0o755)
        r = self.run_script("--accept-nvidia-licence")
        self.assertEqual(r.returncode, 1)
        self.assertIn("cannot write", r.stderr)
        self.data.chmod(0o755)
        self.assertEqual(self.run_script("--accept-nvidia-licence").returncode, 0)
        other = self.tmp / "game2"
        other.mkdir()
        (other / "MS2Godot.x86_64").write_text("x")
        (self.data / "installed.txt").chmod(0o444)
        r = self.run_script("--accept-nvidia-licence", "--game-dir", str(other))
        self.assertEqual(r.returncode, 1)
        self.assertIn("cannot write", r.stderr)

    def test_game_dir_detection(self):
        (self.game / "MS2Godot.x86_64").unlink()
        r = self.run_script("--accept-nvidia-licence")
        self.assertEqual(r.returncode, 1)
        self.assertIn("no MS2Godot.x86_64", r.stderr)


class RealPin(unittest.TestCase):
    """The pin file that ships: shape only (the files themselves are NVIDIA's and are never fetched here)."""

    def test_pin_shape(self):
        keys = {}
        entries = []
        for line in (DEN / "sdk-pin.txt").read_text().splitlines():
            if not line.strip() or line.startswith("#"):
                continue
            parts = line.split()
            if parts[0] in ("repo", "commit", "version"):
                keys[parts[0]] = parts[1]
            else:
                entries.append(parts)
        self.assertEqual(sorted(keys), ["commit", "repo", "version"])
        self.assertRegex(keys["commit"], r"^[0-9a-f]{40}$")
        self.assertTrue(keys["version"].startswith("310.9."))
        self.assertIn("LICENSE.txt", [e[2] for e in entries])
        for sum_, plat, path in entries:
            self.assertRegex(sum_, r"^[0-9a-f]{64}$", path)
            self.assertIn(plat, ("all", "linux", "windows"))
            self.assertNotIn("..", path)
            self.assertFalse(path.startswith("/"))
        self.assertTrue(any(e[1] == "linux" for e in entries))
        self.assertTrue(any(e[1] == "windows" for e in entries))

    def test_scripts_do_not_carry_nvidia_files(self):
        for name in ("setup-denoiser.sh", "setup-denoiser.ps1", "sdk-pin.txt"):
            self.assertLess((DEN / name).stat().st_size, 40_000, name)

    def test_powershell_paths_are_literal(self):
        # a folder like "Games [EU]" is a wildcard pattern to these cmdlets unless the path goes in -LiteralPath
        import re
        bad = []
        for n, line in enumerate((DEN / "setup-denoiser.ps1").read_text(encoding="utf-8").splitlines(), 1):
            if re.search(r"\b(Test-Path|Resolve-Path|Get-ChildItem|Get-Content|Copy-Item|Move-Item|Get-FileHash|Get-Item|"
                         r"Remove-Item|Set-Content|Add-Content)\b", line) and "LiteralPath" not in line and not line.lstrip().startswith("#"):
                bad.append(f"{n}: {line.strip()}")
        self.assertEqual(bad, [])

    def test_shell_script_syntax(self):
        r = subprocess.run(["bash", "-n", str(DEN / "setup-denoiser.sh")], stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True)
        self.assertEqual(r.returncode, 0, r.stderr)


@unittest.skipUnless(shutil.which("pwsh"), "PowerShell (pwsh) is not installed")
class PowerShellScript(Fixture):
    """The parts of setup-denoiser.ps1 that do not build: it parses, stops on the wrong card, asks for the licence, checks
    every SHA-256 and uninstalls. (Its build step needs the Microsoft C++ tools and runs only on Windows.)"""

    def setUp(self):
        super().setUp()
        shutil.copy(DEN / "setup-denoiser.ps1", self.setup / "setup-denoiser.ps1")
        (self.game / "MS2Godot.exe").write_text("x")
        class Quiet(http.server.SimpleHTTPRequestHandler):
            def log_message(self, *a, **k):
                pass
        handler = functools.partial(Quiet, directory=str(self.served))
        self.httpd = http.server.ThreadingHTTPServer(("127.0.0.1", 0), handler)
        threading.Thread(target=self.httpd.serve_forever, daemon=True).start()
        self.addCleanup(self.httpd.server_close)
        self.addCleanup(self.httpd.shutdown)
        self.fake_build = self.tmp / "fakebuild.ps1"
        self.fake_build.write_text("param($out)\nSet-Content -LiteralPath (Join-Path $out 'pt_denoiser.dll') -Value plugin\n"
                                   "Set-Content -LiteralPath (Join-Path $out 'nvngx_dlssd.dll') -Value model\n")

    def make_game(self, name):
        d = self.tmp / name
        d.mkdir(parents=True)
        (d / "MS2Godot.exe").write_text("x")
        return d

    def run_ps(self, *args, stdin="", gpus="default", game="default", data=None, extra_env=None):
        env = {k: v for k, v in os.environ.items() if not k.startswith("MS2_SETUP_")}
        env.update({"MS2_SETUP_BASE_URL": f"http://127.0.0.1:{self.httpd.server_address[1]}",
                    "MS2_SETUP_DATA_DIR": str(data or self.data), "MS2_SETUP_SKIP_TOOLCHAIN_CHECK": "1",
                    "MS2_SETUP_FAKE_BUILD": str(self.fake_build), "PYTHONIOENCODING": "utf-8"})
        if gpus != "default":
            self.gpus.write_text(gpus)
        env["MS2_SETUP_GPU_LIST"] = str(self.gpus)
        env.update(extra_env or {})
        game_args = ["-GameDir", str(self.game if game == "default" else game)] if game is not None else []
        return subprocess.run(["pwsh", "-NoProfile", "-File", str(self.setup / "setup-denoiser.ps1"), *game_args,
                               *args], input=stdin, env=env, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, timeout=180)

    def test_parses(self):
        cmd = ("$e=$null; [void][System.Management.Automation.Language.Parser]::ParseFile("
               f"'{DEN / 'setup-denoiser.ps1'}',[ref]$null,[ref]$e); if ($e) {{ $e | Out-String; exit 1 }}")
        r = subprocess.run(["pwsh", "-NoProfile", "-Command", cmd], stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True,
                           timeout=120)
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)

    def test_wrong_card_or_driver_stops_before_a_download(self):
        for gpus, text in (("NVIDIA GeForce GTX 1080, 580.95\n", "no NVIDIA RTX card"),
                           ("AMD Radeon RX 7800 XT, 24.1\n", "no NVIDIA RTX card"),
                           ("NVIDIA GeForce RTX 3060, 570.12\n", "too old")):
            with self.subTest(gpus=gpus):
                r = self.run_ps(gpus=gpus)
                self.assertEqual(r.returncode, 1, r.stdout + r.stderr)
                self.assertIn(text, r.stderr)
                self.assertFalse(self.data.exists())

    def test_licence_refused(self):
        for answer in ("no\n", "\n", "y\n"):
            with self.subTest(answer=answer):
                r = self.run_ps(stdin=answer)
                self.assertEqual(r.returncode, 1, r.stdout + r.stderr)
                self.assertIn("FAKE LICENCE TEXT", r.stdout)
                self.assertIn("licence was not accepted", r.stderr)
                self.assertFalse((self.data / "sdk" / "include" / "a.h").exists())

    def test_sha_mismatch_stops(self):
        (self.served / "include" / "a.h").write_bytes(b"// changed upstream\n")
        r = self.run_ps("-AcceptNvidiaLicence")
        self.assertEqual(r.returncode, 1, r.stdout + r.stderr)
        self.assertIn("does not match the pinned value", r.stderr)
        self.assertFalse((self.data / "sdk" / "include" / "a.h").exists())
        self.assertFalse((self.game / "denoiser").exists())

    def test_uninstall_removes_only_what_was_installed(self):
        (self.game / "denoiser").mkdir()
        for n in ("pt_denoiser.dll", "nvngx_dlssd.dll", "mine.txt"):
            (self.game / "denoiser" / n).write_text("x")
        self.data.mkdir()
        (self.data / ".made-by-setup-denoiser").write_text("")
        (self.data / "installed.txt").write_text("\n".join(str(self.game / "denoiser" / n)
                                                          for n in ("pt_denoiser.dll", "nvngx_dlssd.dll")) + "\n")
        r = self.run_ps("-Uninstall")
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        self.assertEqual([p.name for p in (self.game / "denoiser").iterdir()], ["mine.txt"])
        self.assertFalse(self.data.exists())
        r = self.run_ps("-Uninstall")
        self.assertIn("Nothing to remove", r.stdout)


    def install_and_uninstall(self, game, data):
        r = self.run_ps("-AcceptNvidiaLicence", game=game, data=data)
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        for n in ("pt_denoiser.dll", "nvngx_dlssd.dll"):
            self.assertTrue((game / "denoiser" / n).exists(), n)
        listed = (data / "installed.txt").read_text(encoding="utf-8-sig").splitlines()
        self.assertEqual(sorted(listed), sorted(str(game / "denoiser" / n) for n in ("pt_denoiser.dll", "nvngx_dlssd.dll")))
        r = self.run_ps("-Uninstall", game=game, data=data)
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        self.assertFalse((game / "denoiser").exists())
        self.assertFalse(data.exists())

    def test_install_and_uninstall_in_a_folder_with_brackets(self):
        # [ and ] are wildcard characters to cmdlets that take a plain -Path
        self.install_and_uninstall(self.make_game("Games [EU]/MS2 [x]"), self.tmp / "data [1]")

    def test_install_and_uninstall_with_non_ascii_paths(self):
        # the list of installed files must keep the characters, or --uninstall cannot find them
        self.install_and_uninstall(self.make_game("Spiele \u00fc/\uac8c\uc784"), self.tmp / "Jos\u00e9 \ub370\uc774\ud130")

    def test_game_folder_without_the_game_is_refused_and_uninstall_does_not_need_it(self):
        empty = self.tmp / "empty"
        empty.mkdir()
        r = self.run_ps("-AcceptNvidiaLicence", game=empty)
        self.assertEqual(r.returncode, 1, r.stdout + r.stderr)
        self.assertIn("no MS2Godot.exe", r.stderr)
        self.assertFalse((empty / "denoiser").exists())
        r = self.run_ps("-AcceptNvidiaLicence", game=empty, extra_env={"MS2_SETUP_ANY_DIR": "1"})
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        gone = self.make_game("gone")
        self.assertEqual(self.run_ps("-AcceptNvidiaLicence", game=gone).returncode, 0)
        shutil.rmtree(gone)
        r = self.run_ps("-Uninstall", game=gone)
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        self.assertFalse(self.data.exists())

    def test_uninstall_removes_a_half_written_copy_left_by_an_interrupted_install(self):
        self.assertEqual(self.run_ps("-AcceptNvidiaLicence").returncode, 0)
        den = self.game / "denoiser"
        (den / "pt_denoiser.dll").unlink()
        (den / "pt_denoiser.dll.tmp").write_text("half")   # what a Ctrl-C in the middle of a copy leaves
        r = self.run_ps("-Uninstall")
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        self.assertFalse(den.exists())
        self.assertFalse(self.data.exists())

    def test_uninstall_after_a_refused_licence_removes_the_download_folder(self):
        self.assertEqual(self.run_ps(stdin="no\n").returncode, 1)
        self.assertTrue((self.data / "sdk" / "LICENSE.txt").exists())
        r = self.run_ps("-Uninstall")
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        self.assertFalse(self.data.exists())

    def test_a_card_line_without_a_comma_is_skipped(self):
        r = self.run_ps(stdin="no\n", gpus="no comma here\nNVIDIA GeForce RTX 3060, 580.95\n")
        self.assertIn("licence was not accepted", r.stderr)

    @unittest.skipIf(os.name == "nt", "symbolic links")
    def test_a_copy_that_stops_half_way_is_still_uninstalled(self):
        den = self.game / "denoiser"
        den.mkdir()
        for n in ("nvngx_dlssd.dll", "nvngx_dlssd.dll.tmp"):   # the second file cannot be written: a link to nowhere
            (den / n).symlink_to(self.tmp / "no-such-folder" / "x")
        r = self.run_ps("-AcceptNvidiaLicence")
        self.assertEqual(r.returncode, 1, r.stdout + r.stderr)
        self.assertIn("cannot copy", r.stderr)
        self.assertTrue((den / "pt_denoiser.dll").exists())
        r = self.run_ps("-Uninstall")
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        self.assertFalse((den / "pt_denoiser.dll").exists())


if __name__ == "__main__":
    unittest.main()
