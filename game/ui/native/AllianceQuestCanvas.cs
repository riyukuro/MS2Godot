using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The quests of an alliance drawn natively: the picture of <see cref="AllianceQuestWindow"/>.</summary>
public sealed partial class AllianceQuestCanvas : PlacedCanvas
{
    public const string Movie = "uialliancequestdialog";
    const string Dialog = "UIAllinanceQuestDialog", Row = "UIAllinanceQuestDialog_renderer", Gauge = "UIAllinanceQuestDialog_statusBar", Points = "UIAllinanceQuestDialog_famePoint",
        ShopButton = "UIAllianceQuestDialog_shop", Coupon = "UIAllianceQuestDialog_coupon_btn", Flag = "UIAllianceQuestDialog_fla.AllianceIconFlag_5",
        Grade = "UIAllianceQuestDialog_fla.QuestGrade_26", Balloon = "UIAllianceQuestDialog_fla.NPCSpeechBubble_20",
        AllButton = "export_btn_type_c_186", RowButton = "export_btn_type_b_148", Exit = "export_btn_close_40x40", Exp = "quest_exp_icon";
    const string Alliance = "m_alliance", Fame = "m_fameText", Filled = "m_status", Group = "m_group", Text = "m_desc", Reward = "m_exp", Cover = "m_complete", Speaker = "npcName", Speech = "npcScript";
    /// <summary>The light of the head lies over the ground up to here; the bar's groove is the one unnamed piece above it.</summary>
    const int GroundTo = 4, GrooveDepth = 20, LightDepth = 6;
    static readonly string Light = Dialog + "/" + NativeArt.Standing + LightDepth + ",0";
    static readonly StringName NodeName = "AllianceQuestCanvas";
    static readonly Func<string, string, bool> unnamed = static (n, _) => n == null;
    /// <summary>The screen behind is dark, and on top and at the bottom of the movie's stage still darker: wider than any screen.</summary>
    const float Everywhere = 16000;
    static readonly Color dim = new(0, 0, 0, .7f);
    static readonly Transform2D Upper = Scaled(Everywhere, -1), Lower = Scaled(Everywhere, 1);
    const string UpperBand = Dialog + "/m_upperMask", LowerBand = Dialog + "/m_lowerMask";
    static readonly Vector2 origin = At(-AllianceQuestWindow.OffX, -AllianceQuestWindow.OffY);

    readonly AllianceQuestWindow win;
    readonly AllianceQuestView view;
    DrawLayer ground, head, officer, speech;
    NoticeFilm balloon;

    public AllianceQuestCanvas(AllianceQuestWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        view = win.View;
        Name = NodeName;
    }

    static NativePicture Ground(NativePictures p) => p.Part(Dialog, "ground", unnamed, 0, Transform2D.Identity, to: GroundTo);
    static NativePicture Groove(NativePictures p) => p.Part(Dialog, "groove", unnamed, 0, Transform2D.Identity, null, GrooveDepth, GrooveDepth);
    static NativePicture Mark(NativePictures p) => p.Part(Row, "mark", unnamed, 0, Transform2D.Identity);
    static NativePicture Dark(NativePictures p) => p.Part(Row, "dark", static (n, _) => n == Cover, 0, Transform2D.Identity);

    public static void Ask(NativePictures p)
    {
        AskCommon(p, WoodBar, AllianceQuestWindow.BarWide, AllianceQuestWindow.BarTrack);
        AskSlots(p);
        AskSlotLight(p, AllianceQuestWindow.ItemSize);
        Ground(p); Groove(p); Mark(p); Dark(p);
        NoticeFilm.Ask(p, Balloon);
        p.Get(UpperBand, 0, Upper); p.Get(LowerBand, 0, Lower);
        p.Sweep(Light, added: true, stencils: true);
        foreach (string s in new[] { Alliance, Fame }) Only(p, Dialog, s);
        foreach (string s in new[] { Group, Text, Reward }) Only(p, Row, s);
        foreach (string s in new[] { Flag, Grade }) foreach (int frame in p.Timeline(s).Labels.Values) p.Get(s, frame);
        foreach (string s in new[] { "m_bg", Filled }) Only(p, Gauge, s);
        p.Get(Points); p.Get(Exp, 0, ExpSize);
        foreach (string s in new[] { ShopButton, Coupon, AllButton, RowButton, Exit }) Rests(p, s);
    }
    static readonly Transform2D ExpSize = Scaled(0.75, 0.75);

    protected override bool HasLight => false;

    protected override void Make()
    {
        base.Make();
        var all = NewLayer(inside: Back);
        RenderingServer.CanvasItemAddRect(all.Id, new Rect2(-Everywhere / 2, -Everywhere / 2, Everywhere, Everywhere), dim);
        ground = NewLayer(inside: Back);
        // nothing in the light changes: the renderer plays it
        var light = NewLayer(inside: Back);
        RenderingServer.CanvasItemSetTransform(light.Id, new Transform2D(0, origin));
        pics.Sweep(Light, added: true, stencils: true).Run(this, light);
        head = NewLayer(inside: Back);
        officer = NewLayer(inside: Back);
        speech = NewLayer(inside: Back);
        RenderingServer.CanvasItemSetTransform(speech.Id, new Transform2D(0, At(AllianceQuestWindow.OfficerX + 24, AllianceQuestWindow.OfficerY - 153)));
        balloon = new NoticeFilm(this, pics, speech, Balloon);
        Speak();
    }

    void Speak()
    {
        bool speaks = view.Says.Length + view.Name.Length > 0;
        RenderingServer.CanvasItemSetVisible(speech.Id, speaks);
        if (speaks) balloon.Show(win.SaidFrame);
    }

    protected override void FillOwn(PlacedMarks own) => Speak();

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        ground.Clear();
        DrawPicture(ground, Ground(pics), origin);
        head.Clear();
        DrawText(head, Named(Only(pics, Dialog, Alliance), Alliance), view.Title, origin, middle: true);
        DrawPicture(head, Groove(pics), origin);
        int flag = pics.FrameOf(Flag, view.Symbol);
        if (view.Symbol.Length > 0)
            foreach (string s in new[] { "m_flag1", "m_flag2" }) DrawPicture(head, pics.Get(Flag, flag), origin + (pics.PlaceOf(Dialog, s) ?? default));
        var fame = Named(Only(pics, Dialog, Fame), Fame);
        DrawRich(head, fame, view.Fame, origin, shrinks: true);
        var gauge = origin + (pics.PlaceOf(Dialog, "m_fameGauge") ?? At(1154, 299));
        DrawPicture(head, Only(pics, Gauge, "m_bg"), gauge);
        var filled = Only(pics, Gauge, Filled);
        var full = filled.Bounds;
        if (view.Share > 0) filled.Draw(head.Cut(new Rect2(gauge + full.Position, new Vector2(full.Size.X * (float)view.Share, full.Size.Y))), gauge, Colors.White, false);
        DrawText(front, Named(pics.Get(Points), TextField), view.Points, gauge + (pics.PlaceOf(Gauge, "m_statusValue") ?? At(0, 4)), middle: true);
        if (view.Lacks.Length > 0)
        {
            var at = At(AllianceQuestWindow.ListX, AllianceQuestWindow.ListY);
            DrawPicture(front, Dark(pics), at);
            DrawText(front, Named(Dark(pics), TextField), view.Lacks, at, middle: true);
        }

        DrawPicture(front, pics.Get(UpperBand, 0, Upper), At(-Everywhere / 2, -view.Beyond));
        DrawPicture(front, pics.Get(LowerBand, 0, Lower), At(-Everywhere / 2, AllianceQuestWindow.H + view.Beyond));
        DrawIcon(officer, new Rect2(At(AllianceQuestWindow.OfficerX, AllianceQuestWindow.OfficerY), OwnSize), view.Picture, ends: view.Beyond > 0 ? 130 : 0);     // the edge no longer hides where it is cut
        balloon.Renew();
        balloon.Text(Speaker)?.Say(view.Name);
        balloon.Text(Speech)?.Say(view.Says);
        balloon.Write(write ??= WriteSpeech);
        Speak();
    }

    Action<NoticeFilm.Words, Color?> write;
    void WriteSpeech(NoticeFilm.Words w, Color? color)
    {
        if (w.Name == Speaker) DrawTextWithin(w.Layer, w.Field, w.Text, w.At, w.Field.Rect.Size.X - 4);
        else DrawRich(w.Layer, w.Field, w.Text, w.At, shrinks: true);
    }

    /// <summary>Beside the ticket on its button. The movie widens the button for a long caption, over what the quest gives; here it takes two lines.</summary>
    static readonly Rect2 CouponLines = new(39, 1, 102, 31);

    protected override Face? FaceOf(in Place p) => (AllianceSpot)p.Part switch
    {
        AllianceSpot.Close => new(Exit),
        AllianceSpot.Accept => new(RowButton, view.Rows[p.Index].Button),
        AllianceSpot.Ticket => new(Coupon, view.Rows[p.Index].Ticket) { Broken = CouponLines, Least = .8f },
        AllianceSpot.TakeAll => new(AllButton, AllianceQuestView.TakeAllLabel),
        AllianceSpot.EndAll => new(AllButton, AllianceQuestView.EndAllLabel),
        AllianceSpot.Shop => new(ShopButton, AllianceQuestView.ShopLabel),
        AllianceSpot.Item => SlotFace(p),
        _ => null,
    };

    /// <summary>The field of a row's words, as wide and as high as the row leaves them room.</summary>
    internal PictureText WordsOf(AllianceRow r)
    {
        var words = Named(Only(pics, Row, Text), Text);
        var (y, high) = AllianceQuestWindow.TextRoom(words.Rect.Position.Y, words.Rect.Size.Y);
        return words with { Rect = new Rect2(words.Rect.Position.X, (float)y, (float)AllianceQuestWindow.TextWide(r), (float)high) };
    }

    protected override void DrawRow(int list, int index, RowView v)
    {
        if (view.Lacks.Length > 0) return;
        var r = view.Rows[index];
        DrawPicture(v.Under, pics.Get(Grade, pics.FrameOf(Grade, r.Grade)), Vector2.Zero);
        DrawPicture(v.Under, Mark(pics), Vector2.Zero);
        var name = Named(Only(pics, Row, Group), Group);
        DrawTextWithin(v.Under, name, r.Name, Vector2.Zero, name.Rect.Size.X - 4, middle: true);
        DrawRich(v.Under, WordsOf(r), Plain(r.Text), Vector2.Zero, middle: true, shrinks: true, freely: true);      // the movie cuts what has no room
        DrawRich(v.Under, Named(Only(pics, Row, Reward), Reward), r.Reward, Vector2.Zero);
        for (int k = 0; k < r.Items.Count; k++) RowSlot(v, At(AllianceQuestWindow.ItemAt(r, k), AllianceQuestWindow.ItemY), AllianceQuestWindow.ItemSize, view, r.Items[k]);
        if (r.HasExp) DrawPicture(v.Under, pics.Get(Exp, 0, ExpSize), At(AllianceQuestWindow.ItemAt(r, -1), AllianceQuestWindow.ItemY));
        if (!r.Covered) return;
        var shut = pics.Get(RowButton, pics.State(RowButton, "disabled").End);
        var at = At(AllianceQuestWindow.AcceptAt(r), AllianceQuestWindow.ButtonY);
        DrawPicture(v.Under, shut, at);
        var label = Named(shut, TextField);
        DrawTextWithin(v.Under, label, r.Button, at, label.Rect.Size.X - 4, middle: LargeText);
        DrawPicture(v.Over, Dark(pics), Vector2.Zero);
        DrawText(v.Over, Named(Dark(pics), TextField), r.Cover, Vector2.Zero);
    }
}
