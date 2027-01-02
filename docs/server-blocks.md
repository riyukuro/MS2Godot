# Panels, places, marks and words of a server

[A window a server describes](server-windows.md) is opened, read and closed. Some things of a server belong into the game itself: a panel
beside the fight that counts points, a list in an empty spot of a window the game has, a mark over the place to go to, or a word that changes
how the client does one thing on this server. These are the **blocks**. The server sends what they hold, the client draws them and holds them
to its limits, and a press goes back as "this button of this panel". As with the windows, it is data: no scripts, no formulas, no colours.

This is extension bit 14 and command 13 of the [server extensions](server-extensions.md). A client that did not agree on the bit never gets any
of it, and a server that does not offer it sees no new packet. This page is all another server needs to write its side.

**In this release** the exchange, the limits and the player's switches are there, and the lists of names are empty: the client says in its hello
that it knows no part, place, mark or word yet, and refuses each one. They come one after another, each with its own lines under
[The names](#the-names). A server written to this page needs no change for that: it asks the hello what the client knows.

- [The four blocks](#the-four-blocks)
- [The names](#the-names)
- [A panel](#a-panel)
- [A mark](#a-mark)
- [A word](#a-word)
- [The exchange](#the-exchange)
- [When something goes](#when-something-goes)
- [Limits](#limits)
- [Presses](#presses)
- [What the player decides](#what-the-player-decides)
- [What a server must check itself](#what-a-server-must-check-itself)
- [Blocks in a data pack](#blocks-in-a-data-pack)
- [Versions and other servers](#versions-and-other-servers)
- [The server side in our fork](#the-server-side-in-our-fork)

## The four blocks

| Block | What it is | How it ends |
|---|---|---|
| Panel | A small box on the HUD, made of the same kind of parts as a server window | The server hides it, or the map or the connection ends |
| Place | A spot in a window of the game that a server can fill, with the same kind of body as a panel | The same |
| Mark | A sign, a picture or a short text at a point of the map or at an object, in the world, at the screen's edge, on the map or over a head | The server takes it away, its time is over, the player comes near, or the map ends |
| Word | One thing the client can do in another way, with its values. What a word can mean is fixed in the client | The server takes it back, or the map or the connection ends, as the word says |

No block changes how a packet of the game is read.

## The names

Everything a server can use has a name and a version, and the client's hello lists them all. A name is 1 to 40 of `a-z`, `0-9`, `_`, `-` and `.`.

| Group | Number in the hello | Names |
|---|---|---|
| Parts of a panel | 0 | none yet |
| Places | 1 | none yet. The HUD is the place `hud`; where marks can be shown are the places `mark.world`, `mark.map`, `mark.edge` and `mark.tag` |
| Signs of a mark | 2 | none yet |
| Words | 3 | none yet |
| Classes of the server's pack | 4 | none yet |

The hello can name one thing in several versions, and the client then takes each of them. What a version means never changes. Signs, and the
places of marks, are always version 1, and a word is known in one version only, because a message with a word does not say its version: another
meaning is another name there.

## A panel

```json
{
  "id": "points",
  "where": "hud",
  "title": "Points",
  "parts": [
    { "part": "text", "id": "line", "text": "Ten points win.", "buttons": [ { "id": "leave", "text": "Leave" } ] }
  ],
  "foot": [],
  "values": [ { "id": "red", "count": 1 }, { "id": "players", "count": 8 } ]
}
```

(`text` stands here for a part of a client that has it.)

| Field | |
|---|---|
| `id` | The server's own name of the panel, needed |
| `where` | `hud`, or `place:` and the name of a place, `place:<name>/2` for its second version |
| `title` | Up to 40 characters |
| `parts` | Each names its kind in `part`, and with `v` its version; without `v` it is version 1. The fields are those of [the parts of a window](server-windows.md#the-parts) for the kinds both have. A part with buttons or values needs an `id`. |
| `foot` | Up to 3 buttons at the end |
| `values` | The values that change often. Each has an `id` and, when it is several, a `count`. They are numbered from 0 in the order they stand here: above, `red` is number 0 and the players are 1 to 8. |

Differences from a window: a part, place or version the client does not know makes the **whole** panel refused, not only that part, so a server
looks into the hello first. A button can have no `cost` and no `ask`: who buys or agrees to something does it in a window. Every text, wherever
it stands, must show as it is: no control characters, no characters without a picture, none that turn the direction, no more than four
combining marks in a row.

**Body or values?** A body (Show) is for what rarely changes, values are for what moves: points, a rank, the seconds left. Values are small, and
they do not disturb the player's presses.

## A mark

```json
{ "at": { "map": 2000023, "x": 1500, "y": -300, "z": 450 }, "show": ["world", "map"], "picture": { "sign": "goal" }, "text": "Start", "near": 300 }
```

| Field | |
|---|---|
| `at` | `map`, `x`, `y`, `z` in the game's units, for the map the player is on, or `object`: the object id of a player, npc or other object |
| `show` | One or more of `world`, `map`, `edge` and `tag`. `tag` is over the head of an object, so it needs `object`. |
| `picture` | `{ "sign": ... }`, one of the client's signs, or `{ "pack": ... }`, a picture of the server's pack |
| `text` | Up to 24 characters: a text, or `{ "pack": ..., "plain": ... }` |
| `near` | The mark goes when the player is this close, 0 to 5000 |
| `radius` | A circle on the ground, 0 to 3000 |
| `seconds` | It goes after so many seconds, 1 to 86400 |
| `through` | Seen through walls; at most 8 such marks count |

A mark needs a picture, a text or a radius. A mark that moves is sent with the short Move, not anew.

## A word

A word has a name and one JSON value, which its own lines under [The names](#the-names) describe. Setting a word again replaces its value; when
the new value does not read, the old one is gone as well. "Back" brings back what the client does without the server.

## The exchange

All of it goes over opcode 0x7E00 with command byte 13, then a kind byte. Numbers are little endian. `str` is a u8 byte count and that many
UTF-8 bytes. `body` is u8 packing (0 plain, 1 raw deflate), i32 size unpacked, i32 size here, then the JSON.

Client to server:

| Kind | Fields | Meaning |
|---|---|---|
| 0 Hello | u8 format (1), u8 flags (bit 0: a phone), str language, u16 n, n times (u8 group, str name, u8 version) | Once a connection, right before the answer with the key (ResponseKey), and only when both agreed on bit 14. Up to 8192 bytes from the kind byte on, 512 names. A group the server does not know is skipped. The language is as in the windows' Hello. |
| 6 Press | u32 panel, u32 state, str part, str row, str button, u8 n, n times (str name, u8 type, value) | A button. The part is `foot` for a foot button, the row is empty outside a list. Then each `number` and `choice` of the panel, and what the place hands over: type 0 is an i64, type 1 a text with a u16 byte count. Up to 2048 bytes from the kind byte on. |
| 7 Asked | u8 what, u32 panel | 0: the player opened the window with this place. 1: the panel is not shown at the moment. 2: it is shown again. |

Server to client:

| Kind | Fields | Meaning |
|---|---|---|
| 1 Show | u32 panel, u32 state, u8 ends, then u8 packing 0 or 1 and the rest of a `body`, or u8 2 and str name | A panel or the filling of a place. The number is the server's choice, not 0. Sent again with the same number it replaces the one before; its values start empty. `ends` is 0 for the connection, 1 for the map. With packing 2 the body is the panel of that name in the server's pack. |
| 2 Values | u32 panel, u32 state, u16 n, n times (u16 number, u8 type, value) | Type 0 is an i32, 1 an i64, 2 a text with a u16 byte count, up to 80 characters. The state is that of the last Show; values of another state are left out. |
| 3 Hide | u32 panel | |
| 4 Marks | u16 n, n times (u8 act, u32 id, rest) | 0 put: u16 size and the JSON. 1 move: i32 x, y, z. 2 remove. 3 remove all, with id 0. |
| 5 Word | u8 back, str name, for back 0 a `body` | 0 sets the word, 1 takes it back. |

`state` is the server's number for what the panel looks like now; it goes up with each Show of that panel. A press names the state the player saw.

**When to send.** Words that count for the field have to be there before it: send them after the hello and before the field entry. What belongs
to a map (a Show with `ends` 1, every mark, and a word that ends with the map) is sent **after** the field entry of that map; the client
drops what it has of it when it leaves a map, and with that whatever came between leaving and entering.

**What does not read.** A message whose fields do not fit together is left out. A body that does not read closes that one panel, a mark that does not read
is not there, and the rest stays. After 64 marks of a packet that do not read, its other new marks are not read either. Each leaves a line in the client's log, one a second at most. Nothing a server sends here ends the connection
or stops the client.

## When something goes

| What happens | Panels | Marks | Words |
|---|---|---|---|
| The map changes | Those with `ends` 1 go | All go | Those that end with the map go |
| The channel changes | All go; the new channel sends its own | All go | All go |
| The channel changes without a loading screen (bit 7) | What was there stays on the screen for up to 5 seconds, until the new channel has sent its own. It takes no press and no values. | The same | The same |
| The line breaks and comes back (bit 5) | Stay | Stay | Stay |
| The connection ends | All go | All go | All go |

After a resumed line the server sends the values and marks as they are now. Values and marks sent in the gap are not worth keeping: only the
newest count.

## Limits

The client holds a server to these, whatever it sends. A server that stays below them loses nothing.

| What | Limit |
|---|---|
| Panels on the HUD | 3 |
| Places filled | 10 |
| A body | 16 KB for the HUD, 64 KB for a place, unpacked, 16 levels deep; 256 KB for all that is there |
| Shows | 20 in 10 seconds |
| In one panel | 40 parts, 200 rows, 20 numbers and choices, 20 options each, 3 buttons a part and row |
| Texts | 40 characters for a title or button, 500 for any other, 80 for a text value, 24 for a mark |
| Values | 3,072 numbers over all panels; a packet of 4 KB, 4 packets a second for a panel, 16 KB a second for all (32 KB at once after a pause) |
| Marks | 256 at places and 256 over heads; 1 KB each; a packet of 32 KB, 10 packets a second, 16 KB a second (64 KB at once after a pause) |
| Words | 16 KB for all values together, 5 a second (10 at once after a pause) |
| Coordinates | -1,000,000 to 1,000,000 |

The limits hold for everything that is on the screen together, not for each feature of a server.

**Too fast.** Values and marks over their rate are not lost: the newest state is kept and drawn at the allowed pace. A Show or a word over its
rate is left out. At four times the rate for 5 seconds the panel is closed, or all marks go until the next map.

These are the edges, not the aim. Players are on phone networks: keep all of it below 4 KB a second for one player.

## Presses

The client sends no press

- in the first half second after a button came, moved or changed. "Changed" is its text, picture, whether it is on, the title of its row, and what
  lies over it. The row's value, text and clock are not part of it. So a row **title** that changes every second makes its button impossible to
  press: put what moves into the value.
- for a finger or mouse button that went down before that, or on another button or row.
- while the game itself asks something (a question, a trade, a purchase, a login), and for half a second after it.
- in the half second after any window closed, of the game or of the server: the player's next press may have been meant for it.
- more than 5 times a second, counted over everything of the server: panels, places and windows.

A press goes out once and has no answer of its own. The server shows what came of it with values, a new Show or a window.

Nothing leaves the player's PC but what the three client kinds above hold: the names the client knows, its language, whether it is a phone, the
buttons pressed with the numbers beside them, that the window of a filled place was opened, and that a panel is or is not shown.

## What the player decides

The option page "From the server" starts with "Hide everything a server adds", which also has a key (Ctrl+H, the player can change it) and on a
phone an entry beside the chat and emotes. Under it, and grey while it is on, stand "Show what this server adds" with the server's name, which is
kept with that server and changes no other, one switch for panels and one for marks. What is hidden is kept and comes back at once.

The server is told only "not shown at the moment", at most once in 2 seconds for a panel. It is the same word when the player hid it, when a
window covers it and when a scene plays: a server can not learn which, and must not make a player pay for it. Changed values can wait until the
panel is shown again. The switches themselves are never told. A panel that nobody draws takes no press.

## What a server must check itself

The client's rules protect the player from the server. They do not protect the server: another program can send anything.

- **Each press.** Is this panel there for this player, in this state, with this button in this row, and is it on? Is every number in the range
  and step its part allows, every choice one of its options, and is exactly what the panel and its place hand over there, nothing more and nothing
  less? What a press does is decided from the server's own state alone.
- **How often.** Count the presses and drop those over 10 a second.
- **Where the player is.** No press before the player is in the field.
- **The hello.** One a connection; a second is ignored. Hold it to its limits before reading it.
- **What a player may know.** A mark or a value is on the player's PC when it is sent, whether it is drawn or not. Do not send where a hidden
  game master or the other team is.
- **A pack panel by its name** goes only to a client that answered the offer of the pack with that pack's hash. Send the body to any other.

## Blocks in a data pack

A [data pack](server-data.md) can hold blocks, so that they need not be sent each time:

```
blocks/panels/<name>.json     the body of a panel, up to 16 KB; the server shows it with packing 2 and this name; up to 64 files
blocks/words.json             { "words": { "<name>": <value>, ... } }: words that count from the start of each connection
```

In the pack's list they are loose files (`path`), and `requires` has the word `screen`, so that a client from before this page refuses the pack
with a clear line. The tool sets both.

The tool `server-data check` reads them as the client does and names each fault, also a part or word this client does not have. The client uses them
only on a connection whose server offered the very pack that is laid, by its hash: a pack laid by hand for one server does nothing at another.
For tries without such an offer, an author starts the client with `--server-data=<folder>` and `--server-blocks-anywhere`.

## Versions and other servers

- A **kind** the client does not know is skipped. A **field** it does not know is skipped too.
- A **part** or **place** that changes its meaning gets a new version, and the hello says which versions the client has. A **sign** or a **word**
  gets a new name.
- The **format** in the hello changes only when the exchange above does. Later formats may have bytes behind what is described here.
- A block that only one server and its client know is named `prefix:name`, with the prefixes of [server-windows.md](server-windows.md#versions-and-other-servers).
  The hello has room for them; the client of this page knows none.

## The server side in our fork

Bit 14 is offered only while a feature of the server uses it; without one nobody is sent a byte more. A feature registers itself at the start of
the server and gets one object for each player whose client said hello:

- `Knows(group, name, version)`: what this client has.
- `Show(body, forMap, pressed)`: a panel or the filling of a place. It gives back the panel, or nothing when the client does not know all of it or has
  no room. `Set(value, number)` changes a value, `Renew(body)` the body, `Hide()` ends it.
- `ShowFromPack(name, body, ...)`: the same, by its name to a client that has the pack.
- `Put`, `Move`, `Remove`, `RemoveMarks`: marks. `Word` and `WordBack`: words.
- `Entered`: the player stands in a new map; marks and the panels of the map are set here.

It numbers the panels, holds to all limits above, sends only the newest values and marks at the allowed pace, and hands a press to the feature only
after the checks of this page.
