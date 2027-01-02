# The behaviour check of the native windows

`res://tests/window_behaviour.tscn` plays the same steps on a window's original movie ("Original windows") and on its native
form, over the same controller, data and character, and lists what differs. The movie is the reference. It is run and looked at,
never read: nothing here, in a report or in a test may come from its ActionScript or the code made from it.

    godot-mono --fixed-fps 60 --path game res://tests/window_behaviour.tscn -- --window bag --out <dir>

The merge check runs only its bag (`--window bag`, through `tools/scenes/before-merge.sh`); no gate runs the rest. The row `window_behaviour` of `tools/scenes/scenes.tsv` has
part of the windows, for data that is set as below; whoever changes a window plays it here, also when it is not in that row.

What has to be right before a difference means anything:

- `MS2_DATA` (or `--data`) is the data of the suites, the Korean version with English texts, and once more the Global data. On the
  Korean texts letters fall on other pixels and a line can break a word later, and that version's character movie has more lines in
  its stat list: there a difference is looked at, but the list in `wanted.tsv` is not made for it.
- `--fixed-fps 60` before the scene, and `--resolution`/`--size` as in the decided differences (1920x1080 when not said).
- A settings folder and options file of its own for each run: `XDG_DATA_HOME=<dir>` and `--options-file <new file>` after the `--`. An own
  options file, or windows that were left somewhere else, change what is compared. `--window options` refuses to run without both.
- A display of its own. Two games on one display share its pointer: the cursor and tooltip of one of them is then now and then the
  other's.
- `--window wanted_board` needs the data of an extended server, and says so without it.
- The breakdown window beside an extended server's damage meters is not in the list: it is our own and no movie shows it. `DamageCountTests` plays it in both
  forms, `progress_window --window damagecount --looks` draws it, and `meter_look` puts the meters themselves beside their movies.
- A long window (`palette`, `world_map`, `pets`) can be split with `--part K/N`.

| Argument | Meaning |
| --- | --- |
| `--window NAME` | which window (`Windows` in `WindowBehaviourCheck.cs`) |
| `--size WxH`, `--scale N`, `--text N` | the game's size (1920x1080), the interface size (80-150 %) and the text size in percent |
| `--walks N --length N --seed N` | random walks after the written scripts (2 of 25 steps, seed 1) |
| `--steps "a; b; c"` | only these steps: how a found difference is repeated |
| `--part K/N` | only every Nth of the written scripts, from the Kth: a long window in several runs, also side by side |
| `--wanted FILE` | the list of decided differences; an exported game has none in its pack and needs it |
| `--form movie` or `native` | plays that form twice: what is left is the noise of the check |
| `--out DIR` | `report.txt` and a picture pair (movie, native) for each new difference; `full.txt` has every step with its times and all its differences |

With `--fixed-fps 60` the times are counted in the game's frames, so they are the same on a busy PC. The clocks the controllers
and windows read (`FrameClock.cs`) follow those frames too, and so do the renderer's own time and the movie's look at the mouse.

Everything but the window (the world, bars, name tags, pointer, tooltips) is hidden while a picture is taken: a window's edge lets
some of it through. A square of the picture that changes eight
times or more in one step moves by itself (a pulse, a caret): only whether it moves is compared then, not how it looks.

Rules of the comparison:

- The second form is looked at for at least as long as the first was, so what ends late in one (a button's rest) is seen in both.
- What moves by itself, a part marked `Runs` or `Lit` and what is no part ("the rest") are not asked when it is measured how long a change
  took, nor are the 32 pixels round a part that `Runs`. In "the rest" a change also has to be larger to count: the rims of lit parts
  reach into it.
- Whether a part moves by itself is judged over the whole script: a light that starts a step later in one form is the same light.
- Whether a step changes something is not asked where something moved by itself in the step before: the two stopped at different
  moments of it. The pictures at the end of the step are compared there too.
- The second form is compared in the places the first one's parts had at that step: on a map the parts move with it.

In an exported game the scene must be the export's main scene: the release build takes no scene from the command line.

After every step it waits until the picture stands still and compares: what was asked of the host (calls with their values, in
order), the sounds, the tooltips and what they are for, the state, the picture by the window's parts, whether a part changed at
all, and how long it took. A walk's new difference is shortened to the fewest steps that still show it. The check passes when
only wanted differences are left; those stand in `wanted.tsv`, each with its reason. For a call the third column can also be the whole call with its values
(`Send.TradeRequest .Mode=10,.*`), so that one packet is meant and no other. A call or sound that both make, but one more often,
has the counts behind it: `button_click .* times, the native window [1-9].*` excuses the second click, but not a click that is lost.
`body<=60` in the third column excuses a picture of the body as long as the report's number (`60 of 255`) is no greater: a row for a
large part or for every step names the greatest one that was seen, with a little room, so that it hides no later fault.
`bag@KR` in its first column is the bag with
the data of that locale only, `bag@text150` the bag with the text at 150 percent, `bag@1280x720` the bag at that `--size`. A script that cannot be played (a part that is not there) is reported as NOT PLAYED and fails the
check; the others still run.

## The steps

`over P`, `out`, `click P`, `right P`, `double P`, `shift-click P`, `press P`, `release`, `drag P -> P` (or `-> outside`),
`pull P by dx,dy` (in the window's units), `wheel P n` (n below 0 is up), `type text`, `key Escape`, `server what`, `wait seconds`, `reopen`.
P is a part and its number from 0: `tab 3`, `slot 12`, `search`. With the button held the mouse slides to the next place, a few
pixels a frame; else it jumps there.

The windows whose names begin with `held_` (`HeldBehaviour.cs`) hold a list's thumb or a text field while the mouse goes over the other parts.
Their parts are found by asking the native window what lies at each point; of the times and of the tooltips on the way nothing is compared.

## A new window

1. One class beside `BagBehaviour.cs`, derived from `BehaviourWindow`:
   - `Prepare`: what the character needs (items, quests), once. `Fresh`: what a first open would find, before each play.
   - `Open`, `CloseAtOnce`, `Dialog`.
   - `Askers`: the objects whose delegates are the window's requests. They are recorded by themselves; name in `Done` those
     that need their real handler and in `Ignored` those that are no request.
   - `Area` and `Parts`: the window's boxes in its own units. A part marked `Runs` moves all the time and is not compared.
     One marked `Lit` has a slow light that goes along it without an end: its picture is compared, but not when it stands still.
     One marked `Through` lets what lies under it show: a change in it has to be as large as in "the rest" to count. The first part
     whose box holds a square's middle has it, so small parts come before large ones; leave a few pixels at a clipped edge out.
   - `Place`: where a part is taken. Set `PlacesMove` when that depends on what is shown (the map's fields); the native window is
     then played first and the movie is given the same places.
   - `State`: what the controller knows (tab, texts, counts) if the picture alone does not say it.
   - `Server`: answers that can come while the window is open.
   - `Script`: a line for each habit a player has with it. `Wander`: one random step.
2. Its name in `Windows`, and a row in `tools/scenes/scenes.tsv`.
3. Run it with `--form movie` first. What differs there is noise: a part that `Runs`, or data that is not set back in `Fresh`.
4. Then the real run. Each difference is decided with the client's C++ and by running the movie, and is either mended in the
   native window or written into `wanted.tsv` with the reason.
