#!/usr/bin/env python3
"""Tests of tools/release/package-check.py on small fake exports: python3 tools/release/test_package_check.py"""
import hashlib
import importlib.util
import io
import json
import os
import re
import struct
import subprocess
import sys
import tarfile
import tempfile
import unittest
import warnings
import zipfile
from contextlib import redirect_stdout

sys.dont_write_bytecode = True
_spec = importlib.util.spec_from_file_location("package_check", os.path.join(os.path.dirname(__file__), "package-check.py"))
pc = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(pc)
up, release_name = pc.update_pack, pc.release_name

PE = b"MZ" + b"\0" * 62
ELF = b"\x7fELF" + b"\0" * 60
REPO = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
with open(os.path.join(REPO, "external", "nifxml", "nif.xml"), "rb") as _f:
    REAL_NIFXML = _f.read().replace(b"\r\n", b"\n")
with open(os.path.join(REPO, "external", "nifxml", "LICENSE"), "rb") as _f:
    REAL_NIFXML_LICENSE = _f.read().replace(b"\r\n", b"\n")
# the notices every package needs (a stub: the phrases the check looks for)
NIFXML_NOTICE_BYTES = ("\n".join(pc.NIFXML_NOTICE + [n for part in (*pc.LINKED_NOTICE.values(), *pc.LINKED_NOTICE_WINDOWS.values())
                                                    for n in part]) + "\n").encode("utf-8")


def pck(files, version=3):
    """A Godot pack (format 3 or 4) holding {path: bytes}."""
    names = list(files)
    blob, offs = b"", []
    for n in names:
        offs.append(len(blob))
        blob += files[n]
    header_len = 4 + 4 * 5 + 8 + 8 + 16 * 4
    d = struct.pack("<I", len(names))
    for n, o in zip(names, offs):
        p = ("res://" + n).encode()
        p += b"\0" * (-len(p) % 4)
        d += struct.pack("<I", len(p)) + p + struct.pack("<QQ", o, len(files[n])) + b"\0" * 16 + struct.pack("<I", 0)
    file_base = header_len
    dir_offset = header_len + len(blob)
    head = b"GDPC" + struct.pack("<5I", version, 4, 8, 0, 2) + struct.pack("<QQ", file_base, dir_offset) + b"\0" * 64
    return head + blob + d


GOOD_PCK = {"project.binary": b"ECFG\0\0\0\0", "scripts/Main.cs": b"\n", "scenes/main.tscn.remap": b"[remap]\n",
            ".godot/exported/1/export-0-main.scn": b"RSCC\0\0\0\0"}


def deps(names):
    """An MS2Godot.deps.json naming the given .NET folder files (<culture>/<name> for satellites)."""
    lib = {"runtime": {}, "native": {}, "resources": {}}
    for n in names:
        if "/" in n:
            lib["resources"][f"lib/net10.0/{n}"] = {"locale": n.split("/")[0]}
        elif n.endswith(".dll"):
            lib["runtime"][f"lib/net10.0/{n}"] = {}
        else:
            lib["native"][f"runtimes/any/native/{n}"] = {}
    return json.dumps({"targets": {".NETCoreApp,Version=v10.0/any": {"MS2Godot/1.0.0": lib}}}).encode()


def listed(files, repository=None, time=5):
    """The package's own list for {path: bytes}."""
    return up.list_text("client-abc123456", [(n, len(b), hashlib.sha256(b).hexdigest(), False) for n, b in files.items() if n != up.LIST], repository, time).encode()


def export(root, platform="linux", extra=None, pck_files=None, package=False):
    """Writes a minimal export of <platform> under root, plus {relative path: bytes} of extra. The deps.json names the
    .NET folder files of the base export, not those of extra."""
    d = pc.DATA_DIR[platform]
    files = {**{f"{d}/{n}": b"{}" if n.endswith(".json") else PE for n in pc.OURS}, f"{d}/System.Private.CoreLib.dll": PE,
             "MS2Godot.pck": pck(GOOD_PCK if pck_files is None else pck_files)}
    if platform == "linux":
        files.update({"MS2Godot.x86_64": ELF, f"{d}/libcoreclr.so": ELF, f"{d}/crossgen2/crossgen2": ELF,
                      f"{d}/crossgen2/libjitinterface_x64.so": ELF, f"{d}/crossgen2/libclrjit_unix_x64_x64.so": ELF})
    else:
        files.update({"MS2Godot.exe": PE, "MS2Godot.console.exe": PE, f"{d}/coreclr.dll": PE,
                      f"{d}/crossgen2/crossgen2.exe": PE, f"{d}/crossgen2/jitinterface_x64.dll": PE,
                      f"{d}/crossgen2/clrjit_win_x64_x64.dll": PE})
    files[f"{d}/cs/Microsoft.CodeAnalysis.resources.dll"] = PE
    files[f"{d}/MS2Godot.deps.json"] = deps(
        [p[len(d) + 1:] for p in files if p.startswith(d + "/") and "/crossgen2/" not in p and not p.endswith(".json")])
    if package:
        files.update({n: b"text\n" for n in pc.LICENCES})
        files["THIRD-PARTY-NOTICES.txt"] = NIFXML_NOTICE_BYTES
        files.update({f"{pc.DENOISER_DIR}/{n}": b"our file\n" for n in pc.DENOISER_SETUP})
        files[pc.NIFXML_FILE] = REAL_NIFXML
        files[pc.NIFXML_LICENSE] = REAL_NIFXML_LICENSE
    files.update(extra or {})
    if package:
        files.setdefault(up.SWITCH, up.switch_pack())
        files.setdefault(up.LIST, listed(files))
    for rel, data in files.items():
        full = os.path.join(root, rel)
        os.makedirs(os.path.dirname(full), exist_ok=True)
        with open(full, "wb") as f:
            f.write(data)
    return root


class PackageCheckTest(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory(prefix="package-check-")
        self.root = self.tmp.name

    def tearDown(self):
        self.tmp.cleanup()

    def run_check(self, path, platform="linux", package=False, tracked=None, expected=None):
        with redirect_stdout(io.StringIO()):
            bad, _ = pc.check(path, platform, package, tracked, expected)
        return bad

    def assert_fails(self, bad, text):
        self.assertTrue(any(text in b for b in bad), f"no finding with {text!r} in {bad}")

    def test_clean_exports_pass(self):
        for platform in ("linux", "windows"):
            self.assertEqual([], self.run_check(export(os.path.join(self.root, platform), platform), platform))

    def test_game_pack_fails(self):
        bad = self.run_check(export(self.root, extra={"Xml.m2d": b"MS2F" + b"\0" * 60}))
        self.assert_fails(bad, "Xml.m2d: a .m2d file")

    def test_game_file_renamed_to_an_allowed_name_fails(self):
        d = pc.DATA_DIR["linux"]
        bad = self.run_check(export(self.root, extra={f"{d}/NLayer.dll": b"MS2F" + b"\0" * 60}))
        self.assert_fails(bad, "starts like a game file")

    def test_unknown_file_fails(self):
        d = pc.DATA_DIR["linux"]
        bad = self.run_check(export(self.root, extra={f"{d}/Extra.dll": PE, "notes.md": b"x"}))
        self.assert_fails(bad, "Extra.dll: not on the allow-list")
        self.assert_fails(bad, "notes.md: not on the allow-list")

    def test_compiled_ui_code_fails(self):
        d = pc.DATA_DIR["windows"]
        bad = self.run_check(export(self.root, "windows", extra={f"{d}/Ms2.UiCode.dll": PE}), "windows")
        self.assert_fails(bad, "Ms2.UiCode.dll: named like")

    def test_pack_with_game_texture_fails(self):
        bad = self.run_check(export(self.root, pck_files={**GOOD_PCK, "ui/skin.dds": b"DDS " + b"\0" * 60}))
        self.assert_fails(bad, "ui/skin.dds")

    def test_pack_with_a_test_scene_fails(self):
        for i, name in enumerate(("tests/hud_once.tscn.remap", "tests/GpuCensus.cs", "audio_probe.tscn.remap", "net/Replay.tscn.remap")):
            bad = self.run_check(export(os.path.join(self.root, str(i)), pck_files={**GOOD_PCK, name: b"[remap]"}))
            self.assertTrue(any("test or probe scene" in b for b in bad), (name, bad))

    def test_pack_with_game_file_under_an_allowed_name_fails(self):
        bad = self.run_check(export(self.root, pck_files={**GOOD_PCK, "ui/look.tres": b"CWS\x0a" + b"\0" * 60}))
        self.assert_fails(bad, "ui/look.tres: starts like a game file")

    def test_any_file_left_out_is_reported(self):
        for platform in ("linux", "windows"):
            root = export(os.path.join(self.root, platform), platform, package=True)
            for e in pc.entries(root):
                if e.path == "MS2Godot.console.exe":
                    continue   # the export makes one only when the preset asks for it
                full = os.path.join(root, e.path)
                os.rename(full, os.path.join(self.root, "away"))
                self.assertIn(f"{e.path}: missing", self.run_check(root, platform, package=True))
                os.rename(os.path.join(self.root, "away"), full)
            self.assertEqual([], self.run_check(root, platform, package=True))

    def test_a_file_the_deps_name_must_be_there(self):
        for platform, left_out in (("linux", None), ("windows", "mscordaccore_amd64_amd64_10.0.1426.52326.dll")):
            d = pc.DATA_DIR[platform]
            root = export(os.path.join(self.root, platform), platform)
            with open(os.path.join(root, d, "MS2Godot.deps.json"), "rb") as f:
                named = pc.deps_assets(pc.Entry("deps", 0, lambda n, b=f.read(): b))
            more = sorted(named) + ["System.Linq.dll", "de/Microsoft.CodeAnalysis.CSharp.resources.dll"] + ([left_out] if left_out else [])
            with open(os.path.join(root, d, "MS2Godot.deps.json"), "wb") as f:
                f.write(deps(more))
            # the publish names the debugger's versioned copy on Windows and does not ship it: no finding
            self.assertEqual([f"{d}/System.Linq.dll: missing", f"{d}/de/Microsoft.CodeAnalysis.CSharp.resources.dll: missing"],
                             self.run_check(root, platform))

    def test_pack_entries_left_out_are_reported(self):
        # the names of the exported scenes are the prediction's but for the folder, which is the export's own
        expected = {"project.binary", "scripts/Main.cs", "scenes/main.tscn.remap", ".godot/exported/0/export-0-main.scn"}
        self.assertEqual([], self.run_check(export(os.path.join(self.root, "ok")), expected=expected))
        for i, n in enumerate(GOOD_PCK):
            root = export(os.path.join(self.root, str(i)), pck_files={k: v for k, v in GOOD_PCK.items() if k != n})
            name = n.replace("/exported/1/", "/exported/0/")
            self.assertEqual([f"MS2Godot.pck:{name}: missing"], self.run_check(root, expected=expected))
        self.assertEqual(["MS2Godot.pck:project.binary: missing"], self.run_check(export(os.path.join(self.root, "empty"), pck_files={})))

    def test_pack_with_generated_code_fails(self):
        files = {**GOOD_PCK, "generated/Ui.cs": b"class A {}", "ui/Dialog.cs": b"// <ms2-generated>\nclass B {}"}
        bad = self.run_check(export(self.root, pck_files=files))
        self.assert_fails(bad, "generated/Ui.cs: in a generated/ folder")
        self.assert_fails(bad, "ui/Dialog.cs: generated UI code")

    def test_pack_entries_must_be_tracked(self):
        tracked = {"scripts/Main.cs"}
        bad = self.run_check(export(self.root), tracked=tracked)
        self.assert_fails(bad, "scenes/main.tscn.remap: not a file tracked in game/")
        self.assertEqual([], self.run_check(export(os.path.join(self.root, "b")),
                                            tracked=tracked | {"scenes/main.tscn"}))

    def test_pack_app_icon_import_passes_and_other_imports_fail(self):
        icon_pck = {
            **GOOD_PCK,
            "icon.svg": b"<svg xmlns=\"http://www.w3.org/2000/svg\"/>",
            "icon.svg.import": b"[remap]\nimporter=\"texture\"\n",
            ".godot/imported/icon.svg-0123456789abcdef.ctex": b"GST2\0\0\0\0",
        }
        tracked = {"scripts/Main.cs", "scenes/main.tscn", "icon.svg"}
        self.assertEqual([], self.run_check(export(os.path.join(self.root, "ok"), pck_files=icon_pck), tracked=tracked))
        bad = self.run_check(export(os.path.join(self.root, "untracked"), pck_files=icon_pck),
                             tracked={"scripts/Main.cs", "scenes/main.tscn"})
        self.assert_fails(bad, "icon.svg: not a file tracked in game/")
        self.assert_fails(bad, "icon.svg.import: not a file tracked in game/")
        bad = self.run_check(export(os.path.join(self.root, "other"), pck_files={
            **GOOD_PCK,
            "ui/skin.svg.import": b"[remap]\n",
            ".godot/imported/skin.svg-0123456789abcdef.ctex": b"GST2\0\0\0\0",
        }))
        self.assert_fails(bad, "ui/skin.svg.import: not on the pack allow-list")
        self.assert_fails(bad, ".godot/imported/skin.svg-0123456789abcdef.ctex: not on the pack allow-list")

    def test_pad_prompt_glyphs_pass_only_when_tracked(self):
        glyphs = {
            **GOOD_PCK,
            "ui/pad_prompts/License.txt": b"Input Prompts (1.5A)\nLicense: (Creative Commons Zero, CC0)\n",
            "ui/pad_prompts/switch/switch_button_zl.svg.import": b"[remap]\nimporter=\"texture\"\n",
            "ui/pad_prompts/switch2/switch_button_zl.svg.import": b"[remap]\nimporter=\"texture\"\n",
            ".godot/imported/switch_button_zl.svg-0123456789abcdef0123456789abcdef.ctex": b"GST2\0\0\0\0",
            ".godot/imported/switch_button_zl.svg-fedcba9876543210fedcba9876543210.ctex": b"GST2\0\0\0\0",
        }
        tracked = {"scripts/Main.cs", "scenes/main.tscn", "ui/pad_prompts/License.txt",
                   "ui/pad_prompts/switch/switch_button_zl.svg", "ui/pad_prompts/switch2/switch_button_zl.svg"}
        self.assertEqual([], self.run_check(export(os.path.join(self.root, "ok"), pck_files=glyphs), tracked=tracked))
        # a texture of a glyph not tracked under ui/pad_prompts, and any glyph texture without the tracked list
        stray = {**glyphs, ".godot/imported/skin.svg-0123456789abcdef0123456789abcdef.ctex": b"GST2\0\0\0\0"}
        bad = self.run_check(export(os.path.join(self.root, "stray"), pck_files=stray), tracked=tracked)
        self.assertEqual(1, len(bad), bad)
        self.assert_fails(bad, ".godot/imported/skin.svg-0123456789abcdef0123456789abcdef.ctex: not on the pack allow-list")
        bad = self.run_check(export(os.path.join(self.root, "norepo"), pck_files=glyphs))
        self.assert_fails(bad, ".godot/imported/switch_button_zl.svg-0123456789abcdef0123456789abcdef.ctex: not on the pack allow-list")
        # a glyph import whose SVG is not tracked fails as any untracked pack entry
        bad = self.run_check(export(os.path.join(self.root, "untracked"), pck_files=glyphs),
                             tracked=tracked - {"ui/pad_prompts/switch2/switch_button_zl.svg"})
        self.assert_fails(bad, "ui/pad_prompts/switch2/switch_button_zl.svg.import: not a file tracked in game/")

    def test_font_under_another_name_fails(self):
        font = b"\x00\x01\x00\x00" + struct.pack(">HHHH", 12, 128, 3, 64) + b"\0" * 52
        bad = self.run_check(export(self.root, pck_files={**GOOD_PCK, "ui/font.res": font}))
        self.assert_fails(bad, "ui/font.res: a TrueType font")
        self.assertEqual([], self.run_check(export(os.path.join(self.root, "b"), pck_files={
            **GOOD_PCK, ".godot/uid_cache.bin": b"\x00\x01\x00\x00\x00\x00\x00\x00" + b"\1" * 56})))

    def test_pack_format_4_is_read(self):
        bad = self.run_check(export(self.root, extra={"MS2Godot.pck": pck({**GOOD_PCK, "a.ogg": b"OggS"}, 4)}))
        self.assert_fails(bad, "a.ogg")

    def test_windows_package_with_linux_compiler_fails(self):
        d = pc.DATA_DIR["windows"]
        root = export(self.root, "windows")
        os.remove(os.path.join(root, d, "crossgen2", "crossgen2.exe"))
        with open(os.path.join(root, d, "crossgen2", "crossgen2"), "wb") as f:
            f.write(ELF)
        bad = self.run_check(root, "windows")
        self.assert_fails(bad, "crossgen2/crossgen2.exe: missing")
        self.assert_fails(bad, "the per-install UI code compiler of the other platform")

    def test_wrong_binary_format_fails(self):
        d = pc.DATA_DIR["windows"]
        bad = self.run_check(export(self.root, "windows", extra={f"{d}/coreclr.dll": ELF}), "windows")
        self.assert_fails(bad, "coreclr.dll: not a PE image")

    def test_old_composite_image_fails(self):
        d = pc.DATA_DIR["linux"]
        self.assertEqual([], self.run_check(export(self.root)))
        bad = self.run_check(export(os.path.join(self.root, "b"), extra={f"{d}/MS2Godot.r2r.dll": PE}))
        self.assert_fails(bad, "MS2Godot.r2r.dll: not on the allow-list")

    def test_framework_name_not_in_deps_fails(self):
        d = pc.DATA_DIR["linux"]
        bad = self.run_check(export(self.root, extra={f"{d}/System.Extra.dll": PE, f"{d}/ko/Microsoft.CodeAnalysis.resources.dll": PE}))
        self.assert_fails(bad, "System.Extra.dll: not named in MS2Godot.deps.json")
        self.assert_fails(bad, "ko/Microsoft.CodeAnalysis.resources.dll: not named in MS2Godot.deps.json")
        bad = self.run_check(export(os.path.join(self.root, "b"), extra={f"{d}/MS2Godot.deps.json": b"{}"}))
        self.assert_fails(bad, "MS2Godot.deps.json: no targets")
        root = export(os.path.join(self.root, "c"))
        os.remove(os.path.join(root, d, "MS2Godot.deps.json"))
        self.assert_fails(self.run_check(root), "MS2Godot.deps.json: missing")

    def test_compiler_folder_holds_only_the_compiler(self):
        for platform, extra in (("windows", "Other.dll"), ("linux", "libother.so"), ("linux", "System.Extra.dll")):
            d = pc.DATA_DIR[platform]
            blob = PE if platform == "windows" or extra.endswith(".dll") else ELF
            bad = self.run_check(export(os.path.join(self.root, platform + extra), platform,
                                        extra={f"{d}/crossgen2/{extra}": blob}), platform)
            self.assert_fails(bad, f"crossgen2/{extra}: not on the allow-list")

    def test_archive_links_and_outside_paths_fail(self):
        tar = os.path.join(self.root, "p.tar")
        with tarfile.open(tar, "w") as t:
            for name in ("x/MS2Godot.pck", "x/../evil.so"):
                ti = tarfile.TarInfo(name)
                ti.size = 4
                t.addfile(ti, io.BytesIO(ELF[:4]))
            ti = tarfile.TarInfo("x/MS2Godot.x86_64")
            ti.type, ti.linkname = tarfile.SYMTYPE, "/usr/bin/sh"
            t.addfile(ti)
        bad = self.run_check(tar)
        self.assert_fails(bad, "../evil.so: an absolute or ../ path")
        self.assert_fails(bad, "MS2Godot.x86_64: a link or special file")
        zp = os.path.join(self.root, "p.zip")
        with zipfile.ZipFile(zp, "w") as z:
            i = zipfile.ZipInfo("x/MS2Godot.exe")
            i.create_system, i.external_attr = 3, (0o120777 << 16)
            z.writestr(i, "C:/Windows/notepad.exe")
            z.writestr("x/MS2Godot.pck", b"GDPC")
        self.assert_fails(self.run_check(zp, "windows"), "MS2Godot.exe: a link or special file")

    def test_package_needs_licences(self):
        bad = self.run_check(export(self.root), package=True)
        self.assert_fails(bad, "LICENSE.txt: missing")

    def test_package_needs_the_denoiser_setup(self):
        root = export(self.root, package=True)
        os.remove(os.path.join(root, pc.DENOISER_DIR, "setup-denoiser.sh"))
        self.assert_fails(self.run_check(root, package=True), "denoiser-setup/setup-denoiser.sh: missing")

    def test_denoiser_setup_holds_only_the_listed_files(self):
        root = export(self.root, package=True, extra={"denoiser-setup/extra.txt": b"x", "denoiser-setup/ngx/more.cpp": b"x"})
        bad = self.run_check(root, package=True)
        self.assert_fails(bad, "denoiser-setup/extra.txt: not on the allow-list")
        self.assert_fails(bad, "denoiser-setup/ngx/more.cpp: not on the allow-list")
        # an export folder (not a package) has no denoiser-setup folder at all
        self.assert_fails(self.run_check(export(os.path.join(self.root, "e"), extra={"denoiser-setup/build.sh": b"x"})),
                          "denoiser-setup/build.sh: not on the allow-list")

    def test_nvidia_sdk_files_fail_anywhere(self):
        d = pc.DATA_DIR["linux"]
        names = ["nvsdk_ngx_s.lib", "libnvsdk_ngx.a", "libnvidia-ngx-dlssd.so.310.9.16", "nvngx_dlssd.dll", "NVNGX_DLSSD.DLL"]
        for n in names:
            for where in (n, f"denoiser/{n}", f"denoiser-setup/{n}", f"{d}/{n}"):
                with self.subTest(where=where):
                    root = os.path.join(self.root, where.replace("/", "_"))
                    bad = self.run_check(export(root, package=True, extra={where: ELF}), package=True)
                    self.assert_fails(bad, f"{where}: an NVIDIA SDK file")
        # also inside the pack
        bad = self.run_check(export(os.path.join(self.root, "p"), pck_files={**GOOD_PCK, "bin/nvngx_dlssd.dll": PE}))
        self.assert_fails(bad, "nvngx_dlssd.dll: an NVIDIA SDK file")

    def test_the_web_pages_folder_is_optional_but_whole(self):
        webview = {f"{pc.WEBVIEW_DIR}/{n}": (ELF if n == "ms2-webhost" else b"our file\n") for n in pc.WEBVIEW}
        webview["THIRD-PARTY-NOTICES.txt"] = NIFXML_NOTICE_BYTES + "\n\n".join(pc.CEF_NOTICE).encode()
        self.assertEqual([], self.run_check(export(os.path.join(self.root, "a"), package=True), package=True))
        self.assertEqual([], self.run_check(export(os.path.join(self.root, "b"), package=True, extra=webview), package=True))
        part = {k: v for k, v in webview.items() if not k.endswith("cef-pin.txt")}
        self.assert_fails(self.run_check(export(os.path.join(self.root, "c"), package=True, extra=part), package=True),
                          "webview/cef-pin.txt: missing")
        bad = self.run_check(export(os.path.join(self.root, "d"), package=True,
                                    extra={**webview, "webview/ms2-webhost": b"#!/bin/sh\n", "webview/x.txt": b"x"}), package=True)
        self.assert_fails(bad, "webview/ms2-webhost: not an ELF image")
        self.assert_fails(bad, "webview/x.txt: not on the allow-list")
        # not in a Windows package, and not in an export folder
        win = export(os.path.join(self.root, "w"), "windows", package=True, extra={"webview/cef-pin.txt": b"x"})
        self.assert_fails(self.run_check(win, "windows", package=True), "webview/cef-pin.txt: not on the allow-list")
        self.assert_fails(self.run_check(export(os.path.join(self.root, "e"), extra={"webview/cef-pin.txt": b"x"})),
                          "webview/cef-pin.txt: not on the allow-list")

    def test_a_package_with_the_page_renderer_carries_the_cef_licence_text(self):
        webview = {f"{pc.WEBVIEW_DIR}/{n}": (ELF if n == "ms2-webhost" else b"our file\n") for n in pc.WEBVIEW}
        bad = self.run_check(export(os.path.join(self.root, "a"), package=True, extra=webview), package=True)
        self.assert_fails(bad, "THIRD-PARTY-NOTICES.txt: no CEF wrapper licence text")
        # a link alone is not the text
        link = {**webview, "THIRD-PARTY-NOTICES.txt": b"libcef_dll_wrapper: https://github.com/chromiumembedded/cef/blob/master/LICENSE.txt\n"}
        self.assert_fails(self.run_check(export(os.path.join(self.root, "b"), package=True, extra=link), package=True),
                          "THIRD-PARTY-NOTICES.txt: no CEF wrapper licence text")
        # the real notices pass, folded and with Windows line ends too
        with open(os.path.join(os.path.dirname(__file__), "THIRD-PARTY-NOTICES.txt"), "rb") as f:
            real = f.read()
        for i, text in enumerate((real, real.replace(b"\n", b"\r\n"))):
            ok = self.run_check(export(os.path.join(self.root, f"r{i}"), package=True,
                                       extra={**webview, "THIRD-PARTY-NOTICES.txt": text}), package=True)
            self.assertEqual([], ok)
        # no renderer, no rule
        self.assertEqual([], self.run_check(export(os.path.join(self.root, "c"), package=True), package=True))

    def test_a_package_carries_the_licence_text_of_linked_code(self):
        with open(os.path.join(os.path.dirname(__file__), "THIRD-PARTY-NOTICES.txt"), "rb") as f:
            real = f.read()
        for platform in ("linux", "windows"):
            self.assertEqual([], self.run_check(export(os.path.join(self.root, f"ok_{platform}"), platform, package=True,
                                                       extra={"THIRD-PARTY-NOTICES.txt": real}), platform, package=True))
        parts = {**pc.LINKED_NOTICE, **pc.LINKED_NOTICE_WINDOWS}
        for i, (part, phrases) in enumerate(parts.items()):
            with self.subTest(part=part):
                stub = "\n".join(pc.NIFXML_NOTICE + [n for k, v in parts.items() if k != part for n in v] + phrases[1:]).encode()
                def errors(platform):
                    root = export(os.path.join(self.root, f"{platform}{i}"), platform, package=True, extra={"THIRD-PARTY-NOTICES.txt": stub})
                    return self.run_check(root, platform, package=True)
                self.assert_fails(errors("windows"), f"THIRD-PARTY-NOTICES.txt: no {part} licence text")
                if part in pc.LINKED_NOTICE_WINDOWS:
                    self.assertEqual([], errors("linux"))
                else:
                    self.assert_fails(errors("linux"), f"THIRD-PARTY-NOTICES.txt: no {part} licence text")

    def test_an_engine_source_with_a_copyright_line_not_in_the_notices_is_not_built(self):
        """engine/build.sh stops: a release of that engine would lack the notice."""
        engine = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "engine")
        source = os.path.join(self.root, "engine-source")
        def git(*args):
            return subprocess.run(["git", "-C", source, "-c", "user.name=t", "-c", "user.email=t@localhost", "-c", "commit.gpgsign=false",
                                   *args], check=True, stdout=subprocess.PIPE, text=True).stdout.strip()
        def commit(name, text):
            with open(os.path.join(source, name), "w", encoding="utf-8") as f:
                f.write(text)
            git("add", name)
            git("commit", "-q", "-m", name)
        def check():
            return subprocess.run([sys.executable, "-I", os.path.join(engine, "check-notices.py"), source, start],
                                  stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
        os.makedirs(source)
        git("init", "-q")
        commit("godot.h", "/* Copyright (c) 1999 In Godot itself */\n")
        start = git("rev-parse", "HEAD")
        commit("noise.h", "// Copyright (c) 2023 Electronic Arts Inc. All rights reserved.\n/* Copyright (c) 2014-present Godot Engine contributors (see AUTHORS.md). */\n")
        good = check()
        self.assertEqual((0, "check-notices.py: 2 added copyright lines, all in the notices\n"), (good.returncode, good.stdout))
        commit("other.h", "/* Copyright (c) 2020 Somebody Else */\n")
        bad = check()
        self.assertEqual((1, "check-notices.py: not in THIRD-PARTY-NOTICES.txt: Copyright (c) 2020 Somebody Else\n"), (bad.returncode, bad.stdout))
        with open(os.path.join(engine, "build.sh"), encoding="utf-8") as f:
            self.assertIn('\npython3 -I "$here/check-notices.py" "$src" "$start"\n', f.read())

    def test_cef_files_fail_anywhere(self):
        names = ["libcef.so", "chrome-sandbox", "chrome_100_percent.pak", "resources.pak", "v8_context_snapshot.bin",
                 "icudtl.dat", "libvk_swiftshader.so", "vk_swiftshader_icd.json", "libvulkan.so.1", "libEGL.so", "libGLESv2.so"]
        for n in names:
            for where in (n, f"webview/{n}", f"webview/locales/{n}", f"{pc.DATA_DIR['linux']}/{n}"):
                with self.subTest(where=where):
                    root = os.path.join(self.root, where.replace("/", "_"))
                    bad = self.run_check(export(root, package=True, extra={where: ELF}), package=True)
                    self.assert_fails(bad, f"{where}: a CEF file")

    def test_the_real_package_files_pass(self):
        # package.py's list and package-check.py's list name the same files, and they exist in the repository
        spec = importlib.util.spec_from_file_location("package_py", os.path.join(os.path.dirname(__file__), "package.py"))
        pk = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(pk)
        self.assertEqual(sorted(pk.DENOISER_SETUP), sorted(pc.DENOISER_SETUP))
        for rel in pk.DENOISER_SETUP:
            self.assertTrue(os.path.isfile(os.path.join(pk.REPO, "engine", "denoiser", rel)), rel)
        self.assertEqual(sorted(pk.WEBVIEW_SETUP + ["ms2-webhost"]), sorted(pc.WEBVIEW))
        for rel in pk.WEBVIEW_SETUP:
            self.assertTrue(os.path.isfile(os.path.join(pk.REPO, "engine", "webhost", rel)), rel)
        self.assertEqual(sorted(pk.NIFXML_FILES), sorted(pc.NIFXML_FILES))
        for rel in pk.NIFXML_FILES:
            self.assertTrue(os.path.isfile(os.path.join(pk.REPO, "external", "nifxml", rel)), rel)
        with open(os.path.join(pk.REPO, "external", "nifxml", "nif.xml"), "rb") as f:
            self.assertEqual(hashlib.sha256(f.read()).hexdigest(), pc.NIFXML_SHA256)
        with open(os.path.join(os.path.dirname(__file__), "publish.sh"), encoding="utf-8") as f:
            pub = f.read()
        self.assertNotIn("which it can download", pub)
        self.assertIn("nifxml/", pub)

    def test_readme_names_the_web_pages_setup_only_when_it_is_in_the_package(self):
        here = os.path.dirname(os.path.abspath(__file__))
        host = os.path.join(self.root, "ms2-webhost")
        with open(host, "wb") as f:
            f.write(ELF)
        for platform, webhost, packed in (("linux", host, True), ("linux", "", False), ("windows", "", False),
                                          ("windows", host, False)):
            with self.subTest(platform=platform, webhost=bool(webhost)):
                out = tempfile.mkdtemp(dir=self.root)
                exp = os.path.join(out, "export")
                os.mkdir(exp)
                with open(os.path.join(exp, "MS2Godot.exe" if platform == "windows" else "MS2Godot.x86_64"), "wb") as f:
                    f.write(PE if platform == "windows" else ELF)
                r = subprocess.run([sys.executable, "-I", os.path.join(here, "package.py"), platform, exp, out, "abc123456"],
                                   capture_output=True, text=True, env={**os.environ, "MS2_WEBHOST": webhost})
                self.assertEqual(0, r.returncode, r.stderr)
                path = r.stdout.strip()
                if platform == "windows":
                    with zipfile.ZipFile(path) as z:
                        names, readme = z.namelist(), z.read(f"MS2Godot-abc123456-{platform}-x86_64/README.txt")
                else:
                    with tarfile.open(path) as a:
                        names, readme = a.getnames(), a.extractfile(f"MS2Godot-abc123456-{platform}-x86_64/README.txt").read()
                self.assertEqual(packed, any(n.endswith("/webview/setup-webview.sh") for n in names))
                self.assertEqual(packed, b"webview" in readme)
                self.assertIn(b"the web browser, notice and visitors book windows", readme)
                self.assertNotRegex(readme, rb"@[A-Z]+@")

    def test_the_list_names_every_file_as_it_is(self):
        base = export(os.path.join(self.root, "good"), package=True)
        self.assertEqual([], self.run_check(base, package=True))
        with open(os.path.join(base, up.LIST), "rb") as f:
            text = f.read()
        lines = text.split(b"\n")
        for i, (change, finding) in enumerate((
                (text.replace(b" LICENSE.txt", b" LICENCE.txt"), "does not name LICENSE.txt"),
                (b"\n".join(x for x in lines if not x.endswith(b" README.txt")), "does not name README.txt"),
                (text + b"file " + b"0" * 64 + b" 1 - more.dll\n", "names more.dll, which is not in the package"),
                (text.replace(b" 5 - LICENSE.txt", b" 6 - LICENSE.txt"), "another size or SHA-256 for LICENSE.txt"),
                (listed({n: b"" for n in ("a",)}, "a/b", None), "without the time of its commit"),
                (text + b"rubbish\n", "not a list of files"),
                (text.replace(b"tag client-", b"tag engine-"), "not a list of files"))):
            bad = self.run_check(export(os.path.join(self.root, str(i)), package=True, extra={up.LIST: change}), package=True)
            self.assert_fails(bad, finding)
        self.assert_fails(self.run_check(export(os.path.join(self.root, "s"), package=True, extra={up.SWITCH: b"GDPC"}), package=True), "not the pack")
        self.assert_fails(self.run_check(export(os.path.join(self.root, "e"), extra={up.LIST: text})), "not on the allow-list")

    def test_the_package_lists_itself(self):
        here = os.path.dirname(os.path.abspath(__file__))
        full, made = subprocess.run(["git", "-C", here, "show", "-s", "--format=%H %ct"], capture_output=True, text=True, check=True).stdout.split()
        # the full commit gives the release's own name; the short one is a trial of that name
        for platform, sha, tag in (("linux", full, release_name.tag_at(full)), ("windows", full[:9], f"client-{full[:9]}")):
            exe = "MS2Godot.exe" if platform == "windows" else "MS2Godot.x86_64"
            exp = os.path.join(self.root, platform)
            os.mkdir(exp)
            with open(os.path.join(exp, exe), "wb") as f:
                f.write(PE if platform == "windows" else ELF)
            dll = os.path.join(exp, {"linux": "data_MS2Godot_linuxbsd_x86_64", "windows": "data_MS2Godot_windows_x86_64"}[platform], "MS2Godot.dll")
            os.mkdir(os.path.dirname(dll))
            for repository, stamp in (("a/b", b""), ("a/b", up.stamp(made)), (None, b"")):
                with open(dll, "wb") as f:
                    f.write(PE + stamp)
                env = {k: v for k, v in os.environ.items() if k != "MS2_RELEASE_REPOSITORY"} | ({"MS2_RELEASE_REPOSITORY": repository} if repository else {})
                r = subprocess.run([sys.executable, "-I", os.path.join(here, "package.py"), platform, exp, os.path.join(self.root, "out"), sha],
                                   capture_output=True, text=True, env=env)
                if repository and not stamp:  # a release whose game could never be signed is not made
                    self.assertEqual(1, r.returncode)
                    self.assertIn(f"does not name the time of commit {sha}", r.stderr)
                    continue
                self.assertEqual(0, r.returncode, r.stderr)
                es = {e.path: e for e in pc.entries(r.stdout.strip())}
                text = es.pop(up.LIST).data()
                self.assertEqual([], pc.list_findings(text, es))
                listed, named, files, time = up.read_list(text.decode())
                self.assertEqual((tag, repository, int(made)), (listed, named, time))
                self.assertTrue(os.path.basename(r.stdout.strip()).startswith(f"MS2Godot-{release_name.in_files(tag)}-{platform}-"))
                self.assertEqual(platform == "linux", files[exe][2])

    def test_package_needs_nifxml(self):
        root = export(self.root, package=True)
        for rel in pc.NIFXML_FILES:
            p = os.path.join(root, pc.NIFXML_DIR, rel)
            if os.path.exists(p):
                os.remove(p)
        bad = self.run_check(root, package=True)
        self.assert_fails(bad, "nifxml/nif.xml: missing")
        self.assert_fails(bad, "nifxml/LICENSE: missing")

    def test_shipped_nifxml_in_package(self):
        with open(os.path.join(os.path.dirname(__file__), "THIRD-PARTY-NOTICES.txt"), "rb") as f:
            real_notices = f.read()
        nif_pkg = {
            "nifxml/nif.xml": REAL_NIFXML,
            "nifxml/LICENSE": REAL_NIFXML_LICENSE,
            "THIRD-PARTY-NOTICES.txt": real_notices,
        }
        for platform in ("linux", "windows"):
            self.assertEqual([], self.run_check(export(os.path.join(self.root, f"ok_{platform}"), platform,
                                                       package=True, extra=nif_pkg), platform, package=True))
        # altered nif.xml fails the SHA-256 pin
        bad_hash = self.run_check(export(os.path.join(self.root, "hash"), package=True,
                                         extra={**nif_pkg, "nifxml/nif.xml": b"<?xml version=\"1.0\"?><niftoolsxml/>\n"}), package=True)
        self.assert_fails(bad_hash, "nifxml/nif.xml: SHA-256 does not match")
        # nif.xml without its LICENSE fails
        root_nolic = export(os.path.join(self.root, "nolic"), package=True, extra=nif_pkg)
        os.remove(os.path.join(root_nolic, "nifxml", "LICENSE"))
        self.assert_fails(self.run_check(root_nolic, package=True), "nifxml/LICENSE: missing")
        # LICENSE without nif.xml fails
        root_nonif = export(os.path.join(self.root, "nonif"), package=True, extra=nif_pkg)
        os.remove(os.path.join(root_nonif, "nifxml", "nif.xml"))
        self.assert_fails(self.run_check(root_nonif, package=True), "nifxml/nif.xml: missing")
        # bogus LICENSE text fails
        bad_lic = self.run_check(export(os.path.join(self.root, "badlic"), package=True,
                                        extra={**nif_pkg, "nifxml/LICENSE": b"not a licence\n"}), package=True)
        self.assert_fails(bad_lic, "nifxml/LICENSE: not the GPL-3.0")
        # missing nifxml notice in THIRD-PARTY-NOTICES.txt fails
        no_notice = {**nif_pkg, "THIRD-PARTY-NOTICES.txt": b"text\n"}
        self.assert_fails(self.run_check(export(os.path.join(self.root, "nonotice"), package=True, extra=no_notice), package=True),
                          "THIRD-PARTY-NOTICES.txt: no nifxml GPL-3.0")
        # any other XML or extra file in nifxml/ still fails
        for stray in ("nifxml/other.xml", "stray.xml", "Xml/item.xml"):
            with self.subTest(stray=stray):
                bad = self.run_check(export(os.path.join(self.root, stray.replace("/", "_")), package=True,
                                            extra={**nif_pkg, stray: REAL_NIFXML}), package=True)
                self.assert_fails(bad, f"{stray}: a .xml file")
        bad_extra = self.run_check(export(os.path.join(self.root, "extra"), package=True,
                                          extra={**nif_pkg, "nifxml/extra.txt": b"x"}), package=True)
        self.assert_fails(bad_extra, "nifxml/extra.txt: not on the allow-list")
        # not in a bare export folder (not a package), and never inside MS2Godot.pck
        self.assert_fails(self.run_check(export(os.path.join(self.root, "exp"), extra={"nifxml/nif.xml": REAL_NIFXML})),
                          "nifxml/nif.xml: a .xml file")
        self.assert_fails(self.run_check(export(os.path.join(self.root, "pck"), pck_files={**GOOD_PCK, "nifxml/nif.xml": REAL_NIFXML})),
                          "MS2Godot.pck:nifxml/nif.xml: a .xml file")

    def test_shipped_ofl_font_in_pack(self):
        ttf = b"\x00\x01\x00\x00" + struct.pack(">HHHH", 12, 128, 3, 64) + b"\0" * 52
        with open(os.path.join(os.path.dirname(__file__), "THIRD-PARTY-NOTICES.txt"), "rb") as f:
            real_notices = f.read()
        font_pck = {**GOOD_PCK, "fonts/FiraSans-Regular.ttf": ttf, "fonts/OFL.txt": b"SIL OPEN FONT LICENSE Version 1.1\n"}
        tracked = {"scripts/Main.cs", "scenes/main.tscn", "fonts/FiraSans-Regular.ttf", "fonts/OFL.txt"}
        self.assertEqual([], self.run_check(export(os.path.join(self.root, "ok"), pck_files=font_pck, package=True,
                                                   extra={"THIRD-PARTY-NOTICES.txt": real_notices}), package=True, tracked=tracked))
        # missing OFL 1.1 licence text in THIRD-PARTY-NOTICES.txt fails for a release package
        bad_notice = self.run_check(export(os.path.join(self.root, "no_ofl"), pck_files=font_pck, package=True), package=True)
        self.assert_fails(bad_notice, "THIRD-PARTY-NOTICES.txt: no SIL OFL 1.1 licence text")
        # any other .ttf, auto-imported .ttf.import, or .fontdata still fails
        bad_other = self.run_check(export(os.path.join(self.root, "other"), pck_files={**GOOD_PCK, "fonts/Other.ttf": ttf}))
        self.assert_fails(bad_other, "fonts/Other.ttf: a .ttf file")
        bad_imp = self.run_check(export(os.path.join(self.root, "imp"), pck_files={**font_pck, "fonts/FiraSans-Regular.ttf.import": b"[remap]\n"}))
        self.assert_fails(bad_imp, "fonts/FiraSans-Regular.ttf.import: not on the pack allow-list")
        bad_fd = self.run_check(export(os.path.join(self.root, "fd"), pck_files={**font_pck, ".godot/imported/FiraSans-Regular.ttf-deadbeef.fontdata": b"RSRC"}))
        self.assert_fails(bad_fd, ".godot/imported/FiraSans-Regular.ttf-deadbeef.fontdata: not on the pack allow-list")

    def test_shipped_branding_images_in_pack(self):
        png = b"\x89PNG\r\n\x1a\n" + b"\0" * 56
        names = (
            "ms2-cover.png",
            "ms2-cover-nocube.png",
            "ms2-cube-left-m.png",
            "ms2-cube-right-s.png",
            "ms2-cube-top-2.png",
        )
        branding_pck = {**GOOD_PCK}
        tracked = {"scripts/Main.cs", "scenes/main.tscn"}
        for n in names:
            branding_pck[f"branding/{n}"] = png
            branding_pck[f"branding/{n}.import"] = b"[remap]\nimporter=\"texture\"\n"
            branding_pck[f".godot/imported/{n}-0123456789abcdef.ctex"] = b"GST2\0\0\0\0"
            tracked.add(f"branding/{n}")
        for platform in ("linux", "windows"):
            self.assertEqual([], self.run_check(export(os.path.join(self.root, f"ok_{platform}"), platform,
                                                       pck_files=branding_pck), platform, tracked=tracked))
        # --repo still enforces that every branding entry comes from a tracked game/ file
        bad_untracked = self.run_check(export(os.path.join(self.root, "untracked"), pck_files=branding_pck),
                                       tracked=tracked - {"branding/ms2-cover.png"})
        self.assert_fails(bad_untracked, "branding/ms2-cover.png: not a file tracked in game/")
        self.assert_fails(bad_untracked, "branding/ms2-cover.png.import: not a file tracked in game/")
        # a sixth png under branding/ (and its .import / .ctex) must still fail
        bad_sixth = self.run_check(export(os.path.join(self.root, "sixth"), pck_files={
            **branding_pck,
            "branding/other.png": png,
            "branding/other.png.import": b"[remap]\n",
            ".godot/imported/other.png-0123456789abcdef.ctex": b"GST2\0\0\0\0",
        }))
        self.assert_fails(bad_sixth, "branding/other.png: a .png file")
        self.assert_fails(bad_sixth, "branding/other.png.import: not on the pack allow-list")
        self.assert_fails(bad_sixth, ".godot/imported/other.png-0123456789abcdef.ctex: not on the pack allow-list")
        # a game-shaped png elsewhere still fails
        bad_elsewhere = self.run_check(export(os.path.join(self.root, "elsewhere"),
                                              pck_files={**GOOD_PCK, "ui/portrait.png": png}))
        self.assert_fails(bad_elsewhere, "ui/portrait.png: a .png file")
        # game magic hidden behind an allow-listed branding path still fails
        bad_magic = self.run_check(export(os.path.join(self.root, "magic"),
                                          pck_files={**GOOD_PCK, "branding/ms2-cover.png": b"DDS " + b"\0" * 60}))
        self.assert_fails(bad_magic, "branding/ms2-cover.png: starts like a game file")
        # source SVGs under branding/src/ must not enter the pack
        bad_src = self.run_check(export(os.path.join(self.root, "src"),
                                        pck_files={**GOOD_PCK, "branding/src/ms2-cover.svg": b"<svg/>"}))
        self.assert_fails(bad_src, "branding/src/ms2-cover.svg: not on the pack allow-list")
        # loose branding png outside the pack still fails
        bad_loose = self.run_check(export(os.path.join(self.root, "loose"),
                                          extra={"branding/ms2-cover.png": png}))
        self.assert_fails(bad_loose, "branding/ms2-cover.png: a .png file")

    def test_archives(self):
        src = export(os.path.join(self.root, "src"), "linux", package=True)
        tar = os.path.join(self.root, "p.tar.xz")
        with tarfile.open(tar, "w:xz") as t:
            t.add(src, "MS2Godot-x-linux-x86_64")
        self.assertEqual([], self.run_check(tar, package=True))
        winsrc = export(os.path.join(self.root, "win"), "windows", package=True, extra={"Data/Xml.m2h": b"x"})
        zp = os.path.join(self.root, "p.zip")
        with zipfile.ZipFile(zp, "w") as z:
            for d, _, fs in os.walk(winsrc):
                for f in fs:
                    full = os.path.join(d, f)
                    z.write(full, "MS2Godot-x-windows-x86_64/" + os.path.relpath(full, winsrc).replace(os.sep, "/"))
        self.assert_fails(self.run_check(zp, "windows", package=True), "Data/Xml.m2h")


PRESETS = """[preset.0]

name="Linux"
platform="Linux"
include_filter="fonts/FiraSans-Regular.ttf, fonts/OFL.txt, ui/pad_prompts/License.txt"
exclude_filter="local.cfg, *.example.cfg, tests/*, audio_probe.tscn, icon.png, branding/src/*"

[preset.0.options]

include_filter="not/a/preset/filter.txt"

[preset.1]

name="Windows"
platform="Windows Desktop"
include_filter="fonts/FiraSans-Regular.ttf, fonts/OFL.txt, ui/pad_prompts/License.txt"
exclude_filter="local.cfg, *.example.cfg, tests/*, audio_probe.tscn, icon.png, branding/src/*"
"""
PROJECT = b'config/icon="res://icon.svg"\nboot_splash/image="res://branding/ms2-cover.png"\nrun/main_scene="res://main.tscn"\n'
GLYPHS = ["ui/pad_prompts/License.txt", "ui/pad_prompts/switch/zl.svg", "ui/pad_prompts/switch/zl.svg.import",
          "ui/pad_prompts/switch2/zl.svg", "ui/pad_prompts/switch2/zl.svg.import"]


def texture_import(path):
    """The .import of an image: the texture it names carries the md5 of the image's res:// path."""
    name, h = path.rsplit("/", 1)[-1], hashlib.md5(("res://" + path).encode()).hexdigest()
    return f'[remap]\n\nimporter="texture"\ndest_files=["res://.godot/imported/{name}-{h}.ctex"]\n'.encode()


# game/ files of a small project: the tracked set and what each holds
FILES = {
    "project.godot": PROJECT, "export_presets.cfg": PRESETS.encode(), "MS2Godot.csproj": b"<Project/>",
    "main.tscn": b"[gd_scene]\n", "default_bus_layout.tres": b"[gd_resource]\n", "scripts/Main.cs": b"class Main {}\n",
    "scripts/Main.cs.uid": b"uid://x\n", "shaders/a.gdshader": b"shader_type spatial;\n",
    "shaders/a.gdshaderinc": b"// inc\n", "icon.svg": b"<svg/>", "icon.png": b"\x89PNG", "settings.example.cfg": b"[x]\n",
    "icon.svg.import": texture_import("icon.svg"),
    "branding/ms2-cover.png": b"\x89PNG", "branding/src/.gdignore": b"", "branding/src/ms2-cover.svg": b"<svg/>",
    "fonts/FiraSans-Regular.ttf": b"\x00\x01\x00\x00 font", "fonts/FiraSans-Regular.ttf.import": b'[remap]\nimporter="keep"\n',
    "fonts/OFL.txt": b"OFL\n", "tests/T.tscn": b"[gd_scene]\n", "tests/T.cs": b"class T {}\n", "audio_probe.tscn": b"[gd_scene]\n",
    "ui/pad_prompts/License.txt": b"CC0\n",
    **{g: (b"<svg/>" if g.endswith(".svg") or g.endswith(".txt") else texture_import(g[:-len(".import")]))
       for g in GLYPHS[1:]},
}


class PredictTest(unittest.TestCase):
    """--predict: the pack a release export makes, from the tracked game/ files alone."""

    def predict(self, files=None, platform="linux"):
        files = dict(FILES if files is None else files)
        bad, names = [], []
        for name, head, body in pc.predict_pack(set(files), files["export_presets.cfg"].decode(), platform, files.__getitem__):
            names.append(name)
            why = pc.pack_entry_finding(name, head, lambda body=body: body, set(files))
            if why:
                bad.append(f"{name}: {why}")
        return bad, names

    def test_a_small_project_predicts_and_passes(self):
        for platform in ("linux", "windows"):
            bad, names = self.predict(platform=platform)
            self.assertEqual([], bad)
            self.assertIn("main.tscn.remap", names)
            self.assertTrue(any(n.startswith(".godot/exported/") and n.endswith("-main.scn") for n in names))
            self.assertIn("default_bus_layout.tres.remap", names)
            self.assertIn("scripts/Main.cs", names)
            self.assertIn("shaders/a.gdshader", names)
            self.assertIn("project.binary", names)
        # the icon and the boot splash are stored as they are next to their import; a font that is not imported is
        # stored as it is (the include filter); the licence and the glyph imports go in, the glyph SVGs do not
        _, names = self.predict()
        for n in ("icon.svg", "icon.svg.import", "branding/ms2-cover.png", "branding/ms2-cover.png.import",
                  "fonts/FiraSans-Regular.ttf", "fonts/OFL.txt", "ui/pad_prompts/License.txt",
                  "ui/pad_prompts/switch/zl.svg.import", "ui/pad_prompts/switch2/zl.svg.import"):
            self.assertIn(n, names)
        for n in ("ui/pad_prompts/switch/zl.svg", "icon.png", "MS2Godot.csproj", "scripts/Main.cs.uid", "project.godot",
                  "export_presets.cfg", "settings.example.cfg", "fonts/FiraSans-Regular.ttf.import", "tests/T.cs",
                  "tests/T.tscn.remap", "audio_probe.tscn.remap", "branding/src/ms2-cover.svg"):
            self.assertNotIn(n, names)
        # an imported file's texture name carries the md5 of its res:// path (two sets can share a file name)
        h1 = hashlib.md5(b"res://ui/pad_prompts/switch/zl.svg").hexdigest()
        h2 = hashlib.md5(b"res://ui/pad_prompts/switch2/zl.svg").hexdigest()
        self.assertIn(f".godot/imported/zl.svg-{h1}.ctex", names)
        self.assertIn(f".godot/imported/zl.svg-{h2}.ctex", names)

    def test_the_pad_glyphs_fail_on_the_list_from_before_they_were_allowed(self):
        old_pck, old_tex = pc.PCK, pc.pad_prompt_texture
        try:
            pc.PCK = [p for p in pc.PCK if p not in pc.PAD_PROMPT_PCK]   # the pack allow-list without the glyph entries
            pc.pad_prompt_texture = lambda name, tracked: False
            bad, _ = self.predict()
        finally:
            pc.PCK, pc.pad_prompt_texture = old_pck, old_tex
        self.assertEqual(5, len(bad), bad)   # the licence, 2 imports, 2 textures
        self.assertTrue(all("ui/pad_prompts/" in b or "zl.svg-" in b for b in bad), bad)
        self.assertTrue(any("zl.svg.import: not on the pack allow-list" in b for b in bad), bad)
        self.assertEqual([], self.predict()[0])

    def test_a_new_file_kind_in_the_pack_fails(self):
        # an imported sound and an image without a committed .import are imported by the export: not on the list
        bad, names = self.predict({**FILES, "audio/click.wav": b"RIFF....", "ui/skin.png": b"\x89PNG"})
        self.assertIn("audio/click.wav.import", names)
        self.assertTrue(any(n.startswith(".godot/imported/click.wav-") and n.endswith(".sample") for n in names))
        for n in ("audio/click.wav.import", "ui/skin.png.import"):
            self.assertTrue(any(b.startswith(n + ": not on the pack allow-list") for b in bad), bad)
        # a new resource kind through the include filter, and a new script folder entry
        files = {**FILES, "export_presets.cfg": PRESETS.replace("ui/pad_prompts/License.txt", "ui/pad_prompts/License.txt, data/*.json").encode(),
                 "data/table.json": b"{}"}
        self.assertTrue(any(b.startswith("data/table.json: ") for b in self.predict(files)[0]))

    def test_the_presets_exclude_filter_is_followed(self):
        files = {**FILES, "export_presets.cfg": PRESETS.replace("tests/*, ", "").encode()}
        bad, _ = self.predict(files)
        self.assertTrue(any(b.startswith("tests/T.tscn.remap: a test or probe scene") or "tests/T.cs" in b for b in bad), bad)

    def test_a_game_file_or_generated_script_in_game_fails(self):
        files = {**FILES, "scripts/X.cs": b"// <ms2-generated>\n", "movies/hud.swf": b"FWS", "export_presets.cfg": PRESETS.replace(
            "ui/pad_prompts/License.txt", "ui/pad_prompts/License.txt, movies/*").encode()}
        bad, _ = self.predict(files)
        self.assertTrue(any(b.startswith("scripts/X.cs: generated UI code") for b in bad), bad)
        self.assertTrue(any(b.startswith("movies/hud.swf: a .swf file") for b in bad), bad)

    def test_the_command_line_reports_what_the_repository_has_and_the_pack_has_not(self):
        with tempfile.TemporaryDirectory(prefix="package-check-") as tmp:
            repo = os.path.join(tmp, "repo")
            for p, b in FILES.items():
                full = os.path.join(repo, "game", p)
                os.makedirs(os.path.dirname(full), exist_ok=True)
                with open(full, "wb") as f:
                    f.write(b)
            for a in (["init", "-q"], ["add", "-A", "-f"]):
                subprocess.run(["git", "-C", repo, *a], check=True, capture_output=True)
            whole = {n.replace("/exported/0/", "/exported/77/"): b if n == pc.CLASS_LIST else h or b"\n" for n, h, b in pc.repo_pack(repo, "linux")[1]}
            left = [n for n in whole if n.endswith("-main.scn") or n.endswith(".ctex") or n == "scripts/Main.cs"]
            self.assertEqual(6, len(left), left)   # the scene, the script, four textures

            def run(name, files):
                r = subprocess.run([sys.executable, "-I", os.path.join(REPO, "tools", "release", "package-check.py"), "--platform", "linux",
                                    "--repo", repo, export(os.path.join(tmp, name), pck_files=files)], capture_output=True, text=True)
                return r.returncode, [ln for ln in r.stdout.splitlines() if ln.startswith("FAIL")]
            self.assertEqual((0, []), run("whole", whole))
            rc, bad = run("part", {n: b for n, b in whole.items() if n not in left})
            self.assertEqual(1, rc)
            self.assertEqual(sorted(n.replace("/exported/77/", "/exported/0/") for n in left),
                             sorted(b.split("MS2Godot.pck:", 1)[1][:-len(": missing")] for b in bad))

    def test_the_list_of_global_classes_must_be_complete(self):
        """An export of a tree that was never built has an empty list."""
        files = {**FILES, "ui/A.cs": b"/// text\n[GlobalClass]\npublic partial class A : Control\n{\n}\n",
                 "ui/B.cs": b"[Tool, GlobalClass]\n[Icon(\"x\")]\npublic partial class B : A { }\n", "ui/C.cs": b"// [GlobalClass]\nclass C {}\n",
                 "tests/D.cs": b"[GlobalClass]\npublic partial class D : Node { }\n"}
        pack = {n: b for n, _, b in pc.predict_pack(set(files), files["export_presets.cfg"].decode(), "linux", files.__getitem__)}
        self.assertEqual({("A", "ui/A.cs"), ("B", "ui/B.cs")}, pc.class_list(pack[pc.CLASS_LIST].decode()))
        godots = 'list=[{\n"base": &"Control",\n"class": &"A",\n"icon": "",\n"is_tool": false,\n"path": "res://ui/A.cs"\n}, {\n"class": &"B",\n"path": "res://ui/B.cs"\n}]\n'
        with tempfile.TemporaryDirectory(prefix="package-check-") as tmp:
            for name, text, lost in (("whole", godots, []), ("empty", "list=[]\n", ["A (ui/A.cs)", "B (ui/B.cs)"]),
                                     ("part", godots.replace('&"B"', '&"X"'), ["B (ui/B.cs)"])):
                with redirect_stdout(io.StringIO()):
                    bad, _ = pc.check(export(os.path.join(tmp, name), pck_files={**pack, pc.CLASS_LIST: text.encode()}), "linux", False, set(files), pack)
                self.assertEqual(lost, [b.split(": no ", 1)[1].split(": the game", 1)[0] for b in bad], bad)

    def test_the_preset_must_exist(self):
        with self.assertRaises(SystemExit):
            pc.preset_filters(PRESETS.replace('name="Windows"', 'name="Other"'), "windows")
        # the preset's own filters, not those of its [preset.N.options] section
        include, exclude = pc.preset_filters(PRESETS, "linux")
        self.assertEqual(["fonts/FiraSans-Regular.ttf", "fonts/OFL.txt", "ui/pad_prompts/License.txt"], include)
        self.assertIn("tests/*", exclude)

    def test_this_repository_predicts_a_pack_that_passes(self):
        bad, n, tracked = pc.predict_check(REPO, "linux")
        self.assertEqual([], bad)
        self.assertGreater(n, 100)
        self.assertGreater(tracked, n)

    def test_the_command_line_mode(self):
        out = io.StringIO()
        argv = sys.argv
        try:
            sys.argv = ["package-check.py", "--platform", "windows", "--predict", "--repo", REPO]
            with redirect_stdout(out):
                self.assertEqual(0, pc.main())
        finally:
            sys.argv = argv
        self.assertIn("predicted pack of", out.getvalue())
        self.assertIn(", OK", out.getvalue())


CODE, NAME, DEBUGGABLE, TEST_ONLY, VALUE = 0x0101021B, 0x0101021C, 0x0101000F, 0x01010272, 0x01010003   # android:... attributes
MIN_SDK = 0x0101020C


def axml(root, children):
    """A compiled Android XML file: a manifest with these attributes ({resource id or name: string, int or bool}) and elements."""
    strings, ids = [], []
    keys = [k for a in (root, *(a for _, a in children)) for k in a]
    for k in sorted({k for k in keys if isinstance(k, int)}):
        ids.append(k)
        strings.append(f"id{k:x}")
    index = {k: i for i, k in enumerate(ids)}

    def s(v):
        if v not in index:
            index[v] = len(strings)
            strings.append(v)
        return index[v]
    body = b""

    def start(name, attrs):
        a = b""
        for k, v in attrs.items():
            kind, value = (0x12, 0xFFFFFFFF if v else 0) if isinstance(v, bool) else (0x10, v) if isinstance(v, int) else (3, s(v))
            a += struct.pack("<IIIHBBI", 0xFFFFFFFF, index[k] if isinstance(k, int) else s(k), 0xFFFFFFFF, 8, 0, kind, value)
        b = struct.pack("<IIHHHHHH", 0xFFFFFFFF, s(name), 20, 20, len(attrs), 0, 0, 0) + a
        return struct.pack("<HHIII", 0x0102, 16, 16 + len(b), 1, 0xFFFFFFFF) + b

    def stop(name):
        return struct.pack("<HHIIIII", 0x0103, 16, 24, 1, 0xFFFFFFFF, 0xFFFFFFFF, s(name))
    body += start("manifest", root)
    for path, attrs in children:
        body += start(path, attrs) + stop(path)
    body += stop("manifest")
    data, offsets = b"", []
    for v in strings:
        offsets.append(len(data))
        data += struct.pack("<H", len(v)) + v.encode("utf-16-le") + b"\0\0"
    data += b"\0" * (-len(data) % 4)
    head = 28 + 4 * len(strings)
    pool = struct.pack("<HHIIIIII", 1, 28, head + len(data), len(strings), 0, 0, head, 0) + struct.pack(f"<{len(strings)}I", *offsets) + data
    table = struct.pack("<HHI", 0x0180, 8, 8 + 4 * len(ids)) + struct.pack(f"<{len(ids)}I", *ids)
    out = pool + table + body
    return struct.pack("<HHI", 3, 8, 8 + len(out)) + out


def elf64(align=16384, machine=183):
    """The head of a 64-bit library with one loaded segment."""
    head = b"\x7fELF\x02\x01\x01" + bytes(9) + struct.pack("<HHIQQQIHHHHHH", 3, machine, 1, 0, 64, 0, 0, 64, 56, 1, 0, 0, 0)
    return head + struct.pack("<IIQQQQQQ", 1, 5, 0, 0, 0, 120, 120, align)


ENTRY = (0x90000010, 0x91008210, 0xF9400A10, 0xD61F0200)    # adrp x16, page; add x16, x16, #32; ldr x16, [x16, #16]; br x16


def compiled(*entries, align=16384):
    """An arm64 library of mono-aot-cross with these jump table entries, 64 bytes of slots in the page after them."""
    code = b"".join(struct.pack("<5I", *e, 7) for e in entries)
    head = elf64(align)
    head = head[:56] + struct.pack("<H", 2) + head[58:64]
    text = 64 + 2 * 56
    return (head + struct.pack("<IIQQQQQQ", 1, 5, text, 0x4000, 0, len(code), len(code), align)
            + struct.pack("<IIQQQQQQ", 1, 6, 0, 0x8000, 0, 0, 64, align) + code)


def page(n, entry=ENTRY):
    """The entry with its slot n pages on."""
    return (entry[0] | (n & 3) << 29 | (n >> 2 & 0x7FFFF) << 5, *entry[1:])


def unstripped(section):
    """elf64() with one named section."""
    names = b"\0" + section.encode() + b"\0.shstrtab\0"
    body = elf64() + names
    rows = struct.pack("<IIQQQQIIQQ", *[0] * 10) + struct.pack("<IIQQQQIIQQ", 1, 2, 0, 0, 0, 0, 0, 0, 1, 0)
    rows += struct.pack("<IIQQQQIIQQ", 2 + len(section), 3, 0, 0, len(elf64()), len(names), 0, 0, 1, 0)
    return body[:40] + struct.pack("<Q", len(body)) + body[48:58] + struct.pack("<HHH", 64, 3, 2) + body[64:] + rows


def signed(apk, certificate, schemes=(0x7109871A, 0xF05368C0)):
    """The APK's bytes with a signing block that names the certificate (the signatures themselves are apksigner's to check)."""
    n = lambda b: struct.pack("<I", len(b)) + b
    pairs = b""
    for key in schemes:
        block = n(n(n(n(b"digest") + n(n(certificate)) + n(b""))))
        pairs += struct.pack("<QI", 4 + len(block), key) + block
    size = len(pairs) + 24
    block = struct.pack("<Q", size) + pairs + struct.pack("<Q", size) + b"APK Sig Block 42"
    end = apk.rfind(b"PK\x05\x06")
    at, = struct.unpack_from("<I", apk, end + 16)
    return apk[:at] + block + apk[at:end + 16] + struct.pack("<I", at + len(block)) + apk[end + 20:]


class AndroidTest(unittest.TestCase):
    """The rules for the APK, each on a small stand-in package that passes without the change."""
    VERSION = (1234, "012345678")
    LIB = "lib/arm64-v8a/"
    KEY = b"release certificate"
    NIFXML = b'<?xml version="1.0" encoding="UTF-8"?>\n<!DOCTYPE niftoolsxml>\n<niftoolsxml version="0.10.0.0">\n</niftoolsxml>\n'
    OWN_DLL = "assets/.godot/mono/publish/arm64/MS2Godot.dll"

    @staticmethod
    def dll(nifxml, licence="\n".join(pc.NIFXML_LICENSE_TEXT).encode()):
        """A stand-in for our own code: its resources, each behind its length."""
        return PE + b"<?xml another one ?>" + b"".join(struct.pack("<I", len(b)) + b for b in (nifxml, licence)) + b"\0" * 9

    def setUp(self):
        tmp = tempfile.TemporaryDirectory(prefix="package-check-")
        self.addCleanup(tmp.cleanup)
        self.apk = os.path.join(tmp.name, "MS2Godot.apk")
        old = pc.APK_CERTIFICATE
        self.addCleanup(lambda: setattr(pc, "APK_CERTIFICATE", old))
        pc.APK_CERTIFICATE = hashlib.sha256(self.KEY).hexdigest()
        pin = pc.NIFXML_SHA256
        self.addCleanup(lambda: setattr(pc, "NIFXML_SHA256", pin))
        pc.NIFXML_SHA256 = hashlib.sha256(self.NIFXML).hexdigest()

    def check(self, change=None, root=None, app=None, permissions=pc.APK_PERMISSIONS, key=KEY, package=True, shift=0, sdk=29, whole=lambda b: b, **more):
        """The findings on the stand-in, with {name: bytes, or None to leave the file out} changed."""
        d = pc.APK_DOTNET
        dlls = [n for n in pc.OURS if n.endswith(".dll")] + ["System.Private.CoreLib.dll"]
        notices = [n for part in (pc.OFL_NOTICE, pc.NIFXML_NOTICE, *pc.LINKED_NOTICE.values(), *pc.LINKED_NOTICE_ANDROID.values()) for n in part]
        assets = {n: b for n, b in GOOD_PCK.items()}
        files = {"classes.dex": b"dex\n", "resources.arsc": b"\2\0", "res/icon.xml": b"\3\0\x08\0", "res/icon.webp": b"RIFF\0\0\0\0WEBP",
                 **{self.LIB + n: compiled(page(4)) if n.endswith(".dll.so") else elf64() for n in pc.APK_LIB_NEED}, **{"assets/" + n: b for n, b in assets.items()},
                 **{d + n: b"{}" if n.endswith(".json") else PE for n in pc.OURS}, self.OWN_DLL: self.dll(self.NIFXML), d + "System.Private.CoreLib.dll": PE,
                 d + "MS2Godot.deps.json": deps(dlls + ["libSystem.Native.so"]),
                 "assets/assets.sparsepck": pck({n: b"" for n in assets}), "assets/licences/LICENSE.txt": b"text\n",
                 "assets/licences/THIRD-PARTY-NOTICES.txt": "\n".join(notices).encode(),
                 "AndroidManifest.xml": axml({"package": pc.APK_NAME, CODE: self.VERSION[0], NAME: self.VERSION[1], **(root or {})},
                                             [("uses-sdk", {MIN_SDK: sdk}), ("application", app or {}), *[("uses-permission", {VALUE: p}) for p in sorted(permissions)]])}
        files.update(change or {})
        if pc.APK_LIST not in files:
            files[pc.APK_LIST] = listed({n[len("assets/"):]: files[n] for n in pc.APK_LICENCES if files[n] is not None}, "a/b") if package else None
        out = io.BytesIO()
        with zipfile.ZipFile(out, "w") as z:
            for name, data in files.items():
                if data is None:
                    continue
                info = zipfile.ZipInfo(name)
                if name.endswith(".so"):   # stored, its data at a multiple of 16 KB, as zipalign does it
                    at = out.tell() + 30 + len(name)
                    info.extra = bytes(-at % 16384 + shift)
                z.writestr(info, data)
        data = out.getvalue()
        with open(self.apk, "wb") as f:
            f.write(whole(signed(data, key) if key else data))
        return pc.check_apk(self.apk, package, more.get("tracked"), more.get("expected"), more.get("version", self.VERSION))[0]

    def assert_only(self, bad, text):
        self.assertEqual(1, len(bad), bad)
        self.assertIn(text, bad[0])

    def test_a_good_package_and_a_good_export_pass(self):
        self.assertEqual([], self.check())
        self.assertEqual([], self.check({n: None for n in pc.APK_LICENCES}, key=None, package=False))

    def test_code_compiled_ahead_of_time_belongs_to_an_assembly_of_the_package(self):
        self.assertEqual([], self.check({self.LIB + "libSystem.Private.CoreLib.dll.so": compiled(page(4))}))
        self.assert_only(self.check({self.LIB + "libOther.dll.so": elf64()}), "libOther.dll.so: not on the allow-list")
        self.assert_only(self.check({self.LIB + "libMs2.UiCode.dll.so": elf64()}), "libMs2.UiCode.dll.so: not on the allow-list")
        self.assert_only(self.check({self.LIB + "libMs2.Ui.dll.so": compiled(page(4), align=4096)}), "16 KB pages")
        self.assert_only(self.check({self.LIB + "libMS2Godot.dll.so": None}), "libMS2Godot.dll.so: missing")

    def test_the_jump_tables_are_in_the_form_mono_reads(self):
        lib = self.LIB + "libMS2Godot.dll.so"
        good = page(4)
        self.assertEqual([], self.check({lib: compiled(good, good)}))
        for wrong in ((0xD503201F, 0x10020110, *good[2:]),    # what the linker's relaxation makes: nop; adr x16
                      page(-4),                               # a slot before the code: Mono reads no sign
                      page(5),                                # a slot outside the data
                      (good[0], good[1] | 1 << 22, *good[2:])):    # add x16, x16, #32, lsl #12
            self.assert_only(self.check({lib: compiled(good, wrong)}), "1 of the 2 entries of its jump table are not in the form Mono reads")
        self.assert_only(self.check({lib: compiled()}), "0 of the 0 entries")

    def test_the_other_processors_libraries_fail(self):
        self.assert_only(self.check({"lib/x86_64/libgodot_android.so": elf64(machine=62)}), "not for arm64-v8a")
        self.assert_only(self.check({self.LIB + "libgodot_android.so": elf64(machine=62)}), "not an ELF image for arm64")

    def test_libraries_need_16_kb_pages(self):
        self.assert_only(self.check({self.LIB + "libc++_shared.so": elf64(4096)}), "aligned to 4096 bytes, not to 16384")
        self.assertTrue(all("not a multiple of 16384" in b for b in self.check(shift=4096)))
        self.assertEqual(len(pc.APK_LIB_NEED), len(self.check(shift=4096)))

    def test_desktop_only_parts_fail(self):
        for name in (self.LIB + "libms2_denoiser.so", self.LIB + "libcoreclr.so", self.LIB + "libclrgc.so", self.LIB + "libcef.so"):
            self.assert_only(self.check({name: elf64()}), "not on the allow-list")
        for name in ("assets/webview/ms2-webhost", "assets/denoiser-setup/setup.sh", "webview/ms2-webhost",
                     pc.APK_DOTNET + "crossgen2/crossgen2"):
            self.assert_only(self.check({name: ELF}), name)

    def test_game_files_fail_under_any_name(self):
        self.assert_only(self.check({"assets/Xml.m2d": b"MS2F"}), "a .m2d file")
        self.assert_only(self.check({"Xml.m2d": b"MS2F"}), "not on the allow-list")
        self.assert_only(self.check({pc.APK_DOTNET + "Ms2.Ui.dll": b"MS2F"}), "starts like a game file")
        self.assert_only(self.check({"classes.dex": b"MS2F"}), "starts like a game file")
        self.assert_only(self.check({"res/icon.webp": b"DDS "}), "not the picture its name says")

    def test_unknown_files_fail(self):
        for name in ("notes.txt", "res/mxbb.xml", "assets/table.bin", "META-INF/x.txt"):
            self.assert_only(self.check({name: b"\3\0\x08\0"}), name)
        self.assert_only(self.check({"assets/_cl_": bytes(300)}), "longer than the engine's start options")

    def test_a_missing_file_fails(self):
        for name in ("classes.dex", self.LIB + "libmonosgen-2.0.so", "assets/project.binary", pc.APK_DOTNET + "Ms2.Ui.dll", *pc.APK_LICENCES):
            bad = self.check({name: None})
            self.assertTrue(bad and all(name.rsplit("/", 1)[-1] in b and "missing" in b for b in bad), (name, bad))
        self.assert_only(self.check(expected=set(GOOD_PCK) | {"scripts/Other.cs"}), "assets/scripts/Other.cs: missing")

    def test_a_pack_file_must_be_tracked(self):
        self.assertEqual([], self.check(tracked={"scripts/Main.cs", "scenes/main.tscn"}))
        self.assertTrue(any("scripts/Main.cs" in b for b in self.check(tracked={"scenes/main.tscn"})))

    def test_the_list_of_global_classes_must_be_complete(self):
        want = {**GOOD_PCK, pc.CLASS_LIST: b'list=[{"class": &"A", "path": "res://ui/A.cs"}]'}
        name = "assets/" + pc.CLASS_LIST
        self.assertEqual([], [b for b in self.check({name: want[pc.CLASS_LIST]}, expected=want) if "no A" in b])
        self.assertTrue(any(b.startswith(name + ": no A (ui/A.cs)") for b in self.check({name: b"list=[]\n"}, expected=want)))

    def test_a_file_that_is_no_whole_apk_fails_with_a_finding(self):
        """Not with a Python traceback, whatever is broken; apksigner is stricter still (sign-apk.sh)."""
        flip = lambda b, at: b[:at] + bytes([b[at] ^ 0xFF]) + b[at + 1:]
        for name, whole, text in (("nothing", lambda b: b"", "not a whole APK"), ("half", lambda b: b[:len(b) // 2], "not a whole APK"),
                                  ("no end", lambda b: b[:-10], "not a whole APK"), ("a tail", lambda b: b + b"junk", "before or behind"),
                                  ("a head", lambda b: b"junk" * 4096 + b, "before or behind"),
                                  ("a changed byte", lambda b: flip(b, b.find(b"dex\n")), "classes.dex: damaged")):
            with self.subTest(name):
                self.assertTrue(any(text in b for b in self.check(whole=whole)), name)

    def test_a_file_twice_or_outside_the_package_fails(self):
        def twice(b):
            out = io.BytesIO(b)
            with warnings.catch_warnings():
                warnings.simplefilter("ignore")
                with zipfile.ZipFile(out, "a") as z:
                    z.writestr("resources.arsc", b"other")
            return out.getvalue()
        self.assertIn("resources.arsc: in the package twice", self.check(key=None, package=False, whole=twice))
        for name in ("assets/../../x.cs", "/etc/x", "assets\\..\\x.cs"):
            self.assert_only(self.check({name: b"x"}), "an absolute or ../ path")

    def test_debug_symbols_fail(self):
        for section in (".symtab", ".debug_info"):
            self.assert_only(self.check({self.LIB + "libgodot_android.so": unstripped(section)}), f"has its debug symbols ({section})")
        self.assertEqual([], self.check({self.LIB + "libgodot_android.so": unstripped(".comment")}))

    def test_our_own_code_names_no_folder_of_a_developers_machine(self):
        ui, lib = pc.APK_DOTNET + "Ms2.Ui.dll", self.LIB + "libgodot_android.so"
        for path in (b"/home/somebody/src/a.cs", b"/mnt/disk/a.cs", b"C:\\Users\\somebody\\a.cs", b"/Users/somebody/a.cs"):
            self.assert_only(self.check({ui: PE + b"\0" + path}), "names a folder of the machine that built it")
        self.assert_only(self.check({lib: elf64() + b"/home/somebody/godot/x.cpp"}), "names a folder of the machine that built it")
        for path in (b"/home/runner/work/a.cs", b"/home/click", b"/mnt/disks/build-disk/src/llvm"):
            self.assertEqual([], self.check({ui: PE + b"\0" + path}), path)
        self.assertEqual([], self.check({self.LIB + "libc++_shared.so": elf64() + b"/home/maker/x"}))

    def test_it_installs_from_android_10_on(self):
        """The engine's template sets it (engine/build.sh); the docs and the release notes say the same."""
        for sdk in (24, 26, 30, None):
            self.assert_only(self.check(sdk=0 if sdk is None else sdk), "installs from API")
        def read(*path):
            with open(os.path.join(REPO, *path), encoding="utf-8") as f:
                return f.read()
        self.assertIn(f" -Pexport_version_min_sdk={pc.APK_MIN_SDK} generateGodotMonoTemplates", read("engine", "build.sh"))
        self.assertIn("Android 10 or newer", read("docs", "android.md"))
        self.assertIn("Android 10 or newer", read("tools", "release", "publish.sh"))

    def test_a_debug_or_test_package_fails(self):
        self.assert_only(self.check(app={DEBUGGABLE: True}), "debuggable")
        self.assertEqual([], self.check(app={DEBUGGABLE: False}))
        self.assert_only(self.check(app={TEST_ONLY: True}), "test-only")
        self.assert_only(self.check(root={"package": "org.example"}), "the package is org.example")

    def test_the_permissions_are_exactly_the_needed_ones(self):
        more = "android.permission.READ_EXTERNAL_STORAGE"
        self.assert_only(self.check(permissions=pc.APK_PERMISSIONS | {more}), f"asks for {more}")
        self.assert_only(self.check(permissions=pc.APK_PERMISSIONS - {"android.permission.INTERNET"}), "does not ask for android.permission.INTERNET")

    def test_the_version_is_the_commits(self):
        self.assert_only(self.check(root={CODE: 2}), "version 012345678 (2), the commit's is 012345678 (1234)")
        self.assert_only(self.check(root={NAME: "0.1"}), "version 0.1 (1234)")

    def test_only_the_release_key_signs(self):
        self.assert_only(self.check(key=None), "signature: none")
        bad = self.check(key=b"CN=Android Debug, O=Android")
        self.assertEqual(2, len(bad))   # both schemes
        self.assertTrue(all("by a debug key" in b for b in bad), bad)
        self.assertTrue(all("by another key" in b for b in self.check(key=b"somebody")))
        self.assert_only(self.check({"META-INF/CERT.RSA": b"x"}), "scheme v1")

    def test_an_export_for_a_release_is_not_signed(self):
        self.assert_only(self.check(package=False), "an export for a release is not")

    def test_the_notices_carry_what_only_the_android_build_holds(self):
        self.assertGreaterEqual(len(pc.LINKED_NOTICE_ANDROID), 3)
        whole = [n for part in (pc.OFL_NOTICE, pc.NIFXML_NOTICE, *pc.LINKED_NOTICE.values()) for n in part]
        for name, phrases in pc.LINKED_NOTICE_ANDROID.items():
            others = [p for n, part in pc.LINKED_NOTICE_ANDROID.items() if n != name for p in part]
            for package, key in ((True, self.KEY), (False, None)):
                bad = self.check({"assets/licences/THIRD-PARTY-NOTICES.txt": "\n".join(whole + others).encode()}, package=package, key=key)
                self.assert_only(bad, f"no {name} licence text")

    def test_the_real_notices_pass(self):
        with open(os.path.join(REPO, "tools", "release", "THIRD-PARTY-NOTICES.txt"), "rb") as f:
            self.assertEqual([], self.check({"assets/licences/THIRD-PARTY-NOTICES.txt": f.read()}))

    def test_our_own_code_carries_the_pinned_nifxml_and_its_licence(self):
        """An app has no nifxml/ folder beside it: the game's file is a resource (game/MS2Godot.csproj)."""
        self.assert_only(self.check({self.OWN_DLL: self.dll(self.NIFXML.replace(b"0.10", b"0.11"))}), "not the pinned nif.xml in it")
        self.assert_only(self.check({self.OWN_DLL: self.dll(self.NIFXML[:-3])}), "not the pinned nif.xml in it")
        self.assert_only(self.check({self.OWN_DLL: self.dll(b"")}), "no nif.xml in it")
        self.assert_only(self.check({self.OWN_DLL: self.dll(self.NIFXML, b"MIT")}), "no GPL-3.0 text of nif.xml in it")
        with open(os.path.join(REPO, "tools", "release", "THIRD-PARTY-NOTICES.txt"), encoding="utf-8") as f:
            without = f.read().replace(pc.NIFXML_NOTICE[1], "")
        self.assert_only(self.check({"assets/licences/THIRD-PARTY-NOTICES.txt": without.encode()}), "no nifxml GPL-3.0 licence text")
        with open(os.path.join(REPO, "game", "MS2Godot.csproj"), encoding="utf-8") as f:
            project = f.read()
        for name in pc.NIFXML_FILES:
            self.assertIn(f'<EmbeddedResource Include="../external/nifxml/{name}" LogicalName="nifxml/{name}" />', project)

    def test_the_phone_page_needs_no_permission_and_its_scripts_are_in_the_pack(self):
        """Android's own folder dialog gives the right to one folder: no permission for the storage."""
        self.assertEqual({"android.permission.INTERNET", "android.permission.ACCESS_NETWORK_STATE", "android.permission.WAKE_LOCK"}, pc.APK_PERMISSIONS)
        for p in ("READ_EXTERNAL_STORAGE", "MANAGE_EXTERNAL_STORAGE", "READ_MEDIA_VIDEO"):
            self.assertEqual(1, len(self.check(permissions=pc.APK_PERMISSIONS | {"android.permission." + p})), p)
        names = {n for n, _, _ in pc.repo_pack(REPO, "android")[1]}
        self.assertLessEqual({"scripts/AndroidFiles.cs", "ui/launch/PhoneFilesPage.cs"}, names)
        self.assertFalse([n for n in names if "PhoneFilesCheck" in n or n.startswith("tools/") or "copy-game-files" in n])

    def test_the_certificate_is_the_one_the_signing_script_checks(self):
        self.doCleanups()
        with open(os.path.join(REPO, "tools", "release", "sign-apk.sh"), encoding="utf-8") as f:
            self.assertIn(f"\nCERTIFICATE={pc.APK_CERTIFICATE}\n", f.read())

    def test_this_repository_predicts_an_android_pack_that_passes(self):
        bad, n, _ = pc.predict_check(REPO, "android")
        self.assertEqual([], bad)
        self.assertGreater(n, 100)


class CopyScriptsTest(unittest.TestCase):
    """The two scripts published beside the APK."""

    def check(self, name, change=lambda b: b):
        with tempfile.TemporaryDirectory(prefix="package-check-") as tmp:
            out = subprocess.run([sys.executable, "-I", os.path.join(REPO, "tools", "release", "package.py"), "copy-scripts", tmp],
                                 check=True, capture_output=True, text=True).stdout.split()
            self.assertEqual([os.path.join(tmp, n) for n in pc.COPY_SCRIPTS], out)
            path = os.path.join(tmp, name)
            with open(path, "rb") as f:
                data = f.read()
            with open(path, "wb") as f:
                f.write(change(data))
            return pc.check_copy_script(path)[0]

    def test_ours_pass_and_are_what_the_repository_has(self):
        for name, end in pc.COPY_SCRIPTS.items():
            self.assertEqual([], self.check(name))
            with open(os.path.join(REPO, "tools", "android", name), "rb") as f:
                self.assertEqual([], [ln for ln in f.read().split(b"\n")[:-1] if ln.endswith(b"\r") != (end == b"\r\n")], name)

    def test_what_a_copy_script_must_not_do_fails(self):
        for name, end in pc.COPY_SCRIPTS.items():
            adb = b'"$adb"' if name.endswith(".sh") else b"adb"
            note = b"# " if name.endswith(".sh") else b"rem "
            for line, why in ((b"curl -O https://example.org/a.zip", "fetches something (curl)"), (b"powershell -c iwr x", "fetches something (powershell)"),
                              (b"rm -rf x", "deletes something"), (b"del /q x", "deletes something"), (adb + b" shell \"rm x\"", "deletes something"),
                              (adb + b" pull /sdcard/x", "adb pull: not one"), (adb + b" install x.apk", "adb install: not one"),
                              (note + b"/home/somebody/x/y", "names a folder of a developer's machine"), (note + b"\xc3\xa9", "not plain ASCII")):
                bad = self.check(name, lambda b: b + line + end)
                self.assertEqual(1, len(bad), (name, line, bad))
                self.assertIn(why, bad[0])
            other = (lambda b: b.replace(b"\r\n", b"\n")) if end == b"\r\n" else (lambda b: b.replace(b"\n", b"\r\n"))
            self.assertIn("lines do not all end", self.check(name, other)[0])
            self.assertIn("lines do not all end", self.check(name, lambda b: b + b"echo")[0])

    def test_the_command_line_takes_them(self):
        r = subprocess.run([sys.executable, "-I", os.path.join(REPO, "tools", "release", "package-check.py"), "--platform", "android",
                            *[os.path.join(REPO, "tools", "android", n) for n in pc.COPY_SCRIPTS]], capture_output=True, text=True)
        self.assertEqual((0, 2), (r.returncode, r.stdout.count(" OK")), r.stdout + r.stderr)


class SwitchPackTest(unittest.TestCase):
    """The pack that starts an update's new version while the files of the game folder are replaced."""

    def test_it_leaves_out_the_same_arguments_as_the_game(self):
        with open(os.path.join(REPO, "src", "Ms2.Formats", "Update", "UpdateArguments.cs"), encoding="utf-8") as f:
            game = re.search(r"Once = \[(.*?)\];", f.read())[1]
        self.assertEqual(json.loads(f"[{game}]"), json.loads("[" + re.search(r"const ONCE := \[(.*?)\]", up.FILES["go.gd"])[1] + "]"))

    def test_it_reads_the_engines_arguments_where_the_game_leaves_them(self):
        with open(os.path.join(REPO, "src", "Ms2.Formats", "Update", "UpdatePlace.cs"), encoding="utf-8") as f:
            name = re.search(r'Path.Combine\(Work, "([^"]+)"\), string.Join', f.read())[1]
        self.assertIn(f'.path_join(".ms2-update/{name}")', up.FILES["go.gd"])

    def test_it_tells_the_player_when_the_new_version_is_gone(self):
        script = up.FILES["go.gd"]
        self.assertIn("if not FileAccess.file_exists(next) or OS.create_process(next, kept) < 0:", script)
        self.assertIn('OS.alert(LOST, "MS2Godot")', script)


class WorkflowTest(unittest.TestCase):
    """The build server's jobs run with the rights they name, not with the repository's default ones."""

    def test_every_workflow_names_its_permissions(self):
        folder = os.path.join(REPO, ".github", "workflows")
        files = sorted(f for f in os.listdir(folder) if f.endswith((".yml", ".yaml")))
        self.assertGreaterEqual(len(files), 3, files)
        for name in files:
            with self.subTest(name):
                with open(os.path.join(folder, name), encoding="utf-8") as f:
                    text = f.read()
                block = re.search(r"^permissions:\n((?:  \S.*\n)+)", text, re.M)
                self.assertIsNotNone(block, name + " has no top level permissions block")
                self.assertEqual(["contents: read"], [l.strip() for l in block.group(1).splitlines()], name)


if __name__ == "__main__":
    unittest.main()
