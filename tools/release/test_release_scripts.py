#!/usr/bin/env python3
"""Tests of the scripts the release workflows run, with stand-ins for the network, apksigner and gh:
python3 -I tools/release/test_release_scripts.py

engine/android-sdk.sh and engine/fetch.sh (pinned downloads), tools/release/version-code.sh, sign-apk.sh and publish.sh."""
import base64
import hashlib
import os
import re
import shutil
import subprocess
import tempfile
import unittest
import zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))


def read(*path):
    with open(os.path.join(*path), encoding="utf-8") as f:
        return f.read()


def links_of(page):
    """The files a page of the repository links to, as it writes them."""
    return {m.split("#")[0] for m in re.findall(r"\]\(([^)\s]+)\)", read(REPO, page)) if "://" not in m} - {""}


def write(path, text, mode=0o644):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8") as f:
        f.write(text)
    os.chmod(path, mode)


def sha256(path):
    with open(path, "rb") as f:
        return hashlib.sha256(f.read()).hexdigest()


class Case(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory(prefix="release-scripts-")
        self.addCleanup(tmp.cleanup)
        self.tmp = tmp.name

    def path(self, *p):
        return os.path.join(self.tmp, *p)

    def run_script(self, *command, cwd=None, **env):
        return subprocess.run(["bash", *command], cwd=cwd, capture_output=True, text=True,
                              env={"PATH": os.environ["PATH"], "HOME": self.tmp, "TMPDIR": self.tmp, **env})

    def git(self, *a, repo="repo"):
        return subprocess.run(["git", "-C", self.path(repo), "-c", "user.name=t", "-c", "user.email=t@localhost", "-c", "commit.gpgsign=false", *a],
                              check=True, capture_output=True, text=True).stdout.strip()


class AndroidToolsTest(Case):
    """engine/android-sdk.sh takes only the archives its list names."""

    def setUp(self):
        super().setUp()
        for n in ("a", "b"):
            with zipfile.ZipFile(self.path(n + ".zip"), "w") as z:
                z.writestr(f"top-{n}/file", n)
        shutil.copy(os.path.join(REPO, "engine", "android-sdk.sh"), self.tmp)
        self.pins(sha256(self.path("a.zip")))

    def pins(self, a):
        write(self.path("android-sdk.txt"), f"# list\nexport one sdk/one/1.0 top-a https://localhost/a.zip {a}\n"
                                            f"build two two - https://localhost/b.zip {sha256(self.path('b.zip'))}\n")

    def fetch(self, *what):
        return self.run_script(self.path("android-sdk.sh"), self.path("out"), *what, MS2_ANDROID_ARCHIVES=self.tmp)

    def test_each_set_gets_its_tools(self):
        r = self.fetch()
        self.assertEqual((0, f"ANDROID_HOME={self.path('out')}/sdk\nJAVA_HOME={self.path('out')}/jdk\n"), (r.returncode, r.stdout), r.stderr)
        self.assertEqual("a", read(self.path("out/sdk/one/1.0/file")))
        self.assertFalse(os.path.exists(self.path("out/two")))
        self.assertEqual(0, self.fetch("build").returncode)
        self.assertEqual("b", read(self.path("out/two/top-b/file")))

    def test_another_archive_is_refused(self):
        self.pins("0" * 64)
        r = self.fetch()
        self.assertEqual(3, r.returncode, r.stderr)
        self.assertEqual("", r.stdout)
        self.assertFalse(os.path.exists(self.path("out/sdk/one/1.0")))

    def test_a_folder_of_another_version_is_not_taken(self):
        self.assertEqual(0, self.fetch().returncode)
        self.pins("0" * 64)
        self.assertEqual(2, self.fetch().returncode)

    def test_the_list_pins_every_tool_and_the_signing_script_the_same_build_tools(self):
        rows = [line.split() for line in read(REPO, "engine", "android-sdk.txt").splitlines() if line and line[0] != "#"]
        self.assertEqual({"jdk", "build-tools", "platform-tools", "platform", "build-tools-35", "ndk", "gradle", "swappy", "accesskit"}, {r[1] for r in rows})
        for r in rows:
            self.assertEqual(6, len(r), r)
            self.assertIn(r[0], ("export", "build"))
            self.assertRegex(r[4], r"^https://")
            self.assertRegex(r[5], r"^[0-9a-f]{64}$")
        tools = next(r for r in rows if r[1] == "build-tools")
        script = read(HERE, "sign-apk.sh")
        self.assertIn(f"\nTOOLS_URL={tools[4]}\nTOOLS_SHA256={tools[5]}\n", script)

    def test_gradle_checks_what_it_downloads(self):
        text = read(REPO, "engine", "gradle-verification.xml")
        self.assertIn("<verify-metadata>true</verify-metadata>", text)
        self.assertNotIn("<trusted-artifacts>", text)
        self.assertGreater(text.count("<sha256 value="), 500)
        self.assertIn("aapt2-", text)
        build = read(REPO, "engine", "build.sh")
        self.assertIn('\n    cp "$here/gradle-verification.xml" platform/android/java/gradle/verification-metadata.xml\n', build)
        self.assertIn('\n    "$here/android-sdk.sh" "$tools" build\n', build)

    def test_the_pages_a_player_reads_lead_somewhere(self):
        """Every file they link to is there; the Android page has the licences as pages, not only inside the APK."""
        for page in ("README.md", "docs/android.md", "docs/client-builds.md"):
            self.assertEqual([], [n for n in sorted(links_of(page)) if not os.path.exists(os.path.join(REPO, os.path.dirname(page), n))], page)
        self.assertLessEqual({"../LICENSE", "../tools/release/THIRD-PARTY-NOTICES.txt"}, links_of("docs/android.md"))

    def test_the_template_keeps_the_texture_converter(self):
        """A phone whose GPU reads no desktop textures shows none without it (docs/android.md, Textures)."""
        self.assertRegex(read(REPO, "engine", "build.sh"), r"\n    opts=\(platform=android [^)]*\betcpak_export_templates=yes\b")


class EngineFetchTest(Case):
    """engine/fetch.sh for the Android template."""

    def setUp(self):
        super().setUp()
        shutil.copy(os.path.join(REPO, "engine", "fetch.sh"), self.tmp)
        write(self.path("bin/android_release.apk"), "template")
        subprocess.run(["tar", "-C", self.path("bin"), "-cJf", self.path("e.tar.xz"), "android_release.apk"], check=True)

    def fetch(self, lines):
        write(self.path("release.txt"), "tag engine-4.8-stable-ms1\n" + lines)
        return self.run_script(self.path("fetch.sh"), self.path("out"), "android", MS2_ENGINE_ARCHIVE=self.path("e.tar.xz"))

    def test_the_template_is_checked_and_unpacked(self):
        r = self.fetch(f"android e.tar.xz {sha256(self.path('e.tar.xz'))}\n")
        self.assertEqual(0, r.returncode, r.stderr)
        self.assertTrue(r.stdout.endswith(f"template={self.path('out')}/android_release.apk\n"), r.stdout)
        self.assertNotIn("editor=", r.stdout)
        self.assertEqual("template", read(self.path("out/android_release.apk")))

    def test_another_archive_or_none_is_refused(self):
        self.assertEqual(3, self.fetch(f"android e.tar.xz {'0' * 64}\n").returncode)
        r = self.fetch("linux x y\n# android e.tar.xz 0\n")
        self.assertEqual(2, r.returncode)
        self.assertIn("names no android archive", r.stderr)
        self.assertFalse(os.path.exists(self.path("out/android_release.apk")))


class VersionCodeTest(Case):
    def setUp(self):
        super().setUp()
        os.makedirs(self.path("repo/tools/release"))
        shutil.copy(os.path.join(HERE, "version-code.sh"), self.path("repo/tools/release"))
        self.git("init", "-q", "-b", "main")
        self.commit()

    def commit(self, message="c"):
        self.git("commit", "-q", "--allow-empty", "-m", message)

    def code(self, *a, repo="repo"):
        r = self.run_script(self.path(repo, "tools/release/version-code.sh"), *a)
        self.assertEqual(0, r.returncode, r.stderr)
        return int(r.stdout)

    def test_it_rises_with_every_step_of_main(self):
        """main also moves to a merge made on a branch, where the count along the first parents falls."""
        codes = [self.code()]
        for _ in range(3):
            self.commit()
            codes.append(self.code())
        first = int(self.git("rev-list", "--count", "--first-parent", "HEAD"))
        self.git("checkout", "-q", "-b", "side", "HEAD~3")
        self.commit("another one")
        self.git("merge", "-q", "--no-ff", "-m", "main into side", "main")
        self.git("checkout", "-q", "main")
        self.git("merge", "-q", "--ff-only", "side")
        self.assertLess(int(self.git("rev-list", "--count", "--first-parent", "HEAD")), first)
        codes.append(self.code())
        self.assertEqual(sorted(set(codes)), codes)
        self.assertEqual([1, 2, 3, 4, 6], codes)

    def test_the_same_commit_has_the_same_code_in_every_clone(self):
        self.commit()
        old = self.git("rev-parse", "HEAD")
        self.commit()
        subprocess.run(["git", "clone", "-q", "file://" + self.path("repo"), self.path("clone")], check=True, capture_output=True)
        os.makedirs(self.path("clone/tools/release"))
        shutil.copy(os.path.join(HERE, "version-code.sh"), self.path("clone/tools/release"))
        self.assertEqual((2, 3), (self.code(old), self.code()))
        self.assertEqual((2, 3), (self.code(old, repo="clone"), self.code(repo="clone")))

    def test_a_shallow_clone_is_refused(self):
        self.commit()
        subprocess.run(["git", "clone", "-q", "--depth", "1", "file://" + self.path("repo"), self.path("clone")], check=True, capture_output=True)
        os.makedirs(self.path("clone/tools/release"))
        shutil.copy(os.path.join(HERE, "version-code.sh"), self.path("clone/tools/release"))
        r = self.run_script(self.path("clone/tools/release/version-code.sh"))
        self.assertEqual((1, ""), (r.returncode, r.stdout))

    def test_it_is_above_what_was_given_out_by_hand(self):
        """APKs with the codes 2 and 3 are installed already. CI's own clone is shallow, so this looks at the rule's numbers only."""
        r = self.run_script(os.path.join(HERE, "version-code.sh"))
        if r.returncode == 0:
            self.assertGreater(int(r.stdout), 14000)


class SignTest(Case):
    """tools/release/sign-apk.sh with a stand-in apksigner that writes down its call."""
    PASSWORD = "pass word-1$x"
    KEYSTORE = b"\0keystore\xff"
    SIGNER = r"""#!/bin/bash
echo "call $*" >> "$LOG"
env | grep -i keystore >> "$LOG"
case "$1" in
  sign) while [ $# -gt 1 ]; do case "$1" in --ks) ks=$2 ;; --ks-pass) pass=$2 ;; --out) out=$2 ;; esac; shift; done
     stat -c 'mode %a %A' "$ks" "$(dirname "$ks")" >> "$LOG"; base64 "$ks" >> "$LOG.key"
     case "$pass" in env:*) v=${pass#env:}; printf '%s' "${!v}" > "$LOG.pass" ;; file:*) cat "${pass#file:}" > "$LOG.pass" ;; esac
     [ -z "$FAIL" ] || { echo "Failed to load signer" >&2; exit 2; }
     cp "$1" "$out" ;;
  verify) [ -e "$(dirname "${@: -1}")/release.keystore" ] && echo "key still there" >> "$LOG"
     [ -z "${MS2_APK_PASSWORD:-}" ] || echo "password still there" >> "$LOG"
     echo "Signer #1 certificate SHA-256 digest: $CERT" ;;
esac
"""

    def setUp(self):
        super().setUp()
        write(self.path("apksigner"), self.SIGNER, 0o755)
        write(self.path("in.apk"), "apk")
        os.mkdir(self.path("runner"))
        self.cert = re.search(r"^CERTIFICATE=([0-9a-f]{64})$", read(HERE, "sign-apk.sh"), re.M).group(1)
        self.assertEqual("07b278b57c1f02844da50113a048868fd7ebc107940d985f916159aa834f8716", self.cert)

    def sign(self, script=os.path.join(HERE, "sign-apk.sh"), bash=(), **env):
        secrets = {"ANDROID_KEYSTORE_BASE64": base64.b64encode(self.KEYSTORE).decode(), "ANDROID_KEYSTORE_PASSWORD": self.PASSWORD}
        r = self.run_script(*bash, script, self.path("in.apk"), self.path("out.apk"),
                            **{"APKSIGNER": self.path("apksigner"), "RUNNER_TEMP": self.path("runner"), "LOG": self.path("log"), "CERT": self.cert,
                               "FAIL": "", **secrets, **env})
        log = read(self.path("log")) if os.path.exists(self.path("log")) else ""
        self.assertEqual([], os.listdir(self.path("runner")), "the key's folder is removed")
        for secret in (self.PASSWORD, secrets["ANDROID_KEYSTORE_BASE64"]):
            self.assertNotIn(secret, r.stdout + r.stderr + log)
        return r, log

    def test_the_apk_is_signed_and_the_key_is_gone(self):
        r, log = self.sign()
        self.assertEqual(0, r.returncode, r.stderr)
        self.assertEqual("apk", read(self.path("out.apk")))
        self.assertEqual(self.KEYSTORE, base64.b64decode(read(self.path("log.key"))))
        self.assertEqual(self.PASSWORD, read(self.path("log.pass")))
        self.assertIn("mode 600", log)
        self.assertIn("mode 700", log)
        self.assertNotIn("still there", log)
        self.assertNotIn("ANDROID_KEYSTORE", log)    # no program gets the secrets in its environment
        self.assertIn("--ks-key-alias ms2godot ", log)
        self.assertNotIn("--key-pass", log)          # apksigner would read a second line of the same file for it
        self.assertIn("--v1-signing-enabled false --v2-signing-enabled true --v3-signing-enabled true", log)

    def test_a_traced_run_shows_no_secret(self):
        """GitHub's masking is the second guard, not the first."""
        r, _ = self.sign(bash=["-x"])    # sign() looks for the secrets in what it printed
        self.assertEqual(0, r.returncode, r.stderr)
        self.assertIn("+ set +x", r.stderr)

    def test_the_key_can_be_given_as_files(self):
        with open(self.path("ks"), "wb") as f:
            f.write(self.KEYSTORE)
        write(self.path("pw"), self.PASSWORD + "\n")
        r, log = self.sign(ANDROID_KEYSTORE_BASE64="", ANDROID_KEYSTORE_PASSWORD="", ANDROID_KEYSTORE_FILE=self.path("ks"),
                           ANDROID_KEYSTORE_PASSWORD_FILE=self.path("pw"))
        self.assertEqual(0, r.returncode, r.stderr)
        self.assertIn(f"--ks-pass file:{self.path('pw')} ", log)
        self.assertTrue(os.path.exists(self.path("ks")))

    def test_a_line_end_behind_the_password_is_not_part_of_it(self):
        for end in ("\n", "\r\n"):
            r, _ = self.sign(ANDROID_KEYSTORE_PASSWORD=self.PASSWORD + end)
            self.assertEqual((0, self.PASSWORD), (r.returncode, read(self.path("log.pass"))), r.stderr)

    def test_half_of_the_secrets_is_named_as_missing(self):
        for env, text in (({"ANDROID_KEYSTORE_PASSWORD": ""}, "no password for the keystore"), ({"ANDROID_KEYSTORE_BASE64": ""}, "no keystore")):
            r, log = self.sign(**env)
            self.assertEqual((2, f"sign-apk.sh: {text}\n", ""), (r.returncode, r.stderr, log))

    def test_apksigner_is_taken_only_with_its_pinned_hash(self):
        """No program of another archive runs, and none gets the key."""
        write(self.path("bin/curl"), '#!/bin/bash\nwhile [ "$1" != -o ]; do shift; done\ncp "$TOOLS" "$2"\n', 0o755)
        with zipfile.ZipFile(self.path("tools.zip"), "w") as z:
            info = zipfile.ZipInfo("android-16/apksigner")
            info.external_attr = 0o755 << 16
            z.writestr(info, self.SIGNER)
        r, log = self.sign(APKSIGNER="", PATH=self.path("bin") + ":" + os.environ["PATH"], TOOLS=self.path("tools.zip"))
        self.assertNotEqual(0, r.returncode)
        self.assertEqual("", log)
        self.assertFalse(os.path.exists(self.path("out.apk")))
        # the same archive with its own hash in the script goes through
        write(self.path("sign-apk.sh"), re.sub(r"(?m)^TOOLS_SHA256=.*$", "TOOLS_SHA256=" + sha256(self.path("tools.zip")), read(HERE, "sign-apk.sh")))
        r, log = self.sign(script=self.path("sign-apk.sh"), APKSIGNER="", PATH=self.path("bin") + ":" + os.environ["PATH"], TOOLS=self.path("tools.zip"))
        self.assertEqual(0, r.returncode, r.stderr)
        self.assertIn("call sign ", log)

    def test_another_certificate_stops_the_apk(self):
        for cert in ("0" * 64, "", f"{self.cert}\nSigner #2 certificate SHA-256 digest: {'0' * 64}"):
            r, _ = self.sign(CERT=cert)
            self.assertEqual(1, r.returncode, r.stdout)
            self.assertFalse(os.path.exists(self.path("out.apk")))

    def test_a_failure_leaves_no_key_and_no_apk(self):
        for env in ({"FAIL": "1"}, {"ANDROID_KEYSTORE_BASE64": "%%%"}, {"ANDROID_KEYSTORE_BASE64": "", "ANDROID_KEYSTORE_PASSWORD": ""}):
            r, _ = self.sign(**env)
            self.assertNotEqual(0, r.returncode, env)
            self.assertFalse(os.path.exists(self.path("out.apk")))


class PublishTest(Case):
    """tools/release/publish.sh with a stand-in gh."""
    SCRIPTS = ("copy-game-files.bat", "copy-game-files.sh")
    GH = r"""#!/bin/bash
case "$1 $2" in
  "release view") cat "$LISTS/out" 2> /dev/null ;;
  "release list") [[ " $* " = *" --exclude-drafts "* ]] || cat "$LISTS/drafts" 2> /dev/null; cat "$LISTS/$([ -e "$LISTS/calls" ] && echo after || echo all)" ;;
  "api repos/o/r/commits/"*) echo x >> "$LISTS/asked"
    if [ "$(wc -l < "$LISTS/asked")" -le "$(cat "$LISTS/offline" 2> /dev/null || echo 0)" ]; then echo "error connecting to api.github.com" >&2; exit 1; fi
    grep -h "^${2##*/commits/client-}" "$LISTS/commits" || { echo "gh: No commit found for SHA (HTTP 422)" >&2; exit 1; } ;;
  "api "*) exit 1 ;;
  *) echo "gh $*" >> "$LISTS/calls" ;;
esac
"""

    def setUp(self):
        super().setUp()
        os.makedirs(self.path("repo/tools/release"))
        os.makedirs(self.path("repo/tools/android"))
        for name in ("publish.sh", "package.py", "package-check.py", "update_pack.py"):
            shutil.copy(os.path.join(HERE, name), self.path("repo/tools/release"))
        for name in self.SCRIPTS:
            shutil.copy(os.path.join(REPO, "tools", "android", name), self.path("repo/tools/android"))
        write(self.path("repo/engine/release.txt"), "tag engine-4.8-stable-ms1\n")
        self.git("init", "-q")
        self.git("add", "-A")
        self.git("commit", "-qm", "first")
        self.sha = self.git("rev-parse", "HEAD")
        self.name = f"MS2Godot-{self.sha[:9]}-"
        write(self.path("bin/gh"), self.GH, 0o755)
        write(self.path("bin/sleep"), "#!/bin/bash\n", 0o755)
        write(self.path("all"), "")
        write(self.path("commits"), "")
        write(self.path("after"), "".join(f"client-{i}00000000\n" for i in range(1, 8)))
        for a in ("linux-x86_64.tar.xz", "windows-x86_64.zip"):
            write(self.path("dist", self.name + a), a)

    def publish(self):
        r = self.run_script(self.path("repo/tools/release/publish.sh"), self.path("dist"), PATH=self.path("bin") + ":" + os.environ["PATH"],
                            LISTS=self.tmp, SHA=self.sha, GITHUB_REPOSITORY="o/r")
        self.assertEqual(0, r.returncode, r.stdout + r.stderr)
        return read(self.path("calls")).splitlines(), read(self.path("dist/notes.md")), read(self.path("dist/SHA256SUMS.txt"))

    def test_an_apk_is_published_beside_the_other_two(self):
        write(self.path("dist", self.name + "android-arm64.apk"), "apk")
        calls, notes, sums = self.publish()
        for a in ("linux-x86_64.tar.xz", "windows-x86_64.zip", "android-arm64.apk"):
            self.assertIn(self.name + a, calls[0])
            self.assertIn(self.name + a, sums)
        line = next(x for x in notes.splitlines() if x.startswith("**Android"))
        for text in ("test build", "Android 10 or newer", self.name + "android-arm64.apk", f"/blob/{self.sha}/docs/android.md", "THIRD-PARTY-NOTICES.txt"):
            self.assertIn(text, line)

    def test_the_copy_scripts_go_out_beside_the_apk(self):
        """A player copies the game files with them and needs nothing else of the repository."""
        write(self.path("dist", self.name + "android-arm64.apk"), "apk")
        calls, notes, sums = self.publish()
        for name in self.SCRIPTS:
            self.assertIn(f"/dist/{name} ", calls[0])
            self.assertIn(f"{sha256(os.path.join(REPO, 'tools', 'android', name))}  {name}\n", sums)
            self.assertEqual(1, sum(f"`{name}`" in x for x in notes.splitlines()))
            self.assertIn(f"`{name}`", read(REPO, "docs", "android.md"))
        self.assertIn("docs/android.md#put-it-on-the-phone-with-your-own-game-data", notes)
        self.assertIn("\n## Put it on the phone with your own game data\n", read(REPO, "docs", "android.md"))

    def test_the_notes_of_the_newest_two_versions_go_out_hidden(self):
        """The banner of the clients that are out reads them (UpdateCheck.NotesIn)."""
        write(self.path("repo/docs/whats-new.txt"), "# how to write\n[2026-03-01] 3 March\nen: third\nko: \\uc138\n\n[2026-02-01] 2\nen: second\nko: b\n[2026-01-01] 1\nen: first\nko: a\n")
        _, notes, _ = self.publish()
        self.assertTrue(notes.endswith("\n<!-- whats-new\n[2026-03-01] 3 March\nen: third\nko: \\uc138\n[2026-02-01] 2\nen: second\nko: b\n-->\n"), notes)
        long = "".join(f"[2026-03-01] 3\n" if i == 0 else f"en: {i} {'x' * 150}\nko: {i} {'y' * 150}\n" for i in range(60))
        write(self.path("repo/docs/whats-new.txt"), long)
        _, notes, _ = self.publish()
        hidden = notes[notes.index("<!-- whats-new\n"):]
        self.assertLess(len(hidden), 7500)
        self.assertGreater(len(hidden), 6500)
        self.assertTrue(hidden.endswith("y\n-->\n"))    # whole pairs
        for bad in ("en: a --> b", "en: <b>"):
            write(self.path("repo/docs/whats-new.txt"), f"[2026-03-01] 3\n{bad}\nko: a\n")
            self.assertNotIn("whats-new", self.publish()[1])

    def test_copy_scripts_that_do_not_pass_stop_no_release(self):
        write(self.path("dist", self.name + "android-arm64.apk"), "apk")
        write(self.path("repo/tools/android/copy-game-files.sh"), "curl -O https://example.org/x\n")
        calls, notes, sums = self.publish()
        self.assertIn(self.name + "android-arm64.apk", calls[0])
        self.assertNotIn("copy-game-files", calls[0] + notes + sums)

    def test_without_an_apk_the_other_two_are_published_and_the_notes_say_so(self):
        write(self.path("dist", self.name + "android-arm64-unsigned.apk"), "apk")    # never published
        calls, notes, sums = self.publish()
        self.assertIn(self.name + "linux-x86_64.tar.xz", calls[0])
        self.assertNotIn("android", calls[0] + sums)
        self.assertNotIn("copy-game-files", calls[0] + sums + notes)
        self.assertIn("this build has no APK", notes)

    def publishes_nothing(self, rc):
        r = self.run_script(self.path("repo/tools/release/publish.sh"), self.path("dist"), PATH=self.path("bin") + ":" + os.environ["PATH"],
                            LISTS=self.tmp, SHA=self.sha, GITHUB_REPOSITORY="o/r")
        self.assertEqual(rc, r.returncode, r.stdout + r.stderr)
        self.assertFalse(os.path.exists(self.path("calls")))
        return r.stdout + r.stderr

    def next_commit(self):
        """The build is one of a new commit."""
        self.git("commit", "-q", "--allow-empty", "-m", "the newer one")
        self.sha = self.git("rev-parse", "HEAD")
        for a in ("linux-x86_64.tar.xz", "windows-x86_64.zip"):
            write(self.path("dist", f"MS2Godot-{self.sha[:9]}-{a}"), a)

    def out_already(self, *commits):
        """client-* releases of these commits, the newest first."""
        write(self.path("all"), "".join(f"client-{c[:9]}\n" for c in commits))
        write(self.path("commits"), "".join(f"{c}\n" for c in commits))

    def test_a_late_run_of_an_older_commit_publishes_nothing(self):
        """Its APK has a lower version code than the one that is out: Android refuses it."""
        self.git("commit", "-q", "--allow-empty", "-m", "newer")
        self.out_already(self.git("rev-parse", "HEAD"))
        self.assertIn("is a build of a newer commit", self.publishes_nothing(0))

    def test_a_second_run_of_a_commit_publishes_nothing(self):
        write(self.path("out"), "false\n")
        self.assertIn("is already published", self.publishes_nothing(0))

    def test_a_newer_build_is_found_behind_an_older_one_too(self):
        """The releases are listed by the date of their commit, and a commit made on another clock can be dated before its parent."""
        first = self.sha
        self.next_commit()
        self.git("commit", "-q", "--allow-empty", "-m", "newer")
        self.out_already(first, self.git("rev-parse", "HEAD"))
        self.assertIn("is a build of a newer commit", self.publishes_nothing(0))

    def test_nothing_is_published_while_it_is_not_known_what_is_out(self):
        self.git("commit", "-q", "--allow-empty", "-m", "newer")
        self.out_already(self.git("rev-parse", "HEAD"))
        write(self.path("offline"), "99")
        said = self.publishes_nothing(1)
        self.assertIn("cannot be read", said)
        self.assertIn("error connecting", said)

    def test_a_short_loss_of_the_connection_is_waited_out(self):
        self.git("commit", "-q", "--allow-empty", "-m", "newer")
        self.out_already(self.git("rev-parse", "HEAD"))
        write(self.path("offline"), "2")
        self.assertIn("is a build of a newer commit", self.publishes_nothing(0))

    def test_a_release_without_its_tag_holds_nothing_up(self):
        write(self.path("all"), "client-123456789\n")
        calls, notes, _ = self.publish()
        self.assertIn("gh release create ", calls[0])
        self.assertIn("The first client release", notes)

    def test_a_draft_of_this_build_is_no_release(self):
        """An upload that was broken off leaves one; the next run of the commit publishes."""
        write(self.path("out"), "true\n")
        calls, _, _ = self.publish()
        self.assertEqual(f"gh release delete client-{self.sha[:9]} --repo o/r --yes", calls[0])
        self.assertIn(f"gh release create client-{self.sha[:9]} ", calls[1])

    def test_a_draft_does_not_count_among_the_five(self):
        write(self.path("drafts"), "client-900000000\n")
        calls, _, _ = self.publish()
        self.assertEqual([f"client-{i}00000000" for i in (5, 6, 7)], [c.split()[3] for c in calls[1:]])

    def test_linux_and_windows_must_both_be_there(self):
        for a in ("linux-x86_64.tar.xz", "windows-x86_64.zip"):
            os.rename(self.path("dist", self.name + a), self.path("away"))
            self.assertIn(self.name + a + " missing", self.publishes_nothing(1))
            os.rename(self.path("away"), self.path("dist", self.name + a))

    def test_the_next_commit_is_published_with_the_changes_since_the_last_one(self):
        old = self.sha
        self.next_commit()
        self.out_already(old)
        calls, notes, _ = self.publish()
        self.assertIn(f"gh release create client-{self.sha[:9]} ", calls[0])
        self.assertIn(f"## Changes since client-{old[:9]} (1 commits)", notes)

    def test_the_client_is_the_latest_release_and_no_engine_release_is(self):
        """.../releases/latest is the page players are given; GitHub never leads it to a pre-release."""
        calls, notes, _ = self.publish()
        self.assertIn(" --prerelease=false --latest ", calls[0])
        self.assertFalse([c for c in calls if "engine-" in c.split("--notes-file")[0]])
        self.assertNotIn("pre-release", notes)
        makes = read(REPO, ".github", "workflows", "engine.yml").split("gh release create ")
        self.assertEqual(2, len(makes))
        self.assertIn(" --latest=false ", makes[1])

    def test_the_newest_five_are_kept(self):
        write(self.path("dist", self.name + "android-arm64.apk"), "apk")
        calls, _, _ = self.publish()
        self.assertEqual([f"gh release delete client-{i}00000000 --repo o/r --cleanup-tag --yes" for i in (5, 6, 7)], calls[1:])


if __name__ == "__main__":
    unittest.main()
