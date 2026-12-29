using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The storm's bar, drawn from <see cref="NativeStormBar"/>. The light of the full bar runs in the renderer; the storm's way only
/// moves its mark and what of the bar shows.</summary>
public sealed partial class StormBarCanvas : GuildCanvasBase
{
    public const string Movie = "uistormbar";
    const string Dialog = "stormbar_gage", Mark = "m_storm", Watch = "m_watch", Time = "m_watchText", Distance = "m_safeDistance", MetersKey = "$stormbar_meter";
    const int CapDepth = 1, FullDepth = 5, RimDepth = 9;
    /// <summary>The time has another colour when it is nearly over.</summary>
    static readonly Color LastSeconds = new(0xffcf1bff);
    static readonly Rect2 Full = new(12, 39, 352, 26);
    static readonly StringName NodeName = "StormBar";

    readonly NativeStormBar part;
    DrawLayer full, mark, watch, texts;
    double? way = -1;

    public StormBarCanvas(NativeStormBar part, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, part, assets, art, image, missing)
    {
        this.part = part;
        Name = NodeName;
    }

    public static void Ask(NativePictures p)
    {
        PieceOf(p, CapDepth); PieceOf(p, FullDepth); PieceOf(p, RimDepth);
        foreach (var child in new[] { Mark, Watch, Time, Distance }) Only(p, Dialog, child);
    }

    static NativePicture PieceOf(NativePictures p, int depth) => p.Part(Dialog, depth switch { CapDepth => "cap", FullDepth => "full", _ => "rim" }, static (name, _) => string.IsNullOrEmpty(name),
        0, Transform2D.Identity, from: depth, to: depth, nested: depth == FullDepth ? NativePictures.Plays : 0);

    protected override void Make()
    {
        DrawPicture(NewLayer(), PieceOf(pics, CapDepth), Vector2.Zero);
        full = NewLayer();
        RenderingServer.CanvasItemSetClip(full.Id, true);
        PieceOf(pics, FullDepth).Play(full.Id, Vector2.Zero, pics.Rate, FrameRateClock.RenderTime);
        DrawPicture(NewLayer(), PieceOf(pics, RimDepth), Vector2.Zero);
        texts = NewLayer();
        DrawPicture(watch = NewLayer(), Only(pics, Dialog, Watch), Vector2.Zero);
        DrawPicture(mark = NewLayer(), Only(pics, Dialog, Mark), Vector2.Zero);
    }

    protected override void Fill()
    {
        part.Drawn();
        if (part.Way != way)
        {
            way = part.Way;
            // before the first circle the bar is full and the mark at its start, as the file has them
            RenderingServer.CanvasItemSetCustomRect(full.Id, true, Full with { Size = new((float)(way ?? 1) * Full.Size.X, Full.Size.Y) });
            RenderingServer.CanvasItemSetVisible(full.Id, way != 0);
            RenderingServer.CanvasItemSetTransform(mark.Id, new Transform2D(0, new((float)(way ?? 0) * Full.Size.X, 0)));
        }
        RenderingServer.CanvasItemSetVisible(watch.Id, part.Left != null);
        texts.Clear();
        if (part.Left is { } left) One(texts, Dialog, Time, $"{left / 60:00}:{left % 60:00}", Vector2.Zero, color: part.Ending ? LastSeconds : null);
        if (part.Outside > 0) One(texts, Dialog, Distance, assets.Str(MetersKey).Replace("{0}", part.Outside.ToString(System.Globalization.CultureInfo.InvariantCulture)), Vector2.Zero);
    }
}
