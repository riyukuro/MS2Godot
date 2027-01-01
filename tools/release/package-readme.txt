MS2Godot @NAME@ (@PLATFORM@ x86_64), a test build of the MS2Godot client.
Source: https://github.com/riyukuro/MS2Godot/tree/@SHA@

It needs your own KMS2 or GMS2 game install: the build holds no game files.

Put the client's Data folder (the folder that holds Xml.m2d) beside @EXE@, and the game finds it. Otherwise the setup
screen of the first run asks for the folder and saves it to settings.cfg in the game's user folder
(~/.local/share/godot/app_userdata/MS2Godot on Linux, %APPDATA%\Godot\app_userdata\MS2Godot on Windows). niftools
nif.xml is bundled in the nifxml folder next to the executable. The environment variables MS2_DATA (the Data folder)
and MS2_NIFXML (a different nif.xml file) override them.

On first use the game builds its UI code from your client's files. It compiles that code with the crossgen2 compiler
in the data_MS2Godot_* folder. Keep the data_MS2Godot_* and nifxml folders next to the executable.

KMS2 data plays on the riyukuro/Maple2 kms2525 server fork, GMS2 data on upstream Maple2.
The game opens on a launcher: add a server as host:port, then connect.

A package of our releases looks for a newer one once a day, at the launcher (options, Backup & Support turns it off).
"Update" there downloads it, checks it and puts it in this folder's place. Your own files in the folder stay as they are:
MS2Godot-files.txt lists the game's. While that is under way there is a folder .ms2-update here; leave it alone.

@GC@

Optional, NVIDIA RTX cards only: the denoiser-setup folder holds a script that builds the DLSS Ray Reconstruction
denoiser for path tracing on your own machine. NVIDIA's SDK is not part of this package; the script shows NVIDIA's
licence and downloads the SDK only after you accept it. Run denoiser-setup/setup-denoiser.sh (Linux) or
denoiser-setup\setup-denoiser.ps1 (Windows PowerShell). More: docs/dlss-ray-reconstruction.md in the source.

@WEBVIEW@

Licences: LICENSE.txt (MS2Godot, AGPL-3.0) and THIRD-PARTY-NOTICES.txt.
