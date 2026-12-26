#!/usr/bin/env python3
"""Writes down which of our own texts each language has: translations/kept.tsv, a line per key with the languages after a tab.

The tests let a missing translation pass, but not one that was there before; this file is what they compare with. Run it after new
translations are merged and before a release. It only adds texts and drops keys the English file no longer has; a text that is
gone is told and stays in the file. To give a text up on purpose, take the language out of its line by hand."""
import pathlib
import sys
import xml.etree.ElementTree as ET

folder = pathlib.Path(__file__).resolve().parents[2] / "translations"
record = folder / "kept.tsv"


def texts(path):
    try:
        root = ET.parse(path).getroot()
    except ET.ParseError as fault:
        sys.exit(f"{path.name} cannot be read: {fault}. Nothing is written.")
    return [d.get("name") for d in root.iter("data") if (d.findtext("value") or "").strip()]


english = texts(folder / "en.resx")
before = {}
if record.exists():
    for line in record.read_text(encoding="utf-8").splitlines():
        key, languages = line.split("\t")
        before[key] = set(languages.split())
now = {key: set() for key in english}
for path in sorted(folder.glob("*.resx")):
    if path.stem != "en":
        for key in texts(path):
            if key in now:
                now[key].add(path.stem)
gone = [(language, key) for key in english for language in sorted(before.get(key, set()) - now[key])]
rows = [(key, sorted(now[key] | before.get(key, set()))) for key in english]
record.write_text("".join(f"{key}\t{' '.join(languages)}\n" for key, languages in rows if languages), encoding="utf-8", newline="\n")
added = sum(len(set(languages) - before.get(key, set())) for key, languages in rows)
print(f"{added} texts added, {len(before.keys() - set(english))} keys dropped")
for language, key in gone:
    print(f"{language}: {key} had a text before and has none now")
sys.exit(1 if gone else 0)
