using Godot;
using Ms2.Formats.Options;

namespace Ms2Godot.Tests;

/// <summary>
/// Check (res://tests/fsr_option.tscn) of the FSR 1 resolution scaling setting: every [render] fsr value parses to its
/// scale (Settings.ParseFsr, the one the config and MS2_FSR go through), an unknown one gives off and prints one settings
/// line, a known one prints none, the sharpness is held to 0..2, and RendererSettings.ApplyFsr puts the scale on a
/// viewport: off keeps the engine's Bilinear mode at scale 1 untouched, a mode gives Fsr at its scale with the sharpness,
/// and off again puts Bilinear and 1 back.
///   godot-mono --headless --path . res://tests/fsr_option.tscn
/// Quits with 0 when it holds, else 1.
/// </summary>
public partial class FsrOptionCheck : Node
{
    int fails;

    void Check(bool ok, string what)
    {
        if (!ok) fails++;
        GD.Print($"fsr option: {(ok ? "ok" : "FAIL")} {what}");
    }

    public override void _Ready()
    {
        foreach (var (text, scale) in new[]
        {
            ("off", 1f), ("Off", 1f), ("", 1f), ("quality", FsrScaling.Quality), ("BALANCED", FsrScaling.Balanced),
            ("performance", 0.5f), ("ultra", 1f / 3f), ("0.6", 0.6f), ("0.99995", 1f),
        })
        {
            var before = Settings.LastUnknownLine;
            float got = Settings.ParseFsr(text);
            Check(Mathf.IsEqualApprox(got, scale) && Settings.LastUnknownLine == before, $"fsr '{text}' gives {got}, want {scale}, no settings line");
        }
        foreach (var text in new[] { "bogus", "true", "1.5", "0.1" })
        {
            var before = Settings.LastUnknownLine;
            float got = Settings.ParseFsr(text);
            var line = Settings.LastUnknownLine;
            Check(got == 1f && line != before && line.StartsWith($"settings: [render] fsr '{text}' is not") && line.EndsWith("using off"),
                  $"fsr '{text}' gives {got} (want 1) and the line '{line}'");
        }
        Check(Mathf.IsEqualApprox(Settings.ParseFsrSharpness("1.5"), 1.5f), "sharpness 1.5");
        var b2 = Settings.LastUnknownLine;
        Check(Mathf.IsEqualApprox(Settings.ParseFsrSharpness("9"), 0.2f) && Settings.LastUnknownLine != b2, "sharpness 9 gives 0.2 and a line");

        var vp = new SubViewport();
        AddChild(vp);
        Check(vp.Scaling3DMode == Viewport.Scaling3DModeEnum.Bilinear && vp.Scaling3DScale == 1f, "a fresh viewport is Bilinear at 1");
        Settings.Fsr = 1f;
        RendererSettings.ApplyFsr(vp);
        Check(vp.Scaling3DMode == Viewport.Scaling3DModeEnum.Bilinear && vp.Scaling3DScale == 1f, $"off: {vp.Scaling3DMode} at {vp.Scaling3DScale}, want Bilinear at 1");
        vp.Scaling3DScale = 1.5f;   // a scale some other setting made: with fsr off it is left alone
        RendererSettings.ApplyFsr(vp);
        Check(vp.Scaling3DMode == Viewport.Scaling3DModeEnum.Bilinear && vp.Scaling3DScale == 1.5f, "off leaves another setting's scale alone");
        vp.Scaling3DScale = 1f;
        vp.Size = new Vector2I(1920, 1080);
        Check(RendererSettings.PassSize(vp) == new Vector2I(1920, 1080), $"off: the glow, outline and shimmer passes are {RendererSettings.PassSize(vp)}, want the window's 1920x1080");
        foreach (var scale in new[] { FsrScaling.Quality, FsrScaling.Performance, 0.6f })
        {
            Settings.Fsr = scale;
            RendererSettings.ApplyFsr(vp);
            Check(vp.Scaling3DMode == Viewport.Scaling3DModeEnum.Fsr && Mathf.IsEqualApprox(vp.Scaling3DScale, scale)
                  && Mathf.IsEqualApprox(vp.FsrSharpness, Settings.FsrSharpness), $"fsr {FsrScaling.Name(scale)}: {vp.Scaling3DMode} at {vp.Scaling3DScale}, sharpness {vp.FsrSharpness}");
            var (iw, ih) = FsrScaling.InternalSize(1920, 1080, scale);   // the 3D image the passes' textures must match
            Check(RendererSettings.PassSize(vp) == new Vector2I(iw, ih), $"fsr {FsrScaling.Name(scale)}: the passes are {RendererSettings.PassSize(vp)}, want the internal {iw}x{ih}");
        }
        Settings.Fsr = 1f;
        RendererSettings.ApplyFsr(vp);
        Check(vp.Scaling3DMode == Viewport.Scaling3DModeEnum.Bilinear && vp.Scaling3DScale == 1f, $"off again: {vp.Scaling3DMode} at {vp.Scaling3DScale}, want Bilinear at 1");

        GD.Print($"fsr option: {(fails == 0 ? "ok" : "FAIL")}, {fails} failures");
        GetTree().Quit(fails == 0 ? 0 : 1);
    }
}
