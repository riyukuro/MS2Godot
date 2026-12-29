# Screen modes

The options (Graphics) and the quick setup have the same choices:

| Choice | `fullScreen` in the options file | What it is |
|---|---|---|
| Window | 1 | a window with a frame |
| Borderless full screen (default) | 2 | a window without a frame over the whole monitor |
| Exclusive full screen | 0 | the same window, and the game has the monitor to itself |

None of them changes the desktop's resolution. The game draws in the resolution of the options and scales the picture to the
monitor.

## Exclusive full screen

It is a choice only on Windows, with Vulkan (the default driver there), on our engine from release ms15 on, and when the graphics driver says it can
do it on the monitor the game is on (`VK_EXT_full_screen_exclusive`). Everywhere else there are two choices, and an options file
that says 0 runs borderless, as before this choice existed. Such a file is not changed.

The engine asks the driver for the monitor when the window covers it. It gives the monitor back when another program gets the
focus and asks again when the game has it back, or when the window moves to another monitor. When the driver refuses, or takes the
monitor away, the game goes on borderless; one request is made for each of these occasions, not one for each frame. A bug report
names the mode that is really active: "exclusive full screen", or "exclusive chosen but not active".

A driver can also hang, or leave the screen black. The game therefore writes a small file (`exclusive-screen-<number>.marker`, beside
its settings) before the monitor changes hands, and takes it away when it has drawn on for a while: 20 seconds after a start or a
choice, 5 after the focus came back, 1 after it went. A normal end takes it away too, however early. When a start finds such a file,
the last run did not get through: the stored mode becomes borderless and one line says so. The choice stays in the options and can
be tried again. After a choice in the options there is also the question whether to keep the display, which goes back by itself.

What it may bring:

- Nothing of the desktop is drawn over or under the game, so the picture can go to the monitor without the desktop's compositor.
  Where Windows did not already do that for the borderless window, the delay between a click and the picture can be shorter.
- It can help where an overlay or the desktop disturbs the borderless window.

What it does not promise:

- More frames per second. Windows can send the picture of a borderless window straight to the monitor too
  ([Microsoft on full-screen optimizations](https://devblogs.microsoft.com/directx/demystifying-full-screen-optimizations/)). It asks
  for a picture of the monitor's size and a window that covers the monitor
  ([Microsoft on the flip model](https://learn.microsoft.com/en-us/windows/win32/direct3ddxgi/for-best-performance--use-dxgi-flip-model)),
  and "Borderless full screen" has both. Whether a frame really goes that way is up to Windows and, with Vulkan, to the graphics
  driver, and anything drawn over the game can end it. Some drivers take the monitor for such a window by themselves. We have not
  measured a gain.
- Easy switching. The screen can go black for a moment at Alt+Tab, and other programs' overlays may not show.
- That the driver grants it. It may refuse at any time
  ([the extension's rules](https://docs.vulkan.org/refpages/latest/refpages/source/VK_EXT_full_screen_exclusive.html)).

With Direct3D 12 (`--rendering-driver d3d12`) it is not offered: Direct3D 12 has no exclusive mode of its own, a full-screen
window there is what borderless already is
([Microsoft on swap chains](https://learn.microsoft.com/en-us/windows/win32/direct3d12/swap-chains)).

## When the Start menu or Alt+Tab does not work well

On Windows the game does not take the Windows key or Alt+Tab. When the Start menu does not come, or the screen goes black at each switch,
the graphics driver may have taken the monitor for the game, also with "Borderless full screen": a driver may decide that by itself for a
window over the whole monitor ([AMD on its driver](https://gpuopen.com/new-vulkan-extensions-driver-19-6-2/)). Try these in turn:

1. Options, Graphics, Screen Mode: if "Exclusive full screen" is chosen, choose "Borderless full screen". The exclusive one gives the
   monitor back only when another program gets the focus, and the screen may go black for a moment.
2. Choose "Window". A window with a frame does not cover the monitor, so there is nothing for the driver to take.
3. Start the game with `--rendering-driver d3d12`. Direct3D 12 has no exclusive mode
   ([Microsoft](https://learn.microsoft.com/en-us/windows/win32/direct3d12/swap-chains)). When this helps, the Vulkan driver is the cause:
   please say so in the bug report.
4. NVIDIA's control panel has the setting "Vulkan/OpenGL present method" for each program
   ([its name in NVIDIA's reference](https://docs.nvidia.com/nvapi/NvApiDriverSettings_8h.html)). NVIDIA does not say what it does to Alt+Tab,
   so change it only when the other steps did not help, and put it back when it does nothing.

From engine release ms15 on, the game asks the driver not to take the monitor in "Window" and "Borderless full screen"
([`VK_FULL_SCREEN_EXCLUSIVE_DISALLOWED_EXT`](https://docs.vulkan.org/refpages/latest/refpages/source/VkFullScreenExclusiveEXT.html)). On a
card whose driver took it before, the picture may then reach the monitor a little later; we have not measured it. "Exclusive full
screen" is the choice for a player who wants the monitor for the game.

## Trying it on Windows

1. Options, Graphics, Screen Mode: choose "Exclusive full screen", Apply, and keep the display. The picture stays the same size.
2. Press Alt+Tab to another program and back, five times. The other program shows, the game comes back, nothing hangs.
3. Press "Copy info for a bug report" in the options, paste it into a text file and look at the screen mode: "exclusive full screen", or
   "exclusive chosen but not active".
4. With two monitors: choose the other monitor in the options, then play a video on the first one while you play.
5. Type in the chat with an input method (Korean, Japanese, Chinese), if you use one: its list of words has to show. Then choose
   "Borderless full screen" again.

If the game hangs or the screen stays black, end it with the Task Manager and start it again: it starts borderless and says so.

## For the code

On Windows the borderless window is made by `ScreenMode.CoverOnWindows`: a frameless window with exactly the monitor's rectangle and no
window region. The engine calls that `WINDOW_MODE_EXCLUSIVE_FULLSCREEN`; that names the shape only, the engine
does not ask for the monitor by it. Do not use the engine's `WINDOW_MODE_FULLSCREEN` there: it makes the window 2 pixels larger
than the monitor and cuts them off with a region, so the picture no longer has the monitor's size.

`ScreenMode` applies a mode, `ExclusiveScreen` asks the engine. The engine's part is three methods of `DisplayServer`:
`window_is_exclusive_output_supported`, `window_is_exclusive_output_active` and `window_request_exclusive_output`. The game asks
for them by name, so it also runs on an engine without them; the choice is not shown then. `ExclusiveScreenMark` is the file that
tells of a start that did not get through. The driver may send the window messages while the monitor changes hands and wait for the
answer, so the engine does that only while the window's thread waits and answers them. Every other swap chain asks for
`VK_FULL_SCREEN_EXCLUSIVE_DISALLOWED_EXT` where the device has the extension; a driver that refuses such a swap chain gets one without
the request. The scene
`res://tests/screen_mode_choice.tscn` checks the choice with a stand-in for the engine.

`StuckKeys` lets go of the keys and mouse buttons that the engine still holds after the focus went and came back: it reads the presses of
a frame after it has released the held keys, so an Alt+Tab in a long frame left Alt down, and it does not release the mouse buttons
at all. A trip that is over within one frame brings no message of the focus, so Alt and the Windows key are compared with the keyboard
in every frame, the others only after such a message. `res://tests/stuck_keys.tscn` checks it; with `--watch 60` on Windows it says each change of the held keys, the focus and
the window's place.
