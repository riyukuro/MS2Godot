using System;
using System.Linq;
using System.Collections.Generic;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The dungeon search (uidungeonsearchdialog): the two pages with their pictures, the weekly rewards and the map with the buttons of
/// the other contents. A version's picture says how high the window is and whether it shows the rewards.</summary>
public sealed partial class DungeonSearchCanvas : RewardPanelCanvas
{
    public const string Movie = DungeonSearchController.MovieName;
    const string Dialog = "UIDungeonSearch", Map = Dialog + "/m_subPanel", Plate = "UIDungeonSearchLabel";
    const string Page = "UIDungeonSearchMainPanel", PagePicture = Page + "/m_bgImage", Busy = Page + "/m_progressIcon", BusyArrow = Busy + "/@3,0", BusyPulse = Busy + "/@9,0", BusyText = "m_text";
    const string FindButton = "UIDungeonSearchButtonA", CancelButton = "UIDungeonSearchButtonB", SettingButton = "UIDungeonSearchSettingButton";
    /// <summary>The second page's picture in the clip with both.</summary>
    const int RaidPicture = 5;
    /// <summary>How far the picture beside the title reaches over the window.</summary>
    const float IconOver = 9;
    static readonly Vector2 BusyPlace = new(299, 2), PulsePlace = new(20, 24);
    /// <summary>The map's buttons and labels, by their number in the movie.</summary>
    static readonly string[] buttons = [.. new[] { 12, 2, 3, 4, 5, 6, 7, 8, 10, 11, 13, 14 }.Select(static n => $"UIDungeonSearchSubButton{n:00}")];
    static readonly string[] labels = [.. Enumerable.Range(0, DungeonSearchModel.Subs).Select(static i => "m_subLabel" + i)];
    static readonly StringName NodeName = "DungeonSearchCanvas";
    readonly DungeonSearchWindow win;
    readonly DungeonSearchWindowHost host;
    public DungeonSearchWindow Window => win;
    readonly DrawLayer[] busy = new DrawLayer[DungeonSearchModel.Pages], arrow = new DrawLayer[DungeonSearchModel.Pages], pulse = new DrawLayer[DungeonSearchModel.Pages], tells = new DrawLayer[DungeonSearchModel.Pages];
    readonly ShaderMaterial[] fades = new ShaderMaterial[DungeonSearchModel.Pages];
    readonly bool?[] moves = new bool?[DungeonSearchModel.Pages];
    DrawLayer signs;

    public DungeonSearchCanvas(DungeonSearchWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, Dialog, (int)DungeonSearchPart.Slot, host, host.Window, assets, art, image, missing)
    {
        (this.host, win) = (host, host.Window);
        Name = NodeName;
    }

    public static void Ask(NativePictures p)
    {
        AskCommon(p, null, 0);
        Board(p); Frame(p, Dialog); Own(p, Map); Dimmed(p);
        p.Get(PagePicture); p.Get(PagePicture, RaidPicture);
        BusyGround(p); p.Sweep(BusyArrow); p.Sweep(BusyPulse); TellsOf(p); FadeOf(p);
        Rests(p, FindButton); Rests(p, CancelButton); Rests(p, SettingButton);
        for (int i = 0; i < DungeonSearchModel.Subs; i++) { Rests(p, buttons[i]); p.TransformOf(Map, labels[i]); }
        p.Get(Plate);
        if (HasPanel(p, Dialog)) AskPanel(p, Dialog);
    }

    /// <summary>What stands still of the search sign: the arrow with its light and the text over it are clips that move, drawn as such.</summary>
    static NativePicture BusyGround(NativePictures p) => p.Part(Busy, "ground", static (_, _) => true, 0, Transform2D.Identity, to: 2);

    /// <summary>"Searching for a party": the text fades with the light round the arrow, whose clip holds it.</summary>
    static PictureText TellsOf(NativePictures p) => p.Get(BusyPulse + "/" + BusyText).Texts[0];
    static NativeSweep.Part FadeOf(NativePictures p) => p.Tracks(BusyPulse).Parts.Find(static x => x.Name == BusyText);

    /// <summary>The window's ground with the lines between its parts, which all have names here.</summary>
    static NativePicture Board(NativePictures p) => p.Part(Dialog, "board", static (n, _) => n is "m_bg" or "m_mainBg" or "ikNode_1", 0, Transform2D.Identity);
    static NativePicture Dimmed(NativePictures p) => p.Part(Page, "dimmed", static (n, _) => n == "m_progressBg", 0, Transform2D.Identity);
    /// <summary>A name's plate: its width in the movie, the room it leaves beside the name, and the widest it gets.</summary>
    const float PlateWide = 122, PlateRoom = 5, MostPlate = 240;

    /// <summary>The places the running version's picture has.</summary>
    public static DungeonSearchPlaces PlacesOf(NativePictures p)
    {
        var bar = p.BoundsOf(Dialog, "m_dragBar") ?? default;
        double height = p.BoundsOf(Dialog, "m_bg")?.Size.Y ?? 0;
        var close = p.PlaceOf(Dialog, "m_closeButton") ?? Vector2.Zero;
        // The window's picture stands a little over its bar and is a little wider: the movie is centred with that.
        var whole = p.BoundsOf(Dialog, "m_bg") is { } ground ? new Vector2(ground.End.X, ground.End.Y + IconOver) : Vector2.Zero;
        return new(bar.Size.X, height, bar.Size.Y, (whole.X, whole.Y), new(close.X, close.Y, 26, 27),
            HasPanel(p, Dialog) ? PanelOf(p, Dialog, Vector2.Zero, bar.Size.X, height, bar.Size.Y) : null, p.PlaceOf(Dialog, "m_subPanel")?.Y ?? 0);
    }

    protected override PopupRewardPlaces PanelAt => win.At.Reward;
    protected override bool Members(string binding, List<(string Name, object Value)> members) => host.Members(binding, members);

    protected override void Make()
    {
        base.Make();
        signs = NewLayer();
        for (int n = 0; n < busy.Length; n++) (busy[n], arrow[n], pulse[n], tells[n]) = (NewLayer(inside: Back), NewLayer(inside: Back), NewLayer(inside: Back), NewLayer(inside: Back));
    }

    protected override Face? FaceOf(in Place p) => (DungeonSearchPart)p.Part switch
    {
        DungeonSearchPart.Close => new(Exit),
        DungeonSearchPart.Find => new(FindButton, "$s_dungeonSearch_find_button") { Wraps = true },
        DungeonSearchPart.Cancel => new(CancelButton, "$s_dungeonSearch_cancel_button") { Wraps = true },
        DungeonSearchPart.Setting => new(SettingButton),
        DungeonSearchPart.Sub => new(buttons[p.Index]),
        DungeonSearchPart.Info => new(InfoButton),
        DungeonSearchPart.Reset => new(ResetButton, "$s_dungeonSearch_united_reward_reset") { Grows = true },
        _ => null,
    };

    static Vector2 PlaceOfPage(int n) => At(DungeonSearchWindow.PageX(n), DungeonSearchWindow.PageY);

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var m = win.Model;
        DrawPicture(back, Board(pics), Vector2.Zero);
        DrawPicture(back, Frame(pics, Dialog), Vector2.Zero);
        One(back, Dialog, "m_title", Words("$s_dungeonSearch_title"), Vector2.Zero);
        for (int n = 0; n < DungeonSearchModel.Pages; n++)
        {
            var (p, at) = (m.PageOf(n), PlaceOfPage(n));
            DrawPicture(back, pics.Get(PagePicture, n == 0 ? 0 : RaidPicture), at);
            Lines(back, Field(Page, "m_title"), p.Title ?? "", at, middle: true);
            if (!p.Searching) continue;
            DrawPicture(back, Dimmed(pics), at);
        }
        DrawPanel(m.Reward, back, front);
        var map = At(DungeonSearchWindow.SubX, win.At.SubY);
        DrawPicture(back, Own(pics, Map), map);
        signs.Clear();
        for (int i = 0; i < DungeonSearchModel.Subs; i++)
        {
            if (!m.HasSub(i)) continue;
            DrawSign(i, map);
        }
    }

    /// <summary>The plate grows both ways from the middle it has in the picture, the name keeps its distance to both ends (Label.alignForAutoSize).</summary>
    void DrawSign(int i, Vector2 map)
    {
        var place = pics.TransformOf(Map, labels[i]) ?? Transform2D.Identity;
        var t = Named(pics.Get(Plate), TextField);
        string s = Words(DungeonSearchWindow.SubKey(i));
        float around = PlateWide - t.Rect.Size.X, need = TextWidth(t, s) + around + PlateRoom;
        float wide = Math.Min(MathF.Ceiling(need), MostPlate);
        var at = map + new Vector2(place.Origin.X + (PlateWide * place.X.X - wide) / 2, place.Origin.Y);
        DrawPicture(signs, pics.Stretch(Plate, wide, pics.Get(Plate).Bounds.Size.Y), at);
        One(signs, Wide(t, t.Rect.Position.X, wide - around), s, at);
    }

    protected override void FillMore(PlacedMarks marks)
    {
        if (!Filled) Array.Clear(moves);
        base.FillMore(marks);
        for (int n = 0; n < moves.Length; n++) FillBusy(n, win.Model.PageOf(n).Searching);
    }

    void FillBusy(int n, bool searching)
    {
        if (moves[n] == searching) return;
        moves[n] = searching;
        busy[n].Clear(); arrow[n].Clear(); pulse[n].Clear(); tells[n].Clear();
        if (!searching) return;
        var at = PlaceOfPage(n) + BusyPlace;
        DrawPicture(busy[n], BusyGround(pics), at);
        Put(arrow[n], new Transform2D(new Vector2(0.9f, 0), new Vector2(0, 0.9f), at + new Vector2(5.75f, 3.45f)));
        pics.Sweep(BusyArrow).Draw(arrow[n]);
        pics.Sweep(BusyPulse).Draw(pulse[n], at + PulsePlace);
        var fade = FadeOf(pics);
        fades[n] ??= NativeSweep.Breathe(tells[n], fade);
        DrawAllLines(tells[n], TellsOf(pics), Words("$s_dungeonSearch_progress_message"), at + PulsePlace + fade.Frames[0].Xf.Origin);
    }
}
