#!/usr/bin/env python3
"""The two files of a release package that belong to the game's update of itself (src/Ms2.Formats/Update/UpdatePlace.cs).

MS2Godot.update.pck: a Godot pack of three small text files. While an update replaces the files of the game folder it lies there as
MS2Godot.pck, so that a start in the middle of it (after a power cut) goes to the new version's own folder, .ms2-update/new, which is
whole. It draws nothing, opens no window and needs no .NET.
MS2Godot-files.txt: the package's files with their sizes and SHA-256, so that an update knows them from the player's.

package.py makes both; package-check.py checks that a package holds exactly these.
"""
import hashlib
import struct

SWITCH = "MS2Godot.update.pck"
LIST = "MS2Godot-files.txt"
# the folder an export puts the .NET part in; Godot names it after the preset's platform
DATA_DIR = {"linux": "data_MS2Godot_linuxbsd_x86_64", "windows": "data_MS2Godot_windows_x86_64"}
LIST_HEAD = "# The files of this MS2Godot package. An update of the game reads it to tell them from yours.\n"

FILES = {
    "project.godot": """config_version=5

[application]

config/name="MS2Godot"
run/main_scene="res://go.tscn"

[debug]

file_logging/enable_file_logging=false
file_logging/enable_file_logging.pc=false

[display]

display_server/driver.linuxbsd="headless"
display_server/driver.windows="headless"
""",
    "go.tscn": """[gd_scene load_steps=2 format=3]

[ext_resource type="Script" path="res://go.gd" id="1"]

[node name="Go" type="Node"]
script = ExtResource("1")
""",
    # a ticket or password is used once and is on no second command line (UpdateArguments.Kept)
    "go.gd": """extends Node

const ONCE := ["ticket", "server-start", "password", "passwd", "pass", "pw", "token"]
const LOST := "The update of the game was cut off, and the new version in the folder .ms2-update is gone. Download the newest release and unpack it over the game's folder. Your settings and the game data stay."

func given() -> PackedStringArray:
\tif OS.get_name() == "Linux":
\t\tvar f := FileAccess.open("/proc/self/cmdline", FileAccess.READ)
\t\tif f != null:
\t\t\tvar b := f.get_buffer(1 << 20)
\t\t\tvar all := PackedStringArray()
\t\t\tvar from := 0
\t\t\tfor i in b.size():
\t\t\t\tif b[i] == 0:
\t\t\t\t\tall.append(b.slice(from, i).get_string_from_utf8())
\t\t\t\t\tfrom = i + 1
\t\t\tif all.size() > 0:
\t\t\t\treturn all.slice(1)
\t# Windows: the engine keeps its own arguments to itself, so the client that began to replace the files has left them here
\tvar own := PackedStringArray()
\tvar note := OS.get_executable_path().get_base_dir().path_join(".ms2-update/engine-args")
\tif FileAccess.file_exists(note):
\t\town = FileAccess.get_file_as_string(note).split("\\n", false)
\town.append_array(OS.get_cmdline_args())
\tvar user := OS.get_cmdline_user_args()
\tif user.size() > 0:
\t\town.append("--")
\t\town.append_array(user)
\treturn own

func _ready() -> void:
\tvar kept := PackedStringArray()
\tvar skip := false
\tfor a in given():
\t\tvar takes := skip and not a.begins_with("--")
\t\tskip = false
\t\tif takes:
\t\t\tcontinue
\t\tif a.begins_with("-") and a.lstrip("-").get_slice("=", 0).to_lower() in ONCE:
\t\t\tskip = not a.contains("=")
\t\t\tcontinue
\t\tkept.append(a)
\tvar own := OS.get_executable_path()
\tvar next := own.get_base_dir().path_join(".ms2-update/new").path_join(own.get_file())
\tprint("update: this start goes to the new version")
\t# a virus scanner may have taken the program away; Linux gives a number for a program that is not there too
\tif not FileAccess.file_exists(next) or OS.create_process(next, kept) < 0:
\t\tprinterr("update: the new version in .ms2-update/new could not be started")
\t\tif not "--headless" in given():
\t\t\tOS.alert(LOST, "MS2Godot")
\tget_tree().quit()
""",
}


def stamp(time):
    """The commit time as the game has it: the two strings of an AssemblyMetadata attribute, each after its length (game/MS2Godot.csproj)."""
    return b"".join(bytes([len(s)]) + s for s in (b"Ms2CommitUnix", str(time).encode("ascii")))


def switch_pack():
    """The pack in the engine's own format (core/io/file_access_pack.h), version 2: every engine 4.x reads it."""
    entries, data = b"", b""
    for name, text in sorted(FILES.items()):
        body = text.encode("ascii")
        path = f"res://{name}".encode("ascii")
        path += b"\0" * (-len(path) % 4)
        entries += struct.pack("<I", len(path)) + path + struct.pack("<QQ", len(data), len(body)) + hashlib.md5(body).digest() + struct.pack("<I", 0)
        data += body + b"\0" * (-len(body) % 16)
    head = 20 + 4 + 8 + 64 + 4
    base = head + len(entries)
    base += -base % 16
    out = b"GDPC" + struct.pack("<IIII", 2, 4, 0, 0) + struct.pack("<IQ", 0, base) + b"\0" * 64 + struct.pack("<I", len(FILES)) + entries
    return out + b"\0" * (base - len(out)) + data


def list_text(tag, files, repository=None, time=None):
    """files: (path in the package, size, sha256, whether it is a program), without the list itself. time: that of the commit, in seconds: a
    client takes no package that is not newer than its own."""
    lines = [LIST_HEAD, f"tag {tag}\n"] + ([f"repository {repository}\n"] if repository else []) + ([f"time {time}\n"] if time else [])
    return "".join(lines + [f"file {sha} {size} {'x' if program else '-'} {path}\n" for path, size, sha, program in sorted(files)])


def read_list(text):
    """(tag, repository, {path: (size, sha256, program)}, time), or None for a text that is no list."""
    tag = repository = time = None
    files = {}
    for line in text.splitlines():
        part = line.split(" ", 4)
        if not line or line.startswith("#"):
            continue
        if len(part) == 2 and part[0] == "tag" and tag is None:
            tag = part[1]
        elif len(part) == 2 and part[0] == "repository" and repository is None:
            repository = part[1]
        elif len(part) == 2 and part[0] == "time" and time is None and part[1].isdigit() and int(part[1]) > 0:
            time = int(part[1])
        elif len(part) == 5 and part[0] == "file" and len(part[1]) == 64 and part[2].isdigit() and part[3] in ("x", "-") and part[4] not in files:
            files[part[4]] = (int(part[2]), part[1], part[3] == "x")
        else:
            return None
    return (tag, repository, files, time) if tag and files else None
