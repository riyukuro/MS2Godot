# Live server rates

The admin of a server changes its rates while it runs: the experience of monsters and of quests, the mesos, and the item drops. The change counts
at once on every channel, for everybody, without a restart. It lasts, or it is an event with a start and an end.

It is extension bit 16 with command 15 ([server-extensions.md](server-extensions.md)). This client shows the rates and has a window for them.
The original client gets the game's own notice, and the same amounts.

- [For the owner](#for-the-owner)
- [For the player](#for-the-player)
- [What a rate raises](#what-a-rate-raises)
- [The protocol](#the-protocol)

## For the owner

Only a character with the Admin permission may change the rates. The server asks for it at every request, whatever the client shows, and writes
every change to its log: who, what it was before, and what it is now.

| Command | |
|---|---|
| `/rates` | The rates of now, the lasting ones and the event. With this client it also opens the window. |
| `/rates set --all 2` | Everything at 2x until it is changed again. `--kill`, `--quest`, `--meso` and `--drop` are the single ones; what is not named stays. |
| `/rates event --all 2 --start "2027-01-09 18:00" --end "2027-01-11 06:00"` | 2x for a weekend, in the server's time. Without `--start` it begins at once; `--hours 48` stands for an end. |
| `/rates event off` | Ends the event or takes it back; the lasting rates count again. |
| `/rates off` | No event and everything at 1x. |

The window has the same: what counts now, the lasting rates, and the event. It takes percents (100 is 1x), and for the start and
the end of an event a day and an hour in your own local time.

| | Limit |
|---|---|
| Experience of monsters and quests, mesos | 0.1x to 100x |
| Item drops | 0.1x to 10x |
| Event | One at a time. It ends later than now and than its start, and starts and ends within 366 days. |

During an event its rates count in place of the lasting ones, they are not multiplied with them. A rate that the event does not name is the one
that lasts at the moment the event is set; a later change of the lasting rates does not reach into the event.

The World server keeps the rates, over a restart too, and its clock starts and ends the event. Nobody needs to be online for it. An event keeps its
times when the machine's clock is set. A server whose rates
were never changed stores nothing and tells the original client nothing.

**Servers on several hosts must have a `GRPC_SECRET`.** The World, Login and Game servers call each other on internal ports, and those calls need no
login: whoever reaches such a port can do all an admin can, the rates included. The ports listen on the server's own machine only, so one host
needs nothing. An owner who sets `GRPC_BIND_IP`, or runs the servers on more than one host in any other way, must set the same `GRPC_SECRET` on
all of them and keep the ports on a private network. Without one these
servers do not start and say what to write; `openssl rand -hex 32` makes a secret.

## For the player

A line under the ticker shows the rates while they are not 1x, and until when. A press on it opens the window with the whole list; the cross puts the
line away until the rates change. The chat tells of the rates at the entry when they are not 1x, and of every change.

The server list shows them too, before anybody logs in, when the server tells the list about itself ([server-info.md](server-info.md)). A server whose rates are not
1x has a small picture in its row; pointing at it, or tapping it on a phone, shows the rates and until when they count.

The experience and mesos in the texts of the quests are counted by the client, and this client counts them with the rates of now.

The original client is told of a change by a chat line and a banner, and by a chat line at the entry while a rate is not 1x. It gets the same amounts.
Its quest texts show them from the next login on, because it takes the factors for them once per login.

## What a rate raises

| Rate | Raises |
|---|---|
| Monster experience | What killed monsters give, a field boss's extra included |
| Quest experience | What completed quests give, of every kind of quest |
| Mesos | What killed monsters drop, and what completed quests give |
| Item drops | The items of killed monsters, those of a running game event included |

Nothing else changes: not fishing, gathering, crafting, dungeon clears, mini games, shops, mail or item boxes. At 1x every amount is the one it was
without this feature, to the last meso.

## The protocol

Little endian, on game connections that agreed on bit 16. Every packet is opcode 0x7E00, command 15, then a kind byte. A **rate set** is four i32
percents in this order: monster experience, quest experience, mesos, drops. A **time** is an i64 of seconds since 1970 (UTC).

### Server to client

| Kind | When | Before the state |
|---|---|---|
| 0 state | At the entry to the game, and at each change | nothing |
| 1 open | `/rates`: the same state, and the window opens | nothing |
| 2 answer | To a request of this client | bool done, unicode string: one line that says what went wrong, up to 300 characters, or empty |

Then, in all three, the state:

| Field | |
|---|---|
| bool | This player may change the rates. It only decides what the window shows. |
| rate set | The lasting rates |
| bool | An event is planned or runs; with it the event's rate set |
| time | The server's clock now |
| time, time | Start and end of the event, 0 without one |
| rate set | The rates that count now |

A connection that agreed always gets the state at the entry, at 1x too. The client refuses a packet with a rate outside the limits, an event that ends
before it starts, a time after the year 9998, or a byte too many, and keeps what it had. A kind it does not know is skipped.

The client decides what a server can make it show:

- The window opens once for each chat command (a line that begins with `/`), and within 10 seconds of it. Any other "open" counts as a state.
- The line of an answer shows only when the window has sent a request that is not answered yet.
- Eight packets count at once, and one a second after that. Of those that come faster only the newest counts, as soon as it may.

### Client to server

Kind 0, 35 bytes with the command and the kind. Any other length is dropped.

| Field | |
|---|---|
| byte action | 0 tell me the state, 1 set the lasting rates, 2 set the event, 3 no event, 4 no event and everything at 1x |
| rate set | A rate of 0 stays as it is; in an event it is the one that lasts when the event is set |
| time start | 0: at once |
| time end | |

A request of somebody without the Admin permission is dropped and logged, and gets no answer. Neither does one that comes too fast: a session has
10 requests at once, and one a second after that. The World server checks the numbers and times itself, and a
refused request changes nothing.
