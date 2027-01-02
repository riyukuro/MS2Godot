# Windows a server describes

A server can show a window that the client does not know beforehand: an event board, a ranking list, a small shop. The server sends what
the window holds, the client draws it in the game's own style on PC and phone, and a press goes back as "this button of this row". The
description is data. It holds no scripts, no formulas, no positions and no colours.

This is extension bit 13 and command 12 of the [server extensions](server-extensions.md). A client that did not agree on the bit never gets
any of it, and a server that does not offer it sees no new packet. This page is all another server needs to write its side.

- [A first window](#a-first-window)
- [The parts](#the-parts)
- [Texts and pictures](#texts-and-pictures)
- [How it is laid out](#how-it-is-laid-out)
- [The exchange](#the-exchange)
- [When a window may open](#when-a-window-may-open)
- [What the client holds the server to](#what-the-client-holds-the-server-to)
- [Versions and other servers](#versions-and-other-servers)
- [Five windows](#five-windows)
- [The server side in our fork](#the-server-side-in-our-fork)

## A first window

```json
{
  "title": "Event board",
  "parts": [
    { "part": "text", "text": "Defeat 10 monsters today." },
    { "part": "bar", "id": "kills", "value": 3, "of": 10 },
    { "part": "buttons", "id": "actions", "buttons": [ { "id": "claim", "text": "Claim", "on": false, "why": "Not done yet" } ] }
  ]
}
```

Another kill sends only `{ "set": [ { "id": "kills", "value": 4 } ] }`.

## The parts

A window is one JSON object (UTF-8, without a byte order mark). Whole numbers are written without a point or an exponent: `5`, not `5.0`.

| Field | Meaning |
|---|---|
| `title` | A text. Needed. |
| `parts` | The parts, from top to bottom. With tabs they stand above the tab's own parts, on every tab. |
| `tabs` | Up to 6 of `{ "id", "title", "parts" }`. The client changes tabs by itself and sends nothing. |
| `tab` | The id of the tab shown first; without it the first one. |
| `foot` | Up to 3 buttons that stay at the bottom while the rest scrolls. |
| `needs` | Names of parts without which the window makes no sense (see [versions](#versions-and-other-servers)), up to 40. |

Every part has `part`, its kind, and may have an `id`. A part that is changed later, or that holds something to press or to enter, needs one.

| Kind | Fields |
|---|---|
| `text` | `text`; `style`: `normal` (default), `heading` or `small`; another name is drawn as `normal` |
| `picture` | `picture`; `text` under it, optional |
| `items` | `items`: up to 8 item cells `{ "item": id, "rank": 1, "count": 1 }`. Each has the game's own item tooltip. `rank` is 1 to 6, `count` from 1. |
| `bar` | `value`, `of` (from 1); `text` before it, optional. The numbers stand on the bar. |
| `countdown` | `seconds` left when it is sent; `text` before it and `over`, the text at zero, both optional. The client counts by itself. |
| `buttons` | `buttons`: up to 3 side by side |
| `list` | `rows`; `empty`, the text shown when there are none |
| `table` | `columns`: up to 5 of `{ "title", "side": "left" or "right", "wide": 1 to 4 }`; `rows`; `empty` |
| `choice` | `options`: 2 to 20 of `{ "id", "text" }`; `value`, the id chosen first; `text` before it |
| `number` | `min`, `max`, `value`, `step` (1 without it); `text` before it. Whole numbers from 0 to 2147483647; `value` is `min` plus a whole number of steps. |

A **row of a list** has an `id` and any of `picture`, `title`, `text`, `items`, `value` with `of` (a bar), `seconds` (a countdown), `button`
and `mark` (true: drawn as the player's own or the chosen one). A **row of a table** has an `id`, `cells` (one text per column) and `mark`.

A **button**:

| Field | Meaning |
|---|---|
| `id`, `text` | Needed. |
| `on` | False: drawn off, not pressable. True without the field. |
| `why` | Why it is off; shown when the player presses or points at it. |
| `ask` | A text. The client asks it as a yes/no question first and sends the press only after yes. The question says first that it is the server's, then the cost, then this text. |
| `cost` | `{ "mesos": n }`, `{ "merets": n }` or `{ "item": id, "count": n }`. The client shows it on the question, in its own words. A button with a cost always asks, with or without `ask`. With `"times": id`, the id of a `number` part of the window, n is the price of one and the question shows the amount and the total. An amount of 0 costs nothing. |

An `id` is 1 to 40 of `a-z`, `0-9`, `_`, `-` and `.`. Ids of parts, tabs and foot buttons are unique in the window, ids of rows in their list,
ids of buttons in their part.

## Texts and pictures

A text is a string, or one of these objects, which the client puts in the player's own language:

| Object | Shows |
|---|---|
| `{ "key": "s_...", "args": [ ... ] }` | A text of the game's string tables; the args are texts themselves |
| `{ "item": id }`, `{ "npc": id }`, `{ "map": id }` | The name of the item, npc or map |
| `{ "player": "Anna" }` | A player's name: use it wherever a name stands alone, as in a ranking. A player in streamer mode sees a label in its place. At most 40 characters, no line break |
| `{ "number": n }` | The number as the game writes numbers: 18,250 |
| `{ "pack": key, "plain": "..." }` | A text of the server's data pack, `plain` where the client does not have it |

A string is shown as it is: no markup, no links, no colours. A line break is `\n`; a place of one line (a title, a tab, a column, a table
cell, a button) shows it as a space. An item, npc or map this client does not know shows its id, a key its name. An address in a text is
only text: nothing opens it.
The client names its language when it says hello, so a server can send its own texts translated. It says so once for
a connection: after a player has changed the language, the server's own texts follow at the next login.

A picture is `{ "item": id }`, `{ "npc": id }` (its portrait), `{ "sign": name }` or `{ "pack": name }`. The signs are `quest`, `done`,
`gift`, `mesos`, `merets`, `star`, `lock` and `clock`. A picture that does not exist leaves its place empty, and the texts beside it are
drawn as they are.

`pack` names what the server's data pack brings (extension bit 12), and the names are the pack's own:

- A picture `{ "pack": "example/token.png" }` is the pack's picture `server/example/token.png`: its path under `Resource/Image`, without
  `server/`. No other picture can be named this way, neither a file of the game nor one of the computer nor an address.
- A text `{ "pack": "board.title", "plain": "Event board" }` is the pack's text `$server:board.title$`, in the player's language, then in
  English, then the `plain` one. `plain` is needed, so a client without the pack never shows an empty line.

A client that cannot show data packs yet draws the empty place and the plain text.

## How it is laid out

The server says what belongs together and in which order. The client decides the rest:

- Everything between the title and the foot is one column that scrolls, the parts under each other.
- On a phone held sideways the rows of a list stand two by two, left to right and then down, where the player's text size leaves each enough
  width; so do the rows of a table that does not fit as one (below). On PC, and with large text, they stand under each other. Do not write
  "the row below" in a text.
- Texts wrap, except table cells and button texts, which are cut with "..." and shown whole in a tooltip. A row grows with its texts.
- In a list row the picture stands left, title, text, bar, countdown and items under each other, and the button right. Where the button would
  leave the texts less than half of the width (a phone held upright, large text), it moves under them.
- A table shares its width by the columns' `wide`. On a phone a table of more than three columns shows its first column as the row's title and
  the others under it as "column title: cell".
- On a phone what is read, a text as well as the words on a bar, follows the player's text size. Buttons keep their height.
- On PC the window is as high as it needs to be, up to a fixed height. On a phone it is a page over the whole screen with buttons of thumb size.

The same description gives both, at every text size the client offers. A server cannot ask which one it is, so it cannot depend on it.

## The exchange

All of it goes over opcode 0x7E00 with command byte 12, then a kind byte. Numbers are little endian. `str` is a u8 byte count and that many
UTF-8 bytes; `body` is u8 packing (0 plain, 1 raw deflate), i32 size unpacked, i32 size here, then the JSON.

Server to client:

| Kind | Fields | Meaning |
|---|---|---|
| 0 Offer | u8 format (1), body | Once at the end of each field-server entry. The body is `{ "entries": [ { "id", "title" } ] }`, up to 8: what the game menu shows, first at the top of the list of its adventure button (a press on the button itself still opens what it always did). May be sent again when the list changes. |
| 1 Open | u32 window, u32 revision, u8 cause, u32 act, body | A window, or the same window anew. The number is the server's choice, not 0, and not used twice on a connection. |
| 2 Change | u32 window, u32 revision, body | Some values of it. The revision is the last one plus 1. |
| 3 Close | u32 window | |
| 4 Answer | u32 window, u32 act, u8 result, body | Every press gets one: 0 done, 1 refused. The body is `{}` or `{ "text": ... }`, a line the window shows for a while. |

Client to server:

| Kind | Fields | Meaning |
|---|---|---|
| 0 Hello | u8 format, str language, u8 n, n times str part name | The answer to the first Offer of a connection: the kinds of part it draws. No window is sent before it. It comes at once, while the client still loads its field: a server that takes no requests before the player is in the field must take this one all the same, for it is not sent again. The language is `kr`, `en`, `jp`, `cn`, `fr`, `de`, `pt` or `es`. |
| 1 Ask | u32 act, str entry | The player chose a menu entry. The answer is an Open with cause 1 and this `act`. A server that has nothing to show sends nothing; the entry can be chosen again after 5 seconds. |
| 2 Press | u32 act, u32 window, u32 revision, str part, str row, str button, u8 n, n times (str part, i32 value) | A button. The part is `foot` for a foot button; the row is empty outside a list. Then the value of every `number` and `choice` of the window, a choice as the place of its option from 0. |
| 3 Closed | u32 window | The player closed it, or the client did not take it. |
| 4 Again | u32 window | A change did not fit. The server sends Open with the same number and the current revision. |

`act` counts the client's asks and presses on the connection from 1, never back. A **change** is

```json
{ "remove": ["goals/a"], "set": [ { "id": "goals/b", "value": 4 }, { "id": "foot", "buttons": [] } ], "add": [ { "to": "goals", "at": 0, "row": { "id": "c" } } ] }
```

done in this order. `list/row` names a row; `window` (its `title`) and `foot` (its `buttons`) are names of their own, so no part may use them.
`to` names a list or a table, and without `at` a row goes to its end. A change adds rows only, never parts.
`set` replaces exactly the fields it names, and `null` takes one away. `part` and `id` cannot be changed. A place in the list, a chosen tab, a
number the player entered and an open question all stay through a change, unless their own part or button is gone, or the change names the
`value` of that number or choice itself. An open question also closes, as a no, when what it asks about changed: the button's `text`, `on`,
`ask` or `cost`, or its row's `title`, `text`, `picture` or `items`. Of a tab, a change can set the `title` or remove it; other parts for a tab come with a new Open
under the same number, which keeps the tab, the numbers and the place in the lists too.

**Late and double presses.** The client sends a button once and draws it off until the Answer, at most 5 seconds. The server must not rely on
that. It refuses a press when

1. its `act` is not higher than the last one taken on this connection (a repeat),
2. the window is not open: the server sent it on this connection, and neither closed it nor got Closed for it,
3. the button is not there or not on,
4. that button, or the row it stands in, was changed in a way that alters what it does (`text`, `on`, `ask`, `cost`, `items`, or the row added
   again under the same id) after the revision the press names, or
5. a value is outside what the part allows, or belongs to a choice whose options were changed after that revision: it travels as the place of
   the option, which may be another option by now.

The revision of a press after a question is the one the question was asked in, and so are the numbers and choices: the player agreed to that
price for that amount.

Rule 4 looks at the button, not at the window: progress that moves in the same moment must not refuse an honest press. What a press does is
decided from the server's own state alone. The numbers in it are wishes.

**Lost connections.** A window belongs to one connection and one field:

- When the player changes map or channel, the client closes the window without a word and the server forgets it. A server that wants it back
  sends it as a notice, or the player opens it again.
- With session resume (bit 5) the missed packets come after the gap, so the window goes on. A press made in the gap is lost; its button comes
  back after the 5 seconds, and the player presses again.
- A press whose answer was lost with the connection was either done or not. The next Open shows which, because the server sends its state.

## When a window may open

`cause` says why the server opens a window, and the client checks it against what it did itself:

| Cause | Opens at once when |
|---|---|
| 1 act | `act` is an ask or press of this client from the last 10 seconds that opened nothing yet |
| 2 npc | the player talked to an npc in the last 10 seconds, and that talk opened nothing yet |
| 3 item | the same for the use of an item |
| 0 none | never |

Every other window comes as a **notice**: a small line with the window's title that the player presses, or leaves. A notice waits while the
player fights, trades, buys, talks, watches a scene or has a page over a phone's whole screen; that time does not count against the 60
seconds it stands. There is one at a time: a newer one takes its place. A server may send 3 a minute; the client answers the others with
Closed. A window that would open at once while a trade, a purchase or a scene is on the screen comes as a notice too.

There is one server window on the screen. When another one takes its place, or a notice is left or replaced, the client answers Closed for
the window that went, so a server has at most two open: the one shown and the one that waits as a notice. Esc, Back, the pad's B and the
close button always close it, whatever it shows.

## What the client holds the server to

| Limit | |
|---|---|
| Body, unpacked | 65536 bytes, 16 levels deep |
| Parts | 40 in `parts` and in each tab |
| Rows | 200 in the window |
| Texts | 40 characters for a title, tab, column or button, 500 for any other, the title of a row too; a character outside the basic plane counts as one. A text from the game or a pack is cut there. The title of a window, a tab or a menu entry and the text of a button or an option need something to see: not only spaces or characters without a picture. |
| Names | 64 characters for a `key` with up to 8 `args`, 200 of `a-z`, `0-9`, `_`, `-`, `.` and `/` for a pack's picture |
| Numbers and choices | 20 in the window |
| Values | 0 to 9007199254740991, a cost from 1 |
| Bodies | 100 in 10 seconds: Offers, Opens and Changes together |

The window as it is after a change is held to the same limits. A body over a limit, or one that is not what this page says, is dropped
whole: an Open is answered with Closed, a Change with Again (at most once in 2 seconds). Too many bodies close the window. Nothing a
server sends here ends the connection or stops the client.

**A server's window never passes for the client's.** The client draws the frame, and the server has no means to draw outside its column:

- The title bar always carries the client's own sign beside the cross: two stacked boxes, in a colour no window of the game uses there. The
  mouse over it, or a tap on a phone, says "From the server" with the name the player gave the server, and that the client never asks for a
  login password or offers a download in the game. At the first window of each server a small bubble says what the sign means. Nothing of the
  server's can lie over the sign or the cross, a press on the sign is never sent, and the sign's picture is none a server can use. The
  server's title has its own place and is cut before the sign.
- Each yes/no question of such a window and each notice carries the words "From the server" themselves.
- There is no part to enter text in, hidden or not. A window with a `number` part always shows the client's line "Never enter a password or PIN here.",
  and so does one with ten or more things to press, which could be a number pad: the buttons of all tabs, rows and the foot and the answers of
  a `choice`, on or off. Once there, the line stays until the window closes.
- There are no links, and no server window opens a web address.
- It does not open over a login, purchase or trade window, and none of those can be opened by a press in it.
- A button takes no press in the first half second after it came, moved or changed (its text, picture, cost, `ask`, `why`, whether it is on, or
  the title of its row), none from a finger or mouse button that went down before, none while the game itself asks something, and there are at
  most 5 presses a second over everything of the server. So a row **title** that changes every second makes its button impossible to press; the
  row's `value`, `text` and a countdown may change as often as you like.
- Control characters, characters that turn the direction of writing and more than 4 combining marks in a row make a text invalid.

A server owns its players' items and mesos anyway; `cost` is what an honest server says about a button. It does not limit what a server can do.

## Versions and other servers

- A **field** the client does not know is skipped. So a field may be added to a part whenever the window still makes sense without it.
- A **part** it does not know is left out, and a line of the client's own says that a part needs a newer client. A server sees the kinds a client
  draws in its Hello and can send something else instead. A part that changes its meaning gets a new name (`table2`), never a new meaning.
- With `needs`, a client that lacks one of the names does not open the window. It says so in its own words and answers Closed.
- The **format** number changes only when the exchange above does. Each side uses the lower of the two numbers.

**Names of other servers.** A part that only one server and its client know is named `prefix:name`, for example `myserver:wheel`. Prefixes are
in the list below, first come, first served, by pull request. A name without a prefix is one of this page. The same holds for whole features:
bits and commands are given out only in the tables of [server-extensions.md](server-extensions.md), one owner each, also to other servers. For
tries at home bits 56 to 63 and commands 240 to 255 stay free; no released client or server uses them.

| Prefix | Owner |
|---|---|
| `ms2godot` | This client and our server fork |

## Five windows

**Event board.** Goals of the day, each claimed once.

```json
{
  "title": "Event board",
  "parts": [
    { "part": "countdown", "id": "end", "text": "New goals in", "seconds": 30600 },
    { "part": "list", "id": "goals", "empty": "No goals today.", "rows": [
      { "id": "hunt", "picture": { "sign": "quest" }, "title": "Defeat 30 monsters", "value": 12, "of": 30,
        "items": [ { "item": 20000027, "count": 5 } ], "button": { "id": "claim", "text": "Claim", "on": false, "why": "Not done yet" } },
      { "id": "dungeon", "picture": { "sign": "done" }, "title": "Finish a dungeon", "value": 1, "of": 1,
        "items": [ { "item": 20000028 } ], "button": { "id": "claim", "text": "Claim" } }
    ] }
  ]
}
```

**Quest board.** Tabs, longer texts, an npc's portrait.

```json
{
  "title": "Requests",
  "tabs": [
    { "id": "open", "title": "Open", "parts": [ { "part": "list", "id": "open.list", "empty": "Nothing to do here.", "rows": [
      { "id": "r7", "picture": { "npc": 11000001 }, "title": "Lost letters", "text": "Bring three letters back to the post office.",
        "button": { "id": "take", "text": "Accept" } } ] } ] },
    { "id": "mine", "title": "Accepted", "parts": [ { "part": "list", "id": "mine.list", "empty": "No request accepted.", "rows": [
      { "id": "r2", "title": "Slimes on the road", "value": 4, "of": 10, "seconds": 5400,
        "button": { "id": "drop", "text": "Give up", "ask": "Give up this request? Its progress is lost." } } ] } ] }
  ]
}
```

**Reward claim.** One reward out of several.

```json
{
  "title": "Season reward",
  "parts": [
    { "part": "picture", "picture": { "sign": "gift" }, "text": "Thank you for playing this season." },
    { "part": "choice", "id": "which", "text": "Your reward", "value": "potion", "options": [
      { "id": "potion", "text": { "item": 20000027 } }, { "id": "ticket", "text": { "item": 20000028 } } ] },
    { "part": "items", "items": [ { "item": 20000027, "count": 10 }, { "item": 20000028 } ] }
  ],
  "foot": [ { "id": "claim", "text": "Claim", "ask": "You can choose only once. Take this reward?" } ]
}
```

**Simple shop.** An amount for all rows, prices, what is left.

```json
{
  "title": "Festival stall",
  "parts": [
    { "part": "text", "id": "purse", "text": "You have 340 festival coins." },
    { "part": "number", "id": "amount", "text": "Amount", "min": 1, "max": 99, "value": 1 },
    { "part": "list", "id": "goods", "rows": [
      { "id": "g1", "picture": { "item": 20000027 }, "title": { "item": 20000027 }, "text": "20 coins each, 80 left today",
        "button": { "id": "buy", "text": "Buy", "cost": { "item": 30000611, "count": 20, "times": "amount" } } },
      { "id": "g2", "picture": { "item": 20000028 }, "title": { "item": 20000028 }, "text": "Sold out",
        "button": { "id": "buy", "text": "Buy", "on": false, "why": "Sold out" } }
    ] }
  ]
}
```

The client does not guess whether a price is for one or for all: `times` says it. With 5 entered, the question names the amount 5, the
price of one, 20 coins, and the total, 100 coins. Without `times` the price is the whole price, whatever numbers the window has. When the
named `number` part is not in the window, the description is not valid.

**Ranking.** A table, the player's own row marked, pages by the server.

```json
{
  "title": "Fishing contest",
  "parts": [
    { "part": "table", "id": "top", "empty": "Nobody has caught anything yet.",
      "columns": [ { "title": "Rank", "side": "right" }, { "title": "Name", "wide": 3 }, { "title": "Points", "side": "right", "wide": 2 } ],
      "rows": [
        { "id": "1", "cells": [ "1", { "player": "Anna" }, { "number": 18250 } ] },
        { "id": "2", "cells": [ "2", { "player": "Ben" }, { "number": 9120 } ], "mark": true }
      ] }
  ],
  "foot": [ { "id": "back", "text": "Back", "on": false }, { "id": "next", "text": "Next" } ]
}
```

## The server side in our fork

The feature is off until `SERVER_WINDOWS` names a folder. Then a game connection offers bit 13, and every `*.json` file of the folder is one
event board: its title, its goals (what is counted, how often, the reward) and its texts. An operator writes the file and restarts the
channel; no client changes. A window that does more is a class: it builds the parts, answers presses, and the session keeps numbers,
revisions and the rules above. The fork's FORK.md describes both.
