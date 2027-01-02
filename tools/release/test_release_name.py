#!/usr/bin/env python3
"""Tests of release_name.py: the names of the client's releases and their numbers. Run: python3 tools/release/test_release_name.py"""
import os
import re
import subprocess
import sys
import tempfile
import unittest
import unittest.mock

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
sys.dont_write_bytecode = True
sys.path.insert(0, HERE)
import release_name as rn  # noqa: E402


def read(*path):
    with open(os.path.join(*path), encoding="utf-8") as f:
        return f.read()


class NamesTest(unittest.TestCase):
    def test_numbers_are_compared_as_numbers(self):
        rising = ["0.9", "0.826", "0.827", "0.999", "0.1000", "0.1000.1", "1.0", "1.0.1", "1.2", "1.10", "2.0"]
        self.assertEqual(rising, sorted(reversed(rising), key=rn.key))
        self.assertEqual(rn.key("1.0"), rn.key("1.0.0"))

    def test_a_number_has_one_way_to_be_written(self):
        for text in ("826", "0.0826", "00.826", ".826", "0.", "0.826.", "0.8.2.6", "0.826-rc1", "+0.826", "0.826\n", " 0.826", "0.1234567890", "0.\u0668", ""):
            self.assertFalse(rn.is_number(text), text)

    def test_the_tags(self):
        for tag, number, commit, word in (("version-0.826", "0.826", None, "0.826"), ("v1.0", "1.0", None, "1.0"),
                                          ("client-7a8a77729", None, "7a8a77729", "7a8a77729")):
            self.assertEqual((number, commit, word), (rn.number_of(tag), rn.commit_of(tag), rn.in_files(tag)))
            self.assertTrue(rn.is_client(tag))
        for tag in ("engine-4.8-stable-ms19", "satori-1", "client-123", "client-7A8A77729", "client-0.826", "version-7a8a77729", "0.826", "version-0.826\n", "", "version-"):
            self.assertFalse(rn.is_client(tag), tag)

    def test_the_tag_from_the_name_of_a_file(self):
        for tag in ("version-0.826", "client-7a8a77729"):
            for name in rn.archives(tag).values():
                self.assertEqual(tag, rn.tag_of_files(name.split("-")[1]))
        self.assertIsNone(rn.tag_of_files("trial"))

    def test_the_tool_for_server_data_is_no_file_of_the_client(self):
        self.assertEqual({"linux": "server-data-0.826-linux-x86_64.tar.xz", "windows": "server-data-0.826-windows-x86_64.zip"}, rn.tools("version-0.826"))
        self.assertEqual({"linux": "server-data-7a8a77729-linux-x86_64.tar.xz", "windows": "server-data-7a8a77729-windows-x86_64.zip"}, rn.tools("client-7a8a77729"))
        for tag in ("version-0.826", "client-7a8a77729"):
            self.assertFalse({*rn.tools(tag).values()} & {*rn.archives(tag).values()})
        told = subprocess.run([sys.executable, "-IB", os.path.join(HERE, "release_name.py"), "tools"], capture_output=True, text=True, check=True).stdout
        self.assertEqual([*rn.tools(rn.tag_at("HEAD")).values()], told.splitlines())

    def test_a_tag_that_names_another_commit_does_not_fit(self):
        commit = "7a8a77729" + "0" * 31
        self.assertTrue(rn.fits("client-7a8a77729", commit))
        self.assertTrue(rn.fits("version-0.826", commit))
        self.assertFalse(rn.fits("client-7a8a7772a", commit))
        self.assertFalse(rn.fits("engine-4.8-stable-ms19", commit))

    def test_the_game_reads_the_same_names(self):
        """ReleaseName.cs, and MS2Godot.csproj, which puts the number into the game."""
        code = read(REPO, "src", "Ms2.Formats", "Update", "ReleaseName.cs")
        self.assertIn(rf'@"\A{rn.NUMBER.pattern}\z"', code)
        self.assertIn(r'@"\Aclient-([0-9a-fA-F]{7,40})\z"', code)      # the capitals are only the game's: no release has them
        self.assertIn("BeforeNumber = [" + ", ".join(f'"{w}"' for w in rn.BEFORE_NUMBER) + "]", code)
        self.assertIn(f'None = "{rn.NONE}"', code)
        project = read(REPO, "game", "MS2Godot.csproj")
        pattern = re.search(r"tools/release/version\.txt'\)\), '([^']+)'\)", project)[1].replace("&lt;", "<")
        text = read(REPO, "tools", "release", "version.txt")
        self.assertEqual(rn.parse(text)[0], re.search(pattern, text)[0])

    def test_the_version_file(self):
        self.assertEqual(("0.826", "client"), rn.parse("# c\nnumber 0.826\n\n# d\ntag client\n"))
        for bad in ("", "number 0.826\n", "tag client\nnumber 0.826\n", "number 0.826\ntag semver\n", "number 0.826 x\ntag client\n",
                    "number v0.826\ntag client\n", "number 1.0.0\ntag client\n", "number 0.826\nnumber 0.827\ntag client\n"):
            with self.assertRaises(rn.Wrong, msg=bad):
                rn.parse(bad)


class CommitsTest(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory(prefix="release-name-")
        self.addCleanup(tmp.cleanup)
        self.repo = tmp.name
        os.makedirs(os.path.join(self.repo, "tools", "release"))
        self.file = os.path.join(self.repo, "tools", "release", "version.txt")
        self.git("init", "-q")
        self.clock = 1798900000     # January 2, 2027: a minute later with each commit
        now = unittest.mock.patch.object(rn.time, "time", lambda: self.clock)
        now.start()
        self.addCleanup(now.stop)
        self.before = self.commit()

    def git(self, *a, **env):
        return subprocess.run(["git", "-C", self.repo, "-c", "user.name=t", "-c", "user.email=t@localhost", "-c", "commit.gpgsign=false", *a],
                              check=True, capture_output=True, text=True, env={**os.environ, **env}).stdout.strip()

    def commit(self, number=None, form="version"):
        if number:
            self.write(number, form)
        self.clock += 60
        self.git("add", "-A")
        self.git("commit", "-q", "--allow-empty", "-m", number or "c", GIT_COMMITTER_DATE=f"{self.clock} -0600")
        return self.git("rev-parse", "HEAD")

    def write(self, number, form="version"):
        with open(self.file, "w", encoding="utf-8") as f:
            f.write(f"# number 0.1 is no number\nnumber {number}\n# c\ntag {form}\n")

    def pushed(self, commit="HEAD"):
        self.git("update-ref", rn.MAIN, commit)

    def test_what_a_release_of_a_commit_is_called(self):
        bridge, later = self.commit("0.826", "client"), self.commit("0.827")
        self.write("0.900")     # not committed: it says nothing
        for commit, tag, title in ((self.before, "client-" + self.before[:9], f"MS2Godot {self.before[:9]} (January 2, 2027)"),
                                   (bridge, "client-" + bridge[:9], "MS2Godot 0.826 (January 2, 2027)"),
                                   (later, "version-0.827", "MS2Godot 0.827 (January 2, 2027)")):
            self.assertEqual((tag, title), (rn.tag_at(commit, self.repo), rn.title(commit, self.repo)))
        with self.assertRaises(rn.Wrong):
            rn.tag_at("0" * 40, self.repo)

    def test_a_number_that_is_out_is_not_given_twice(self):
        bridge, first, second = self.commit("0.826", "client"), self.commit("0.827"), self.commit("0.827")
        third = self.commit("0.828")
        old, b = f"client-{self.before[:9]} {self.before}\n", f"client-{bridge[:9]} {bridge}\n"
        rn.check(bridge, [old], self.repo)
        rn.check(first, [old, b, "client-123456789\n"], self.repo)
        rn.check(first, [f"version-0.827 {first}\n", b], self.repo)      # its own: a second run
        rn.check(third, [f"version-0.827 {first}\n", b], self.repo)
        rn.check(second, [old, b], self.repo)                            # the first one was never published
        for commit, out in ((second, f"version-0.827 {first}\n"), (second, "version-0.827\n"), (third, "version-0.1000\n"), (third, "v1.0\n"),
                            (self.commit("0.826"), b), (self.before, b)):
            with self.assertRaises(rn.Wrong, msg=out):
                rn.check(commit, [out], self.repo)

    def test_the_players_notes_name_no_version_that_is_still_to_come(self):
        """A player who has read [0.900] by a slip would not be shown the notes of 0.829 to 0.899."""
        self.pushed()
        notes = os.path.join(self.repo, "docs", "whats-new.txt")
        os.makedirs(os.path.dirname(notes))
        for headings, good in (("[0.828]\n[0.827]\n[2027-01-05.2]\n", True), ("[0.827]\n", True), ("[2027-01-05]\n", True),
                               ("[0.829]\n[0.828]\n", False), ("[0.828]\r\n[0.1000]\r\n", False), ("[1.0]\n", False)):
            with open(notes, "w", encoding="utf-8", newline="") as f:
                f.write("# [0.900] is no heading\n" + headings)
            commit = self.commit("0.828")
            for asked in (lambda: rn.check(commit, [], self.repo), lambda: rn.before_push(self.repo)):
                if good:
                    asked()
                else:
                    self.assertRaisesRegex(rn.Wrong, "heading", asked)

    def test_a_release_is_committed_after_those_that_are_out(self):
        """The games compare these times (UpdateCheck.cs), so one with an earlier time is offered to nobody."""
        out = self.commit("0.826", "client")
        self.pushed()
        line = f"client-{out[:9]} {out}\n"
        for back in (60, 120):      # the same time and an earlier one, though the commit comes after it
            self.clock -= back
            late = self.commit("0.827")
            with self.assertRaisesRegex(rn.Wrong, "same time"):
                rn.check(late, [line], self.repo)
            with self.assertRaisesRegex(rn.Wrong, "same time"):
                rn.before_push(self.repo)
            rn.check(late, ["version-0.825\n"], self.repo)      # one whose commit is not known
        self.clock += 1000
        good = self.commit("0.828")
        rn.check(good, [line], self.repo)
        self.assertEqual("0.828", rn.before_push(self.repo))
        self.clock -= 700       # what was committed is still to come
        with self.assertRaisesRegex(rn.Wrong, "still to come"):
            rn.check(good, [], self.repo)
        with self.assertRaisesRegex(rn.Wrong, "still to come"):
            rn.before_push(self.repo)

    def test_the_number_is_raised_for_a_push(self):
        self.pushed()
        self.write("0.826")
        self.assertEqual("0.826", rn.raised(repo=self.repo))        # main has no number yet
        self.commit()
        self.assertEqual("0.826", rn.before_push(self.repo))
        self.pushed()
        self.assertEqual("0.826", rn.before_push(self.repo))        # nothing to push
        self.commit()
        with self.assertRaises(rn.Wrong):
            rn.before_push(self.repo)
        self.assertEqual("0.827", rn.raised(repo=self.repo))
        self.assertEqual("0.827", rn.raised(repo=self.repo))        # twice is once
        with open(self.file, encoding="utf-8") as f:
            self.assertEqual("# number 0.1 is no number\nnumber 0.827\n# c\ntag version\n", f.read())
        self.commit()
        self.assertEqual("0.827", rn.before_push(self.repo))
        self.pushed()
        self.assertEqual("1.0", rn.raised("1.0", self.repo))
        self.commit()
        self.pushed()
        self.assertEqual("1.1", rn.raised(repo=self.repo))
        for bad in ("1.0", "0.900", "1.0.0", "v2.0", "2"):
            with self.assertRaises(rn.Wrong, msg=bad):
                rn.raised(bad, self.repo)

    def test_the_command_line(self):
        def run(*a, text=""):
            r = subprocess.run([sys.executable, "-I", os.path.join(HERE, "release_name.py"), *a], input=text, capture_output=True, text=True)
            return r.returncode, r.stdout
        self.assertEqual((0, "version-0.827\nclient-7a8a77729\n"), run("clients", text="engine-4.8-stable-ms19\nversion-0.827\nclient-7a8a77729\nsatori-1\n"))
        self.assertEqual((0, ""), run("clients"))
        self.assertEqual((1, ""), run("tag", "0" * 40))
        for bad in ((), ("name",), ("tag", "a", "b"), ("check",)):
            self.assertEqual(2, run(*bad)[0], bad)


if __name__ == "__main__":
    unittest.main()
