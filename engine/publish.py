#!/usr/bin/env python3
"""Makes the engine release on the page of our fork of Godot from a finished run of .github/workflows/engine.yml.

    python3 -I engine/publish.py <run id> <folder>             builds a draft and looks at it again; nobody else sees it
    python3 -I engine/publish.py <run id> <folder> --public    looks at it once more and makes it public

Run it on a computer where `gh` is logged in with the right to write to the fork; the workflow has none. <folder> is new at the
first call and gets the run's files; the second call uses them again. Nothing is built here. It stops, and changes nothing more, when

- the run is not a finished, successful build of main, or its files and SHA256SUMS.txt do not agree,
- the fork's tag in that commit's engine/source.txt does not lead to the commit the engine was built from,
- a release with that tag is public already (--public then only looks at it again), or a file GitHub gives back is not the file that was sent.

A draft that an earlier call left half done is filled up again. The last lines printed after --public are those for engine/release.txt.
"""
import glob
import hashlib
import json
import os
import re
import subprocess
import sys
import tempfile

GAME = "riyukuro/MS2Godot"
FORK = "riyukuro/godot-ms2"
PREFIX = "godot-4.8-stable-ms2-"
ENGINES = {"linux": PREFIX + "linux-x86_64.tar.xz", "windows": PREFIX + "windows-x86_64.zip", "android": PREFIX + "android-arm64.tar.xz"}
SYMBOLS = [PREFIX + f"symbols-{p}.tar.xz" for p in ("linux-x86_64", "windows-x86_64", "android-arm64")]
SUMS = "SHA256SUMS.txt"
NOTES = """Our Godot 4.8-stable (mono), built from [{commit:.10}](https://github.com/{fork}/tree/{commit}) by engine/build.sh of
[MS2Godot](https://github.com/{game}/tree/{sha}) in [this run](https://github.com/{game}/actions/runs/{run}). What it changes:
[docs/engine-changes.md](https://github.com/{game}/blob/{sha}/docs/engine-changes.md). It runs the game with the separate render thread;
see [docs/render-thread.md](https://github.com/{game}/blob/{sha}/docs/render-thread.md).

The Linux and Windows archives each hold the .NET editor (with its GodotSharp folder) and the release export template.
The Android archive holds only the release export template (android_release.apk, 64-bit ARM): the Linux editor makes
the APK of the game with it; see [docs/android.md](https://github.com/{game}/blob/{sha}/docs/android.md). It is not an app to install.
Check the downloads against SHA256SUMS.txt. The three symbols archives are not needed to run anything: they turn
the addresses of a crash report into function names (engine/crash-names.py).
"""


def stop(why):
    sys.exit(f"publish.py: {why}")


def run(*command):
    r = subprocess.run(command, stdout=subprocess.PIPE, text=True, encoding="utf-8")
    if r.returncode:
        stop(f"`{' '.join(command[:4])} ...` failed ({r.returncode})")
    return r.stdout


def sha256(path):
    with open(path, "rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()


def built(run_id, folder):
    """{name: path} of the run's files, fetched when the folder is new, each checked against the run's own sums."""
    if not os.path.isdir(folder):
        part = folder + ".part"
        if os.path.exists(part):
            stop(f"{part} is what a broken off download left: look at it, remove it and start again")
        run("gh", "run", "download", run_id, "--repo", GAME, "--dir", part, "--pattern", PREFIX + "*", "--pattern", "engine-sums")
        os.rename(part, folder)
    files = {os.path.basename(p): p for p in glob.glob(os.path.join(glob.escape(folder), "*", "*"))}
    want = {*ENGINES.values(), *SYMBOLS, SUMS}
    if set(files) != want:
        stop(f"{folder} has not the files of a run: {', '.join(sorted(set(files) ^ want))}")
    with open(files[SUMS], encoding="utf-8") as f:
        sums = dict(reversed(line.split()) for line in f)
    if set(sums) != want - {SUMS}:
        stop(f"{SUMS} names other files: {', '.join(sorted(set(sums) ^ (want - {SUMS})))}")
    for name, value in sums.items():
        if sha256(files[name]) != value:
            stop(f"{name} does not match {SUMS}")
    return files, sums


def same(tag, files, folder):
    """What GitHub gives back of the release is what was sent, and nothing else is there."""
    there = {a["name"] for a in json.loads(run("gh", "release", "view", tag, "--repo", FORK, "--json", "assets"))["assets"]}
    if there != set(files):
        stop(f"the release has other files: {', '.join(sorted(there ^ set(files)))}")
    with tempfile.TemporaryDirectory(prefix="back-", dir=folder) as back:
        run("gh", "release", "download", tag, "--repo", FORK, "--dir", back)
        for name, path in files.items():
            if sha256(os.path.join(back, name)) != sha256(path):
                stop(f"GitHub gives back another {name}")


def ready(tag, commit, public):
    """Whether there is a draft of the tag (None: no release, False: it is public); stops when the tag or the releases are not as they must be."""
    leads = run("gh", "api", f"repos/{FORK}/commits/tags/{tag}", "--jq", ".sha").strip()
    if leads != commit:
        stop(f"{tag} of {FORK} leads to {leads}, the engine was built from {commit}")
    releases = json.loads(run("gh", "release", "list", "--repo", FORK, "--limit", "1000", "--json", "tagName,isDraft"))
    drafts = [r["isDraft"] for r in releases if r["tagName"] == tag]
    if len(drafts) > 1:
        stop(f"{FORK} has {len(drafts)} releases of {tag}: remove the wrong ones first")
    if drafts == [False] and not public:
        stop(f"{tag} is public already")
    if not drafts and public:
        stop(f"{FORK} has no draft of {tag}: call it without --public first")
    return drafts[0] if drafts else None


def main(argv):
    public = argv[2:] == ["--public"]
    if len(argv) != 2 + public or not argv[0].isdigit():
        print(__doc__, file=sys.stderr)
        return 2
    run_id, folder = argv[0], os.path.abspath(argv[1])
    about = json.loads(run("gh", "run", "view", run_id, "--repo", GAME, "--json", "workflowName,status,conclusion,event,headBranch,headSha"))
    for key, value in {"workflowName": "Engine", "status": "completed", "conclusion": "success", "headBranch": "main"}.items():
        if about[key] != value:
            stop(f"run {run_id} is no finished build of main: its {key} is {about[key] or 'empty'}, not {value}")
    if about["event"] not in ("push", "workflow_dispatch"):    # a pull request's branch can be called main too, with a workflow of its own
        stop(f"run {run_id} is no build of main: its event is {about['event']}")
    sha = about["headSha"]
    text = run("gh", "api", "-H", "Accept: application/vnd.github.raw", f"repos/{GAME}/contents/engine/source.txt?ref={sha}")
    source = dict(line.split() for line in text.splitlines() if line.strip() and not line.startswith("#"))
    tag, commit = source["tag"], source["commit"]
    if source["repository"] != f"https://github.com/{FORK}.git" or not re.fullmatch(r"4\.8-stable-ms[0-9]+", tag):
        stop(f"engine/source.txt of {sha} names {source['repository']} {tag}")
    ready(tag, commit, public)

    os.makedirs(folder, exist_ok=True)
    files, sums = built(run_id, os.path.join(folder, f"run-{run_id}"))
    print(f"run {run_id}: {len(sums)} archives match {SUMS}; {tag} is {commit}")
    if not public:
        notes = os.path.join(folder, "notes.md")
        with open(notes, "w", encoding="utf-8") as f:
            f.write(NOTES.format(commit=commit, fork=FORK, game=GAME, sha=sha, run=run_id))
        title = f"Godot 4.8-stable engine for MS2Godot ({tag})"
        if ready(tag, commit, public):    # asked again: the download took minutes
            run("gh", "release", "upload", tag, "--repo", FORK, "--clobber", *files.values())
            run("gh", "release", "edit", tag, "--repo", FORK, "--draft", "--title", title, "--notes-file", notes)
        else:
            run("gh", "release", "create", tag, "--repo", FORK, "--verify-tag", "--draft", "--title", title, "--notes-file", notes, *files.values())
    same(tag, files, folder)
    print(f"release {tag}: {len(files)} files, each the same when it is downloaded again")
    if not public:
        print(f"next: python3 -I engine/publish.py {run_id} {argv[1]} --public")
        return 0
    if ready(tag, commit, public):    # asked again: comparing took minutes
        run("gh", "release", "edit", tag, "--repo", FORK, "--draft=false", "--latest", "--verify-tag")
    page = f"https://github.com/{FORK}"
    seen = run("curl", "-fsSL", "--retry", "5", "--retry-all-errors", f"{page}/releases/download/{tag}/{SUMS}")
    with open(files[SUMS], encoding="utf-8") as f:
        if seen != f.read():
            stop(f"{tag} is public, but its {SUMS} reads differently without a login: look at {page}/releases/tag/{tag}")
    print(f"public: {page}/releases/tag/{tag}\nfor engine/release.txt:\nrepository {page}\ntag {tag}")
    for platform, name in ENGINES.items():
        print(platform, name, sums[name])
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
