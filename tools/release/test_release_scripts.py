#!/usr/bin/env python3
"""Tests of the scripts the release workflows run, with stand-ins for the network, apksigner and gh:
python3 -I tools/release/test_release_scripts.py

engine/android-sdk.sh and engine/fetch.sh (pinned downloads), tools/release/version-code.sh, sign-apk.sh, publish.sh and sign-update.sh."""
import base64
import hashlib
import io
import json
import os
import re
import shutil
import subprocess
import sys
import tarfile
import tempfile
import time
import unittest
import zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
sys.path.insert(0, HERE)
sys.dont_write_bytecode = True
import release_name  # noqa: E402
import test_package_tool  # noqa: E402
import update_text  # noqa: E402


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
        """Each commit is a minute after the one before it, as releases are."""
        self.clock = getattr(self, "clock", int(time.time()) - 86400) + 60 * (a[0] == "commit")
        return subprocess.run(["git", "-C", self.path(repo), "-c", "user.name=t", "-c", "user.email=t@localhost", "-c", "commit.gpgsign=false", *a],
                              check=True, capture_output=True, text=True, env={**os.environ, "GIT_COMMITTER_DATE": f"{self.clock} +0000"}).stdout.strip()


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
        write(self.path("release.txt"), "repository https://github.com/o/engine\ntag 4.8-stable-ms20\n" + lines)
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

    def test_it_comes_from_the_page_the_file_names(self):
        write(self.path("bin/curl"), '#!/bin/bash\necho "$*" >> "$LOG"\nexit 22\n')
        os.chmod(self.path("bin/curl"), 0o755)
        write(self.path("release.txt"), f"repository https://github.com/o/engine\ntag 4.8-stable-ms20\nandroid e.tar.xz {'0' * 64}\n")
        r = self.run_script(self.path("fetch.sh"), self.path("out"), "android", LOG=self.path("log"), PATH=self.path("bin") + os.pathsep + os.environ["PATH"])
        self.assertNotEqual(0, r.returncode)
        self.assertIn("https://github.com/o/engine/releases/download/4.8-stable-ms20/e.tar.xz", read(self.path("log")))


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


class SignUpdateTest(Case):
    """tools/release/sign-update.sh with a stand-in gh, a repository beside it as GitHub's, and keys made here."""
    GH = r"""#!/bin/bash
env >> "$LISTS/seen"
[[ " $* " = *" --repo o/r "* ]] || { echo "gh: another repository" >&2; exit 1; }
case "$1 $2" in
  "release view") cat "$LISTS/about" ;;
  "release download") cp "$LISTS/release/"* "$7" ;;
  "release upload") echo "gh $*" >> "$LISTS/calls"; cp "$4" "$LISTS/uploaded" ;;
  *) echo "gh $*" >> "$LISTS/calls" ;;
esac
"""

    @classmethod
    def setUpClass(cls):
        keys = tempfile.TemporaryDirectory(prefix="release-keys-")
        cls.addClassCleanup(keys.cleanup)
        cls.keys = keys.name
        for name in ("right", "spare", "foreign"):
            subprocess.run(["openssl", "genpkey", "-algorithm", "EC", "-pkeyopt", "ec_paramgen_curve:P-256", "-out", cls.key(name)], check=True, capture_output=True)
            subprocess.run(["openssl", "pkey", "-in", cls.key(name), "-pubout", "-out", cls.key(name, "pub")], check=True, capture_output=True)

    @classmethod
    def key(cls, name, kind="key"):
        return os.path.join(cls.keys, f"{name}.{kind}.pem")

    def setUp(self):
        super().setUp()
        write(self.path("repo/tools/release/version.txt"), "number 0.826\ntag client\n")
        for name in ("sign-update.sh", "release_name.py", "update_text.py", "update_pack.py"):
            os.makedirs(self.path("repo/tools/release"), exist_ok=True)
            shutil.copy(os.path.join(HERE, name), self.path("repo/tools/release"))
        os.makedirs(self.path("repo/tools/hooks"))
        shutil.copy(os.path.join(REPO, "tools", "hooks", "scan-assembly.py"), self.path("repo/tools/hooks"))
        # package-check.py has its own tests; this one names the commit it is told to hold the package against
        write(self.path("repo/tools/release/package-check.py"), """import os, subprocess, sys
source = sys.argv[sys.argv.index('--repo') + 1]
at = subprocess.run(['git', '-C', source, 'rev-parse', 'HEAD'], check=True, capture_output=True, text=True).stdout.strip()
changed = subprocess.run(['git', '-C', source, 'status', '--porcelain'], check=True, capture_output=True, text=True).stdout.strip()
print('checked', *sys.argv[1:4], os.path.basename(sys.argv[-1]), 'against', at + changed)
sys.exit(open(sys.argv[-1], 'rb').read().endswith(b'BAD'))
""")
        write(self.path("repo/game/scripts/TestHooks.cs"), 'public const string A = "MS2_A_HOOK";\n')
        write(self.path("repo/src/Ms2.Formats/Update/UpdateKeys.cs"), "".join(f'const string K = """\n    {read(self.key(k, "pub")).strip().replace(chr(10), chr(10) + "    ")}\n    """;\n' for k in ("right", "spare")))
        self.git("init", "-q", "-b", "main")
        self.git("config", "remote.origin.url", "https://github.com/o/r")
        self.git("config", "remote.origin.fetch", "+refs/heads/*:refs/remotes/origin/*")
        self.git("config", f"url.{self.path('github')}.insteadOf", "https://github.com/o/r")
        self.git("add", "-A")
        self.git("commit", "-qm", "first")
        subprocess.run(["git", "init", "-q", "--bare", self.path("github")], check=True)
        self.git("push", "-q", "origin", "main")
        write(self.path("bin/gh"), self.GH, 0o755)
        write(self.path("bin/openssl"), """#!/bin/bash\n{ env; printf '%s\\n' "$*"; } >> "$LISTS/seen"\nexec "$REAL_OPENSSL" "$@"\n""", 0o755)
        self.release()

    def release(self, tag=None, listed=None, repository="o/r", time=None, dll="our game", stamp=None, signed=False, draft=False):
        """The newest commit's release as publish.sh leaves it."""
        self.sha = self.git("rev-parse", "HEAD")
        self.tag = tag or "client-" + self.sha[:9]
        self.time = self.git("show", "-s", "--format=%ct", "HEAD")
        self.git("push", "-q", "origin", f"HEAD:refs/tags/{self.tag}")
        shutil.rmtree(self.path("release"), ignore_errors=True)
        names = update_text.archives(self.tag)
        files = {"MS2Godot-files.txt": f"tag {listed or self.tag}\nrepository {repository}\ntime {time or self.time}\nfile {'0' * 64} 1 - MS2Godot.pck\n", "data_MS2Godot_x/MS2Godot.dll": dll + update_text.update_pack.stamp(stamp or self.time).decode()}
        write(self.path("release", names["android"]), "apk")
        with zipfile.ZipFile(self.path("release", names["windows"]), "w") as z:
            for name, text in files.items():
                z.writestr("MS2Godot/" + name, text)
        with tarfile.open(self.path("release", names["linux"]), "w:xz") as t:
            for name, text in files.items():
                i = tarfile.TarInfo("MS2Godot/" + name)
                i.size = len(text)
                t.addfile(i, io.BytesIO(text.encode()))
        write(self.path("release/copy-game-files.sh"), "copy")
        self.sums()
        self.about(signed, draft)

    def sums(self):
        there = sorted(n for n in os.listdir(self.path("release")) if n != "SHA256SUMS.txt")
        write(self.path("release/SHA256SUMS.txt"), "".join(f"{sha256(self.path('release', n))}  {n}\n" for n in there))

    def about(self, signed=False, draft=False, state="uploaded"):
        names = sorted(os.listdir(self.path("release"))) + (["MS2Godot-update.txt"] if signed else [])
        write(self.path("about"), ("true" if draft else "false") + "\n" + "".join(f"{state} {n}\n" for n in names))

    def sign(self, key="right", tag=None, commit=None, script="repo/tools/release/sign-update.sh", trace=(), **env):
        for name in ("calls", "uploaded", "seen"):
            if os.path.exists(self.path(name)):
                os.remove(self.path(name))
        r = self.run_script(*trace, self.path(script), tag or self.tag, *([] if commit is None else [commit]), PATH=self.path("bin") + ":" + os.environ["PATH"], LISTS=self.tmp,
                            REAL_OPENSSL=shutil.which("openssl"), MS2_UPDATE_KEY=self.key(key), **env)
        self.assertEqual([], [n for n in os.listdir(self.tmp) if n.startswith("sign-update.")])    # nothing stays behind
        return r

    def refused(self, why, rc=1, **how):
        r = self.sign(**how)
        self.assertEqual(rc, r.returncode, r.stdout + r.stderr)
        self.assertIn(why, r.stderr)
        self.assertFalse(os.path.exists(self.path("calls")), "something was changed on GitHub")

    def test_either_key_signs_the_release(self):
        names = update_text.archives(self.tag)
        for key in ("right", "spare"):
            r = self.sign(key)
            self.assertEqual(0, r.returncode, r.stdout + r.stderr)
            calls = read(self.path("calls")).splitlines()
            self.assertEqual(1, len(calls))
            self.assertRegex(calls[0], rf"^gh release upload {self.tag} \S+/MS2Godot-update\.txt --repo o/r$")
            with open(self.path("uploaded"), "rb") as f:
                text = f.read()
            files = update_text.check(text, "o/r", self.tag, [self.key(key, "pub")])
            self.assertEqual({n: (os.path.getsize(self.path("release", n)), sha256(self.path("release", n))) for n in names.values()}, files)
            self.assertTrue(text.startswith(f"MS2Godot update 1\nrepository o/r\ntag {self.tag}\ncommit {self.sha}\ntime {self.time}\nfile ".encode()))
            for platform in names:
                self.assertIn(f"checked --platform {platform} --package {names[platform]} against {self.sha}\n", r.stdout)

    def test_a_release_named_by_its_number(self):
        """Such a tag does not say which commit it is of: the one that was pushed is asked for, and has to have the number."""
        write(self.path("repo/tools/release/version.txt"), "number 0.827\ntag version\n")
        self.git("commit", "-qam", "0.827")
        self.git("push", "-q", "origin", "main")
        self.release("version-0.827")
        self.refused("usage: ", rc=2)
        r = self.sign(commit=self.sha)
        self.assertEqual(0, r.returncode, r.stdout + r.stderr)
        with open(self.path("uploaded"), "rb") as f:
            text = f.read()
        self.assertIn(f"\ntag version-0.827\ncommit {self.sha}\n".encode(), text)
        names = ["MS2Godot-0.827-linux-x86_64.tar.xz", "MS2Godot-0.827-windows-x86_64.zip", "MS2Godot-0.827-android-arm64.apk"]
        self.assertEqual(sorted(names), sorted(update_text.check(text, "o/r", self.tag, [self.key("right", "pub")])))
        self.refused("not on the commit that was named", commit=self.git("rev-parse", "HEAD~1"))
        self.release("version-0.828")
        self.refused(f"the client of {self.sha} is not version-0.828", commit=self.sha)

    def test_a_key_that_is_not_the_games_uploads_nothing(self):
        self.refused("the game would refuse this signature", key="foreign")
        with open(self.key("bad"), "w") as f:
            f.write("no key")
        self.refused("cannot sign with this key", key="bad")
        self.refused("names no file", rc=2, key="absent")

    def test_a_dry_run_uploads_nothing_and_alone_takes_another_public_key(self):
        r = self.sign(DRY_RUN="1")
        self.assertEqual(0, r.returncode, r.stderr)
        self.assertIn(f"\ntag {self.tag}\n", r.stdout)
        self.assertFalse(os.path.exists(self.path("calls")))
        r = self.sign("foreign", DRY_RUN="1", MS2_UPDATE_PUBLIC=self.key("foreign", "pub"))
        self.assertEqual(0, r.returncode, r.stderr)
        self.assertFalse(os.path.exists(self.path("calls")))
        for dry in ("", "0"):
            self.refused("is for DRY_RUN=1 only", rc=2, key="foreign", DRY_RUN=dry, MS2_UPDATE_PUBLIC=self.key("foreign", "pub"))
        self.refused("DRY_RUN is 1 or nothing", rc=2, DRY_RUN="true")

    def test_the_key_is_shown_to_nobody(self):
        secret = "".join(read(self.key("right")).splitlines()[1:-1])
        r = self.sign(trace=("-x",))
        self.assertEqual(0, r.returncode, r.stderr)
        seen = read(self.path("seen"))
        self.assertIn("dgst -sha256 -sign", seen)
        for part in (secret[:40], secret[-40:]):
            self.assertNotIn(part, r.stdout + r.stderr + seen)
        self.assertNotIn("MS2_UPDATE_KEY", seen)
        self.assertNotIn(self.key("right"), r.stdout + r.stderr)
        self.assertNotIn(self.key("right"), self.sign().stdout + self.sign("foreign").stderr)

        # the caller exports a variable of the name the script uses
        self.sign("foreign", DRY_RUN="1", MS2_UPDATE_PUBLIC=self.key("foreign", "pub"), public="x")
        self.assertNotIn("\npublic=", read(self.path("seen")))

    def test_the_source_of_a_release_runs_nothing(self):
        """A hook folder or a filter in the user's git settings would run what the commit brings."""
        for name in ("hooks/post-checkout", "filter.sh"):
            write(self.path("repo", name), f"#!/bin/bash\ntouch '{self.path('ran')}'\ncat\n", 0o755)
        write(self.path("repo/.gitattributes"), "*.txt filter=own\n")
        write(self.path("repo/some.txt"), "text")
        os.symlink("/etc/hostname", self.path("repo/link"))
        self.git("add", "-A")
        self.git("commit", "-qm", "with a hook")
        self.git("push", "-q", "origin", "main")
        self.release()
        write(self.path("settings"), f"[core]\n\thooksPath = hooks\n[filter \"own\"]\n\tsmudge = {self.path('repo/filter.sh')}\n")
        r = self.sign(GIT_CONFIG_GLOBAL=self.path("settings"))
        self.assertEqual(0, r.returncode, r.stdout + r.stderr)
        self.assertFalse(os.path.exists(self.path("ran")))

    def test_a_commit_from_the_future_is_not_signed(self):
        """Clients that took it would take no later release."""
        subprocess.run(["git", "-C", self.path("repo"), "-c", "user.name=t", "-c", "user.email=t@localhost", "-c", "commit.gpgsign=false", "commit", "-q", "--allow-empty", "-m", "later"], check=True, env={**os.environ, "GIT_COMMITTER_DATE": "4000000000 +0000"})
        self.git("push", "-q", "origin", "main")
        self.release()
        self.refused("is dated in the future")

    def test_a_draft_a_signed_and_a_half_release_are_left_alone(self):
        self.about(signed=True)
        self.refused("is signed already")
        self.about(draft=True)
        self.refused("is a draft")
        self.about(state="starter")
        self.refused("is not whole")
        write(self.path("about"), "")
        self.refused("is a draft")

    def test_a_commit_that_is_not_on_main_is_not_signed(self):
        self.git("commit", "-q", "--allow-empty", "-m", "elsewhere")
        self.release()
        self.refused("is not on main")
        self.git("push", "-q", "origin", "main")
        self.assertEqual(0, self.sign().returncode)

    def test_a_tag_on_another_commit_is_not_signed(self):
        self.release(tag="client-" + "0" * 9)
        self.refused("is on another commit")
        self.refused("cannot be fetched", tag="client-" + "1" * 9)
        self.refused("usage", rc=2, tag="engine-4.8")

    def test_a_named_commit_must_be_the_releases(self):
        r = self.sign(commit=self.sha)
        self.assertEqual(0, r.returncode, r.stderr)
        first = self.sha
        self.git("commit", "-q", "--allow-empty", "-m", "somebody else's")
        self.git("push", "-q", "origin", "main")
        self.release()
        self.refused("not on the commit that was named", commit=first)
        self.refused("not on the commit that was named", commit=self.sha[:9] + "0" * 31)
        for form in ("", self.sha[:9], "A" * 40, self.sha + "\n", "HEAD"):
            self.refused("usage", rc=2, commit=form)

    def test_files_and_sums_must_agree(self):
        linux = update_text.archives(self.tag)["linux"]
        sums = read(self.path("release/SHA256SUMS.txt"))
        for text, why in ((sums.replace(sums[:64], "0" * 64, 1), "has another checksum"), (sums + sums.splitlines()[0] + "\n", "a name twice"),
                          (sums + "0" * 64 + "  more.zip\n", "more.zip is only in SHA256SUMS.txt"), (sums.replace("  ", " *"), "a line of another form"),
                          ("".join(x + "\n" for x in sums.splitlines() if linux not in x), f"{linux} is only in the release")):
            write(self.path("release/SHA256SUMS.txt"), text)
            self.refused(why)
        write(self.path("release/more.zip"), "more")
        self.sums()
        self.refused("not every file")
        self.about()
        self.refused("more.zip is no file of a release")
        os.remove(self.path("release/more.zip"))
        os.remove(self.path("release", linux))
        self.sums()
        self.about()
        self.refused(f"the release has no {linux}")

    def test_the_tool_for_server_data_is_checked_and_stays_out_of_the_signed_text(self):
        """Both, one or none of its files: the client is signed all the same, and the text the games read is no other."""
        beside = list(release_name.tools(self.tag).values())
        said = "in the release, not in the signed text: "
        for there in ([], beside[:1], beside[1:], beside):
            self.release()
            for name in there:
                write(self.path("release", name), "the tool")
            self.sums()
            self.about()
            r = self.sign()
            self.assertEqual(0, r.returncode, r.stdout + r.stderr)
            self.assertEqual([said + n for n in there], [line for line in r.stdout.splitlines() if said in line])
            # where the person who signs sees it: below the lines of the package checks, right above the signed text
            lines = r.stdout.splitlines()
            at = lines.index("MS2Godot update 1")
            self.assertEqual([said + n for n in there], lines[at - len(there):at])
            self.assertTrue(lines[at - len(there) - 1].startswith("checked --platform "), r.stdout)
            with open(self.path("uploaded"), "rb") as f:
                text = f.read()
            self.assertNotIn(b"server-data", text)
            files = update_text.check(text, "o/r", self.tag, [self.key("right", "pub")])
            self.assertEqual({n: (os.path.getsize(self.path("release", n)), sha256(self.path("release", n))) for n in update_text.archives(self.tag).values()}, files)

        write(self.path("release", beside[0]), "another tool")
        self.refused(f"{beside[0]} has another checksum")
        os.remove(self.path("release", beside[0]))
        self.about()
        self.refused(f"{beside[0]} is only in SHA256SUMS.txt")

    def test_no_other_name_passes_for_the_tool_for_server_data(self):
        linux, windows = release_name.tools(self.tag).values()
        other = release_name.tools("client-" + "0" * 9)["linux"]
        for name in (other, linux + ".txt", "x" + linux, linux.upper(), linux.replace(".tar.xz", ".zip"), windows.replace(".zip", ".exe"),
                     windows.replace("windows", "android"), release_name.tools("version-0.826")["windows"], "server-data", "server-data.exe"):
            self.release()
            write(self.path("release", name), "x")
            self.sums()
            self.about()
            self.refused(f"{name} is no file of a release")

    def test_the_tool_for_server_data_in_a_release_named_by_its_number(self):
        write(self.path("repo/tools/release/version.txt"), "number 0.827\ntag version\n")
        self.git("commit", "-qam", "0.827")
        self.git("push", "-q", "origin", "main")
        beside = list(release_name.tools("version-0.827").values())
        self.assertEqual(["server-data-0.827-linux-x86_64.tar.xz", "server-data-0.827-windows-x86_64.zip"], beside)
        for there in ([], beside[:1], beside):
            self.release("version-0.827")
            for name in there:
                write(self.path("release", name), "the tool")
            self.sums()
            self.about()
            r = self.sign(commit=self.sha)
            self.assertEqual(0, r.returncode, r.stdout + r.stderr)
            self.assertEqual(there, re.findall("not in the signed text: (.*)", r.stdout))
            self.assertNotIn("server-data", read(self.path("uploaded")))
        for name in (release_name.tools("version-0.826")["linux"], release_name.tools("client-" + self.sha[:9])["linux"], beside[0].replace("0.827", "0.827.0"), beside[0] + " ", " " + beside[0], "S" + beside[0][1:]):
            self.release("version-0.827")
            write(self.path("release", name), "x")
            self.sums()
            self.about()
            # a name with a space at an end does not get as far as the names of a release
            self.refused("a line of another form" if name != name.strip() else "is no file of a release", commit=self.sha)

    def test_a_package_of_another_release_is_not_signed(self):
        for other in ({"listed": "client-123456789"}, {"repository": "o/other"}, {"time": "1700000000"}):
            self.release(**other)
            self.refused("names another tag, repository or time")

    def test_a_game_that_does_not_know_its_age_is_not_signed(self):
        for stamp in ("0", "1700000000"):
            self.release(stamp=stamp)
            self.refused("does not name the time of its commit")
        project = read(REPO, "game", "MS2Godot.csproj")
        self.assertIn("<_Parameter1>Ms2CommitUnix</_Parameter1>", project)
        # MSBuild runs a command on Windows from a batch file, where "--format=%ct" arrives as "--format=ct"
        for command in re.findall(r'<Exec Command="(git [^"]*)"', project):
            self.assertNotIn("%", command)

    def test_a_package_that_does_not_pass_is_not_signed(self):
        for platform, name in update_text.archives(self.tag).items():
            self.release()
            with open(self.path("release", name), "ab") as f:
                f.write(b"BAD")
            self.sums()
            self.refused(f"{platform} does not pass the package check")

    def test_a_game_with_test_hooks_is_not_signed(self):
        """Such a build takes its public key from the environment."""
        self.release(dll="our game MS2_A_HOOK")
        self.refused("the linux game has test hooks")

    def test_a_release_is_held_against_the_source_of_its_own_commit(self):
        """The checkout is often newer than the release: other files in the pack, other hooks."""
        self.release(dll="our game MS2_LATER")
        write(self.path("repo/game/scripts/TestHooks.cs"), 'public const string A = "MS2_LATER";\n')
        self.git("commit", "-qam", "later")
        r = self.sign()
        self.assertEqual(0, r.returncode, r.stdout + r.stderr)
        self.assertEqual(3, r.stdout.count(f" against {self.sha}\n"), r.stdout)
        self.git("push", "-q", "origin", "main")
        self.release(dll="our game MS2_LATER")
        self.refused("the linux game has test hooks")

    def test_another_origin_is_not_signed_for(self):
        for url in ("https://example.org/o/r", self.path("github"), "https://github.com/o/r/x"):
            self.git("config", "remote.origin.url", url)
            self.refused("origin is no repository on GitHub")

    def test_the_game_reads_what_is_written_here(self):
        source = read(REPO, "src", "Ms2.Formats", "Update", "SignedUpdate.cs")
        self.assertIn(f'"{update_text.NAME}"', source)
        self.assertIn(f'"{update_text.HEAD}"', source)
        os.makedirs(self.path("work"))
        update_text.keys(os.path.join(REPO, "src", "Ms2.Formats", "Update", "UpdateKeys.cs"), self.path("work"))
        for name in ("key-1.pem", "key-2.pem"):
            self.assertIn("P-256", subprocess.run(["openssl", "pkey", "-pubin", "-in", self.path("work", name), "-noout", "-text"], check=True, capture_output=True, text=True).stdout)


class PublishTest(Case):
    """tools/release/publish.sh with a stand-in gh."""
    SCRIPTS = ("copy-game-files.bat", "copy-game-files.sh")
    GH = r"""#!/bin/bash
case "$1 $2" in
  "release view") cat "$LISTS/$([[ " $* " = *" --json assets "* ]] && echo "assets-$3" || echo out)" 2> /dev/null ;;
  "release list") [[ " $* " = *" select(.isDraft) "* ]] && { cat "$LISTS/drafts" 2> /dev/null; exit 0; }
    [[ " $* " = *" --exclude-drafts "* ]] || cat "$LISTS/drafts" 2> /dev/null
    sed 's/^[^ ]*$/2026-01-01 &/' "$LISTS/$([ -e "$LISTS/calls" ] && echo after || echo all)" ;;
  "api repos/o/r/commits/"*) echo x >> "$LISTS/asked"
    if [ "$(wc -l < "$LISTS/asked")" -le "$(cat "$LISTS/offline" 2> /dev/null || echo 0)" ]; then echo "error connecting to api.github.com" >&2; exit 1; fi
    t=${2##*/commits/}; case $t in client-*) grep "^${t#client-}" "$LISTS/commits" ;; *) awk -v t="$t" '$1 == t { print $2; n = 1 } END { exit !n }' "$LISTS/tags" ;; esac || { echo "gh: No commit found for SHA (HTTP 422)" >&2; exit 1; } ;;
  "api "*) exit 1 ;;
  *) echo "gh $*" >> "$LISTS/calls" ;;
esac
"""

    def setUp(self):
        super().setUp()
        os.makedirs(self.path("repo/tools/release"))
        os.makedirs(self.path("repo/tools/android"))
        for name in ("publish.sh", "package.py", "package-check.py", "package-tool.py", "release_name.py", "update_pack.py"):
            shutil.copy(os.path.join(HERE, name), self.path("repo/tools/release"))
        for name in self.SCRIPTS:
            shutil.copy(os.path.join(REPO, "tools", "android", name), self.path("repo/tools/android"))
        write(self.path("repo/engine/release.txt"), "repository https://github.com/o/engine\ntag 4.8-stable-ms20\n")
        self.version("0.826", "client")
        self.git("init", "-q")
        self.git("add", "-A")
        self.git("commit", "-qm", "first")
        self.sha = self.git("rev-parse", "HEAD")
        self.name = f"MS2Godot-{self.sha[:9]}-"
        write(self.path("tags"), "")
        write(self.path("bin/gh"), self.GH, 0o755)
        write(self.path("bin/sleep"), "#!/bin/bash\n", 0o755)
        write(self.path("all"), "")
        write(self.path("commits"), "")
        write(self.path("after"), "".join(f"client-{i}00000000\n" for i in range(1, 8)))
        for a in ("linux-x86_64.tar.xz", "windows-x86_64.zip"):
            write(self.path("dist", self.name + a), a)

    def version(self, number, form):
        write(self.path("repo/tools/release/version.txt"), f"number {number}\ntag {form}\n")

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
        write(self.path("repo/docs/whats-new.txt"), "# how to write\n[2026-03-01]\nen: third\nko: \\uc138\n\n[2026-02-01]\nen: second\nko: b\n[2026-01-01]\nen: first\nko: a\n")
        _, notes, _ = self.publish()
        self.assertTrue(notes.endswith("\n<!-- whats-new\n[2026-03-01]\nen: third\nko: \\uc138\n[2026-02-01]\nen: second\nko: b\n-->\n"), notes)
        long = "".join(f"[2026-03-01]\n" if i == 0 else f"en: {i} {'x' * 150}\nko: {i} {'y' * 150}\n" for i in range(60))
        write(self.path("repo/docs/whats-new.txt"), long)
        _, notes, _ = self.publish()
        hidden = notes[notes.index("<!-- whats-new\n"):]
        self.assertLess(len(hidden), 7500)
        self.assertGreater(len(hidden), 6500)
        self.assertTrue(hidden.endswith("y\n-->\n"))    # whole pairs
        for bad in ("en: a --> b", "en: <b>"):
            write(self.path("repo/docs/whats-new.txt"), f"[2026-03-01]\n{bad}\nko: a\n")
            self.assertNotIn("whats-new", self.publish()[1])

    def test_the_text_of_a_release_stays_small(self):
        """The games from before the Update button read ten releases at once and find no update when that is more than 256 KB."""
        first = self.sha
        write(self.path("dist", self.name + "android-arm64.apk"), "apk")
        write(self.path("repo/docs/whats-new.txt"), "[2026-03-01]\n" + "".join(f"en: {i} {'x' * 150}\nko: {i} {chr(92) + 'uc138'} {'y' * 150}\n" for i in range(60)))
        self.version("0.827", "client")
        self.git("add", "-A")
        for i in range(120):
            self.git("commit", "-q", "--allow-empty", "-m", f"{i} \"{'w' * 100}\"")
        self.sha = self.git("rev-parse", "HEAD")
        for a in ("linux-x86_64.tar.xz", "windows-x86_64.zip", "android-arm64.apk"):
            write(self.path("dist", f"MS2Godot-{self.sha[:9]}-{a}"), a)
        self.is_out(self.by_commit(first))
        _, notes, _ = self.publish()
        size = len(json.dumps(notes))
        self.assertLess(size, 13500)
        self.assertGreater(size, 13000)
        self.assertLess(7 * (17000 + 13500) + 3 * 15200, 256 * 1024)
        listed = re.findall(r'(?m)^- [0-9a-f]{7,} ([0-9]+) "w+"$', notes)
        self.assertEqual([str(119 - i) for i in range(len(listed))], listed)     # the newest, each whole
        self.assertIn("## Changes since 0.826 (120 commits)\n\n- ", notes)
        self.assertIn(f"\n- ... and {120 - len(listed)} more: [full list](https://github.com/o/r/compare/{first}...{self.sha})\n\n<!-- whats-new\n", notes)
        self.assertTrue(notes.endswith("\n-->\n"))

    def tool_tree(self):
        test_package_tool.tree(self.path("repo"))
        self.git("add", "-A")
        self.numbered("0.827")

    def test_the_server_data_tool_goes_out_beside_the_client(self):
        self.tool_tree()
        for p in ("linux", "windows"):
            test_package_tool.packed(self.path("repo"), self.path("dist"), p, self.sha)
        calls, notes, sums = self.publish()
        for name in ("server-data-0.827-linux-x86_64.tar.xz", "server-data-0.827-windows-x86_64.zip"):
            self.assertIn(f"/dist/{name} ", calls[0])
            self.assertIn(f"{sha256(self.path('dist', name))}  {name}\n", sums)
        self.assertEqual(1, notes.count("`server-data-0.827-...`"))

    def test_a_server_data_tool_that_is_missing_or_wrong_stops_no_release(self):
        self.tool_tree()
        good = os.path.basename(test_package_tool.packed(self.path("repo"), self.path("dist"), "windows", self.sha))
        write(self.path("dist/server-data-0.827-linux-x86_64.tar.xz"), "broken")
        write(self.path("dist/server-data-0.826-windows-x86_64.zip"), "another one's")
        calls, notes, sums = self.publish()
        self.assertEqual(["server-data-0.827-windows-x86_64.zip"], re.findall(r"  (server-data\S+)", sums))
        self.assertEqual([good], re.findall(r"/dist/(server-data\S+)", calls[0]))
        self.assertIn("MS2Godot-0.827-linux-x86_64.tar.xz", sums)
        os.remove(self.path("calls"))
        os.remove(self.path("dist", good))
        calls, notes, sums = self.publish()
        self.assertNotIn("server-data", calls[0] + notes + sums)
        self.assertIn("gh release create version-0.827 ", calls[0])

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

    def test_a_commit_with_an_earlier_time_publishes_nothing(self):
        """Made on another clock: the games of the release that is out would never be offered it."""
        first = self.sha
        self.clock -= 3600
        self.numbered("0.827", "client")
        self.is_out(self.by_commit(first))
        self.assertIn("make a new commit", self.publishes_nothing(1))

    def test_a_late_run_of_an_older_commit_publishes_nothing(self):
        """Its APK has a lower version code than the one that is out: Android refuses it."""
        self.git("commit", "-q", "--allow-empty", "-m", "newer")
        self.out_already(self.git("rev-parse", "HEAD"))
        self.assertIn("is a build of a newer commit", self.publishes_nothing(0))

    def test_a_second_run_of_a_commit_publishes_nothing(self):
        write(self.path("out"), "false\n")
        self.assertIn("is already published", self.publishes_nothing(0))
        # so a signature that was added to the release stays; nothing here or in the workflow knows of one
        for script in ("tools/release/publish.sh", ".github/workflows/client.yml"):
            self.assertNotIn("--clobber", read(REPO, script))
            self.assertNotIn("release upload", read(REPO, script))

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
        self.numbered("0.827", "client")
        self.out_already(old)
        calls, notes, _ = self.publish()
        self.assertIn(f"gh release create client-{self.sha[:9]} ", calls[0])
        self.assertIn("## Changes since 0.826 (1 commits)", notes)

    # --- releases with numbers

    def numbered(self, number, form="version", name=None):
        """The build is one of a new commit, which has this number."""
        self.version(number, form)
        self.git("commit", "-qam", number)
        self.sha = self.git("rev-parse", "HEAD")
        for a in ("linux-x86_64.tar.xz", "windows-x86_64.zip"):
            write(self.path("dist", f"MS2Godot-{name or (number if form == 'version' else self.sha[:9])}-{a}"), a)
        return self.sha

    def is_out(self, *releases):
        """(tag, commit) of the releases that are out, the newest first; those named by their commit are signed."""
        write(self.path("all"), "".join(t + "\n" for t, _ in releases))
        write(self.path("commits"), "".join(c + "\n" for t, c in releases if t.startswith("client-")))
        write(self.path("tags"), "".join(f"{t} {c}\n" for t, c in releases))
        for t, _ in releases:
            write(self.path("assets-" + t), "MS2Godot-update.txt\nSHA256SUMS.txt\n")

    def by_commit(self, sha):
        return ("client-" + sha[:9], sha)

    def test_the_title_and_the_notes_name_the_number_and_the_commit(self):
        calls, notes, _ = self.publish()
        self.assertRegex(calls[0], r" --title MS2Godot 0\.826 \([A-Z][a-z]+ [0-9]+, 20[0-9]{2}\) ")
        self.assertIn(f"MS2Godot 0.826, a test build of the client at commit [{self.sha[:9]}]", notes)

    def test_a_release_named_by_its_number(self):
        first = self.sha
        sha = self.numbered("0.827")
        write(self.path("dist", f"MS2Godot-{sha[:9]}-android-arm64.apk"), "apk")     # as the signing job names it
        self.is_out(self.by_commit(first))
        write(self.path("after"), f"version-0.827\nclient-{first[:9]}\n")
        calls, notes, sums = self.publish()
        self.assertEqual(1, len(calls))
        self.assertIn(f"gh release create version-0.827 --repo o/r --target {sha} ", calls[0])
        self.assertIn(" --title MS2Godot 0.827 (", calls[0])
        for a in ("linux-x86_64.tar.xz", "windows-x86_64.zip", "android-arm64.apk"):
            self.assertIn(f"  MS2Godot-0.827-{a}\n", sums)
            self.assertIn(f"/MS2Godot-0.827-{a} ", calls[0])
        self.assertIn("`MS2Godot-0.827-android-arm64.apk`", notes)
        self.assertIn("## Changes since 0.826 (1 commits)", notes)

    def test_two_commits_never_get_one_number(self):
        """Two pushes shortly after one another, the second without raising it."""
        first = self.sha
        second = self.numbered("0.827")
        self.is_out(("version-0.827", second), self.by_commit(first))
        self.git("commit", "-q", "--allow-empty", "-m", "pushed right after")
        self.sha = self.git("rev-parse", "HEAD")
        self.assertIn("version-0.827 is on another commit", self.publishes_nothing(1))
        self.numbered("0.826")
        self.assertIn("version-0.827 is out as 0.827, and this client is 0.826: raise the number", self.publishes_nothing(1))

    def test_two_commits_never_get_one_number_when_the_tag_is_the_commit(self):
        self.is_out(self.by_commit(self.sha))
        self.next_commit()
        self.assertIn("is out as 0.826, and this client is 0.826: raise the number", self.publishes_nothing(1))

    def test_a_build_that_was_never_published_took_no_number(self):
        """Its workflow failed: the next one passes with a raised number and with the same one."""
        first = self.sha
        self.numbered("0.827")
        self.is_out(self.by_commit(first))
        self.next_commit()
        for a in ("linux-x86_64.tar.xz", "windows-x86_64.zip"):
            write(self.path("dist", f"MS2Godot-0.827-{a}"), a)
        calls, notes, _ = self.publish()
        self.assertIn(f"gh release create version-0.827 --repo o/r --target {self.sha} ", calls[0])
        self.assertIn("## Changes since 0.826 (2 commits)", notes)
        os.remove(self.path("calls"))
        self.numbered("0.828")
        calls, notes, _ = self.publish()
        self.assertIn("gh release create version-0.828 ", calls[0])
        self.assertIn("## Changes since 0.826 (3 commits)", notes)

    def test_a_second_run_of_a_number_publishes_nothing(self):
        first = self.sha
        self.is_out(("version-0.827", self.numbered("0.827")), self.by_commit(first))
        write(self.path("out"), "false\n")
        self.assertIn("version-0.827 is already published", self.publishes_nothing(0))

    def test_a_tag_that_leads_to_another_commit_is_not_taken(self):
        """GitHub would put the release on it."""
        first = self.sha
        self.numbered("0.827")
        self.is_out(self.by_commit(first))
        write(self.path("tags"), f"version-0.827 {first}\n")
        self.assertIn("The tag version-0.827 is on another commit", self.publishes_nothing(1))

    def test_the_way_over_for_the_games_from_before_the_numbers_stays(self):
        """They see only client-<commit>: the newest one of these is never deleted, however many come after it."""
        bridge = self.sha
        sha = self.numbered("0.840")
        self.is_out(self.by_commit(bridge))
        write(self.path("after"), "".join(f"version-0.{n}\n" for n in range(840, 832, -1)) + f"client-{bridge[:9]}\nclient-100000000\nengine-4.8-stable-ms19\n")
        calls, _, _ = self.publish()
        self.assertIn(f" --target {sha} ", calls[0])
        self.assertEqual(["version-0.835", "version-0.834", "version-0.833", "client-100000000"], [c.split()[3] for c in calls[1:]])

    def test_the_way_over_is_there_before_a_number_is_a_tag(self):
        """The newest release those games see must know the numbers, and be one they install."""
        self.git("rm", "-q", "--cached", "tools/release/version.txt")
        self.git("commit", "-qm", "as before the numbers")
        before = self.git("rev-parse", "HEAD")
        self.git("add", "tools/release/version.txt")
        bridge = self.numbered("0.828", "client")
        self.numbered("0.829")
        self.is_out(self.by_commit(before))
        self.assertIn("does not know the numbers", self.publishes_nothing(1))
        self.is_out(self.by_commit(bridge), self.by_commit(before))
        write(self.path("assets-client-" + bridge[:9]), "SHA256SUMS.txt\n")
        self.assertIn("is not signed", self.publishes_nothing(1))
        os.remove(self.path("assets-client-" + bridge[:9]))
        self.assertIn("cannot be read", self.publishes_nothing(1))
        self.is_out(self.by_commit(bridge), self.by_commit(before))
        self.assertIn("gh release create version-0.829 ", self.publish()[0][0])

    def test_a_lost_way_over_is_reported(self):
        """Its tag was deleted, so GitHub made the release a draft. The new release goes out: it takes nothing from the games before the numbers."""
        bridge = self.sha
        self.numbered("0.829")
        self.is_out(("version-0.827", "1" * 40))
        write(self.path("commits"), "")

        def run():
            r = self.run_script(self.path("repo/tools/release/publish.sh"), self.path("dist"), PATH=self.path("bin") + ":" + os.environ["PATH"],
                                LISTS=self.tmp, SHA=self.sha, GITHUB_REPOSITORY="o/r")
            self.assertEqual(0, r.returncode, r.stdout + r.stderr)
            self.assertIn("gh release create version-0.829 ", read(self.path("calls")))
            os.remove(self.path("calls"))
            return r.stdout
        write(self.path("tags"), "")
        write(self.path("drafts"), "engine-4.8-stable-ms20\nversion-0.828\n")
        self.assertNotIn("::error", run())
        write(self.path("drafts"), f"client-{bridge[:9]}\n")
        self.assertIn(f"::error title=Client::client-{bridge[:9]} is a draft now", run())
        self.is_out(self.by_commit(bridge))
        self.assertNotIn("::error", run())

    def test_a_repository_without_older_releases_starts_with_numbers(self):
        self.numbered("0.829")
        self.assertIn("gh release create version-0.829 ", self.publish()[0][0])

    def test_the_games_from_before_the_numbers_get_notes_they_can_read(self):
        """They stop at a heading that is no date, so the release has no notes for the banner then. It goes out all the same: a second
        way over may be needed when the headings are numbers already."""
        notes = "[2026-03-01]\nen: a\nko: b\n[{}]\nen: a\nko: b\n[0.1]\nen: a\nko: b\n"
        for bad in ("0.827", "2026-02-01.1", "2026-02-01 2"):
            write(self.path("repo/docs/whats-new.txt"), notes.format(bad))
            r = self.run_script(self.path("repo/tools/release/publish.sh"), self.path("dist"), PATH=self.path("bin") + ":" + os.environ["PATH"],
                                LISTS=self.tmp, SHA=self.sha, GITHUB_REPOSITORY="o/r")
            self.assertEqual(0, r.returncode, r.stdout + r.stderr)
            self.assertIn("read only dates", r.stdout)
            self.assertNotIn("whats-new", read(self.path("dist/notes.md")))
            os.remove(self.path("calls"))
        write(self.path("repo/docs/whats-new.txt"), notes.format("2026-02-01.2"))
        self.assertIn("[2026-02-01.2]\n", self.publish()[1])
        os.remove(self.path("calls"))
        write(self.path("repo/docs/whats-new.txt"), notes.format("0.827"))
        self.numbered("0.827")
        self.assertIn("[0.827]\n", self.publish()[1])     # they do not look at this release

    def warned(self, others, day="2026-01-02"):
        if os.path.exists(self.path("calls")):
            os.remove(self.path("calls"))
        write(self.path("after"), "2026-02-01 version-0.827\n" + "".join(f"{day} engine-4.8-stable-ms{n}\n" for n in range(others)) +
              f"2026-01-02 client-{self.bridge[:9]}\n2026-01-01 satori-1\n")
        r = self.run_script(self.path("repo/tools/release/publish.sh"), self.path("dist"), PATH=self.path("bin") + ":" + os.environ["PATH"],
                            LISTS=self.tmp, SHA=self.sha, GITHUB_REPOSITORY="o/r")
        self.assertEqual(0, r.returncode, r.stdout + r.stderr)
        return "::warning title=Client::" in r.stdout

    def test_the_way_over_stays_within_what_those_games_read(self):
        """They read 100 releases. The page orders those of one day by their names, so all of its day count."""
        self.bridge = self.sha
        self.numbered("0.827")
        self.is_out(self.by_commit(self.bridge))
        self.assertFalse(self.warned(78))
        self.assertTrue(self.warned(79))      # the new one is the 80th
        self.assertFalse(self.warned(90, day="2026-01-01"))

    def test_the_workflow_asks_before_it_builds(self):
        first = self.sha

        def ask(rc):
            r = self.run_script(self.path("repo/tools/release/publish.sh"), "check", PATH=self.path("bin") + ":" + os.environ["PATH"],
                                LISTS=self.tmp, SHA=self.sha, GITHUB_REPOSITORY="o/r", TMPDIR=self.path("dist"))
            self.assertEqual(rc, r.returncode, r.stdout + r.stderr)
            self.assertFalse(os.path.exists(self.path("calls")))
            self.assertEqual(before, sorted(os.listdir(self.path("dist"))))
            return r.stdout
        before = sorted(os.listdir(self.path("dist")))
        self.assertIn(f"client-{first[:9]} (MS2Godot 0.826 (", ask(0))
        self.is_out(self.by_commit(first))
        self.next_commit()
        before = sorted(os.listdir(self.path("dist")))
        self.assertIn("raise the number", ask(1))
        self.numbered("0.827")
        before = sorted(os.listdir(self.path("dist")))
        self.assertIn("version-0.827 (MS2Godot 0.827 (", ask(0))

    def test_the_client_is_the_latest_release_and_no_engine_release_is(self):
        """.../releases/latest is the page players are given; GitHub never leads it to a pre-release."""
        calls, notes, _ = self.publish()
        self.assertIn(" --prerelease=false --latest ", calls[0])
        self.assertFalse([c for c in calls if "engine-" in c.split("--notes-file")[0]])
        self.assertNotIn("pre-release", notes)
        self.assertIn("(https://github.com/o/engine/releases/tag/4.8-stable-ms20)", notes)
        self.assertNotIn("gh release", read(REPO, ".github", "workflows", "engine.yml"))    # they are on the fork's page

    def test_the_newest_five_are_kept(self):
        write(self.path("dist", self.name + "android-arm64.apk"), "apk")
        calls, _, _ = self.publish()
        self.assertEqual([f"gh release delete client-{i}00000000 --repo o/r --cleanup-tag --yes" for i in (5, 6, 7)], calls[1:])


class DocsTest(unittest.TestCase):
    def test_the_sections_the_scripts_name_are_there(self):
        page = read(REPO, "docs", "client-builds.md")
        named = [(f, m) for f in sorted(os.listdir(HERE)) if f.endswith(".sh")
                 for m in re.findall(r'docs/client-builds\.md[ ,(\\]+"([^"\\]+)', read(HERE, f))]
        self.assertIn(("publish.sh", "When a step fails"), named)
        self.assertIn(("sign-update.sh", "The signature"), named)
        for f, section in named + [("the page itself", "The steps of a release")]:
            self.assertRegex(page, rf"(?m)^##+ {re.escape(section)}$", f)


if __name__ == "__main__":
    unittest.main()
