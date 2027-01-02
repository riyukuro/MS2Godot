#!/usr/bin/env python3
"""Tests of tools/release/export.sh with a stand-in for the Godot editor (Linux): python3 -I tools/release/test_export.py"""
import json
import os
import re
import shutil
import struct
import subprocess
import tempfile
import unittest
import uuid
import zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
# the editor: logs its call, fails the import when told to, and writes what an export of the real one leaves: the GodotSharp.dll
# is the one it was handed (MS2_GODOTSHARP), or the stock package's when told so (SHIPS=stock) or when it was handed none
EDITOR = """#!/bin/sh
eng=$(dirname "$0")
for a in "$@"; do
    case "$a" in
        --dump-extension-api) echo "$API" > extension_api.json; exit 0 ;;
        --import) echo import >> "$eng/calls"; echo "ERROR: Error importing 'res://icon.svg'."; exit "$IMPORT_RC" ;;
        --export-release|--export-debug) mode=$a; echo export >> "$eng/calls"; cp "$(dirname "$0")/../repo/game/export_presets.cfg" "$eng/presets.used" ;;
    esac
    out=$a
done
case "$mode" in --export-debug) log=1_ExportDebug ;; *) log=1_ExportRelease ;; esac
case "$out" in *.apk) gc=stock ;; *) gc=Satori ;; esac
mkdir -p "$eng/editor_data/mono/build_logs/$log"
echo "GC: $gc stand-in" > "$eng/editor_data/mono/build_logs/$log/msbuild_log.txt"
[ -z "$AOT_SAYS" ] || printf '    Exec: %s\\n' "$AOT_SAYS" >> "$eng/editor_data/mono/build_logs/$log/msbuild_log.txt"
dll=$MS2_GODOTSHARP
[ "$SHIPS" != stock ] && [ -n "$dll" ] || dll=$eng/stock.dll
case "$out" in
    *.apk) for a in arm64 x86_64; do mkdir -p "$eng/apk/assets/$a"; cp "$dll" "$eng/apk/assets/$a/GodotSharp.dll"; done
        (cd "$eng/apk" && python3 -m zipfile -c "$out" assets/); exit 0 ;;
    *) mkdir -p "$(dirname "$out")/data_MS2Godot"; cp "$dll" "$(dirname "$out")/data_MS2Godot/GodotSharp.dll" ;;
esac
cat > "$out" <<'EXE'
#!/bin/sh
echo "game $*" >> "$(dirname "$0")/../eng/calls"
[ "$GAME_RC" = 0 ] && echo "engine: ok (stand-in)" || echo "engine: WRONG BUILD: stand-in"
exit "$GAME_RC"
EXE
chmod +x "$out"
"""
PRESETS = '[preset.0]\n\nname="Linux"\n\n[preset.0.options]\n\ncustom_template/debug=""\ncustom_template/release=""\n'
ENGINE, STOCK = uuid.UUID(int=0x1234 << 64), uuid.UUID(int=0x5678 << 64)


def dll(mvid, il_only=True, text="AudioStreamMPEGFrames"):
    """The least a managed dll has: headers, one section, the CLI header, metadata with a #Strings, a #GUID and a #US stream. il_only=False
    puts other bytes in front of the metadata, as a ReadyToRun image of the same module has."""
    cli, md = 0x10, 0x60 if il_only else 0x90
    streams = struct.pack("<II", 0x60, 4) + b"#Strings\0\0\0\0" + struct.pack("<II", 0x64, 16) + b"#GUID\0\0\0" + struct.pack("<II", 0x74, 64) + b"#US\0"
    meta = (b"BSJB" + struct.pack("<HHII", 1, 1, 0, 12) + b"v4.0.30319\0\0" + struct.pack("<HH", 0, 3) + streams).ljust(0x64, b"\0") + mvid.bytes_le
    meta += (bytes([0, 2 * len(text) + 1]) + text.encode("utf-16-le")).ljust(64, b"\0")
    body = bytearray(0x200)
    struct.pack_into("<IHHII", body, cli, 72, 2, 5, 0x2000 + md, len(meta))
    body[md:md + len(meta)] = meta
    opt = bytearray(240)
    struct.pack_into("<H", opt, 0, 0x20B)
    struct.pack_into("<II", opt, 112 + 14 * 8, 0x2000 + cli, 72)
    head = b"MZ".ljust(0x3C, b"\0") + struct.pack("<I", 0x40) + b"PE\0\0" + struct.pack("<HHIIIHH", 0x8664, 1, 0, 0, 0, len(opt), 0x2022)
    section = b".text\0\0\0" + struct.pack("<4I", len(body), 0x2000, len(body), 0x200) + bytes(16)
    return (head + opt + section).ljust(0x200, b"\0") + bytes(body)


class ExportTest(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory(prefix="export-")
        self.addCleanup(tmp.cleanup)
        self.root, self.eng, self.out = (os.path.join(tmp.name, n) for n in ("repo", "eng", "out"))
        os.makedirs(os.path.join(self.root, "tools", "release"))
        os.makedirs(os.path.join(self.root, "game"))
        os.makedirs(self.eng)
        for n in ("export.sh", "android-preset.cfg", "godotsharp-check.py", "release_name.py", "version-code.sh"):
            shutil.copy(os.path.join(HERE, n), os.path.join(self.root, "tools", "release"))
        self.number("0.826")
        self.presets = os.path.join(self.root, "game", "export_presets.cfg")
        with open(self.presets, "w") as f:
            f.write(PRESETS)
        for a in (["init", "-q"], ["add", "-A"], ["-c", "user.name=t", "-c", "user.email=t@localhost", "-c", "commit.gpgsign=false", "commit", "-qm", "1"]):
            subprocess.run(["git", "-C", self.root, *a], check=True, capture_output=True)
        editor = os.path.join(self.eng, "godot.linuxbsd.editor.x86_64.mono")
        with open(editor, "w") as f:
            f.write(EDITOR)
        os.chmod(editor, 0o755)
        for n in ("godot.linuxbsd.template_release.x86_64.mono", "._sc_"):
            open(os.path.join(self.eng, n), "w").close()
        for n in ("android_debug.apk", "android_release.apk"):
            self.template(n, "arm64-v8a", "x86_64")
        self.tools = {"ANDROID_HOME": os.path.join(tmp.name, "sdk"), "JAVA_HOME": os.path.join(tmp.name, "jdk")}
        os.makedirs(os.path.join(tmp.name, "sdk", "build-tools"))
        os.makedirs(os.path.join(tmp.name, "jdk", "bin"))
        shutil.copy(editor, os.path.join(tmp.name, "jdk", "bin", "java"))
        self.write(os.path.join(tmp.name, "bin", "dotnet"), b'#!/bin/sh\necho "build $*" >> "$ENG/calls"\nexit "${BUILD_RC:-0}"\n')
        os.chmod(os.path.join(tmp.name, "bin", "dotnet"), 0o755)
        self.path = os.path.join(tmp.name, "bin") + os.pathsep + os.environ["PATH"]
        self.sharp = os.path.join(self.eng, "GodotSharp", "Api", "Release", "GodotSharp.dll")
        os.makedirs(os.path.dirname(self.sharp))
        self.write(self.sharp, dll(ENGINE))
        self.write(os.path.join(os.path.dirname(self.sharp), "GodotSharpEditor.dll"), dll(STOCK, text="EditorPlugin"))
        os.makedirs(os.path.join(self.root, "engine"))
        shutil.copy(os.path.join(HERE, "..", "..", "engine", "check-sharp.py"), os.path.join(self.root, "engine"))
        self.write(os.path.join(self.eng, "stock.dll"), dll(STOCK))

    def template(self, name, *abis, engine=b"\0mono_dl_fallback_register\0"):
        with zipfile.ZipFile(os.path.join(self.eng, name), "w") as z:
            for a in abis:
                z.writestr(f"lib/{a}/libgodot_android.so", engine)

    @staticmethod
    def write(path, data):
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "wb") as f:
            f.write(data)

    @staticmethod
    def api(*core):
        return json.dumps({"classes": [{"name": n, "api_type": "core"} for n in core] + [{"name": "EditorPlugin", "api_type": "editor"}]})

    def export(self, import_rc, platform="linux", game_rc=0, ships="engine", **more):
        env = {k: v for k, v in os.environ.items() if not k.startswith(("MS2_", "GODOT_ANDROID_")) and k not in ("ANDROID_HOME", "JAVA_HOME")}
        env.update(self.tools if platform == "android" else {}, **{"AOT_SAYS": "AOT: 7 methods in 2 libraries", "API": self.api("AudioStreamMPEGFrames"), **more})
        r = subprocess.run(["bash", os.path.join(self.root, "tools", "release", "export.sh"), platform, self.eng, self.out],
                           capture_output=True, text=True, env={**env, "PATH": self.path, "ENG": self.eng, "IMPORT_RC": str(import_rc), "GAME_RC": str(game_rc), "SHIPS": ships})
        with open(os.path.join(self.eng, "calls")) as f:
            calls = [c.split()[0] for c in f.read().splitlines()]
        with open(self.presets) as f:
            self.assertEqual(PRESETS, f.read(), "the export preset is put back")
        return r, calls

    def test_an_export_goes_through(self):
        r, calls = self.export(0)
        self.assertEqual(0, r.returncode, r.stdout + r.stderr)
        self.assertEqual(["build", "import", "export", "game"], calls)
        self.assertTrue(os.path.isfile(os.path.join(self.out, "MS2Godot.x86_64")))
        self.assertIn("engine: ok", r.stdout)

    def test_an_export_ships_the_engines_own_godotsharp(self):
        for platform in ("linux", "android"):
            with self.subTest(platform=platform):
                r, _ = self.export(0, platform)
                self.assertEqual(0, r.returncode, r.stdout + r.stderr)
                self.assertIn(f"GodotSharp: the engine's own ({ENGINE}, {2 if platform == 'android' else 1} file", r.stdout)
                shutil.rmtree(self.out)

    def test_an_export_with_the_stock_godotsharp_fails(self):
        for platform in ("linux", "android"):
            with self.subTest(platform=platform):
                r, calls = self.export(0, platform, ships="stock")
                self.assertEqual(1, r.returncode, r.stdout + r.stderr)
                self.assertNotIn("game", calls)
                self.assertIn(f"is not the engine's: {STOCK}, the engine's is {ENGINE}", r.stderr)
                shutil.rmtree(self.out)

    def test_an_engine_folder_without_godotsharp_stops_before_the_import(self):
        os.remove(self.sharp)
        open(os.path.join(self.eng, "calls"), "w").close()
        r, calls = self.export(0)
        self.assertEqual((2, []), (r.returncode, calls), r.stdout + r.stderr)
        self.assertIn("GodotSharp.dll (engine/fetch.sh)", r.stderr)

    def test_the_library_of_another_engine_stops_before_the_import(self):
        """The export would ship it, and the game would run without the newer classes and say nothing."""
        for platform in ("linux", "android"):
            with self.subTest(platform=platform):
                r, calls = self.export(0, platform, API=self.api("Node", "AudioStreamMPEGFrames"))
                self.assertEqual((1, ["build"]), (r.returncode, calls[-1:]), r.stdout + r.stderr)
                self.assertIn("another engine: 1 names are missing (Node)", r.stderr)
        r, _ = self.export(0, API=self.api())
        self.assertEqual(1, r.returncode, r.stdout + r.stderr)
        self.assertIn("the editor has no AudioStreamMPEGFrames", r.stderr)
        r, _ = self.export(0, API="")
        self.assertEqual(1, r.returncode, "an editor that does not answer")

    def check(self, *paths):
        return subprocess.run(["python3", "-I", os.path.join(HERE, "godotsharp-check.py"), self.sharp, *paths], capture_output=True, text=True)

    def test_the_module_id_counts_not_the_bytes(self):
        os.makedirs(self.out)
        shipped = os.path.join(self.out, "GodotSharp.dll")
        self.assertEqual(1, self.check(self.out).returncode, "no GodotSharp.dll at all")
        self.write(shipped, dll(ENGINE, il_only=False))
        self.assertNotEqual(dll(ENGINE), dll(ENGINE, il_only=False))
        self.assertEqual(0, self.check(self.out).returncode)
        for bad in (dll(STOCK), b"", b"MZ", dll(ENGINE)[:0x240], b"not a dll" * 99):
            self.write(shipped, bad)
            self.assertEqual(1, self.check(self.out).returncode, bad[:9])

    def test_every_processor_types_dll_of_a_package_counts(self):
        apk = os.path.join(self.eng, "two.apk")
        with zipfile.ZipFile(apk, "w") as z:
            z.writestr("assets/arm64/GodotSharp.dll", dll(ENGINE))
            z.writestr("assets/x86_64/GodotSharp.dll", dll(STOCK))
        r = self.check(apk)
        self.assertEqual(1, r.returncode)
        self.assertIn("assets/x86_64/GodotSharp.dll is not the engine's", r.stderr)
        self.assertNotIn("arm64", r.stderr)

    def test_a_client_on_an_engine_it_cannot_use_is_not_an_export(self):
        r, calls = self.export(0, game_rc=3)
        self.assertEqual(1, r.returncode, r.stdout + r.stderr)
        self.assertEqual("game", calls[-1])
        self.assertIn("engine: WRONG BUILD", r.stderr)

    def test_a_failed_build_stops_before_the_import(self):
        """The import would go through without the C# types, and the export with an empty list of them."""
        r, calls = self.export(0, BUILD_RC="1")
        self.assertEqual((1, ["build"]), (r.returncode, calls), r.stdout + r.stderr)
        self.assertIn("the C# build failed", r.stderr)

    def test_a_failed_import_stops_the_export(self):
        for rc in (1, 139):   # an error, a crash
            with self.subTest(rc=rc):
                r, calls = self.export(rc)
                self.assertEqual(1, r.returncode, r.stdout + r.stderr)
                self.assertNotIn("export", calls)
                self.assertIn(f"import failed (rc {rc}", r.stderr)
                self.assertIn("Error importing 'res://icon.svg'", r.stderr)   # the end of its log
                self.assertEqual([], os.listdir(self.out))

    def test_the_android_preset_is_there_for_an_android_export_only(self):
        r, calls = self.export(0, "android")
        self.assertEqual(0, r.returncode, r.stdout + r.stderr)
        self.assertEqual(["build", "import", "export"], calls)
        with open(os.path.join(self.eng, "presets.used")) as f:
            used = f.read()
        self.assertIn('name="Android"', used)
        self.assertIn(f'[preset.2.options]\n\ncustom_template/debug="{self.eng}/android_debug.apk"'.replace("\n\n", "\n"), used)

    def preset(self, **more):
        """The options of the Android preset an export ran with, by name."""
        r, _ = self.export(0, "android", **more)
        self.assertEqual(0, r.returncode, r.stdout + r.stderr)
        shutil.rmtree(self.out)
        with open(os.path.join(self.eng, "presets.used")) as f:
            return dict(line.split("=", 1) for line in f.read().split("[preset.2.options]", 1)[1].splitlines() if "=" in line)

    def git(self, *a):
        return subprocess.run(["git", "-C", self.root, "-c", "user.name=t", "-c", "user.email=t@localhost", "-c", "commit.gpgsign=false", *a],
                              check=True, capture_output=True, text=True).stdout.strip()

    def number(self, number):
        with open(os.path.join(self.root, "tools", "release", "version.txt"), "w") as f:
            f.write(f"number {number}\ntag version\n")

    def test_an_apk_has_the_version_of_its_commit(self):
        for count, number in ((1, "0.826"), (2, "0.827"), (3, "1.0")):
            self.number(number)
            if count > 1:
                self.git("commit", "-qam", number)
            p = self.preset()
            self.assertEqual((str(count), f'"{number}"'), (p["version/code"], p["version/name"]))
        self.assertEqual("7", self.preset(MS2_ANDROID_VERSION_CODE="7")["version/code"])
        for bad in ("0", "x", "-1", "1 2"):
            r, calls = self.export(0, "android", MS2_ANDROID_VERSION_CODE=bad)
            self.assertEqual(2, r.returncode, r.stdout + r.stderr)

    def test_a_release_apk_has_no_signature_unless_a_key_is_named(self):
        self.assertEqual("true", self.preset()["package/signed"])
        self.assertEqual("false", self.preset(MS2_ANDROID_MODE="release")["package/signed"])
        self.assertEqual("true", self.preset(MS2_ANDROID_MODE="release", GODOT_ANDROID_KEYSTORE_RELEASE_PATH="/x")["package/signed"])

    def test_a_release_apk_has_its_code_compiled_ahead_of_time_or_there_is_none(self):
        def export(**more):
            shutil.rmtree(self.out, ignore_errors=True)
            return self.export(0, "android", MS2_ANDROID_MODE="release", **more)
        r, _ = export()
        self.assertEqual(0, r.returncode, r.stdout + r.stderr)
        self.assertIn("\nAOT: 7 methods in 2 libraries\n", r.stdout)
        self.assertNotIn("new recording", r.stdout)
        r, _ = export(AOT_SAYS="")
        self.assertEqual(1, r.returncode)
        self.assertIn("no C# was compiled ahead of time", r.stderr)
        r, _ = export(AOT_SAYS="", MS2_ANDROID_AOT="0")
        self.assertEqual(0, r.returncode, r.stdout + r.stderr)
        self.assertIn("no C# compiled ahead of time", r.stdout)

    def test_an_export_passes_on_that_the_recording_is_old(self):
        says = "AOT: 7 methods in 2 libraries\nAOT profile: make a new recording, it is 31 days old"
        r, _ = self.export(0, "android", MS2_ANDROID_MODE="release", AOT_SAYS=says, GITHUB_ACTIONS="true")
        self.assertEqual(0, r.returncode, r.stdout + r.stderr)
        self.assertIn("\n::warning::AOT profile: make a new recording, it is 31 days old\n", r.stdout)

    def test_an_engine_that_does_not_find_the_code_stops_a_release_before_the_import(self):
        self.template("android_release.apk", "arm64-v8a", engine=b"mono_set_crash_chaining")
        open(os.path.join(self.eng, "calls"), "w").close()
        r, calls = self.export(0, "android", MS2_ANDROID_MODE="release")
        self.assertEqual((2, []), (r.returncode, calls), r.stdout + r.stderr)
        self.assertIn("does not find C# compiled ahead of time", r.stderr)
        r, _ = self.export(0, "android", MS2_ANDROID_MODE="release", MS2_ANDROID_AOT="0", AOT_SAYS="")
        self.assertEqual(0, r.returncode, r.stdout + r.stderr)

    def test_an_apk_holds_the_processors_of_its_template(self):
        self.template("android_debug.apk", "arm64-v8a")
        p = self.preset()
        self.assertEqual(("true", "false", "false", "false"), tuple(p[f"architectures/{a}"] for a in ("arm64-v8a", "x86_64", "x86", "armeabi-v7a")))
        self.template("android_debug.apk")
        r, _ = self.export(0, "android")
        self.assertEqual(2, r.returncode)
        self.assertIn("is not an Android template", r.stderr)

    def test_an_android_export_needs_its_tools(self):
        open(os.path.join(self.eng, "calls"), "w").close()
        r, _ = self.export(0, "android", JAVA_HOME="/nonexistent")
        self.assertEqual(2, r.returncode)
        self.assertIn("engine/android-sdk.sh", r.stderr)
        self.preset()
        with open(os.path.join(self.eng, "editor_data", "editor_settings-4.8.tres")) as f:
            settings = f.read()
        for k, v in (("android_sdk_path", "ANDROID_HOME"), ("java_sdk_path", "JAVA_HOME")):
            self.assertIn(f'export/android/{k} = "{self.tools[v]}"\n', settings)
        self.preset(JAVA_HOME="/nonexistent")   # the settings that are there keep their own paths

    def test_an_engine_folder_that_exported_for_linux_before_exports_for_android(self):
        """The editor leaves its settings there, with paths for the Android tools that lead nowhere."""
        path = os.path.join(self.eng, "editor_data", "editor_settings-4.8.tres")
        self.write(path, ('[gd_resource type="EditorSettings" format=3]\n\n[sub_resource type="InputEventKey" id="a"]\nkeycode = 75\n\n[resource]\n'
                          'interface/theme = "x"\nexport/android/java_sdk_path = "/nonexistent/java-sdk-17"\n'
                          'export/android/android_sdk_path = "/nonexistent/android-sdk"\n').encode())
        self.preset()
        with open(path) as f:
            head, settings = f.read().split("\n[resource]\n")
        self.assertIn("keycode = 75", head)
        lines = settings.splitlines()
        self.assertIn('interface/theme = "x"', lines)
        self.assertEqual(sorted([f'export/android/android_sdk_path = "{self.tools["ANDROID_HOME"]}"', f'export/android/java_sdk_path = "{self.tools["JAVA_HOME"]}"',
                                 "export/android/shutdown_adb_on_exit = false"]), sorted(n for n in lines if n.startswith("export/")))

    def test_the_shared_list_has_desktop_presets_only(self):
        """The editor's Export All is off for everybody who cannot export every preset of the list."""
        with open(os.path.join(HERE, "..", "..", "game", "export_presets.cfg")) as f:
            platforms = re.findall(r'(?m)^platform="(.*)"$', f.read())
        self.assertEqual(["Linux", "Windows Desktop"], platforms)


if __name__ == "__main__":
    unittest.main()
