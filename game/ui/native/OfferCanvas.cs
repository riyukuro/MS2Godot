using System.Linq;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The offer drawn natively: the picture of <see cref="OfferWindow"/>. Each part is drawn once where it comes to rest, and its layer
/// moves and fades as the clip's frames say.</summary>
public sealed partial class OfferCanvas : PlacedCanvas
{
    public const string Movie = "uismartrecommendnotifydialog";
    const string Body = "UISmartRecommendNotifyDialog_Body", Helper = Body + "/m_npc", ItemGround = Body + "/m_itemSlot", Words = "m_descriptionText", Next = "export_btn_type_d_a", Buy = "export_btn_type_d_b";
    /// <summary>The second helper's picture begins there.</summary>
    const int SecondHelper = 10;
    const float BuyBy = 1.43f;
    static readonly StringName NodeName = "OfferCanvas";
    static readonly Vector2 Point = new(0, (float)OfferWindow.Over);

    readonly OfferWindow win;
    readonly List<LayerTrack> tracks = new();
    DrawLayer band, helper, ground, buttons, words;
    Transform2D bandAt;

    public OfferCanvas(OfferWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        Name = NodeName;
    }

    public static void Ask(NativePictures p)
    {
        p.Tracks(Body);
        BandOf(p); p.Get(Helper); p.Get(Helper, SecondHelper); GroundOf(p); WordsOf(p);
        Rests(p, Next); AskStretched(p, Buy, BuyBy);
        AskSlots(p);
    }

    static NativeSweep.Part TrackOf(NativePictures p, string name) => p.Tracks(Body).Parts.Find(x => x.Name == name);
    static Transform2D RestOf(NativePictures p, string name) => TrackOf(p, name).Frames[OfferView.Stands].Xf;
    /// <summary>The band has a grid: it is made at the size it comes to.</summary>
    static NativePicture BandOf(NativePictures p) => p.Part(Body, "band", static (n, _) => n is null, OfferView.Stands, Transform2D.Identity);
    static NativePicture GroundOf(NativePictures p) => p.Part(ItemGround, "ground", static (n, _) => n is null, 0, Transform2D.Identity);
    static NativePicture WordsOf(NativePictures p) => p.Get(Body + "/" + Words);

    protected override bool HasLight => false;
    protected override DrawLayer ButtonsIn => buttons;
    protected override int? LitSlots => OnWindow;

    protected override void Make()
    {
        band = Moving(null); helper = Moving("m_npc"); ground = Moving("m_itemSlot"); buttons = Moving("m_closeButton");
        base.Make();
        Follow(SlotLayer, "m_itemSlot");
        words = Moving(Words);
        Pose();
    }

    DrawLayer Moving(string name) { var l = NewLayer(); Follow(l, name); return l; }

    /// <summary>What is drawn in the layer where the part stands goes the part's way.</summary>
    void Follow(DrawLayer layer, string name)
    {
        var part = TrackOf(pics, name);
        var to = new Transform2D(0, Point);
        var back = (to * part.Frames[OfferView.Stands].Xf).AffineInverse();
        tracks.Add(new LayerTrack(layer, new NativeSweep.Part { Name = part.Name, Frames = part.Frames.Select(f => (to * f.Xf * back, f.Mul)).ToArray() }));
    }

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        foreach (var l in new[] { band, helper, ground, words }) l.Clear();
        var view = win.View;
        DrawPicture(band, BandOf(pics), Point);
        DrawPicture(helper, pics.Get(Helper, view.Helper == 0 ? 0 : SecondHelper), Point + RestOf(pics, "m_npc").Origin);
        var slot = Point + RestOf(pics, "m_itemSlot").Origin;
        DrawPicture(ground, GroundOf(pics), slot);
        GroundSlot(At(OfferWindow.ItemX, OfferWindow.ItemY), OfferWindow.ItemSize, view, view.Item, hit: new((int)OfferSpot.Item));
        var t = WordsOf(pics).Texts[0];
        var at = Point + RestOf(pics, Words).Origin;
        if (TooSmall(t, view.Words))
        {
            // all the room between the item and the buttons, for more lines than the movie's one
            float top = (float)(OfferWindow.ItemY + OfferWindow.ItemSize) + 1;
            var field = t with { Rect = new Rect2(t.Rect.Position.X + at.X, top, t.Rect.Size.X, (float)OfferWindow.ButtonY - 1 - top), Style = t.Style.Wrapped() };
            DrawRich(words, field, view.Words, Vector2.Zero, middle: true, shrinks: true, freely: true);
        }
        else DrawTextWithin(words, t, view.Words, at, t.Rect.Size.X - 4);
        Pose();
    }

    protected override void FillOwn(PlacedMarks own) => Pose();
    void Pose() { foreach (var t in tracks) t.Show(win.View.Open ? (int)win.View.Frame : OfferView.Last); }

    protected override Face? FaceOf(in Place p) => (OfferSpot)p.Part switch
    {
        OfferSpot.Buy => new(Buy, win.View.BuyLabel) { Wide = OfferWindow.BuyWide / BuyBy, High = OfferWindow.ButtonHigh, State = win.View.CanPress ? null : "up" },
        OfferSpot.Next => new(Next, "$s_smart_recommend_close") { State = win.View.CanPress ? null : "up" },
        _ => null,
    };
}
