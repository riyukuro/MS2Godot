#!/usr/bin/env python3
"""The names of the client's releases, in this one place (ReleaseName.cs is the same for the game). tools/release/version.txt says the
number of the client in a tree and which form its release has:

    python3 tools/release/release_name.py number|tag|files|title|tools [<commit>]
    python3 tools/release/release_name.py clients < tags
    python3 tools/release/release_name.py check <commit> < releases
    python3 tools/release/release_name.py raise [<number>]
    python3 tools/release/release_name.py before-push

number, tag, files, title: of the client at that commit (HEAD): 0.826, version-0.826, what stands for it in the names of its files, and
"MS2Godot 0.826 (January 2, 2027)" with the day of the commit. A commit from before the numbers has the first 9 letters of its name.
tools: the names of the two files with the tool for server data, which are beside the client's in a release, for Linux and for Windows.
clients: the lines that are tags of the client, not of the engine.
check: may this commit be published? releases has a line "<tag> <commit>" for every client release that is out ("<tag>" alone when its
commit is not known). Exit code 1 when a release of another commit has the same number or a higher one, or was committed at the same
time or later: the games are offered only what was committed after their own client.
raise: sets the number in version.txt for the next push: one above what main on GitHub has, or the higher one that is given (1.0). A
number that is above it already stays, so it can run twice.
before-push: exit code 1 when HEAD has no higher number than main on GitHub: two builds would have the same one. What main has is what
origin/main says here, so "git fetch" comes first. The commit has to be a later one than main's too.
check and before-push also refuse a heading in docs/whats-new.txt above the number of the client: players who have read it would never be
shown the versions up to it.
"""
import os
import re
import subprocess
import sys
import time

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
FILE = "tools/release/version.txt"
NOTES = "docs/whats-new.txt"
MAIN = "refs/remotes/origin/main"
# no leading zeros: each number has one way to be written. It always has a dot, which the letters of a commit never have
NUMBER = re.compile(r"(?:0|[1-9][0-9]{0,8})(?:\.(?:0|[1-9][0-9]{0,8})){1,2}", re.ASCII)
BY_COMMIT = re.compile(r"client-([0-9a-f]{7,40})", re.ASCII)
BEFORE_NUMBER = ("version-", "v")
FORMS = ("version", "client")
NONE = "1.0.0"      # what a build without a number has for one
MONTHS = ("January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December")


class Wrong(Exception):
    pass


def is_number(text):
    return NUMBER.fullmatch(text) is not None


def key(number):
    """For comparing: 0.1000 is after 0.999, 1.0 after both."""
    parts = [int(p) for p in number.split(".")]
    return tuple(parts + [0] * (3 - len(parts)))


def number_of(tag):
    """The number a tag names, None for a tag without one."""
    return next((tag[len(w):] for w in BEFORE_NUMBER if tag.startswith(w) and is_number(tag[len(w):])), None)


def commit_of(tag):
    """The first letters of the commit a tag names, None for a tag without them."""
    m = BY_COMMIT.fullmatch(tag)
    return m[1] if m else None


def is_client(tag):
    return in_files(tag) is not None


def in_files(tag):
    """What stands for the release in the names of its files, None for a tag that is not the client's."""
    return commit_of(tag) or number_of(tag)


def tag_of_files(word):
    """The tag of a release whose files have this word in their names, None for another word."""
    tag = ("version-" if "." in word else "client-") + word
    return tag if is_client(tag) else None


def fits(tag, commit):
    """Not a tag that names another commit."""
    return is_client(tag) and commit.startswith(commit_of(tag) or "")


def archives(tag):
    """platform -> the name of its file. The APK is not in every release."""
    name = "MS2Godot-" + in_files(tag)
    return {"linux": f"{name}-linux-x86_64.tar.xz", "windows": f"{name}-windows-x86_64.zip", "android": f"{name}-android-arm64.apk"}


def tools(tag):
    """platform -> the name of the file with the tool for server data. Not in archives(): no game asks for it, no update brings it and
    the signed text does not name it. A release can be without one or both."""
    name = "server-data-" + in_files(tag)
    return {"linux": f"{name}-linux-x86_64.tar.xz", "windows": f"{name}-windows-x86_64.zip"}


def parse(text):
    """(number, form) of a version.txt."""
    rows = [line.split(" ") for line in text.splitlines() if line.strip() and not line.startswith("#")]
    if [r[0] for r in rows] != ["number", "tag"] or any(len(r) != 2 for r in rows):
        raise Wrong(f"{FILE} has two lines, \"number 0.826\" and \"tag version\"")
    number, form = rows[0][1], rows[1][1]
    if not is_number(number) or number == NONE:
        raise Wrong(f"{FILE}: {number} is no number of a client")
    if form not in FORMS:
        raise Wrong(f"{FILE}: the tag is one of {', '.join(FORMS)}, not {form}")
    return number, form


def git(repo, *command):
    return subprocess.run(["git", "-C", repo, *command], capture_output=True, text=True, encoding="utf-8")


def at(commit, repo=REPO):
    """(number, form) of the client at a commit; None for a commit from before the numbers."""
    r = git(repo, "show", f"{commit}:{FILE}")
    if r.returncode == 0:
        return parse(r.stdout)
    if git(repo, "cat-file", "-e", commit + "^{commit}").returncode:
        raise Wrong(f"{commit} is no commit here")
    return None


def full(commit, repo=REPO):
    r = git(repo, "rev-parse", "--verify", "-q", commit + "^{commit}")
    if r.returncode:
        raise Wrong(f"{commit} is no commit here")
    return r.stdout.strip()


def tag_at(commit, repo=REPO):
    """The tag of a release of this commit."""
    commit = full(commit, repo)
    version = at(commit, repo)
    return "version-" + version[0] if version and version[1] == "version" else "client-" + commit[:9]


def number_at(commit, repo=REPO):
    """What the player reads: the number, or the short commit from before the numbers."""
    commit = full(commit, repo)
    version = at(commit, repo)
    return version[0] if version else commit[:9]


def title(commit, repo=REPO):
    year, month, day = (int(x) for x in git(repo, "show", "-s", "--format=%cs", full(commit, repo)).stdout.split("-"))
    return f"MS2Godot {number_at(commit, repo)} ({MONTHS[month - 1]} {day}, {year})"


def check_notes(commit, number, repo=REPO):
    """Raises Wrong when the players' notes at a commit name a version that is after its own."""
    for heading in re.findall(r"(?m)^\[(.*)\]\r?$", git(repo, "show", f"{commit}:{NOTES}").stdout):
        if is_number(heading) and key(heading) > key(number):
            raise Wrong(f"{NOTES} has the heading [{heading}], and this client is {number}")


def committed(commit, repo=REPO):
    """When it was, in seconds. The games go by it (UpdateCheck.cs), so a commit made with a wrong clock can block the way."""
    return int(git(repo, "show", "-s", "--format=%ct", full(commit, repo)).stdout)


def check_time(commit, before, repo=REPO):
    """Raises Wrong when a commit has no later time than those before it (what they are called -> commit), or one that is still to come."""
    own = committed(commit, repo)
    if own > time.time() + 600:
        raise Wrong(f"The time of {commit} is still to come: games with it would be offered no release until then. Set the clock and commit again")
    for name, other in before.items():
        if own <= committed(other, repo):
            raise Wrong(f"{name} was committed at the same time as {commit} or later, so its games would not be offered this one: make a new commit")


def check(commit, releases, repo=REPO):
    """Raises Wrong when a release that is out has the number of this commit's client or a higher one, or no earlier time."""
    commit = full(commit, repo)
    own = at(commit, repo)
    if own is None:
        raise Wrong(f"{commit} has no {FILE}")
    check_notes(commit, own[0], repo)
    check_time(commit, {}, repo)
    for line in releases:
        tag, _, made = line.strip().partition(" ")
        if made == commit or not is_client(tag):
            continue
        number = number_of(tag)
        if number is None and made:
            version = at(made, repo)
            number = version and version[0]
        if number and key(own[0]) <= key(number):
            raise Wrong(f"{tag} is out as {number}, and this client is {own[0]}: raise the number (python3 tools/release/release_name.py raise)")
        if made:
            check_time(commit, {tag: made}, repo)


def on_main(repo):
    """The number main on GitHub has, None when it has none yet."""
    version = at(full(MAIN, repo), repo)
    return version[0] if version else None


def raised(wanted=None, repo=REPO):
    """Writes the number for the next push and returns it."""
    path = os.path.join(repo, *FILE.split("/"))
    with open(path, encoding="utf-8", newline="") as f:
        text = f.read()
    own, _ = parse(text)
    main = on_main(repo)
    if wanted is None:
        if main is None or key(own) > key(main):
            return own
        first, last = main.rsplit(".", 1)
        wanted = f"{first}.{int(last) + 1}"
    if not is_number(wanted) or wanted == NONE:
        raise Wrong(f"{wanted} is no number of a client")
    if main is not None and key(wanted) <= key(main):
        raise Wrong(f"{wanted} is not above {main}, which main has")
    with open(path, "w", encoding="utf-8", newline="") as f:
        f.write(re.sub(r"(?m)^number \S+", "number " + wanted, text, count=1))
    return wanted


def before_push(repo=REPO):
    own, main = at("HEAD", repo), on_main(repo)
    if own is None:
        raise Wrong(f"HEAD has no {FILE}")
    if main is not None and key(own[0]) <= key(main) and full("HEAD", repo) != full(MAIN, repo):
        raise Wrong(f"HEAD is {own[0]} and main has {main} already: python3 tools/release/release_name.py raise, and commit {FILE}")
    check_notes("HEAD", own[0], repo)
    if full("HEAD", repo) != full(MAIN, repo):
        check_time("HEAD", {"main": MAIN}, repo)
    return own[0]


def main(argv):
    names = {"number": number_at, "tag": tag_at, "files": lambda c: in_files(tag_at(c)), "title": title,
             "tools": lambda c: "\n".join(tools(tag_at(c)).values())}
    try:
        if len(argv) in (1, 2) and argv[0] in names:
            print(names[argv[0]](argv[1] if len(argv) == 2 else "HEAD"))
        elif argv == ["clients"]:
            sys.stdout.writelines(line for line in sys.stdin if is_client(line.rstrip("\n")))
        elif len(argv) == 2 and argv[0] == "check":
            check(argv[1], sys.stdin)
        elif len(argv) in (1, 2) and argv[0] == "raise":
            print(raised(*argv[1:]))
        elif argv == ["before-push"]:
            print(before_push())
        else:
            print(__doc__, file=sys.stderr)
            return 2
    except Wrong as e:
        print(f"release_name: {e}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
