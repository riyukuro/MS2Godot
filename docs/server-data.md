# Server data packs

A server can have items, maps, texts and pictures that the game's files do not have. Today its players need a second, whole copy
of the game folder for that. A **server data pack** holds only what the server changed or added. The client lays it over the
player's own game files while the player is on that server. The player's files are never written to.

State: the client's side and the author's tool are there. The server's side is a feature of the server the client is used with
([The server's side](#the-servers-side)). What is not built yet says so.

## In short

- A pack is a folder: `list.json` and the files it names, each stored under its SHA-256. The list's own SHA-256 names the pack.
- Tables and texts are changed **row by row**. A pack never carries a changed copy of a table the game already has.
- The client answers every read from the pack first and from the player's archive second, in one place.
- One pack at a time, for one run of the client. Joining a server with a pack restarts the client, as a server with an own game
  folder does today.
- A pack is data from strangers. No code of any kind can be in it, and one bad file refuses the whole pack.

## The pack

```
list.json
files/<sha256 in small hex letters>
```

```json
{
  "format": 1,
  "id": "example",
  "name": "Example pack",
  "revision": 3,
  "base": { "region": "KMS", "version": 2525 },
  "needed": true,
  "requires": [],
  "files": [
    { "rows": true, "size": 812, "sha256": "..." },
    { "archive": "Resource/Image", "entry": "server/example/token.png", "size": 5120, "sha256": "..." },
    { "path": "Sound/example.fsb", "size": 90112, "sha256": "..." }
  ],
  "assets": [ { "id": "...", "archive": "Resource/Model/Map", "entry": "example/gate.nif" } ]
}
```

| Field | Meaning |
|---|---|
| `format` | 1. Another number: this client cannot use the pack |
| `id`, `name`, `revision` | For people and for the folder's name in the author's tools. The client tells packs apart by the list's hash only |
| `base` | The game data the pack is made for: `KMS` 2525 or `GMS2` 12. It must be the data the player has |
| `needed` | true: nobody plays there without the pack. false: it may be left out (see "What may be left out") |
| `requires` | Words for abilities a client must have. A word the client does not know refuses the pack. `screen`: the pack has files in `blocks/` ([server-blocks.md](server-blocks.md#blocks-in-a-data-pack)) |
| `files` | Every file with its size and hash. One of three places: `rows` (row changes), `archive` + `entry`, or `path` (a loose file) |
| `assets` | New model ids for map objects (`urn:llid`), which the game keeps in an index of its own |

A field the client does not know is ignored. `requires` and `assets` may be absent; a pack without one of the others is refused. What must not be
ignored by an old client gets a word in `requires`.

Files are fetched one by one by their hash. After a change on the server only the new hashes are missing, so only they are fetched.
Files lie unpacked: the size in the list is the size in memory and on the disk. A web server may compress the transfer; the client
stops at the listed size.

`base` names the version of the game, not a patch of its texts. Players have slightly different files of the same version (a
translation, for example). Row changes still fit those, and that is one more reason for them.

## Row changes

A file with `rows` is JSON: a list of changes, each for one table or for the same table in each language.

```json
{ "changes": [
  { "file": "string/en/itemname.xml", "set": "key[@id='20000001']", "to": { "name": "Token of the Example" } },
  { "file": "string/*/itemname.xml", "add": "<key id='20999001' class='' name='Example Coin' />", "key": ["id"] },
  { "file": "table/example.xml", "remove": "group[@id='3']/v[@grade='2']" }
] }
```

`file` is an entry of the `Xml` archive. The game's names, attributes and elements are used as they are; the author's tool shows
them.

- **`set`** changes attributes of the named rows: `to` gives the new values, `null` takes an attribute away.
- **`add`** carries one whole element. `key` names the attributes that make it the same row as another one. If the base has a row with the same key,
  the new one takes its place, at the same position. If not, it goes to the end of its parent, or `before` / `after` a named row, which must be in the
  same parent. `in` names the parent; without it, the root element. `"key": []` says that the row is never the same as another one.
- **`remove`** takes the named rows out, with what is in them.

**Naming a row.** Element names from the root's children down, separated by `/`, each with conditions: `[@id='5']` (equal), `[@feature]` (has it),
`[not(@feature)]` (does not have it), `[2]` (the second of those that fit). A quote inside a value is written twice. Nothing else of XPath.

**Several rows with the same key.** The game's tables have them: one per feature, locale or grade. A name that fits several rows changes **none** of
them, unless a `set` or `remove` says `"all": true`. An `add` whose key fits several rows of the game adds nothing. The author's tool reports it as an
error and shows the rows, so the author adds a condition. For `add`, the attributes `feature` and `locale` always belong to the key.

**The base row is missing.** `set` and `remove` do nothing. An `add` goes to the end of its parent when its `before` or `after` row
is missing, and nowhere when its `in` is missing. The client goes on. With a pack from a folder (`--server-data=`) it writes one line to
its log for each change that found nothing; with a server's pack one line in all, which names no file. The author's tool counts it as an error against the author's data.

**Order.** Every name refers to the base table as the player has it, not to the result of an earlier change. The changes of a pack
apply in the order of the list and of the file; of two that set the same attribute the later one counts. Rows keep their order,
and added rows keep the order in which they were added. This matters: in many tables the later of two rows wins. A row that is removed is gone, whatever else
changes it. A row that an `add` replaces is the new row, whatever a `set` or `remove` says about the old one.

**Language folders.** `*` stands for exactly one folder: the change goes into each language the player's data has. A change that
names a language counts over one with `*`, wherever it stands. A server with English names only writes them once with `*`, and players
in every language see them. A `*` that fits more than 100 folders changes nothing.

**What the client does with it.** The table is changed when it is read. The changed rows are cut into the player's own bytes;
everything else stays byte for byte as it was. A base table that is not well-formed XML in UTF-8, or that declares another encoding, is not changed (none
of the tables is like that; six or seven effect files are). Neither is a table whose changes take too many
steps, or put more into it than their own texts and twice its size (256 KB for a small one), or more than 64 MB.

**Whole files** are only for entries that the player's data does not have, and for pictures, models and sounds, which have no rows. A
whole XML file for an entry the base already has is refused by the author's tool, with the hint to compare the two and write row
changes. The client leaves such a file out. One exception is by design: maps (`.xblock`), which are lists of
objects without a stable order; they are replaced whole.

**Copies of the game's own files.** A changed copy of one of the game's maps or models hands out the game's content, and the client cannot tell who
made a file. So the author's tool names, in one line each, the files that have the name of a file of the game. A file whose content is exactly that of
a file the game has, under whatever name, is refused: the player has it already, so name the game's own. A map changed by rows (add, move or remove
objects by their id) would need no copy at all. That is for a later version of the format, with a word of its own in `requires`.

Taking a whole file away is not possible in this version. Nothing we looked at needs it: a row that names the file can be removed.

## The layer

**One place.** Every reader goes through `PackSet` (`src/Ms2.Formats/Pack`). When it opens an archive, it builds the table of names of its
entries. A pack's files for that archive are put into the same table at that moment. From then on they are entries like all others:

- a read, a size, a stream: the entry says where its bytes are, in the archive or in the pack;
- "is there such a file", the list of all entries, the search by file name alone: the same table, so new items, maps, models and
  icons are found by every search without a change in the search;
- a table with row changes is an entry of the archive with a note; the read applies the changes.

**What it costs without a pack:** one comparison of a number per read. No look-up, no allocation and no longer way to a name.
Tests count the allocations of a read and compare them with the numbers from before.

**Loose files** follow the same rule: `PackSet` gives the path of a loose file, the pack's before the player's. Used by the sound
banks (`Sound/`). A sound bank with the game's name replaces the game's, a new one is found beside it.

**Readers that go past the shared set:**

| Reader | With a pack |
|---|---|
| Sound banks, by folder | Get the pack's files through the loose file rule |
| Font list `Resource/gfx/fontconfig.txt` | Not changeable by a pack (it names files to open) |
| Reading ahead of whole archives at the start | Unchanged: it warms the disk cache with the player's files |
| Hashes of the `Gfx` archive for the kept UI files | Unchanged: a pack cannot touch `Gfx` |
| Check of a picked game folder, copying a folder, the converter for UI files | The player's own files only, on purpose |
| Replays, viewers and probes for developers | The player's own files only |

**New models.** A map names its models by an id, and the game keeps the ids in an index archive. `assets` adds ids to that index. An id
that the game already has cannot be given to another file: replace the model's file instead.

A server finds the shape of a model (what one can stand on) by the same id, but it does not read the index: in the game's data the first eight digits of
an id are a number made from the model's path, and a server looks for that number. So a new model's id has to begin with it: FNV-1a, 32 bits, over the
path `/model/<archive's name>/<entry>` in small letters. `check` says the eight digits when an id begins with others. The rest of the id is free.

**One pack per run.** The pack is chosen before the first archive opens and stays until the client ends. Many things are kept in memory
by name (drawn icons, built models, parsed tables). With one pack per run none of them can come from another server.
Joining a server that needs another pack, and leaving it, restart the client. It is the same restart as for a server with its own game
folder, and it lands on the same server.

**Balance tables** ([server-extensions.md](server-extensions.md), bit 9) are laid over the changed tables, so they win: the server says there
what it really counts with.

## What the client keeps on disk

| Kept | Made from | With a pack |
|---|---|---|
| UI code, layouts, font and picture sheets | The `Gfx` archive | Same for all servers: a pack cannot change `Gfx` |
| Converted textures (phones) | Named by the hash of the texture's own bytes; the game's own are found again by their place in the archive | A changed picture has another name, so the old one cannot be shown. A picture the pack has a say in is never looked up by its place (`PackSet.StampOf`) |
| Compiled shaders | Shader text | Same for all servers: no shaders in a pack |
| Balance tables | Their hash | Unchanged |
| Packs | The hash of the list, each file by its own hash | Two servers with the same file keep it once |

So no kept file needs the name of a pack, and none has to be thrown away when a pack changes. A new kept file that is made from more than
one file, or named by anything else than its content, must take `PackSet.PackId` into its name.

## Safety

The author of a pack is a stranger to the player. The rules are checked by the client before anything of the pack is used. A pack
that breaks one is refused as a whole, with the reason. The author's tool uses the same code, so an author sees it first.

**No code.** Archives a pack may add to: `Xml`, `Resource/Exported`, `Resource/Image`, `Resource/Library` and `Resource/Model/*`.
All others are refused: `Resource/Gfx` (movies with code), `Resource/Shaders`, `Resource/Movie`, Lua, and any archive this page does not name.

**By content, not by name.** Each file must have an ending from this list, and its content must be of that kind:

| Kind | Endings | Checked |
|---|---|---|
| XML | `.xml`, `.flat`, `.xblock` | Well-formed UTF-8 that names no other encoding, no DOCTYPE, no own entities, depth, no web address. In a map also the number of objects and where and how large they are |
| Model | `.nif`, `.kf`, `.kfm` | Header of a version the client reads, block and string counts against the file's size. Then the whole file as the game reads it, and the sizes, counts and lengths it asks for against limits above the largest of the game's own models |
| Picture | `.png`, `.dds` | Header, size in pixels, bytes against the size |
| Animated texture list | `.ifl` | Plain text, file names without folders |
| Sound | `.fsb`, `.fev`, only as loose files in `Sound/` | Header, lengths against the file's size |

**Paths.** Only letters, digits, space and `_ - . ( ) + & ' ,` between `/`. No empty part, no `.` or `..`, no part that ends in a dot or a space, no
drive, no name that Windows keeps for devices, 200 characters at most. Two names that differ only in case are one name, which may come once. Files on
the disk are named by their hash only, so no name from a pack ever becomes a path.

**Limits:**

| What | At most |
|---|---|
| The list | 8 MB |
| Files | 20,000 |
| One file | 64 MB |
| All files | 1 GB |
| Row changes | 200,000, all files with row changes together 64 MB, one change 4 MB |
| Different tables with row changes | 20,000 |
| XML depth | 64 |
| One map | 100,000 objects with 500,000 settings |
| A place, size or range in a map (`.xblock`, `.flat`) | 1,000,000 from its origin, a number with an end; a scale 1,000 |
| A point of a model | 1,000,000 from its origin |
| Text keys of a sequence | 512 |
| A picture | 4096 x 4096 for a model, 2048 x 2048 in `Resource/Image`, 1024 x 1024 in its `item/` |
| Pixels of a PNG over 4 MB (four bytes each, eight with 16 bits a colour) | 256 times the file's size |
| Free disk space after the download | 1 GB must be left |

**Web addresses.** The game's tables hold addresses that a button opens in the browser. A value with a web address in it is refused, in a row change
and in a new XML file. An attribute whose name says that it holds one (`url`) cannot be set, and in an added row or a new file it must be empty. A row
of the game that has a web address can be removed, but not changed or replaced. A pack cannot send a player to a page.

**Damaged files.** A correct header proves little. Every reader that a pack can reach is run with damaged input: cut off, single bytes changed, counts and
lengths set to extremes. A reader may refuse a file or show nothing. It must not crash, not run on without end and not take memory that the
file's size does not explain. This is a test that stays, with a fixed seed.

**What a hostile pack can still do:**

| It can | What stands against it |
|---|---|
| Show ugly or offensive pictures and texts | The player said yes to this server; the pack goes when the server's entry goes |
| Give a cheap item the name or picture of a dear one, also in a trade window | The server hands out the items and could do that anyway. All its players see the same: names, texts and item pictures can only be in a needed pack |
| Write texts that ask for a password | A server can write such a text in the chat or a mail today. The login window, the pack's question and the security notices take their texts from the player's own files or from the client, never from a pack. The game itself has no other window that takes a password for the account |
| Make a map too heavy to play | The limits above; leaving the server ends it |
| Lead to a web page | It cannot: see above. A server can still name a page in a message of its own. The client then shows the whole address and asks first, as it does for links in the chat |
| Change another server's or the plain game | It cannot: one pack per run, kept by its hash, the player's files are only read |

**What may be left out.** A pack with `needed: false` may hold only models, sounds and pictures that are not item pictures. With names or
item pictures in it two players in one trade would see different things.

## Names for other parts of the client

Other features take a picture or a text from a pack, for example a window that a server describes. There is one kind of name for the game's own things and
for a pack's, and whoever uses it need not know which of the two it is.

**A picture** is named by its path in `Resource/Image`: `item/icon/20000001.png`, `server/example/token.png`. An author puts new pictures under
`server/`, where the game has nothing, so a later game file cannot have the same name.

**A text** is named by a word in the game's own form: `$item:20000001$`, `$npc:...$`, `$map:...$` as today, and `$server:<key>$` for a text the pack
brings. The texts lie in `string/<language>/server/text.xml` as `<key id="..." value="..." />`; keys have small letters, digits, `_` and `.`, 64 at
most.

**When it is missing** (no pack, an older pack, a mistyped name):

- A picture: the answer is "not there". The window keeps the picture's place empty in its given size. It is never searched for by file name alone,
  because that could find another picture.
- A text: the player's language, then English, then the plain text that came with the name, then an empty text. The word itself is never shown.

`ServerNames` in `src/Ms2.Formats/Pack` answers both: `Picture(name)` and `Text(name, language, plain)`, the second for `$server:` words; the game's
own words go through the game's own function. The names are checked by the rules for paths and keys above, because they come from a server too.

## The offer

Extension bit 12, command 11 ([server-extensions.md](server-extensions.md)). The login server and the game servers have it. In the
client: the packets, the address rule, the download and the store (`ServerDataTalk`, `ServerDataPlace`, `PackDownload`, `ServerPackStore`), the question
(`ServerDataForm`) and the start with a pack (`ServerDataStart`, `LiveSession.ServerData.cs`).

1. In the hello, the server offers bit 12. A client that knows packs asks for it. Original clients and older ones see nothing new.
2. The server sends command 11, kind 0, before it asks for the login or the key: the list's SHA-256 (32 bytes), `u8` needed, `i64` size of all
   files (each counted once, however many names it has), `unicode string` name, `unicode string` address. The first offer of a connection counts.
3. A client that asked for bit 12 answers with kind 1: the hash of the pack it runs with (zeros: none). A server with a needed pack takes no login
   from a client that answers another hash; the client would not log in either. A game server refuses nobody for a missing answer: that is for the
   login server.
4. The files are at `<address>/list.json` and `<address>/files/<sha256>`. Any web server can serve them; nothing has to run there.

**Clients that do not know packs.** The original client and older versions of this one never ask for bit 12. The server sends them no command 11 and
waits for no hash: they log in and play as they do today, also on a server whose pack is needed. They see what their own files have: an item of the
pack has no name and no picture there. `needed` is a rule for clients that know packs, not a lock on the server.

**Address.** `https` with a certificate the system trusts, on any host, as for the login ticket (bit 8). A self-hoster without a certificate can use
plain `http`, but only on the host the player already connects to. That gives a server no way to make a client ask other machines in the player's
network. An `https` address must not lead there either: when the server is on the open internet, the address that is connected to has to be a public
one (none of the ranges set aside for private networks, the machine itself, the link or groups, also when an IPv6 address carries it) or the server's
own. The address that is looked at is the one that is connected to; a name is not looked up a second time. A server that is itself in a private
network may name others there. No redirects. The hash comes over the game connection, and everything fetched is checked against it, so a plain `http` transfer can be cut or
watched but not changed by someone who does not also change the game connection. Someone who can do that can also do everything the server can.

**The download.** The list first, then each missing file by its hash, four at a time. Every answer has a cap: the list 8 MB, a file its size in the list.
A line that is silent for 30 seconds, or brings less than 64 KB in a minute, is dead; each file gets three tries. A pack larger than its offer said is
not loaded. 1 GB must stay free on the disk. What was loaded stays, so a broken or stopped download goes on where it was.

**A change during play.** A server keeps offering the pack it started with until it is restarted, so an owner who copies a new build throws nobody out.
When a needed pack is another one after a restart, the next channel or map change ends in the same question as the login.

**The question.** Before the first download the player sees the server's name from the player's own list, the pack's name, its whole size, and that
the pack changes how the game looks and reads on this server only. Yes or no. Esc, the back button of a phone and the cancel button of a pad never
say yes or no for good: they go back to the login screen, and a download that runs stops.

It is asked as soon as the login screen of a server opens, before anything is typed, so that the restart does not cost the player a second typing of
the password. For that the client opens one short connection, reads the offer and closes it without a login; only to a server whose hello offers bit 12. A pack
that changes between that and the login is asked about while the login waits. After a restart for a pack the client does not restart by itself again for the same
question, so a server that offers another pack every time cannot keep a client restarting.

One set of rules (`ServerDataForm`) and two windows: `ServerDataWindow` on a desktop, `ServerDataPhoneWindow` on a phone. Check: `server_data_window` (no
server; `--looks` measures every step in every language), and `server_list` for the lines of the edit window.

- **No** to a needed pack: back to the login screen. It is asked again at the next try. Another server is picked the way it always is, in the server
  list when the client starts.
- **No** to an optional pack: the game goes on without it. Asked again when the pack changes, not before.
- **Yes** also covers later changes of this server's pack up to 50 MB each. A larger one is asked about, with its size.

**Phones.** The size is shown. Over mobile data the download needs a second yes, also for changes. A stopped download goes on where it was, file by
file. The screen stays on while it loads.

**Checking.** After the download each file is checked as in "Safety", once; the window shows how far the check is, and it can be stopped like the
download. The result is kept beside the list by its hash. At each start only names
and sizes are compared; a read checks the hash of a file the first time it is used in a run. A file that is found damaged is deleted and loaded again at the next
start. Loose files (`Sound/`) are given to the sound engine by their path, so for them it stays at the check after the download and the sizes.

**Removing.** The server's edit window shows the pack's size and name, with a button to remove it; after a no the same line has a button to be asked again. Both
take effect when the dialog is saved. Removing the server removes its pack. Files that another
server's pack also names stay. What no server of the list names any more, like the older build of a pack, goes when the client opens
the server list; a client that is always started for one server from the command line never does. Several clients may share one store: the one that loads or uses a pack holds it, and only a client that has it alone deletes.
Anything a later version of the client makes from a pack and keeps goes with that pack.

**Players who cannot restart by themselves.** The Flatpak client cannot start itself again. It offers to close, and the next start goes on to the
server, as for a server with its own game folder.

## Whole archives (not built yet)

Some servers have changed so much that whole archives are easier. The same list can name them: an `archives` field with the archive's path, and for
its two files size and hash. `requires` then has the word `archives`, so that a client without it refuses the pack instead of running with half of it.
An archive from the list stands in the place of the player's archive of that name; rows and files of the pack are laid over it.

The rules stay: only the archives that a pack may add to, and every entry checked as a file of a pack would be. This needs higher limits, which the
player's question shows, and so it is a step of its own.

## The server's side

A server reads items, npcs and maps out of the same game files when it fills its database. An owner must write a change once, so the pack's source
folder feeds both: `build` writes what the players load, `merge` what the server's import reads.

**Merged folders.** The import opens the archives with a library of its own, which has no layer. So `merge` writes a copy of a game folder in which the
changed archives are new and all else are links to the game folder. It costs the room of the changed archives only, and the import needs no change.
The row changes go through the client's own code, so server and client cannot read them differently. The output has to be a new folder; the game folder
is never written to, and a merge that fails leaves nothing. Each changed entry is read back before the folder gets its name.

**Which folders a server's import reads** depends on the data:

- **GMS2 data:** one `Data` folder for both. One `merge` does it.
- **KMS data:** two. The client's folder gives the tables that came in with the newest client; the import's own folder has an older layout, with a file for
  each item, npc and map, and the `Server` archive. Merge both, the second with `--import`:

  ```
  server-data merge mypack --data <client's Data> --out merged/client
  server-data merge mypack --data <import's Data> --out merged/import --import
  ```

  `merged/client/Xml.m2d` and `merged/client/Resource/Exported.m2d` are then the played client's files for the import, `merged/import` its data folder.

Set the server's `DATA_PACK` to the folder that `build` wrote *before* the import. Without it the import stops, and says so, when the pack changes skills or
(KMS data) items. Keep the links that `merge` leaves beside the archives: through them the import finds the game's own files. Values a pack gives an item go
before the played client's. After a change, `--only <tables>` imports only what changed and takes the tables along whose files changed too. Restart the
servers after it.

With `--import`, new rows of `itemdata/*.xml` and `table/fielddata.xml` are written as the files `item/.../<id>.xml` and `map/<id>.xml`, which stand in
their place there. That layout has an item's slots and colours in the item's own file, so they are taken from the `ItemModel` row that the item names (the
pack's, else the look of the game with that number); without them the server would let no one put the item on. Changes to
`skilldata/` rows are not written into this folder: the server's import takes a skill's numbers from `merged/client`, and checks them (levels, effects,
range, costs). Changes for npcs and effects, which the older layout has as files of their own, are named and left out: what the server should know of them
goes into `Server/Xml/`. Pictures and sounds are not merged, no server reads them.

**A map of your own needs a walking mesh too.** The server moves npcs on a mesh that the import makes from the map's blocks. Run the import with
`--missing-navmesh` (it makes only the meshes that are not there yet; a map whose walls or floors you changed later needs `--run-navmesh`, the import names
such maps at its end), then build the game server again and start it: the mesh is copied next to the
program by the build. Without it the server runs, names the map in its first lines, and refuses everyone who wants to go there.

**Before you take a pack away, or a map out of it,** move every character off its maps. The players' clients do not have the map any more, so a character that
was left there has no ground: it falls, is put back and falls again until a GM moves it somewhere else. Nothing crashes and nothing is lost. Items of the
pack that players still own stay in their bags, as a number without a name or a picture, for as long as the server's database knows them.

**For the server only.** `Server/...` and `rows/server/*.json` are files and row changes for the `Server` archive (drop tables, shops and other things only a server
reads), and under `Server/Xml/...` and `rows/server/Xml/...` for the tables of the folder that has that archive. They never get into the players' pack.

**What `merge` can not write:** an archive in several parts, a name with a comma (the archives' own lists are split at commas) and an empty file. It says so.

**The offer.** The server is given the built pack's folder and the address where the players find it. It reads `list.json` once at its start: the hash, the
size, the name and `needed` are the pack's own, so they can not be set wrong. It then offers bit 12 and sends the offer as above. See the server's own pages for its settings.

## For authors

An author's folder:

```
pack.json              id, name, revision, base, needed, assets
rows/*.json            row changes
Xml/...                new files, laid out like the archives
Resource/Image/...
Sound/...
blocks/...             panels and words of the server (server-blocks.md, "Blocks in a data pack")
rows/server/*.json     row changes for the server only (rows/server/Xml/: for the import's own tables)
Server/...             files for the server only (Server/Xml/: for the import's own tables)
```

The last two are left out of the players' pack. The tool says how many there are; `merge` uses them.

The tool is a download of its own beside the client in each [release](https://github.com/riyukuro/MS2Godot/releases):
`server-data-<number>-windows-x86_64.zip` or `server-data-<number>-linux-x86_64.tar.xz`. It needs no .NET and no source. Unpack it, open a
command prompt or a terminal in its folder and type

```
server-data <command> ...          (Linux: ./server-data)
```

`README.txt` in it says how to check the download. `server-data --help` lists the commands, `server-data check --help` explains one, and
`server-data --version` says for which clients its packs are. A release can be without the tool when it could not be made; take the one of an
earlier release then.

The exit code is 0 when all is well, 1 when something is wrong, with a line for each fault that names the file, the line where there is one, and
the reason, and 2 when the command itself is not right.

From the source (`tools/server-data`) it runs with the .NET SDK, version 8 or later, and for models the source's `external/nifxml`
(`git submodule update --init external/nifxml`): `dotnet run --project tools/server-data -- <command> ...`

`<game folder>` is the game's `Data` folder, the one with `Xml.m2d`.

| Command | Does |
|---|---|
| `show <name> --data <game folder> [--find <text>] [--all]` | Prints rows of the game's tables, each with the name that a row change gives it, and finds the names of files |
| `check <folder> --data <game folder> [--all] [--nifxml <file>]` | All rules of the client, and every row change against the game's data |
| `build <folder> --data <game folder> --out <folder> [--all] [--nifxml <file>]` | Checks, then writes `list.json` and `files/` |
| `merge <folder> --data <game folder> --out <folder> [--import] [--all] [--nifxml <file>]` | Checks, then writes a copy of the game folder with the pack in it for a server's import ("The server's side") |
| `compare <game folder> <changed folder> --out <folder> [--nifxml <file>]` | Writes an author's folder from the differences of two game folders: row changes for tables, whole files for the rest. It lists what a pack cannot carry |

Many files of one folder with the same fault take one line; `check` and `build` with `--all` have a line for each. For the files that
can not be in a pack, `compare` writes `left-out.txt` into the new folder, which names them all and is no part of a pack.

Models are checked with `nif.xml`, the description of the model files that the client has too. The tool takes the one of `--nifxml`, else the one
the variable `MS2_NIFXML` names, else the copy beside itself. A pack with models that cannot be checked is refused, by the tool and by the client.

The folder `example` beside the program (`tools/server-data/example` in the source) has a small author's folder for each of the two data sets: a potion with another name, a new item with an own icon,
and a small map laid out by us from parts the game has. The map file names those parts and holds nothing of them.

A map of your own needs, besides its ground: a `SpawnPointPC`, where players arrive; two `MS2Bounding` objects, one at a low corner and one at a high
corner around everything a player may reach (without them nobody can take a step); a row for the map (`table/fielddata.xml` in KMS data, a file of its
own in `map/` in GMS2 data); and `Xml/mapxblock/<name of the map file>.xml` for the sky, the fog and the small map. The tool names the first,
second and last when they are missing.

A file or a folder in the author's folder may be a link. The tool follows it, and warns of each file that lies outside the folder, as it would be
given away with the pack: read these lines before you build a folder that came from somebody else.

To try a pack, start the client with the user argument `--server-data=<built folder>`. It is a setting for developers and authors and in no menu.

A pack must hold only what its author may give away. The tool does not put a table's unchanged rows into a pack, it refuses exact copies of the game's
files, and it names those that stand in the place of one. It cannot know who made a picture.

### First steps

Take the example of your data set as the start: copy `example/kms` or `example/gms2`, and give the pack an `id` and a `name` of its own
in `pack.json`. The name of a file in `rows/` is free, and one file may hold changes for many tables.

**Finding things.** `show` takes a part of a table's name, and `--find` a text or a number that stands in the row:

| To find | Command (each with `--data <game folder>`) |
|---|---|
| The row of an npc's name | `show string/en/npcname.xml --find "Orange Mushroom"` |
| The tables that have a row for a number | `show .xml --find 21000001` |
| An item to copy, KMS data | `show itemdata/132.xml --find <id>` (132: the first three digits of the item's id) |
| The same, GMS2 data | `show item/1/32/<id>.xml` (each item has a file of its own) |
| Icons, models, map parts | `show Resource/Image/item/icon/132`, `show Resource/Model/Item/spatha`, `show Resource/Exported/he_ground_grass` |

It prints the row's name as `set` and `remove` take it, and the row itself, which is the pattern for an `add`. It does not take pictures and
models out of the archives; that needs a program that unpacks `.m2d` files.

**Another name for an npc:**

```json
{ "file": "string/*/npcname.xml", "set": "key[@id='21000001']", "to": { "name": "Mushroom of Mine" } }
```

**A new weapon** with a model of the game and an own icon needs four things. Copy the first two from a weapon like it, and use an id that the game does
not have:

1. The item. KMS data: an `add` to `itemdata/132.xml`. GMS2 data: a new file `Xml/item/1/32/<id>.xml`. `slotIcon` names the icon, `itemPreset` the look.
2. The look, which names the model. KMS data: an `add` of an `ItemModel` row to `itemmodel/132.xml`. GMS2 data: a new file
   `Xml/itempreset/1/32/<id>.xml`.
3. The icon: a PNG under `Resource/Image/server/<your name>/`, named in `slotIcon` as `./Data/Resource/Image/server/<your name>/sword.png`.
4. The name: `{ "file": "string/*/itemname.xml", "add": "<key id='13299901' class='longsword' name='Sword of Mine' />", "key": ["id"] }`.

**A new map:** the example has one with everything it needs; see above for what that is.

The pack only tells the client what these things are. The server must know the item, the map or the npc as well before a player can meet it.

**What `check` says.** An error is something that a client would refuse or that does nothing, for example a row that is not there. A warning can be
meant: among others, a row or a map that names a picture, model, map or map part that neither the game nor the pack has. The client draws nothing for
such a name. `check` does not know what a value means: whether an item is too strong, or a number stands where a word belongs.

**When a value is wrong all the same.** Where the client expects a number and finds none, that row counts as 0 or is left out. If the changed
tables cannot be read at all, the client uses the player's own for that run, and its log names the pack.
