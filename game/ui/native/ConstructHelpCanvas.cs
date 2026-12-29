using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The list of the build mode's keys drawn by the engine (<see cref="ConstructHelpWindow"/>) from the pictures of the game's own movie.</summary>
public sealed partial class ConstructHelpCanvas : PlacedCanvas
{
    public const string Movie = "uiconstructhelpdialog";
    const string Dialog = "UIConstructHelpDialog", Fold = "btn_housinghelp", Building = "construct", Planning = "designhome", Folded = "minimize";
    static readonly StringName NodeName = "ConstructHelpCanvas";

    /// <summary>The movie's fields for one line are lower.</summary>
    const float OneLineHigh = 36;

    readonly ConstructHelpWindow win;

    public ConstructHelpCanvas(ConstructHelpWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        Name = NodeName;
    }

    protected override bool HasLight => false;

    static NativePicture ListOf(NativePictures p, string form) => p.Part(Dialog, "list", static (n, _) => n is null or TextField, p.FrameOf(Dialog, form), Transform2D.Identity);

    public static void Ask(NativePictures p)
    {
        foreach (string s in new[] { Building, Planning, Folded }) ListOf(p, s);
        Rests(p, Fold);
        foreach (string s in new[] { "selected_up", "selected_over", "selected_down" }) p.Get(Fold, p.State(Fold, s).End);
    }

    NativePicture Shown => ListOf(pics, win.Folded ? Folded : win.View.Planning ? Planning : Building);

    /// <summary>The lines that are wider than their fields: the original cuts them off, here they are drawn smaller. For the checks.</summary>
    internal IEnumerable<Rect2> TooWide => Shown.Texts.Where(t => t.Rect.Size.Y <= OneLineHigh && TextWidth(Line(t), assets.Str(t.Initial)) > t.Rect.Size.X - 4).Select(t => t.Rect);

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var list = Shown;
        DrawPicture(back, list, Vector2.Zero);
        foreach (var t in list.Texts)
            if (t.Rect.Size.Y > OneLineHigh) Lines(back, t, assets.Str(t.Initial), Vector2.Zero); else One(back, t, assets.Str(t.Initial), Vector2.Zero);
    }

    protected override Face? FaceOf(in Place p) => (ConstructHelpSpot)p.Part == ConstructHelpSpot.Fold ? new(Fold) { Selected = win.Folded } : null;
}
