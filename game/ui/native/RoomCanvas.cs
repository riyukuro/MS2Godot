using System;
using System.Collections.Generic;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The picture of the dungeon room window (<see cref="RoomWindow"/>): the group and the list of rooms, the banner, the sections
/// that scroll below it and the buttons that go in, with the pictures of the player's own <c>uidungeonroomdialog</c>.</summary>
public sealed partial class RoomCanvas : PlainCanvas
{
    public const string Movie = "uidungeonroomdialog";
    const string Dialog = "UIDungeonRoomDialog", In = Dialog + "_fla.", Info = In + "UIDungeonRoomDialogInfo_12", Contents = In + "DungeonContents_18",
        Of = "UIDungeonRoom_", Tab = Of + "TitleBarButton", Star = Of + "favorite", Summary = Of + "SeasonSummary", Gauge = Of + "Gauge1", Mission = Of + "MissionLabel",
        LimitLabel = "UIDungeonRoomLimitLabel", Mark = In + "icon_enterReady_35", Enter = "UIDungeonRoomDialogButton",
        RankIcon = In + "RankIcon_29", RankMark = In + "RankRewardSlotNormal_31", RewardCell = In + "RankRewardSlot_33", ConditionIcon = In + "staticIcon_24",
        Coins = In + "dungeonHelperCoin_48", Bubble = Info + "/m_dungeonHelpEvent", Sign = In + "dungeonSearch_53", SignText = Sign + "/textArea",
        Busy = Sign + "/searchIcon", BusyArrow = Busy + "/@3,0", BusyPulse = Busy + "/@9,0",
        Grey = "export_btn_type_d_a", Yellow = "export_btn_type_d_b", InfoIcon = "export_btn_info", Row = "export_renderer_category_multiline",
        ListTrack = "UIMeratMarketDialog_scroll_tab", ListThumb = "UIMeratMarketDialog_scroll_tab_thumb",
        DropDown = "export_dropdown_ani", MenuRow = "export_renderer_dropdown", MenuGround = "export_scrollinglist_black", Done = "isComplete";
    const double RowWidth = 137, ButtonWidth = 70, ButtonHeight = 31, EnterWidth = 240, ThumbTall = 32;
    const int PreviewCells = DungeonRoomInfoPanel.RewardItemCount, SeasonCells = DungeonRoomInfoPanel.SubCount;
    static readonly StringName NodeName = "RoomCanvas";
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

    DrawLayer back, banner, info, summary, bar, view, content, panels, over, texts, bubble, sign, signText, busy, busyArrow, busyPulse, menu;
    Part combo, thumb, star, reset, extra, expert, findHelper, findMember, solo, search, party;
    readonly Part[] rows = new Part[RoomWindow.RowsShown], tabs = new Part[DungeonRoomInfoPanel.SubCount];
    readonly List<Part> menuRows = new();
    LayerTrack bubbleTrack, signTrack;
    int bubbleFrames, signFrames, first, list;
    double moved, thumbY, thumbTall;
    bool bubbleOn, signOn, menuOn;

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
        foreach (string symbol in new[] { Row, Grey, Yellow, Enter, DropDown, MenuRow }) Rests(p, symbol);
        Rests(p, Row, f => p.Get(Row, f, Scaled(RoomWindow.ListBox.W / RowWidth, 1)));
        Rests(p, DropDown, f => p.Get(DropDown, f, Scaled(RoomWindow.ComboBox.W / 90, 1)));
        p.Tracks(Bubble);
        p.Tracks(SignText);
        Own(p, Sign);
        Only(p, Sign, "textArea");
        p.Get(Busy, 0, Scaled(0.6, 0.6));
        p.Sweep(BusyArrow);
        p.Sweep(BusyPulse);
        AskClose(p);
        AskBar(p);
        AskSlots(p);
    }

    protected override void Make()
    {
        (back, banner, info, summary) = (NewLayer(), NewLayer(), NewLayer(), NewLayer());
        for (int i = 0; i < rows.Length; i++) rows[i] = NewPart(Row, i, DrawRow);
        bar = NewLayer();
        thumb = NewPart(ListThumb, 0, p => DrawPicture(p.Layer, pics.Get(ListThumb, p.Frame, Scaled(1, win.Scroll.ThumbHeight / ThumbTall)), At(RoomWindow.ListBarX, win.Scroll.ThumbY)));

        view = NewLayer();
        var v = RoomWindow.View;
        RenderingServer.CanvasItemSetCustomRect(view.Id, true, new Rect2((float) v.X, (float) v.Y, (float) v.W, (float) v.H));
        RenderingServer.CanvasItemSetClip(view.Id, true);
        content = NewLayer(false, view);
        panels = NewLayer(false, content);
        for (int i = 0; i < tabs.Length; i++) tabs[i] = NewPart(Tab, i, DrawTab, NewLayer(false, content));
        MakeSlots(PreviewCells + SeasonCells, content);
        over = NewLayer(false, content);
        MakeBar(true);

        texts = NewLayer();
        star = NewPart(Star, 0, p => DrawPicture(p.Layer, pics.Get(Star, p.Frame), Corner(RoomPart.Favourite)));
        reset = NewPart(Grey, 0, p => DrawButton(p, RoomPart.Reset, RoomWindow.ResetLabel));
        extra = NewPart(Grey, 0, p => DrawButton(p, RoomPart.Extra, win.Model.Board.Extra));
        expert = NewPart(Yellow, 0, p => DrawButton(p, RoomPart.Expert, RoomWindow.ChangeExpertLabel));
        findHelper = NewPart(Yellow, 0, p => DrawButton(p, RoomPart.FindHelper, win.Model.Board.FindHelperLabel));
        findMember = NewPart(Yellow, 0, p => DrawButton(p, RoomPart.FindMember, RoomWindow.FindMemberLabel));
        solo = NewPart(Enter, 0, p => DrawButton(p, RoomPart.Solo, "$s_dungeon_room_solo_enter"));
        search = NewPart(Enter, 0, p => DrawButton(p, RoomPart.Search, win.Model.Board.Searching ? "$s_dungeonSearch_cancel_button" : "$s_dungeonSearch_find_button"));
        party = NewPart(Enter, 0, p => DrawButton(p, RoomPart.Party, win.Model.Board.PartyLabel));
        bubble = NewLayer();
        (sign, signText, busy, busyArrow, busyPulse) = (NewLayer(), NewLayer(), NewLayer(), NewLayer(), NewLayer());

        combo = NewPart(DropDown, 0, DrawCombo);
        menu = NewLayer();
        MakeClose(RoomWindow.CloseBox.X, RoomWindow.CloseBox.Y);
        win.Measure = TextHeight;
    }

    // ---- texts ----

    PictureText description, limits, limitLine, condition;
    PictureText Description => description ??= Shifted(0, Inner(pics, 0, "m_dungeonDesc").Texts[0], RoomWindow.DescriptionWidth);
    PictureText Limits => limits ??= Shifted(1, Inner(pics, 1, "m_limitText").Texts[0], RoomWindow.LimitsWidth);
    PictureText LimitLine => limitLine ??= Named(pics.Get(LimitLabel), TextField) is var t ? t with { Style = t.Style.Wrapped() } : null;
    PictureText Condition => condition ??= Named(Inner(pics, 1, "m_requireCondition"), TextField);

    Vector2 PlaceOf(int panel) => pics.PlaceOf(Contents, Panels[panel]) ?? Vector2.Zero;
    /// <summary>A field of a section, counted from the section's own corner and as wide as the client makes it.</summary>
    PictureText Shifted(int panel, PictureText t, double width) =>
        t with { Rect = new Rect2(t.Rect.Position - PlaceOf(panel), new Vector2((float) width, t.Rect.Size.Y)), Start = t.Start - PlaceOf(panel), Style = t.Style.Wrapped() };

    double TextHeight(RoomText what, string html) => string.IsNullOrEmpty(html) ? 0
        : BlockOf(what switch { RoomText.Description => Description, RoomText.Limits => Limits, _ => LimitLine }, html).Height;

    void Html(DrawLayer l, PictureText t, string html, Vector2 at) => DrawBlock(l, t, BlockOf(t, html), at);
    string Words(string s) => s is { Length: > 0 } && s[0] == '$' ? assets.Str(s) : s ?? "";

    static PlainHit Hit(RoomPart part, int index = 0) => new((int) part, index);
    Vector2 Corner(RoomPart part, int index = 0) => win.BoxOf(Hit(part, index)) is var b ? At(b.X, b.Y) : default;

    /// <summary>A button drawn to the size of its place. Its label keeps its own letters: only the field is stretched.</summary>
    void DrawButton(Part p, RoomPart part, string label)
    {
        var b = win.BoxOf(Hit(part));
        bool enter = p.Symbol == Enter;
        Face(p, b, enter ? EnterWidth : ButtonWidth, enter ? b.H : ButtonHeight, Words(label));
    }

    void Face(Part p, in ChatRect b, double width, double height, string label)
    {
        var by = new Vector2((float) (b.W / width), (float) (b.H / height));
        DrawPicture(p.Layer, pics.Get(p.Symbol, p.Frame, Scaled(by.X, by.Y)), At(b.X, b.Y));
        var t = Named(pics.Get(p.Symbol, p.Frame), TextField);
        Lines(p.Layer, t with { Rect = t.Rect with { Size = t.Rect.Size * by } }, label, At(b.X, b.Y) + t.Rect.Position * (by - Vector2.One), middle: true);
    }

    void DrawRow(Part p)
    {
        int room = win.Scroll.First + p.Index;
        var b = RoomWindow.ListBox;
        Face(p, new(b.X, b.Y + p.Index * RoomWindow.RowHeight, b.W, RoomWindow.RowHeight), RowWidth, RoomWindow.RowHeight, room < win.Model.Rooms.Count ? win.Model.Rooms[room] : "");
    }

    void DrawTab(Part p)
    {
        var b = win.ContentBoxOf(Hit(RoomPart.Tab, p.Index));
        var picture = Own(pics, Tab, p.Frame);
        DrawPicture(p.Layer, picture, At(b.X, b.Y));
        One(p.Layer, Named(picture, TextField), assets.Str(TabLabels[p.Index]), At(b.X, b.Y));
        if (p.Index >= 2) DrawPicture(p.Layer, Only(pics, Tab, "infoIcon"), At(b.X, b.Y));
    }

    void DrawCombo(Part p)
    {
        var b = RoomWindow.ComboBox;
        DrawPicture(p.Layer, pics.Get(DropDown, p.Frame, Scaled(b.W / 90, 1)), At(b.X, b.Y));
        var m = win.Model;
        if (m.Group < 0 || m.Group >= m.Groups.Count) return;
        var t = Named(pics.Get(DropDown, p.Frame), TextField);
        DrawTextWithin(p.Layer, t with { Rect = t.Rect with { Size = new Vector2((float) b.W - 34, t.Rect.Size.Y) } }, m.Groups[m.Group], At(b.X, b.Y), (float) b.W - 38);
    }

    void DrawMenuRow(Part p)
    {
        var b = win.MenuRowBox(p.Index);
        DrawPicture(p.Layer, pics.Get(MenuRow, p.Frame, Scaled(b.W / 171, 1)), At(b.X, b.Y));
        var t = Named(pics.Get(MenuRow, p.Frame), TextField);
        float wide = (float) b.W - t.Rect.Position.X;
        DrawTextWithin(p.Layer, t with { Rect = t.Rect with { Size = new Vector2(wide, t.Rect.Size.Y) } }, win.Model.Groups[p.Index], At(b.X, b.Y), wide - 4);
    }

    // ---- drawing ----

    protected override (int Slot, ChatRect Box) Lit => (RoomPart) win.Hover.Part switch
    {
        RoomPart.Preview => (win.Hover.Index, win.ContentBoxOf(win.Hover)),
        RoomPart.Season => (PreviewCells + win.Hover.Index, win.ContentBoxOf(win.Hover)),
        _ => (-1, default),
    };

    protected override void Fill()
    {
        bool all = !Filled;
        if (all) win.LayOut();
        var d = win.TakeDirty();
        var m = win.Model;
        if (all)
        {
            d = PlainDirty.All;
            (bubbleOn, signOn, menuOn) = (false, false, false);
            Ground(back, Dialog, Vector2.Zero);
            bar.Clear();
            DrawPicture(bar, Track(pics), At(RoomWindow.ListBarX, RoomWindow.ListBarY));
        }
        bool board = (d & (PlainDirty.Content | PlainDirty.Values)) != 0, lists = (d & (PlainDirty.Rows | PlainDirty.Content)) != 0;
        if (m.Board is { } b)
        {
            if (board) { DrawInfo(b); DrawSummary(b); DrawContent(b); }
            ShowParts(b, board);
            ShowBubble(b.HelpEvent);
            ShowSign(b.SearchSign);
        }
        ShowList(all || (d & PlainDirty.Content) != 0);
        if (lists || board) Put(content, new Transform2D(0, At(RoomWindow.ContentX, RoomWindow.ContentY - win.Second.First)));
        ShowMenu(board);
        ShowBar(lists);
        ShowClose();
        LightSlot();
    }

    void ShowList(bool again)
    {
        again |= first != win.Scroll.First || list != win.Model.List;
        (first, list) = (win.Scroll.First, win.Model.List);
        for (int i = 0; i < rows.Length; i++)
            ShowAgain(rows[i], first + i < win.Model.Rooms.Count ? win.StateOf(Hit(RoomPart.Room, first + i)) : "disabled", again);
        if (win.Scroll.Last <= 0) { Hide(thumb); return; }
        bool other = thumbY != win.Scroll.ThumbY || thumbTall != win.Scroll.ThumbHeight;
        (thumbY, thumbTall) = (win.Scroll.ThumbY, win.Scroll.ThumbHeight);
        ShowAgain(thumb, win.StateOf(Hit(RoomPart.ScrollThumb)), other || again);
    }

    void ShowParts(RoomBoard b, bool again)
    {
        void Button(Part p, RoomPart part)
        {
            if (win.Shows(part)) ShowAgain(p, win.StateOf(Hit(part)), again);
            else Hide(p);
        }
        Button(star, RoomPart.Favourite);
        Button(reset, RoomPart.Reset);
        Button(extra, RoomPart.Extra);
        Button(expert, RoomPart.Expert);
        Button(findHelper, RoomPart.FindHelper);
        Button(findMember, RoomPart.FindMember);
        Button(solo, RoomPart.Solo);
        Button(search, RoomPart.Search);
        Button(party, RoomPart.Party);
        for (int i = 0; i < tabs.Length; i++)
            if (b.Tabs[i]) ShowAgain(tabs[i], win.StateOf(Hit(RoomPart.Tab, i)), again);
            else Hide(tabs[i]);
    }

    void DrawInfo(RoomBoard b)
    {
        foreach (var l in new[] { banner, info, texts }) l.Clear();
        if (b.Banner.Length > 0) DrawImage(banner, "img://icon:" + b.Banner, InfoAt, 500, 163);
        Ground(info, Info, InfoAt);
        One(texts, Info, "m_title", b.Title, InfoAt);
        One(texts, Info, "m_subTitle", b.SubTitle, InfoAt);
        if (b.ClearCount != null)
        {
            var count = Only(pics, Info, "m_clearCount");
            DrawPicture(texts, count, InfoAt);
            DrawRich(texts, Named(count, TextField), b.ClearCount, InfoAt, shrinks: true);
        }
        DrawRich(texts, Field(Info, "m_findHelperStatus"), b.HelpStatus, InfoAt, shrinks: true);
        Reward("m_rewardIcon1", "m_rewardText1", b.Reward1);
        if (b.SecondReward) Reward("m_rewardIcon2", "m_rewardText2", b.Reward2);
        One(texts, Info, "m_enterStatusText", b.EnterStatus, InfoAt);
        if (b.Cooldown) DrawPicture(texts, Only(pics, Info, "m_cooldownIcon"), InfoAt);
        for (int i = 0; i < b.Marks.Length; i++)
            if (b.Marks[i] is { } mark) DrawPicture(texts, pics.Get(Mark, FrameOf(pics, Mark, mark)), InfoAt + At(14 + 20 * i, 779.5));
        if (b.HelpCoin)
        {
            DrawPicture(texts, Only(pics, Coins, "m_helperCoinIcon"), CoinsAt);
            var t = Field(Coins, "rewardCount");
            var block = BlockOf(t, b.HelpCoins);
            DrawBlock(texts, t, block, CoinsAt);
            var place = pics.PlaceOf(Coins, "m_dungeonHelperIcon") ?? Vector2.Zero;
            DrawPicture(texts, Only(pics, Coins, "m_dungeonHelperIcon"), CoinsAt + At((int) (t.Rect.Position.X + block.Width + 10), 0) - place);
        }
    }

    void Reward(string icon, string field, string text)
    {
        if (text.Length == 0) return;
        DrawPicture(texts, Only(pics, Info, icon), InfoAt);
        One(texts, Info, field, text, InfoAt);
    }

    void DrawSummary(RoomBoard b)
    {
        summary.Clear();
        if (!b.Summary) return;
        Ground(summary, Summary, SummaryAt);
        var gauge = Own(pics, Gauge);
        DrawPicture(summary, gauge, GaugeAt);
        float part = b.SummaryMost > 0 ? Math.Clamp((float) b.SummaryValue / b.SummaryMost, 0, 1) : 0;
        if (part > 0) DrawPicture(summary, pics.Fitted(Gauge, "gauge", 0, GaugeBar * new Vector2(part, 1)), GaugeAt + (pics.PlaceOf(Gauge, "gauge") ?? Vector2.Zero));
        One(summary, Named(gauge, TextField), $"{b.SummaryValue}/{b.SummaryMost}", GaugeAt);
    }

    void DrawContent(RoomBoard b)
    {
        panels.Clear();
        over.Clear();
        for (int i = 0; i < PreviewCells + SeasonCells; i++) SetSlot(i, null, default);
        foreach (var s in win.Sections)
        {
            if (!s.Open) continue;
            var at = At(0, s.PanelY);
            if (HasGround(s.Tab)) DrawPicture(panels, Own(pics, Contents, within: Panels[s.Tab]), at - PlaceOf(s.Tab));
            switch (s.Tab)
            {
                case 0: Html(panels, Description, b.Description, at); break;
                case 1: DrawLimits(b, at); break;
                case 2:
                    for (int i = 0; i < PreviewCells; i++)
                    {
                        var box = win.ContentBoxOf(Hit(RoomPart.Preview, i));
                        DrawPicture(panels, EmptySlot(pics), At(box.X, box.Y));
                        SetSlot(i, b.Preview[i], box);
                    }
                    break;
                case 3: DrawMissions(b, at); break;
                case 4: DrawSeason(b, at); break;
            }
        }
    }

    void DrawLimits(RoomBoard b, Vector2 at)
    {
        if (b.Limits.Length > 0) Html(panels, Limits, b.Limits, at);
        for (int i = 0; i < b.Labels.Count; i++) Html(panels, LimitLine, win.LabelText(i), at + At(14, win.Labels[i]));
        if (b.Condition is not { } c) return;
        var place = win.ContentBoxOf(Hit(RoomPart.Condition));
        DrawPicture(panels, pics.Get(ConditionIcon, FrameOf(pics, ConditionIcon, c.Icon)), At(place.X, place.Y));
        var own = Inner(pics, 1, "m_requireCondition");
        var corner = PlaceOf(1) + (pics.PlaceOf(Contents + "/" + Panels[1], "m_requireCondition") ?? Vector2.Zero);
        DrawRich(panels, Condition, win.ConditionText, At(place.X, place.Y) - corner, middle: true, shrinks: true);
    }

    void DrawMissions(RoomBoard b, Vector2 at)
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

    void DrawSeason(RoomBoard b, Vector2 at)
    {
        for (int i = 0; i < b.SeasonRewards.Count && i < SeasonCells; i++)
        {
            var r = b.SeasonRewards[i];
            var box = win.ContentBoxOf(Hit(RoomPart.Season, i));
            DrawPicture(over, Own(pics, RewardCell, FrameOf(pics, RewardCell, r.Done ? "complete" : "normal")), At(box.X, box.Y));
            SetSlot(PreviewCells + i, win.SlotOf(Hit(RoomPart.Season, i)), box);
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
        foreach (var t in still.Texts) Lines(bubble, t, assets.Str(t.Initial), at, middle: true);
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
        const float Size = 0.6f, Arrow = Size * 0.9f;
        DrawPicture(busy, pics.Get(Busy, 0, Scaled(Size, Size)), icon);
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

    // ---- the open menu ----

    void ShowMenu(bool board)
    {
        ShowAgain(combo, win.StateOf(Hit(RoomPart.Combo)), board);
        bool on = win.Menu;
        if (on && (!menuOn || board))
        {
            menu.Clear();
            var b = win.MenuBox;
            DrawPicture(menu, pics.Stretch(MenuGround, (float) b.W + 2, (float) b.H + 2), At(b.X - 1, b.Y - 1));
        }
        else if (!on && menuOn) menu.Clear();
        int shown = on ? win.Model.Groups.Count : 0;
        for (int i = 0; i < shown; i++)
        {
            if (i == menuRows.Count) menuRows.Add(NewPart(MenuRow, i, DrawMenuRow, NewLayer(false, menu)));
            ShowAgain(menuRows[i], win.StateOf(Hit(RoomPart.MenuRow, i)), board || !menuOn);
        }
        for (int i = shown; i < menuRows.Count; i++) Hide(menuRows[i]);
        menuOn = on;
    }
}
