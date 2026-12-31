using System;
using System.Runtime.CompilerServices;
using Godot;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// Draws the health bars over the heads (<see cref="HpBarSign"/>) from the pictures of the bar's movie: the frame of the bar's rank,
/// and the gauge at the guide's place, cut by its grid so that its ends keep their form at every width. One for all layers with bars;
/// all of a bar lies on one page, so bars that follow one another are one draw.
/// </summary>
public sealed class HpBarArt : HeadSignArt
{
    public const string Movie = "uihpbar";
    const string Bar = "hpbar_entity_HPBar", Gauge = Bar + "/m_renderHp", Guide = "m_guideHp";
    /// <summary>The ranks the movie has a frame for.</summary>
    static readonly int[] Ranks = { 1, 0, 2, 3, 4, 6, 7, 10, 100 };
    const int First = 0;

    static readonly ConditionalWeakTable<UiAssets, HpBarArt> all = new();

    /// <summary>A bar at one rank: its frame, and the box the full gauge takes in it.</summary>
    internal sealed record Form(NativePicture Back, Vector2 At, float Height, int Width);

    readonly Form[] forms = new Form[Ranks.Length];
    NativePicture friendly, hostile;
    NineCtx grid;

    HpBarArt(UiAssets assets) : base(assets, Movie, "health bars", Ask, NativeWindowArt.StartPart(assets, Movie, HpBarArt.Ask)) { LayOutAhead(); }

    /// <summary>The art of these UI packs, begun on a worker with the first call.</summary>
    public static HpBarArt Of(UiAssets assets) => all.GetValue(assets, static a => new HpBarArt(a));

    static NativePicture Back(NativePictures pics, int rank) =>
        pics.Part(Bar, "back", static (n, _) => n is not (Guide or "m_renderHp"), pics.FrameOf(Bar, "_rank" + rank), Transform2D.Identity);
    static NativePicture Fill(NativePictures pics, string label) => pics.Get(Gauge, pics.FrameOf(Gauge, label));

    public static void Ask(NativePictures pics)
    {
        foreach (int rank in Ranks) Back(pics, rank);
        Fill(pics, "friendly");
        Fill(pics, "hostile");
    }

    protected override string LayOut(NativePictures pics)
    {
        friendly = Fill(pics, "friendly");
        hostile = Fill(pics, "hostile");
        var bounds = pics.BoundsOf(Gauge) ?? default;
        for (int i = 0; i < Ranks.Length; i++)
        {
            int frame = pics.FrameOf(Bar, "_rank" + Ranks[i]);
            if (pics.TransformAt(Bar, Guide, frame) is not { } guide) return "the guide of the gauge";
            // GetWidthCeil of the guide, and its place and height
            forms[i] = new Form(Back(pics, Ranks[i]), guide * bounds.Position, bounds.Size.Y * guide.Y.Length(),
                                (int)Math.Ceiling(bounds.Size.X * guide.X.Length() - 1e-4));
        }
        grid = new NineCtx { Bounds = bounds, Grid = pics.GridOf(Gauge) ?? bounds, Sx = 1, Sy = 1 };
        return Plain(friendly) && Plain(hostile) && bounds.HasArea() ? null : "the gauge";
    }

    // laid out on the worker, which takes no texture: a picture whose page is missing breaks the art when the pages are taken
    static bool Plain(NativePicture p)
    {
        foreach (var q in p.Quads) if (q.Turned || q.Outline != null || q.Add) return false;
        return p.Quads.Count > 0 && p.Texts.Count == 0;
    }

    /// <summary>The bar at a rank; for one the movie has no frame for the first frame stays, as with a new clip.</summary>
    internal Form Of(int rank)
    {
        int i = Array.IndexOf(Ranks, rank);
        return forms[i < 0 ? First : i];
    }

    /// <summary>Fills <paramref name="layer"/> with the bar, the gauge <paramref name="width"/> wide, in the movie's units.</summary>
    internal void Paint(DrawLayer layer, Form form, bool friend, int width)
    {
        layer.Clear();
        if (friendly.Quads[0].Tex == null) TakePages();
        form.Back.Draw(layer.Id, Vector2.Zero);
        if (width > 0) Cells(layer.Id, friend ? friendly : hostile, form, width);
        Painted();
    }

    // the pieces of the gauge between the lines of its grid, each at its place for the width
    void Cells(Rid ci, NativePicture gauge, Form form, int width)
    {
        grid.Sx = width / grid.Bounds.Size.X;
        grid.Sy = form.Height / grid.Bounds.Size.Y;
        Span<float> xs = stackalloc float[4], ys = stackalloc float[4];
        foreach (var q in gauge.Drawn)
        {
            Cuts(xs, q.Dst.Position.X, q.Dst.End.X, grid.Grid.Position.X, grid.Grid.End.X);
            Cuts(ys, q.Dst.Position.Y, q.Dst.End.Y, grid.Grid.Position.Y, grid.Grid.End.Y);
            var per = q.Src.Size / q.Dst.Size;
            for (int y = 0; y < 3; y++)
                for (int x = 0; x < 3; x++)
                {
                    if (xs[x + 1] <= xs[x] || ys[y + 1] <= ys[y]) continue;
                    var from = new Vector2(grid.MapX(xs[x]), grid.MapY(ys[y]));
                    var to = new Vector2(grid.MapX(xs[x + 1]), grid.MapY(ys[y + 1]));
                    if (to.X <= from.X || to.Y <= from.Y) continue;
                    var src = new Rect2(q.Src.Position + (new Vector2(xs[x], ys[y]) - q.Dst.Position) * per, new Vector2(xs[x + 1] - xs[x], ys[y + 1] - ys[y]) * per);
                    q.Tex.DrawRectRegion(ci, new Rect2(form.At + from, to - from), src, q.Mul);
                }
        }
    }

    static void Cuts(Span<float> at, float from, float to, float a, float b)
    {
        at[0] = from;
        at[1] = Math.Clamp(a, from, to);
        at[2] = Math.Clamp(b, from, to);
        at[3] = to;
    }
}
