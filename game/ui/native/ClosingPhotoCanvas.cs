using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The dungeon closing photo, drawn from <see cref="ClosingPhotoBoard"/>: the ground that darkens the whole stage and the members'
/// cards, which appear by the movie's own timeline. A phone has the same photo with larger letters and buttons
/// (<see cref="ClosingPhotoLayout"/>).</summary>
public sealed partial class ClosingPhotoCanvas : PlacedCanvas
{
    public const string Movie = "uidungeonclosingphotodialog";
    const string Window = "UIDungeonClosingPhotoDialog", Avatar = Window + "_avatar", Card = Window + "_fla.characterview_5", RankIcon = Window + "_fla.RankIcon_11",
        JobIcon = "export_job_icon_main", AskButton = "export_btn_type_b_168_54", Light = Card + "/*", Info = "m_charInfo", InfoSymbol = Card + "/" + Info,
        Job = "m_jobMovie", NameField = "m_charName", Record = "m_etcInfo", Rank = "m_rank", Ground = "m_bg", CardInfo = "m_characterInfo", Flash = "m_eff", FlashOver = "m_effAdd",
        AskText = "$s_buddy_addbuddy";
    const int GroundDepth = 1;
    /// <summary>The first frame a movie shows is the one its load has gone on to.</summary>
    const int FirstFrame = 1;
    /// <summary>The ground reaches this far over each edge of the stage.</summary>
    const float Reach = 1;
    static readonly Vector2 LightAt = new(8, 8);
    /// <summary>The size a member's picture is asked in (m_mouseArea).</summary>
    public const int AvatarWidth = 407, AvatarHeight = 596;

    /// <summary>The width of the picture to ask for: a character drawn smaller has more room at its sides, which a long weapon takes. Never wider
    /// than high, where the camera would see less of the height.</summary>
    public static int PictureWidth(ClosingPhotoLayout lay) => Math.Min(AvatarHeight, (int)Math.Round(AvatarWidth / lay.FigureScale));

    static Rect2 FigureRect(ClosingPhotoLayout lay)
    {
        double s = lay.FigureScale, w = PictureWidth(lay) * s;
        return new((float)((AvatarWidth - w) / 2), (float)(ClosingPhotoLayout.HeadY * (1 - s)), (float)w, (float)(AvatarHeight * s));
    }
    static readonly StringName NodeName = "ClosingPhoto";
    static readonly Color White = Colors.White;

    sealed class CardView
    {
        public DrawLayer Place, Under, Figure, Words, Letter;
        public Part Ask;
        public LayerTrack Info, Flash, FlashOver;
        public Texture2D Picture;
        public string AskState;
        public (Vector2 At, float Scale) Stands;

        public void Show(int frame) { Info.Show(frame); Flash.Show(frame); FlashOver.Show(frame); }
    }

    readonly ClosingPhotoBoard win;
    readonly Func<int, Texture2D> avatar;
    readonly List<CardView> cards = new();
    readonly double fps;
    DrawLayer ground, all;
    LayerTrack dark;
    (double, double) stage;
    PictureText name, record, ask;
    double clock;
    int frame = FirstFrame, last, darkest;

    /// <param name="avatar">The picture of the member at this place of the list, null for none.</param>
    public ClosingPhotoCanvas(ClosingPhotoHost host, Func<int, Texture2D> avatar, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        this.avatar = avatar;
        fps = pics.Rate;
        Name = NodeName;
    }

    public static void Ask(NativePictures p)
    {
        p.Tracks(Window); p.Tracks(Avatar);
        GroundOf(p); CardOf(p); HeadOf(p); RecordOf(p);
        p.Get(FlashSymbol); p.Get(FlashOverSymbol);
        p.Sweep(Light);
        RankOf(p, 0);
        foreach (int f in p.Timeline(RankIcon).Labels.Values) RankOf(p, f);
        JobOf(p, 0);
        foreach (int f in p.Timeline(JobIcon).Labels.Values) JobOf(p, f);
        Rests(p, AskButton, f => p.Get(AskButton, f));
    }

    const string FlashSymbol = Avatar + "/" + Flash, FlashOverSymbol = Avatar + "/" + FlashOver;
    static readonly Func<string, string, bool> unnamed = static (n, _) => string.IsNullOrEmpty(n);
    static NativePicture GroundOf(NativePictures p) => p.Get(Window + "/" + Ground);
    static NativePicture CardOf(NativePictures p) => p.Part(Card, "card", unnamed, 0, Transform2D.Identity, from: GroundDepth, to: GroundDepth);
    static NativePicture HeadOf(NativePictures p) => p.Part(Card, "head", static (n, _) => n != Job, 0, Transform2D.Identity, within: Info);
    static NativePicture RecordOf(NativePictures p) => p.Part(Card, "record", static (n, _) => n == Record, 0, Transform2D.Identity);
    static NativePicture RankOf(NativePictures p, int frame) => ChildAt(p, Card, Rank, frame);
    static NativePicture JobOf(NativePictures p, int frame) =>
        p.Get(JobIcon, frame, (p.TransformOf(Card, Info) ?? Transform2D.Identity) * (p.TransformOf(InfoSymbol, Job) ?? Transform2D.Identity));

    protected override bool HasLight => false;

    protected override void Make()
    {
        // the ground's own place in the photo is that of a stage of the photo's size
        ground = NewLayer();
        var tracks = pics.Tracks(Window).Parts;
        dark = new LayerTrack(NewLayer(ground), tracks.Find(static c => c.Name == Ground));
        DrawPicture(dark.Layer, GroundOf(pics), Vector2.Zero);
        all = NewLayer();
        name = Named(HeadOf(pics), NameField);
        record = Named(RecordOf(pics), Record);
        ask = Named(pics.Get(AskButton), TextField);
        darkest = pics.Timeline(Window).Frames - 1;
        last = Math.Max(darkest, (pics.Timeline(Avatar).Labels.TryGetValue("popdown", out int closing) ? closing : 0) - 1);
        base.Make();
        ShowFrame();
    }

    protected override bool Moves => base.Moves || frame < last;

    protected override void Move(double delta)
    {
        base.Move(delta);
        if (frame >= last) return;
        clock += delta * fps;
        int to = Math.Min(last, FirstFrame + (int)clock);
        if (to == frame) return;
        frame = to;
        ShowFrame();
    }

    void ShowFrame()
    {
        dark.Show(Math.Min(frame, darkest));      // the cards go on for longer
        foreach (var c in cards) c.Show(frame);
    }

    protected override void Fill()
    {
        base.Fill();        // draws the cards when what they show changed
        for (int i = 0; i < cards.Count; i++)
        {
            var c = cards[i];
            string state = i < win.View.Cards.Length && win.View.Cards[i].CanAsk ? StateOf(new PlaceHit((int)ClosingPhotoSpot.AddFriend, i)) : null;
            if (state == c.AskState) continue;
            c.AskState = state;
            if (state == null) Hide(c.Ask); else Show(c.Ask, state);
        }
    }

    protected override Face? FaceOf(in Place p) => null;    // it appears with its card, see Fill

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        if (stage != win.View.Stage)
        {
            stage = win.View.Stage;
            var (w, h) = ((float)stage.Item1, (float)stage.Item2);
            RenderingServer.CanvasItemSetTransform(ground.Id, new Transform2D(new Vector2((w + 2 * Reach) / (float)win.Width, 0), new Vector2(0, (h + 2 * Reach) / (float)win.Height),
                At((win.Width - w) / 2 - Reach, (win.Height - h) / 2 - Reach)));
        }
        var shown = win.View.Cards;
        while (cards.Count < shown.Length) cards.Add(NewCard(cards.Count));
        for (int i = 0; i < cards.Count; i++)
        {
            RenderingServer.CanvasItemSetVisible(cards[i].Place.Id, i < shown.Length);
            if (i < shown.Length) DrawCard(cards[i], i, shown[i]);
        }
    }

    CardView NewCard(int index)
    {
        var c = new CardView { Place = NewLayer(all) };
        var tracks = pics.Tracks(Avatar).Parts;
        var info = NewLayer(c.Place);
        c.Info = new LayerTrack(info, tracks.Find(static t => t.Name == CardInfo));
        c.Under = NewLayer(info); c.Figure = NewLayer(info); c.Words = NewLayer(info);
        DrawPicture(c.Under, CardOf(pics), Vector2.Zero);
        var light = pics.Sweep(Light);      // a tint and the shine over it
        light.Draw(NewLayer(info), LightAt, add: false);
        light.Draw(NewLayer(info, additive: true), LightAt, add: true);
        c.Ask = NewPart(AskButton, index, DrawAsk, NewLayer(info));
        c.Letter = NewLayer(info);
        c.Flash = new LayerTrack(NewLayer(c.Place, additive: true), tracks.Find(static t => t.Name == Flash));
        DrawPicture(c.Flash.Layer, pics.Get(FlashSymbol), Vector2.Zero);
        c.FlashOver = new LayerTrack(NewLayer(c.Place, additive: true), tracks.Find(static t => t.Name == FlashOver));
        DrawPicture(c.FlashOver.Layer, pics.Get(FlashOverSymbol), Vector2.Zero);
        c.Show(frame);
        return c;
    }

    void DrawCard(CardView c, int index, in ClosingPhotoCard card)
    {
        var lay = win.Layout;
        var (x, y) = lay.CardAt(index);
        var stands = (At(x, y), (float)lay.Scale);
        if (c.Stands != stands)
        {
            c.Stands = stands;
            c.Picture = null;       // another number of cards has figures of another size
            RenderingServer.CanvasItemSetTransform(c.Place.Id, new Transform2D(new Vector2((float)lay.Scale, 0), new Vector2(0, (float)lay.Scale), At(x, y)));
            RenderingServer.CanvasItemSetTransform(c.Ask.Layer.Id, new Transform2D(new Vector2((float)lay.AskScale, 0), new Vector2(0, (float)lay.AskScale),
                At(lay.Ask.X + (lay.Ask.Width - ClosingPhotoLayout.AskWidth * lay.AskScale) / 2, lay.Ask.Y + (lay.Ask.Height - ClosingPhotoLayout.AskHeight * lay.AskScale) / 2)));
        }
        var picture = card.Avatar ? c.Picture ?? avatar(index) : null;
        if (picture != c.Picture)
        {
            c.Picture = picture;
            c.Figure.Clear();
            if (picture != null)
            {
                c.Figure.Pages.Add(picture);
                RenderingServer.CanvasItemAddTextureRect(c.Figure.Id, FigureRect(lay), picture.GetRid(), false, White);
            }
        }
        c.Words.Clear();
        DrawPicture(c.Words, HeadOf(pics), Vector2.Zero);
        if (!string.IsNullOrEmpty(card.Name))
        {
            DrawText(c.Words, Larger(name, lay.NameScale), card.Name, Vector2.Zero);
            // a job the movie has no label for leaves it on its first frame
            int job = pics.Timeline(JobIcon).Labels.GetValueOrDefault("_" + card.Job.ToString(CultureInfo.InvariantCulture), 0);
            DrawPicture(c.Words, JobOf(pics, job), Vector2.Zero);
        }
        if (!string.IsNullOrEmpty(card.Text))
        {
            var (rx, ry, rw, rh) = lay.Record;
            var line = Larger(record, lay.RecordScale) with { Rect = Box(rx, ry, rw, rh) };
            if (lay.RecordScale > 1) DrawLaid(c.Words, line, LayOut(line, Escape(card.Text), (float)rw), Vector2.Zero, shrink: true);
            else DrawText(c.Words, line, card.Text, Vector2.Zero);
        }
        c.Letter.Clear();
        if (card.Rank >= 0)     // as with the job: without a label it is the first one, the F
            DrawPicture(c.Letter, RankOf(pics, pics.Timeline(RankIcon).Labels.GetValueOrDefault(DungeonRewardDialogController.RankName(card.Rank), 0)), Vector2.Zero);
        c.AskState = null;       // drawn again with its text
    }

    void DrawAsk(Part p)
    {
        DrawPicture(p.Layer, pics.Get(p.Symbol, p.Frame), Vector2.Zero);
        DrawText(p.Layer, ask, assets.Str(AskText), Vector2.Zero);
    }

    static PictureText Larger(PictureText t, double by) => by == 1 ? t : t with { Style = t.Style.Sized(t.Style.Grown * (float)by) };
    static string Escape(string s) => s.Replace("&", "&amp;").Replace("<", "&lt;");
}
