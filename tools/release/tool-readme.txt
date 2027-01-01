server-data @NAME@ (@PLATFORM@ x86_64), the tool for server data packs of the MS2Godot client.
Source: https://github.com/riyukuro/MS2Godot/tree/@SHA@

A server data pack is what a server gives to its players beside their own game: new items, maps, names, pictures. This
program makes such a pack from your folder and says what is wrong with it. It is for the owner of a server; nobody needs
it to play. It is one file and needs no .NET. It reads your own KMS2 or GMS2 game install and holds no game files.

Open a @TERMINAL@ in this folder and try the example of your game:

  @RUN@ check @EXAMPLE@ --data "@DATA@"
  @RUN@ build @EXAMPLE@ --data "@DATA@" --out my-pack

--data is the game's Data folder, the one that holds Xml.m2d. example/kms is for KMS2 data, example/gms2 for GMS2 data.

  @RUN@ --help              the commands
  @RUN@ check --help        one of them
  @RUN@ --version           for which clients this program makes packs

docs/server-data.md explains what your folder can hold and how the server offers the pack. Keep the nifxml folder beside
the program: it describes the model files.

Is this file the one we made? The release it came from has SHA256SUMS.txt with a line for it. In the folder of the two
downloads,

  @SUM@

@SUMSAYS@
The client's "Update" button does not bring this program, and the signed text for that button does not name it: the sum
in SHA256SUMS.txt is the check there is. Take it only from the release page of the source above.

Licences: LICENSE.txt (MS2Godot, AGPL-3.0) and THIRD-PARTY-NOTICES.txt.
