#!/usr/bin/env python3
"""Tests of engine/publish.py with a stand-in for gh and curl that keeps the release in a folder: python3 -I engine/test_publish.py"""
import hashlib
import json
import os
import shutil
import subprocess
import tempfile
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
SHA, COMMIT, TAG = "a" * 40, "b" * 40, "4.8-stable-ms20"
FILES = [f"godot-4.8-stable-ms2-{n}" for n in ("linux-x86_64.tar.xz", "windows-x86_64.zip", "android-arm64.tar.xz", "symbols-linux-x86_64.tar.xz",
                                              "symbols-windows-x86_64.tar.xz", "symbols-android-arm64.tar.xz")]
# state.json: what GitHub knows; run/: the run's artifacts; release/: the release's files. Every call that changes something is logged
GH = '''#!/usr/bin/env python3
import json, os, shutil, sys
root, a = os.environ["FAKE"], sys.argv[1:]
with open(f"{root}/state.json") as f: s = json.load(f)
def files(): return sorted(os.listdir(f"{root}/release"))
def log(): open(f"{root}/calls", "a").write(" ".join(os.path.basename(x) if "/" in x and x[0] == "/" else x for x in a) + "\\n")
def after(name): return a[a.index(name) + 1]
def cut(at):    # the network goes here, once
    if s["cut"] != at: return False
    with open(f"{root}/state.json", "w") as f: json.dump({**s, "cut": ""}, f)
    return True
if os.path.basename(sys.argv[0]) == "curl":
    assert not s["draft"]
    if cut("look"): sys.exit(6)
    print(s["seen"] or open(f"{root}/release/" + a[-1].split("/")[-1]).read(), end="")
elif a[:2] == ["run", "view"]: print(json.dumps(s["run"]))
elif a[:2] == ["run", "download"]:
    log()
    if cut("fetch"): os.makedirs(after("--dir")); sys.exit(1)
    shutil.copytree(f"{root}/run", after("--dir"))
elif a[0] == "api" and a[-1].startswith("repos/riyukuro/MS2Godot/contents/engine/source.txt?ref=" + s["run"]["headSha"]): print(s["source"])
elif a[0] == "api" and a[1] == "repos/riyukuro/godot-ms2/commits/tags/4.8-stable-ms20": print(s["leads"])
else:
    assert a[0] == "release" and after("--repo") == "riyukuro/godot-ms2", a
    if a[1] == "list":
        print(json.dumps([{"tagName": "4.8-stable-ms19", "isDraft": False}] + [{"tagName": "4.8-stable-ms20", "isDraft": s["draft"]}] * (0 if s["draft"] is None else s["times"])))
        with open(f"{root}/state.json", "w") as f: json.dump({**s, **s["then"]}, f)    # what somebody else does after the first look
    elif a[1] == "view": print(json.dumps({"assets": [{"name": n} for n in files()]}))
    elif a[1] == "download":
        for n in files(): shutil.copy(f"{root}/release/{n}", after("--dir"))
    else:
        log()
        sent = [p for p in a if p.startswith("/") and not p.endswith("notes.md")]
        if cut(a[1]):
            for p in sent[:2]: shutil.copy(p, f"{root}/release")
            with open(f"{root}/state.json", "w") as f: json.dump({**s, "draft": True, "cut": ""}, f)
            sys.exit(1)
        for p in sent: shutil.copy(p, f"{root}/release")
        if "--notes-file" in a: shutil.copy(after("--notes-file"), f"{root}/notes.md")
        if "--draft" in a: s["draft"] = True
        if "--draft=false" in a: s["draft"] = False
        if s["spoil"]: open(f"{root}/release/{s['spoil']}", "a").write("x")
        with open(f"{root}/state.json", "w") as f: json.dump(s, f)
'''


class PublishTest(unittest.TestCase):
    def setUp(self):
        t = tempfile.TemporaryDirectory(prefix="engine-")
        self.addCleanup(t.cleanup)
        self.root, self.out = os.path.join(t.name, "github"), os.path.join(t.name, "a folder")
        for d in ("run", "release", "bin"):
            os.makedirs(os.path.join(self.root, d))
        for n in ("gh", "curl"):
            self.write(f"bin/{n}", GH)
            os.chmod(os.path.join(self.root, "bin", n), 0o755)
        for n in FILES:
            self.write(f"run/{n.replace('symbols-', '').split('.tar')[0].split('.zip')[0]}/{n}", "bytes of " + n)
        self.write("run/engine-sums/SHA256SUMS.txt", "".join(f"{self.sum(n)}  {n}\n" for n in FILES))
        self.write("calls", "")
        self.state(run={"workflowName": "Engine", "status": "completed", "conclusion": "success", "headBranch": "main", "headSha": SHA,
                        "event": "push"}, leads=COMMIT,
                   source=f"# x\nrepository https://github.com/riyukuro/godot-ms2.git\ntag {TAG}\ncommit {COMMIT}\nstart {'c' * 40}\n", draft=None, times=1, then={}, spoil="", seen="", cut="")

    @staticmethod
    def sum(name):
        return hashlib.sha256(("bytes of " + name).encode()).hexdigest()

    def write(self, path, text):
        path = os.path.join(self.root, path)
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "w", encoding="utf-8") as f:
            f.write(text)

    def read(self, path):
        with open(os.path.join(self.root, path), encoding="utf-8") as f:
            return f.read()

    def state(self, **new):
        path = os.path.join(self.root, "state.json")
        have = json.loads(self.read(path)) if os.path.exists(path) else {}
        self.write(path, json.dumps({**have, **new}))

    def publish(self, *more):
        r = subprocess.run(["python3", "-I", os.path.join(HERE, "publish.py"), "77", self.out, *more], capture_output=True, text=True,
                           env={"PATH": os.path.join(self.root, "bin") + os.pathsep + os.environ["PATH"], "FAKE": self.root})
        return r.returncode, r.stdout + r.stderr

    def calls(self):
        return [c.split(" --")[0] for c in self.read("calls").splitlines()]

    def refused(self, why, *more, calls=()):
        rc, out = self.publish(*more)
        self.assertEqual(1, rc, out)
        self.assertIn(why, out)
        self.assertEqual([*calls], self.calls())
        self.assertNotIn("for engine/release.txt", out)

    def test_a_draft_then_the_release(self):
        rc, out = self.publish()
        self.assertEqual(0, rc, out)
        self.assertEqual(["run download 77", f"release create {TAG}"], self.calls())
        self.assertIn("--verify-tag --draft --title", self.read("calls"))
        self.assertNotIn("for engine/release.txt", out)    # nothing can be fetched yet
        self.assertEqual(sorted([*FILES, "SHA256SUMS.txt"]), sorted(os.listdir(os.path.join(self.root, "release"))))
        for part in (f"godot-ms2/tree/{COMMIT}", f"MS2Godot/blob/{SHA}/docs/engine-changes.md", "MS2Godot/actions/runs/77"):
            self.assertIn(part, self.read("notes.md"))
        rc, out = self.publish("--public")
        self.assertEqual(0, rc, out)
        self.assertEqual(["run download 77", f"release create {TAG}", f"release edit {TAG}"], self.calls())
        self.assertIs(False, json.loads(self.read("state.json"))["draft"])
        pin = out.split("for engine/release.txt:\n")[1]
        self.assertEqual(f"repository https://github.com/riyukuro/godot-ms2\ntag {TAG}\n" + "".join(
            f"{p} {n} {self.sum(n)}\n" for p, n in zip(("linux", "windows", "android"), FILES)), pin)
        # a second time it is only looked at, and a new draft of it is refused
        self.assertEqual((0, pin), (lambda rc, out: (rc, out.split("release.txt:\n")[1]))(*self.publish("--public")))
        self.refused("is public already", calls=["run download 77", f"release create {TAG}", f"release edit {TAG}"])

    def test_a_run_that_is_no_finished_build_of_main(self):
        run = json.loads(self.read("state.json"))["run"]
        for key, value in {"workflowName": "Client", "status": "in_progress", "conclusion": "failure", "headBranch": "other"}.items():
            self.state(run={**run, key: value})
            self.refused(f"its {key} is {value}")
        # somebody's pull request can come from a branch called main and bring a workflow of this name with it
        self.state(run={**run, "event": "pull_request"})
        self.refused("its event is pull_request")

    def test_a_tag_that_leads_elsewhere(self):
        self.state(leads="d" * 40)
        self.refused("leads to " + "d" * 40)

    def test_what_changes_while_the_files_are_fetched_and_compared(self):
        self.state(draft=True, then={"draft": False})
        self.refused("is public already", calls=["run download 77"])    # and is not taken back
        self.state(draft=None, then={})
        self.write("calls", "")
        self.assertEqual(0, self.publish()[0])
        self.state(then={"leads": "d" * 40})
        self.refused("leads to " + "d" * 40, "--public", calls=[f"release create {TAG}"])

    def test_two_drafts_of_one_tag(self):
        self.state(draft=True, times=2)
        for more in ((), ("--public",)):
            self.refused("has 2 releases of", *more)

    def test_a_source_that_is_not_the_forks(self):
        source = json.loads(self.read("state.json"))["source"]
        for old, new in (("riyukuro/godot-ms2.git", "someone/godot.git"), (f"tag {TAG}", "tag 4.8-stable")):
            self.state(source=source.replace(old, new))
            self.refused("engine/source.txt of")

    def test_files_that_do_not_agree_with_the_sums(self):
        self.write(f"run/godot-4.8-stable-ms2-windows-x86_64/{FILES[1]}", "other bytes")
        self.refused(f"{FILES[1]} does not match", calls=["run download 77"])

    def test_a_missing_or_an_unknown_file(self):
        for change in (lambda: self.write("run/engine-sums/more.txt", "x"), lambda: shutil.rmtree(os.path.join(self.root, "run", "engine-sums"))):
            change()
            self.refused("has not the files of a run", calls=["run download 77"])
            shutil.rmtree(self.out)
            self.write("calls", "")

    def test_a_file_that_comes_back_changed_is_never_public(self):
        self.state(spoil=FILES[0])
        made = ["run download 77", f"release create {TAG}"]
        self.refused(f"GitHub gives back another {FILES[0]}", calls=made)
        self.refused(f"GitHub gives back another {FILES[0]}", "--public", calls=made)

    def test_a_half_done_draft_is_filled_up(self):
        self.state(draft=True)
        self.write(f"release/{FILES[0]}", "half")
        rc, out = self.publish()
        self.assertEqual(0, rc, out)
        self.assertIn("--draft --title Godot", self.read("calls"))
        self.assertEqual(["run download 77", f"release upload {TAG}", f"release edit {TAG}"], self.calls())
        self.write("release/old.txt", "x")    # a file this run has not
        self.refused("the release has other files: old.txt", "--public", calls=self.calls())

    def test_the_network_goes_and_comes_back(self):
        self.state(cut="fetch")
        self.refused("`gh run download 77 ...` failed", calls=["run download 77"])
        part = os.path.join(self.out, "run-77.part")
        self.refused("is what a broken off download left", calls=["run download 77"])
        os.rmdir(part)
        self.write("calls", "")
        self.state(cut="create")
        made = ["run download 77", f"release create {TAG}"]
        self.refused("`gh release create", calls=made)
        self.refused("the release has other files", "--public", calls=made)    # two of seven files are there
        self.state(cut="upload")
        made.append(f"release upload {TAG}")
        self.refused("`gh release upload", calls=made)
        self.refused("the release has other files", "--public", calls=made)
        self.assertEqual(0, self.publish()[0])
        # public, but the last look got no answer: the next call gives the lines for the pin and changes nothing
        made += [f"release upload {TAG}", f"release edit {TAG}", f"release edit {TAG}"]
        self.state(cut="look")
        self.refused("`curl", "--public", calls=made)
        rc, out = self.publish("--public")
        self.assertEqual(0, rc, out)
        self.assertIn("for engine/release.txt", out)
        self.assertEqual(made, self.calls())

    def test_public_needs_a_draft(self):
        self.refused("has no draft", "--public")

    def test_what_the_page_gives_without_a_login_is_read(self):
        self.assertEqual(0, self.publish()[0])
        self.state(seen="a page\n")
        self.refused("reads differently without a login", "--public", calls=["run download 77", f"release create {TAG}", f"release edit {TAG}"])


if __name__ == "__main__":
    unittest.main()
