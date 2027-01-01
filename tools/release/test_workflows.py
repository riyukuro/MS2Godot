#!/usr/bin/env python3
"""Tests of the release rules in .github/workflows, without starting a workflow: python3 tools/release/test_workflows.py

The conditions are read from the workflow files and worked out here for the runs that matter (only the operators and
functions these files use). Standard library only, so CI runs it on the plain runner."""
import hashlib
import os
import re
import subprocess
import sys
import tempfile
import textwrap
import unittest

sys.dont_write_bytecode = True
HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))


def workflow(name):
    with open(os.path.join(REPO, ".github", "workflows", name), encoding="utf-8") as f:
        return f.read()


def block(text, key, indent=0):
    """The lines under `key:` at the given indent."""
    m = re.search(rf"^{' ' * indent}{re.escape(key)}:[^\n]*\n((?:{' ' * (indent + 1)}[^\n]*\n|\s*\n)*)", text, re.M)
    if not m:
        raise AssertionError(f"no {key}: block")
    return m.group(1)


def value(text, key):
    m = re.search(rf"^\s*{re.escape(key)}:\s*(.+?)\s*$", text, re.M)
    if not m:
        raise AssertionError(f"no {key}: line")
    return m.group(1)


def expression(code, context):
    """One Actions expression: && || ! == != ( ) 'text' true false format() cancelled() and names from the context (unknown: '')."""
    out = []
    for m in re.finditer(r"'(?:[^']|'')*'|&&|\|\||==|!=|[!(),]|[A-Za-z_][\w.-]*|\S", code):
        t = m.group()
        if t[0] == "'":
            out.append(repr(t[1:-1].replace("''", "'")))
        elif t in ("&&", "||", "!"):
            out.append({"&&": " and ", "||": " or ", "!": " not "}[t])
        elif t in ("==", "!=", "(", ")", ","):
            out.append(t)
        elif t == "format":
            out.append("FORMAT")
        elif t == "cancelled":
            out.append("CANCELLED")
        elif t in ("true", "false"):
            out.append(t.capitalize())
        elif re.match(r"[A-Za-z_]", t):
            out.append(repr(context.get(t, "")))
        else:
            raise AssertionError(f"{code}: {t} is not known to this test")
    return eval("".join(out), {"__builtins__": {}, "FORMAT": lambda f, *a: f.format(*a),
                                  "CANCELLED": lambda: context.get("cancelled", False)})  # built from the tokens above only


def evaluate(text, context):
    """A workflow value: a single ${{ }} keeps its type, text around one makes a string."""
    whole = re.fullmatch(r"\$\{\{(.*?)\}\}", text)
    if whole:
        return expression(whole.group(1), context)
    if "${{" not in text:
        return {"true": True, "false": False}.get(text, text)
    return re.sub(r"\$\{\{(.*?)\}\}", lambda m: str(expression(m.group(1), context)), text)


class EngineWorkflow(unittest.TestCase):
    PUSH = {"github.event_name": "push", "github.ref": "refs/heads/main", "github.ref_type": "branch"}
    BY_HAND = {**PUSH, "github.event_name": "workflow_dispatch"}

    def stops(self, new, running):
        """Whether the start of one run stops the other."""
        c = block(workflow("engine.yml"), "concurrency")
        group, cancel = value(c, "group"), value(c, "cancel-in-progress")
        new, running = {"github.run_id": "2", **new}, {"github.run_id": "1", **running}
        return evaluate(group, new) == evaluate(group, running) and bool(evaluate(cancel, new))

    def test_nothing_stops_a_build_started_by_hand(self):
        for new in (self.PUSH, self.BY_HAND):
            self.assertFalse(self.stops(new, self.BY_HAND), new)
        self.assertFalse(self.stops(self.BY_HAND, self.PUSH))

    def test_it_releases_nothing(self):
        """engine/publish.py does, with the maintainer's own login: a run has no right to write anywhere."""
        text = workflow("engine.yml")
        self.assertEqual("contents: read", block(text, "permissions").strip())
        self.assertNotRegex(text, r"contents: write|gh release|tags:|release_tag")

    def test_a_push_builds_when_something_the_build_reads_changed(self):
        """And only then: the commit that names a new release in engine/release.txt must not start, or stop, a build."""
        paths = set(re.findall(r'- "([^"]+)"', block(block(block(workflow("engine.yml"), "on"), "push", 2), "paths", 4)))
        with open(os.path.join(REPO, "engine", "build.sh"), encoding="utf-8") as f:
            code = "".join(line for line in f if not line.lstrip().startswith("#"))
        read = {"engine/" + n for n in re.findall(r"\$\{?here\}?\"?/([\w./-]+)", code)}
        self.assertLessEqual({"engine/source.txt", "engine/check-sharp.py"}, read)
        self.assertEqual(set(), read - paths)
        self.assertLessEqual({".github/workflows/engine.yml", "engine/build.sh"}, paths)
        self.assertEqual([], [p for p in paths if not os.path.isfile(os.path.join(REPO, p))])
        self.assertFalse({"engine/release.txt", "engine/fetch.sh", "engine/publish.py"} & paths)

    def test_windows_gets_what_the_linux_editor_knows(self):
        jobs = block(workflow("engine.yml"), "jobs")
        glue = jobs[jobs.index("name: engine-glue"):]
        self.assertIn("/glue/GodotSharp/extension_api.json\n", glue[:glue.index("retention-days")])

    def test_a_newer_push_stops_the_older_build(self):
        self.assertTrue(self.stops(self.PUSH, self.PUSH))

    def test_an_archive_that_cannot_be_made_stops_the_build(self):
        """The steps run without pipefail: "tar ... | xz" would publish an empty archive when a file is missing."""
        text = re.sub(r"\\\n\s*", "", workflow("engine.yml"))
        archives = [line for line in text.splitlines() if re.search(r"\btar\b.*-c|\bzip -r", line)]
        self.assertEqual(len(archives), 6)
        for line in archives:
            self.assertNotRegex(line, r"\|\s*(xz|$)")

    def test_the_compile_cache_goes_with_the_source(self):
        """hashFiles of files that are not there is empty: every engine would then take the same cache and never save a newer one."""
        named = set(re.findall(r"hashFiles\('([^']+)'\)", workflow("engine.yml")))
        self.assertEqual({"engine/source.txt"}, named)
        with open(os.path.join(REPO, "engine", "source.txt"), encoding="utf-8") as f:
            fields = dict(line.split() for line in f if line.strip() and not line.startswith("#"))
        self.assertEqual({"repository", "tag", "commit", "start"}, set(fields))
        self.assertRegex(fields["commit"], r"^[0-9a-f]{40}$")
        self.assertRegex(fields["start"], r"^[0-9a-f]{40}$")

    def test_the_android_template_is_built_beside_linux_and_summed_with_it(self):
        jobs = block(workflow("engine.yml"), "jobs")
        android = block(jobs, "android", 2)
        self.assertNotRegex(android, r"(?m)^    (needs|if):")    # it waits for no job, and a push checks it like the others
        self.assertIn("PLATFORM=android engine/build.sh", android)
        self.assertNotIn("continue-on-error", android)
        self.assertEqual("[linux, windows, android]", value(block(jobs, "sums", 2), "needs"))
        # SHA256SUMS.txt takes every archive by these names, and engine/publish.py the files it names
        names = set(re.findall(r"dist/(godot-4\.8-stable-ms2-\S*android\S*)", android))
        self.assertLessEqual({"godot-4.8-stable-ms2-android-arm64.tar.xz", "godot-4.8-stable-ms2-symbols-android-arm64.tar.xz"}, names)
        self.assertIn("sha256sum godot-4.8-stable-ms2-*.tar.xz godot-4.8-stable-ms2-*.zip > SHA256SUMS.txt", block(jobs, "sums", 2))


class Shell(unittest.TestCase):
    def test_no_text_from_outside_becomes_part_of_a_command(self):
        """GitHub puts the value of ${{ }} into the shell's own text: a branch name or a commit message there would run as code. Only
        what the workflow itself sets may stand in a command; everything else comes as an environment variable."""
        own = r"matrix\.\w+( == 'windows' && 'win-x64' \|\| 'linux-x64')?|steps\.\w+\.outputs\.\w+|env\.\w+"
        seen = 0
        for name in sorted(os.listdir(os.path.join(REPO, ".github", "workflows"))):
            text = workflow(name)
            for m in re.finditer(r"^( +)(- )?run: *(\|\n((\1 +(  )?[^\n]*)?\n)*|[^\n]*\n)", text, re.M):
                seen += 1
                for x in re.findall(r"\$\{\{\s*(.*?)\s*\}\}", m[0]):
                    self.assertRegex(x, rf"^({own})$", f"{name}: {m[0][:80]}")
        self.assertGreater(seen, 40)
        self.assertNotIn("pull_request_target", "".join(workflow(n) for n in os.listdir(os.path.join(REPO, ".github", "workflows"))))


class ClientWorkflow(unittest.TestCase):
    """A client release by hand needs a passed CI run of its commit."""
    SHA = "0123456789abcdef0123456789abcdef01234567"
    # answers like GitHub: how many runs of FAKE_SHA passed on a push to main, or an error
    GH = """#!/bin/bash
[ "$FAKE" != down ] || { echo "HTTP 502" >&2; exit 1; }
[ "$1 $3 $4" = "api --jq .total_count" ] || { echo "unexpected: $*" >&2; exit 2; }
case "$2" in
  "repos/o/r/actions/workflows/ci.yml/runs?head_sha=$FAKE_SHA&event=push&branch=main&status=success") echo "$FAKE" ;;
  *) echo 0 ;;
esac
"""

    def setUp(self):
        jobs = block(workflow("client.yml"), "jobs")
        self.release, self.ci = block(jobs, "release", 2), block(jobs, "ci", 2)

    def steps(self, job):
        return re.split(r"^      - ", block(job, "steps", 4), flags=re.M)[1:]

    def release_step(self, **env):
        """Runs the shell of the ci job's step with a stand-in gh; the exit code and the output."""
        step = [s for s in self.steps(self.ci) if s.startswith("name: CI passed\n")]
        self.assertEqual(1, len(step), "the ci job checks CI")
        with tempfile.TemporaryDirectory() as d:
            with open(os.path.join(d, "gh"), "w", encoding="utf-8") as f:
                f.write(self.GH)
            os.chmod(os.path.join(d, "gh"), 0o755)
            r = subprocess.run(["bash", "-e", "-c", value(step[0], "run")], cwd=REPO, capture_output=True, text=True, env={
                "PATH": d + os.pathsep + os.environ["PATH"], "GITHUB_REPOSITORY": "o/r", "SHA": self.SHA, "FAKE_SHA": self.SHA, **env})
        return r.returncode, r.stdout + r.stderr

    def test_a_release_by_hand_checks_ci_before_it_publishes(self):
        """In a job of its own, which signing waits for too (AndroidWorkflow)."""
        check = [s for s in self.steps(self.ci) if "run: tools/release/ci-passed.sh" in s]
        publish = [s for s in self.steps(self.release) if "tools/release/publish.sh" in s]
        self.assertEqual((1, 1), (len(check), len(publish)))
        self.assertIn("ci", value(self.release, "needs").strip("[]").split(", "))
        self.assertIn("needs.ci.result == 'success'", self.release)
        self.assertTrue(evaluate("${{" + value(check[0], "if") + "}}", {"github.event_name": "workflow_dispatch"}))
        self.assertNotIn("continue-on-error", self.ci)
        self.assertNotIn("if:", publish[0])    # an if: with always() would publish after a failed step

    def test_the_publish_input_names_the_ci_condition(self):
        publish = block(block(block(block(workflow("client.yml"), "on"), "workflow_dispatch", 2), "inputs", 4), "publish", 6)
        self.assertIn("if CI passed for the commit", value(publish, "description"))

    def test_each_job_has_only_the_rights_it_needs(self):
        rights = lambda job: sorted(re.findall(r"^      (\w+: \w+)", block(job, "permissions", 4), re.M))
        self.assertEqual(["actions: read", "contents: read"], rights(self.ci))
        self.assertEqual(["contents: write"], rights(self.release))
        self.assertEqual("contents: read", block(workflow("client.yml"), "permissions").strip())

    def test_the_server_data_tool_holds_up_no_client(self):
        steps = self.steps(block(block(workflow("client.yml"), "jobs"), "export", 2))
        names = [value(s, "name") if s.startswith("name:") else s.split("\n")[0] for s in steps]
        at = names.index("Server data tool")
        self.assertEqual("Package check", names[at - 1])
        self.assertTrue(names[at + 1].startswith("uses: actions/upload-artifact@"), names[at + 1])      # it takes dist/ with the tool in it
        self.assertIn("continue-on-error: true", steps[at])
        self.assertRegex(steps[at], r"timeout-minutes: [0-9]+\n")
        script = textwrap.dedent(steps[at].split("run: |\n")[1]).replace("${{ matrix.platform }}", "linux")
        with tempfile.TemporaryDirectory() as d:
            for rc in (0, 1):
                with open(os.path.join(d, "python"), "w", encoding="utf-8") as f:
                    f.write(f"#!/bin/bash\necho \"$*\"\nexit {rc}\n")
                os.chmod(os.path.join(d, "python"), 0o755)
                r = subprocess.run(["bash", "-e", "-c", script], capture_output=True, text=True,
                                   env={"PATH": d + os.pathsep + os.environ["PATH"], "SHA": self.SHA})
                self.assertEqual(0, r.returncode, r.stderr)
                self.assertIn(f"-I tools/release/package-tool.py make linux dist {self.SHA}\n", r.stdout)
                self.assertEqual(rc == 1, "::warning" in r.stdout)

    def test_the_named_workflow_exists_and_runs_on_main(self):
        self.assertIn("branches: [main]", block(block(workflow("ci.yml"), "on"), "push", 2))

    def test_passed_ci_lets_the_release_go_on(self):
        rc, out = self.release_step(FAKE="1")
        self.assertEqual((0, f"CI passed on {self.SHA}\n"), (rc, out))

    def test_no_passed_ci_run_stops_the_release(self):
        for env in ({"FAKE": "0"}, {"FAKE": ""}, {"FAKE": "null"}, {"FAKE": "down"}, {"FAKE": "1", "FAKE_SHA": "f" * 40},
                    {"FAKE": "1", "SHA": self.SHA[:9]}):
            with self.subTest(env=env):
                rc, out = self.release_step(**env)
                self.assertEqual(1, rc, out)


class AndroidWorkflow(unittest.TestCase):
    """The APK is optional for a release, and the signing key is only within reach of a run that publishes from main."""
    MAIN = "refs/heads/main"
    BY_HAND = {"github.event_name": "workflow_dispatch", "github.ref": MAIN, "inputs.publish": True}
    TRIAL = {**BY_HAND, "inputs.publish": False}
    AFTER_CI = {"github.event_name": "workflow_run", "github.ref": MAIN, "vars.CLIENT_AUTO_PUBLISH": "true",
                "github.repository": "o/r", "github.event.workflow_run.conclusion": "success", "github.event.workflow_run.event": "push",
                "github.event.workflow_run.head_branch": "main", "github.event.workflow_run.head_repository.full_name": "o/r"}
    MADE = {"needs.export.result": "success", "needs.ci.result": "success", "needs.android.outputs.made": "true"}
    HOSTED = r"actions/[\w-]+@[0-9a-f]{40}\s+# v\d+\.\d+\.\d+"

    def setUp(self):
        self.text = workflow("client.yml")
        self.jobs = {n: block(block(self.text, "jobs"), n, 2) for n in ("version", "export", "android", "ci", "sign", "release")}

    def runs(self, job, *contexts):
        m = re.search(r"^    if: >-\n((?:      [^\n]*\n)+)", self.jobs[job], re.M)
        return bool(expression(m.group(1), {k: v for c in contexts for k, v in c.items()}))

    def steps(self, job):
        return re.split(r"^      - ", block(self.jobs[job], "steps", 4), flags=re.M)[1:]

    def test_only_a_run_that_publishes_from_main_reaches_the_key(self):
        for run in (self.BY_HAND, self.AFTER_CI):
            for job in ("ci", "sign", "release"):
                self.assertTrue(self.runs(job, run, self.MADE), (job, run))
        for name, run in {"a trial": self.TRIAL, "another branch": {**self.BY_HAND, "github.ref": "refs/heads/x"},
                          "automatic publishing off": {**self.AFTER_CI, "vars.CLIENT_AUTO_PUBLISH": ""},
                          "failed CI": {**self.AFTER_CI, "github.event.workflow_run.conclusion": "failure"},
                          "a pull request": {**self.BY_HAND, "github.event_name": "pull_request"},
                          "a push": {**self.BY_HAND, "github.event_name": "push"}}.items():
            with self.subTest(name):
                for job in ("ci", "sign", "release"):
                    self.assertFalse(self.runs(job, run, self.MADE), job)
        self.assertNotIn("pull_request", block(self.text, "on"))
        for other in (n for n in os.listdir(os.path.join(REPO, ".github", "workflows")) if n != "client.yml"):
            self.assertNotRegex(workflow(other), r"android-signing|secrets\.ANDROID", other)

    def test_a_ci_run_of_a_pull_request_or_a_fork_makes_no_apk(self):
        for change in ({"github.event.workflow_run.event": "pull_request"}, {"github.event.workflow_run.head_branch": "x"},
                       {"github.event.workflow_run.head_repository.full_name": "other/r"}):
            for job in ("export", "android", "sign"):   # sign by itself too: GitHub counts such a run as one of main
                self.assertFalse(self.runs(job, self.AFTER_CI, self.MADE, change), (job, change))
        for run in (self.BY_HAND, self.TRIAL, self.AFTER_CI):
            for job in ("export", "android"):
                self.assertTrue(self.runs(job, run), (job, run))

    def test_a_missing_apk_does_not_stop_linux_and_windows(self):
        for result in ({"needs.android.outputs.made": "false"}, {"needs.android.outputs.made": ""}, {"needs.sign.result": "failure"},
                       {"needs.android.result": "failure", "needs.sign.result": "skipped"}):
            self.assertTrue(self.runs("release", self.BY_HAND, self.MADE, result), result)
        self.assertFalse(self.runs("sign", self.BY_HAND, self.MADE, {"needs.android.outputs.made": "false"}))
        for stop in ({"needs.export.result": "failure"}, {"needs.export.result": "skipped"}, {"needs.ci.result": "failure"},
                     {"needs.ci.result": "skipped"}, {"cancelled": True}):
            self.assertFalse(self.runs("release", self.BY_HAND, self.MADE, stop), stop)
        self.assertEqual("[export, ci, android, sign]", value(self.jobs["release"], "needs"))
        self.assertEqual("version", value(self.jobs["export"], "needs"))
        self.assertEqual("version", value(self.jobs["android"], "needs"))

    def test_nothing_is_signed_for_a_release_that_does_not_come(self):
        """A signed APK stays with the run for two weeks: none of a commit CI refused, none when Linux or Windows failed."""
        self.assertEqual("export", value(self.jobs["ci"], "needs"))
        self.assertEqual("[android, ci]", value(self.jobs["sign"], "needs"))
        for job in ("ci", "sign"):   # without such a function a job runs only after everything it needs has passed
            self.assertNotRegex(self.jobs[job], r"always\(\)|cancelled\(\)|failure\(\)")
        for result in ("failure", "skipped", "cancelled", ""):
            self.assertFalse(self.runs("sign", self.BY_HAND, self.MADE, {"needs.ci.result": result}), result)

    def test_a_run_that_publishes_asks_first_whether_it_may(self):
        """The builds wait for the answer, and it needs no right to change anything."""
        job, steps = self.jobs["version"], self.steps("version")
        self.assertNotRegex(job, r"(?m)^    (needs|permissions|environment):|secrets\.")
        self.assertIn("fetch-depth: 0", steps[0])
        ask = [s for s in steps if "tools/release/publish.sh check" in s]
        self.assertEqual(1, len(ask))
        m = re.search(r"^        if: >-\n((?:          [^\n]*\n)+)", ask[0], re.M)
        for run in (self.BY_HAND, self.AFTER_CI, self.TRIAL):
            self.assertTrue(self.runs("version", run))
            self.assertEqual(self.runs("ci", run), bool(expression(m[1], run)))
        for n in ("version", "export", "android"):
            self.assertEqual(self.jobs["version"].split("    if: >-\n")[1].split("    runs-on:")[0].split("    strategy:")[0],
                             self.jobs[n].split("    if: >-\n")[1].split("    runs-on:")[0].split("    strategy:")[0])

    def test_an_android_step_that_hangs_fails_before_its_job_is_cancelled(self):
        for job, names in (("android", ("Engine", "Android tools", "Export")), ("sign", ("Sign",))):
            limits = []
            for name in names:
                step = [s for s in self.steps(job) if s.startswith(f"name: {name}\n")]
                self.assertEqual(1, len(step), name)
                limits.append(int(value(step[0], "timeout-minutes")))
            self.assertLess(sum(limits), int(re.search(r"^    timeout-minutes: (\d+)$", self.jobs[job], re.M)[1]))

    def test_every_action_of_the_client_workflow_is_pinned(self):
        uses = re.findall(r"uses: (.*)", self.text)
        self.assertGreater(len(uses), 10)
        for u in uses:
            self.assertRegex(u, rf"^{self.HOSTED}$")

    def test_the_apk_that_is_signed_is_the_one_that_was_checked(self):
        """The shell of both jobs, with a stand-in check: the hash goes from one to the other."""
        self.assertEqual("${{ steps.check.outputs.sha256 }}", value(block(self.jobs["android"], "outputs", 4), "sha256"))
        check = next(s for s in self.steps("android") if "id: check\n" in s)
        steps = self.steps("sign")
        take = [i for i, s in enumerate(steps) if "UNSIGNED: ${{ needs.android.outputs.sha256 }}\n" in s]
        self.assertEqual(1, len(take))
        self.assertLess(take[0], next(i for i, s in enumerate(steps) if "secrets." in s))
        run = lambda s: value(s, "run") if "run: |" not in s else re.sub(r"(?m)^          ", "", s.split("run: |\n", 1)[1])
        name = "MS2Godot-012345678-android-arm64-unsigned.apk"
        with tempfile.TemporaryDirectory() as d:
            for folder in ("bin", "dist", "unsigned"):
                os.mkdir(os.path.join(d, folder))
            out, python = os.path.join(d, "out"), os.path.join(d, "bin", "python")
            for path in (os.path.join(d, "dist", name), os.path.join(d, "unsigned", name)):
                with open(path, "w") as f:
                    f.write("apk")
            env = {"PATH": os.path.join(d, "bin") + os.pathsep + os.environ["PATH"], "SHA": "0123456789abcdef", "GITHUB_OUTPUT": out, "RUNNER_TEMP": d}
            sh = lambda code, **more: subprocess.run(["bash", "-e", "-c", code], cwd=d, capture_output=True, text=True, env={**env, **more}).returncode
            for rc in (1, 0):
                with open(python, "w") as f:
                    f.write(f"#!/bin/sh\nexit {rc}\n")
                os.chmod(python, 0o755)
                self.assertEqual(rc, sh(run(check)))
                self.assertEqual(rc == 0, os.path.exists(out))
            with open(out) as f:
                digest = f.read().strip().removeprefix("sha256=")
            self.assertEqual(hashlib.sha256(b"apk").hexdigest(), digest)
            self.assertEqual(0, sh(run(steps[take[0]]), UNSIGNED=digest))
            for other in ("0" * 64, ""):
                self.assertNotEqual(0, sh(run(steps[take[0]]), UNSIGNED=other))

    def test_an_engine_release_without_a_template_skips_the_apk(self):
        """The step's own shell, on an engine/release.txt with and without an android line."""
        steps = self.steps("android")
        i = [i for i, s in enumerate(steps) if "id: template" in s]
        self.assertEqual(1, len(i))
        code = re.sub(r"(?m)^          ", "", steps[i[0]].split("run: |\n", 1)[1])
        for lines, made in (("tag engine-1\nlinux a b\n# android a b\n", "false"), ("tag engine-1\nandroid a b\n", "true")):
            with tempfile.TemporaryDirectory() as d:
                os.mkdir(os.path.join(d, "engine"))
                with open(os.path.join(d, "engine", "release.txt"), "w") as f:
                    f.write(lines)
                r = subprocess.run(["bash", "-e", "-c", code], cwd=d, capture_output=True, text=True,
                                   env={"PATH": os.environ["PATH"], "GITHUB_OUTPUT": os.path.join(d, "out")})
                self.assertEqual(0, r.returncode, r.stderr)
                with open(os.path.join(d, "out")) as f:
                    self.assertEqual(f"made={made}\n", f.read())
                self.assertEqual(made == "false", "::notice" in r.stdout)
        for s in steps[i[0] + 1:]:
            self.assertRegex(s, r"(?m)^        if: (steps\.template\.outputs\.made == 'true'|failure\(\))$")

    def test_the_export_knows_no_secret_and_its_apk_is_not_published(self):
        self.assertNotIn("secrets.", self.jobs["android"] + self.jobs["export"] + self.jobs["release"])
        self.assertNotIn("environment:", self.jobs["android"] + self.jobs["export"] + self.jobs["release"])
        self.assertNotIn("KEYSTORE", self.jobs["android"])
        self.assertIn("name: android-unsigned", self.jobs["android"])
        self.assertIn("pattern: client-*", self.jobs["release"])
        self.assertNotIn("name: client-", self.jobs["android"])

    def test_the_sign_job_runs_the_pinned_script_and_github_actions_only(self):
        sign, steps = self.jobs["sign"], self.steps("sign")
        self.assertEqual("android-signing", value(sign, "environment"))
        self.assertEqual("contents: read", block(sign, "permissions", 4).strip())
        uses = re.findall(r"uses: (.*)", sign)
        self.assertEqual(3, len(uses))
        for u in uses:
            self.assertRegex(u, rf"^{self.HOSTED}$")
        self.assertEqual(1, sign.count("sparse-checkout: tools/release/sign-apk.sh\n"))
        self.assertIn("persist-credentials: false", steps[0])
        with open(os.path.join(HERE, "sign-apk.sh"), "rb") as f:
            digest = hashlib.sha256(f.read()).hexdigest()
        pin = [i for i, s in enumerate(steps) if f'echo "{digest}  tools/release/sign-apk.sh" | sha256sum -c' in s]
        self.assertEqual(1, len(pin), f"client.yml must pin sign-apk.sh as {digest}")
        # the secrets are in one step, after the pin, which runs nothing but the script
        keys = [i for i, s in enumerate(steps) if "secrets." in s]
        self.assertEqual(1, len(keys))
        self.assertLess(pin[0], keys[0])
        self.assertEqual({"ANDROID_KEYSTORE_BASE64", "ANDROID_KEYSTORE_PASSWORD"}, set(re.findall(r"secrets\.(\w+)", sign)))
        self.assertEqual("".join(f"          {k}: ${{{{ secrets.{k} }}}}\n" for k in ("ANDROID_KEYSTORE_BASE64", "ANDROID_KEYSTORE_PASSWORD")),
                         re.search(r"\n        env:\n((?: {10}.*\n)+)", steps[keys[0]])[1])
        run = steps[keys[0]].split("run: |\n", 1)[1]
        self.assertNotIn("ANDROID_KEYSTORE", run)
        self.assertRegex(run, r'^ *mkdir signed\n *bash tools/release/sign-apk\.sh "[^"]*" \\\n *"[^"]*"\n$')

    def test_the_version_code_gets_the_whole_history(self):
        self.assertIn("fetch-depth: 0", self.steps("android")[0])
        self.assertIn("fetch-depth: 0", self.steps("release")[0])

    def test_a_signed_apk_that_fails_the_check_is_left_out(self):
        """The step's own shell with a stand-in package check."""
        steps = self.steps("release")
        i = [i for i, s in enumerate(steps) if s.startswith("name: Signed APK check\n")]
        publish = [i for i, s in enumerate(steps) if "tools/release/publish.sh" in s]
        self.assertEqual(1, len(i))
        self.assertLess(i[0], publish[0])
        code = re.sub(r"(?m)^          ", "", steps[i[0]].split("run: |\n", 1)[1])
        for rc, there, left in ((0, True, True), (1, True, False), (0, False, False)):
            with self.subTest(rc=rc, there=there), tempfile.TemporaryDirectory() as d:
                os.makedirs(os.path.join(d, "tools", "release"))
                os.mkdir(os.path.join(d, "dist"))
                with open(os.path.join(d, "tools", "release", "package-check.py"), "w") as f:
                    f.write(f"import sys\nsys.exit({rc} if '--package' in sys.argv else 9)\n")
                apk = os.path.join(d, "dist", "MS2Godot-012345678-android-arm64.apk")
                if there:
                    open(apk, "w").close()
                r = subprocess.run(["bash", "-e", "-c", code], cwd=d, capture_output=True, text=True,
                                   env={"PATH": os.environ["PATH"], "SHA": "0123456789abcdef"})
                self.assertEqual((0, left), (r.returncode, os.path.exists(apk)), r.stdout + r.stderr)
                self.assertEqual(not left, "::" in r.stdout)


if __name__ == "__main__":
    unittest.main()
