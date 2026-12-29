# Satori GC

The exported game runs on [Satori](https://github.com/VSadov/Satori), an experimental garbage collector for .NET, in
place of the stock .NET GC. The export swaps five runtime files; the game code and the .NET version (10.0.14)
stay the same. `MS2_GC=stock` exports with the stock runtime instead.

## Why

The stock GC stops every thread for its blocking collections and for the final mark of a background collection. The
numbers come from 40-minute scripted combat runs (warps, menus, waves of monsters), two at a time side by side with the
same steps: the stock export against a Satori export. Each pair ran once with Satori's default mode and once with its
low latency mode, which the game uses (below):

| data | run | pauses >= 16 ms | pause total ms/min | longest ms | RSS median / max MB | CPU s/min |
|---|---|---|---|---|---|---|
| GMS2 | stock | 79 | 101.8 | 204 | 4972 / 5033 | 59.4 |
| GMS2 | Satori, default mode | 15 | 23.8 | 310 | 4659 / 5684 | 59.4 |
| GMS2 | stock | 81 | 97.5 | 90 | 4920 / 4970 | 62.5 |
| GMS2 | Satori, low latency | 8 | 13.2 | 88 | 6291 / 6779 | 62.4 |
| KMS | stock | 76 | 87.3 | 100 | 5465 / 6902 | 61.0 |
| KMS | Satori, default mode | 8 | 28.8 | 375 | 5235 / 6627 | 60.8 |
| KMS | stock | 60 | 78.2 | 81 | 4476 / 5063 | 61.3 |
| KMS | Satori, low latency | 5 | 8.1 | 28 | 5686 / 6817 | 61.8 |

Satori collects generation 0 per thread: such a collection pauses only the thread that allocates. Its other
collections run beside the game, apart from short stops. In its default mode a full collection can also move objects
to undo fragmentation, and that stops every thread for a time that grows with the heap: the 310 and 375 ms pauses
above, both in the largest monster wave. Low latency mode does not move objects in full collections; it moves a few
sparse regions at a time within a 4 ms budget. That removed the long pauses. The cost is memory: the fragmented heap
held up to 1.8 GB more on GMS2 data. On KMS data it stayed within the spread of the stock runs. CPU use was the same.

Satori is one developer's project. Microsoft does not ship or support it. That is why the stock runtime stays one
switch away.

## Switching

`Ms2Gc` picks the GC of a self-contained publish, which is what a Godot export runs:

- `satori` (the default on linux-x64 and win-x64, the rids `satori.props` pins): the publish gets the Satori files.
- `stock` (the default on every other rid): the publish keeps the runtime files of the .NET SDK.

Satori is for the desktop exports only. Mobile exports (and macOS, which has no pinned build) take the stock runtime:
they need no setting, and `MS2_GC=satori` on such a rid stops the export.

A Satori export pins the .NET runtime pack, and the ReadyToRun compiler with it, to the release the Satori build was
merged with (10.0.14, `Ms2SatoriRuntime` in `satori.props`), so it works with any .NET 10 SDK: a newer SDK downloads
that runtime pack from NuGet instead of using its own newer runtime (once per machine: offline, the restore stops with
NU1301). Stock exports keep the newest runtime the SDK knows, and builds for the editor and the tests run on the
installed runtime as before.

A stock publish into a folder that holds an earlier Satori publish puts the stock files back (and the other way round):
the swapped files are copied on every publish.

Set it as the `MS2_GC` environment variable of the export command, or as an MSBuild property (`-p:Ms2Gc=stock`) of a
`dotnet publish`:

```
MS2_GC=stock godot-mono --path game --headless --export-release Linux ../build/linux/MS2Godot.x86_64
```

The publish names the GC (`GC: Satori 10.0.14-ms2 (linux-x64, from ...)` or `GC: stock .NET runtime (...)`). A Godot
export does not print it; it is in the MSBuild log of the export, below the Godot user data folder in
`mono/build_logs/<project hash>_ExportRelease/msbuild_log.txt`. The game names the GC it runs at the end of its boot
line: `UI code: ...; render thread: separate; gc: satori`. The GC recorder (`MS2_GCLOG`) writes it into its header too.

The game puts Satori into its low latency mode when it starts (`GCSettings.LatencyMode = SustainedLowLatency`;
Satori treats both low latency modes the same). `MS2_GC_LATENCY=interactive` in the game's environment keeps Satori's
default mode instead. The GC recorder header names the mode (`latency LowLatency`).

On Linux Satori asks the kernel for huge pages over its whole heap. Where none is free, the thread that touches a fresh part of the heap
first compacts memory in its page fault: 10 to 400 ms in one frame. Engine patch 0120 turns the request off (`DOTNET_gcTHP=0`,
`DOTNET_gcDecommitCards=0`) unless `DOTNET_gcTHP` is set already. The kernel still gives the huge pages it has at hand.

## Compaction under the loading screen

Low latency mode leaves the heap's free gaps where they are, so a long play holds more and more memory: 2 GB more in the
last hour of a run. In that mode a field load can end with one blocking collection that moves objects (Satori never
moves large objects, 32 KB and up, which have their own regions) while the loading screen still covers the field
(`gc: compacted under the loading screen of <field> in <ms> ms: ...` in the log). It takes 120 to 260 ms (median 130)
and stops every thread, but no frame of play is drawn then; the loading screen stays up that much longer.

It runs when there is something to give back (`Ms2.Ui.LoadMemory`):

- at the first load, and always when little RAM is left (less than an eighth of it, or than 2 GB on a machine with more
  than 16) and on phones and tablets with up to 8 GB;
- when the heap has grown by a sixteenth of the free RAM (at least 256 MB, at most 512) over the least a collection has
  left, or the whole process by twice that. The least, not the last: what a collection leaves goes up a little each
  time (objects that wait for their finalizer), and the level would go up with it.

Free RAM is what programs could still take without swapping: the available physical memory on Windows, `MemAvailable` of
`/proc/meminfo` on Linux and Android. Godot's `OS.get_memory_info()["available"]` is neither: on Windows it is the commit limit
(RAM and page file, taken or not, so never short), on Linux and Android the unused RAM plus the swap, without the file cache.

Every other load (the log says `gc: not compacted ...` with the numbers) starts a full collection in the background at the same place.
It moves nothing and stops the threads for a few ms at a time. Without it the garbage of several loads lies there together, with the
textures and buffers its dead objects hold, which show neither in the heap nor, on a graphics card with memory of its own, in the
process.

Fifteen changes between five towns, three runs of each case (42 loads, the first of a run left out):

| data | collection | load ms mean (median) | gc pause per load ms | peak of the process MB | peak of the heap MB | blocking collections per run |
|---|---|---|---|---|---|---|
| KMS | blocking at every load | 1204 (983) | 306 | 2833 to 3400 | 626 to 632 | 15 |
| KMS | the rule above | 980 (838) | 117 | 2934 to 3003 | 589 to 594 | 1 |
| GMS2 | blocking at every load | 1146 (1053) | 307 | 2812 to 2869 | 632 to 637 | 15 |
| GMS2 | the rule above | 993 (912) | 114 | 2939 to 2982 | 590 to 626 | 1 |

The same rule without the background collection, six runs: median peak of the process 3423 (KMS) and 3386 MB (GMS2) against 2902 and 2909,
of the heap about 1000 against 585, of the video memory about 395 against 325; its loads are 40 to 110 ms shorter on average.
In the 120 frames after a load a pause was seen in 4 of 280 loads with it (17, 18 and 21 ms, and 108 ms on a busy machine) and in 2 of 112
without it (42 and 55 ms). Started once the load has ended instead, 41 of 84 loads had pauses, up to 77 ms. `game/tests/load_memory` fails when the garbage of several loads lies together.

`MS2_GC_COMPACT_ON_LOAD=always` runs it at every load. `MS2_GC_COMPACT_ON_LOAD=0` turns it off, and the game then keeps Satori's default mode too: low latency mode without the
compaction is the one that grows.

The stock GC (the fallback, and the mobile builds) runs the same collection under the loading screen. Its full
collections never move the large object heap, so the dead tables, buffers and documents a load leaves there stay as
holes; the aggressive collection compacts them and gives the memory back. One warp out of the first town and back
(two covered loads, same build, compaction on and off):

| data | compaction | pauses under the loading screen ms | RSS MB | GC committed MB | large object heap MB (free in it) |
|---|---|---|---|---|---|
| KMS | on | 495, 284 | 2499 | 557 | 108 (0) |
| KMS | off | - | 2859 | 850 | 275 (189) |
| GMS2 | on | 354, 252 | 2489 | 568 | 105 (0) |
| GMS2 | off | - | 2846 | 887 | 306 (2) |

The pauses are longer than Satori's: the machine was loaded (load average 20 to 27 on 32 cores) and the stock GC moves
the large objects too. No frame of play is drawn during them.

The numbers come from scripted runs of 58 to 78 minutes of play on KMS data and 70 to 102 on GMS2 data (the combat
route above twice: warps, menus, waves of monsters), two at a time side by side. Pauses count only time outside the
loading screen; frame time is the median over the run. Host load is the median load average of the machine during the
run: other work ran beside them, and a loaded machine makes the same collection pause longer (the threads take longer
to stop), so compare rows of similar load. The second GMS2 default-mode row was meant as the default mode with the
compaction, but the compaction only runs in low latency mode, so it is a second sample of the default mode.

| data | run | pauses >= 16 ms | pause total ms/min | longest ms | RSS median / max MB | RSS last hour MB | frame ms | host load |
|---|---|---|---|---|---|---|---|---|
| GMS2 | stock | 95 | 67.8 | 277 | 4896 / 5640 | +1044 | 26.8 | 20 |
| GMS2 | Satori, default mode | 7 | 9.8 | 181 | 5626 / 7345 | +520 | 22.8 | 10 |
| GMS2 | Satori, default mode | 8 | 10.8 | 243 | 5567 / 7190 | +1604 | 23.3 | 3 |
| GMS2 | Satori, low latency, no compaction | 6 | 6.9 | 20 | 6621 / 7811 | +2042 | 22.1 | 3 |
| GMS2 | Satori, low latency, compaction on load | 6 | 7.3 | 31 | 5014 / 5705 | +731 | 22.9 | 6 |
| GMS2 | Satori, low latency, compaction on load (Godot 4.8) | 5 | 11.3 | 102 | 5783 / 6150 | -258 | 25.0 | 13 |
| KMS | stock | 96 | 92.0 | 139 | 4821 / 5700 | +2420 | 22.4 | 6 |
| KMS | Satori, default mode | 6 | 12.8 | 170 | 5390 / 7225 | +2444 | 21.3 | 10 |
| KMS | Satori, low latency, no compaction | 23 | 17.4 | 295 | 7291 / 9144 | +1916 | 27.8 | 20 |
| KMS | Satori, low latency, compaction on load (Godot 4.8) | 7 | 12.6 | 142 | 5448 / 6070 | 0 | 22.4 | 13 |

Every run grows, the stock one too: the game itself holds more memory over the play, whatever the GC. Low latency mode
without the compaction held the most on both data and never levelled off, and on KMS data one of its full collections
still stopped the game for 295 ms during a warp. Satori's default mode moves objects in full collections during play:
its longest pauses (170 to 243 ms) are those. With the compaction on load, low latency mode kept its short pauses and a
heap the size of the stock one.

The two runs marked Godot 4.8 ran on the engine the game moved to afterwards, side by side with each other. Their memory
stopped growing: the last hour held the same or less. Their longest pauses were full collections that Satori starts on
its own during play (about 100 ms on GMS2 data) and, on KMS data, a 142 ms wait for the threads to stop while the
machine was loaded; the compaction took 84 to 710 ms per load (median 143 on GMS2 data, 111 on KMS).

The compaction is an aggressive collection (`GCCollectionMode.Aggressive`). A forced one decommits nothing itself: on
average 0.8 to 0.9 GB stayed committed over the heap right after the load, and Satori's trimmer then keeps memory
committed up to the budget of its next full collection, twice the live heap (`SatoriRecycler::GetTrimBudget`). An
aggressive collection gives every free part back before the threads restart (`SatoriTrimmer::TrimNow`): 0.33 GB over
the heap stayed. Measured side by side, 3 loops of the combat route (2 to 2.5 hours) per run on Godot 4.8:

| data | compaction | committed after the load, mean MB | committed at loop ends MB | RSS at loop ends MB | RSS max MB | compaction median / max ms | play pauses >= 16 ms / longest ms |
|---|---|---|---|---|---|---|---|
| KMS | forced | 2018 | 1911 / 1938 / 1863 | 4693 / 4941 / 4926 | 5656 | 179 / 524 | 20 / 122 |
| KMS | aggressive | 1466 | 1710 / 1820 / 1812 | 4718 / 4897 / 4935 | 5665 | 178 / 481 | 23 / 48 |
| GMS2 | forced | 2399 | 2354 / 2359 / 2387 | 5004 / 5045 / 5230 | 5795 | 197 / 324 | 27 / 290 |
| GMS2 | aggressive | 1614 | 2036 / 2018 / 2020 | 4946 / 4958 / 5020 | 5557 | 193 / 613 | 25 / 68 |

The collection takes the same time. Play between two loads commits part of the memory again, so the loop ends hold
0.1 to 0.35 GB less, not the whole difference. The longest aggressive compaction (613 ms) was the first field after
the boot.

Without field loads Satori does not need the compaction to stay level: a run in one field for 100 to 120 minutes
(waves of monsters, menus, moves) grew 70 to 130 MB an hour after its first 10 to 40 minutes on Satori and stayed level
on the stock GC; the GC's committed memory stayed level on both, the rest was native memory.

A run from the editor or `dotnet build` uses the shared .NET runtime and so the stock GC. Only exports change. To run
the test scenes (`tools/scenes/run-all.sh`) on Satori, copy the .NET folder's `dotnet`, `host/` and
`shared/Microsoft.NETCore.App/` to a new folder, put the Satori files into its `Microsoft.NETCore.App/10.0.14/`,
and point `DOTNET_ROOT` at it. The runtime then reports its version as `10.0.14-dev` (a local build of the runtime).

## Where the files come from

`engine/satori/satori.targets` (imported by `game/MS2Godot.csproj`) replaces five stock files in the publish list:

| rid | runtime, JIT, CoreLib | data access (DAC), debugging (DBI) |
|---|---|---|
| linux-x64 | `libcoreclr.so`, `libclrjit.so`, `System.Private.CoreLib.dll` | `libmscordaccore.so`, `libmscordbi.so` |
| win-x64 | `coreclr.dll`, `clrjit.dll`, `System.Private.CoreLib.dll` | `mscordaccore.dll`, `mscordbi.dll` |

The DAC and DBI read the runtime's own data structures (the heap, threads, stacks) for `createdump`, `dotnet-dump` and
debuggers. They must come from the same build as the runtime (`coreclr.dll` records the build stamps of its DAC and
DBI), so the export ships the ones built with the Satori runtime. A dump of an export opens with them:
`dotnet-dump collect -p <pid>` (the runtime starts `createdump` itself, which also works where only a parent process
may trace) or a crash dump (`DOTNET_DbgEnableMiniDump=1`), then `dotnet-dump analyze <dump>`, with
`setclrpath <export folder>/data_MS2Godot_<platform>_x86_64` (where the export keeps the runtime) if the tool does not
find the DAC on its own. A local build reports the runtime version 42.42.42.42424, so a debugger that looks the DAC up
by version (`mscordaccore_amd64_amd64_<version>.dll`) needs the folder given the same way. The Windows runtime pack
also carries the stock DAC under that versioned name; a Satori export leaves it out, so no debugger picks the stock DAC
for the Satori runtime. A Godot export copies
`createdump` without its executable bit: `chmod +x` it first.

Threads, stacks and modules read as on the stock GC (`clrthreads`, `clrstack -all`, `clrmodules`, `dumpdomain`). The
GC heap does not: Satori gives the DAC no heap data (`GetGCHeapData` reads a pointer Satori leaves unset, a
`TODO: Satori` in its source), so `eeheap` and `dumpheap` stop the tool and `gcroot` fails. For a heap investigation,
export with `MS2_GC=stock`.

The export takes the Satori files from `<local app data>/MS2Godot/satori/<version>/<rid>/` (`~/.local/share/...` on
Linux, `%LOCALAPPDATA%\...` on Windows), or from `MS2_SATORI_DIR/<rid>/`. A missing file stops the export with a message that
names the build script, `MS2_GC=stock` and this page. `engine/satori/satori.props` pins the version and each file's
SHA-256; a file that differs from the pin also stops the export. A rebuild of the pinned source on another machine does
not give the same bytes: `MS2_SATORI_UNPINNED=1` (or `-p:Ms2SatoriUnpinned=true`) lets such files through with a
warning, for local builds only.

The files are not in the repository. Download them with `engine/satori/fetch.sh` or build them with
`engine/satori/build.sh` (both below).

`engine/satori/fetch.sh <dir> [rid...]` downloads the release `satori-<version>` (version from `satori.props`): one
archive per rid (`satori-<version>-linux-x64.tar.gz`, `satori-<version>-win-x64.zip`) and `SHA256SUMS`. Every file must
match its pin in `satori.props`, both as listed in `SHA256SUMS` and as unpacked; only the pinned files are kept, in
`<dir>/<rid>/`. It exits with 0 when every file matches, 3 when a file differs or is missing, and 1 when the release
cannot be downloaded. Point the export at them with `MS2_SATORI_DIR=<dir>`, or fetch into
`<local app data>/MS2Godot/satori/<version>` where the export looks by default.

## CI

The CI workflow (`.github/workflows/ci.yml`) fetches the release files with `fetch.sh` and publishes the .NET part of
the Linux and Windows exports with them (the `dotnet publish` a Godot export runs, on the runtime `Ms2SatoriRuntime`
names). A release file that differs from its pin (or is missing from a release that has `SHA256SUMS`)
fails the job: `fetch.sh` exits with 3 for that. Only when the release cannot be downloaded at all does the job print
the warning `Satori GC: The pinned Satori files could not be downloaded ...` and publish with `MS2_GC=stock`. The
publish log names the GC either way, and the job checks that it names the one it asked for.

Outside CI there is no fallback: an export without the Satori files and without `MS2_GC` stops with the missing-files
message. A release build that silently shipped the stock GC would bring back the pauses above with nothing in the log
to show it.

## Building

`engine/satori/build.sh <work dir> [source|linux|windows|install|package]` builds the pinned source:

- **Source.** VSadov/Satori, branch `10.0-based`, commit `8404655e4` (Satori on runtime 10.0.12), merged with
  dotnet/runtime tag `v10.0.14` (commit `6aa72daa2`, the runtime of the .NET 10.0.14 release). The merge has no
  conflicts. The script makes the merge commit with a fixed author and date and checks its tree (`87569a992`) and its
  id (`579afece5`), so the source is the same on every machine. The build passes `PatchVersion=14`, as the 10.0.14 release build did.
- **linux-x64.** Built in the .NET cross build image (`dotnet-buildtools/prereqs:azurelinux-3.0-net10.0-cross-amd64`,
  pinned by digest in `build.sh`), as the official Linux runtime is. The files then need glibc 2.27, like the stock runtime. `SATORI_DOCKER_ARGS` passes
  options to `docker run` (memory and CPU limits). `SATORI_NATIVE=1` builds on the machine itself instead.
- **win-x64.** Built on Windows: Git for Windows (Git Bash), Python 3, Visual Studio 2022 with the C++ workload and
  its CMake tools, long paths on. `build.sh <work dir> source`, then `build.sh <work dir> windows`. A build on an x64
  Windows host also builds the subset `clr.alljits`: crossgen2 needs one of those JITs to precompile CoreLib.
- **install.** Copies the files to `<work dir>/out/<rid>/`, writes `SHA256SUMS` and compares them with `satori.props`;
  `SATORI_INSTALL_DIR=<local app data>/MS2Godot/satori/<version>` also installs them for the export.
- **package.** Makes the release files `fetch.sh` and CI download from `<work dir>/out/` (both rids, every file matching
  its pin): `<work dir>/release/satori-<version>-linux-x64.tar.gz`, `satori-<version>-win-x64.zip` and `SHA256SUMS`.
  The archives hold `<rid>/<file>` with a fixed date, owner and mode, so they are the same bytes on every run, and
  next to the binaries the runtime's `LICENSE.TXT` and `THIRD-PARTY-NOTICES.TXT` from the source (MIT: the notice
  goes with every copy). They are
  published as the assets of the release tagged `satori-<version>`.

The build is the runtime's own subset build: `-subset clr.runtime+clr.jit+clr.corelib+clr.nativecorelib -c Release`.
The source with its build output takes about 6 GB.

## Updating

A new Satori commit, a new .NET servicing release or a new build image needs new pins in `build.sh`, a new `Ms2SatoriVersion`
(`10.0.<patch>-msN`), new hashes in `satori.props` and a new release `satori-<version>` (the `package` step); a newly
pinned rid also goes into `Ms2SatoriRids`. `Ms2SatoriRuntime` in `satori.props` names the .NET release the Satori build
replaces files of: a Satori export takes that release's runtime pack (and compiles its ReadyToRun code against that
pack's CoreLib), and a Satori export with another runtime pack stops.
