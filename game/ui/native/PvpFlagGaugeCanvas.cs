using System;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The flag's gauge of the team battle, drawn from <see cref="NativePvpFlagGauge"/>. The lights of the two halves and of the mark run in
/// the renderer; a new share only moves the mark and the line between the halves.</summary>
public sealed partial class PvpFlagGaugeCanvas : GuildCanvasBase
{
    public const string Movie = "uipvpteamflaggaguedialog";
    const string Dialog = "pvp_team_flag_gague", Slider = Dialog + "/m_slider";
    const int GroundDepth = 1, RedDepth = 3, BlueDepth = 8, MiddleDepth = 13;
    static readonly string[] arrows = ["m_leftArrow", "m_rightArrow"];
    /// <summary>What of the two fills shows: from the left end to the line, and from the line to the right end.</summary>
    const float Left = 5, Right = 223, Top = 3, High = 20;
    /// <summary>The mark's place at the first share, at the middle one and at the last; between them it goes evenly.</summary>
    const float MarkFirst = -1.85f, MarkLast = 212, MarkTop = -7;
    static readonly StringName NodeName = "PvpFlagGauge";

    readonly NativePvpFlagGauge part;
    DrawLayer red, blue, mark;
    readonly DrawLayer[] ways = new DrawLayer[2];

    public PvpFlagGaugeCanvas(NativePvpFlagGauge part, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, part, assets, art, image, missing)
    {
        this.part = part;
        Name = NodeName;
    }

    public static void Ask(NativePictures p)
    {
        foreach (int depth in new[] { GroundDepth, RedDepth, BlueDepth, MiddleDepth }) PieceOf(p, depth);
        MarkOf(p);
        foreach (string arrow in arrows) Only(p, Slider, arrow);
    }

    static NativePicture PieceOf(NativePictures p, int depth) => p.Part(Dialog, "piece " + depth.ToString(System.Globalization.CultureInfo.InvariantCulture), static (name, _) => string.IsNullOrEmpty(name),
        0, Transform2D.Identity, from: depth, to: depth, nested: depth is RedDepth or BlueDepth ? NativePictures.Plays : 0);
    static NativePicture MarkOf(NativePictures p) => p.Part(Slider, "mark", static (name, _) => string.IsNullOrEmpty(name), 0, Transform2D.Identity, nested: NativePictures.Plays);

    protected override void Make()
    {
        DrawPicture(NewLayer(), PieceOf(pics, GroundDepth), Vector2.Zero);
        red = Half(RedDepth);
        blue = Half(BlueDepth);
        DrawPicture(NewLayer(), PieceOf(pics, MiddleDepth), Vector2.Zero);
        mark = NewLayer();
        MarkOf(pics).Play(mark.Id, Vector2.Zero, pics.Rate, FrameRateClock.RenderTime);
        for (int i = 0; i < ways.Length; i++) DrawPicture(ways[i] = NewLayer(mark), Only(pics, Slider, arrows[i]), Vector2.Zero);
        MarkOf(pics).Play(NewLayer(mark, true).Id, Vector2.Zero, pics.Rate, FrameRateClock.RenderTime, add: true);   // its light lies over the arrows

        DrawLayer Half(int depth)
        {
            var layer = NewLayer();
            RenderingServer.CanvasItemSetClip(layer.Id, true);
            PieceOf(pics, depth).Play(layer.Id, Vector2.Zero, pics.Rate, FrameRateClock.RenderTime);
            PieceOf(pics, depth).Play(NewLayer(layer, true).Id, Vector2.Zero, pics.Rate, FrameRateClock.RenderTime, add: true);
            return layer;
        }
    }

    protected override void Fill()
    {
        part.Drawn();
        float share = (part.Percent - NativePvpFlagGauge.First) / (float)(NativePvpFlagGauge.Last - NativePvpFlagGauge.First), line = Left + share * (Right - Left);
        Show(red, Left, line);
        Show(blue, line, Right);
        RenderingServer.CanvasItemSetTransform(mark.Id, new Transform2D(0, new(Mathf.Lerp(MarkFirst, MarkLast, share), MarkTop)));
        RenderingServer.CanvasItemSetVisible(ways[0].Id, part.Arrow == PvPTeamFlagGagueDialogController.ArrowDown);
        RenderingServer.CanvasItemSetVisible(ways[1].Id, part.Arrow == PvPTeamFlagGagueDialogController.ArrowUp);

        static void Show(DrawLayer half, float from, float to)
        {
            RenderingServer.CanvasItemSetCustomRect(half.Id, true, new Rect2(from, Top, to - from, High));
            RenderingServer.CanvasItemSetVisible(half.Id, to > from);
        }
    }
}
