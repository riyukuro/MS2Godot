using System;
using System.Collections.Generic;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The picture of the dungeon finder (<see cref="FinderWindow"/>): the find buttons, the weekly reward, the level buttons and the
/// list of rooms, with the pictures of the player's own <c>uidungeoncontrolcenter</c>.</summary>
public sealed partial class FinderCanvas : PlacedCanvas
{
    public const string Movie = "uidungeoncontrolcenter";
    const string Dialog = "UIDungeonControlCenter", Of = Dialog + "_", Reward = Of + "reward", Find = Of + "find", LevelPage = Of + "tab_scenario",
        LevelList = Of + "dungeonListPanel_scenario", EventList = Of + "dungeonListPanel_etc", LevelTab = Of + "ButtonScenario", EventTab = Of + "ButtonEtc",
        LevelTabLight = LevelTab + "/@3,40", EventTabLight = EventTab + "/@4,40", Plate = Of + "ButtonBookmark", Yellow = Of + "ButtonA", Red = Of + "ButtonB",
        Setting = Of + "SettingButton", Busy = Find + "/m_progressIcon", BusyArrow = Busy + "/@5,15", BusyPulse = Busy + "/@11,15",
        Scroller = "export_scroll", Detail = "export_btn_minimize_window", Info = "export_btn_info", Text = "$s_dungeon_control_center_";
    const int SelectedFrame = 40;
    static readonly StringName NodeName = "FinderCanvas";
    /// <summary>What a level's ribbon has for its words.</summary>
    const double RibbonRoom = 84;
    static readonly int[] LevelsDrawn = { 1, 50, 60, 70 };
    static readonly string[] Heads = { Of + "TileContainerRecommend", Of + "TileContainerScenario", Of + "TileContainerEtc" };
    static readonly string[] TileOf = { Of + "dungeonTileBig", Of + "dungeonTileSmall", Of + "dungeonTileMedium" };
    static readonly Vector2 RewardAt = new(721, 72), FindAt = new(20, 73), LevelTabAt = new(11, 177), EventTabAt = new(299, 177), LevelPageAt = new(10, 228),
        LevelListAt = new(11, 411), EventListAt = new(11, 229), BusyAt = new(37, 76);
    /// <summary>The sizes of the wide label's and the small sign's own pictures.</summary>
    const double PlateWide = 70, DetailWide = 26, DetailHigh = 27;
    static readonly Transform2D LabelWide = Scaled(100 / PlateWide, 1), DetailSmall = Scaled(20.8 / DetailWide, 21.6 / DetailHigh);
    static readonly Func<string, string, bool> InGround = static (n, c) => n is null or "m_bg" or "m_mainBg" or "ikNode_1" && c != Efc;
    static readonly Func<string, string, bool> NoName = static (n, _) => n == null;
    static readonly Func<string, string, bool> NoNameOrText = static (n, _) => n is null or TextField;

    readonly FinderWindow win;
    readonly FinderWindowHost host;
    public FinderWindow Window => win;

    DrawLayer busy, busyArrow, busyPulse, levelTabLight, eventTabLight, levelLight, list, heads;
    Part levelTab, eventTab;
    readonly List<Part> lobbies = new();
    readonly List<Part>[] tiles = { new(), new(), new() };
    int litTab = -1, litLevel = -1;
    bool? busyMoves;

    public FinderCanvas(FinderWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        (this.host, win) = (host, host.Window);
        Name = NodeName;
    }

    /// <summary>Whether the file shows the reward box's info sign.</summary>
    public static bool HasInfo(NativePictures p) => p.TransformOf(Reward, "m_infoIcon") is { } at && at.X.Length() > 0.1f;

    static string LevelOf(int level) => Of + "DungeonLv" + level;
    /// <summary>The sparks over the chosen button; the first two have none.</summary>
    static string SparksOf(int level) => level >= 60 ? LevelOf(level) + "/@14,59" : null;
    static NativePicture GroundPicture(NativePictures p) => p.Part(Dialog, "ground", InGround, 0, Transform2D.Identity);
    static NativePicture TitlePicture(NativePictures p) => Only(p, Dialog, "m_title");
    static NativePicture CheckPicture(NativePictures p) => Only(p, Reward, "m_complete");
    /// <summary>A main tab without the light that runs over the chosen one, which has a layer of its own.</summary>
    static NativePicture TabPicture(NativePictures p, string tab, int frame) =>
        frame < SelectedFrame ? p.Get(tab, frame) : p.Part(tab, "still", NoNameOrText, frame, Transform2D.Identity, to: tab == LevelTab ? 2 : 3);
    static NativePicture Behind(NativePictures p, string tile, int frame) => p.Part(tile, "ground", NoName, frame, Transform2D.Identity, to: 1);
    static NativePicture InFront(NativePictures p, string tile, int frame) => p.Part(tile, "front", NoName, frame, Transform2D.Identity, from: 3);

    /// <summary>Names every picture of the window, so that they are read ahead off the main thread.</summary>
    public static void Ask(NativePictures p)
    {
        GroundPicture(p);
        TitlePicture(p);
        CheckPicture(p);
        Own(p, Reward);
        Own(p, Find);
        Own(p, LevelPage);
        Own(p, LevelList);
        Own(p, EventList);
        foreach (string tab in new[] { LevelTab, EventTab }) Rests(p, tab, f => TabPicture(p, tab, f));
        p.Sweep(LevelTabLight, stencils: true);
        p.Sweep(EventTabLight, stencils: true);
        foreach (int level in LevelsDrawn)
        {
            Rests(p, LevelOf(level));
            if (SparksOf(level) is { } sparks) p.Sweep(sparks);
        }
        Rests(p, Plate);
        Rests(p, Plate, f => p.Get(Plate, f, LabelWide));
        Rests(p, Yellow);
        Rests(p, Red);
        Rests(p, Setting);
        Rests(p, Detail, f => p.Get(Detail, f, DetailSmall));
        Rests(p, Info);
        p.Get(Busy);
        p.Sweep(BusyArrow);
        p.Sweep(BusyPulse);
        foreach (string head in Heads) Own(p, head);
        foreach (string tile in TileOf) Rests(p, tile, f => { Behind(p, tile, f); InFront(p, tile, f); });
        AskCommon(p, Scroller, 22, 557, 741);
        AskSlots(p); AskSlotLight(p);
    }

    protected override bool Members(string binding, List<(string Name, object Value)> members) => host.Members(binding, members);
    protected override int? LitSlots => OnWindow;
    protected override string BarOf(int list) => Scroller;

    // the tabs with their lights and the list of tiles are drawn by the window's own parts; all else is told as faces
    protected override void Make()
    {
        base.Make();
        (busy, busyArrow, busyPulse) = (NewLayer(), NewLayer(), NewLayer());
        levelTab = NewPart(LevelTab, 0, p => DrawTab(p, LevelTabAt, "tab_scenario"));
        eventTab = NewPart(EventTab, 0, p => DrawTab(p, EventTabAt, "tab_etc"));
        (levelTabLight, eventTabLight) = (MakeLight(LevelTab, LevelTabLight, LevelTabAt), MakeLight(EventTab, EventTabLight, EventTabAt));
        levelLight = NewLayer(true);
        list = NewLayer();
        heads = NewLayer(false, list);
    }

    protected override Face? FaceOf(in Place p)
    {
        var m = win.Model;
        switch ((FinderPart)p.Part)
        {
            case FinderPart.Close: return new(Exit);
            case FinderPart.Bookmark: return new(Plate, Text + "bookmark") { Wide = PlateWide, Wraps = true };
            case FinderPart.Search: return new(Yellow, Text + "find") { Wraps = true };
            case FinderPart.Match: return new(Yellow, Text + "match") { Wraps = true, Off = At(-1, 0) };
            case FinderPart.CancelMatch: return new(Red, Text + "find_cancel") { Wraps = true, Off = At(-1, 0) };
            case FinderPart.Setting: return new(Setting) { Off = At(-1, 0) };
            case FinderPart.Detail: return new(Detail) { Wide = DetailWide, High = DetailHigh };
            case FinderPart.Info: return new(Info);
            case FinderPart.Level when Array.IndexOf(LevelsDrawn, m.Levels[p.Index]) is >= 0 and var i:
                return new(LevelSymbols[i], LevelTexts[i]) { Grows = true, Most = RibbonRoom, Off = LevelAt(p.Index) - At(p.X, p.Y) };
            default: return null;
        }
    }
    static readonly string[] LevelSymbols = Array.ConvertAll(LevelsDrawn, LevelOf), LevelTexts = Array.ConvertAll(LevelsDrawn, static l => Text + "dungeon_select_lv" + l);

    void DrawTab(Part p, Vector2 at, string text)
    {
        var picture = TabPicture(pics, p.Symbol, p.Frame);
        DrawPicture(p.Layer, picture, at);
        One(p.Layer, Named(picture, TextField), assets.Str(Text + text), at);
    }

    /// <summary>The words keep their shape on a button that is made wider.</summary>
    void DrawLabel(Part p, NativePicture picture, Vector2 at, string text)
    {
        DrawPicture(p.Layer, picture, at);
        var field = Named(picture, TextField);
        Lines(p.Layer, field with { Scale = new Vector2(field.Scale.Y, field.Scale.Y) }, assets.Str(Text + text), at);
    }

    static Vector2 LevelAt(int place) => At(338.5 + 233 * place, 335);

    /// <summary>The two big counts are large at every text size: larger ones would run into the lines above and below them.</summary>
    protected override PaintStyle StyleOf(PictureText t) => t.Name is "m_rewardWeekly" or "m_rewardCount" ? t.Style : base.StyleOf(t);

    void DrawLobby(Part p)
    {
        var box = FinderWindow.LobbyBox(win.Layout.Headers[p.Index].Y);
        DrawLabel(p, pics.Get(Plate, p.Frame), At(box.X, box.Y), "dungeon_lobby");
    }

    void DrawTile(Part p, FinderLayout.Tile tile)
    {
        if (win.RoomOf(tile.Index) is not { } room) return;
        var at = At(tile.Box.X, tile.Box.Y);
        // a group's tile has its colours under the pointer and while it is the chosen one; all else on it is black and white
        SetGray(p.Layer, tile.Kind == FinderTile.Medium && p.State is "up" or "down" or "disabled");
        DrawPicture(p.Layer, Behind(pics, p.Symbol, p.Frame), at);
        if (room.Banner.Length > 0) DrawImage(p.Layer, room.Banner, at, tile.Box.W, tile.Box.H);
        DrawPicture(p.Layer, InFront(pics, p.Symbol, p.Frame), at);
        One(p.Layer, p.Symbol, "m_title", room.Title, at);
    }

    /// <summary>Where the reward box's heading ends, 0 without an info sign beside it.</summary>
    internal double RewardHeadEnd { get; private set; }

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, GroundPicture(pics), Vector2.Zero);
        One(back, TitlePicture(pics).Texts[0], assets.Str(Text + "title"), Vector2.Zero);
        Ground(back, Find, FindAt);
        var box = Own(pics, Reward);
        DrawPicture(back, box, RewardAt);
        RewardHeadEnd = 0;
        foreach (var t in box.Texts)
        {
            // the heading in the middle of its field stays clear of the info sign beside it, also in the largest letters
            var sign = FinderWindow.InfoBox;
            double middle = RewardAt.X + t.Rect.GetCenter().X, top = RewardAt.Y + t.Rect.Position.Y;
            bool beside = win.HasInfo && middle < sign.X && RewardAt.X + t.Rect.End.X > sign.X && top < sign.Bottom && top + t.Rect.Size.Y > sign.Y;
            double room = beside ? 2 * (sign.X - middle) - 4 : 0;
            Label(back, t, RewardAt, room);
            if (beside) RewardHeadEnd = middle + WidthOf(t, assets.Str(t.Initial), room) / 2;
        }
        if (win.LevelTab)
        {
            Ground(back, LevelPage, LevelPageAt);
            var head = Field(LevelPage, "m_dungeonSelectTxt");
            Lines(back, head, assets.Str(head.Initial), LevelPageAt);
            Ground(back, LevelList, LevelListAt);
        }
        else Ground(back, EventList, EventListAt);

        var r = win.Model.Reward;
        One(back, Reward, "m_rewardWeekly", r.Weekly, RewardAt);
        One(back, Reward, "m_rewardDaily", r.Daily, RewardAt);
        One(back, Reward, "m_rewardCount", r.Count, RewardAt);
        One(back, Reward, "m_rewardExp", r.Exp, RewardAt);
        One(back, Reward, "m_rewardMeso", r.Meso, RewardAt);
        var slot = FinderWindow.SlotBox;
        NamedSlot(null, At(slot.X, slot.Y), r.Binding.Length > 0 ? r.Binding : null, new((int)FinderPart.Slot), ground: false);
        if (r.Complete) DrawPicture(front, CheckPicture(pics), RewardAt);
    }

    protected override void FillMore(PlacedMarks marks)
    {
        if (!Filled) (litTab, litLevel, busyMoves) = (-1, -1, null);
        bool again = (marks & PlacedMarks.Content) != 0;
        if (again) FillTab();
        ShowAgain(levelTab, LookOf(new((int)FinderPart.LevelTab)), false);
        ShowAgain(eventTab, LookOf(new((int)FinderPart.EventTab)), false);
        FillBusy(win.Model.Matching);
        LightLevel();
        FillList(again || (marks & PlacedMarks.Scrolled) != 0);
    }

    void FillTab()
    {
        RenderingServer.CanvasItemSetCustomRect(list.Id, true, Box(FinderWindow.ListX, win.ListTop, FinderWindow.ListWidth, win.ListView));
        RenderingServer.CanvasItemSetClip(list.Id, true);
        if (litTab == win.Model.Tab) return;
        litTab = win.Model.Tab;
        RenderingServer.CanvasItemSetVisible(levelTabLight.Id, win.LevelTab);
        RenderingServer.CanvasItemSetVisible(eventTabLight.Id, !win.LevelTab);
    }

    /// <summary>A tab's light, where its button has it in the selected look; the renderer plays it.</summary>
    DrawLayer MakeLight(string tab, string light, Vector2 at)
    {
        var l = NewLayer();
        RenderingServer.CanvasItemSetTransform(l.Id, new Transform2D(0, at + LightIn(tab)));
        pics.Sweep(light, stencils: true).Run(this, l);
        return l;
    }

    Vector2 LightIn(string tab)
    {
        foreach (var part in pics.Tracks(tab).Parts)
            if (part.Name == null && part.First == SelectedFrame && part.Depth == (tab == LevelTab ? 3 : 4)) return part.Frames[SelectedFrame].Xf.Origin;
        return default;
    }

    void FillBusy(bool moves)
    {
        if (busyMoves == moves) return;
        busyMoves = moves;
        busy.Clear();
        busyArrow.Clear();
        busyPulse.Clear();
        DrawPicture(busy, pics.Get(Busy), BusyAt);
        if (!moves) return;
        Put(busyArrow, new Transform2D(new Vector2(0.9f, 0), new Vector2(0, 0.9f), BusyAt + new Vector2(5.75f, 3.45f)));
        pics.Sweep(BusyArrow).Draw(busyArrow);
        pics.Sweep(BusyPulse).Draw(busyPulse, BusyAt + new Vector2(20, 24));
    }

    /// <summary>The sparks over the chosen level's button.</summary>
    void LightLevel()
    {
        int place = win.LevelTab && win.Model.Level >= 0 && win.Model.Level < win.Model.Levels.Count ? win.Model.Level : -1, level = place < 0 ? -1 : win.Model.Levels[place];
        if (level == litLevel) return;
        litLevel = level;
        levelLight.Clear();
        if (Array.IndexOf(LevelsDrawn, level) < 0 || SparksOf(level) is not { } sparks) return;
        Put(levelLight, new Transform2D(new Vector2(0.9f, 0), new Vector2(0, 0.9f), LevelAt(place) + new Vector2(level == 60 ? 1 : 2, -6)));
        pics.Sweep(sparks).Draw(levelLight, add: true);
    }

    void FillList(bool again)
    {
        if (again) heads.Clear();
        int shown = 0;
        for (int i = 0; i < win.Layout.Headers.Count; i++)
        {
            var (number, y) = win.Layout.Headers[i];
            var group = win.Model.Groups[number];
            if (again)
            {
                string symbol = Heads[group.Recommended ? 0 : win.LevelTab ? 1 : 2];
                var at = At(FinderWindow.ListX, y);
                Ground(heads, symbol, at);
                One(heads, symbol, "m_title", group.Name, at);
            }
            if (i == lobbies.Count) lobbies.Add(NewPart(Plate, i, DrawLobby, NewLayer(false, list)));
            if (group.HasLobby) ShowAgain(lobbies[i], LookOf(new((int)FinderPart.Lobby, number)), again);
            else Hide(lobbies[i]);
            shown++;
        }
        for (int i = shown; i < lobbies.Count; i++) Hide(lobbies[i]);
        Span<int> used = stackalloc int[tiles.Length];
        foreach (var tile in win.Layout.Tiles)
        {
            int kind = (int)tile.Kind, at = used[kind]++;
            var pool = tiles[kind];
            if (at == pool.Count) pool.Add(NewPart(TileOf[kind], at, p => DrawTile(p, TileAt(kind, p.Index)), NewLayer(false, list)));
            ShowAgain(pool[at], LookOf(new((int)FinderPart.Tile, tile.Index)), again);
        }
        for (int kind = 0; kind < tiles.Length; kind++)
            for (int i = used[kind]; i < tiles[kind].Count; i++) Hide(tiles[kind][i]);
    }

    FinderLayout.Tile TileAt(int kind, int index)
    {
        foreach (var tile in win.Layout.Tiles) if ((int)tile.Kind == kind && index-- == 0) return tile;
        return default;
    }
}
