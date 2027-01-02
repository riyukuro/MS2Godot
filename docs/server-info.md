# What a server tells the server list

The server list can show more of a server than its name and its signal: how many players are online, a text, a picture, its rates while
they are raised or lowered, and buttons for its Discord and its website. All of it comes from the server itself, and only from a server whose owner turned it on. Any other server
looks in the list as it always did.

- [For server owners](#for-server-owners)
- [What the player sees](#what-the-player-sees)
- [The limits](#the-limits)
- [What the client does with it](#what-the-client-does-with-it)
- [For other servers](#for-other-servers)

## For server owners

Write a JSON file, put the picture beside it, and name the file in the environment variable `SERVER_INFO` (in our fork: a line in `.env`).

```json
{
  "text": "Friendly server for evenings after work. Dungeons every night at eight. Beginners are welcome!",
  "picture": "banner.png",
  "discord": "https://discord.gg/example",
  "website": "https://example.org",
  "most": 200
}
```

| Name | Meaning |
|---|---|
| `text` | One line of plain text, shown as you wrote it |
| `picture` | A PNG file, its path seen from the folder of the JSON file |
| `discord` | The address behind the Discord button, your invite: `https://discord.gg/...` or `https://discord.com/...`. Any other page belongs in `website`. |
| `website` | The address behind the Website button, a page on the internet |
| `players` | `false` keeps the number of players to yourself. Without it the number is shown. |
| `rates` | `false` keeps the server's rates to yourself. Without it they are shown while they are not 1x ([live-rates.md](live-rates.md)). |
| `most` | How many players your server is for, shown behind the number online: `37 / 200`. It is what you write here, no limit that the server holds. |

Every name may be left out. Comments and a comma behind the last entry are fine.

The login server reads file and picture once, at its start. A change needs a restart of the login server. A file with a mistake in it stops
the start with one line that says what is wrong, so that you see it and not your players. Use an invite that does not expire.

Everybody who can reach your login server can read all of this without an account.

## What the player sees

The number of players stands in the row of the server. Picture, text and buttons stand beside the list (on a phone, on the server's own
page) under the heading "From the server", for the server that is chosen.

The server's rates stand there too while they are not 1x, with the time they end when they belong to an event, and only while the server answers.

A press on Discord or Website does not open anything yet. A question shows the whole address, and the web browser opens it after a yes. The same
question stands before every other web address that a server sends, a table names or a player writes. After a no, the client drops further
addresses that the server sends by itself for a minute, and for five minutes after the next no.

"Always open this site" holds for that one site (its `https` address and port) on that one login server, and a page of it opens without a
question at most once in 30 seconds. The client gives an address to the browser and sees nothing after that: a site that is always opened can
send the browser on to any other site. Options, "Web sites...", shows the list and takes sites off it.

In streamer mode none of it is shown.

## The limits

| | Limit |
|---|---|
| Text | 160 characters, one line. No control characters, no invisible ones, not only blanks, and none that change the writing direction; up to four accents on one letter. Markup has no meaning and is shown as it is written. |
| Addresses | `https://` only, 200 characters, a site name with a dot, no user name or password in it. A name in another alphabet is written in its `xn--` form, so that the question cannot show a look-alike. The Discord address is of `discord.gg` or `discord.com` itself, without a port. No address of somebody's own computer or home network. |
| Picture | PNG, 512 KB, 1024 x 512 pixels. It is fitted into a field twice as wide as high, never stretched: 560 x 280 fills it. |
| Rates | 10 to 10,000 percent, drops up to 1,000, and an end within 366 days |
| Players | 0 to 99,999, and 1 to 99,999 for `most` |

The client leaves out what is past a limit and shows the rest. It does not cut a text in the middle.

## What the client does with it

- It asks on a connection of its own, after the server said in the hello that it has something to tell. The question holds two bytes and
  nothing about the player: no name, no account, no version of the game's files.
- It asks a server at most once a minute, however often the list is refreshed. The list never waits for it.
- It reads the picture's size from the file's header before anything unpacks it, and gives the decoder only the parts that make up the
  picture. A picture that does not arrive whole, or that it cannot show, is asked for again when the
  player refreshes the list, with the next question to the server: at most five times for one picture until the client is started anew.
- A picture counts for the server that gave it only. A server that names the picture of another one is asked for it like any other, so it
  does not learn from the question which servers the player has in the list.
- It keeps the picture (`server_pictures` beside the list's file, under its SHA-256) and the words, so that they stand there at once the
  next time. The number of players and the rates are not kept. A picture that no server of the list has any more is removed after a day.
- A server that stops telling loses all of it at the next answer. A server that is down keeps its words and its picture.

## For other servers

This is extension bit 17 with command 16. The bytes are in [server-extensions.md](server-extensions.md#server-info-bit-17).
