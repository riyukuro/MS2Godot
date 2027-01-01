#!/usr/bin/env python3
"""Tests of engine/check-sharp.py with small libraries made here: python3 -I engine/test_check_sharp.py"""
import json
import os
import struct
import subprocess
import tempfile
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))


def library(*texts):
    """The metadata of a managed dll with these text constants, as ECMA-335 II.24.2 lays it out."""
    us = b"\0"
    for t in texts:
        b = t.encode("utf-16-le") + b"\0"
        us += (bytes([len(b)]) if len(b) < 0x80 else struct.pack(">H", 0x8000 | len(b))) + b
    head = b"BSJB" + struct.pack("<HHII", 1, 1, 0, 12) + b"v4.0.30319\0\0" + struct.pack("<HH", 0, 2)
    at = len(head) + 20 + 12
    return b"MZ".ljust(64, b"\0") + head + struct.pack("<II", at, 4) + b"#Strings\0\0\0\0" + struct.pack("<II", at + 4, len(us)) + b"#US\0" + bytes(4) + us


class CheckSharpTest(unittest.TestCase):
    API = [{"name": "Node", "api_type": "core", "methods": [{"name": "add_child"}, {"name": "raw", "arguments": [{"type": "const void*"}]}]},
           {"name": "Object", "api_type": "core", "methods": [{"name": "to_string"}]},
           {"name": "AudioStreamMPEGFrames", "api_type": "core", "methods": [{"name": "keep_" + "decoded" * 12}]},
           {"name": "EditorPlugin", "api_type": "editor", "methods": [{"name": "add_child"}, {"name": "edit"}]}]
    CORE = ("Node", "add_child", "Object", "AudioStreamMPEGFrames", "keep_" + "decoded" * 12)
    EDITOR = ("EditorPlugin", "edit")

    def check(self, core=CORE, editor=EDITOR, api=API, needs=("AudioStreamMPEGFrames",)):
        with tempfile.TemporaryDirectory() as d:
            for name, data in (("GodotSharp.dll", core), ("GodotSharpEditor.dll", editor)):
                with open(os.path.join(d, name), "wb") as f:
                    f.write(data if isinstance(data, bytes) else library(*data))
            with open(os.path.join(d, "api.json"), "w", encoding="utf-8") as f:
                json.dump({"classes": api}, f)
            r = subprocess.run(["python3", "-I", os.path.join(HERE, "check-sharp.py"), os.path.join(d, "api.json"), d, *needs], capture_output=True, text=True)
        return r.returncode, r.stdout + r.stderr

    def test_the_editors_own_library(self):
        rc, out = self.check()
        self.assertEqual((0, "C# library: the editor's own (4 classes, AudioStreamMPEGFrames)\n"), (rc, out))

    def test_a_class_or_a_method_that_is_missing(self):
        for gone, named in (("AudioStreamMPEGFrames", "AudioStreamMPEGFrames"), ("add_child", "Node.add_child, EditorPlugin.add_child")):
            rc, out = self.check([t for t in self.CORE if t != gone])
            self.assertEqual(1, rc)
            self.assertIn(f"missing ({named})", out)
        self.assertEqual(1, self.check(editor=("EditorPlugin",))[0])
        # a class of the running game is looked for in the library the game gets
        self.assertEqual(1, self.check([t for t in self.CORE if t != "Node"], ("Node", *self.EDITOR))[0])

    def test_an_engine_without_the_class_the_game_needs(self):
        api = [c for c in self.API if c["name"] != "AudioStreamMPEGFrames"]
        rc, out = self.check(api=api)
        self.assertEqual(1, rc)
        self.assertIn("the editor has no AudioStreamMPEGFrames", out)
        self.assertEqual(0, self.check(api=api, needs=())[0])

    def test_what_is_no_library_is_not_a_right_one(self):
        whole = library(*self.CORE)
        for bad in (b"", b"MZ", whole[:70], whole[:-200], b"not a dll" * 99):
            self.assertEqual(2, self.check(bad)[0], bad[:9])


if __name__ == "__main__":
    unittest.main()
