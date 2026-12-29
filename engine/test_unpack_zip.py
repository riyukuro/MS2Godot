#!/usr/bin/env python3
"""Tests of engine/unpack-zip.sh: python3 -I engine/test_unpack_zip.py

Every way it knows is tried with the programs this computer has; on Windows (Git Bash) the ones Windows itself brings must be there.
"""
import os
import shutil
import subprocess
import sys
import tempfile
import unittest
import zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
SCRIPT = os.path.join(HERE, "unpack-zip.sh").replace("\\", "/")
WINDOWS = os.name == "nt"
FILES = {"editor.exe": b"MZ" + bytes(range(256)) * 400, "GodotSharp/Api/Release/GodotSharp.dll": b"dll", "a folder/b c.txt": b"text"}


def bash():
    """Git Bash: the bash.exe in System32 that Windows finds first is the one of WSL."""
    if not WINDOWS:
        return shutil.which("bash")
    if os.environ.get("MS2_BASH"):
        return os.environ["MS2_BASH"]
    git = shutil.which("git")
    for up in ("..", "../..", "../../.."):
        p = os.path.normpath(os.path.join(os.path.dirname(git), up, "bin", "bash.exe")) if git else ""
        if os.path.isfile(p):
            return p
    raise RuntimeError("no Git Bash: name it in MS2_BASH")


class UnpackZip(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.mkdtemp(prefix="unpack zip ")     # a space in the path, as in many user names
        self.addCleanup(shutil.rmtree, self.tmp)
        self.zip = os.path.join(self.tmp, "engine 1.zip")
        with zipfile.ZipFile(self.zip, "w", zipfile.ZIP_DEFLATED) as z:
            for name, data in FILES.items():
                z.writestr(name, data)
        self.out = os.path.join(self.tmp, "out dir")

    def run_it(self, way="", path=None):
        env = dict(os.environ, MS2_UNZIP_WITH=way)
        if path is not None:
            env["PATH"] = path
        return subprocess.run([bash(), SCRIPT, self.zip.replace("\\", "/"), self.out.replace("\\", "/")], env=env, capture_output=True, text=True, timeout=120)

    def unpacked(self, r):
        self.assertEqual(r.returncode, 0, r.stderr)
        for name, data in FILES.items():
            with open(os.path.join(self.out, name), "rb") as f:
                self.assertEqual(f.read(), data, name)

    def test_every_way_of_this_computer(self):
        done = []
        for way in ("unzip", "7z", "tar", "powershell", "python"):
            with self.subTest(way):
                shutil.rmtree(self.out, ignore_errors=True)
                r = self.run_it(way)
                if r.returncode and "nothing here can unpack" in r.stderr:
                    self.assertFalse(WINDOWS and way in ("tar", "powershell"), f"Windows comes with {way}")
                    continue
                self.unpacked(r)
                self.unpacked(self.run_it(way))      # over what is there
                done.append(way)
        print("unpacked with:", *done, file=sys.stderr)
        self.assertIn("python", done)

    def test_the_first_that_is_there(self):
        self.unpacked(self.run_it())

    def test_a_damaged_archive_is_told(self):
        with open(self.zip, "r+b") as f:
            f.truncate(300)
        r = self.run_it()
        self.assertEqual(r.returncode, 1)
        self.assertIn("does not unpack", r.stderr)

    def test_wrong_calls(self):
        self.assertEqual(self.run_it("rar").returncode, 2)
        os.remove(self.zip)
        self.assertEqual(self.run_it().returncode, 2)

    @unittest.skipIf(WINDOWS, "Windows always brings its own")
    def test_without_any_program(self):
        path = os.path.join(self.tmp, "bin")
        os.mkdir(path)
        for p in ("mkdir", "dirname", "basename"):
            os.symlink(shutil.which(p), os.path.join(path, p))
        r = self.run_it(path=path)
        self.assertEqual(r.returncode, 1)
        self.assertIn("install unzip or 7-Zip", r.stderr)
        # only one that fails, then one that works: the store's stand-in for python3, and python
        with open(os.path.join(path, "python3"), "w") as f:
            f.write("#!/bin/bash\nexit 9\n")
        os.chmod(os.path.join(path, "python3"), 0o755)
        os.symlink(sys.executable, os.path.join(path, "python"))
        self.unpacked(self.run_it(path=path))


if __name__ == "__main__":
    unittest.main()
