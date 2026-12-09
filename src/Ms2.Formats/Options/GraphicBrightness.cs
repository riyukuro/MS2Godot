namespace Ms2.Formats.Options;

/// <summary>
/// The graphic option's brightness (graphic/brightness, Unk_GraphicState +0x0c). The client's only use of it is SetBrightness
/// (@0x14125e5c0, gameoptionstruct.cpp:2141-2177), called once from CGameOption::FUN_141243860 (gameoption.cpp:1923-1928) in
/// MS2::Run before the message loop (ms2.cpp:1174): it fills a D3D gamma ramp with channel[i] = clamp(i + n, 0, 255) (times 257)
/// for every channel and sets it on the device (SetGammaRamp), so the whole screen, the UI included, is shifted by n of 255
/// steps. The option dialog has no control for it and the file value is not clamped on load (ReadGameOptionInt, :1981).
/// The reset value is 1 (FUN_14125d8c0, :1913). A D3D9 gamma ramp acts only on an exclusive full-screen device, and the client
/// makes one only for screen mode 0: RecreateRenderer takes USE_FULLSCREEN only when its flag is set and the window is not
/// maximized (windowservice.cpp:274-277), the option switch passes <c>nScreenMode == 0</c> as that flag (gameoptionstruct.cpp:2225)
/// and the start-up path follows the same rule (ms2renderservice.cpp:699-707). The window and full window modes (the dialog's
/// two choices, 1 and 2) show no shift (<see cref="Effective"/>).
/// </summary>
public static class GraphicBrightness
{
    /// <summary>The value the client's options reset to.</summary>
    public const int Baseline = 1;

    /// <summary>The client's gamma ramp entry for input level <paramref name="level"/> (0..255) at brightness
    /// <paramref name="n"/>: the output level 0..255.</summary>
    public static int Ramp(int n, int level) => Math.Clamp(level + n, 0, 255);

    /// <summary>The shift of the drawn image, in 0..1 colour units, from the image at <see cref="Baseline"/>: 0 at the default,
    /// n - 1 steps of 255 otherwise (added to every colour channel after everything else is drawn, then clamped by the display).</summary>
    public static float Offset(int n) => (n - Baseline) / 255f;

    /// <summary>The brightness that shows for screen mode <paramref name="screenMode"/> (0 full screen, 1 window, 2 full window):
    /// <paramref name="n"/> in full screen, the reset value (no shift) in the two windowed modes.</summary>
    public static int Effective(int screenMode, int n) => screenMode == 0 ? n : Baseline;
}
