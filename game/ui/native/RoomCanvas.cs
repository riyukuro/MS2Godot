using System;
using System.Collections.Generic;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The picture of the dungeon room window (<see cref="RoomWindow"/>): the group and the list of rooms, the banner, the sections
/// that scroll below it and the buttons that go in, with the pictures of the player's own <c>uidungeonroomdialog</c>.</summary>
public sealed partial class RoomCanvas : PlacedCanvas
{
    public const string Movie = "uidungeonroomdialog";
    const string Dialog = "UIDungeonRoomDialog", Scroller = "export_scroll", In = Dialog + "_fla.", Info = In + "UIDungeonRoomDialogInfo_12", Contents = In + "DungeonContents_18",
        Of = "UIDungeonRoom_", Tab = Of + "TitleBarButton", Star = Of + "favorite", Summary = Of + "SeasonSummary", Gauge = Of + "Gauge1", Mission = Of + "MissionLabel",
        LimitLabel = "UIDungeonRoomLimitLabel", Mark = In + "icon_enterReady_35", Enter = "UIDungeonRoomDialogButton",
        RankIcon = In + "RankIcon_29", RankMark = In + "RankRewardSlotNormal_31", RewardCell = In + "RankRewardSlot_33", ConditionIcon = In + "staticIcon_24",
        Coins = In + "dungeonHelperCoin_48", Bubble = Info + "/m_dungeonHelpEvent", Sign = In + "dungeonSearch_53", SignText = Sign + "/textArea",
        Busy = Sign + "/searchIcon", BusyArrow = Busy + "/@3,0", BusyPulse = Busy + "/@9,0",
        Grey = "export_btn_type_d_a", Yellow = "export_btn_type_d_b", InfoIcon = "export_btn_info", Row = "export_renderer_category_multiline",
        ListTrack = "UIMeratMarketDialog_scroll_tab", ListThumb = "UIMeratMarketDialog_scroll_tab_thumb",
        Done = "isComplete";
    const double RowWidth = 137, ButtonWidth = 70, ButtonHeight = 31, EnterWidth = 240, ThumbTall = 32;
    const int PreviewCells = DungeonRoomInfoPanel.RewardItemCount, SeasonCells = DungeonRoomInfoPanel.SubCount;
    static readonly StringName NodeName = "RoomCanvas";
    /// <summary>The place the sign after the coins' count takes, with the gap to the button.</summary>
    const double CoinSign = 28;
    /// <summary>The search sign is drawn smaller than it is in its movie.</summary>
    const float BusySize = 0.6f;
    /// <summary>What stands still of the search sign: the arrow with its light and the text over it are clips that move, drawn as such.</summary>
    static NativePicture BusyGround(NativePictures p) => p.Part(Busy, "ground", static (_, _) => true, 0, Scaled(BusySize, BusySize), to: 2);
    static readonly Vector2 InfoAt = new(286, 92), SummaryAt = new(290, 50), GaugeAt = new(483, 59), GaugeBar = new(298.7f, 16), CoinsAt = new(297, 758),
        SignAt = new(286, 839), SignTextAt = SignAt + new Vector2(0, 22);
    static readonly string[] TabLabels =
    {
        "$s_dungeon_room_dungeon_info", "$s_dungeon_room_require_info", "$s_dungeon_room_reward_name", "$s_dungeon_room_mission", "$s_dungeon_room_seasonRank_reward",
    };
    static readonly string[] Panels = { "m_subPanel0", "m_subPanel1", "m_subPanel2", "m_subPanel3", "m_subPanel4" };
    /// <summary>The description and the missions stand on the bare board: their panels hold texts and rows only.</summary>
    static bool HasGround(int panel) => panel is 1 or 2 or 4;

    readonly RoomWindow win;
    readonly RoomWindowHost host;
    public RoomWindow Window => win;

    DrawLayer bubble, sign, signText, busy, busyArrow, busyPulse;
    Part thumb;
    LayerTrack bubbleTrack, signTrack;
    int bubbleFrames, signFrames;
    double moved, thumbY, thumbTall;
    bool bubbleOn, signOn;

    public RoomCanvas(RoomWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        (this.host, win) = (host, host.Window);
        Name = NodeName;
    }

    protected override bool Members(string binding, List<(string Name, object Value)> members) => host.Members(binding, members);

    /// <summary>A child of one of the five sections, at its place in the file.</summary>
    static NativePicture Inner(NativePictures p, int panel, string child) =>
        p.Part(Contents, Panels[panel] + "/" + child, (n, _) => n == child, 0, Transform2D.Identity, within: Panels[panel]);
    static int FrameOf(NativePictures p, string symbol, string label) => p.State(symbol, label).End;
    static NativePicture Track(NativePictures p) => p.Fitted(ListTrack, "track", 0, new Vector2((float) RoomWindow.ListBarWidth, (float) RoomWindow.ListBarHeight));

    /// <summary>Names every picture of the window, so that they are read ahead off the main thread.</summary>
    public static void Ask(NativePictures p)
    {
        foreach (string ground in new[] { Dialog, Info, Summary, Gauge }) Own(p, ground);
        foreach (string child in new[] { "m_title", "m_subTitle", "m_clearCount", "m_findHelperStatus", "m_rewardIcon1", "m_rewardIcon2", "m_rewardText1", "m_rewardText2",
                     "m_enterStatusText", "m_cooldownIcon", "m_dungeonHelpEvent" }) Only(p, Info, child);
        for (int i = 0; i < Panels.Length; i++) if (HasGround(i)) Own(p, Contents, within: Panels[i]);
        Inner(p, 0, "m_dungeonDesc");
        Inner(p, 1, "m_limitText");
        Inner(p, 1, "m_requireCondition");
        Inner(p, 3, "m_summaryScore");
        foreach (string child in new[] { "rewardCount", "m_dungeonHelperIcon", "m_helperCoinIcon" }) Only(p, Coins, child);
        foreach (string child in new[] { "titleText", "scoreText" }) Only(p, Mission, child);
        p.Get(LimitLabel);
        Only(p, Tab, "infoIcon");
        Rests(p, Tab, f => Own(p, Tab, f));
        foreach (string symbol in new[] { Star, Mark, RankIcon, ConditionIcon, ListThumb }) Rests(p, symbol);
        Rests(p, RankMark, f => Own(p, RankMark, f));
        Only(p, RankMark, Done);
        Rests(p, RewardCell, f => Own(p, RewardCell, f));
        Track(p);
        foreach (string symbol in new[] { Row, Grey, Yellow, Enter, DropDown, ListRow }) Rests(p, symbol);
        Rests(p, Row, f => p.Get(Row, f, Scaled(RoomWindow.ListBox.W / RowWidth, 1)));
        Rests(p, DropDown, f => p.Get(DropDown, f, Scaled(RoomWindow.ComboBox.W / DropDownWide, 1)));
        p.Tracks(Bubble);
        p.Tracks(SignText);
        Own(p, Sign);
        Only(p, Sign, "textArea");
        BusyGround(p);
        p.Sweep(BusyArrow);
        p.Sweep(BusyPulse);
        p.Stretch(ListGround, (float)RoomWindow.ComboBox.W + 2, (float)RoomWindow.ComboBox.H + 2);
        Rests(p, Exit);
        AskBar(p, Scroller, RoomWindow.ContentBarWidth, RoomWindow.ContentBarTrack);
        AskSlots(p);
    }

    const int Rooms = 0, Text = 1;
    /// <summary>The list of rooms has a bar without arrows, which is drawn here.</summary>
    protected override string BarOf(int list) => list == Rooms ? null : Scroller;
    protected override bool HasLight => false;
    protected override int? LitSlots => Text;
    /// <summary>A row's frame begins one line above the row.</summary>
    protected override double RimOf(int list) => list == Rooms ? 1 : 0;

    protected override void Make()
    {
        base.Make();
        thumb = NewPart(ListThumb, 0, p => DrawPicture(p.Layer, pics.Get(ListThumb, p.Frame, Scaled(1, win.List.Bar.ThumbHeight / ThumbTall)), At(RoomWindow.ListBarX, win.List.Bar.ThumbY)));
        bubble = NewLayer();
        (sign, signText, busy, busyArrow, busyPulse) = (NewLayer(), NewLayer(), NewLayer(), NewLayer(), NewLayer());
        win.Measure = TextHeight;
    }

    protected override Face? FaceOf(in Place p)
    {
        var (m, b) = (win.Model, win.Model.Board);
        Face Small(string symbol, string label) => new(symbol, label) { Wide = ButtonWidth, High = ButtonHeight, Wraps = true, Middle = true };
        Face Go(string label) => new(Enter, label) { Wide = EnterWidth, Wraps = true, Middle = true };
        switch ((RoomPart)p.Part)
        {
            case RoomPart.Close: return new(Exit);
            case RoomPart.Favourite: return new(Star);
            case RoomPart.Reset: return Small(Grey, RoomWindow.ResetLabel);
            case RoomPart.Extra: return Small(Grey, b.Extra);
            case RoomPart.Expert: return Small(Yellow, RoomWindow.ChangeExpertLabel);
            case RoomPart.FindHelper: return Small(Yellow, b.FindHelperLabel);
            case RoomPart.FindMember: return Small(Yellow, RoomWindow.FindMemberLabel);
            case RoomPart.Solo: return Go("$s_dungeon_room_solo_enter");
            case RoomPart.Search: return Go(b.Searching ? "$s_dungeonSearch_cancel_button" : "$s_dungeonSearch_find_button");
            case RoomPart.Party: return Go(b.PartyLabel);
            case RoomPart.Room: return new(Row, m.Rooms[p.Index]) { Wide = RowWidth, Wraps = true, Middle = true };
            case RoomPart.Tab: return new(Tab, TabLabels[p.Index]) { Part = Unnamed_, Grows = true, Most = p.Index >= FirstInfo ? HeadingRoom : 0 };
            case RoomPart.Combo: return new(DropDown, m.Group >= 0 && m.Group < m.Groups.Count ? m.Groups[m.Group] : null) { Wide = DropDownWide, Room = FieldRoom(DropDown, p.Width - 34) };
            case RoomPart.MenuRow: return new(ListRow, m.Groups[p.Index]) { Wide = ListRowWide, Room = FieldRoom(ListRow, p.Width - Named(pics.Get(ListRow), TextField).Rect.Position.X) };
            default: return null;
        }
    }
    Rect2 FieldRoom(string symbol, double width) => Named(pics.Get(symbol), TextField).Rect is var r ? r with { Size = new Vector2((float)width, r.Size.Y) } : default;

    // ---- texts ----

    PictureText description, limits, limitLine, condition;
    PictureText Description => description ??= Shifted(0, Inner(pics, 0, "m_dungeonDesc").Texts[0], RoomWindow.DescriptionWidth);
    PictureText Limits => limits ??= Shifted(1, Inner(pics, 1, "m_limitText").Texts[0], RoomWindow.LimitsWidth);
    /// <summary>The first of the sections that have an info sign at the end of their heading.</summary>
    const int FirstInfo = 2;
    PictureText headingLine;
    PictureText HeadingLine => headingLine ??= Own(pics, Tab).Texts is { Count: > 0 } own ? own[0] : null;
    double InfoX => Only(pics, Tab, "infoIcon").Bounds.Position.X;
    /// <summary>What a heading has before that sign: large letters would run up to it.</summary>
    double HeadingRoom => HeadingLine is { } t ? Math.Max(1, InfoX - t.Rect.Position.X - 8) : 0;
    /// <summary>What is left between a section's heading and its info sign.</summary>
    internal double HeadingGap(int tab) => tab < FirstInfo || HeadingLine is not { } t ? double.MaxValue : InfoX - t.Rect.Position.X - 2 - WidthOf(t, assets.Str(TabLabels[tab]), HeadingRoom);

    PictureText LimitLine => limitLine ??= Named(pics.Get(LimitLabel), TextField) is var t ? t with { Style = t.Style.Wrapped() } : null;
    PictureText Condition => condition ??= Named(Inner(pics, 1, "m_requireCondition"), TextField);

    Vector2 PlaceOf(int panel) => pics.PlaceOf(Contents, Panels[panel]) ?? Vector2.Zero;
    /// <summary>A field of a section, counted from the section's own corner and as wide as the client makes it.</summary>
    PictureText Shifted(int panel, PictureText t, double width) =>
        t with { Rect = new Rect2(t.Rect.Position - PlaceOf(panel), new Vector2((float) width, t.Rect.Size.Y)), Start = t.Start - PlaceOf(panel), Style = t.Style.Wrapped() };

    double TextHeight(RoomText what, string html) => string.IsNullOrEmpty(html) ? 0
        : BlockOf(what switch { RoomText.Description => Description, RoomText.Limits => Limits, _ => LimitLine }, html).Height;

    void Html(DrawLayer l, PictureText t, string html, Vector2 at) => DrawBlock(l, t, BlockOf(t, html), at);
    static PlaceHit Hit(RoomPart part, int index = 0) => new((int) part, index);
    // ---- drawing ----

    protected override void Fill()
    {
        // the first time the letters are there to measure the texts with
        if (!Filled) { (bubbleOn, signOn) = (false, false); win.LayOut(); }
        base.Fill();
    }

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        Ground(back, Dialog, Vector2.Zero);
        DrawPicture(back, Track(pics), At(RoomWindow.ListBarX, RoomWindow.ListBarY));
        var (at, by) = (RoomWindow.ListBox, Scaled(RoomWindow.ListBox.W / RowWidth, 1));
        for (int i = win.Model.Rooms.Count; i < RoomWindow.RowsShown; i++) DrawPicture(back, pics.Get(Row, FrameOf(pics, Row, "disabled"), by), At(at.X, at.Y + i * RoomWindow.RowHeight));
        if (win.Model.Board is not { } b) return;
        DrawInfo(b, back, front);
        DrawSummary(b, back);
    }

    protected override void DrawRow(int list, int row, RowView view)
    {
        if (list == Text && win.Model.Board is { } b) DrawContent(b, view);
    }

    /// <summary>The ground of the open menu; its rows are places.</summary>
    protected override void DrawBox(DrawLayer back, DrawLayer front)
    {
        var b = win.MenuBox;
        DrawPicture(back, pics.Stretch(ListGround, (float)b.W + 2, (float)b.H + 2), At(b.X - 1, b.Y - 1));
    }

    protected override void FillMore(PlacedMarks m)
    {
        ShowBubble(win.Model.Board is { HelpEvent: true });
        ShowSign(win.Model.Board is { SearchSign: true });
        var bar = win.List.Bar;
        if (bar.Last <= 0) { Hide(thumb); return; }
        bool other = thumbY != bar.ThumbY || thumbTall != bar.ThumbHeight;
        (thumbY, thumbTall) = (bar.ThumbY, bar.ThumbHeight);
        ShowAgain(thumb, BarState(WindowPart.Thumb, Rooms), other || (m & PlacedMarks.Content) != 0);
    }

    void DrawInfo(RoomBoard b, DrawLayer back, DrawLayer texts)
    {
        if (b.Banner.Length > 0) DrawImage(back, "img://icon:" + b.Banner, InfoAt, 500, 163);
        Ground(back, Info, InfoAt);
        One(texts, Info, "m_title", b.Title, InfoAt);
        One(texts, Info, "m_subTitle", b.SubTitle, InfoAt);
        if (b.ClearCount != null)
        {
            var count = Only(pics, Info, "m_clearCount");
            DrawPicture(texts, count, InfoAt);
            DrawRich(texts, Named(count, TextField), b.ClearCount, InfoAt, shrinks: true);
        }
        DrawRich(texts, Field(Info, "m_findHelperStatus"), b.HelpStatus, InfoAt, shrinks: true);
        Reward(texts, "m_rewardIcon1", "m_rewardText1", b.Reward1);
        if (b.SecondReward) Reward(texts, "m_rewardIcon2", "m_rewardText2", b.Reward2);
        One(texts, Info, "m_enterStatusText", b.EnterStatus, InfoAt);
        if (b.Cooldown) DrawPicture(texts, Only(pics, Info, "m_cooldownIcon"), InfoAt);
        for (int i = 0; i < b.Marks.Length; i++)
            if (b.Marks[i] is { } mark) DrawPicture(texts, pics.Get(Mark, FrameOf(pics, Mark, mark)), InfoAt + At(14 + 20 * i, 779.5));
        if (b.HelpCoin)
        {
            DrawPicture(texts, Only(pics, Coins, "m_helperCoinIcon"), CoinsAt);
            var t = Field(Coins, "rewardCount");
            var block = BlockOf(t, b.HelpCoins);
            var place = pics.PlaceOf(Coins, "m_dungeonHelperIcon") ?? Vector2.Zero;
            var icon = Only(pics, Coins, "m_dungeonHelperIcon");
            // large letters and a running event make it longer than the place beside the button
            double room = win.BoxOf(Hit(RoomPart.FindMember)).X - CoinsAt.X - t.Rect.Position.X - 10 - CoinSign;
            float size = (float)Math.Min(1, room / Math.Max(1, block.Width));
            DrawBlock(texts, t, block, CoinsAt, size: size);
            DrawPicture(texts, icon, CoinsAt + At((int) (t.Rect.Position.X + block.Width * size + 10), 0) - place);
        }
    }

    void Reward(DrawLayer texts, string icon, string field, string text)
    {
        if (text.Length == 0) return;
        DrawPicture(texts, Only(pics, Info, icon), InfoAt);
        // the count of an event comes with its own colours
        if (text.Contains('<')) Lines(texts, Field(Info, field), text, InfoAt);
        else One(texts, Info, field, text, InfoAt);
    }

    void DrawSummary(RoomBoard b, DrawLayer summary)
    {
        if (!b.Summary) return;
        var ground = Own(pics, Summary);
        DrawPicture(summary, ground, SummaryAt);
        // the field is high enough for a second line, which would lie on the banner: a long heading is one smaller line
        foreach (var t in ground.Texts) One(summary, t, assets.Str(t.Initial), SummaryAt);
        var gauge = Own(pics, Gauge);
        DrawPicture(summary, gauge, GaugeAt);
        float part = b.SummaryMost > 0 ? Math.Clamp((float) b.SummaryValue / b.SummaryMost, 0, 1) : 0;
        if (part > 0) DrawPicture(summary, pics.Fitted(Gauge, "gauge", 0, GaugeBar * new Vector2(part, 1)), GaugeAt + (pics.PlaceOf(Gauge, "gauge") ?? Vector2.Zero));
        One(summary, Named(gauge, TextField), $"{b.SummaryValue}/{b.SummaryMost}", GaugeAt);
    }

    static Vector2 ContentAt => At(RoomWindow.ContentX - RoomWindow.View.X, RoomWindow.ContentY - RoomWindow.View.Y);

    void DrawContent(RoomBoard b, RowView view)
    {
        var panels = view.Under;
        foreach (var s in win.Sections)
        {
            // what the sections after the second say has a sign for more
            if (s.Tab >= FirstInfo) DrawPicture(view.Over, Only(pics, Tab, "infoIcon"), ContentAt + At(0, s.Y));
            if (!s.Open) continue;
            var at = ContentAt + At(0, s.PanelY);
            if (HasGround(s.Tab)) DrawPicture(panels, Own(pics, Contents, within: Panels[s.Tab]), at - PlaceOf(s.Tab));
            switch (s.Tab)
            {
                case 0: Html(panels, Description, b.Description, at); break;
                case 1: DrawLimits(b, panels, at); break;
                case 2: for (int i = 0; i < PreviewCells; i++) NamedSlot(view, InText(RoomPart.Preview, i), b.Preview[i], Hit(RoomPart.Preview, i)); break;
                case 3: DrawMissions(b, panels, at); break;
                case 4: DrawSeason(b, view, at); break;
            }
        }
    }

    /// <summary>The corner of a part of the text in its row.</summary>
    Vector2 InText(RoomPart part, int index = 0) => win.ContentBoxOf(Hit(part, index)) is var b ? ContentAt + At(b.X, b.Y) : default;

    void DrawLimits(RoomBoard b, DrawLayer panels, Vector2 at)
    {
        if (b.Limits.Length > 0) Html(panels, Limits, b.Limits, at);
        for (int i = 0; i < b.Labels.Count; i++) Html(panels, LimitLine, win.LabelText(i), at + At(14, win.Labels[i]));
        if (b.Condition is not { } c) return;
        var place = InText(RoomPart.Condition);
        DrawPicture(panels, pics.Get(ConditionIcon, FrameOf(pics, ConditionIcon, c.Icon)), place);
        var own = Inner(pics, 1, "m_requireCondition");
        var corner = PlaceOf(1) + (pics.PlaceOf(Contents + "/" + Panels[1], "m_requireCondition") ?? Vector2.Zero);
        DrawRich(panels, Condition, win.ConditionText, place - corner, middle: true, shrinks: true);
    }

    void DrawMissions(RoomBoard b, DrawLayer panels, Vector2 at)
    {
        DrawPicture(panels, pics.Get(RankIcon, FrameOf(pics, RankIcon, b.RankFrame)), at + At(2, -2));
        void Line(int i, string name, string score)
        {
            var row = at + At(136, 5 + i * RoomWindow.MissionStep);
            One(panels, Mission, "titleText", name, row);
            One(panels, Mission, "scoreText", score, row);
        }
        if (b.NoMissions != null) Line(0, b.NoMissions, "");
        else
            for (int i = 0; i < b.Missions.Count; i++) Line(i, b.Missions[i].Name ?? "", b.Missions[i].Score ?? "");
        var sums = Inner(pics, 3, "m_summaryScore");
        var to = at + At(136, win.MissionsHeight) - PlaceOf(3) - (pics.PlaceOf(Contents + "/" + Panels[3], "m_summaryScore") ?? Vector2.Zero);
        DrawPicture(panels, sums, to);
        foreach (var t in sums.Texts)
            One(panels, t, t.Name switch { "highScore" => b.Best, "seasonScore" => b.Season, _ => assets.Str(t.Initial) }, to);
    }

    void DrawSeason(RoomBoard b, RowView view, Vector2 at)
    {
        var over = view.Over;
        for (int i = 0; i < b.SeasonRewards.Count && i < SeasonCells; i++)
        {
            var r = b.SeasonRewards[i];
            var box = InText(RoomPart.Season, i);
            DrawPicture(over, Own(pics, RewardCell, FrameOf(pics, RewardCell, r.Done ? "complete" : "normal")), box);
            NamedSlot(view, box, win.SlotOf(Hit(RoomPart.Season, i)), Hit(RoomPart.Season, i), ground: false);
            var mark = At(box.X + 0xe, at.Y + 110);
            DrawPicture(over, Own(pics, RankMark, FrameOf(pics, RankMark, "enable" + (i + 1))), mark);
            if (r.Done) DrawPicture(over, Only(pics, RankMark, Done), mark);
        }
    }

    // ---- the two clips ----

    void ShowBubble(bool on)
    {
        if (on == bubbleOn) return;
        bubbleOn = on;
        bubble.Clear();
        if (!on) return;
        var tracks = pics.Tracks(Bubble);
        if (tracks.Parts.Count == 0) return;
        var still = Only(pics, Info, "m_dungeonHelpEvent");
        var at = InfoAt - tracks.Parts[0].Frames[0].Xf.Origin;
        DrawPicture(bubble, still, at);
        foreach (var t in still.Texts)
        {
            // the field is higher than its sign, below which a second line would stand: a long text is smaller
            float line = assets.LineRatios(t.Style.FontClass).Height * t.Style.Size * t.Scale.Y;
            Lines(bubble, t with { Rect = new Rect2(t.Rect.Position, At(t.Rect.Size.X, Math.Min(t.Rect.Size.Y, line * 1.25f + 4))) }, assets.Str(t.Initial), at);
        }
        (bubbleTrack, bubbleFrames) = (new LayerTrack(bubble, tracks.Parts[0]), tracks.Frames);
        ShowMoves();
        Wake();
    }

    void ShowSign(bool on)
    {
        if (on == signOn) return;
        signOn = on;
        foreach (var l in new[] { sign, signText, busy, busyArrow, busyPulse }) l.Clear();
        if (!on) return;
        DrawPicture(sign, Own(pics, Sign), SignAt);
        var tracks = pics.Tracks(SignText);
        var t = Only(pics, Sign, "textArea").Texts[0];
        string text = assets.Str(t.Initial);
        if (tracks.Parts.Count > 0)
        {
            One(signText, t, text, SignAt - tracks.Parts[0].Frames[0].Xf.Origin);
            (signTrack, signFrames) = (new LayerTrack(signText, tracks.Parts[0]), tracks.Frames);
        }
        // left of the centred text (dungeonroominfopanel.cpp: the sign's own layout)
        var icon = SignAt + At((int) (500 / 2 - (int) (Math.Min(WidthOf(t, text, 500), 500) / 2)) - 0x30, 8);
        const float Size = BusySize, Arrow = Size * 0.9f;
        DrawPicture(busy, BusyGround(pics), icon);
        Put(busyArrow, new Transform2D(new Vector2(Arrow, 0), new Vector2(0, Arrow), icon + new Vector2(5.75f, 3.45f) * Size));
        pics.Sweep(BusyArrow).Draw(busyArrow);
        Put(busyPulse, new Transform2D(new Vector2(Size, 0), new Vector2(0, Size), icon + new Vector2(20, 24) * Size));
        pics.Sweep(BusyPulse).Draw(busyPulse);
        ShowMoves();
        Wake();
    }

    protected override bool Moves => bubbleOn || signOn || base.Moves;

    protected override void Move(double delta)
    {
        base.Move(delta);
        moved += delta;
        ShowMoves();
    }

    void ShowMoves()
    {
        const int Rate = 60;
        if (bubbleOn && bubbleFrames > 0) bubbleTrack.Show((int) (moved * Rate % bubbleFrames));
        if (signOn && signFrames > 0) signTrack.Show((int) (moved * Rate % signFrames));
    }
}
