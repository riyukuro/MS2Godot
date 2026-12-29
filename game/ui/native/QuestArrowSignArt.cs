using System.Runtime.CompilerServices;
using Godot;

namespace Ms2Godot.Ui.Native;

/// <summary>The marks of the quest guide: the arrow over a target, the one over a portal and the distance beside the player. The
/// uiquestnavigation movie.</summary>
public sealed class QuestArrowSignArt : HeadSignArt
{
    public const string Movie = "uiquestnavigation";
    const string Target = "UIQuestNavigation_target_hud", Portal = "UIQuestNavigation_portal_hud", Pc = "UIQuestNavigation_pc_hud", Distance = "m_distance";
    static readonly ConditionalWeakTable<UiAssets, QuestArrowSignArt> all = new();

    PictureText distance;
    Rect2 box;
    Transform2D stands;

    QuestArrowSignArt(UiAssets assets) : base(assets, Movie, "marks of the quest guide", Ask, NativeWindowArt.StartPart(assets, Movie, QuestArrowSignArt.Ask)) { }

    public static QuestArrowSignArt Of(UiAssets assets) => all.GetValue(assets, static a => new QuestArrowSignArt(a));

    public static void Ask(NativePictures pics)
    {
        TargetOf(pics);
        PortalOf(pics);
        FieldOf(pics);
    }

    static NativePicture TargetOf(NativePictures pics) => pics.Get(Target, 0, Transform2D.Identity);
    static NativePicture PortalOf(NativePictures pics) => pics.Playing(Portal, Transform2D.Identity);
    static PictureText FieldOf(NativePictures pics) =>
        pics.Part(Pc, Distance, static (n, _) => n == Distance, 0, Transform2D.Identity).Texts is { Count: > 0 } t ? t[0] : null;

    internal double Fps => Art.Pictures.Rate;
    internal string Initial => distance.Initial;

    protected override string LayOut(NativePictures pics)
    {
        if (TargetOf(pics).Quads.Count == 0) return "the arrow over a target";
        if ((distance = FieldOf(pics)) == null) return "the field of the distance";
        // the field leans, so its text is laid out in the field's own box
        if (distance.Turned is not { } turned) return "the lean of the distance";
        (box, stands) = turned;
        return null;
    }

    /// <summary>Whether an arrow can be drawn at once.</summary>
    internal bool Ready(bool portal) => portal ? There(Portal, PortalOf) : There(Target, TargetOf);

    internal void Paint(PopupInk ink, bool portal)
    {
        ink.Put(portal ? PortalOf(Art.Pictures) : TargetOf(Art.Pictures));
        Painted();
    }

    internal DrawLayer Words(LayerTree tree)
    {
        var layer = tree.Add(tree.Root);
        RenderingServer.CanvasItemSetTransform(layer.Id, stands);
        return layer;
    }

    internal void Paint(DrawLayer layer, CanvasItem host, float zoom, string text)
    {
        layer.Clear();
        if (text.Length > 0)
        {
            var style = distance.Style;
            Art.Text.Follow(host);
            Art.Text.Zoom = zoom;
            if (!text.Contains('\n') && Art.Text.WholeWidth(style, text, 1) <= box.Size.X - 2 * TextPainter.Gutter)
                Art.Text.Draw(layer.Id, style, text, box, box.Position, Vector2.One, style.Color, layer.Pages);
            else
                Art.Text.Draw(layer.Id, style, Art.Text.Rich(style, Plain(text), box.Size.X, static _ => default).Within(box.Size.Y - 2 * TextPainter.Gutter), box, box.Position, style.Color, layer.Pages);
            Art.Text.Zoom = 1;
            TextPainter.End();
        }
        Painted();
    }
}
