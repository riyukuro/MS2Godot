# Client test builds

Test builds of the client for Linux, Windows and Android are GitHub releases with a number: "MS2Godot 0.828 (January 2, 2027)". They are made
by `.github/workflows/client.yml`. The newest one is marked Latest, so
[releases/latest](https://github.com/riyukuro/MS2Godot/releases/latest) always leads to it; the engine releases
(`engine/release.txt`) are on the page of our fork of Godot, the older ones here without the mark. Only the newest 5 are kept, and one more ("The number of a release", below).

Each release holds one archive per platform, two small scripts for the Android app, a tool for owners of a server, and `SHA256SUMS.txt`:

- `MS2Godot-<number>-linux-x86_64.tar.xz`
- `MS2Godot-<number>-windows-x86_64.zip`
- `MS2Godot-<number>-android-arm64.apk`, when it could be made ([android.md](android.md); the notes say when there is none)
- `copy-game-files.bat` and `copy-game-files.sh` beside the APK: they copy your own game files onto the phone over a USB cable
  ([android.md](android.md#put-it-on-the-phone-with-your-own-game-data))
- `server-data-<number>-linux-x86_64.tar.xz` and `server-data-<number>-windows-x86_64.zip`, when they could be made: the tool that makes and
  checks server data packs ([server-data.md](server-data.md#for-authors); "The server data tool", below). Nobody needs it to play

The rest of this page is about Linux and Windows unless it names Android.

## The number of a release

Each client release has the number of the one before it plus one: 0.827, 0.828, and 0.1000 after 0.999. A number that is
meant to stand out can be named by hand (1.0; then 1.1 and so on). The notes name the commit too. The game shows its number in the
options (Backup & Support), in the update banner, in the log and in the bug report; a game that is no release says "source build" behind
it. Which release is newer is decided by the time of its commit, which the signature covers ("The signature"), but a game with a number
never takes a release with a lower number, or one whose tag has none (`client-<commit>`), for a newer one.

`tools/release/version.txt` holds the number of the tree. Raise it once for each push, in its last commit:

```
git fetch origin
python3 tools/release/release_name.py raise         # or: raise 1.0
python3 tools/release/release_name.py before-push   # exit code 1: main on GitHub has this number already
```

The workflow asks `publish.sh check` before it builds. It fails when a release of another commit has the same number or a higher one, so two
releases never share one. Only releases that are out count: when a build failed, its number is still free, and the next push passes
with the same number or the next one. Its commit has to be a later one, too, by the time it was made: the games are offered only what was
committed after their own client. A commit made with a wrong clock is refused; make a new one. A second run of the same commit makes the same names. How the tag, the title and the files are named
is in one place, `tools/release/release_name.py`; `ReleaseName.cs` reads the same names for the game.

**The way over for older games.** Games from before the numbers know only releases named `client-<commit>`, and pass over a tag such as
`version-0.828`. So `version.txt` has a second line. With `tag client` a release still has the old form of tag and files, though its game knows its number;
with `tag version` it has the new one. The newest release with the old form is never deleted: an older game updates to that one first, and that
one finds the rest. `publish.sh` makes no release of the new form before that one is there, knows the numbers and is signed.

- The way over is 0.827, the release `client-370bd3f39`; the line says `tag version` since 0.828. Should a release with `tag client`
  ever be needed again, the newest two headings in `docs/whats-new.txt` have to be dates for it. An older game that finds another heading in a release's notes offers the release, but has no
  "What's new" for it. `publish.sh` then leaves the notes out and warns.
- A game with a number is never told of a release with `tag client`, whatever its commit's time is, and does not install one either. It is told of the
  next release with a number in its tag. So another release with `tag client` is for the games from before the numbers alone.
- An older game reads the newest 100 releases of the page, the engine's among them. `publish.sh` warns when 80 stand before the kept one.
- The tag has no `v` in front. An older game would take `v0.828` for a version, compare it with its own 1.0.0 and look no further.

The archives hold no game files. You need your own KMS2, GMS2 or CMS2 (Chinese) client. Put its `Data` folder beside the game's
executable, or unpack the build into the client's own folder beside `Data`, and the game finds it: the setup screen of the first run
names the folder, and *Start* uses it. It is not written down, so the game can be moved together with it. Otherwise the setup screen
asks for the `Data` folder and saves it in `settings.cfg` in the game's user folder
(`~/.local/share/godot/app_userdata/MS2Godot` on Linux, `%APPDATA%\Godot\app_userdata\MS2Godot` on Windows). niftools
`nif.xml` is bundled in the `nifxml/` folder beside the executable. The environment variables `MS2_DATA` and
`MS2_NIFXML` override them.

The game files of a start are the first of: the folder of the server it goes on to (below), `MS2_DATA`, `res://local.cfg` (source
checkouts), the folder in `settings.cfg` when it can be used, a usable `Data` folder beside the executable. The editor and the phone
builds do not look beside the executable.

A saved server can have its own game files, for servers of another game version: choose the folder in the server's **Game Files**
row (Add or Edit in the server list). Connecting to it starts the client again with that folder, for this run only, and goes on to the
login of that server; `settings.cfg` keeps the common folder. The first run with a folder prepares it like a first start, later ones do
not. `user://uigen` keeps what was made for the folder of every saved server, also while its disk is away; what was made for a folder
no server uses any more goes 14 days after its last use. Player options, keys and window places are the same for all folders, the
language is kept for each game version. The folder is stored in `servers.json` (`files`); an older client keeps the value and uses the
common folder. A start from the command line that connects to a saved server (`--ip=` and `--port=` with a ticket) uses that server's folder too. A Flatpak cannot start itself again: it offers to close, and the next start within ten minutes goes on to the server.

After that, setup prepares the graphics once (12-17 s, about 33 s with path tracing on) behind a black screen that
shows the time so far: it draws the start field so the GPU's pipelines are in the engine's cache before play. It runs
again only for a new GPU or driver, a build with another engine or with changed shaders, or a multisampling or path
tracing setting it has not run for. A new build that changes no shader keeps the last run. What it ran for is in
`pipeline-warmup.txt` in the same folder; delete the file to run it again.

The builds run on the Satori GC ([satori-gc.md](satori-gc.md)). The GC is chosen when a build is made. There is no
switch to the stock GC at run time, and no stock-GC build is published. Build from source with `MS2_GC=stock` to
get one.

## After a crash

A run that ends without a clean quit is reported at the next start: a box says so, and its **Log Folder** button opens
the folder with `last-crash.log` (`logs/` in the user folder above). That file is the log of the run that crashed, without
what is private in it (below). At its end the next start adds what the system knows of the end:

- **End** and **Signal**: the kind of end, such as an unhandled C# exception, a stack overflow, a crash in native code,
  a lost graphics device, or memory that ran out. "Not known" means that nothing on the system recorded a crash.
- The **last words** of the .NET runtime or the C library. They go to standard error only, so an export sends its
  standard error to `logs/runtime-<process id>.log` while it runs, unless a terminal or a file already gets it. A pipe
  does not count: to see the output of an export, start it in a terminal, or send it to a file (`2> out.txt`), not
  through `| tee`. A clean quit removes the file, and past 4 MB it is emptied: the engine's warnings in it are in the log
  too. The game's browser and file manager windows do not get it.
- The **engine's record** of a crash in native code: the registers and the stack of the thread that crashed, as
  addresses (`engine/crash-names.py` turns them into names, `docs/render-thread.md`, bug 13). The engine writes it to
  `logs/crash-<process id>.txt`, and the next start moves it here. Engines before patch 0051 write none.
- On Linux, the crashed thread's stack from systemd's crash record (`coredumpctl`) and the kernel's lines on this
  crash or on the graphics driver. On Windows, the same from the event log. The record of a crash is written some
  seconds after it, so a start right after the crash looks again after 8 seconds; the file is there from the first moment.
- The commit, the engine, the system, the GPU and its driver of the start that wrote the section. The crashed
  run's own are near the top of its log, in the line `build <commit>, engine ...`.

Nothing is sent anywhere: to report a crash, attach `last-crash.log` yourself. The whole file is filtered first
(`CrashLogText`): your user name, the computer's name, your own characters' names and the server's address become a mark
such as `<user>`, a path keeps its last name only, and a line that names a password, a ticket or a token is left out. The
added part takes only lines of a known form, so it holds no command line and nothing of other programs. Chat and the names
of other players are not filtered: look through the log before you attach it. The other files in the folder are not
filtered. Of a log of over 5 MB, the first and the last part are kept.

A run that the system ends while it still draws did not crash: on Linux the end of the session, a closed terminal or
Ctrl+C removes the run's mark. A run that hung for 5 seconds before that is reported. On Windows the game is not told
about the end of the session, so a game left open at the shutdown is reported at the next start.

On Android a run in the background is not reported: Android may end it at any time. A run that Android ended while the game
was still loading (closed from the list of apps, stopped in the settings, updated, or its window made anew for a new theme)
can leave its mark, so the next start asks the system how that run ended and reports only what was not planned. The log
has the answer: `crash report: Android ended run <process id> for reason <n>, status <n>` (the reasons of Android's
`ApplicationExitInfo`). Before Android 11 the system does not tell, and such a run is reported.

## The What's new window

`docs/whats-new.txt` holds what players read after an update. It is built into the client (`Ms2.Ui.dll`), so nothing is fetched. The
notes of the newest two versions also go hidden into the text of each release (`publish.sh`, at most about 7 KB): the update banner
of the clients that are out shows them in the same window before the player updates. The
first start after an update shows the versions the player has not seen; the options (Backup & Support, "What's new") show all
of them. A new install shows nothing by itself. The newest version seen is `[client] news_seen` in `settings.cfg`.

Before a build is published, list what has come in since the file was last changed, the same commits the release notes list:

```
git log --first-parent --format=%s "$(git log -1 --format=%H -- docs/whats-new.txt)..HEAD"
```

Write the ones a player notices as short notes under a new version at the top of the file, in English and Korean. Its heading is the
number the next push has in `tools/release/version.txt`, such as `[0.828]`; `release_name.py before-push` refuses a higher one. The form is
described in the file; `python3 -c "print(ascii('...'))"` gives the Korean letters in the form it wants. `WhatsNewTests` fails when
a line does not fit the form. Take old versions out at the end of the file when it gets long.

## How the client updates itself

A Linux or Windows package looks for a newer client release once a day, at the launcher and the login page, and shows a banner. The
check is a plain request to GitHub's list of our releases; it says nothing about the player or the PC (`UpdateCheck`). It is on in the
packages of the release job only, off in every other build, and a player's own choice (options, Backup & Support) stays. Nothing is
downloaded or installed until the player presses "Update". The Android app shows the banner with "Open release" only.

What happens then (`src/Ms2.Formats/Update`, `game/scripts/GameUpdate.cs`):

1. The archive for the system is downloaded from the release, over HTTPS, from `github.com`, `release-assets.githubusercontent.com` and
   `objects.githubusercontent.com` only, 1 GB at most. Before that the client gets the release's signed text and checks it, and the
   archive must have the size and SHA-256 that text names before anything is unpacked ("The signature", below).
2. It is unpacked into `.ms2-update/new` in the game folder. A name that leads out of the folder, a link, a name Windows keeps for
   itself, too many files or too many bytes stop it. Every file must be as the package's own list (below) says. Linux needs the
   program `xz`.
3. "Restart now" or the next start by hand starts the new version from there. Until it has shown its first page the game folder is
   as it was. If it does not get that far, the next start is the old version again, `.ms2-update` is deleted, and the banner does not
   offer that version again.
4. Once it runs, the new version puts itself in place, at the launcher or the login page only. `MS2Godot.pck` becomes the switch pack
   (`MS2Godot.update.pck`, 2 KB: it only starts `.ms2-update/new`), then the other files are renamed into place one by one, and
   `MS2Godot.pck` comes last. A start at any point in between runs one whole version and goes on there: while the files are being replaced it
   waits, and then begins again with the new ones. When a virus scanner has taken the new version away by then, the switch pack says in a
   box that the newest release is to be unpacked over the folder. The next start deletes the rest.

Only files on the list of the old or the new package are replaced or removed. Everything else in the folder (the Data folder,
settings, screenshots, a denoiser built there) stays. When a file of the player's has the name of a new one, the banner names it before
the restart and nothing is installed. If such a file comes only after that, the new version keeps running from `.ms2-update/new`, and the log
names the file.

There is no "Update" button, or pressing it says why it cannot: a release that is not signed (yet), a build that is not of a release, a folder that cannot be written to or holds
links, too little room, the game running twice. "Open release" is there in each case.

`tools/release/update_pack.py` makes the two files every package holds for this:

- `MS2Godot-files.txt`: the release's tag, the time of its commit, every file with its size and SHA-256, and the repository
  (`MS2_RELEASE_REPOSITORY`, which only the release job sets). A client takes no package whose commit is not newer than its own, and none that its number rules out ("The number of a release"). A package without a repository line neither looks for an update by itself nor installs one.
- `MS2Godot.update.pck`: the switch pack, the same bytes in every package. The engine of the old and of the new version must both read it, so a change
  of the pack format in a new engine needs a look here.

### The signature

An update is installed only when the release holds `MS2Godot-update.txt`, signed with one of two keys the game knows. Someone who can
change the releases on GitHub, but has neither key, cannot get a file onto a player's PC through the "Update" button.

```
MS2Godot update 1
repository riyukuro/MS2Godot
tag version-<number>                  or client-<short commit>
commit <the full commit>
time <the commit's time, seconds since 1970>
file <SHA-256> <size> <name>          one line for each archive, and for the APK if there is one
signature <base64>                    the last line: ECDSA P-256 with SHA-256 over every byte before it, in the DER form openssl writes
```

`SignedUpdate` checks the signature first and reads the text only then. It refuses a text of another repository, of another tag than the
release has (so an old signed text cannot be put under a new tag), a tag `client-<commit>` that is not of the named commit, and a commit that is not newer
than the game's own (so no downgrade, whatever number the tag has). The two public keys are in `src/Ms2.Formats/Update/UpdateKeys.cs`; either one counts. No setting,
environment variable or file beside the game changes them. Test builds take a key from `MS2_UPDATE_TEST_KEY`; the code that reads it is
not in a release: CI (`tools/hooks/scan-assembly.py`) and `sign-update.sh` both refuse a game that names it.

- No signed text: the banner says that there is a new version and has "Open release" only. That is so for each release until it is signed. A client
  that looked before that shows the button after its next look, a day later.
- A signature that does not fit, or a damaged text: nothing is downloaded, the banner says so in one sentence, and the log has the reason.
  It then has "Try again" and "Later" only: who changed the release may have changed its page and notes too. The same goes for an archive that is not
  the signed one, and for a signed release that is not newer.

To sign a release, on the PC that keeps the key, after the release is out:

```
DRY_RUN=1 MS2_UPDATE_KEY=<private key file> tools/release/sign-update.sh version-<number> <full commit>    # shows the text, uploads nothing
MS2_UPDATE_KEY=<private key file> tools/release/sign-update.sh version-<number> <full commit>
```

The full commit is the one that was pushed, from the checkout the push came from (`git rev-parse HEAD`). A release of any other commit is then refused, also one that
somebody else put on `main`. With a number in the tag it is needed, and `version.txt` of that commit must have the number. A tag `client-<short commit>` names its commit
itself: there it can be left out, and then any commit on `main` is signed.

It needs `gh`, `openssl`, Python 3 and a checkout whose `origin` is the repository on GitHub. It downloads the release and signs only when the tag's commit is on
`main`, `SHA256SUMS.txt` and the files agree, the packages name the same tag, repository and time, they pass
`package-check.py` against the source of that commit, and the game's own public keys accept the result. Only `openssl` opens the private key. The script never replaces
a signature, and neither does `publish.sh`, which leaves a release that is out alone and needs no signature itself.

The server data tool is not in the signed text: no game fetches it. `sign-update.sh` checks its two files against `SHA256SUMS.txt`, lists them as
not in the signed text, and signs a release without them just the same. Any other file it does not know stops the signing.

What it does not do:

- It signs what GitHub's machines built. It does not prove that they built it from that commit: who can change the build, the
  workflow or `main` before the signing gets a signed build. Look at the commits and the run before signing.
- It cannot make a client see the newest release. Who controls the releases can hide a new one, or offer a signed release between the client's version and the newest one.
- The APK is not installed by the game; its line is there for the record. Android checks its own signature.
- `.ms2-update` in the game folder is not checked against the signature again at the next start. The new version is marked ready only
  after the signature, the archive and every unpacked file were checked, and who can write to that folder later can replace the
  game's own program as well.

The keys. One is for daily use, the other is a spare that lies somewhere else. Make one with

```
openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-256 -aes256 -out update-key.pem
openssl pkey -in update-key.pem -pubout -out update-key.pub.pem
```

- A key is lost: sign with the other one. Put a new public key in the place of the lost one in `UpdateKeys.cs`.
- A key is stolen: do the same at once. Clients that are out trust the stolen key until they have updated. Until then only the
  access to the repository's releases protects them, so make that access safe as well, and tell the players to update.
- In both cases sign the release that brings the new key with the key that stays: the clients that are out know no other. Later ones can
  be signed with either.
- Both are lost: no client that is out can be updated by its button any more. Players take the next release from the page once.

A fork of the project that makes releases of its own puts its own two public keys in `UpdateKeys.cs` and signs with them. With ours still there, its
releases show "Open release" only, or the button refuses them. The repository a client asks is the one that built it, so
clients of a fork never get our releases or the other way round.

## When builds are made

- By hand: Actions > Client > Run workflow. `publish` is off by default. The archives then stay workflow artifacts
  (`client-linux`, `client-windows`, 14 days) and nothing goes public. With `publish` on, a run from `main`
  publishes, but only when CI passed on a push of the same commit (the job `ci`, `tools/release/ci-passed.sh`). If CI failed or had
  not finished, that job fails and nothing is signed or published; after CI passed on that commit, "Re-run failed jobs"
  signs and publishes what was already made.
- After CI passes on a push to `main`, only while the repository variable `CLIENT_AUTO_PUBLISH` is `true`
  (Settings > Secrets and variables > Actions > Variables): the workflow then exports each platform, checks the packages and
  publishes the release. The variable is not set at first, so a CI run starts no build; set it once the hand-made
  builds have been checked, and delete it (or set any other value) to stop the automatic releases. Pull requests and
  forks never start a build.
- The APK of a run that does not publish is the artifact `android-unsigned`. It has no signature, so sign it with a key of
  your own to install it.

One build runs at a time. A newer push replaces an older one that is still waiting; a running build finishes. A run that is started
again after a newer commit's release is out publishes nothing: Android would refuse its APK over the newer one.
Before anything is built, the job `version` prints the release's title and, in a run that publishes, asks whether its number is free
("The number of a release", above).

## The steps of a release

Every push that publishes, a hotfix too:

1. Write the notes at the top of `docs/whats-new.txt` ("The What's new window").
2. In the last commit raise the number, then ask before the push:

   ```
   git fetch origin
   python3 tools/release/release_name.py raise
   git commit tools/release/version.txt -m "Client 0.828"
   python3 tools/release/release_name.py before-push
   ```

3. Push, and keep the full commit: `git rev-parse HEAD`.
4. When the Client workflow is through, look at the release: Linux, Windows, the APK and `SHA256SUMS.txt`.
5. Sign it at once ("The signature"), with the commit of step 3. A game that looks before that is told of the release without its "Update"
   button, and asks again only a day later.

A **hotfix** is the same with the next number. It does not wait for the release before it, except for the one below.

The **last release with `tag client`**, the way over for older games, takes three things more:

- The headings of the newest two notes are dates.
- The first push with `tag version` waits until this one is out **and** signed. A push that comes earlier takes the place of a build that is
  still waiting, and its own release is stopped.
- Keep its files on your own disk, the signed text too: `gh release download client-<commit> --dir <folder>`. Keep its text beside the
  folder: `gh release view client-<commit> --json body --jq .body > <notes>`; the game reads its "What's new" there. Never delete it or its tag.

### When a step fails

| What happened | What to do |
|---|---|
| `before-push` or the job `version` says the number is taken | `raise`, commit, push. Gaps between numbers do no harm. |
| It says a commit was made at the same time or later | A clock was wrong. Set it, make a new commit and push that. |
| The workflow failed before the release was out | Nothing was published and the number is free. "Re-run failed jobs", or push a mend; `before-push` wants the next number for it, as for every push. |
| The workflow ran twice, or an old run was started again | Nothing. The second run publishes nothing. |
| A push came while another build was waiting | The waiting one is dropped, its changes are in the newer one. If it was the last one with `tag client`: start its run again, sign it, then start the run of the newer push again. |
| The release was signed late, or the signing stopped | Start the signing again; it changes nothing on a release that is signed already. Players who looked in between see the button within a day. |
| A release is bad | Push a mend with the next number. A release that is taken back stays on the computers that have it, and none goes back to an older one. |
| The last release with `tag client` is bad, but it finds updates | Go on: the next release mends it. |
| It is bad and finds no updates or cannot start | Publish another way over: `tag client`, the next number, dates as the newest two headings; sign it, then return to `tag version`. The newest one is kept. Who has the bad one downloads by hand. |
| Its tag was deleted | GitHub makes the release a draft, and older games find nothing. Put the tag back on the same commit, `git push origin <full commit>:refs/tags/client-<commit>`, then `gh release edit client-<commit> --draft=false --latest=false`. |
| The release itself was deleted | Make it again from the files and the text you kept, on the same tag and commit: `gh release create client-<commit> --verify-tag --latest=false --title <title> --notes-file <notes> <folder>/*`. The signature still holds. Without the files, publish another way over. |
| 80 releases stand before it | Publish another way over before there are 100. |

## How a build is made

For Linux and Windows (for Android see below):

1. `engine/fetch.sh <dir> <linux|windows>` downloads the editor and the release template from the engine release and
   checks them against the hashes in `engine/release.txt`. The engine is never rebuilt here.
2. `engine/satori/fetch.sh` gets the Satori files, with the same rules as `ci.yml`. If a file differs from its pin,
   the job fails. If the release cannot be downloaded, the job warns and builds with the stock GC; the README in
   the archive and the release notes then say so.
3. `tools/release/export.sh <platform> <engine dir> <out dir>` imports the project and exports the release build.
   If the import fails it stops there with the end of the import log: the export would go through without the files that
   were not imported. The C# project is built once before it: the import takes the list of our `[GlobalClass]` types from that build,
   and without one the package ships an empty list.
   Each platform exports on its own system. The export ships the ReadyToRun compiler of the machine that exports
   (`crossgen2/`), and the game uses it to compile the per-install UI code. A Windows build exported on Linux would
   ship the Linux compiler and could not run that step. The machine code of `MS2Godot.dll`, `GodotSharp.dll` and
   the `Ms2.*` libraries is compiled as one version bubble, an image each (`Ms2AppBubble` in `game/MS2Godot.csproj`):
   compiled apart, the game's methods that read fields of its large node classes are rejected at load and compiled
   by the JIT, and the framework generics the libraries use (such as `Dictionary<int, long>`) are compiled by the
   JIT at their first call.
   `GodotSharp.dll` is the engine release's own (`GodotSharp/Api/Release` in the engine folder), not the stock NuGet
   package's: some engine patches have a half in C#. `export.sh` hands it to the build as `MS2_GODOTSHARP`
   (`engine/godotsharp.targets`), and `tools/release/godotsharp-check.py` compares the module id of the shipped file with
   it; the export fails when they differ. A build without `MS2_GODOTSHARP` (a plain `dotnet build`, a stock editor) takes
   the stock package and runs too.
4. `tools/release/package.py <platform> <export dir> <dist dir> <full commit>` makes the archive, with the release's name. It adds
   `LICENSE.txt`, `THIRD-PARTY-NOTICES.txt`, `README.txt`, `nifxml/` (niftools `nif.xml` and its GPL-3.0 `LICENSE`),
   `denoiser-setup/`, and on Linux `webview/` when built. `README.txt` names the web pages setup script only when
   `webview/` is in the archive. Last come the switch pack and the list of all files (above).
5. `tools/release/package-check.py` checks the export folder and the archive (below). If the check fails, nothing
   is published. Then the server data tool is made (below); the client does not wait for it.
6. `tools/release/publish.sh <dist dir>` creates the release, marked Latest, and writes the notes, which list the commits
   since the previous client release. It deletes client releases older than the newest 5, with their tags, but not the newest `client-<commit>`. It never changes `engine-*` or `satori-*`
   releases. With `DRY_RUN=1` it writes the notes and prints the `gh` commands that would change anything.
7. By hand, after that: `tools/release/sign-update.sh` signs the release for the "Update" button ("The signature", above).

The Windows archives are unpacked by `engine/unpack-zip.sh` with whatever the computer has: `unzip`, 7-Zip, the `tar.exe`
or the PowerShell of Windows 10 and 11, or Python. A build on Windows needs Git for Windows (its Git Bash runs the scripts),
Python 3 and the .NET SDKs 8 and 10, nothing else.

The same steps run locally on Linux:

```
engine/fetch.sh ../engine linux
engine/satori/fetch.sh ../satori linux-x64
MS2_SATORI_DIR=../satori tools/release/export.sh linux ../engine ../export
python3 tools/release/package.py linux ../export ../dist "$(git rev-parse HEAD)"
python3 tools/release/package-check.py --platform linux --repo . ../export
python3 tools/release/package-check.py --platform linux --package --repo . ../dist/MS2Godot-*
```

## The Android app

The jobs `android` and `sign` of `client.yml` never stop the other two platforms: if one fails, or while
the engine release in `engine/release.txt` has no `android` line, Linux and Windows are published without an APK and the
notes say so. "Re-run failed jobs" cannot add an APK to a release that is out already; the next one has it again.

1. `engine/fetch.sh <dir> linux` and `android` get the editor and the template, `engine/android-sdk.sh` the JDK and SDK at
   the versions and hashes in `engine/android-sdk.txt`.
2. `MS2_ANDROID_MODE=release tools/release/export.sh android` makes an APK without a signature. This job knows no secret.
   The version name is the release's number, the version code the number of commits in its history
   (`tools/release/version-code.sh`): the same for the same commit, and higher for each later commit of `main`.
3. `package.py android` adds `assets/licences/` with the two licence files and `assets/MS2Godot-files.txt`, which says whose build it
   is, `package-check.py --platform android` checks it.
4. `sign` runs only for a run that publishes from `main`, after the exports for Linux and Windows and the check that CI passed. It
   takes only the file with the SHA-256 that `package-check.py` passed in the job before. It is the one job in the environment `android-signing`, which only the
   main branch can use and which holds the keystore and its password (`ANDROID_KEYSTORE_BASE64`, `ANDROID_KEYSTORE_PASSWORD`).
   It runs one script, `tools/release/sign-apk.sh`, whose SHA-256 is written in `client.yml`, so a change of the script
   changes that line too. The script gets apksigner by its own pinned hash, keeps the key in the runner's temp folder only
   while it signs, and stops when the result does not carry the release certificate.
5. The release job checks the signed APK once more (`--package`) and leaves it out if it fails.
6. `publish.sh` puts `tools/android/copy-game-files.bat` and `.sh` beside the APK (`package.py copy-scripts`), once
   `package-check.py` passed them: line ends of their system, nothing fetched, nothing deleted.

`package-check.py` allows what the engine's template, the .NET publish and the pack put into the APK, and nothing else: no
desktop-only parts (the denoiser, the Satori GC, the page renderer), 64-bit ARM only, libraries that load on 16 KB pages and have no debug
symbols, no folder of a developer's machine named in our own code, Android 10 or newer, not debuggable, only the permissions the client needs, the pinned `nif.xml` with its licence inside our own code, the version of the commit, no signature before the sign job and the
release key's after it. A new permission or file goes on its list in the same commit.

The engine workflow (`engine.yml`) builds the template in its own job. An engine release needs all three platforms; after a
failed job, "Re-run failed jobs" builds only that one again. How it is released: [render-thread.md](render-thread.md#a-new-engine-release).

## The package check

`tools/release/package-check.py` takes an export folder, a `.zip` or a tar archive. It fails on anything that is not
on its allow-list, so a new kind of file fails the check until someone has looked at it and added it. It also fails
on anything that comes from the game data:

- by extension: `.m2d`, `.m2h`, textures, models, UI movies, videos, fonts, game scripts and tables
- by name: `Xml.*`, `Resource.*`, the generated UI code (`Ms2.UiCode*`, `*.ms2gen.cs`, `generated/` folders)
- by content: files that start like an m2d pack, a NIF model, a DDS texture, a UI movie, a video, a font or an XML
  file, whatever their name

It reads the file list of `MS2Godot.pck` too. With `--repo .`, every entry outside `.godot/` must be a file tracked
in `game/`. Script entries must not be generated code. Programs and libraries must have the right format for the
platform (PE or ELF). With `--package`, the licence files, the switch pack and the list `MS2Godot-files.txt` must be there, and the list
must name every other file as it is.

A file that is missing fails the check too (`<file>: missing`): the program, the pack, our assemblies, the
per-install UI code compiler with the two libraries it loads, and every file that
`MS2Godot.deps.json` names. With `--repo .`, the pack must hold every entry that the predicted pack (below) has. The
commit checked out must be the one the build was made from.

`python3 tools/release/package-check.py --platform linux --predict --repo .` needs no engine and no export. It works out
from the files tracked in `game/` which entries the release export puts in `MS2Godot.pck` (the preset's include and
exclude filters; `.remap` and exported scenes and resources; each imported file's `.import` and imported texture, named
by the md5 of its `res://` path; scripts and shaders as they are; the files the project settings name) and checks that
list against the same pack allow-list and game-file rules. It takes about a second, so CI and the local gate run it on
every push. It cannot see what only a real export decides: the folder name under `.godot/exported/`, the
importers' default settings for a file with no committed `.import`, and anything the C# build adds. Its entry list was
compared with a real export's: 1186 entries each, no difference.

To ship a new kind of file, add it to the allow-list in `package-check.py`, with a test in
`tools/release/test_package_check.py`, in the same commit. CI runs those tests.

## The server data tool

`tools/release/package-tool.py make <linux|windows> <dist dir> <full commit>` publishes `tools/server-data` as one program that brings its own .NET,
and packs it with a readme, the page [server-data.md](server-data.md), the two example packs, `nif.xml` and the licences. It needs the .NET 10 SDK
and `external/nifxml`, and no engine. Either system can make both; only its own it also starts.

`package-tool.py check <full commit> <archive>...` reads an archive, and the list of files inside the program too. Only the files above may be there,
each the same as in the source of that commit. In the program are our own assemblies, those of `ASSEMBLIES` in the script with their licence, and
.NET's: a new one fails the check until it is added there. None may hold a game file, a test hook, a private key or the name of a developer's folder.
The version the program shows must be that of the commit.

`publish.sh` runs the same check again. When one of the two files is missing or fails, the release goes out without it. Their tests are in
`tools/release/test_package_tool.py`.
