using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The line over a watched player, drawn natively, of the party's and of the survival round's: the picture of <see cref="WatchWindow"/>.
/// The name fades in and out as the file has it, which the renderer does.</summary>
public sealed partial class WatchCanvas : PlacedCanvas
{
    /// <summary>The names of one of the two files.</summary>
    public sealed record Names(string Movie, string Dialog, string Guide, string Key, string Text, string Target, string Message);
    public static readonly Names Party = new("uiobservedialog", "ObserverDialog", "m_QuitObserveGuide", "m_key", "m_infotext", "TargetInfo", null),
        Survival = new("uisurvivalobserverdialog", "survival_observer_dialog", "m_quitObserveGuide", "m_key", "m_infotext", "m_targetInfo", "m_gameMessage");

    const string Detail = "Detail", KeyName = "ESC", Ground = "m_bg";
    const float KeyX = 14, KeyWide = 68, KeyHigh = 48, KeyGap = 10, TextEnd = 5, EndGap = 12, GuideHigh = 68;
    static readonly StringName NodeName = "WatchCanvas";

    readonly Names names;
    readonly WatchWindow win;
    DrawLayer line;
    float guide;
    ShaderMaterial fades;     // kept as long as the line

    public WatchCanvas(WatchWindowHost host, Names names, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(names.Movie, host, host.Window, assets, art, image, missing)
    {
        (win, this.names) = (host.Window, names);
        Name = NodeName;
    }

    protected override bool HasLight => false;

    static string GuideOf(Names n) => n.Dialog + "/" + n.Guide;
    static string TargetOf(Names n) => n.Dialog + "/" + n.Target;

    public static void Ask(NativePictures p, Names n)
    {
        p.Get(GuideOf(n) + "/" + Ground);
        p.Get(GuideOf(n) + "/" + n.Key);
        p.Get(GuideOf(n) + "/" + n.Text);
        p.Get(TargetOf(n) + "/" + Detail);
        p.Tracks(TargetOf(n));
        if (n.Message != null) Only(p, n.Dialog, n.Message);
    }

    protected override void Make()
    {
        base.Make();
        line = NewLayer();
        fades = NativeSweep.Breathe(line, pics.Tracks(TargetOf(names)).Parts.Find(static p => p.Name == Detail));
    }

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var view = win.View;
        PictureText info = pics.Get(GuideOf(names) + "/" + names.Text).Texts[0], key = pics.Get(GuideOf(names) + "/" + names.Key).Texts[0];
        string leave = Words(view.LeaveKey);
        // the ground is as wide as the sign and the words
        float wide = MathF.Ceiling(TextWidth(info, leave)) + TextEnd, text = KeyX + KeyWide + KeyGap;
        guide = text + wide + EndGap;
        var at = At(win.KeyX, win.KeyY);
        DrawPicture(back, pics.Fitted(GuideOf(names), Ground, 0, At(guide, GuideHigh)), at);
        DrawPicture(back, pics.Fitted(GuideOf(names), names.Key, 0, At(KeyWide, KeyHigh)), at + At(KeyX, 9));
        One(back, key with { Rect = new Rect2(0, key.Rect.Position.Y, KeyWide, key.Rect.Size.Y) }, KeyName, at + At(KeyX, 9));
        One(back, info with { Rect = new Rect2(info.Rect.Position, At(wide + 4, info.Rect.Size.Y)) }, leave, at + At(text, 20));
        if (names.Message != null && view.Message.Length > 0) Lines(back, Named(Only(pics, names.Dialog, names.Message), names.Message), Escape(view.Message), Vector2.Zero);
        DrawTarget();
    }

    void DrawTarget()
    {
        var l = line;
        l.Clear();
        string said = win.View.Line(Words);
        RenderingServer.CanvasItemSetVisible(line.Id, said.Length > 0);
        if (said.Length == 0) return;
        var picture = pics.Get(TargetOf(names) + "/" + Detail);
        var t = picture.Texts[0];
        float wide = TextWidth(t, said);
        DrawPicture(l, picture, Vector2.Zero);
        One(l, t with { Rect = new Rect2(t.Rect.Position, At(wide + 8, t.Rect.Size.Y)) }, said, Vector2.Zero);
        // the sign and the name together stand over the middle: the party's over the key's line, the round's over the screen
        RenderingServer.CanvasItemSetTransform(line.Id, new Transform2D(0, At((win.Middle ?? guide / 2) - (t.Rect.Position.X + wide + 4) / 2, win.LineY)));
    }

    protected override Face? FaceOf(in Place p) => null;
}
