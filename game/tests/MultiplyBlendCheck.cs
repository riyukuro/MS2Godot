using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// What a movie's multiply puts on the screen (res://tests/multiply_blend.tscn, in a window): the target times 1 + a·(c - 1), as the
/// client's multiply shader has it (render_staticshader.h:92, sfr_d3d9_01e.cpp:762), read back pixel by pixel. A picture's transparent
/// part leaves the target as it was, half of it darkens by half as much, and a clip faded out darkens nothing; the same through the
/// shader of a clip with a colour transform. A linear (HDR) target keeps what lies under a transparent part too. Quits with 0.
/// </summary>
public partial class MultiplyBlendCheck : Node
{
    static readonly Color Under = new(0.8f, 0.6f, 0.4f), Over = new(0.5f, 0.25f, 1f);
    static readonly StringName Hdr = "ms2_hdr_2d", R = "cm_r", G = "cm_g", B = "cm_b", A = "cm_a", O = "cm_o";
    readonly List<string> fails = new();

    /// <summary>The picture: transparent black, <see cref="Over"/> at half and at full alpha, 16 pixels each.</summary>
    static ImageTexture Picture()
    {
        using var img = Image.CreateEmpty(48, 16, false, Image.Format.Rgba8);
        img.FillRect(new Rect2I(0, 0, 16, 16), new Color(0, 0, 0, 0));
        img.FillRect(new Rect2I(16, 0, 16, 16), new Color(Over, 0.5f));
        img.FillRect(new Rect2I(32, 0, 16, 16), Over);
        return ImageTexture.CreateFromImage(img);
    }

    static Color Want(float a) => new(Under.R * (1 + a * (Over.R - 1)), Under.G * (1 + a * (Over.G - 1)), Under.B * (1 + a * (Over.B - 1)));

    void Is(Image img, Vector2I at, Color want, string what)
    {
        var p = img.GetPixelv(at);
        float off = Math.Max(Math.Abs(p.R - want.R), Math.Max(Math.Abs(p.G - want.G), Math.Abs(p.B - want.B)));
        GD.Print($"multiply blend: {what}: {p.R:0.00} {p.G:0.00} {p.B:0.00} (a {p.A:0.00}), wanted {want.R:0.00} {want.G:0.00} {want.B:0.00}");
        if (off > 0.015f || p.A < 0.99f) fails.Add(what);
    }

    async Task Look(bool linear)
    {
        RenderingServer.GlobalShaderParameterSet(Hdr, linear ? 1f : 0f);
        var view = new SubViewport { Size = new Vector2I(64, 96), UseHdr2D = linear, Disable3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        AddChild(view);
        view.AddChild(new ColorRect { Color = Under, Size = new Vector2(64, 96) });
        var pic = Picture();
        Sprite2D Row(int row, Node parent) { var s = new Sprite2D { Texture = pic, Centered = false, Position = new Vector2(0, row * 32), TextureFilter = CanvasItem.TextureFilterEnum.Nearest }; parent.AddChild(s); return s; }
        var clip = new Node2D();
        view.AddChild(clip);
        Row(0, clip);
        MovieClipNode.ApplyBlend(clip, 3);
        var faded = new Node2D { Modulate = new Color(1, 1, 1, 0.5f) };
        view.AddChild(faded);
        Row(1, faded);
        MovieClipNode.ApplyBlend(faded, 3);
        var map = new ShaderMaterial { Shader = ColorMap.ShaderOf(2) };
        map.SetShaderParameter(R, new Vector4(1, 0, 0, 0));
        map.SetShaderParameter(G, new Vector4(0, 1, 0, 0));
        map.SetShaderParameter(B, new Vector4(0, 0, 1, 0));
        map.SetShaderParameter(A, new Vector4(0, 0, 0, 0));
        map.SetShaderParameter(O, new Vector4(0, 0, 0, 1));
        Row(2, view).Material = map;
        for (int i = 0; i < 4; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var img = view.GetTexture().GetImage();
        if (linear) img.LinearToSrgb();
        string on = linear ? "linear target, " : "";
        var rows = new[] { ("a clip", 1f), ("a clip at half alpha", 0.5f), ("a clip with a colour transform", 1f) };
        for (int r = 0; r < rows.Length; r++)
        {
            Is(img, new Vector2I(8, r * 32 + 8), Under, $"{on}{rows[r].Item1}, transparent part");
            if (linear) continue;   // there the engine multiplies linear values, so only what changes nothing is the same
            Is(img, new Vector2I(24, r * 32 + 8), Want(0.5f * rows[r].Item2), $"{rows[r].Item1}, half-transparent part");
            Is(img, new Vector2I(40, r * 32 + 8), Want(rows[r].Item2), $"{rows[r].Item1}, opaque part");
        }
        Is(img, new Vector2I(56, 8), Under, $"{on}beside the picture");
        view.QueueFree();
        RenderingServer.GlobalShaderParameterSet(Hdr, 0f);
    }

    public override async void _Ready()
    {
        try { await Look(false); await Look(true); }
        catch (Exception e) { fails.Add(e.Message); }
        GD.Print(fails.Count == 0 ? "multiply blend: OK" : "multiply blend: FAIL\n  " + string.Join("\n  ", fails));
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
