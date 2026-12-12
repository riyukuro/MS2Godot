# DLSS Ray Reconstruction (optional)

The path tracer (Options > Experimental > Path tracing) can hand its noisy image to an optional denoiser plugin. The
plugin in `engine/denoiser/ngx` runs NVIDIA DLSS Ray Reconstruction. It needs an NVIDIA RTX card and its Vulkan driver.

Neither the game nor this repository holds any NVIDIA file. The plugin is source code only: it is built on your machine,
against the NVIDIA DLSS SDK you download. The SDK comes under NVIDIA's licence, which is your own agreement with
NVIDIA. Read it before you download. The plugin you build is for your own install. Do not commit it or share it with
the game.

Without the plugin the game runs as before, and the Ray Reconstruction choices do not show.

## One command (release package)

The release package holds a `denoiser-setup` folder: our scripts and the plugin source, and no NVIDIA file. From the
package folder:

```
./denoiser-setup/setup-denoiser.sh                     # Linux
powershell -ExecutionPolicy Bypass -File denoiser-setup\setup-denoiser.ps1     # Windows
```

The script, in this order, and it stops at the first thing that is not right:

1. checks for an NVIDIA RTX card and a driver of 580 or newer (the minimum NVIDIA's Ray Reconstruction integration guide
   names for DLSS 4.5 and later), before it downloads anything;
2. checks for the tools: on Linux a C++17 compiler and the Vulkan headers (it names the packages of your distribution,
   for example `sudo pacman -S gcc vulkan-headers` or `sudo apt install g++ libvulkan-dev`); on Windows the Microsoft
   C++ Build Tools and the Vulkan SDK. When one is missing it prints the install command (`winget` on Windows) and stops.
   It never installs anything itself;
3. shows NVIDIA's licence for the DLSS SDK and asks you to type `yes`. Nothing else is downloaded before that.
   `--accept-nvidia-licence` (`-AcceptNvidiaLicence`) skips the question, for your own automation only;
4. downloads the SDK files the build needs (about 50 MB) from github.com/NVIDIA/DLSS into the game's user folder
   (`denoiser-setup` in `~/.local/share/godot/app_userdata/MS2Godot` or `%APPDATA%\Godot\app_userdata\MS2Godot`). Each
   file is checked against the SHA-256 in `sdk-pin.txt`, and a file that differs stops the script;
5. builds the plugin and puts `pt_denoiser` and NVIDIA's model library into the `denoiser` folder next to the game
   executable, then prints what to look for in the game log (step 3 of Install below).

The Linux route is tested end to end. On Windows the script's checks, download, hash and licence steps are tested, but
the plugin build with the Microsoft tools has not been run on a Windows machine yet: if it stops in the build, use the
manual route below and tell us.

Run it again any time: files that are already downloaded and match are not fetched again. `--uninstall`
(`-Uninstall`) removes exactly the files it installed and the folder it keeps its download and build in, also after a
refused licence or a failed build, and without the game folder being there. Use
`--game-dir <folder>` (`-GameDir`) when the script is not inside the package; the folder must hold the game executable. A package made before the setup folder
existed has none: use the manual route below.

The project ships no NVIDIA file. The script fetches the SDK to your machine after you accept NVIDIA's licence, and
the plugin it builds stays on your machine.

## Manual route

### What you need

- An engine build with the denoiser plugin hook (engine patch 0035 and later). A client build made on an older engine
  shows no Ray Reconstruction choice.
- The NVIDIA DLSS SDK, version 310.9 or newer: download a release from
  [github.com/NVIDIA/DLSS](https://github.com/NVIDIA/DLSS) and unpack it into a folder of its own, outside this
  repository.
- Linux: a C++17 compiler (`c++`, from gcc or clang) and the Vulkan headers (`vulkan/vulkan.h`; any recent
  `vulkan-headers` package, or the engine's `thirdparty/vulkan/include`).
- Windows: Visual Studio with the C++ tools and Git Bash. The SDK's libraries are MSVC libraries, so MinGW cannot
  link the plugin. Use the Vulkan SDK's `Include` folder for the headers. This route has not been run on a Windows
  machine yet either: if it stops in the build, tell us.
- An NVIDIA driver of 580 or newer (NVIDIA's minimum for DLSS Ray Reconstruction 4.5 and later). If NGX wants a newer
  one, the game log names the version it needs.

### Build

From the repository root:

```
engine/denoiser/build.sh --ngx-sdk <DLSS SDK folder> --out <out folder>
```

Add `--vulkan-include <folder>` when `vulkan/vulkan.h` is not in the compiler's default include path.

On Windows, run it from Git Bash started inside an "x64 Native Tools Command Prompt" so `cl` is on the path:

```
PLATFORM=windows CXX=cl engine/denoiser/build.sh --ngx-sdk <DLSS SDK folder> --vulkan-include <Vulkan SDK>/Include --out <out folder>
```

The out folder then holds the plugin (`pt_denoiser.so` or `pt_denoiser.dll`) and a copy of the SDK's Ray
Reconstruction model library (`libnvidia-ngx-dlssd.so.<version>` or `nvngx_dlssd.dll`). The default out folder,
`engine/denoiser/out`, is ignored by git.

### Install

1. Make a folder named `denoiser` next to the game executable (`MS2Godot.x86_64` or `MS2Godot.exe`; for the editor
   binary, next to the editor).
2. Copy both files from the out folder into it. On Windows the model DLL must be there, or Ray Reconstruction may not
   start. If the copy is missing, copy `lib/Windows_x86_64/rel/nvngx_dlssd.dll` from the SDK yourself.
3. Start the game with path tracing on. The game log has the line `Path tracing denoiser plugin ready: DLSS Ray
   Reconstruction (DLSS Ray Reconstruction)` at start (a line that says the plugin is "not used" names the reason). Once
   the options page or a traced map asks the plugin, a second line follows: `path tracing denoiser plugin: DLSS Ray
   Reconstruction status 2 ...` (status 2 = running; status 1 means it loaded but cannot run, and the line gives the reason).
4. Options > Experimental now shows:
   - **DLSS Ray Reconstruction**: the plugin denoises the traced image at full resolution (DLAA).
   - **Ray Reconstruction upscaling**: needs DLSS Ray Reconstruction on as well. It traces at half resolution and
     the plugin upscales. This is faster, at some loss of detail.

   Both are off by default, are saved with your options, and apply on the next map.

The plugin writes its own log, `pt_denoiser_ngx.log`, and NVIDIA's files to a `denoiser` folder in the game's user
folder (`~/.local/share/godot/app_userdata/MS2Godot/denoiser` on Linux,
`%APPDATA%\Godot\app_userdata\MS2Godot\denoiser` on Windows).

To turn the plugin off, delete the `denoiser` folder next to the executable.

## Notes

- The plugin is loaded once, at start, and only when path tracing is on. Changing the plugin needs a restart, and the
  Ray Reconstruction choices show only after a start with path tracing on.
- The first map with Ray Reconstruction on compiles its tracing shaders once. Until that is done the map shows the
  normal (not traced) image.
- If the plugin fails two frames in a row, the game shows the path tracer's own image until the view size, the mode
  or the map changes, and the game log says so. A size the plugin could not set up is not tried again on every frame.
- Without upscaling, Ray Reconstruction uses TAA's 16 camera jitter positions. 32 positions (NVIDIA's suggested
  minimum) were tried and showed no difference in still detail at 1280x720, so the count stays at 16.
- Release packages never carry a built plugin or any NVIDIA file: the package check fails on any file not on its
  allow-list and on any NVIDIA SDK file name (`nvsdk_ngx*`, `libnvidia-ngx*`, `nvngx_*`), and so does a CI check on
  the repository. The package holds only the `denoiser-setup` folder.

## Licence

The plugin source in `engine/denoiser/ngx/` carries an additional permission under GNU AGPL version 3 section 7
(`engine/denoiser/ngx/LICENSE-EXCEPTION.txt`) for linking it with the NVIDIA SDK. The permission covers only that
folder and does not change NVIDIA's terms. The plugin you build is still for your own install: NVIDIA's terms add
attribution and trademark rules for any build that is shared, and this project does not ship one.
