using System;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// Check (res://tests/canvas_region.tscn, needs a real renderer; no game data) of the edges of a region of a large texture
/// (engine patch 0099). Regions of pages of 1024 to 4096 pixels are drawn much larger than they are, their UV held inside the
/// region, as windows draw the pieces of their pictures. Each must look like the same pixels drawn from a texture of their own:
/// 1) nothing of the page's other pixels comes in at an edge, plain, mirrored or turned;
/// 2) no row or column of the region is missing at an edge;
/// 3) a frame of nine pieces (its page has the frame's own edge pixels once more around it) is the same as well;
/// 4) a shader reads the region it was given (<c>REGION_RECT</c>), to the last bit.
/// Quits with 0 when every check holds, else 1. Run it with each rendering method.
/// </summary>
public partial class CanvasRegionCheck : Node
{
    const int Grow = 24, Gap = 8;
    // odd places in the last half of a page: there a half float has steps of 1/2048 of the page
    static readonly Rect2I[] Places = { new(0, 0, 13, 7), new(2731, 3003, 13, 7), new(3075, 2049, 13, 7), new(4083, 4089, 13, 7), new(1365, 1023, 13, 7) };
    static readonly int[] Pages = { 1024, 2048, 4096 };
    static readonly Rect2I Frame = new(3331, 2777, 13, 7);
    enum Turn { None, Mirror, Upside, Transpose }

    sealed partial class Board : Node2D
    {
        public Texture2D Page;
        public ImageTexture[] Own;
        public ImageTexture OwnFrame;
        public Rect2I[] At;
        public Rect2I FrameAt;
        public bool FromPage;

        public override void _Draw()
        {
            for (int i = 0; i < At.Length; i++)
                foreach (var turn in Enum.GetValues<Turn>())
                {
                    var size = (Vector2)At[i].Size * Grow;
                    var to = new Rect2(Spot(i, turn), size);
                    if (turn == Turn.Mirror) to.Size = to.Size with { X = -size.X };
                    if (turn == Turn.Upside) to.Size = to.Size with { Y = -size.Y };
                    var from = FromPage ? new Rect2(At[i].Position, At[i].Size) : new Rect2(Vector2.Zero, At[i].Size);
                    DrawTextureRectRegion(FromPage ? Page : Own[i], to, from, Colors.White, turn == Turn.Transpose, clipUV: true);
                }
            for (int i = 0; i < 2; i++)
            {
                using var box = new StyleBoxTexture { Texture = FromPage ? Page : OwnFrame, RegionRect = FromPage ? new Rect2(FrameAt.Position, FrameAt.Size) : new Rect2(Vector2.Zero, FrameAt.Size) };
                box.SetTextureMarginAll(2);
                if (i == 1) box.AxisStretchHorizontal = box.AxisStretchVertical = StyleBoxTexture.AxisStretchMode.Tile;
                DrawStyleBox(box, new Rect2(Spot(At.Length, (Turn)(2 * i)), FrameSize));
            }
        }

        static Vector2 Spot(int i, Turn turn) => new(Gap + (int)turn * (13 * Grow + Gap), Gap + i * (13 * Grow + Gap));
    }

    static readonly Vector2I FrameSize = new(601, 301);
    int fails;

    void Expect(bool ok, string what)
    {
        if (!ok) fails++;
        GD.Print($"canvas region: {(ok ? "OK" : "FAIL")} {what}");
    }

    public override async void _Ready()
    {
        try
        {
            foreach (int page in Pages) await Look(page);
        }
        catch (Exception e) { Expect(false, e.ToString()); }
        GD.Print($"canvas region: {(fails == 0 ? "OK" : "FAIL")} {RenderingServer.GetCurrentRenderingMethod()}, {fails} failed");
        GetTree().Quit(fails == 0 ? 0 : 1);
    }

    // the piece's own pixels have no red, the rest of the page is full of it
    static Color Pixel(int x, int y) => Color.Color8(0, (byte)(60 + (x * 53 + y * 97) % 190), (byte)(40 + (x * 31 + y * 71) % 200));

    async System.Threading.Tasks.Task Look(int page)
    {
        var at = Array.ConvertAll(Places, p => new Rect2I(new Vector2I(Math.Min(p.Position.X * page / 4096, page - p.Size.X), Math.Min(p.Position.Y * page / 4096, page - p.Size.Y)), p.Size));
        using var sheet = Image.CreateEmpty(page, page, false, Image.Format.Rgba8);
        sheet.Fill(new Color(1, 0, 0));
        var own = new ImageTexture[at.Length];
        for (int i = 0; i < at.Length; i++)
        {
            using var piece = Image.CreateEmpty(at[i].Size.X, at[i].Size.Y, false, Image.Format.Rgba8);
            for (int y = 0; y < at[i].Size.Y; y++) for (int x = 0; x < at[i].Size.X; x++) piece.SetPixel(x, y, Pixel(x, y));
            sheet.BlitRect(piece, new Rect2I(Vector2I.Zero, at[i].Size), at[i].Position);
            own[i] = ImageTexture.CreateFromImage(piece);
        }
        var frameAt = new Rect2I(Frame.Position * page / 4096, Frame.Size);
        using var frame = Image.CreateEmpty(Frame.Size.X, Frame.Size.Y, false, Image.Format.Rgba8);
        for (int y = -1; y <= Frame.Size.Y; y++)
            for (int x = -1; x <= Frame.Size.X; x++)
            {
                int inX = Math.Clamp(x, 0, Frame.Size.X - 1), inY = Math.Clamp(y, 0, Frame.Size.Y - 1);
                sheet.SetPixel(frameAt.Position.X + x, frameAt.Position.Y + y, Pixel(inX, inY));
                frame.SetPixel(inX, inY, Pixel(inX, inY));
            }
        using var ownFrame = ImageTexture.CreateFromImage(frame);
        using var tex = ImageTexture.CreateFromImage(sheet);
        var boards = new Board[2];
        var views = new SubViewport[3];
        for (int i = 0; i < 2; i++)
        {
            views[i] = View(new Vector2I(4 * (13 * Grow + Gap) + Gap, (at.Length + 1) * (13 * Grow + Gap) + Gap));
            views[i].AddChild(boards[i] = new Board { Page = tex, Own = own, OwnFrame = ownFrame, At = at, FrameAt = frameAt, FromPage = i == 0, TextureFilter = CanvasItem.TextureFilterEnum.Linear, TextureRepeat = CanvasItem.TextureRepeatEnum.Disabled });
        }
        // the shader's own view of the region: green where it is the one that was asked for
        views[2] = View(new Vector2I(at.Length, 1));
        using var shader = new Shader { Code = "shader_type canvas_item;\nrender_mode unshaded;\nuniform vec4 want;\nvoid fragment() { COLOR = REGION_RECT == want ? vec4(0.0, 1.0, 0.0, 1.0) : vec4(1.0, 0.0, 0.0, 1.0); }\n" };
        for (int i = 0; i < at.Length; i++)
        {
            var material = new ShaderMaterial { Shader = shader };
            material.SetShaderParameter("want", new Vector4(at[i].Position.X, at[i].Position.Y, at[i].Size.X, at[i].Size.Y) / page);
            views[2].AddChild(new Sprite2D { Texture = tex, RegionEnabled = true, RegionRect = new Rect2(at[i].Position, at[i].Size), Centered = false, Position = new Vector2(i, 0), Scale = Vector2.One / (Vector2)at[i].Size, Material = material });
        }
        for (int i = 0; i < 4; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);

        using var drawn = views[0].GetTexture().GetImage();
        using var right = views[1].GetTexture().GetImage();
        if (OS.GetEnvironment("MS2_REGION_SHOTS") is { Length: > 0 } dir) { drawn.SavePng($"{dir}/region-{page}.png"); right.SavePng($"{dir}/region-{page}-own.png"); }
        int foreign = 0, off = 0, worst = 0, seen = 0;
        byte[] a = drawn.GetData(), b = right.GetData();   // rgba; nothing drawn: all 0
        for (int i = 0; i < a.Length; i += 4)
        {
            if (b[i + 3] > 0) seen++;
            if (a[i] > 0) foreign++;
            int d = Math.Max(Math.Abs(a[i + 3] - b[i + 3]), Math.Max(Math.Abs(a[i + 1] - b[i + 1]), Math.Abs(a[i + 2] - b[i + 2])));
            worst = Math.Max(worst, d);
            if (d > 4) off++;
        }
        int all = at.Length * 4 * 13 * 7 * Grow * Grow + 2 * FrameSize.X * FrameSize.Y;
        Expect(seen == all, $"page {page}: {seen} of {all} pixels drawn");
        Expect(foreign == 0, $"page {page}: {foreign} pixels with something of the page's other pixels");
        Expect(off == 0, $"page {page}: {off} pixels unlike the piece in a texture of its own (most: {worst} of 255)");
        using var told = views[2].GetTexture().GetImage();
        int same = 0;
        for (int i = 0; i < at.Length; i++) if (told.GetPixel(i, 0) is { G8: 255, R8: 0 }) same++;
        Expect(same == at.Length, $"page {page}: {same} of {at.Length} regions reach a shader unchanged");
        foreach (var v in views) v.Free();
        foreach (var o in own) o.Dispose();
    }

    SubViewport View(Vector2I size)
    {
        var v = new SubViewport { Size = size, Disable3D = true, TransparentBg = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        AddChild(v);
        return v;
    }
}
