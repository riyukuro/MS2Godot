using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The note of a mail from the game drawn natively: the picture of <see cref="MailNoteWindow"/>. The renderer plays the light round
/// the button, and the note comes and goes as one layer, so at rest nothing runs.</summary>
public sealed partial class MailNoteCanvas : PlacedCanvas
{
    public const string Movie = "uisystemmailnotifydialog";
    const string Fla = "UISystemMailNotifyDialog_fla.", Clip = Fla + "MCEventBalloonMotion_3", Mail = Fla + "popup_eventBalloon_4", Event = Fla + "popup_ontimeEventBalloon_7",
        ShowButton = "UISystemMailNotifyDialog_btn_show", Ring = "export_effect_particle4", Line = "export_line_dialog", Blue = "export_btn_type_d_b", Gray = "export_btn_type_d_a", Box6 = "export_bg_06";
    const double Box6Wide = 58, Box6High = 55, PlainWide = 70, LineWide = 30, MailLine = 9.76, EventLine = 11.16;
    const float RingScale = 1.649f;
    static readonly Vector2 ringAt = At(-8.2, -8.2), mailLine = At(4.6, 83), eventLine = At(4.6, 38);
    /// <summary>How far the event's clip reaches to the left of its own point.</summary>
    static readonly Vector2 eventOff = At(42, 0);
    static readonly Func<string, string, bool> ground = static (n, c) => n is null or "m_bg" && c == null;
    static readonly StringName NodeName = "MailNoteCanvas";

    readonly MailNoteWindow win;
    DrawLayer place;
    LayerTrack note;
    Part show;
    int frame = -1;

    public MailNoteCanvas(MailNoteHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        Name = NodeName;
    }

    public static void Ask(NativePictures p)
    {
        p.Tracks(Clip);
        p.Sweep(Ring);
        Rests(p, ShowButton);
        AskSlots(p);
        foreach (string box in new[] { Mail, Event }) { Under(p, box); p.Get(box); }
        p.Get(Line, 0, Scaled(MailLine, 1)); p.Get(Line, 0, Scaled(EventLine, 1));
        AskStretched(p, Blue, 150 / PlainWide); AskStretched(p, Gray, 1);
    }

    /// <summary>The balloon of the note.</summary>
    static NativePicture Under(NativePictures p, string box) => p.Part(box, "ground", ground, 0, Scaled(1, 1));

    public bool OnPhone => win.Room != null;
    protected override bool HasLight => false;

    protected override void Make()
    {
        var ring = NewLayer();
        RenderingServer.CanvasItemSetTransform(ring.Id, new Transform2D(new Vector2(RingScale, 0), new Vector2(0, RingScale), At(win.Button.X, win.Button.Y) + ringAt));
        show = NewPart(ShowButton, 0, p => DrawPicture(p.Layer, pics.Get(p.Symbol, p.Frame), At(win.Button.X, win.Button.Y)));
        pics.Sweep(Ring).Draw(NewLayer(true, ring));
        place = NewLayer();
        note = new LayerTrack(NewLayer(inside: place), pics.Tracks(Clip).Parts[0]);
        Inside = note.Layer;
        base.Make();
    }

    protected override void Fill()
    {
        base.Fill();
        Show(show, StateOf(new PlaceHit((int)MailNoteSpot.Show, 0)));
        Pose();
    }

    void Pose()
    {
        int now = (int)win.View.Frame;
        if (now != frame) note.Show(frame = now);
    }

    protected override void FillOwn(PlacedMarks own) => Pose();

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var view = win.View;
        if (!view.Shows) return;
        string box = view.OnTime ? Event : Mail;
        var (x, y, wide, high) = win.Note;
        var at = At(x, y);
        // what a movie's clip counts from
        var from = view.OnTime ? at + eventOff : at;
        if (OnPhone) DrawPicture(back, pics.Get(Box6, 0, Scaled(wide / Box6Wide, high / Box6High)), at);
        else DrawPicture(back, Under(pics, box), from);
        DrawPicture(back, pics.Get(Line, 0, Scaled(view.OnTime ? EventLine : MailLine, 1)), at + (view.OnTime ? eventLine : mailLine));
        var texts = pics.Get(box);
        if (view.OnTime)
        {
            DrawText(back, Named(texts, "eventTitle"), assets.Str("$s_systemmail_notify_onTime_Title"), from);
            DrawWrapped(back, Named(texts, "eventDesc"), assets.Str("$s_systemmail_notify_onTime_Desc"), from);
            DrawText(back, Named(texts, "m_remainTime"), view.Remain, from);
            return;
        }
        GroundSlot(at + At(14, 14), MailNoteWindow.SlotSize, view, view.Item);
        DrawText(back, Named(texts, "m_title"), view.Title, from);
        DrawWrapped(back, Named(texts, "m_desc"), view.Text, from);
    }

    protected override Face? FaceOf(in Place p) => (MailNoteSpot)p.Part switch
    {
        MailNoteSpot.Detail => Of(Blue, "$s_systemmail_notify_detail"),
        MailNoteSpot.Leave => Of(Gray, "$s_systemmail_notify_close"),
        MailNoteSpot.Join => Of(Blue, "$s_systemmail_notify_onTime_button"),
        _ => null,
    };

    Face Of(string symbol, string label) => new(symbol, label) { Wide = PlainWide, High = MailNoteWindow.Plain, Lower = (float)(win.Taller / 2) };
}
