#!/usr/bin/env python3
"""Runs a packaged client through its update of itself, against a release server on this machine (docs/client-builds.md).

    update-run.py <game folder> <new archive> <restart|quit|cancel|look> [--kill "TEXT" | --kill-at NAME | --second-at NAME] [--after SECONDS] [--limit SECONDS] [--sign right|foreign|none|other] [-- the game's arguments]

<game folder> holds an unpacked package of an export with the test hooks (Ms2TestHooks=true tools/release/export.sh). <new archive>
is the package it is to become (tools/release/package.py with another name: "abc123456" or "0.900"). The server answers for the feed, the signed
text and the archive, the last through a redirect as GitHub does. The text is signed with a key made for this run, whose public half
the client gets in MS2_UPDATE_TEST_KEY: a build without the test hooks does not read that and refuses the text. --sign foreign signs
with a key the client does not have, --sign other signs a text that names other bytes than the archive's, --sign none leaves the
release without a signed text. MS2_UPDATE_RUN lets the client press the banner's buttons itself
(game/tests/UpdateRun.cs). --kill ends the game's processes --after seconds after its log says TEXT, or
after .ms2-update holds a file or folder of that name (state, put, old, switch.pck). --second-at
starts the game once more at that moment and lets it look for --after seconds (3) while the first one stands still (Linux), then
both go on. Ends when no process of the
game folder is left, and prints what the client said of the update, with the seconds since the start. Give the game a user folder
of its own (XDG_DATA_HOME on Linux, APPDATA on Windows)."""
import argparse
import base64
import datetime
import hashlib
import http.server
import json
import os
import re
import signal
import subprocess
import sys
import tempfile
import threading
import time

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
sys.dont_write_bytecode = True
import release_name  # noqa: E402
import update_pack  # noqa: E402
import update_text  # noqa: E402

WINDOWS = os.name == "nt"


def signed(archive, repository, tag, how):
    """(the public key the client gets, the signed text of a release of this one archive)."""
    listed = update_pack.read_list(update_text.of_package(archive)[0])
    with open(archive, "rb") as f:
        sha = hashlib.file_digest(f, "sha256").hexdigest()
    if how == "other":
        sha = sha[::-1]
    text = update_text.body(repository, tag, (release_name.commit_of(tag) or "").ljust(40, "0"), listed[3], [(os.path.basename(archive), os.path.getsize(archive), sha)]).encode()
    with tempfile.TemporaryDirectory(prefix="update-run-") as tmp:
        public = []
        for name in ("right", "foreign"):
            key = os.path.join(tmp, name)
            subprocess.run(["openssl", "genpkey", "-algorithm", "EC", "-pkeyopt", "ec_paramgen_curve:P-256", "-out", key], check=True, capture_output=True)
            public.append(subprocess.run(["openssl", "pkey", "-in", key, "-pubout"], check=True, capture_output=True, text=True).stdout)
        signature = subprocess.run(["openssl", "dgst", "-sha256", "-sign", os.path.join(tmp, "foreign" if how == "foreign" else "right")], input=text, check=True, capture_output=True).stdout
    return public[0], text + b"signature " + base64.b64encode(signature) + b"\n"


def server(archive, repository, how):
    """The feed and the release of one archive. Returns its address and the public key its text is signed for."""
    name = os.path.basename(archive)
    tag = release_name.tag_of_files(re.fullmatch(r"MS2Godot-([0-9a-f.]+)-.*", name)[1])
    public, text = signed(archive, repository, tag, how)
    assets = [{"name": n, "state": "uploaded"} for n in (name, *([update_text.NAME] if how != "none" else []))]
    published = (datetime.datetime.now(datetime.timezone.utc) + datetime.timedelta(days=1)).strftime("%Y-%m-%dT%H:%M:%SZ")
    feed = json.dumps([{"tag_name": tag, "html_url": f"https://github.com/{repository}/releases/tag/{tag}", "published_at": published, "created_at": published, "assets": assets,
                        "body": "Text\n<!-- whats-new\n[2099-01-02]\nen: A note of the new version.\nko: \\uC0C8\n-->\n"}]).encode()
    base = f"/{repository}/releases/download/{tag}/"

    class Answer(http.server.BaseHTTPRequestHandler):
        def do_GET(self):
            print(f"  server: {self.path}", flush=True)
            if self.path == base + name:
                self.send_response(302)
                self.send_header("Location", "/asset")
                self.send_header("Content-Length", "0")
                self.end_headers()
                return
            body = {"/releases": feed, base + update_text.NAME: text if how != "none" else None}.get(self.path.split("?")[0])
            if self.path == "/asset":
                self.send_response(200)
                self.send_header("Content-Length", str(os.path.getsize(archive)))
                self.end_headers()
                with open(archive, "rb") as f:
                    try:
                        while part := f.read(1 << 20):
                            self.wfile.write(part)
                    except OSError:      # the client left
                        pass
                return
            self.send_response(200 if body else 404)
            self.send_header("Content-Length", str(len(body or b"")))
            self.end_headers()
            self.wfile.write(body or b"")

        def log_message(self, *args):
            pass

    s = http.server.ThreadingHTTPServer(("127.0.0.1", 0), Answer)
    threading.Thread(target=s.serve_forever, daemon=True).start()
    return f"http://127.0.0.1:{s.server_port}/releases", public


def running(folder):
    """The processes whose program lies in the folder."""
    if WINDOWS:
        out = subprocess.run(["wmic", "process", "where", "name like 'MS2Godot%'", "get", "ExecutablePath,ProcessId", "/format:csv"], capture_output=True, text=True).stdout
        rows = [x.strip().rsplit(",", 2)[-2:] for x in out.splitlines() if x.count(",") >= 2]
        return [int(pid) for path, pid in rows if pid.isdigit() and path.lower().startswith(folder.lower() + os.sep)]
    found = []
    for pid in filter(str.isdigit, os.listdir("/proc")):
        try:
            if os.readlink(f"/proc/{pid}/exe").startswith(folder + os.sep):
                found.append(int(pid))
        except OSError:
            pass
    return found


def end(pid):
    if WINDOWS:
        subprocess.run(["taskkill", "/F", "/PID", str(pid)], capture_output=True)
        return
    try:
        os.kill(pid, 9)
    except ProcessLookupError:
        pass


def main():
    argv, game = sys.argv[1:], []
    if "--" in argv:
        argv, game = argv[:argv.index("--")], argv[argv.index("--") + 1:]
    a = argparse.ArgumentParser(usage=__doc__)
    a.add_argument("folder")
    a.add_argument("archive")
    a.add_argument("how", choices=["restart", "quit", "cancel", "look"])
    a.add_argument("--repository", default="riyukuro/MS2Godot")
    a.add_argument("--sign", choices=["right", "foreign", "other", "none"], default="right")
    a.add_argument("--kill")
    a.add_argument("--kill-at")
    a.add_argument("--second-at")
    a.add_argument("--after", type=float, default=0)
    a.add_argument("--limit", type=float, default=120)
    o = a.parse_args(argv)
    folder = os.path.realpath(o.folder)
    feed, public = server(o.archive, o.repository, o.sign)
    env = dict(os.environ, MS2_UPDATE_FEED_URL=feed, MS2_UPDATE_TEST_KEY=public, MS2_UPDATE_RUN=o.how)
    log = os.path.join(os.path.dirname(folder), "update-run.log")
    start = time.monotonic()
    with open(log, "w", encoding="utf-8") as out:
        command = [os.path.join(folder, "MS2Godot.exe" if WINDOWS else "MS2Godot.x86_64"), *game]
        clients = [subprocess.Popen(command, env=env, stdout=out, stderr=subprocess.STDOUT)]
    logs, said, empty = {log: ""}, {}, None
    while time.monotonic() - start < o.limit:
        for c in clients:
            c.poll()        # an ended client nobody asks for still counts as running to the next one
        if name := o.kill_at or o.second_at:       # the files are put in place within 40 ms: nothing else is looked at meanwhile
            place, pids = os.path.join(folder, ".ms2-update", name), []
            while time.monotonic() - start < o.limit and (pids or time.monotonic() - start < 5):
                pids = running(folder)
                until = time.monotonic() + 0.3
                while time.monotonic() < until and not (there := os.path.lexists(place)):
                    time.sleep(0.0005)
                if there and o.second_at:
                    for pid in pids if not WINDOWS else []:
                        os.kill(pid, signal.SIGSTOP)
                    print(f"  {time.monotonic() - start:6.2f} s  a second start while .ms2-update holds {name}", flush=True)
                    other = os.path.join(os.path.dirname(folder), "update-run-second.log")
                    with open(other, "w", encoding="utf-8") as out:
                        clients.append(subprocess.Popen(command, env=dict(env, MS2_UPDATE_RUN="look"), stdout=out, stderr=subprocess.STDOUT))
                    logs[other] = "second: "
                    time.sleep(o.after or 3)
                    for pid in pids if not WINDOWS else []:
                        os.kill(pid, signal.SIGCONT)
                    break
                if there:
                    time.sleep(o.after)
                    for pid in {*pids, *(running(folder) if o.after else [])}:
                        end(pid)
                    print(f"  {time.monotonic() - start:6.2f} s  killed {o.after} s after .ms2-update held {name}", flush=True)
                    break
            else:
                print(f"  .ms2-update never held {name}", flush=True)
            o.kill_at = o.second_at = None
        time.sleep(0.02)
        for path, who in logs.items():
            with open(path, encoding="utf-8", errors="replace") as f:
                text = f.read()
            lines = text[:text.rfind("\n") + 1].splitlines()
            now = time.monotonic() - start
            for line in lines[said.get(path, 0):]:
                if re.search(r"update|ERROR|WARNING|Unhandled|xception", line):
                    print(f"  {now:6.2f} s  {who}{line[:240]}", flush=True)
                if o.kill and o.kill in line:
                    time.sleep(o.after)
                    for pid in running(folder):
                        end(pid)
                    print(f"  killed {o.after} s after: {o.kill}")
                    o.kill = None
            said[path] = len(lines)
        if running(folder):
            empty = None
        elif empty is None:
            empty = time.monotonic()
        elif time.monotonic() - empty > 2:
            print(f"  ended after {empty - start:.2f} s")
            return 0
    left = running(folder)
    for pid in left:
        end(pid)
    print(f"  still running after {o.limit} s: {len(left)} ended")
    return 1


if __name__ == "__main__":
    sys.exit(main())
