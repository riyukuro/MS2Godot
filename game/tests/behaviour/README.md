# The behaviour check of the native windows

`res://tests/window_behaviour.tscn` plays the same steps on a window's original movie ("Original windows") and on its native
form, over the same controller, data and character, and lists what differs. The movie is the reference. It is run and looked at,
never read: nothing here, in a report or in a test may come from its ActionScript or the code made from it.

    godot-mono --fixed-fps 60 --path game res://tests/window_behaviour.tscn -- --window bag --out <dir>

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
and windows read (`FrameClock.cs`) follow those frames too, and so does the renderer's own time.

The rest of the screen (bars, pointer, tooltips) is hidden while a picture is taken. A square of the picture that changes eight
times or more in one step moves by itself (a pulse, a caret): only whether it moves is compared then, not how it looks.

In an exported game the scene must be the export's main scene: the release build takes no scene from the command line.

After every step it waits until the picture stands still and compares: what was asked of the host (calls with their values, in
order), the sounds, the tooltips and what they are for, the state, the picture by the window's parts, whether a part changed at
all, and how long it took. A walk's new difference is shortened to the fewest steps that still show it. The check passes when
only wanted differences are left; those stand in `wanted.tsv`, each with its reason. `bag@KR` in its first column is the bag with
the data of that locale only. A script that cannot be played (a part that is not there) is reported as NOT PLAYED and fails the
check; the others still run.

## The steps

`over P`, `out`, `click P`, `right P`, `double P`, `shift-click P`, `press P`, `release`, `drag P -> P` (or `-> outside`),
`pull P by dx,dy` (in the window's units), `wheel P n` (n below 0 is up), `type text`, `key Escape`, `server what`, `reopen`.
P is a part and its number from 0: `tab 3`, `slot 12`, `search`. With the button held the mouse slides to the next place, a few
pixels a frame; else it jumps there.

## A new window

1. One class beside `BagBehaviour.cs`, derived from `BehaviourWindow`:
   - `Prepare`: what the character needs (items, quests), once. `Fresh`: what a first open would find, before each play.
   - `Open`, `CloseAtOnce`, `Dialog`.
   - `Askers`: the objects whose delegates are the window's requests. They are recorded by themselves; name in `Done` those
     that need their real handler and in `Ignored` those that are no request.
   - `Area` and `Parts`: the window's boxes in its own units. A part marked `Runs` moves all the time and is not compared.
   - `Place`: where a part is taken. Set `PlacesMove` when that depends on what is shown (the map's fields); the native window is
     then played first and the movie is given the same places.
   - `State`: what the controller knows (tab, texts, counts) if the picture alone does not say it.
   - `Server`: answers that can come while the window is open.
   - `Script`: a line for each habit a player has with it. `Wander`: one random step.
2. Its name in `Windows`, and a row in `tools/scenes/scenes.tsv`.
3. Run it with `--form movie` first. What differs there is noise: a part that `Runs`, or data that is not set back in `Fresh`.
4. Then the real run. Each difference is decided with the client's C++ and by running the movie, and is either mended in the
   native window or written into `wanted.tsv` with the reason.
