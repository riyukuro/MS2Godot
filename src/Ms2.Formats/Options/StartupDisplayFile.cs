using System.Globalization;
using System.Text;

namespace Ms2.Formats.Options;

/// <summary>
/// The engine settings a run starts its first window with, written from the saved graphic options. The engine creates its
/// window from the project's settings before any script runs, so a window made from the options in a script is a second
/// window state: the first one opens at the project's default size and mode and the saved one replaces it a few seconds
/// later (a visible resize, a wrong first frame). The engine reads a second settings file (the project's settings
/// override) before it creates the window; the game keeps this file there, written whenever the options are saved.
/// The client has no such step: it creates its window once, from the saved mode and size (MS2RenderService::OnInit,
/// ms2renderservice.cpp:699-743), which this makes the first window do too.
/// </summary>
public static class StartupDisplayFile
{
    /// <summary>The engine's window mode settings (DisplayServer::WindowMode): windowed and full screen.</summary>
    public const int ModeWindowed = 0, ModeFullscreen = 3;
    /// <summary>Godot display/window/size/initial_position_type values: 0 = Absolute (initial_position), 1 = Center of Primary Screen, 3 = Center of Other Screen.</summary>
    public const int PositionAbsolute = 0, PositionCenterPrimary = 1, PositionCenterOtherScreen = 3;

    /// <summary>
    /// The file's text. <paramref name="screenMode"/> is the option's screen mode (0 full screen, 1 window, 2 full window),
    /// <paramref name="width"/> x <paramref name="height"/> its size, <paramref name="msaaIndex"/> its antialiasing index
    /// (<see cref="GraphicOptionTable.GetMultisampleValue"/>) and <paramref name="vsync"/> its vsync flag. The window is what
    /// the game makes of the request once it runs: the plan of <see cref="ScreenModes.Plan"/> on a screen of
    /// <paramref name="screenWidth"/> x <paramref name="screenHeight"/>, which is the <paramref name="primary"/> one or not (on
    /// Windows, <paramref name="windows"/>, the popup over the screen, elsewhere the window manager's full-screen state; or the
    /// framed window). <paramref name="placed"/> is the client rectangle the game gives the window where it decides that itself
    /// (Windows), in the engine's screen coordinates; without it the engine centres the window on the work area.
    /// <paramref name="centred"/>: the engine's own centring ends at that place, so the file names no coordinates, which would be wrong once
    /// another monitor is switched on or off (<see cref="CentresAt"/>).
    /// <paramref name="pathTracing"/> (our own path tracing option) turns on the engine's path tracing switch, which the engine reads
    /// once as it starts (it makes its mesh buffers ray tracing inputs from then on); off, the file has no line for it and the engine
    /// keeps its default (off).
    /// </summary>
    public static string Render(int screenMode, int width, int height, int msaaIndex, bool vsync, int screenWidth, int screenHeight, bool windows, bool pathTracing = false,
        int initialScreen = MonitorChoice.Primary, bool primary = true, (int X, int Y, int Width, int Height)? placed = null, bool centred = false)
    {
        var r = new WindowRequest(screenMode == 0, screenMode == 2, width, height);
        var plan = ScreenModes.Plan(r, screenWidth, screenHeight, windows, primary);
        var (w, h) = placed is { } size ? (size.Width, size.Height) : (plan.Width, plan.Height);
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.Append("; the window and renderer the game starts with, written from the saved options; the game rewrites this file\n");
        sb.Append("[display]\n\n");
        sb.Append(inv, $"window/size/mode={(plan.WmFullscreen ? ModeFullscreen : ModeWindowed)}\n");
        sb.Append(inv, $"window/size/window_width_override={w}\n");
        sb.Append(inv, $"window/size/window_height_override={h}\n");
        sb.Append(inv, $"window/size/borderless={(plan.Borderless ? "true" : "false")}\n");
        sb.Append(inv, $"window/size/always_on_top={(plan.TopMost ? "true" : "false")}\n");
        // 1 = the middle of the primary screen (the engine's default); 3 = the middle of initial_screen (explicit monitor choice);
        // the middle is the work area's, so a window the game places on the screen itself has its absolute position (relative to
        // the top-left of the whole desktop, as the engine reports it). When the monitors changed since, the engine keeps the
        // window on a screen that is there, with only a third of it on that screen, until the first script moves it (ScreenMode.FirstWindow).
        if (placed is { } at && !centred)
        {
            sb.Append(inv, $"window/size/initial_position_type={PositionAbsolute}\n");
            sb.Append(inv, $"window/size/initial_position=Vector2i({at.X}, {at.Y})\n");
        }
        else if (initialScreen >= 0)
        {
            sb.Append(inv, $"window/size/initial_position_type={PositionCenterOtherScreen}\n");
            sb.Append(inv, $"window/size/initial_screen={initialScreen}\n");
        }
        else
        {
            sb.Append(inv, $"window/size/initial_position_type={PositionCenterPrimary}\n");
        }
        sb.Append(inv, $"window/vsync/vsync_mode={(vsync ? 1 : 0)}\n\n");
        sb.Append("[rendering]\n\n");
        sb.Append(inv, $"anti_aliasing/quality/msaa_3d={MsaaSetting(GraphicOptionTable.GetMultisampleValue(msaaIndex))}\n");
        if (pathTracing) sb.Append(PathTracingLine);
        return sb.ToString();
    }

    /// <summary>
    /// Whether the engine on Windows opens a window of the screen's size exactly over the screen when it is told to centre it: it centres
    /// it on the work area and then moves it to the work area's corner at least, which is the screen's own corner unless the task
    /// bar is at the left or at the top.
    /// </summary>
    public static bool CentresAt((int X, int Y) screen, (int X, int Y) work) => screen == work;

    /// <summary>The [rendering] line that turns on the engine's path tracing switch.</summary>
    public const string PathTracingLine = "pathtracing/enabled=true\n";

    /// <summary>Puts <paramref name="text"/> in <paramref name="path"/> so that a reader (the engine of a second client starting
    /// while this one saves) sees the old file or the new one whole, never an empty or half-written one
    /// (<see cref="AtomicFile"/>).</summary>
    public static void WriteAtomic(string path, string text) => AtomicFile.Write(path, text);

    /// <summary>The engine's 3D multisampling setting (0 off, 1 2x, 2 4x, 3 8x) of a framebuffer mode
    /// (<see cref="GraphicOptionTable.MultisampleCount"/>).</summary>
    public static int MsaaSetting(int fbMode) => GraphicOptionTable.MultisampleCount(fbMode) switch { >= 8 => 3, >= 4 => 2, >= 2 => 1, _ => 0 };
}
