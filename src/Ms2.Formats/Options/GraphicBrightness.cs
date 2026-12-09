namespace Ms2.Formats.Options;

/// <summary>
/// The graphic option's brightness (graphic/brightness, Unk_GraphicState +0x0c). The client's only use of it is SetBrightness
/// (@0x14125e5c0, gameoptionstruct.cpp:2141-2177), called once from CGameOption::FUN_141243860 (gameoption.cpp:1923-1928) in
/// MS2::Run before the message loop (ms2.cpp:1174): it fills a D3D gamma ramp with channel[i] = clamp(i + n, 0, 255) (times 257)
/// for every channel and sets it on the device (SetGammaRamp), so the whole screen, the UI included, is shifted by n of 255
/// steps. The option dialog has no control for it and the file value is not clamped on load (ReadGameOptionInt, :1981).
/// The reset value is 1 (FUN_14125d8c0, :1913).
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
}
