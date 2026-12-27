using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The results at the end of a dungeon, a round or a minigame (uidungeonrewarddialog): the player's card, what was earned with
/// the items in a list, and beside them the rank with its objectives. The movie's own timelines say how its parts come and go; at rest
/// nothing runs here but the light the renderer plays by itself.</summary>
public sealed partial class DungeonResultCanvas : PlacedCanvas
{
    public const string Movie = "uidungeonrewarddialog";
    const string Window = "UIDungeonRewardDialog", Fla = Window + "_fla.", Avatar = Window + "_avatar", Info = "m_charInfo", Job = "m_jobMovie", Card = Avatar + "/m_characterInfo",
        CardLight = Card + "/*", RankColumn = Fla + "RankAni_5", RankInfo = RankColumn + "/m_rankInfo", Gauge = RankInfo + "/m_rankGauge", GaugeEnd = Gauge + "/m_eff", GaugeLight = Gauge + "/*",
        GaugeFill = Fla + "commongage_a_10", RankMovie = Fla + "RankEffNewrecord_17", RankIcon = Fla + "RankIcon_19", RewardColumn = Fla + "rewardAni_27", Category = Fla + "rewardcategory_28",
        ClearStage = Category + "/m_clearStage", ItemList = Fla + "mainreward_itemlist_31", SparkMovie = Fla + "bonus_effect_35", Mission = Window + "_MissionLabel",
        Button = "export_btn_type_b_168_54", InfoMark = "export_btn_info", ScrollBar = "export_scroll_dark", JobIcon = "export_job_icon_main",
        NewRecord = "newrecord_02", SaEffect = "export_effect_particle2", SEffect = "UiFireWorks_B", SparkBurst = "export_effect_particle1";
    static readonly string[] rounds = ["dungeon_reward_numLeft", "dungeon_reward_numCenter", "dungeon_reward_numRight"], roundLooks = ["deselect", "select", "disable"];
    /// <summary>The ground behind the round boxes and the digits in them, which the client takes from the massive event's movie.</summary>
    const string RoundGround = "dungeon_reward_bg", Digits = "uimassiveevent:massive_common_fontimage";
    const string LeaveWord = "$s_dungeonReward_party_leave", Dark = Window + "/m_bg", Title = Window + "/m_title", Flash = Avatar + "/m_eff", Strip = Window + "/@3,44", Header = Window + "/@5,44";
    public const int AvatarWidth = 407, AvatarHeight = 596;
    /// <summary>Where the movie's timelines rest and where their closing begins and ends.</summary>
    const int Opened = 50, Closes = 51, Closed = 70, ColumnOpened = 35, ColumnCloses = 36, ColumnClosed = 50, CardOpened = 51, CardCloses = 52, CardClosed = 82, ButtonsRest = 44, RankEnds = 129;
    const int FirstFrame = 1, StripDepth = 3, HeaderDepth = 5;
    /// <summary>The stage's rim the dark ground reaches over, against a seam.</summary>
    const float Reach = 1, ButtonRim = 8, LabelSize = 20;
    const double GaugeLeft = 5, GaugeTall = 34;

    static readonly StringName NodeName = "DungeonResult";
    static readonly Func<string, string, bool> unnamed = static (n, _) => string.IsNullOrEmpty(n);
    static readonly Vector2 lightAt = new(8, 8), badgeAt = new(6, 53), fillAt = new(6, 6);

    readonly DungeonResultBoard win;
    readonly Func<Texture2D> avatar;
    readonly double fps;

    DrawLayer ground, bands, stripAt, headerAt, rankAt, rewardAt, avatarAt, listsIn, buttonsIn;
    LayerTrack dark, strip, header, title, buttons, reward, rank, card, flash, flashOver;
    DrawLayer page, rankWords, rankOver, gauge, gaugeFill, gaugeEnd, badge, under, figure, words;
    Clip badgeGround, badgeLight, letter, letterLight, record;
    readonly List<Clip> effects = new();
    readonly Sparkle[] sparkles = new Sparkle[2];
    Texture2D picture;
    (double, double) stage;
    double clock, sparkClock;
    int frame = FirstFrame, sparks, sparkFrame = -1, letterShown = -1;

    /// <summary>A part of a clip that plays once: where it stands in each frame, and the clip it is itself, if it is one.</summary>
    sealed class Clip
    {
        public LayerTrack Track;
        public TalkClip Own;
        public int From, Least;     // the frame it comes in on, the rank it takes

        public void Show(NativePictures pics, int frame)
        {
            Track.Show(frame);
            Own?.Play(pics, frame < 0 ? -1 : TalkClip.Age(frame, From));
        }
    }

    /// <summary>The sparks over a number the bonus was added to.</summary>
    sealed class Sparkle
    {
        public readonly List<Clip> Parts = new();
        public int Frames;
    }

    public DungeonResultCanvas(DungeonResultHost host, Func<Texture2D> avatar, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        this.avatar = avatar;
        fps = pics.Rate;
        sparks = win.View.Sparks;
        Name = NodeName;
    }

    public static void Ask(NativePictures p)
    {
        foreach (string s in new[] { Window, Avatar, RankColumn, RewardColumn, RankMovie, SparkMovie }) p.Tracks(s);
        p.Get(Dark); BandOf(p, p.Tracks(Window), StripDepth); BandOf(p, p.Tracks(Window), HeaderDepth); p.Get(Title); p.Get(Flash);
        CardOf(p); HeadOf(p);
        p.Sweep(CardLight); p.Sweep(GaugeLight); p.Sweep(GaugeEnd);
        JobOf(p, 0);
        foreach (int f in p.Timeline(JobIcon).Labels.Values) JobOf(p, f);
        foreach (string s in pageParts) ChildAt(p, Category, s, 0);
        HeadingOf(p); BonusOf(p); StageOf(p);
        foreach (string s in rounds) foreach (string look in roundLooks) p.Get(s, p.FrameOf(s, look));
        for (int d = 0; d < 10; d++) p.Get(Digits, d);
        RankGroundOf(p); GaugeFrameOf(p); p.Get(GaugeFill); p.Get(Mission); if (p.Has(NewRecord)) p.Get(NewRecord); p.MaskOf(RankMovie); p.Get(RankMovie + "/*");
        foreach (int f in p.Timeline(RankIcon).Labels.Values) p.Get(RankIcon, f);
        foreach (string s in new[] { SaEffect, SEffect, SparkBurst }) for (int f = p.Timeline(s).Frames - 1; f >= 0; f--) p.Get(s, f);
        Rests(p, Button, f => p.Get(Button, f));
        Rests(p, InfoMark, f => p.Get(InfoMark, f));
        AskSlots(p);
        AskCommon(p, ScrollBar, 25, 83.5);
    }

    static readonly string[] pageParts = ["m_mesoMovie", "m_expMovie", "m_timeMovie", "m_rewardGuild"];
    static NativePicture CardOf(NativePictures p) => p.Part(Card, "card", unnamed, 0, Transform2D.Identity, from: 1, to: 1);
    static NativePicture HeadOf(NativePictures p) => p.Part(Card, "head", static (n, _) => n != Job, 0, Transform2D.Identity, within: Info);
    static NativePicture JobOf(NativePictures p, int frame) =>
        p.Get(JobIcon, frame, (p.TransformOf(Card, Info) ?? Transform2D.Identity) * (p.TransformOf(Card + "/" + Info, Job) ?? Transform2D.Identity));
    static NativePicture HeadingOf(NativePictures p) => p.Part(ItemList, "heading", static (n, _) => n == "m_name", 0, p.TransformOf(Category, "itemListMovie") ?? Transform2D.Identity);
    static NativePicture BonusOf(NativePictures p) => p.Part(Category, "bonus", static (n, _) => n == "m_bonusText", 0, Transform2D.Identity);
    static Transform2D StageAt(NativePictures p) => p.TransformAt(Category, "m_clearStage", p.FrameOf(Category, "_minigame_stage")) ?? Transform2D.Identity;
    static NativePicture StageOf(NativePictures p) => p.Part(ClearStage, "stage", static (n, _) => n != "m_round", 0, StageAt(p));
    static NativePicture RankGroundOf(NativePictures p) => p.Part(RankInfo, "ground", static (n, _) => n is not ("m_rankGauge" or "m_rankMovie"), 0, Transform2D.Identity);
    static NativePicture GaugeFrameOf(NativePictures p) => p.Part(Gauge, "frame", unnamed, 0, Transform2D.Identity, from: 1, to: 1);

    protected override bool HasLight => false;
    protected override DrawLayer ListsIn => listsIn;
    protected override DrawLayer ButtonsIn => buttonsIn;
    protected override string BarOf(int list) => ScrollBar;

    static Transform2D Placed(double x, double y, double scale = 1) => new(new Vector2((float)scale, 0), new Vector2(0, (float)scale), At(x, y));
    static LayerTrack Named(DrawLayer layer, NativeSweep tracks, string name) => new(layer, tracks.Parts.Find(t => t.Name == name));
    static LayerTrack AtDepth(DrawLayer layer, NativeSweep tracks, int depth) => new(layer, tracks.Parts.Find(t => t.Depth == depth));

    protected override void Make()
    {
        var main = pics.Tracks(Window);
        ground = NewLayer();
        dark = Named(NewLayer(ground), main, "m_bg");
        DrawPicture(dark.Layer, pics.Get(Dark), Vector2.Zero);
        bands = NewLayer();
        strip = Band(main, StripDepth, stripAt = NewLayer(bands));
        header = Band(main, HeaderDepth, headerAt = NewLayer(bands));
        MakeRank(rankAt = NewLayer());
        rewardAt = NewLayer();
        reward = Named(NewLayer(rewardAt), pics.Tracks(RewardColumn), "m_rewardInfo");
        page = NewLayer(reward.Layer);
        listsIn = NewLayer(reward.Layer);
        MakeCard(avatarAt = NewLayer());
        var over = NewLayer();
        RenderingServer.CanvasItemSetTransform(over.Id, Placed(-DungeonResultLayout.MovieX, 0));
        title = Named(NewLayer(over), main, "m_title");
        buttons = Named(NewLayer(over), main, "m_buttonArea");
        buttonsIn = NewLayer(buttons.Layer);
        // the base draws the lists and the buttons where they stand in the window; what they hang on moves them only on their way in and out
        RenderingServer.CanvasItemSetTransform(buttonsIn.Id, (Placed(-DungeonResultLayout.MovieX, 0) * main.Parts.Find(static t => t.Name == "m_buttonArea").Frames[ButtonsRest].Xf).AffineInverse());
        base.Make();
        ShowFrame();
    }

    /// <summary>A band as large as it rests, made through its own grid (its edges stay thin lines), and that size.</summary>
    static (NativePicture Picture, Vector2 By) BandOf(NativePictures p, NativeSweep main, int depth)
    {
        string symbol = depth == StripDepth ? Strip : Header;
        var rest = main.Parts.Find(t => t.Depth == depth).Frames[ButtonsRest].Xf.Scale;
        var size = (p.BoundsOf(symbol) ?? new Rect2(0, 0, 1, 1)).Size * rest;
        return (p.Stretch(symbol, size.X, size.Y), rest);
    }

    LayerTrack Band(NativeSweep main, int depth, DrawLayer inside)
    {
        var part = main.Parts.Find(t => t.Depth == depth);
        var track = new LayerTrack(NewLayer(inside), part);
        var (picture, rest) = BandOf(pics, main, depth);
        var own = NewLayer(track.Layer);
        RenderingServer.CanvasItemSetTransform(own.Id, new Transform2D(new Vector2(1 / rest.X, 0), new Vector2(0, 1 / rest.Y), Vector2.Zero));
        DrawPicture(own, picture, Vector2.Zero);
        return track;
    }

    void MakeCard(DrawLayer at)
    {
        var tracks = pics.Tracks(Avatar);
        var info = NewLayer(at);
        card = Named(info, tracks, "m_characterInfo");
        under = NewLayer(info); figure = NewLayer(info); words = NewLayer(info);
        DrawPicture(under, CardOf(pics), Vector2.Zero);
        var light = pics.Sweep(CardLight);
        light.Draw(NewLayer(info), lightAt, add: false);
        light.Draw(NewLayer(info, additive: true), lightAt, add: true);
        flash = Named(NewLayer(at, additive: true), tracks, "m_eff");
        DrawPicture(flash.Layer, pics.Get(Flash), Vector2.Zero);
        flashOver = AtDepth(NewLayer(at, additive: true), tracks, 15);
        DrawPicture(flashOver.Layer, tracks.Parts.Find(static t => t.Depth == 15).Pictures[0], Vector2.Zero);
    }

    void MakeRank(DrawLayer at)
    {
        var info = NewLayer(at);
        rank = Named(info, pics.Tracks(RankColumn), "m_rankInfo");
        rankWords = NewLayer(info);
        gauge = NewLayer(info);
        RenderingServer.CanvasItemSetTransform(gauge.Id, pics.TransformOf(RankInfo, "m_rankGauge") ?? Transform2D.Identity);
        DrawPicture(NewLayer(gauge), GaugeFrameOf(pics), Vector2.Zero);
        gaugeFill = NewLayer(gauge);
        RenderingServer.CanvasItemSetClip(gaugeFill.Id, true);
        var bar = NewLayer(gaugeFill);
        RenderingServer.CanvasItemSetTransform(bar.Id, pics.TransformOf(Gauge, "m_statusbar") ?? Transform2D.Identity);
        DrawPicture(bar, pics.Get(GaugeFill), Vector2.Zero);
        var shine = NewLayer(gaugeFill);
        RenderingServer.CanvasItemSetTransform(shine.Id, new Transform2D(new Vector2(0.787f, 0), new Vector2(0, 1), fillAt));
        pics.Sweep(GaugeLight).Draw(NewLayer(shine), Vector2.Zero, add: false);
        pics.Sweep(GaugeLight).Draw(NewLayer(shine, additive: true), Vector2.Zero, add: true);
        gaugeEnd = NewLayer(gauge);
        pics.Sweep(GaugeEnd).Draw(NewLayer(gaugeEnd), Vector2.Zero, add: false);
        pics.Sweep(GaugeEnd).Draw(NewLayer(gaugeEnd, additive: true), Vector2.Zero, add: true);
        rankOver = NewLayer(info);
        MakeBadge(badge = NewLayer(info));
    }

    /// <summary>The badge falls into its place, then the letter with its flash; a light crosses it inside its outline.</summary>
    void MakeBadge(DrawLayer at)
    {
        RenderingServer.CanvasItemSetTransform(at.Id, Placed(badgeAt.X, badgeAt.Y));
        var tracks = pics.Tracks(RankMovie);
        badgeGround = new() { Track = AtDepth(NewLayer(at), tracks, 1) };
        DrawPicture(badgeGround.Track.Layer, tracks.Parts.Find(static t => t.Depth == 1).Pictures[0], Vector2.Zero);
        if (pics.MaskOf(RankMovie) is { Length: > 2 } line)
        {
            var hole = NewLayer(at);
            int[] corners = Geometry2D.TriangulatePolygon(line);
            var triangles = new Vector2[corners.Length];
            for (int i = 0; i < corners.Length; i++) triangles[i] = line[corners[i]];
            NativeSweep.FillStencil(hole, triangles);
            badgeLight = new() { Track = AtDepth(NewLayer(hole, additive: true), tracks, 4) };
            DrawPicture(badgeLight.Track.Layer, pics.Get(RankMovie + "/*"), Vector2.Zero);
        }
        letter = new() { Track = Named(NewLayer(at), tracks, "m_rank") };
        letterLight = new() { Track = Named(NewLayer(at, additive: true), tracks, "m_rankEffect") };
        record = new() { Track = Named(NewLayer(at), tracks, "m_effNewRecord") };
        // the shared pictures of the global client have no such words: its movie draws nothing there
        if (pics.Has(NewRecord)) DrawPicture(record.Track.Layer, pics.Get(NewRecord), Vector2.Zero);
        effects.Add(Effect(at, tracks, "m_rankSAEffect", SaEffect, 59, 3));
        effects.Add(Effect(at, tracks, "m_RankSEffect2", SEffect, 62, 4));
        effects.Add(Effect(at, tracks, "m_RankSEffect1", SEffect, 59, 4));
    }

    Clip Effect(DrawLayer at, NativeSweep tracks, string name, string symbol, int from, int least)
    {
        var layer = NewLayer(at);
        return new() { Track = Named(layer, tracks, name), Own = new TalkClip(NewLayer(layer, additive: true), symbol), From = from, Least = least };
    }

    Sparkle NewSparkle(string over)
    {
        var s = new Sparkle();
        var at = NewLayer(reward.Layer);
        RenderingServer.CanvasItemSetTransform(at.Id, (pics.TransformOf(Category, over) ?? Transform2D.Identity) * (pics.TransformOf(Category + "/" + over, over == "m_mesoMovie" ? "m_mesoEffect" : "m_expEffect") ?? Transform2D.Identity));
        var tracks = pics.Tracks(SparkMovie);
        s.Frames = tracks.Frames;
        foreach (var part in tracks.Parts)
        {
            var layer = NewLayer(at);
            var clip = new Clip { Track = new LayerTrack(layer, part) };
            if (part.Pictures is { Length: > 0 } pictures) DrawPicture(NewLayer(layer, additive: part.Add), pictures[0], Vector2.Zero);
            else (clip.Own, clip.From) = (new TalkClip(NewLayer(layer, additive: true), SparkBurst), 10);
            s.Parts.Add(clip);
        }
        return s;
    }

    int Last => win.View.Rank != null ? RankEnds : Opened;
    protected override bool Moves => base.Moves || frame < Last || win.View.Closing || sparkFrame >= 0;

    protected override void Move(double delta)
    {
        base.Move(delta);
        if (sparkFrame >= 0) MoveSparks(delta);
        if (frame < Last)
        {
            clock += delta * fps;
            int to = Math.Min(Last, FirstFrame + (int)clock);
            if (to == frame && !win.View.Closing) return;
            frame = to;
        }
        else if (!win.View.Closing) return;
        ShowFrame();
    }

    void ShowFrame()
    {
        int gone = win.View.Closing ? (int)(win.ClosingFor * fps) : -1;
        int main = Of(Opened, Closes, Closed), column = Of(ColumnOpened, ColumnCloses, ColumnClosed), its = Of(CardOpened, CardCloses, CardClosed);
        dark.Show(main); strip.Show(main); header.Show(main); title.Show(main); buttons.Show(main);
        reward.Show(column);
        card.Show(its); flash.Show(its); flashOver.Show(its);
        if (win.View.Rank is not { } r) return;
        rank.Show(column);
        badgeGround.Show(pics, frame); badgeLight?.Show(pics, frame);
        letter.Show(pics, r.Rank >= 0 ? frame : -1); letterLight.Show(pics, r.Rank >= 0 ? frame : -1);
        record.Show(pics, r.Record ? frame : -1);
        foreach (var e in effects) e.Show(pics, r.Rank >= e.Least ? frame : -1);

        int Of(int opened, int closes, int closed) => gone >= 0 ? Math.Min(closes + gone, closed) : Math.Min(frame, opened);
    }

    void MoveSparks(double delta)
    {
        sparkClock += delta * fps;
        int to = FirstFrame + (int)sparkClock;
        if (to == sparkFrame) return;
        sparkFrame = to;
        bool runs = false;
        foreach (var s in sparkles)
        {
            if (s == null) continue;
            int at = to < s.Frames ? to : -1;
            runs |= at >= 0;
            foreach (var c in s.Parts) c.Show(pics, at);
        }
        if (!runs) sparkFrame = -1;
    }

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var view = win.View;
        var lay = win.Layout;
        FitStage(view);
        if (lay.Phone) { EndBand(stripAt, StripDepth, lay.BandEnd); EndBand(headerAt, HeaderDepth, lay.LineY); }
        RenderingServer.CanvasItemSetTransform(rewardAt.Id, Placed(lay.RewardX, DungeonResultLayout.Top));
        RenderingServer.CanvasItemSetTransform(avatarAt.Id, Placed(lay.AvatarX, DungeonResultLayout.Top));
        RenderingServer.CanvasItemSetTransform(rankAt.Id, Placed(DungeonResultLayout.RankX, DungeonResultLayout.Top));
        RenderingServer.CanvasItemSetTransform(listsIn.Id, Placed(lay.RewardX + DungeonResultLayout.InfoX, DungeonResultLayout.Top + DungeonResultLayout.InfoY).AffineInverse());
        title.Layer.Clear();
        var name = pics.Get(Title);
        DrawPicture(title.Layer, name, Vector2.Zero);
        if (name.Texts.Count > 0) DrawLaid(title.Layer, name.Texts[0], LayOut(name.Texts[0], view.Title.Length > 0 ? view.Title : Words(name.Texts[0].Initial), name.Texts[0].Rect.Size.X), Vector2.Zero, shrink: true);
        DrawCard(view);
        DrawPage(view, lay);
        RenderingServer.CanvasItemSetVisible(rankAt.Id, view.Rank != null);
        if (view.Rank != null) DrawRank(view.Rank, lay);
        if (sparks != view.Sparks)
        {
            sparks = view.Sparks;
            if (view.MesoSparks) sparkles[0] ??= NewSparkle("m_mesoMovie");
            if (view.ExpSparks) sparkles[1] ??= NewSparkle("m_expMovie");
            (sparkClock, sparkFrame) = (0, 0);
            MoveSparks(0);
        }
        ShowFrame();
    }

    /// <summary>The dark ground covers the stage, and the bands reach from side to side of one wider than they are.</summary>
    void FitStage(DungeonResultView view)
    {
        if (stage == view.Stage) return;
        stage = view.Stage;
        var (w, h) = ((float)stage.Item1 + 2 * Reach, (float)stage.Item2 + 2 * Reach);
        var at = At((view.CentredSize.Width - w) / 2, (win.Height - h) / 2);
        var own = (pics.TransformAt(Window, "m_bg", 0) ?? Transform2D.Identity) * (pics.BoundsOf(Dark) ?? new Rect2(0, 0, 512, 512));
        var fit = new Vector2(w / own.Size.X, h / own.Size.Y);
        RenderingServer.CanvasItemSetTransform(ground.Id, new Transform2D(new Vector2(fit.X, 0), new Vector2(0, fit.Y), at - own.Position * fit));
        float left = Math.Min(at.X, -(float)DungeonResultLayout.MovieX), right = Math.Max(at.X + w, own.Size.X - (float)DungeonResultLayout.MovieX);
        RenderingServer.CanvasItemSetTransform(bands.Id, new Transform2D(new Vector2((right - left) / own.Size.X, 0), new Vector2(0, 1), new Vector2(left, 0)));
    }

    /// <summary>A band keeps its top and ends at <paramref name="end"/>: a phone's larger buttons stand inside the lower one.</summary>
    void EndBand(DrawLayer l, int depth, double end)
    {
        string symbol = depth == StripDepth ? Strip : Header;
        var rest = pics.Tracks(Window).Parts.Find(t => t.Depth == depth).Frames[ButtonsRest].Xf * (pics.BoundsOf(symbol) ?? new Rect2(0, 0, 1, 1));
        float by = ((float)end - rest.Position.Y) / rest.Size.Y;
        RenderingServer.CanvasItemSetTransform(l.Id, new Transform2D(new Vector2(1, 0), new Vector2(0, by), new Vector2(0, rest.Position.Y * (1 - by))));
    }

    void DrawCard(DungeonResultView view)
    {
        var shown = view.Avatar ? picture ?? avatar() : null;
        if (shown != picture)
        {
            picture = shown;
            figure.Clear();
            if (shown != null)
            {
                figure.Pages.Add(shown);
                RenderingServer.CanvasItemAddTextureRect(figure.Id, new Rect2(0, 0, AvatarWidth, AvatarHeight), shown.GetRid(), false, Colors.White);
            }
        }
        words.Clear();
        var head = HeadOf(pics);
        DrawPicture(words, head, Vector2.Zero);
        if (string.IsNullOrEmpty(view.Name)) return;
        DrawText(words, Named(head, "m_charName"), view.Name, Vector2.Zero);
        // a job the movie has no label for leaves it on its first frame
        DrawPicture(words, JobOf(pics, pics.Timeline(JobIcon).Labels.GetValueOrDefault("_" + view.Job.ToString(CultureInfo.InvariantCulture), 0)), Vector2.Zero);
    }

    void DrawPage(DungeonResultView view, DungeonResultLayout lay)
    {
        page.Clear();
        var t = view.Texts;
        Line("m_mesoMovie", t.Meso, null);
        Line("m_expMovie", t.Exp, null);
        if (view.Page == ResultPage.Dungeon)
        {
            Line("m_timeMovie", t.Time, null);
            Line("m_rewardGuild", t.GuildFund, t.GuildExp);
            if (view.Bonus) DrawAll(page, BonusOf(pics), lay);
        }
        if (view.Page == ResultPage.Round) DrawRounds(view, lay);
        DrawAll(page, HeadingOf(pics), lay);

        void Line(string part, string first, string second)
        {
            if (first == null && second == null) return;
            var pic = ChildAt(pics, Category, part, 0);
            DrawPicture(page, pic, Vector2.Zero);
            foreach (var text in pic.Texts)
            {
                string value = ValueOf(text);
                var t = Larger(text, lay);
                // the words and the value of one line share what room there is
                float most = 1, words = 0;
                foreach (var other in pic.Texts)
                {
                    string its = ValueOf(other);
                    if ((its == null) == (value == null) || !SameLine(text, other)) continue;
                    var (label, number) = value == null ? (t, Larger(other, lay)) : (Larger(other, lay), t);
                    float left = TextWidth(label, Words(label.Initial)), right = TextWidth(number, value ?? its);
                    most = Share(number.Rect.End.X - label.Rect.Position.X - WordsGap, left, label.Rect.Size.X, right, number.Rect.Size.X);
                    words = label.Rect.Position.X + 2 + Math.Min(left * most, label.Rect.Size.X) + WordsGap;
                }
                if (value == null) DrawTextWithin(page, t, Words(text.Initial), Vector2.Zero, t.Rect.Size.X, most: most);
                else DrawTextWithin(page, t, value, Vector2.Zero, Math.Min(t.Rect.Size.X, t.Rect.End.X - words), most: most);
            }

            string ValueOf(PictureText text) => text.Name switch
            {
                "m_mesoText" or "m_expText" or "textField" or "m_guildFund" => first ?? "",
                "m_guildExp" => second ?? "",
                _ => null,
            };
        }
    }

    const float WordsGap = 14;

    /// <summary>The share of their size two texts of one line get, each no wider than its own field, so that both fit in the room.</summary>
    static float Share(float room, float left, float leftField, float right, float rightField)
    {
        if (Math.Min(left, leftField) + Math.Min(right, rightField) <= room) return 1;
        float share = room / (left + right);
        if (left * share > leftField) share = (room - leftField) / right;
        else if (right * share > rightField) share = (room - rightField) / left;
        return Math.Clamp(share, 0.1f, 1);
    }

    /// <summary>Whether two texts of a picture stand beside each other, so that long ones could run into each other.</summary>
    static bool SameLine(PictureText a, PictureText b) => Math.Abs(a.Rect.GetCenter().Y - b.Rect.GetCenter().Y) <= Math.Min(a.Rect.Size.Y, b.Rect.Size.Y) / 2;

    void DrawRounds(DungeonResultView view, DungeonResultLayout lay)
    {
        DrawAll(page, StageOf(pics), lay);
        if (view.Stages <= 0) return;
        const double wide = 50, rim = 5, top = 40, digitWide = 20, digitHigh = 28, fieldWide = 42, fieldHigh = 30;
        // the movie's script moves m_round there: its row in the middle of 500, 10 above the place it has in the clip
        var at = StageAt(pics) * At((500 - view.Stages * wide) / 2, top);
        DrawPicture(page, pics.Stretch(RoundGround, (float)(view.Stages * wide + 2 * rim), (float)wide), at);
        for (int i = 0; i < view.Stages; i++)
        {
            string box = rounds[i == 0 ? 0 : i == view.Stages - 1 ? 2 : 1];
            int look = Math.Sign(i + 1 - view.Round) + 1;
            var place = at + At(rim + i * wide, rim);
            DrawPicture(page, pics.Get(box, pics.FrameOf(box, roundLooks[look])), place);
            string number = (i + 1).ToString(CultureInfo.InvariantCulture);
            var digits = place + (pics.TransformOf(box, "num")?.Origin ?? Vector2.Zero) + At((fieldWide - number.Length * digitWide) / 2.0, (fieldHigh - digitHigh) / 2.0);
            for (int d = 0; d < number.Length; d++)
                pics.Get(Digits, number[d] - '0').Draw(page.Id, digits + At(d * digitWide, 0), new Color(1, 1, 1, look == 2 ? 0.5f : 1));
        }
    }

    /// <summary>A phone's objectives: a long one takes more lines, as its letters would be too small to read in one. Only a list that does not fit
    /// so is made smaller, all of it alike.</summary>
    void DrawObjectives((string Name, string Score)[] list, DungeonResultLayout lay, NativePicture row, PictureText name, PictureText score)
    {
        const float step = 0.05f, least = 0.5f;
        var blocks = new RichText[list.Length];
        double? gap = null;
        // the names end before the widest score, whatever their field's own width
        float scores = 0;
        foreach (var o in list) scores = Math.Max(scores, BlockOf(score, Escape(o.Score)).Width);
        float left = score.Rect.End.X - TextPainter.Gutter - scores, wide = Math.Min(name.Rect.Size.X, left - ObjectiveApart - name.Rect.Position.X + TextPainter.Gutter);
        name = name with { Rect = new Rect2(name.Rect.Position, new Vector2(wide, name.Rect.Size.Y)), Style = name.Style.Wrapped() };
        var text = name;
        for (float share = 1; gap == null && share >= least; share -= step)
        {
            ObjectiveLetters = share;
            text = name with { Style = name.Style.Sized(name.Style.Grown * share) };
            double high = 0;
            for (int i = 0; i < list.Length; i++) high += (blocks[i] = BlockOf(text, Escape(list[i].Name))).Height;
            gap = lay.ObjectiveGap(high, list.Length, BlockOf(text, "0").Height);
        }
        double space = gap ?? DungeonResultLayout.ObjectiveLeastGap, y = DungeonRewardDialogController.LabelTop;
        float rim = TextPainter.TextRect(text.Rect, Vector2.One).Position.Y;
        for (int i = 0; i < list.Length; i++)
        {
            double high = blocks[i].Height + space;
            DrawPicture(rankWords, row, At(0, y + high - DungeonRewardDialogController.LabelStep));
            DrawBlock(rankWords, text, blocks[i], At(0, y + space / 2 - rim));
            DrawText(rankWords, Beside(score, y, high), list[i].Score, Vector2.Zero);
            y += high;
        }
        ObjectiveRoom = float.PositiveInfinity;
        foreach (var b in blocks) ObjectiveRoom = Math.Min(ObjectiveRoom, left - (text.Rect.Position.X + TextPainter.Gutter + b.Width));
    }
    /// <summary>The least room between an objective's name and the scores.</summary>
    const float ObjectiveApart = 12;

    /// <summary>Whether it is the phone's, with larger letters and buttons.</summary>
    public bool ForPhone => win.Layout.Phone;
    /// <summary>The share of their size the smallest objective's letters are drawn at, 1 when none had to be made smaller.</summary>
    public float ObjectiveLetters { get; private set; } = 1;
    /// <summary>The room between the objectives' names and the widest score as they are drawn on a phone.</summary>
    public float ObjectiveRoom { get; private set; } = float.PositiveInfinity;

    void DrawRank(ResultRank r, DungeonResultLayout lay)
    {
        rankWords.Clear(); rankOver.Clear();
        var pic = RankGroundOf(pics);
        DrawPicture(rankWords, pic, Vector2.Zero);
        foreach (var t in pic.Texts)
            if (t.Name == "m_missionScoreTotal") DrawText(rankOver, Larger(t, lay), r.Total, Vector2.Zero);
            else DrawWithin(rankWords, Larger(t, lay), Words(t.Initial));
        var row = pics.Get(Mission);
        var (name, score) = (Larger(Named(row, "m_missionName"), lay), Larger(Named(row, "m_missionScore"), lay));
        if (lay.Phone) DrawObjectives(r.Missions, lay, row, name, score);
        else
            for (int i = 0; i < r.Missions.Length; i++)
            {
                var at = At(0, DungeonRewardDialogController.LabelTop + i * DungeonRewardDialogController.LabelStep);
                DrawPicture(rankWords, row, at);
                DrawTextWithin(rankWords, name, r.Missions[i].Name, at, name.Rect.Size.X - 4, middle: true);
                DrawText(rankWords, score, r.Missions[i].Score, at);
            }
        RenderingServer.CanvasItemSetCustomRect(gaugeFill.Id, true, new Rect2((float)GaugeLeft, 0, r.Gauge, (float)GaugeTall));
        RenderingServer.CanvasItemSetVisible(gaugeFill.Id, r.Gauge > 0);
        RenderingServer.CanvasItemSetTransform(gaugeEnd.Id, Placed(r.Gauge + GaugeLeft - DungeonRewardDialogController.EffectBack, -5));
        int letterFrame = pics.Timeline(RankIcon).Labels.GetValueOrDefault(DungeonRewardDialogController.RankName(r.Rank), 0);
        if (letterFrame == letterShown) return;
        letterShown = letterFrame;
        foreach (var l in new[] { letter.Track.Layer, letterLight.Track.Layer })
        {
            l.Clear();
            DrawPicture(l, pics.Get(RankIcon, letterFrame), Vector2.Zero);
        }
    }

    void DrawAll(DrawLayer l, NativePicture pic, DungeonResultLayout lay)
    {
        DrawPicture(l, pic, Vector2.Zero);
        foreach (var t in pic.Texts) DrawWithin(l, Larger(t, lay), Words(t.Initial));
    }

    void DrawWithin(DrawLayer l, PictureText t, string s) => DrawTextWithin(l, t, s ?? "", Vector2.Zero, t.Rect.Size.X);

    protected override void DrawRow(int list, int row, RowView view)
    {
        var lay = win.Layout;
        var items = win.View.Items;
        for (int i = row * lay.PerRow, end = Math.Min(items.Length, i + lay.PerRow); i < end; i++)
            RowSlot(view, At(i % lay.PerRow * lay.StepX, 0), lay.Cell, win.View, items[i]);
    }

    protected override Face? FaceOf(in Place p)
    {
        var lay = win.Layout;
        switch ((ResultSpot)p.Part)
        {
            case ResultSpot.Close: return Pushed(win.View.CloseWord, p);
            case ResultSpot.Leave: return Pushed(LeaveWord, p);
            case ResultSpot.Mark:
                return new Face(InfoMark) { Off = At(lay.RewardX + DungeonResultLayout.InfoX + DungeonResultLayout.MarkX - p.X, DungeonResultLayout.Top + DungeonResultLayout.InfoY + DungeonResultLayout.MarkY - p.Y) };
            default: return null;
        }

        Face Pushed(string word, in Place at) => !lay.Phone ? new Face(Button, word) : new Face(Button, word)
        {
            Wide = DungeonResultLayout.ButtonWidth, High = DungeonResultLayout.ButtonHeight, Middle = true, Grown = (float)lay.Larger(LabelSize),
            Room = new Rect2(ButtonRim, (float)(at.Height * DungeonResultLayout.FaceTop), (float)at.Width - 2 * ButtonRim, (float)(at.Height * (DungeonResultLayout.FaceEnd - DungeonResultLayout.FaceTop))),
        };
    }

    static string Escape(string s) => s.Replace("&", "&amp;").Replace("<", "&lt;");

    static PictureText Larger(PictureText t, DungeonResultLayout lay)
    {
        double by = lay.Larger(t.Style.Size);
        return by == 1 ? t : t with { Style = t.Style.Sized(t.Style.Grown * (float)by) };
    }
}
