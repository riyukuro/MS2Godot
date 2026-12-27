using System;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// The background picture is opaque (res://tests/backdrop_border.tscn, needs a display, no game data): a picture of one colour
/// whose left half has the alpha 239 of the shipped pictures' borders and whose right half is opaque is drawn as the field draws
/// its background, over a red clear colour. Both halves must show the picture's own colour, with the plain and the star
/// shader, in display colours and through the float buffer. Quits with 0 when they do, else 1.
/// </summary>
public partial class BackdropBorderCheck : Node
{
    static readonly Color Own = Color.Color8(211, 190, 170);

    public override void _Ready() => Run();

    async void Run()
    {
        int rc = 1;
        try { rc = await Shots() ? 0 : 1; }
        catch (Exception e) { GD.PrintErr("backdrop border: FAIL " + e); }
        GD.Print($"backdrop border: {(rc == 0 ? "ok" : "FAIL")}");
        GetTree().Quit(rc);
    }

    async System.Threading.Tasks.Task<bool> Shots()
    {
        var root = GetTree().Root;
        RenderingServer.SetDefaultClearColor(Colors.Red);
        using var img = Image.CreateEmpty(64, 64, false, Image.Format.Rgba8);
        img.Fill(Own);
        img.FillRect(new Rect2I(0, 0, 32, 64), Own with { A = 239 / 255f });
        var material = new ShaderMaterial();
        var layer = new CanvasLayer { Layer = -10 };
        layer.AddChild(new TextureRect
        {
            Texture = ImageTexture.CreateFromImage(img), Material = material, Size = root.GetVisibleRect().Size,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale,
        });
        AddChild(layer);
        AddChild(new Camera3D { Current = true, Compositor = Ms2Bloom.GammaOut() });
        AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Canvas, BackgroundCanvasMaxLayer = -10 } });
        bool good = true;
        foreach (string shader in new[] { "backdrop", "backdrop_stars" })
            foreach (bool display in new[] { false, true })
            {
                material.Shader = GD.Load<Shader>($"res://shaders/{shader}.gdshader");
                RendererSettings.SetDisplayColours(root, display);
                for (int i = 0; i < 4; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var tex = root.GetTexture();
                using var shot = tex.GetImage();
                int w = shot.GetWidth(), h = shot.GetHeight();
                Color border = shot.GetPixel(w / 4, h / 2), inside = shot.GetPixel(w * 3 / 4, h / 2);
                bool holds = Near(border) && Near(inside);
                GD.Print($"backdrop border: {shader}, {(display ? "display colours" : "float buffer")}: border {border.R8},{border.G8},{border.B8}, inside {inside.R8},{inside.G8},{inside.B8}, picture {Own.R8},{Own.G8},{Own.B8}{(holds ? "" : " FAIL")}");
                good &= holds;
            }
        return good;
    }

    static bool Near(Color c) => Math.Abs(c.R8 - Own.R8) <= 1 && Math.Abs(c.G8 - Own.G8) <= 1 && Math.Abs(c.B8 - Own.B8) <= 1;
}
