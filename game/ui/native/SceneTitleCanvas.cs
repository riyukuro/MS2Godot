using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The login screen's own parts drawn natively: the picture of <see cref="SceneTitleWindow"/>. What comes in moves as whole
/// layers, so nothing is drawn a second time for it, and at rest nothing runs.</summary>
public sealed partial class SceneTitleCanvas : PlacedCanvas
{
    public const string Movie = "uiscenelogin";
    const string LogoClip = "logo_ani", Logo = "logo_cbt", MarksClip = "export_use_grade", Marks = "grade", RightsClip = "export_ani_copyright", Rights = "export_mc_copyright",
        Corner = "export_icon_btn_lobby", ExitIcon = "export_lobbyicon_exit", OptionIcon = "export_lobbyicon_option", PrevIcon = "export_lobbyicon_prev";
    static readonly Vector2 IconAt = new(24, 12);
    static readonly Color IconTone = new(1, 1, 1, 0.75f);
    static readonly StringName NodeName = "SceneTitleCanvas";

    /// <summary>A clip that comes in once and then rests: its place on the screen, and in it the layer its frames move.</summary>
    sealed class Coming { public DrawLayer Place; public LayerTrack Track; public int Rest, Frame = -1; }

    readonly SceneTitleWindow win;
    Coming logo, marks, rights;
    float buttons = 1;

    public SceneTitleCanvas(SceneTitleHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        Name = NodeName;
    }

    public static void Ask(NativePictures p)
    {
        p.Tracks(LogoClip); p.Get(Logo);
        p.Tracks(MarksClip); MarksOf(p);
        Rests(p, Corner);
        foreach (string icon in new[] { ExitIcon, OptionIcon, PrevIcon }) p.Get(icon);
    }

    /// <summary>The marks of all ages the client has; the global client has none in it.</summary>
    static NativePicture MarksOf(NativePictures p) => p.Get(Marks, p.State(Marks, "all").End);

    protected override bool HasLight => false;

    protected override void Make()
    {
        logo = NewComing(LogoClip, "_show");
        marks = NewComing(MarksClip, "popup");
        if (win.View.CopyRight) rights = NewComing(RightsClip, "popup");
        base.Make();
    }

    Coming NewComing(string clip, string state)
    {
        var place = NewLayer();
        return new Coming { Place = place, Track = new LayerTrack(NewLayer(inside: place), pics.Tracks(clip).Parts[0]), Rest = pics.State(clip, state).End };
    }

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        Put(logo, pics.Get(Logo));
        Put(marks, MarksOf(pics));
        if (rights != null)
        {
            var picture = pics.Get(Rights);
            Put(rights, picture);
            foreach (var t in picture.Texts) DrawText(rights.Track.Layer, t, assets.Str("$s_common_copyright"), Vector2.Zero);
        }
        var places = win.Places;
        for (int i = 0; i < places.Count; i++)
            pics.Get((SceneTitleSpot)places[i].Part switch { SceneTitleSpot.Exit => ExitIcon, SceneTitleSpot.Option => OptionIcon, _ => PrevIcon }).Draw(Over.Id, At(places[i].X, places[i].Y) + IconAt, IconTone);
        FillOwn(PlacedMarks.Own);

        static void Put(Coming c, NativePicture picture)
        {
            c.Track.Layer.Clear();
            DrawPicture(c.Track.Layer, picture, Vector2.Zero);
        }
    }

    protected override Face? FaceOf(in Place p) => new Face(Corner, (SceneTitleSpot)p.Part switch
    {
        SceneTitleSpot.Exit => "$s_serverlist_exit", SceneTitleSpot.Option => "$s_serverlist_option", _ => "$s_serverlist_selectmode",
    });

    protected override void FillOwn(PlacedMarks own)
    {
        var view = win.View;
        var (x, y, by) = win.Logo;
        Pose(logo, new Transform2D(new Vector2((float)by, 0), new Vector2(0, (float)by), At(x, y)));
        Pose(marks, new Transform2D(0, At(win.Marks.X, win.Marks.Y)));
        if (rights != null) Pose(rights, new Transform2D(0, At(win.CopyRight.X, win.CopyRight.Y)));
        if (buttons == (float)view.ButtonsAlpha) return;
        buttons = (float)view.ButtonsAlpha;
        foreach (var l in new[] { OnWindow, Over }) RenderingServer.CanvasItemSetModulate(l.Id, new Color(1, 1, 1, buttons));

        void Pose(Coming c, Transform2D place)
        {
            RenderingServer.CanvasItemSetVisible(c.Place.Id, view.Shown);
            RenderingServer.CanvasItemSetTransform(c.Place.Id, place);
            int frame = Math.Min(c.Rest, (int)view.Frame);
            if (c.Frame != frame) c.Track.Show(c.Frame = frame);
        }
    }
}
