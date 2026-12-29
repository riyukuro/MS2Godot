namespace Ms2.Formats.Options;

/// <summary>One display mode of the adapter: NiDX9AdapterDesc::ModeDesc's width, height and bits per pixel
/// (NiDX9SystemDesc.h:153-162), read by the client as Unk_GoRawMode (gameoptionstruct.cpp:1842-1847).</summary>
public readonly record struct DisplayMode(int Width, int Height, int Bpp);

/// <summary>What the window service is asked to do: CWindowService::RecreateRenderer(bFullscreen, w, h) with
/// m_bMaximize set first (FUN_1412642e0, gameoptionstruct.cpp:4049). The client's window goes borderless at 0,0 with the
/// display switched to w x h (here: covering the screen, the display mode left alone, <see cref="ScreenModes.Plan"/>) when
/// <see cref="Fullscreen"/> or <see cref="Maximize"/> is set, else it is a fixed window of w x h (RecreateRenderer windowservice.cpp:257-288, ApplyWindowMode :291-375).</summary>
public readonly record struct WindowRequest(bool Fullscreen, bool Maximize, int Width, int Height)
{
    /// <summary>RecreateRenderer: a full window takes the full-screen branch of ApplyWindowMode (windowservice.cpp:284-286).</summary>
    public bool Borderless => Fullscreen || Maximize;
}

/// <summary>
/// What the game window is made into for a <see cref="WindowRequest"/> on a desktop whose display mode is not changed
/// (<see cref="ScreenModes.Plan"/>); every field is set, so a window gets the same state whatever it was before.
/// <paramref name="WmFullscreen"/>: the window manager's full-screen state (covers the panel and the taskbar; the window is the
/// screen's size), on Linux the stand-in for the client's frameless popup at 0,0 of the display (windowservice.cpp:293-334);
/// Windows has the popup itself.
/// <paramref name="Width"/> x <paramref name="Height"/> is the window's client size; the content is drawn at
/// <paramref name="ContentWidth"/> x <paramref name="ContentHeight"/> and scaled to it (0 x 0: drawn at the window's size).
/// </summary>
public readonly record struct WindowPlan(bool WmFullscreen, bool Borderless, bool TopMost, int Width, int Height, int ContentWidth, int ContentHeight);

/// <summary>What to do with the window's place among the other programs' windows (<see cref="ScreenModes.Stack"/>):
/// nothing, above all windows, the first below the always-on-top ones, or right behind the program in front.</summary>
public enum WindowStep { Stay, TopMost, BelowTopMost, BehindActive }

/// <summary>
/// The adapter's display mode list as the client uses it. The rows are the adapter's modes, unique by (format, width,
/// height) in enumeration order, refresh rates merged (NiDX9AdapterDesc ctor, NiDX9SystemDesc.cpp:666-713); the stored
/// "resolution" option is a row of this list. Only 32-bit modes of at least 1024 x 720 are used (FUN_14125e7e0,
/// gameoptionstruct.cpp:2181-2187).
/// </summary>
public sealed class ScreenModes
{
    public readonly IReadOnlyList<DisplayMode> Modes;

    /// <summary>The names of the choices and what each does, the same in the options and in the quick setup (<see cref="Ms2.Formats.World.OwnWords"/>).</summary>
    public const string WindowLabel = "Window", BorderlessLabel = "Borderless full screen", ExclusiveLabel = "Exclusive full screen",
        WindowTip = "The game runs in a window with a frame.",
        BorderlessTip = "The game fills the screen as a window without a frame. Switching to another program is easy.",
        ExclusiveTip = "The game has the screen to itself while you play. If that is not possible, it stays borderless.";

    /// <summary>What a stored full screen (0) is shown as where the exclusive one is not offered: the borderless one (2), which it looks like.</summary>
    public static int Shown(int screenMode, bool exclusiveOffered) => screenMode == 0 && !exclusiveOffered ? 2 : screenMode;

    /// <summary>The mode to store for the one chosen: a stored full screen stays what it is while the choice it is shown as is not changed.</summary>
    public static int Stored(int chosen, int before, bool exclusiveOffered) => chosen == Shown(before, exclusiveOffered) ? before : chosen;

    public ScreenModes(IEnumerable<DisplayMode> enumerated)
    {
        var list = new List<DisplayMode>();
        foreach (var m in enumerated) if (!list.Contains(m)) list.Add(m);
        Modes = list;
    }

    /// <summary>FUN_14125e7e0 (gameoptionstruct.cpp:2181-2187).</summary>
    public static bool Usable(DisplayMode m) => m.Bpp == 0x20 && m.Width >= 0x400 && m.Height >= 0x2d0;

    /// <summary>IsResolutionAvailable (gameoptionstruct.cpp:2191-2216).</summary>
    public bool IsAvailable(int width, int height) => Modes.Any(m => Usable(m) && m.Width == width && m.Height == height);

    /// <summary>FUN_14125eb00 (gameoptionstruct.cpp:2265-2291): the last usable row of that size; when there is one the
    /// option's row and size are set, else nothing changes.</summary>
    public bool PickRow(GameOption.Graphic g, int width, int height)
    {
        int found = -1;
        for (int i = 0; i < Modes.Count; i++)
            if (Modes[i].Width == width && Modes[i].Height == height && Usable(Modes[i])) found = i;
        if (found < 0) return false;
        g.ResolutionIndex = found;
        g.Width = width;
        g.Height = height;
        return true;
    }

    /// <summary>
    /// FUN_14125e910 (gameoptionstruct.cpp:2223-2262), the graphics page's screen mode / resolution switch: a usable row
    /// switches to its size and stores it (the caller then saves, SaveGameSettings); otherwise 1024 x 768 when the adapter
    /// has it, not stored. Null when neither applies. The screen mode and row themselves are stored by the dialog
    /// (CGameOptionGraphicDefault::FUN_14124ce20, gameoption.cpp:1310-1320).
    /// </summary>
    public WindowRequest? Switch(GameOption.Graphic g, int screenMode, int row, out bool save)
    {
        save = false;
        bool fullscreen = screenMode == 0, fullWindow = screenMode == 2;
        if (row >= 0 && row < Modes.Count && Usable(Modes[row]))
        {
            g.Width = Modes[row].Width;
            g.Height = Modes[row].Height;
            save = true;
            return new WindowRequest(fullscreen, fullWindow, g.Width, g.Height);
        }
        return IsAvailable(0x400, 0x300) ? new WindowRequest(fullscreen, fullWindow, 0x400, 0x300) : null;
    }

    /// <summary>The size a start uses for a stored one: itself when the adapter has it, else 1024 x 768 (ms2renderservice.cpp:720-745).</summary>
    public (int Width, int Height) Available(int width, int height) => IsAvailable(width, height) ? (width, height) : (0x400, 0x300);

    /// <summary>
    /// A phone's screen is its only size, and its owner can change it (the system's screen resolution setting): a stored size
    /// the screen no longer has becomes the screen's, as a full window, before <see cref="Startup"/> would take 1024 x 768 for
    /// it and leave bars at the sides. Not in the client. True when the option was changed (the caller then saves).
    /// </summary>
    public bool FollowScreen(GameOption.Graphic g, int screenWidth, int screenHeight)
    {
        if (IsAvailable(g.Width, g.Height) || !PickRow(g, screenWidth, screenHeight)) return false;
        g.ScreenMode = 2;
        return true;
    }

    /// <summary>
    /// Ours: builds up to 2026-12-28 could store the option's reset size, a full window of 1024 x 768 with row 0, on a first
    /// start in place of the screen's, and the next start then had bars at the sides. A size picked in the options dialog stores its
    /// own row, so that size with row 0 of another size was never chosen: it becomes the screen's. True when the option was
    /// changed (the caller then saves).
    /// </summary>
    public bool RepairUnchosen(GameOption.Graphic g, int screenWidth, int screenHeight)
        => g is { ScreenMode: 2, Width: 0x400, Height: 0x300, ResolutionIndex: 0 } && Modes.Count > 0
           && (Modes[0].Width, Modes[0].Height) != (0x400, 0x300) && PickRow(g, screenWidth, screenHeight);

    /// <summary>
    /// MS2RenderService::OnInit (ms2renderservice.cpp:699-743). A fresh or outdated option file (<paramref name="fresh"/>,
    /// IsOptionFileMissingOrOutdated) starts as a full window at the desktop size; otherwise the stored screen mode and size
    /// (the accessors named GetHeight / GetWidth there return the width and the height, ms2renderservice.cpp:140-141).
    /// A size the adapter does not have falls back to 1024 x 768 (:720-745). When <paramref name="fresh"/> and
    /// <paramref name="benchmarkQuality"/> is provided, applies the hardware benchmark tier (:708-711,
    /// <see cref="GraphicsBenchmark.ApplyQuality"/>). A fresh start then stores full window and the row of the size and
    /// saves (:746-750). Ours: <paramref name="hdrBloom"/> false starts without the HDR option
    /// (<see cref="GraphicsBenchmark.StartsWithHdrBloom"/>); a stored file keeps its own.
    /// </summary>
    public WindowRequest Startup(GameOption.Graphic g, bool fresh, int desktopWidth, int desktopHeight, out bool save,
        int? benchmarkQuality = null, GraphicOptionTable qualityTable = null, bool hdrBloom = true)
    {
        bool fullscreen = !fresh && g.ScreenMode == 0;
        bool fullWindow = fresh || g.ScreenMode == 2;
        int width = fresh ? desktopWidth : g.Width, height = fresh ? desktopHeight : g.Height;
        if (fullWindow) fullscreen = true;
        if (fresh && benchmarkQuality is { } q)
            GraphicsBenchmark.ApplyQuality(g, q, qualityTable, hdrBloom);
        (width, height) = Available(width, height);
        save = fresh;
        if (fresh)
        {
            g.ScreenMode = 2;
            PickRow(g, width, height);
        }
        return new WindowRequest(fullscreen, fullWindow, width, height);
    }

    /// <summary>
    /// Ours: the window a stored display goes back to (the display keep questions' no). It is the one a start makes from it, not
    /// <see cref="Switch"/>'s: that one goes by the row alone, which can be another size's or none in this computer's list, and
    /// then there would be no way back. The option describes the stored display again.
    /// </summary>
    public WindowRequest Back(GameOption.Graphic g, int screenMode, int row, int width, int height)
    {
        g.ScreenMode = screenMode;
        g.ResolutionIndex = row;
        g.Width = width;
        g.Height = height;
        return Startup(g, false, 0, 0, out _);
    }

    /// <summary>
    /// The screen mode a window request is: 0 full screen, 1 window, 2 full window (the "fullScreen" option,
    /// gameoptionstruct.cpp:1980; FUN_14125e910's bWindowed = mode 0 is the full screen flag, bFullWindow = mode 2,
    /// gameoptionstruct.cpp:2225-2226).
    /// </summary>
    public static int ModeOf(WindowRequest r) => r.Maximize ? 2 : r.Fullscreen ? 0 : 1;

    /// <summary>
    /// The graphic option made to describe the window as it is. In the client the option always is the window: the window
    /// is only ever made from it, at startup (MS2RenderService::OnInit, ms2renderservice.cpp:699-743) and by the options
    /// dialog (FUN_14125e910, then the dialog stores its mode and row, gameoption.cpp:1310-1320), and its frame (style
    /// 0xca0000) has no sizing border. The options dialog's fill reads the option (CGameOptionGraphicDefault::vfunc_6,
    /// gameoption.cpp:1064-1077: the window radio selected for mode 1, the full window radio for mode 2; the resolution row
    /// of the option's size). A window this game made another way (a scene started on its own, a scripted request) is
    /// taken into the option here, so the radio and the row show the window's mode and size. The size's row when the
    /// adapter has it (<see cref="PickRow"/>), else the size alone. Nothing is saved.
    /// </summary>
    public void Adopt(GameOption.Graphic g, WindowRequest window)
    {
        g.ScreenMode = ModeOf(window);
        if (!PickRow(g, window.Width, window.Height)) { g.Width = window.Width; g.Height = window.Height; }
    }

    /// <summary>
    /// ApplyWindowMode (windowservice.cpp:291-375) on a desktop whose display mode stays as it is (not the client's, which
    /// switches it with SetDisplayMode, :293-334, and restores it for the window, :337: a switch moves the desktop's
    /// other windows, blacks out the monitor and a crash can leave it behind). Full screen (0) and full window (2) become a
    /// window of the screen's size, the content drawn at the requested w x h (a size equal to, lower or higher than the
    /// screen) and scaled to it. On Linux that is the window manager's full-screen state, which hides the panel and leaves no
    /// gap (a plain borderless window is clamped to the work area by the window manager, so the panel stays and the content,
    /// scaled to what is left, shows bars). On Windows (<paramref name="windows"/>) it is the client's own frameless popup,
    /// topmost for the full screen and not for the full window (:293-334); on a monitor that is not the
    /// <paramref name="primary"/> one, which the client never used, it is not topmost in either. Window (1) is a framed window of
    /// w x h clamped to the screen (:337-374), the content at its own size.
    /// </summary>
    public static WindowPlan Plan(WindowRequest r, int screenWidth, int screenHeight, bool windows = false, bool primary = true)
    {
        if (r.Borderless) return new WindowPlan(!windows, true, windows && primary && !r.Maximize, screenWidth, screenHeight, r.Width, r.Height);
        var w = WindowedPlacement(r.Width, r.Height, screenWidth, screenHeight, 0, 0);
        return new WindowPlan(false, false, false, w.Width, w.Height, 0, 0);
    }

    /// <summary>
    /// Where the first window of a run belongs when the monitors changed since its place was stored (one switched off, or set up at
    /// another side of the primary one: every coordinate counts from the top left of them all): the engine then opens it partly
    /// outside. A borderless one belongs over the <paramref name="target"/> screen; a framed one that is not whole on any of the
    /// <paramref name="screens"/> goes where the start puts it too (<see cref="FramedPlace"/>), so it moves once and its title bar is on
    /// the screen. Null when it stands right.
    /// </summary>
    public static (int X, int Y, int Width, int Height)? FirstPlace((int X, int Y, int Width, int Height) window, bool borderless,
        (int X, int Y, int Width, int Height) target, (int X, int Y, int Width, int Height) work, IReadOnlyList<(int X, int Y, int Width, int Height)> screens,
        (int Left, int Top, int Width, int Height) frame = default)
    {
        if (borderless) return window == target ? null : target;
        foreach (var s in screens)
            if (window.X >= s.X && window.Y >= s.Y && window.X + window.Width <= s.X + s.Width && window.Y + window.Height <= s.Y + s.Height) return null;
        return FramedPlace(window.Width, window.Height, target, work, frame);
    }

    /// <summary>
    /// The client rectangle of a framed window of <paramref name="width"/> x <paramref name="height"/>: clamped to the
    /// <paramref name="screen"/> (windowservice.cpp:337-374) and to its <paramref name="work"/> area less the frame
    /// (<see cref="FitFramed"/>), centred with its frame on the screen, or on the work area when it had to be fitted to it.
    /// <paramref name="frame"/>: what stands left of and above the client area, and the frame's whole width and height.
    /// </summary>
    public static (int X, int Y, int Width, int Height) FramedPlace(int width, int height, (int X, int Y, int Width, int Height) screen,
        (int X, int Y, int Width, int Height) work, (int Left, int Top, int Width, int Height) frame)
    {
        var first = WindowedPlacement(width, height, screen.Width, screen.Height, 0, 0);
        var fit = FitFramed(first.Width, first.Height, work.Width, work.Height, frame.Width, frame.Height);
        var area = fit == (first.Width, first.Height) ? screen : work;
        var place = WindowedPlacement(fit.Width, fit.Height, area.Width, area.Height, frame.Width, frame.Height);
        return (area.X + place.OuterX + frame.Left, area.Y + place.OuterY + frame.Top, fit.Width, fit.Height);
    }

    /// <summary>
    /// Not the client's, whose topmost full screen stays above the program the player goes to: a window that is to be topmost
    /// (<see cref="WindowPlan.TopMost"/>) is so only while the game has the focus. Without it (Alt+Tab, the Windows key, another
    /// program's message) it goes behind the program in front, or, when that is no ordinary window (<paramref name="ordinaryFront"/>:
    /// the task bar, the desktop), only below the always-on-top ones. <paramref name="active"/>: the game has the focus, null
    /// while nobody has it (nothing changes then). <paramref name="isTopMost"/>: what the window is now, so a window that is right
    /// already is not touched, nor one another tool made topmost. <paramref name="restyled"/>: the window's style was just
    /// changed, which brings it before the other programs' windows in every screen mode.
    /// </summary>
    public static WindowStep Stack(bool topMost, bool? active, bool isTopMost, bool restyled, bool ordinaryFront)
    {
        if (active == null) return WindowStep.Stay;
        if (active == true) return topMost && !isTopMost ? WindowStep.TopMost : WindowStep.Stay;
        if (!restyled && !(topMost && isTopMost)) return WindowStep.Stay;
        return ordinaryFront ? WindowStep.BehindActive : WindowStep.BelowTopMost;
    }

    /// <summary>
    /// Deviation from <see cref="WindowedPlacement"/>: a framed window has to fit inside the work area (the screen less its
    /// panels or its task bar) with its frame. On Windows nothing else sees to it: a client size of the whole screen puts the
    /// bottom of the game under the task bar and past the screen's edge. On Linux the window manager enforces it when it places
    /// a new window but not when it hands a window back after the full-screen state: it keeps a client size of the whole
    /// screen, the frame then reaches past the screen's edge and the compositor then runs it at about 2 frames a second (seen
    /// under kwin on XWayland, GitHub issue #10). Returns the client size clamped so that the client plus the frame is at most
    /// the work area (at least 1 x 1).
    /// </summary>
    public static (int Width, int Height) FitFramed(int width, int height, int workWidth, int workHeight, int frameWidth, int frameHeight)
        => (Math.Max(1, Math.Min(width, workWidth - frameWidth)), Math.Max(1, Math.Min(height, workHeight - frameHeight)));

    /// <summary>
    /// The client area of a fixed window of w x h (ApplyWindowMode's windowed branch, windowservice.cpp:337-374): the size
    /// is clamped to the screen, and the outer rectangle (client plus the 0xca0000 frame, <paramref name="frame"/>) is
    /// centred on the screen, rounded down, not above or left of 0,0. Returns the client size and the outer position.
    /// </summary>
    public static (int Width, int Height, int OuterX, int OuterY) WindowedPlacement(int width, int height, int screenWidth, int screenHeight, int frameWidth, int frameHeight)
    {
        if (screenWidth < width) width = screenWidth;
        if (screenHeight < height) height = screenHeight;
        int outerW = width + frameWidth, outerH = height + frameHeight;
        int x = (int)Math.Max(0f, MathF.Floor((screenWidth - outerW) * 0.5f));
        int y = (int)Math.Max(0f, MathF.Floor((screenHeight - outerH) * 0.5f));
        return (width, height, x, y);
    }
}
