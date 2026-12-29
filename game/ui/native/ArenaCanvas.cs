using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The window of the arenas for one player, drawn natively: the picture of <see cref="ArenaWindow"/>.</summary>
public sealed partial class ArenaCanvas : PlacedCanvas
{
    public const string Movie = "uiindividualpvpdialog";
    const string Dialog = "individual_pvp_dialog", Tab = "tab_pvparena", Wait = "textField2", Seal = Tab + "/m_effect", Stamp = Seal + "/@3,0", Spark = "export_effect_particle1",
        Name0 = "m_arenaName", Detail = "m_arenaDetail";
    const double BannerX = 276, BannerY = 47, BannerWide = 500, BannerHigh = 162;
    /// <summary>The seal comes from its frame "play" on, its sparks with the frame in which it stands, and it rests on "show".</summary>
    const int SealFrom = 2, SparkFrom = 9, SealRest = 69;
    static readonly Vector2 SealAt = At(208, 16);
    static readonly StringName NodeName = "ArenaCanvas";
    static readonly Func<string, string, bool> noSeal = static (n, _) => n != "m_effect";

    readonly ArenaWindow win;
    readonly ArenaView view;
    readonly Part[] tabs = new Part[ArenaView.Arenas];
    DrawLayer seal;
    LayerTrack stamp;
    Rect2 stands;
    readonly TalkClip[] sparks = new TalkClip[2];
    double frame = SealRest;
    int sealedOn;

    public ArenaCanvas(ArenaWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        (win, view) = (host.Window, host.Window.View);
        Name = NodeName;
    }

    protected override bool HasLight => false;

    static NativePicture TabPicture(NativePictures p, int frame) => p.Part(Tab, "tab", noSeal, frame, Transform2D.Identity);
    static string SymbolOf(ArenaAct act) => act switch { ArenaAct.Unregister => "UIIndividualPvPDialog_button_b", ArenaAct.Join => "UIIndividualPvPDialog_button_c", _ => "UIIndividualPvPDialog_button_a" };

    public static void Ask(NativePictures p)
    {
        AskPlain(p, null, 0);
        Frame(p, Dialog); Only(p, Dialog, Name0); Only(p, Dialog, Detail);
        Rests(p, Tab, f => TabPicture(p, f));
        for (var act = ArenaAct.Register; act <= ArenaAct.Join; act++) Rests(p, SymbolOf(act));
        p.Get(Stamp);
        for (int f = p.Timeline(Spark).Frames - 1; f >= 0; f--) p.Get(Spark, f);
        AskSlots(p);
    }

    protected override void Make()
    {
        base.Make();
        for (int i = 0; i < tabs.Length; i++) tabs[i] = NewPart(Tab, i + 1, DrawTab);
        seal = NewLayer();
        foreach (var part in pics.Tracks(Seal).Parts)
        {
            if (part.Name == null)
            {
                stamp = new LayerTrack(NewLayer(inside: seal), part); DrawPicture(stamp.Layer, pics.Get(Stamp), Vector2.Zero);
                stands = part.Frames[Math.Min(SealRest, part.Frames.Length - 1)].Xf * pics.Get(Stamp).Bounds;
                stands.Position += SealAt;
                continue;
            }
            var l = NewLayer(true, seal);
            RenderingServer.CanvasItemSetTransform(l.Id, part.Frames[0].Xf);
            sparks[part.Name == "m_leftEffect" ? 0 : 1] = new TalkClip(l, Spark);
        }
    }

    /// <summary>An arena's button has two lines, which both move with its picture.</summary>
    void DrawTab(Part p)
    {
        var (picture, at) = (TabPicture(pics, p.Frame), At(ArenaWindow.ArenaX, ArenaWindow.TopOf(p.Index)));
        DrawPicture(p.Layer, picture, at);
        foreach (var (field, text) in new[] { (TextField, view.NameOf(p.Index)), (Wait, view.WaitOf(p.Index)) })
        {
            var t = Named(picture, field);
            One(p.Layer, t, text, at, view.Signed == p.Index ? BesideSeal(t) : 0);
        }
    }

    /// <summary>Where the seal stands in the window, for the checks.</summary>
    internal Rect2 SealOn => new(stands.Position + At(ArenaWindow.ArenaX, ArenaWindow.TopOf(Math.Max(1, sealedOn))), stands.Size);

    /// <summary>The room of a line that the seal stands on: a longer one is made smaller and ends before it.</summary>
    double BesideSeal(PictureText t) => t.Rect.Position.Y < stands.End.Y && t.Rect.End.Y > stands.Position.Y ? Math.Max(1, stands.Position.X - t.Rect.Position.X - 4) : 0;

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var frame = Frame(pics, Dialog);
        DrawPicture(back, frame, Vector2.Zero);
        // a text of the window itself has a "$key" in the file, or stands there in the file's own language
        foreach (var t in frame.Texts) One(back, t, Words(t.Initial), Vector2.Zero);
        if (view.Chosen == 0) return;
        DrawImage(back, view.Banner, At(BannerX, BannerY), BannerWide, BannerHigh);
        One(front, Named(Only(pics, Dialog, Name0), Name0), view.Name, Vector2.Zero);
        // the field reaches down behind the line about the rewards: larger letters end above it
        var detail = Named(Only(pics, Dialog, Detail), Detail);
        float room = frame.Texts.Select(t => t.Rect.Position.Y - detail.Rect.Position.Y).Where(y => y > detail.Rect.Size.Y / 2).DefaultIfEmpty(detail.Rect.Size.Y).Min();
        Lines(back, detail with { Rect = new Rect2(detail.Rect.Position, detail.Rect.Size.X, Math.Min(room, detail.Rect.Size.Y)) }, view.Detail, Vector2.Zero);
        for (int i = 0; i < view.Rewards.Count; i++)
            if (view.Rewards[i] != null) GroundSlot(At(ArenaWindow.RewardX + i * ArenaWindow.RewardStep, ArenaWindow.RewardY), ArenaWindow.RewardSize, view, view.Rewards[i]);
    }

    protected override Face? FaceOf(in Place p) => (ArenaSpot)p.Part switch
    {
        ArenaSpot.Close => new(Exit),
        ArenaSpot.Act => new(SymbolOf(view.Act), ArenaView.LabelOf(view.Act)) { Most = LineIn(p) },
        ArenaSpot.Reward => SlotFace(p),
        _ => null,
    };

    protected override void FillMore(PlacedMarks marks)
    {
        bool again = (marks & PlacedMarks.Content) != 0;
        for (int i = 1; i <= tabs.Length; i++)
        {
            if (view.Has(i)) ShowAgain(tabs[i - 1], LookOf(new((int)ArenaSpot.Arena, i)), again); else Hide(tabs[i - 1]);
        }
        if (view.Signed != sealedOn)
        {
            sealedOn = view.Signed;
            frame = SealRest;
            if (sealedOn != 0) RenderingServer.CanvasItemSetTransform(seal.Id, new Transform2D(0, At(ArenaWindow.ArenaX, ArenaWindow.TopOf(sealedOn)) + SealAt));
        }
        if ((marks & PlacedMarks.Own) != 0 && marks != PlacedMarks.All && sealedOn != 0) { frame = SealFrom; Wake(); }
        ShowSeal();
    }

    void ShowSeal()
    {
        RenderingServer.CanvasItemSetVisible(seal.Id, sealedOn != 0);
        if (sealedOn == 0) return;
        stamp.Show((int)frame);
        double spark = frame >= SealRest ? -1 : TalkClip.Age(frame, SparkFrom);
        foreach (var s in sparks) s?.Play(pics, spark);
    }

    protected override bool Moves => frame < SealRest || base.Moves;
    protected override void Move(double delta)
    {
        base.Move(delta);
        if (frame >= SealRest) return;
        int before = (int)frame;
        frame = Math.Min(SealRest, frame + delta * pics.Rate);
        if ((int)frame != before) ShowSeal();
    }
}
