# Android

The client runs on Android as a test build. It was tried on a real phone (Pixel 7 Pro) and on an emulator (x86_64,
Android 15); most numbers here are from the emulator, so read them as a guide. The app holds no game files: you copy your
own to the phone.

## Get it

The client releases on [Releases](https://github.com/riyukuro/MS2Godot/releases) carry
`MS2Godot-<number>-android-arm64.apk`, from the first engine release with an Android template on. A release whose APK could
not be made says so in its notes; take an older one then. Download the file on the phone and open it, or use
`adb install -r <file>` from a PC. Then copy the game data:
[Put it on the phone with your own game data](#put-it-on-the-phone-with-your-own-game-data).

- **Android warns**, as for every app that does not come from its store. It asks once whether the browser (or the file manager)
  may install apps; you can take that back afterwards in the settings. Play Protect may add that it does not know the app, and offer
  to scan it. Neither says that something was found. What to check is that the file is the one from this page: its SHA-256
  is in `SHA256SUMS.txt` beside it.
- **Where the phone refuses it** because its maker is not registered with Google: this app is not. Google asks for that
  since September 2026 in Brazil, Indonesia, Singapore and Thailand, and plans it for all countries in 2027
  ([Google's page](https://developer.android.com/developer-verification/guides)). `adb install` still works then, and so does
  Android's own way for such apps (the "advanced flow" in its settings).
- **An update** goes over the installed app and keeps the game data and the settings. Android refuses an older build
  over a newer one: every build has a higher number than the ones before.
- **The key**: every release APK is signed with the same key. `apksigner verify --print-certs <file>` must show the
  certificate SHA-256 `07b278b57c1f02844da50113a048868fd7ebc107940d985f916159aa834f8716`. Do not install one that shows another.
- **An app you built yourself** has your own key, and Android does not install the release over it. Uninstalling it deletes
  the game data in the app's folder: copy that away first.
- **Licences**: [LICENSE](../LICENSE) and [THIRD-PARTY-NOTICES.txt](../tools/release/THIRD-PARTY-NOTICES.txt). The APK holds both
  too, in `assets/licences/` (it is a zip file).

What works: login, character select, towns and fields, windows, touch controls ([touch-controls.md](touch-controls.md)), the
phone's own keyboard, a real keyboard and a game pad. What does not yet: some windows are still the desktop's own, small for a
finger (a tap is a mouse click there).

## What the phone needs

- Android 10 or newer, 64-bit ARM, Vulkan 1.1 or newer. An older Android refuses the app: most of those phones have no Vulkan 1.1.
- About 16 GB free: 14 GB of game data, the app (about 165 MB, 340 MB installed) and 0.7 GB of caches made at the first start. A phone
  whose GPU cannot read desktop textures keeps converted ones too, up to 1 GB (see below).
- 6 GB of memory or more is advised.
- No keyboard: the phone's own opens for every text field. With a Bluetooth or USB keyboard connected it stays closed. A pad
  if you like one better than the touch controls.

## Build it

On Linux, with git, curl, unzip, Python 3 and the .NET SDKs 8 and 10. This uses the templates of the engine release:

```sh
engine/fetch.sh ../engine linux                    # the editor
engine/fetch.sh ../engine android                  # the release template, 64-bit ARM
engine/android-sdk.sh ../android > ../android.env  # the JDK and the parts of the Android SDK an export needs
export $(cat ../android.env)
MS2_ANDROID_MODE=release tools/release/export.sh android ../engine ../export
```

`engine/android-sdk.txt` names every tool with its version and SHA-256; fetching them accepts Google's
[SDK licence](https://developer.android.com/studio/terms). The result is `../export/MS2Godot.apk`:

- With `MS2_ANDROID_MODE=release` it has no signature, and Android installs none without: sign it with
  `$ANDROID_HOME/build-tools/36.1.0/apksigner` and a key of your own, or name the key before the export in
  `GODOT_ANDROID_KEYSTORE_RELEASE_PATH`, `_USER` and `_PASSWORD`. A keystore or its password never goes into the repository.
- Without it you get a debug build with the test hooks, signed with a debug key the editor makes. It needs a debug template
  (`android_debug.apk`), which only your own engine build has.

The version name is the number in `tools/release/version.txt`, the version code the number of commits in its history
(`tools/release/version-code.sh`). Your own builds follow the same rule as the releases, so a build of a branch can have a
higher code than the next release; `MS2_ANDROID_VERSION_CODE` sets another.

**Your own templates**, for a debug build, an emulator (`x86_64`) or a changed engine:

```sh
PLATFORM=android ANDROID_ARCHS="arm64 x86_64" engine/build.sh <work> templates
```

makes `android_release.apk` and `android_debug.apk` in `<work>/godot/bin`; copy them into the engine folder. It fetches
the NDK, Gradle and the rest in `engine/android-sdk.txt` by itself, and Gradle takes only files whose SHA-256 is in
`engine/gradle-verification.xml`. One processor type and one target take about 10 GB of disk with the tools. The
libraries with their debug symbols stay in `<work>/godot/platform/android/java/lib/libs`. After a change of the engine
version, `gradle --write-verification-metadata sha256 generateGodotMonoTemplates` in `platform/android/java`, with an empty
`GRADLE_USER_HOME`, writes the list again (`gradle/verification-metadata.xml` there).

`etcpak_export_templates=yes`, which the script sets, keeps the converter for the textures ([Textures](#textures)) in the app.

## Compiled ahead of time

A phone has no compiled code of a .NET app: Mono compiles each C# method the first time it runs, on the thread that calls it, and
again at every start. An Android release export therefore compiles the methods of a recorded play session ahead of time
(`tools/android/aot`), into one library for each assembly, `lib/<processor>/lib<assembly>.dll.so`. What the recording does not
hold is compiled on the phone as before, and so is the UI code, which is made on the phone from your own game files.

- It takes about half a minute and the NDK of `engine/android-sdk.txt`, on Linux only. The export says `AOT: <n> methods in <n> libraries`.
  `MS2_ANDROID_AOT=0` leaves it out: a smaller app that starts slower. Without that, a release export in which nothing was compiled fails.
- Not everything is compiled, only what was recorded: the whole of `MS2Godot.dll` is more code than a 64-bit ARM library can jump across.
- They are linked without relaxation: Mono reads the entries of their jump tables on arm64 and aborts at one the linker rewrote. x64 has no
  such step, so an x64 emulator build proves nothing about it: `tools/release/package-check.py` looks at every entry of the arm64 APK.
- The engine finds the libraries with a change of ours ([engine changes](engine-changes.md)). An older one would ignore them, so the export stops at its template.
- A library that is broken on some phone would end the app at every start, before the launcher can offer the version that corrects it.
  So the engine keeps a note, `.dotnet_start` in the app's data folder, from before .NET starts until the first page is drawn
  (`StartGuard`, project setting `dotnet/android/guard_compiled_code`). If the last start of the same installation left its note, this
  one runs without the libraries: slower. The start after it tries them again; each further failure in a row costs ten starts without them.
  This is only the net under a crash, which still has to be found and corrected: a start that goes without the libraries writes one line
  to the log, and the bug report has it as "failed starts" from then on (how many in a row, the app's version, the device; kept in
  `failed-starts.txt` in the app's data folder). An update starts afresh, and a start the player left (home, another app) does not count.
- `tools/android/aot/client.aotprofile.xz` is the recording: names of methods, nothing of the game's data. A method that was renamed
  or changed its parameters since is left out without a word, so a new one now and then keeps the gain. Only the numbers in the names
  Godot generates for a node class (every new member moves them) are brought up to date at the export.

**A new recording** belongs to every stable release, and is due when the export says `AOT profile: make a new recording`: more than a
twentieth of the recorded methods of our own code is gone, or the recording is older than 30 days. With an emulator (its system image
must allow `adb root`, screen 3120x1440) that has the app set up with your game data, and a server of your own as the first in its list:

```sh
python3 -I tools/android/aot/record.py ../export/MS2Godot.apk --user <account> --password-file <file>
```

It installs the APK, logs in and plays for about four minutes: walk, fight, the main windows twice, two changes of map. Its help lists the
steps. `--by-hand` records what you play yourself, `--keep` adds to the recording there is. Commit `client.aotprofile.xz` afterwards.

## Put it on the phone with your own game data

The app holds no game files. You need the folder `Data` of a MapleStory 2 client of your own; there are none to download
here. What counts:

| Files | Size | Without them |
|---|---|---|
| `Xml`, `Resource` (without `Movie`), `Sound` without the voices | about 8.4 GB | the game does not start |
| Voices, `Sound/*Voice*` of each language | 0.5 to 0.8 GB | nobody speaks in that language |
| Films, `Resource/Movie` | 4.8 GB | the films do not play |

Install the app and open it. As long as needed files are missing, the first page names them and the ways to bring them:

1. **With a cable from a Windows PC.** Start the app once before you copy, so that it makes its folder. Connect the phone and
   choose File transfer in its USB message. On the PC open the phone, then Internal storage > Android > data >
   `org.ms2godot.client` > files, and copy the client's folder `Data` in there. The page sees the files arrive.
2. **From a folder on the phone**, an SD card or a USB stick: Choose the folder. Pick `Data` or the folder above it. The page
   checks the files, lets you leave out films and voices, and copies the rest into the app's folder, with the size and the
   time left. After a break, a full storage or a restart it goes on where it was. The originals stay, unless you turn on
   that each is deleted once its copy is checked, which needs less free space. Android hands out neither the folder
   Download itself nor the top of the storage: put the files into a folder of their own.
3. **On the SD card.** With a card in the phone the page offers to keep the game files there. The card's own folder
   (`Android/data/org.ms2godot.client/files` on the card) works for a copy by cable too. A slow card makes loading slow.
4. **With the copy script**, on Linux, on a Mac, or where the file transfer does not work: `copy-game-files.bat` for Windows,
   `copy-game-files.sh` for Linux and Mac, both beside the APK on [Releases](https://github.com/riyukuro/MS2Godot/releases). It needs adb
   from Google's [platform-tools](https://developer.android.com/tools/releases/platform-tools), unpacked beside the script, and
   USB debugging turned on in the phone's developer options.
   - Windows: drop the folder `Data` onto `copy-game-files.bat`, or start it in a command prompt:
     `copy-game-files.bat "<your client>\Data" --no-films`
   - Linux and Mac: `bash copy-game-files.sh "<your client>/Data" --no-films`

   Leave `--no-films` out to copy the films too. The script starts the app, checks the free space and copies what the phone
   does not have yet, so after a break start it again. It changes nothing on the PC and fetches nothing.

A server can have game files of its own, for example the global ones beside the Korean ones: open Add or Edit in the list of
servers and press the button for its game files. The same page opens. By cable copy them beside the first folder under a new
name, `Data2` for example; with the copy script set `MS2_TO=Data2`.

If the page says that Android does not let the app read the files, their folder was made before the app's first start:
delete `Data` on the phone and copy it again, or run `adb shell chmod -R a+rX` on it.

Uninstalling the app deletes its folder, the game files included. An update keeps them.

## Start it

Start it from the app list. The first start prepares the game once and takes long (about 10 minutes on the emulator): keep the
phone on power and the screen on. Later starts take under a minute.

Servers are added on the first page (Add). For a server on the PC the phone is connected to, run
`adb reverse tcp:<port> tcp:<port>` for the login port and each game port, and use 127.0.0.1.

For a pad, turn on the game pad in the game's options.

## Send a log

The app writes no log file; Android keeps the log:

```sh
adb logcat -G 16M; adb logcat -c                    # then start the game and do what goes wrong
adb logcat -d > ms2godot-log.txt                    # after it went wrong, or after the app closed
adb shell dumpsys meminfo org.ms2godot.client > ms2godot-memory.txt     # while it runs
adb exec-out screencap -p > ms2godot-screen.png
```

Name the phone, its Android version and its GPU with it. The log holds messages of other apps as well: read it through
before you post it, or keep only the game's own lines with `adb logcat -d -s godot:V DOTNET:V DEBUG:V AndroidRuntime:E`.

`wrong maximal instruction length of instruction ...` in it means a method too large for the phone's compiler: see
[stack-frames.md](stack-frames.md).

## Textures

The game's textures are BC1 to BC3 (DXT), which nearly every desktop GPU reads and most phone GPUs do not. The client asks
the GPU. If it reads them, nothing changes. If not, each texture is converted to ETC2, which every Vulkan phone reads,
the first time it is used: same size in memory as the original. The result is kept in the app's private folder
(`textures/`, up to 1 GiB, the longest unused go first; one town takes about 40 MB), so later loads only read it. User
interface pictures are not affected: they are uncompressed on every system.

A kept texture is named by the hash of the original file. The table `textures/entries.links` says which one belongs to an
entry of the game's archives, so that a later load does not read the original at all. A row counts only while the entry's
place, sizes and last 16 stored bytes (they end in the checksum of its content) and the archive's length and write time are
those it was made with. Otherwise the original is read and hashed again: nothing is converted twice because an archive was
copied or touched. The table can be deleted at any time.

With the option Texture detail at Reduced the pictures of maps, characters and items lose their largest level before they are
converted and loaded: half the width and height, a quarter of the memory. Pictures under 256 lines, faces, effects, the interface,
character select and creation, and the pictures players made stay as they are. A change shows from the next map on.

To see this path on a desktop, set `MS2_NO_BC=1` in a build with the test hooks. Desktop GPUs seldom read ETC2, so the
engine expands it there: the picture is the phone's, the memory is not.

## Settings a phone starts with

Where nothing is stored yet, a phone or a tablet starts with these. All are ordinary settings; what you choose wins, and
Reset in the options goes back to these values.

| Setting | On a phone |
|---|---|
| Graphic quality | the second lowest at most: simple shadows, the fewest effect particles |
| Resolution scale | FSR quality up to 1200 lines, FSR performance above, so the 3D scene is drawn at 700 to 800 lines |
| Resolution scale, slow graphics chip | up to 1200 lines one step lower: the 3D scene at about 480 to 640 lines; above, performance as usual. Never ultra performance by itself (Adreno up to 619, Mali-T, Mali-G31 to G57, G71 and G72; `PhoneDevice.cs`) |
| Texture detail | Reduced with 4 GB of memory or less, else Full |
| Frame rate limit | 60 |
| Shadows of the night lamps | off |
| Ray tracing | never available |

`MS2_PHONE=1` gives a desktop build with the test hooks the same start values. If a phone is still too slow, check
that the HDR option (the bloom) is off, then set the resolution scale one step lower.

While you are connected to a server and the app is in front, it asks Android to keep the Wi-Fi awake between packets
(`WIFI_MODE_FULL_LOW_LATENCY`; the permission for it is `WAKE_LOCK`, which Android gives without a question). Else a phone saves power
there, and an answer of the server can wait in the router.

## When the game dies on a phone

A phone keeps no log file of the game. Two things help instead:

- **The bug report text** (Interface > Client, "Copy info for a bug report") says how the last run that died ended, on
  Android 11 and newer: the reason the system wrote down (low memory, a crash in native code, not responding), the memory
  the game had, and the step it was in with the memory that was free when the step began. The steps are those of the start
  (`setup: ...`), of the graphics warm-up (`warm-up: ...`, `warm-up field: ...`) and of a field load (`field: ...`),
  `game/scripts/LoadStep.cs`. The line is in `last-end.txt` in the app's own folder. A device that cannot report kills for want
  of memory calls them "killed by a signal (2/9)".
- **A graphics warm-up that ended the game is not tried again** (`game/scripts/PipelineWarmupGuard.cs`): the next start goes on to
  the login, and the pipelines compile as they are met. A new driver, a new engine or new shaders try it once more. The
  report text says so, and so does the log (`pipeline warm-up: skipped`). Closing the app while it warms up does not count, unless
  the device calls that a kill by signal 9. A kill with the screen off counts (importance up to 325 in the system's record).
  A desktop skips it after the second such end in a row: one may be a power cut or a player who ended the game.

## Forward+ or Mobile

The app uses the engine's Forward+ renderer, the same as on a desktop, wherever it works. Some drivers refuse it: the shader
compiler `EV031.32.02.*` of Qualcomm's driver (seen on an Adreno 640) gives up on Forward+'s larger pipelines (`PSEUDOIMUL32
must not be seen here`), and what they would draw is missing. The engine's Mobile renderer has smaller shaders.

The choice (`src/Ms2.Formats/Options/RendererChoice.cs`, `game/scripts/RendererStart.cs`):

1. **Options, Graphics, Performance, Renderer** (phones only; `[render] renderer=auto|forward_plus|mobile`, `MS2_RENDERER`): a
   choice made there holds.
2. Auto takes Mobile on a driver with that compiler.
3. Auto takes Mobile where the graphics warm-up ended the game with Forward+ and Forward+ never finished one on that GPU
   (`renderer-failed.txt` in the app's own folder). A new driver or a new engine tries Forward+ again. Only an end the graphics can
   have caused counts (`CrashMarker.GraphicsDeath`): a crash in native code, or a kill while the game was on the screen. A kill
   with the screen off, an empty battery, "not responding" and closing the app do not. Android 10 and older do not say how a run
   ended: there every end counts but one before the phone's last start. Who has such a phone and wants Forward+ chooses it
   by hand; "Auto" goes back to Mobile.
4. Everything else is Forward+.

The engine takes its renderer before the game's code runs, so a phone that needs the other one starts the engine twice, each time
the game is opened. The log says `renderer choice: ...` with the driver's own description, and the bug report text says why. Each
renderer has its own warm-up.

Mobile costs less on a phone's GPU and looks nearly the same. Its colour buffer cannot be written by a compute pass, so the
screen effects are drawn over the scene there (`Ms2Bloom.Raster.cs`), with the same numbers:

| Effect | On Mobile |
|---|---|
| Bloom (the HDR option) and the glow of selected and quest objects | as on Forward+ |
| Outline of the target | as on Forward+ |
| Heat shimmer (its own option) | as on Forward+ |
| Depth of field | missing. No option of the game's windows turns it on, only `advancedEffect` in the options file |
| Colour conversion | drawn, by another way: the picture is as bright as on Forward+ |
| Colours above the brightest the screen has | each map mesh is limited before it is blended, as in the original. The sum of several additive layers over each other can come out brighter: the engine patch that limits it after each layer is for Forward+ |
| FSR | the scale works, the FSR filter does not: plain bilinear, so softer |
| Lights | the 24 nearest, as on Forward+ |

The memory at 1280x720, and in a portrait window of 1080x2340: the bloom's three targets 0.7 and 1.9 MB, held while HDR is on; the
copy of the scene for the heat shimmer 3.7 and 10.1 MB, made when a haze comes on screen and freed some seconds after it. The outline needs
none of its own. With HDR off and nobody outlined, no screen effect is drawn at all. The effects' pipelines are made in the first
frame, behind the loading cover.

The picture the glow is taken from (`GlowPass`) has half the width and height on Mobile: 3.7 and about 10 MB, a quarter of the full size
Forward+ keeps. On both renderers it is drawn only while something in view glows. One second after the last glowing object it
rests, and 10 seconds later on a phone (30 on a desktop) its memory is given back. While it rests, a view 16 lines high and a little
wider than the camera's looks for glowing objects. Whatever makes, places or shows a glowing model calls `GlowPass.Stir()`, which
has the picture drawn again in the same frame. Without that call a glow that was hidden in view and is then shown comes about two
frames late.

A driver that refuses one of these draws costs the effect that needs it and nothing else: the log says `renderer: Mobile, the driver
refuses the draw ...` with what is missing, and the game goes on.

`res://tests/screen_effects.tscn` compares the effects pixel by pixel; it runs on either renderer and wants the same colours. On
Mobile it also refuses each draw in turn.

All of the game's shaders build for Mobile. On a desktop, `--rendering-method mobile` shows it.

## Memory

Measured on the emulator, not on a phone (`dumpsys meminfo`, TOTAL PSS, in MiB):

| Where | Before | Now |
|---|---|---|
| A town, offline | 2214 | 1396 to 1420 |
| A town on a server, just entered | 2892 | 1710 |
| The same after a fight | | 1723 |
| The same 10 minutes later | | 1716 |

Changing maps adds to it. Two big towns on a server with all their npcs, 30 seconds after each change of map, two runs of
the build of 2026-12-25: 2244 and 2266 in the first town, 2164 and 2282 in the second, 2361 and 2464 back in the first.

The largest cut is engine patch 0047: the engine kept a parsed copy of every shader, about 770 MiB, and now parses a
shader when a pipeline first needs it. What is left in a town is about half native memory (Mono, the caches of the
graphics driver, fonts, shader sources) and half the managed heap (game tables, packs, models, the Flash runtime).
The emulator's graphics driver takes part of this for itself; a phone's driver will take another amount.

A second round, on a server with all npcs (2026-12-28; 20 seconds after each change of map; the first town, four other maps, the first town
again, then the home screen for a minute):

| Where | Before | Now |
|---|---|---|
| The first town | 2475 | 2062 |
| The four maps after it | 2503 to 2550 | 1952 to 2071 |
| Back in the first town | 2648 | 2103 |
| The home screen after that | 2589 | 2007 |

- A field that was left stayed in memory: the HUD, the own character's states and a stopped animation player held its player. It goes now,
  and the video memory no longer grows with each change of map.
- What was read only to build something goes once that is built: the npcs' keyframes, the entities of the static shadow casters, the table
  reader's arrays.
- Engine patch 0112 keeps no second copy of the pipeline cache (32 MiB).
- Engine patch 0113 maps the .NET assemblies from the APK. They are stored uncompressed in it for that: 68 MiB less memory, 66 MB more APK
  for each processor.

A third round, measured the same way (2026-12-28; one run each):

| Where | Before | Now |
|---|---|---|
| The first town | 2049 | 1587 |
| The four maps after it | 1955 to 2063 | 1451 to 1555 |
| Back in the first town | 2067 | 1590 |
| The home screen after that | 1944 | 1502 |

- Tables, texts, layouts, item and model files, quest and talk scripts are held packed and opened a part at a time when they are asked for
  (`BlockBytes`, `PackedRows` and `LazyRows` in `src/Ms2.Formats`). Opening one takes up to
  ten microseconds; what is asked for again and again, such as an item's data or its tooltip text, stays open.
- What was held twice is held once: archive names, the Flash classes' members, equal texts, mesh arrays the engine has too.
- What a load threw away again is not made: large arrays for textures, skinning and icons come from shared ones, so fewer holes stay
  between those that live.
- Phones collect a second time in the last frame the loading screen covers (about 0.1 s), and engine patch 0114 gives the holes back then.
- Engine patches 0115 and 0116 let a shader's compiled bytes go once loaded and keep its source once: about 70 MiB.

The emulator's own graphics layer holds about 270 MiB of what is left; a phone's driver will take another amount.

A fourth round looked at the highest moment of each step instead of a field at rest, because Android ends the game while a field loads
(2026-12-30; emulator with 6 GB, 3120x1440, empty shader and pipeline caches; process memory, swap and video memory together, in MiB;
the mean of three runs, and the lowest and highest). "Before" is the release of 2026-12-29:

| Highest while | Before | Now, Forward+ | Now, Mobile |
|---|---|---|---|
| First start: preparing the graphics | 1946 (1927 to 1960) | 1842 (1814 to 1865) | 1587 (1580 to 1593) |
| Character select | 1969 (1889 to 2103) | 1883 (1853 to 1917) | 1724 (1657 to 1768) |
| Entering the first field | 2492 (2472 to 2510) | 2337 (2318 to 2365) | 2215 (2159 to 2266) |
| Changing to a second, third and fourth field | 2579 (2559 to 2609) | 2380 (2362 to 2404) | 2234 (2185 to 2295) |
| Changing to a fifth, a big town | 2629 (2616 to 2654) | 2555 (2537 to 2566) | 2414 (2386 to 2453) |

At the character select the ranges of "Before" and Forward+ overlap; in every other row the three columns are apart. Entering the
first field took 15 to 16 s in all nine runs. The first session after an emulator start is left out: it can be much slower than the
later ones, whatever the build. Android ended the game in none of these runs, nor in earlier ones with 4 GB or with 1.5 GB free.

- The picture kept for the loading screen had 3D buffers of its own, up to 120 MiB at 3120x1440 on each change of map.
- The field left behind is collected before the next one is built, not after it (about 0.2 s under the loading screen).
- "Texture detail: Reduced" takes about 35 MiB of video memory off these moments (one run).
- Empty the caches before comparing two builds: the pipeline cache keeps what every build before had made, and the emulator's
  graphics layer holds the whole file in memory.

While the game is not in front it gives memory back (`game/scripts/BackgroundMemory.cs`), 3 seconds after the pause: windows' pictures and
atlases that are not open, models and textures nothing shows, the garbage of the managed heap, the C library's free pages. What the
field and the HUD show stays, so nothing loads on the return and the connection is not touched. It takes about 0.7 seconds in all, in four parts,
while nothing is drawn; a return ends it after the part that runs.
Android's own call that memory is short (`onTrimMemory`) lets the same caches go while the game is in front, at most once a minute.
The log says `memory: given back ...` with the numbers. Mono's collector does not compact its heap. Engine patch 0114 gives the free pages
between its large arrays back to the system after a collection (`game/scripts/LargeArrayHoles.cs`); the room of small objects that went stays
with the app.
