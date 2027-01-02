# Planned restarts

The owner of a server announces a restart. Everybody reads when it comes, why, and how long it takes. This client then counts down, waits while
the server is away, and comes back by itself: same character, same channel where that is possible, no password asked.

It is extension bit 15 with command 14 ([server-extensions.md](server-extensions.md)). The original client and a server without the bit
see nothing of it: that client reads the shutdown and system notices it always had.

## For the owner

`/restart 30 New maps --down 15` announces it, `/restart` with another time moves it, `/restart cancel` takes it back, `/restart status`
shows it. At its time the login closes (staff still get in) and every player is saved and sent away. The owner stops and starts the servers,
or sets `RESTART_STOPS_SERVER=true` for the World: then the channels and the World end themselves for a service manager that starts them
again. The login and the web server are not stopped by it. An owner who restarts only the channels opens the login again with `/restart cancel`.
If nobody restarts the World at all, the login opens by itself an hour after the server was expected back.

After the World has started again, and at least one channel with it, the waiting players are let in. Two things send the players who are
still waiting to their password instead, and nothing is lost by it:

- The server is closed to players for more than an hour after the World's start.
- The World starts a second time after somebody has logged in, yourself included. So test before you open the login, or let it run.

## For the player

A line under the ticker shows the time left and the owner's reason. The cross folds it away until the last minute, or until the time moves; a press on
it says the whole announcement again in the chat. The chat also tells of it ten, five and one minute before.

When the connection ends because of the restart, the login screen comes up with the game's message box over it: the owner's reason, when the server is
expected back with a countdown, and a button that ends the waiting at any time. Its text goes on in place. The wait ends by itself with a word about
why when the server does not come back in time, is another server, has other data than this client runs with, or does not take the note. The player
then logs in as always. After a return, a later login out of the lobby asks for the password again, because the client has none.

A client that got no note (it came in during the last seconds) waits too, but can only see that the restart is over. It then says that the server is
back, and the player logs in. Nothing proves that server's word, and the client sends it nothing but the question.

## What the client keeps

A session resume does not cover a restart: nothing of the old session is left. And this client does not keep the password. So the server gives a
**return note** for the announced restart. The client holds it in memory only, never on disk or in a log, with a key pair made for it. Both are
dropped when the restart is taken back, when the client is back, when the player leaves the wait, and when the game closes.

## The protocol

Little endian. Keys are P-256 points (X, then Y, 32 bytes each, big endian), signatures ECDSA with SHA-256 (r, then s, 64 bytes). A
signature is over an ASCII label without an end mark, then the fields named.

Three key pairs:

| Key | Made by | Private half | For |
|---|---|---|---|
| Note key | World, per plan | In the World's memory, gone with the restart | Signs the notes |
| Server key | World, per plan | In the plan's database row | After the restart, proves that this is the server that gave the note |
| Client key | Client, per plan | In the client's memory | Proves that the one who shows the note is the one who got it |

### Before the restart (game connection)

Every packet is opcode 0x7E00, command 14, then a kind byte.

| From | Kind | Body |
|---|---|---|
| Server | 0 plan | plan id 16, i32 milliseconds left, i32 seconds down, i32 seconds to spread the return over, unicode reason |
| Server | 1 no restart any more | nothing |
| Client | 0 may I have a note | plan id 16, client key 64 |
| Server | 3 note | plan id 16, server key 64, note 153 |
| Server | 2 down now | plan id 16, i32 seconds down, i32 seconds to spread the return over |

The time is a time left, so the player's clock does not matter. A moved restart is a plan with the same id, and the note stays good. The note is for
the account of the connection that asks; the client names none. A session gets one note per plan.

```
note = u8 version 1 | plan id 16 | i64 account | client key 64 | signature 64
       the note key signs "M2EX return note" | all before the signature | password 32
password = SHA-256 of "M2EX return password" | u8 0, or u8 1 and the stored password hash (UTF-8)
```

The password's part is not in the note. The World puts in what is stored with the account at that moment, so a note made before the password
was changed does not fit after it.

### After the restart (login connection)

Once for each of the two logins (server list, then characters), each on a connection of its own:

| From | Kind | Body |
|---|---|---|
| Client | 1 who are you | plan id 16, client nonce 32 |
| Server | 4 proof | server nonce 32, signature 64: the server key signs "M2EX return server", plan id, client nonce, server nonce |
| or Server | 5 not now | u8: 0 wait and ask later, 1 this plan is not known, log in yourself |
| Client | 2 the note | note 153, signature 64: the client key signs "M2EX return client", u8 login type (1 server list, 2 characters), plan id, client nonce, server nonce, server key |
| Client | ResponseLogin, as always | empty id, empty password |
| Server | LoginResult, as always | |

The client shows the note only after the proof fits the server key it was given before the restart. The server takes the note when all of this holds:
the plan is known and its time has come, the note has logins left (3 to the characters, 20 in all; one refused for maintenance or a full
server is not counted), the account did not log in by itself since the restart, the client's signature fits the key inside the note and
this connection's nonces, and the note's signature fits. Then it goes on as at any login: account, address and machine bans, maintenance,
full server, an account that is already online.

Refused notes are counted by address like wrong passwords, as many and for as long (`LOGIN_TRIES_PER_ADDRESS`, 60 in five minutes), in a count
of their own. Good notes are not counted, so a whole household comes back at once.

A note is good from the restart's time until one hour after the server was expected back, and never longer than an hour after the World's start.
A login of the account with its password, or with a ticket, ends its notes at once.

While the server is away the client only asks the first question (kind 1), looks at the answer and closes the connection. The note goes
out once the answer is a proof and the client's own moment in the spread has come.

### In the database

One `server-info` row per announced restart: `Return-` and, in hex, plan id, public note key, private server key; its date is when the notes end. It is
written by `/restart`, and removed when the restart is taken back, when the notes end, and at the first login after the restart. From then on
only the World's memory takes the notes. An owner who never gives the command has no such row, and
nothing else is written, made or timed: the World reads the table once at its start.

## Who can do what

**Somebody who reads the line** (the game socket is plain) sees the plan, both public keys, the note, nonces and signatures. None of it logs in: a new
login connection has a new server nonce, and the answer to it needs the client's private key, which is never sent. Recorded
signatures do not fit another connection, nor the other login type. They learn the account number, which the plain login result shows as well.

**Somebody who changes the line** can do here what they can do to every plain connection: put their own key in the client's request and get the
note, or take over the connection once it is logged in. That is no more than they have today, where the session is theirs to take, with one
difference to know: a note got that way opens the account once more after the restart, for the hours the note is good. It gives no password. A
server that needs more than this has to protect the whole socket.

**A copied note** alone is worth nothing: it names the client key, and whoever shows it has to sign with that key. The
copy of a whole client's memory is a stolen session, as today.

**A stolen database row** (a backup, a read-only leak) holds the public note key, so nobody can make a note with it, and it opens no account. It
holds the private server key: with that, and with the players' connections led to another machine, a false server could pass for the real one in front of waiting
clients. It would be shown notes, and they stay worthless there too: the client's signature covers the nonce of the connection it was made on. A
false server that passes everything on to the real one is the case above (changing the line), and needs no key for it. Before the restart's time
the key is of no use: no client asks for a proof yet. After the first login the row is gone and its key with it, but for copies made before; those
give what is said here, until the last client has stopped waiting. Somebody who can **write** the database does not need a note.

**Another server at the same address** cannot sign with the server key. It learns a random plan id and a nonce, and the client stops: it says so, shows the login screen
and sends neither note nor password. So does a server that answers without the extension.

**A player** can take a note only for the account they are logged in on. A ban holds at the return as at every login. A changed password ends every note
made before it, and so does the account's own login after the restart: whoever still waits somewhere with a note then is asked for the password. Taking the
restart back before its time ends all its notes.

**Many clients at once:** each asks for its note some seconds after the plan came, at a random moment. After the restart each looks whether the server is up at growing, random
distances, and logs in at a random moment inside the spread the server named (about 50 players a second, 5 s to 10 min). A full or closed server makes it
wait again with a longer pause.

**The World's own failures:** how often a note was used is in memory. So a World that stops again after the first login takes no note when it is
back. One that stops before anybody was in takes them as before. A World that stops before the announced time knows no plan when it is back: the channels are told that there is no restart any more.
