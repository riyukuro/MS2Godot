#!/usr/bin/env python3
"""Tests of tools/release/package-tool.py on stand-in programs: python3 -I tools/release/test_package_tool.py"""
import importlib.util
import io
import os
import shutil
import struct
import subprocess
import sys
import tarfile
import tempfile
import unittest
from unittest import mock
import zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
sys.dont_write_bytecode = True


def load(repo):
    """The script of a tree."""
    path = os.path.join(repo, "tools", "release", "package-tool.py")
    spec = importlib.util.spec_from_file_location("package_tool", path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    module.REPO = repo
    return module


pt = load(REPO)
DLL = b"MZ" + b"\0" * 62
CONFIG = {n: b"{}" for n in pt.CONFIG}
HEAD = {"linux": b"\x7fELF\x02" + b"\0" * 13 + b"\x3e\x00" + b"\0" * 100,
        "windows": b"MZ" + b"\0" * 58 + struct.pack("<I", 64) + b"PE\0\0\x64\x86" + b"\0" * 100}


def word(text):
    return bytes([len(text)]) + text.encode()


def inside(number, commit):
    """What the smallest right program holds."""
    return {"ServerData.dll": DLL + word("ClientNumber") + word(number) + word("ClientCommit") + word(commit[:9]) + b"\0--out\0",
            "Ms2.Formats.dll": DLL, "System.Private.CoreLib.dll": DLL, "Maple2.File.IO.dll": DLL, **CONFIG}


def program(platform, files, version=6, packed=0):
    """A .NET program of one file with these in it: {name: bytes} or [(name, bytes)]."""
    files = list(files.items()) if isinstance(files, dict) else files
    data = HEAD[platform]
    place = len(data)
    data += b"\0" * 8 + pt.BUNDLE
    rows = b""
    for name, body in files:
        rows += struct.pack("<qqqB", len(data), len(body), packed, 1) + word(name)
        data += body
    data = data[:place] + struct.pack("<q", len(data)) + data[place + 8:]
    return data + struct.pack("<IIi", version, 0, len(files)) + word("id") + b"\0" * 40 + rows


def write(path, body):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as f:
        f.write(body)


def published(folder, platform, data):
    """What "dotnet publish" leaves."""
    write(os.path.join(folder, pt.SYSTEMS[platform][1]), data)
    for name in pt.package.NIFXML_FILES:
        write(os.path.join(folder, "nifxml", name), pt.read(REPO, "external", "nifxml", name))
    return folder


def tree(repo):
    """Gives a small repository what the script reads of ours."""
    files = [pt.PAGE, "LICENSE", "game/scripts/TestHooks.cs", "tools/hooks/scan-assembly.py", *pt.examples().values()]
    files += [f"tools/release/{n}" for n in ("package-tool.py", "tool-readme.txt", "package.py", "package-check.py", "release_name.py", "update_pack.py", "version.txt")]
    for p in files:
        to = os.path.join(repo, *p.split("/"))
        os.makedirs(os.path.dirname(to), exist_ok=True)
        if not os.path.exists(to):
            shutil.copy(os.path.join(REPO, *p.split("/")), to)
    write(os.path.join(repo, *pt.PROJECT.split("/")), b'<Project><ItemGroup><ProjectReference Include="..\\..\\src\\Ms2.Formats\\Ms2.Formats.csproj" /></ItemGroup></Project>')
    write(os.path.join(repo, "src", "Ms2.Formats", "Ms2.Formats.csproj"), b"<Project />")


def packed(repo, out, platform, commit):
    """A right archive of a commit of such a repository, made by its own script."""
    script = os.path.join(repo, "tools", "release", "package-tool.py")
    number = subprocess.run([sys.executable, "-IB", os.path.join(repo, "tools", "release", "release_name.py"), "number", commit],
                            capture_output=True, text=True, check=True).stdout.strip()
    with tempfile.TemporaryDirectory() as d:
        published(d, platform, program(platform, inside(number, commit)))
        r = subprocess.run([sys.executable, "-IB", script, "pack", platform, d, out, commit], capture_output=True, text=True)
    if r.returncode:
        raise AssertionError(r.stdout + r.stderr)
    return r.stdout.strip()


class PackageTool(unittest.TestCase):
    NAME = "0.900"      # a trial package's

    def setUp(self):
        tmp = tempfile.TemporaryDirectory(prefix="package-tool-")
        self.addCleanup(tmp.cleanup)
        self.tmp = tmp.name

    MADE = {}

    def pack(self, platform="linux", files=None, data=None):
        d = tempfile.mkdtemp(dir=self.tmp)
        if not files and not data:      # the plain one is made once
            if platform not in self.MADE:
                path = self.pack(platform, inside(self.NAME, self.NAME))
                self.MADE[platform] = os.path.basename(path), pt.read(path)
            name, body = self.MADE[platform]
            write(os.path.join(d, name), body)
            return os.path.join(d, name)
        return pt.pack(platform, published(os.path.join(d, "published"), platform, data or program(platform, files)),
                       os.path.join(d, "out"), self.NAME)

    def files(self, path):
        top = os.path.basename(path).removesuffix(".zip").removesuffix(".tar.xz") + "/"
        if path.endswith(".zip"):
            with zipfile.ZipFile(path) as z:
                out = {n: z.read(n) for n in z.namelist()}
        else:
            with tarfile.open(path) as t:
                out = {m.name: t.extractfile(m).read() for m in t}
        self.assertTrue(all(n.startswith(top) for n in out))
        return {n[len(top):]: body for n, body in out.items()}

    def again(self, path, change, extra=()):
        """The Linux archive with its files changed, and more members."""
        files = self.files(path)
        change(files)
        top = os.path.basename(path).removesuffix(".tar.xz")
        with tarfile.open(path, "w:xz", preset=0) as t:
            for name, body in files.items():
                ti = tarfile.TarInfo(f"{top}/{name}")
                ti.size = len(body)
                t.addfile(ti, io.BytesIO(body))
            for ti in extra:
                t.addfile(ti, io.BytesIO(b"\0" * ti.size))
        return pt.check(path, self.NAME)

    def refused(self, says, files=None, data=None, platform="linux"):
        with self.assertRaises(pt.Wrong) as e:
            self.pack(platform, files, data)
        self.assertIn(says, str(e.exception))

    def changed(self, **more):
        return inside(self.NAME, self.NAME) | {k.replace("_", "."): v for k, v in more.items()}

    def test_what_an_archive_holds(self):
        for platform, name in (("linux", "server-data-0.900-linux-x86_64.tar.xz"), ("windows", "server-data-0.900-windows-x86_64.zip")):
            path = self.pack(platform)
            self.assertEqual(name, os.path.basename(path))
            self.assertEqual([], pt.check(path, self.NAME))
            files = self.files(path)
            run = pt.SYSTEMS[platform][2]
            fixed = {run, "README.txt", "LICENSE.txt", "THIRD-PARTY-NOTICES.txt", "docs/server-data.md", "nifxml/nif.xml", "nifxml/LICENSE"}
            self.assertEqual(fixed, {n for n in files if not n.startswith("example/")})
            self.assertLessEqual({"example/kms/pack.json", "example/gms2/pack.json"}, set(files))
            readme = files["README.txt"].decode()
            self.assertNotRegex(readme, "@[A-Z]+@")
            self.assertTrue(readme.startswith("server-data 0.900 "))
            self.assertIn("SHA256SUMS.txt", readme)
            self.assertIn(f"certutil -hashfile {name} SHA256" if platform == "windows" else "sha256sum -c --ignore-missing SHA256SUMS.txt", readme)
            self.assertEqual(platform == "windows", "\r\n" in readme)
            self.assertLessEqual(max(len(x) for x in readme.splitlines()), 120)
            notices = files["THIRD-PARTY-NOTICES.txt"].decode()
            self.assertIn("Maple2.File.IO", notices)
            self.assertNotIn("PacketLib", notices)     # not in this program
        with tarfile.open(self.pack("linux")) as t:
            self.assertEqual(["server-data"], [m.name.split("/")[-1] for m in t if m.mode & 0o111])

    def test_one_commit_always_gives_the_same_archive(self):
        """The time in it is the commit's."""
        with tempfile.TemporaryDirectory() as repo:
            tree(repo)
            git = ["git", "-C", repo, "-c", "user.name=t", "-c", "user.email=t@example.org"]
            for command in (["init", "-q"], ["add", "-A"], ["commit", "-qm", "first"]):
                subprocess.run([*git, *command], check=True)
            sha = subprocess.run([*git, "rev-parse", "HEAD"], capture_output=True, text=True, check=True).stdout.strip()
            for platform in pt.SYSTEMS:
                two = [pt.read(packed(repo, os.path.join(self.tmp, d), platform, sha)) for d in ("a", "b")]
                self.assertEqual(two[0], two[1])

    def test_the_command_says_what_is_wrong(self):
        path = self.pack()
        script = os.path.join(HERE, "package-tool.py")
        run = lambda *a: subprocess.run([sys.executable, "-IB", script, *a], capture_output=True, text=True)
        r = run("check", self.NAME, path)
        self.assertEqual((0, f"{path}: OK\n"), (r.returncode, r.stdout))
        r = run("check", "0.901", path)
        self.assertEqual((1, f"{path}: not a name of the tool's files at 0.901\n"), (r.returncode, r.stdout))
        for bad in ((), ("check", self.NAME), ("make", "mac", "out", self.NAME), ("pack", "linux", "x")):
            self.assertEqual(2, run(*bad).returncode, bad)
        self.assertEqual(1, run("pack", "linux", self.tmp, self.tmp, self.NAME).returncode)

    def test_a_file_too_many_or_too_few_is_found(self):
        extra = lambda name, body=b"x": lambda f: f.update({name: body})
        for name in ("Xml.m2d", "example/kms/more.txt", "settings.cfg", "signing-key.pem", "ServerData.pdb"):
            self.assertIn(f"{name}: not in the list of what the tool's package holds", self.again(self.pack(), extra(name)))
        for name in ("README.txt", "LICENSE.txt", "THIRD-PARTY-NOTICES.txt", "docs/server-data.md", "example/gms2/pack.json", "nifxml/nif.xml", "nifxml/LICENSE", "server-data"):
            self.assertIn(f"{name}: missing", self.again(self.pack(), lambda f: f.pop(name)))

    def test_a_changed_file_is_found(self):
        for name in ("README.txt", "LICENSE.txt", "THIRD-PARTY-NOTICES.txt", "docs/server-data.md", "example/gms2/pack.json"):
            self.assertEqual([f"{name}: differs from what this tree makes"], self.again(self.pack(), lambda f: f.update({name: f[name] + b" "})))
        self.assertEqual(["nifxml/nif.xml: not the pinned one"], self.again(self.pack(), lambda f: f.update({"nifxml/nif.xml": b"<niftoolsxml/>"})))
        self.assertEqual(["nifxml/LICENSE: not the GPL-3.0 text"], self.again(self.pack(), lambda f: f.update({"nifxml/LICENSE": b"free"})))

    def test_links_ways_out_and_doubles_are_found(self):
        top = "server-data-0.900-linux-x86_64"

        def member(name, kind=tarfile.REGTYPE, to=""):
            ti = tarfile.TarInfo(name)
            ti.type, ti.linkname = kind, to
            return ti
        for ti in (member(f"{top}/more", tarfile.SYMTYPE, "/etc/passwd"), member(f"{top}/more", tarfile.LNKTYPE, f"{top}/README.txt"),
                   member(f"{top}/../more"), member("/more"), member("elsewhere/more"), member(f"{top}/README.txt")):
            self.assertNotEqual([], self.again(self.pack(), lambda f: None, [ti]), ti)
        self.assertIn("README.txt: there twice", self.again(self.pack(), lambda f: None, [member(f"{top}/README.txt")]))

    def test_a_broken_archive_is_found(self):
        for platform in pt.SYSTEMS:
            path = self.pack(platform)
            data = pt.read(path)
            for part in (b"", data[:len(data) // 2], b"no archive"):
                write(path, part)
                self.assertTrue(pt.check(path, self.NAME)[0].startswith("cannot be read: "))

    def test_the_program_is_for_its_system(self):
        for platform, other in (("linux", "windows"), ("windows", "linux")):
            self.refused(f"not a program for {platform} x86_64", data=program(other, self.changed()), platform=platform)
        arm = bytearray(program("linux", self.changed()))
        arm[18:20] = b"\xb7\x00"
        self.refused("not a program for linux x86_64", data=bytes(arm))

    def test_a_program_that_cannot_be_read_is_refused(self):
        self.refused("not a .NET program of one file", data=HEAD["linux"])
        self.refused("version 7", data=program("linux", self.changed(), version=7))
        self.refused("compressed", data=program("linux", self.changed(), packed=5))
        self.refused("damaged at ServerData.dll", data=program("linux", [*self.changed().items(), ("ServerData.dll", DLL)]))
        whole = program("linux", self.changed())
        for cut in (1, 40, 200):
            self.refused("cannot be read", data=whole[:-cut])
        self.refused("without its files", data=whole.replace(pt.BUNDLE, b"\0" * 8 + pt.BUNDLE, 1))

    def test_the_program_says_which_client_it_is_of(self):
        self.refused("does not say that it is of 0.900 (ClientNumber)", inside("0.90", self.NAME))
        self.refused("does not say that it is of 0.900 (ClientCommit)", inside(self.NAME, "abcdef012"))

    def test_only_listed_assemblies_are_in_the_program(self):
        self.pack(files=self.changed(System_Text_Json_dll=DLL, Microsoft_Win32_Primitives_dll=DLL))
        for name in ("Newtonsoft_Json_dll", "MS2Godot_dll", "GodotSharp_dll", "Xml_m2d", "nvngx_dlss_dll"):
            self.refused(f"{name.replace('_', '.')} in it", self.changed(**{name: DLL}))
        self.refused("not an assembly", self.changed(System_Text_Json_dll=b"PK\3\4"))
        for name in ("ServerData.dll", "Ms2.Formats.dll", "System.Private.CoreLib.dll", "ServerData.deps.json"):
            self.refused(f"no {name} in it", {k: v for k, v in self.changed().items() if k != name})

    def test_no_test_hook_key_or_own_folder_is_in_the_program(self):
        main = self.changed()["ServerData.dll"]
        self.refused("Ms2.Formats.dll: hook name in the assembly: --out", self.changed(Ms2_Formats_dll=DLL + b"--out"))
        self.refused("test namespace in the assembly", self.changed(ServerData_dll=main + b"Ms2Godot.Tests"))
        key = "-----BEGIN EC PRIVATE " + "KEY-----"
        for body in (key.encode(), key.encode("utf-16-le")):
            self.refused("has a private key", self.changed(Ms2_Formats_dll=DLL + body))
            self.refused("has a private key", self.changed(Maple2_File_IO_dll=DLL + body))
        self.refused("names a folder of the machine", self.changed(Ms2_Formats_dll=DLL + b"/home/" + b"someone/src/x.pdb"))
        self.pack(files=self.changed(Ms2_Formats_dll=DLL + b"/home/runner/work/x.pdb"))

    def test_only_what_the_publish_makes_is_packed(self):
        d = published(os.path.join(self.tmp, "p"), "linux", program("linux", self.changed()))
        write(os.path.join(d, "ServerData.pdb"), b"x")
        with self.assertRaisesRegex(pt.Wrong, "ServerData.pdb"):
            pt.pack("linux", d, self.tmp, self.NAME)

    def test_a_publish_without_nif_xml_says_where_it_comes_from(self):
        d = published(os.path.join(self.tmp, "p"), "linux", program("linux", self.changed()))
        os.remove(os.path.join(d, "nifxml", "nif.xml"))
        with self.assertRaisesRegex(pt.Wrong, "lacks nifxml/nif.xml .*git submodule update"):
            pt.pack("linux", d, self.tmp, self.NAME)

    def test_every_project_of_ours_in_the_tool_is_known(self):
        self.assertLessEqual({"ServerData.dll", "Ms2.Formats.dll"}, pt.own_assemblies())

    def test_a_file_that_is_still_held_does_not_cost_the_archive(self):
        """Windows deletes no file that another program has open."""
        def publish(platform, d, commit):
            return published(os.path.join(d, "published"), platform, program(platform, inside(pt.number(self.NAME), self.NAME)))
        def held(path, *a, **k):
            raise PermissionError(13, "The process cannot access the file", str(path))
        out = os.path.join(self.tmp, "out")
        # the other system's, so that the stand-in is not started
        other = "linux" if os.name == "nt" else "windows"
        with mock.patch.object(pt, "publish", publish), mock.patch.object(os, "unlink", held):
            path = pt.make(other, out, self.NAME)
        self.assertEqual([pt.archive_name(other, self.NAME)], os.listdir(out))
        self.assertEqual([], pt.check(path, self.NAME))

    def test_trying_the_program(self):
        """A shell script in its place: each answer that is not the right one is a finding."""
        right = """#!/bin/sh
case "$*" in
  --version) echo "server-data 0.900 (0.900)" ;;
  --help) echo "server-data check <folder> --data <game folder>" ;;
  "check --help") echo "Example: server-data check" ;;
  "") echo "server-data build" >&2; exit 2 ;;
  *) echo "not a client Data folder"; exit 1 ;;
esac
"""
        def tried(text):
            path = self.pack()
            top = os.path.basename(path).removesuffix(".tar.xz")
            with tarfile.open(path, "w:xz", preset=0) as t:
                ti = tarfile.TarInfo(f"{top}/server-data")
                ti.size, ti.mode = len(text), 0o755
                t.addfile(ti, io.BytesIO(text.encode()))
            return pt.try_out(path, self.NAME)
        self.assertEqual([], tried(right))
        self.assertEqual(1, len(tried(right.replace("exit 2", "exit 0"))))
        self.assertEqual(1, len(tried(right.replace("(0.900)", "(0.899)"))))
        self.assertEqual(5, len(tried("#!/bin/sh\nexit 9\n")))


if __name__ == "__main__":
    unittest.main()
