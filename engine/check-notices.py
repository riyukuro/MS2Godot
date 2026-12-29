#!/usr/bin/env python3
"""Checks that every copyright line our engine adds to Godot's own source stands in the notices of a release.

    python3 -I engine/check-notices.py <engine source> <start commit> [<notices file>]

Compares the source's current commit with <start commit>, the one of Godot's release (engine/source.txt). Exit code 1 names each
line that tools/release/THIRD-PARTY-NOTICES.txt does not have. engine/build.sh runs it before it builds."""
import os
import re
import subprocess
import sys

NOTICES = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "tools", "release", "THIRD-PARTY-NOTICES.txt")
LINE = re.compile(r"\+.*?(Copyright \([cC]\) [0-9].*?)(?: All rights reserved.*|\s*\*/\s*|\s*)$")


def added(source, start):
    """The copyright lines the source has and Godot's release has not, each once."""
    diff = subprocess.run(["git", "-C", source, "diff", "--no-color", "--no-ext-diff", "--no-renames", start, "HEAD"],
                          stdout=subprocess.PIPE, check=True).stdout.decode("utf-8", "replace")
    return sorted({m[1] for m in map(LINE.match, diff.split("\n")) if m})


def missing(lines, notices):
    with open(notices, encoding="utf-8") as f:
        text = " ".join(f.read().split())
    return [line for line in lines if line not in text]


def main(argv):
    if len(argv) not in (3, 4):
        print(__doc__, file=sys.stderr)
        return 2
    lines = added(argv[1], argv[2])
    bad = missing(lines, argv[3] if len(argv) == 4 else NOTICES)
    for line in bad:
        print(f"check-notices.py: not in THIRD-PARTY-NOTICES.txt: {line}", file=sys.stderr)
    if not bad:
        print(f"check-notices.py: {len(lines)} added copyright lines, all in the notices")
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
