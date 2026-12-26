using System;
using System.Collections.Generic;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The picture of the dungeon finder (<see cref="FinderWindow"/>): the find buttons, the weekly reward, the level buttons and the
/// list of rooms, with the pictures of the player's own <c>uidungeoncontrolcenter</c>.</summary>
public sealed partial class FinderCanvas : PlainCanvas
{
    public const string Movie = "uidungeoncontrolcenter";
    const string Dialog = "UIDungeonControlCenter", Of = Dialog + "_", Reward = Of + "reward", Find = Of + "find", LevelPage = Of + "tab_scenario",
        LevelList = Of + "dungeonListPanel_scenario", EventList = Of + "dungeonListPanel_etc", LevelTab = Of + "ButtonScenario", EventTab = Of + "ButtonEtc",
        LevelTabLight = LevelTab + "/@3,40", EventTabLight = EventTab + "/@4,40", Plate = Of + "ButtonBookmark", Yellow = Of + "ButtonA", Red = Of + "ButtonB",
        Setting = Of + "SettingButton", Busy = Find + "/m_progressIcon", BusyArrow = Busy + "/@5,15", BusyPulse = Busy + "/@11,15",
        Detail = "export_btn_minimize_window", Info = "export_btn_info", Text = "$s_dungeon_control_center_";
    const int SelectedFrame = 40;
    static readonly StringName NodeName = "FinderCanvas";
    /// <summary>What a level's ribbon has for its words.</summary>
    const double RibbonRoom = 84;
    static readonly int[] LevelsDrawn = { 1, 50, 60, 70 };
    static readonly string[] Heads = { Of + "TileContainerRecommend", Of + "TileContainerScenario", Of + "TileContainerEtc" };
    static readonly string[] TileOf = { Of + "dungeonTileBig", Of + "dungeonTileSmall", Of + "dungeonTileMedium" };
    static readonly Vector2 RewardAt = new(721, 72), FindAt = new(20, 73), LevelTabAt = new(11, 177), EventTabAt = new(299, 177), LevelPageAt = new(10, 228),
        LevelListAt = new(11, 411), EventListAt = new(11, 229), BusyAt = new(37, 76);
    static readonly Transform2D LabelWide = Scaled(100 / 70.0, 1), DetailSmall = Scaled(0.8, 0.8);
    static readonly Func<string, string, bool> InGround = static (n, c) => n is null or "m_bg" or "m_mainBg" or "ikNode_1" && c != Efc;
    static readonly Func<string, string, bool> NoName = static (n, _) => n == null;
    static readonly Func<string, string, bool> NoNameOrText = static (n, _) => n is null or TextField;

    readonly FinderWindow win;
    readonly FinderWindowHost host;
    public FinderWindow Window => win;

    DrawLayer back, page, texts, busy, busyArrow, busyPulse, levelTabLight, eventTabLight, levelLight, check, list, heads;
    Part levelTab, eventTab, bookmark, search, match, cancel, setting, detail, info;
    readonly Part[] levels = new Part[LevelsDrawn.Length];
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
    static NativePicture Under(NativePictures p, string tile, int frame) => p.Part(tile, "ground", NoName, frame, Transform2D.Identity, to: 1);
    static NativePicture Over(NativePictures p, string tile, int frame) => p.Part(tile, "front", NoName, frame, Transform2D.Identity, from: 3);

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
        foreach (string tile in TileOf) Rests(p, tile, f => { Under(p, tile, f); Over(p, tile, f); });
        AskClose(p);
        AskBar(p);
        AskSlots(p);
    }

    protected override bool Members(string binding, List<(string Name, object Value)> members) => host.Members(binding, members);
    protected override (int, ChatRect) Lit => win.Hover is { Part: (int)FinderPart.Slot } ? (0, FinderWindow.SlotBox) : (-1, default);

    protected override void Make()
    {
        (back, page, texts) = (NewLayer(), NewLayer(), NewLayer());
        (busy, busyArrow, busyPulse) = (NewLayer(), NewLayer(), NewLayer());
        levelTab = NewPart(LevelTab, 0, p => DrawTab(p, LevelTabAt, "tab_scenario"));
        eventTab = NewPart(EventTab, 0, p => DrawTab(p, EventTabAt, "tab_etc"));
        (levelTabLight, eventTabLight) = (MakeLight(LevelTab, LevelTabLight, LevelTabAt), MakeLight(EventTab, EventTabLight, EventTabAt));
        bookmark = NewPart(Plate, 0, p => DrawLabel(p, pics.Get(Plate, p.Frame, LabelWide), At(1261, 187), "bookmark"));
        search = NewPart(Yellow, 0, p => DrawFind(p, At(133, 88), "find"));
        match = NewPart(Yellow, 1, p => DrawFind(p, At(376, 88), "match"));
        cancel = NewPart(Red, 0, p => DrawFind(p, At(376, 88), "find_cancel"));
        setting = NewPart(Setting, 0, p => DrawPicture(p.Layer, pics.Get(Setting, p.Frame), At(619, 88)));
        detail = NewPart(Detail, 0, p => DrawPicture(p.Layer, pics.Get(Detail, p.Frame, DetailSmall), At(1331, 76)));
        info = NewPart(Info, 0, p => DrawPicture(p.Layer, pics.Get(Info, p.Frame), At(904, 77)));
        for (int i = 0; i < levels.Length; i++) levels[i] = NewPart(LevelOf(LevelsDrawn[i]), i, DrawLevel);
        levelLight = NewLayer(true);
        MakeSlots(1);
        check = NewLayer();
        list = NewLayer();
        heads = NewLayer(false, list);
        MakeBar();
        MakeClose(1336, 16);
    }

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

    void DrawFind(Part p, Vector2 at, string text)
    {
        var picture = pics.Get(p.Symbol, p.Frame);
        DrawPicture(p.Layer, picture, at);
        Lines(p.Layer, Named(picture, TextField), assets.Str(Text + text), at);
    }

    /// <summary>The place of a level's button in the row, −1 when the row has none.</summary>
    int PlaceOf(int drawn)
    {
        for (int i = 0; i < win.Model.Levels.Count; i++) if (win.Model.Levels[i] == LevelsDrawn[drawn]) return i;
        return -1;
    }

    static Vector2 LevelAt(int place) => At(338.5 + 233 * place, 335);

    void DrawLevel(Part p)
    {
        var (at, picture) = (LevelAt(PlaceOf(p.Index)), pics.Get(p.Symbol, p.Frame));
        DrawPicture(p.Layer, picture, at);
        One(p.Layer, Named(picture, TextField), assets.Str(Text + "dungeon_select_lv" + LevelsDrawn[p.Index]), at, RibbonRoom);
    }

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
        DrawPicture(p.Layer, Under(pics, p.Symbol, p.Frame), at);
        if (room.Banner.Length > 0) DrawImage(p.Layer, room.Banner, at, tile.Box.W, tile.Box.H);
        DrawPicture(p.Layer, Over(pics, p.Symbol, p.Frame), at);
        One(p.Layer, p.Symbol, "m_title", room.Title, at);
    }

    protected override void Fill()
    {
        var d = win.TakeDirty();
        var m = win.Model;
        if (!Filled)
        {
            d = PlainDirty.All;
            (litTab, litLevel, busyMoves) = (-1, -1, null);
            DrawPicture(back, GroundPicture(pics), Vector2.Zero);
            One(back, TitlePicture(pics).Texts[0], assets.Str(Text + "title"), Vector2.Zero);
            Ground(back, Find, FindAt);
            Ground(back, Reward, RewardAt);
        }
        bool rows = (d & PlainDirty.Rows) != 0;
        if (rows) FillPage();
        if ((d & PlainDirty.Values) != 0) FillReward(m.Reward);
        ShowAgain(levelTab, win.StateOf(new((int)FinderPart.LevelTab)), false);
        ShowAgain(eventTab, win.StateOf(new((int)FinderPart.EventTab)), false);
        ShowAgain(bookmark, win.StateOf(new((int)FinderPart.Bookmark)), false);
        ShowAgain(search, win.StateOf(new((int)FinderPart.Search)), false);
        if (m.Matching) { Hide(match); ShowAgain(cancel, win.StateOf(new((int)FinderPart.CancelMatch)), false); }
        else { Hide(cancel); ShowAgain(match, win.StateOf(new((int)FinderPart.Match)), false); }
        ShowAgain(setting, win.StateOf(new((int)FinderPart.Setting)), false);
        ShowAgain(detail, win.StateOf(new((int)FinderPart.Detail)), false);
        if (win.HasInfo) ShowAgain(info, win.StateOf(new((int)FinderPart.Info)), false);
        FillBusy(m.Matching);
        FillLevels(rows);
        FillList(rows);
        ShowBar(rows);
        ShowClose();
        LightSlot();
    }

    void FillPage()
    {
        page.Clear();
        if (win.LevelTab)
        {
            Ground(page, LevelPage, LevelPageAt);
            var head = Field(LevelPage, "m_dungeonSelectTxt");
            Lines(page, head, assets.Str(head.Initial), LevelPageAt);
            Ground(page, LevelList, LevelListAt);
        }
        else Ground(page, EventList, EventListAt);
        RenderingServer.CanvasItemSetCustomRect(list.Id, true, new Rect2((float)FinderWindow.ListX, (float)win.ListTop, 1325.1f, (float)win.ListView));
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

    void FillReward(FinderReward r)
    {
        texts.Clear();
        One(texts, Reward, "m_rewardWeekly", r.Weekly, RewardAt);
        One(texts, Reward, "m_rewardDaily", r.Daily, RewardAt);
        One(texts, Reward, "m_rewardCount", r.Count, RewardAt);
        One(texts, Reward, "m_rewardExp", r.Exp, RewardAt);
        One(texts, Reward, "m_rewardMeso", r.Meso, RewardAt);
        SetSlot(0, r.Binding.Length > 0 ? r.Binding : null, FinderWindow.SlotBox);
        check.Clear();
        if (r.Complete) DrawPicture(check, CheckPicture(pics), RewardAt);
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

    void FillLevels(bool again)
    {
        int chosen = -1;
        for (int i = 0; i < levels.Length; i++)
        {
            int place = win.LevelTab ? PlaceOf(i) : -1;
            if (place < 0) { Hide(levels[i]); continue; }
            ShowAgain(levels[i], win.StateOf(new((int)FinderPart.Level, place)), again);
            if (place == win.Model.Level) chosen = i;
        }
        if (chosen == litLevel) return;
        litLevel = chosen;
        levelLight.Clear();
        if (chosen < 0 || SparksOf(LevelsDrawn[chosen]) is not { } sparks) return;
        Put(levelLight, new Transform2D(new Vector2(0.9f, 0), new Vector2(0, 0.9f), LevelAt(PlaceOf(chosen)) + new Vector2(LevelsDrawn[chosen] == 60 ? 1 : 2, -6)));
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
            if (group.HasLobby) ShowAgain(lobbies[i], win.StateOf(new((int)FinderPart.Lobby, number)), again);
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
            ShowAgain(pool[at], win.StateOf(new((int)FinderPart.Tile, tile.Index)), again);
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
