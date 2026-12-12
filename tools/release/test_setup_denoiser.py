#!/usr/bin/env python3
"""Self-test of engine/denoiser/setup-denoiser.sh (and the parse of setup-denoiser.ps1): the parts that are not NVIDIA's.

No network and no NVIDIA SDK: the "SDK" is a few dummy files served from a local folder through file:// URLs, with their
own pin file, and a stand-in build.sh. CI never downloads the real SDK. Run: python3 tools/release/test_setup_denoiser.py
"""
import hashlib
import os
import shutil
import subprocess
import tempfile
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


class SetupScript(unittest.TestCase):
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

    def test_shell_script_syntax(self):
        r = subprocess.run(["bash", "-n", str(DEN / "setup-denoiser.sh")], stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True)
        self.assertEqual(r.returncode, 0, r.stderr)


@unittest.skipUnless(shutil.which("pwsh"), "PowerShell (pwsh) is not installed")
class PowerShellScript(unittest.TestCase):
    def test_parses(self):
        cmd = ("$e=$null; [void][System.Management.Automation.Language.Parser]::ParseFile("
               f"'{DEN / 'setup-denoiser.ps1'}',[ref]$null,[ref]$e); if ($e) {{ $e | Out-String; exit 1 }}")
        r = subprocess.run(["pwsh", "-NoProfile", "-Command", cmd], stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, timeout=120)
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)


if __name__ == "__main__":
    unittest.main()
