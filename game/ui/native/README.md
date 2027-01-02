# Native UI (pilot)

UI screens drawn by Godot controls, with no Flash movie running at run time. The art is taken from the player's own
client files when a scene starts (the Gfx movies' atlases and shapes, read through `UiAssets` and baked by `NativeArt`).
Nothing from the client is stored in this folder. The layout lives in the scenes. Positions are the movies' numbers, in
stage units, and art is named by its symbol or export name. The behaviour is ported from the client's dialog code and
the movies' ActionScript.

Widgets:

- `NSkin`: static art; nine-patch when resized.
- `NButton` and `NCheckBox`: CLIK button states and toggle.
- `NTextInput`: a text field, with its default, focused and disabled frames.
- `NScrollBar` and `NScrollingList`.
- `NWindow`: alignment, OpenCloseTween and drag.
- `NTooltip`: TooltipLabel.
- `NMenuButton`: the game menu's SystemDropdown.

Screens:

| Scene | Shows | Args after `--` |
|---|---|---|
| `native_hud.tscn` | the field with the quick slots and orb, EXP bar and game menu | `--native-hudshot DIR` |
| `native_widgets.tscn` | a test bench for the widgets | `--native-shots DIR` |

These scenes do not touch the Flash UI path (`LoginScene`, `HudScene`).

## Parts of the main display

These are in the game itself and take the place of a whole movie: the own buffs, the target bar, the minimap, the exp bars, the main
bar, the cast bar, the kill counter, the stance gauge, the quest tracker, the party frames, the notices, the fight meters and the bars under a boss's. The option "Original windows" shows the movies again,
also while playing. A part whose pictures are not in the player's files falls back to its movie by itself.

- What is shown is worked out without Godot in `src/Ms2.Ui/Hud/Native*.cs`, by the client's own controller, which is the same for
  both forms. A part steps by the 60 frames a second the movie runs at. In the main bar a `Reel` holds the frame a clip of the movie
  would show; the places, sizes and alphas of that frame are read from the player's movie file (`PartTrack`).
- `NativePartHost` stands in for the movie's player: one empty clip the controller places and shows. A part takes the mouse only
  where it says so; the cast bar, the kill counter and the stance gauge take none.
- Pictures, their places, moves and text formats are read from the player's own movie when the display is made (`NativeArt`), on a
  worker. Loops that never change are played by the renderer (`NativeSweep`) and cost no frame time here.
- The canvases are in this folder: `BuffIconCanvas`, `TargetBarCanvas`, `CastBarCanvas`, `KillCountCanvas`, `RandomCouponCanvas`, `ExpBarCanvas`, and for
  the main bar `MainInfoCanvas` (HP, SP, EP, mount, message line), `SlotRow` (any set of slots, also without the bar), `MainBarCanvas`
  (buttons and page), `PadCanvas` (the gamepad's pictures) and `DragIcon`. The bar at the top is `UpperHudCanvas`.
- Lines and notices that come, stand and go by a timeline of the movie (`SystemTextCanvas`, `TopLayerNotifyCanvas`, the light of `CommunityPopupCanvas`, `WhisperNotifyCanvas`, `RewardNotifyCanvas`, `ActionTooltipCanvas`, `SmartPushCanvas`) are played by `NoticeFilm`: it reads the clip's
  layers and frames from the player's movie, the canvas writes the texts. It draws only the frame that changed, and nothing at rest.
  The tab of the notice page (`NoticeDialogCanvas`) only slides: its layers move and nothing is drawn again.
- The fight meters are one canvas (`DamageMeterCanvas`: the party's, the own and the global version's chaos meter), the bars under the boss's
  bar three (`ShieldBarCanvas`, `ScoreGaugeCanvas`, `DuelBarCanvas`). Numbers that change many times a second are `LiveText`: letters in a
  buffer of their own, drawn by `DrawLive` letter by letter, so that a fight makes no text objects. A bar's front and trail are a `SteadyFill`.
- The pane of a cut scene is `CutSceneCanvas` (`NativeCutScene`: bars, fades, opening and intro texts, a speaker's words, captions, the skip
  prompt). Its state follows the controller's calls, not the pictures: a scene that is skipped, ends with a warp or is followed by another leaves
  no bar behind. A field's dark edge is `ScreenMaskCanvas`, one picture of the mask's own file over the whole window (`NativeArt.OnStage`: the
  only clip on a movie's stage); it belongs to its field and goes with it.
- The films of a cut scene (movie files of their own, up to 75 seconds long) are played by `CutSceneFilmCanvas` (`NativeCutSceneFilm`). A
  film's whole main timeline is one clip for a `NoticeFilm`: `NativeArt.Stage` ("##") names it. Its pictures are read on the workers and
  taken a few a frame before the first one (`NativeWindowArt.AtlasesTaken`: a film has more than are read ahead at a time); they go with the pane. `CutSceneMovieController.StepSwf` gives both forms the frame by the same clock, which follows the
  sound. A frame that no part of the picture changes in costs nothing. A film the pictures do not cover (`NativePictures.Broken`) is played
  by its movie, and so are the films that are videos.
- The pointer is `PointerCanvas` (`CursorFace`): a move is one position in the same frame.
- `tests/kill_cast_look.tscn` and `tests/target_bar_look.tscn` step a movie and its canvas by one clock and compare the pixels.
  `tests/main_bar_look.tscn` puts both forms into the same state and compares the pictures (`--only a,b`, `--out DIR`, `--allow N`).
  `tests/notice_look.tscn` does the same for the lines and notices, frame by frame.
  `tests/meter_look.tscn` and `tests/fight_bar_look.tscn` do it for the fight meters and bars, `--phone` shows the form of a phone.
  `tests/cut_scene_look.tscn`, `tests/screen_mask_look.tscn` and `tests/pointer_look.tscn` do it for the cut scene, the mask and the pointer.
  `tests/cut_scene_film.tscn` plays each film in both forms and compares them at fixed frames (`--only 3,8-12`, `--steps N`, `--size WxH`,
  `--language XX`); `--costs` counts the time and the bytes of its
  frames, `--memory ours|movie` what it holds, `--times N` takes whole frames.
  `tests/main_bar_cost.tscn` counts what a change draws again, and the time and the memory of a frame.

## A window and the gamepad

A window drawn here is used with a pad alone: `PadFocus` (in `src/Ms2.Ui/Pad`) moves one mark over its places, `HudScene.PadFocus.cs`
gives it the pad's buttons, `PadFocusView` draws the mark, the lists and the button labels. A new window needs two small files:

- `XWindow.Pad.cs`: `PadPlaces` names the places as they stand now, with the parts and boxes its `HitTest` uses. `into.Begin()` begins
  an area (a grid, a list, a row of tabs); `Begin(above, below)` one that scrolls. `Light` sets the hover as the mouse would, a second
  method does what letting go of the mouse there does. No rule and no packet of its own.
- `XWindowHost.Pad.cs`: `HasPadPlaces`, `PadFirst`, `PadLight`, `PadPress`, and as needed `PadWord` (the confirm label, null for
  nothing), `PadLines` (the item's list), `PadTab`, `PadCategory`, `PadScroll`, `PadCancel` (what closes inside the window first).
- What costs or loses something and has no question of the original's goes through `menu.Ask`, which begins on no.
- `PadThing`: what lies on a place whose content can change (an item's uid, a letter's id). A press just after it changed does nothing.
  `PadPlaceOf` finds it again in a list whose rows move, and the focus goes along.
- `PlayerLines` puts the menu of a player into the pad's list; `PadLinks` finds the links of a text.
- Slots are carried by the names `SlotAt` gives the mouse's drags. A frame with a resting focus allocates nothing.
- Tests: `PadWalk.ReachesAll` and `PadWalk.CostsNothing`; `tests/pad_windows.tscn` uses all windows by pad events only.

## The pictures of a window

The windows and HUD parts that replace a movie in the game (`*Canvas`) draw flattened pictures (`NativePictures`): rectangles of
the client's atlases and texts, made from the movie's layout. `NativeWindowArt` makes them on a worker, once a session:

- A window starts its art in `HudScene.PrepareWindowArts` with `NativeWindowArt.Start`. That runs from the second frame of the first
  field on, never during the field load. The perf gate's `field.*.window_arts` counts what started earlier; its limit is 0.
- The phone windows' own pictures (`PhoneUi.Prepare`) start 60 frames later, so they do not run beside the windows' ones. A phone
  window opened before they are done waits for them.
- The quest journal and the cube storage make theirs when they are opened: few sessions need them.
- A part of the HUD is on the screen with the first frame, or can be: main bar, experience bars, own buffs, target bar, minimap, quest tracker, chat, the group
  chats' bar, and the phone's chat with its button in place of these two. The group chats' windows and the party frames are one only
  when the player is in a group chat or a party as the HUD is built. It starts its art with `NativeWindowArt.StartPart` when the HUD is built.
- The kill counter, the cast bar and the stance gauge (Korean version) are such parts too: their dialogs are made with the HUD, and the
  first kill, cast or stance shows them at once.
- A new one is a part of the HUD only if the player can see it in the first frame of a field without doing anything. All else is
  a window: what opens by a key, a click or a message (a message box) starts from
  `PrepareWindowArts`. `window_arts` cannot see a `StartPart`, so each one stands with its reason in `NativeArtSiteTests`; the test
  fails for a part that is not there, for pictures flattened outside `NativeWindowArt`, and for an `Ask` without the two rows below.
- The server list before the login is no window of the field: `NativeWindowArt.StartPage` makes its art as the program starts, reads its
  atlases at once and is not counted.
- Work that nobody has begun when it is needed is done on the spot (`AheadTask`): a wait would sit behind the whole queue.
- The canvas's `Ask` names every picture the window can need, so no open makes one on the main thread.
- The atlases themselves are loaded at the first open.
- A clip that plays is drawn with all its frames at once. Rectangles cost little there, but an outline drawn by itself gets buffers of its own
  each time, on the render thread. `ClipShapes` makes one mesh of the outlines of a frame, on a worker, and `PopupInk` draws with them;
  the last 16 clips nobody draws keep theirs. `res://tests/emoticon_shapes.tscn` counts what an opening lists.

Pictures are flattened from the typed layout (`LayoutSymbol`), not from its JSON form, which cost five times the managed bytes.
`res://tests/native_art_cost.tscn` holds a cap in managed bytes for each art; a new one gets a row there and in
`res://tests/native_picture_census.tscn`.

## Enchanting and changing attributes

Both windows are pages of one movie, so they share its pictures (`HudScene.EnchantArt`), its film and its phone page.

- The rules stand once, in `EnchantWindowState` and `RemakeWindowState` (`src/Ms2.Ui/Hud`). `EnchantWindow` and `RemakeWindow` place them
  for the desktop, `PhoneEnchantWindow` and `PhoneRemakeWindow` (both a `PhoneUpgradeWindow`) for the phone.
- `PanelFilm` steps the clips of the result film from the movie's own layout; the desktop canvas and `PhoneUpgradeCanvas` draw the same one.
- In `NativeArt.Find` a path part `*label` is the clip without a name that stands in the frame with that label.

## Limit break and enchant transfer

Two movies with the same bones: a list of items, the item put in, its materials, one button and a result film.

- The rules and the frames stand in `BoardWindowState`, the desktop places in `BoardWindow`, the phone page in `PhoneBoardWindow`. The two
  controllers fill them through `IBoardController`; what a window shows is one `BoardInfo`.
- A payment is out until its own answer comes: no timeout and no other packet gives the button back. A mere choice ends after a second.
- `Original windows`, or a phone page in place of the desktop window, takes over the item put in, the request still out and the question on
  the screen (`TakeOver`).
- `BoardFilm` walks the parts of the movie's own page, so the two data sets may have different holders.

## Sockets and gemstones

One movie with up to five pages: gem upgrade, gems in and out, unlocking, socket transfer and gem swap (global data has the first three).

- The rules and the frames stand in `SocketWindowState`, the desktop places in `SocketWindow`, the phone page in `PhoneSocketWindow`. The
  controller's pages fill one `SocketBoard` each; the call to the movie is built from the same record.
- One request is out for the whole window, whichever page asked. Its answer goes to that page, also after the tab was changed.
- `SocketFilm` places every part from the page's own frames. Bursts that the movie repeats go on after the film has ended.
- `DrawPulsing` draws a text whose light goes up and down with a clip, `DrawAllLines(marked:, centred:)` a help text with its colours.

## Lapenshards

One movie with two pages: the six worn lapenshards, and the fusion of one with others.

- The rules and the frames stand in `LapenshardWindowState`, the desktop places in `LapenshardWindow`, the phone page in
  `PhoneLapenshardWindow`. The fusion page fills one `LapenBoard`; the worn ones and the lists are asked of the controller.
- A fusion is out until its own answer comes, by the lapenshard's item and place in the bag. A server that refuses without a word gives the
  button back after a while, and nothing was paid then.
- The film works on the lapenshard as it was put in (`LapenBoard.Before`) and shows what came of it from the frame that tells it.
- The global movie draws the square ground of a grade over the hexagon in the result; the drawn window keeps the hexagon with both data sets.

## Dismantling and donating items

Two movies over one controller: a list of items, what they give, one button and a film that ends with the server's answer.

- The rules and the frames stand in `BreakWindowState`, the desktop places in `BreakWindow`, the phone page in `PhoneBreakWindow`. What may be
  listed, the questions before good items and the numbers shown stay in `ItemBreakManager`.
- The request goes out when the film reaches its frame, and only its own answer ends it. `TakeOver` moves list, question and request.
- `PhoneWorkWindow` is the phone page with the bag inside: `HudScene.HoldBag` lends it the bag, a tap puts an item in or takes it out, a long
  press shows its details. Windows that work on items of the bag can use it as their base.

## Item merge

One movie: two lists, the moulds with what is put in, the values that can come of it, one button, a film and its result.

- The rules and the frames stand in `MergeWindowState`, the desktop places in `MergeWindow`, the phone page in `PhoneMergeWindow`. The
  controller tells them one `MergeBoard`.
- The answers name no item. The controller counts what it asked for, so a crystal's price never stands beside another crystal.
- `TakeOver` moves what is picked, the merge that is out, the choice between two values with its mark, and the question.

## The windows of scrolls

Each scroll has a movie of its own; all of them are the same window with other words. `ScrollPlan` says for each `ScrollKind` where its slots
and its button are; everything else is taken from the movie's layout by the names of its fields.

- A controller derives from `ScrollDialogController` and makes one `ScrollBoard`. `ScrollWindowState` has the rules of the button,
  `ScrollWindow` and `PhoneScrollWindow` the two layouts, `ScrollCanvas` draws any of them.
- `ItemScrollController` has the rules of spending: `Begins` before a request, `Answered` or `Refused` after it, `Unanswered` for the
  look that comes next. A controller sends nothing without them.
- Texts under each other (`ScrollPlan.Flow`) push the button down; `ScrollWindow.Taller` says by how much.
- A new kind needs a plan in `ScrollPlan.All`, a `ScrollStage` in the hud, a rig in `ItemScrollWindowTests` and a step in `scroll_window`.

## The windows of reward boxes

`RewardWindow` is the desktop window under all of them: title bar, close button, slots, tiles, buttons, at most one list and at most one
character to turn. A window says where its parts are and what a click does. `RewardCanvas` draws the shared parts.

- A controller tells its window one board (`Show`), made anew after every change. The window sends nothing itself.
- An opening is asked for once. The button stays off until the answer or a refusal is there, and closing is possible all the time.
- `FigureGrip` turns and zooms a character for the mouse and for a finger; the shop uses it too. The figure's picture comes from the same
  `AvatarControl` as the movie's, so the pose, the skin colour and the angle stay when the look is changed.
- Phone pages derive from `PhoneUpgradeWindow` like those of the scrolls.
- `reward_window` and `phone_reward` walk through every window; a new one needs its steps there.

### The boxes that open before the player's eyes

`OpenBoxWindow` (desktop) and `PhoneOpenBoxWindow` are the capsule machine, the Lullu box and the pet box; `OpenBoxBoard.Kind` tells them apart.

- `OpenBoxFilm` is the one clock: the press starts it, the request goes out in the frame the movie sends it in, the answer goes on from there.
  Both looks and a change between them read the same film, so nothing is sent twice.
- `OpenBoxArt` shows the film with the movie's own clips through `NoticeFilm`: machine or box, strip with the items, fireworks. Clips that go
  round for ever (balls, lights) are played by the renderer. A light whose added colour changes is drawn a second time as its shape alone
  (`AddedColour`), so that it needs no work per frame either.
- The machine's rows of items never stand still: its canvas runs all the time, moves layers only and makes no garbage.
- `PetCards` are the pets that came out, on a band over everything (desktop) or over the page (phone).

## Talk beside the field, chapter page and guides

| What | State class | Drawn by |
| --- | --- | --- |
| small npc talk | `PopupTalkWindow` | `PopupTalkCanvas` |
| talk at the screen's side | `NativeSidePopup` | `SidePopupCanvas` |
| chapter page | `NativeChapterBook` | `ChapterBookCanvas` |
| tutorial line, panel, tip, arrows | `NativeGuide` | `GuideCanvas` |
| box of finished quests | `QuestPostWindow` | `QuestPostCanvas` |
| an event's small widget | `NativeEventWidget` | `EventWidgetCanvas` |
| the minimized limited offers | `NativeAdPushBadges` | `AdPushCanvas` |
| entrance of a mass event | `NativeGlobalPortal` | `GlobalPortalCanvas` |
| the pad's menu bar | `NativeGamePadMenu` | `GamePadMenuCanvas` |
| an alliance's banner | `NativeFameNotify` | `FameNotifyCanvas` |
| the effect of a new job rank | `NativeChangeJobEffect` | `ChangeJobEffectCanvas` |
| what introduces a round, and its result | `NativeEventIntroduce` | `EventIntroduceCanvas` |
| a mass event's banner, count and row of rounds | `NativeMassiveEvent` | `MassiveEventCanvas` |

- The controller keeps the times, the order, the sounds and what is sent; it is the same for both forms. The state class says what shows
  now and answers a press; with nothing on the screen it neither runs nor draws.
- **A guide's arrow** asks for a control by the name the guide data gives it. A movie finds the child of that name; a window without a
  movie answers through `IGuidePlaces` (`NativeWindowHost.GuidePlace(name)`, slots through `IGuideSlots`). A name nobody answers draws no
  arrow and holds nothing up. A new native window that a guide may point at names its controls there; `field_talk` part `guide` checks it.
- **On a phone** the talk lies over the quests for its seconds (`PopupsCoverQuests`), never over the stick, the buttons or the buffs. The
  guide has a button to skip a line. The widgets show with the menu open, large enough for a finger, and beside each other.
- **A reward is asked for once**: a second press waits for the answer, or for three seconds without one.
- Checks: `notice_look` (`side`, `book`, `guide`) for the look, `field_talk` for places, sizes and presses on a PC and on phones.

## Signs over heads and places

Names, health bars, shields, stamina, balloons, profile pictures, effect icons, texts over portals, gathering marks, quest arrows and damage
numbers. The rule classes are the same for both ways; only what draws is swapped.

- **`HeadSigns`** is the drawing side of one kind: it picks the way at the start and when "Original windows" changes, drops every sign of
  the old way and raises it in the new one. `HeadSignArt` holds the pictures, read once on a worker for all layers of the kind.
  A first sign that comes in play never waits for them: `GaugeSigns.Start` begins to read the atlases and gives the controller its signs
  before one of the next frames (`Unread` till then; a controller that would drop what it is told meanwhile holds an `UnreadSign`). `StartNow`,
  which waits, is for what a field is built with. NativeArtSiteTests lists who may wait. The health bar over a monster's head must show in
  the frame it is told, so its layer reads the pictures when it comes into the tree, behind the loading picture (`HpBarSigns.Hold`).
- **One layer for all**: a sign is a `DrawLayer` (a canvas item, no node) below the layer's one host node. At rest nothing is issued; moving
  a sign is one transform. `LayerTree` and `LayerTrack` play the parts of a clip (`NativePictures.Tracks`): the pictures are issued once, a
  frame changes places and colours.
- **`SignSheet`**: the pieces and glyphs the signs use are copied into shared pages when they are first drawn, so signs of many actors are one
  draw as long as the page, the material and the blend stay the same. Who draws the quads of a picture on its own reads `NativePicture.Drawn`,
  not `Quads`, which may still name the atlas. A clip (`DrawLayer.Cut`) breaks the draw.
- **A feeling over an npc** (`EmoteFilmArt`, the files `Emo_*`) is a small movie without a script: `NativePictures.Playing` reads its whole
  timeline and the renderer plays it (`PopupInk`), so that it costs no frame time here.
- **The gauge over a tomb** (`TombSigns`, `TombSteps`) shows its bar through a mask that changes its form along the frames. `Tracks` gives such
  a mask as a box with a transform for every frame (`Part.Behind`), and the sign sets it as the clip of one item.
- **Damage numbers** put plain and added light into one material: the colour goes out multiplied, a red below zero is light, a green below zero
  goes through the colour matrix of the critical numbers.

What the movies do and the signs follow:

- A hidden clip holds its frame (`noInvisibleAdvance`); it goes on where it was when it shows again.
- Turned bitmaps inside a nine-part grid are drawn through the grid; turned and masked pieces are flattened on the worker.
- A layout's box can be empty for an image placed by its class only (`exp.png` of the global damage font): the box of the picture counts.
- A movie that puts a loaded clip in place by its size takes the size of the first frame, with what is still transparent
  (`NativePictures.BoxAtFirst`), and not where in the clip it begins.
- A mask of the timeline counts only for the frames it stands in; several of one depth follow one another.
- A nine-part grid counts only when its own clip is stretched, not when a box around it is.
- A blend can change along the frames of a clip (`Part.Lights`); a picture's page sizes come from the layout, not from the loaded texture.

## Windows that are only places

The windows of the player's progress have no film and no frames to count: a list, buttons, a page. They share one form, in
`src/Ms2.Ui/Hud/Placed` and `PlacedCanvas`.

- `PlacedWindow` has the mouse, the bars, the tooltips' places, the text line and the gamepad. A window only says in `Lay` where its places
  are now (`PlaceList`: part, index, box, what it stands for, off or not) and what a press on one does. What a finger finds and where the
  gamepad's focus stands come from the same places, so nothing can be seen and not reached.
- `RowList` is a list of the window, up and down or to the side, with rows of one height or of their own. Only the rows on the screen have
  places and pictures: a list of 1,700 trophies costs its page.
- `XView` holds what is shown and what a press reports, for both forms. The controller fills it in its file `XController.Native.cs` where it
  fills the movie else, and gets the same callbacks.
- `OnceEach` holds the requests that are out. A second press sends nothing; the answer, a refusal or five seconds of silence give the button
  back. It belongs to the controller, so another look of the open window waits for the same answer.
- `RewardPath` and `PathLook` are the way to a level with its rewards; `PlacedCanvas.Path` draws it, `PhoneProgressWindow.BuildPath` is its
  column of cards on a phone.
- `PlacedCanvas` draws the frame, the buttons by their faces (`Face`), the rows and the bars. A window says what is on its ground and in a row.
- `HudScene.ProgressNative.cs` makes each window in the form the options ask for; `Again` shows an open one in the other form.
- A new one needs a view, a window, a host, a canvas, a phone page, a `ProgressLook`, a rig in `ProgressWindowTests` and a case in `progress_window`.

| Window | Rules | Notes |
| --- | --- | --- |
| Trophies | `AchieveView` | a row's texts are made when it is shown; the box of kinds closes before the window |
| Daily missions | `DailyMissionView` | switched off in both versions' tables |
| Adventure level | `AdventureLevelView` | the older window, without weekly missions, stays a movie |
| Abilities | `CharacterAbilityView` | Korean version only; the reset asks first |
| Masteries | `MasteryView` | rewards, lists and pages of gathering, crafting, housing and runes |
| Meret Market | `MeratMarketView` | the pages a version has come from its tabs; the figure and the houses are the market's own views, shown in a `FigurePart` |
| Bill | `MarketBillView` | of merets, of the shops and of the cash shop; one press is one purchase, and a price that changed under the press is none |
| Cash shop | `CashShopView` | Korean version only |
| Level-up guide | `LevelUpGuideView` | the ways of a level as pictures; a press opens the window or the map; a level's reward is asked for once |
| Story quests | `LearningQuestView` | chapters that open and close, the quest's film (`WindowFilm`), one start or reward per press |
| Level-up rewards | `LevelUpPackageView` | the rewards by level (`RewardPath`) and what is in the chosen box |
| Dictionary | `GameDictionaryView` | only the rows on screen are made; places and persons in a text can be pressed |
| Fishing book | `FishingBookView` | the fish of a habitat, unknown ones as a shadow |
| Wanted board | `WantedBoardView` | only on an extended server and with its data (`game/ui/Extended`); the board and its posters are plain shapes, a notice is asked for once per press |
| Damage count | `DamageCountView` | ours, without a movie: only on an extended server that counts the fights (`game/ui/Extended`), opened from its two damage meters; a member's breakdown, and the meters' columns and colour |
| Server window | `ServerWindowView` | ours, without a movie: what a server describes (`docs/server-windows.md`, `game/ui/ServerWindows`); only the rows on screen get places, a press is sent once, and the server's own windows are announced by a line (`NativeServerNotice`) first; an announced restart counts down on a second one, and rates that are not 1x stand on a third, whose press opens the client's own window of them (`RatesWindow`, `docs/live-rates.md`) |
| Emotes | `EmoteView` | groups, favourites and cooldowns; an emote can be dragged to a quick slot |
| Emoticons | `EmoticonView` | animated ones run only while they are on the screen; a press writes into the chat |
| Couple emotes | `EmoteView` | who is asked, and what is locked |
| Name tag symbols | `NametagSymbolView` | what the player owns, and what is worn |
| World chat | `SuperChatView` | the ground of the message; the price comes from the item |
| Chat tab settings | `ChatTabView` | the global version has no lines for the kinds of news |
| Automatic pickup | `LootOptionView` | saved with OK only; the kinds the version does not have leave no gap |
| Suggested skill points | `SkillPresetView` | the presets are only in the global version's tables |
| The pet's items | `PetUseView` | two items, each with the health it is used below |
| Skill sets | `SkillSetView` | sent once, when it closes; a right click on a set renames or removes it |
| Emote preview | `SkillPreviewView` | the right button turns the figure, the wheel brings it nearer |
| Pets | `PetSystemView` | own pets: training, fusion, evolution, talents, album; another player's pet is the first page alone and draws with the same pictures; what uses a pet up asks first |
| Item lock | `ItemLockView` | locks or unlocks what is put in from the bag, up to the slots of the window |
| Treasure map | `ItemTreasureMapView` | beside the appraiser's talk: a map is picked, the server names its price, and one press is one appraise until its answer comes |
| Job preview | `JobChangeView` | beside the talk with a job's instructor: its texts, a running film and its skills to look at |
| Gamble box | `GambleView` | over the talk's lower part: its film opens on the server's answer, and the talk goes on when what came out is there |
| Job advancement | `ChangeJobView` | a band over the darkened screen that comes in once with the job's pictures: a running film, skills to look at, and the button that shuts it and begins the quest's talk |
| Story book | `CartoonView` | the paper of the book's kind with one page or two: a turn is a press, Page Up or Page Down; it stands in the middle by what is drawn |
| Attendance | `AttendGiftView` | the days of up to three events; early participation asks first, and one press is one request; a new day shows while it is open |
| Clubs | `ClubView` | the clubs and the members of the chosen one; what a leader has beyond "leave" is off for a member (not there on phones); each deed asks first and is sent once; what others do shows at once |
| Couple | `WeddingView` | names, days and picture, the intimacy inside its grade, the two notes, the couple's missions and skills; the own note is written in its place and asked about after Save; a divorce, a note, a reward and a skill's item are each sent once until answered |
| Couple, intimacy | `WeddingHistoryView` | two pages: how the intimacy grows, and what it has grown by, as it was when the window opened; every opening starts on the first page |
| Weddings to attend | `WeddingHallListView` | two lists, the weddings to come and those under way; one wedding is asked for at a time, until the server refuses or the wait is over |
| Wedding invitation | `WeddingInvitationView` | the card as the guests get it and their names; Send asks once for the price and the invitations go out once until answered; other guests end an open question |
| Wedding invitation, guests | `WeddingGuestView` | friends, guild, or a name looked for on the server; the page's tick takes the whole page, with one notice for those who cannot come; the picks stay for the next opening |
| Wedding hall, booking | `WeddingBookingView` | hall, day and hour, then the whole booking; new, changed or called off; only the paid bill books, once, and a change never goes to a lesser class |
| Alliance quests | `AllianceQuestView` | the officer with a line, the fame and the quests by rank; each quest is asked for once until the server answers, tickets and "all" ask first; what is taken, done or rewarded shows at once (the movie shows it at the next opening) |
| Home | `HomeInfoView` | the house's words, services and money; a visitor sees less, who may build sees the money and the helpers but changes neither |
| Home tools | `HomeMenuView` | the row of tools over a house: which there are depends on the owner, the plan and the build mode; as wide as its tools |
| House points | `HousingPointView` | points, reward, size and what the furniture adds; folds to its first part |
| Building keys | `ConstructHelpView` | the keys of the build mode; folds to its title |
| Furnishing list | `CubePaletteView` | thousands of pieces: only the rows in sight have places and pictures; a filter or the search fills the same rows again |
| Furnishing bill | `CubeBillView` | what the pieces of a plan cost; "yes" buys them or nothing |
| Bill of an offer | `SmartBillView` | the item an offer sells and its price in mesos or in another item; OK comes on a moment after the price was seen and is off until the server answers |
| Limited offer | `LimitedOfferView` | an offer of the market that is sold for a while, with one or two prices; its price can be pressed a moment after it was seen, and once; closing it leaves its badge |
| Shop of the premium club | `VipGoodsView` | what the club gives, and its goods, four a page; a bought one's button is off until the server answers, five seconds at most; a changed list begins again from its first page |
