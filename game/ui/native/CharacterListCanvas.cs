using System.Globalization;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The character list drawn natively: the picture of <see cref="CharacterListWindow"/>.</summary>
public sealed partial class CharacterListCanvas : PlacedCanvas
{
    public const string Movie = "uicharacterlistdialog";
    const string Dialog = "charlist_dialog", Row = "charlist_renderer_char", Empty = "charlist_renderer_empty", RowButton = "charlist_btn_delete";
    const string Bar = "export_scroll", UpArrow = "export_scroll_btn_up", DownArrow = "export_scroll_btn_down", MoveGround = "export_bg_06";
    const string StartButton = "export_btn_lobby_main", DeleteButton = "charlist_btn_del", ServersButton = "charlist_btn_ch_sever", Corner = "export_icon_btn_lobby";
    const string ExitIcon = "export_lobbyicon_exit", OptionIcon = "export_lobbyicon_option", RegionIcon = "export_lobbyicon_prev", BurningButton = "btn_Event_burning", BurningSign = "burning_levelup_event_icon", HealthPicture = "health_game_cn";
    const string Job = "export_job_icon_characterlist_normal", JobPicked = "export_job_icon_characterlist_select";
    /// <summary>The frames of a portrait's ground: usual, may not be picked, picked.</summary>
    const int Usual = 0, Off = 10, Picked = 20;
    static readonly StringName NodeName = "CharacterListCanvas";

    readonly CharacterListWindow win;
    DrawLayer ground, light;
    bool lit;
    readonly CharacterListView view;

    public CharacterListCanvas(CharacterListWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        view = win.View;
        Name = NodeName;
    }

    // ---- the pictures

    static readonly Func<string, string, bool> rowGround = static (n, _) => n is null or "m_bg";
    static readonly Func<string, string, bool> rowTexts = static (n, _) => n is "m_name" or "m_levelJob" or "m_date" or "m_pos";
    static readonly Func<string, string, bool> unnamed = static (n, _) => n is null;
    static readonly Func<string, string, bool> burningFace = static (n, _) => n is null or TextField;
    static readonly Func<string, string, bool> titleLines = static (n, cls) => n is null && cls is null;
    static readonly Transform2D moveSize = Scaled(0.621, 1.164);

    static NativePicture Panel(NativePictures p) => p.Fitted(p.ClassOf(Dialog, "m_content") ?? "", "m_bg", 0, At(CharacterListWindow.PanelWidth, CharacterListWindow.PanelHeight));
    static NativePicture Ground(NativePictures p, string row, string state) => p.Part(row, "ground", rowGround, p.State(row, state).End, Transform2D.Identity);
    static NativePicture Texts(NativePictures p, bool picked) => p.Part(Row, "texts", rowTexts, picked ? p.State(Row, "selected_up").End : 0, Transform2D.Identity);
    static NativePicture EmptyText(NativePictures p, string state) => p.Part(Empty, TextField, static (n, _) => n is TextField, p.State(Empty, state).End, Transform2D.Identity);
    static NativePicture Lock(NativePictures p) => ChildAt(p, Empty, "m_lockIcon", 0);
    static string Wait(NativePictures p) => p.ClassOf(Row, "m_delete") ?? "";
    static NativePicture WaitGround(NativePictures p) => p.Part(Wait(p), "ground", unnamed, 0, Transform2D.Identity);
    static NativePicture TitleLines(NativePictures p) { string t = Title(p); return p.Part(t, "lines", titleLines, p.State(t, "popup").End, Transform2D.Identity, to: 2); }
    static string Title(NativePictures p) => p.ClassOf(Dialog, "m_title") ?? "";
    static NativePicture TitleText(NativePictures p) { string t = Title(p); return p.Part(t, TextField, static (n, _) => n is null or TextField, p.State(t, "popup").End, Transform2D.Identity, from: 3); }
    static NativePicture ServerText(NativePictures p) => Only(p, p.ClassOf(Dialog, "m_content") ?? "", "m_serverName");

    static readonly string[] rowStates = ["up", "over", "disabled", "selected_up", "selected_over"];

    public static void Ask(NativePictures p)
    {
        Panel(p); p.Sweep(Light(p)); TitleLines(p); TitleText(p); ServerText(p);
        foreach (string s in rowStates) { Ground(p, Row, s); Ground(p, Empty, s); EmptyText(p, s); }
        Texts(p, false); Texts(p, true); Lock(p); WaitGround(p); Only(p, Wait(p), "m_label");
        foreach (int f in new[] { Usual, Off, Picked }) ChildAt(p, Row, "m_profileBg", f);
        foreach (string s in new[] { Job, JobPicked }) foreach (int f in p.Timeline(s).Labels.Values) p.Get(s, f);
        foreach (string s in new[] { ExitIcon, OptionIcon, RegionIcon }) p.Get(s);     // the burning sign is a whole image: only its texture tells the size
        p.Get(MoveGround, 0, moveSize);
        foreach (string s in new[] { UpArrow, DownArrow, StartButton, DeleteButton, ServersButton, Corner, RowButton }) Rests(p, s);
        Rests(p, BurningButton, f => p.Part(BurningButton, "face", burningFace, f, Transform2D.Identity));
        if (p.Has(HealthPicture)) p.Get(HealthPicture);
        Rests(p, Bar + "/upArrow"); Rests(p, Bar + "/downArrow"); Rests(p, Bar + "/thumb");
        p.Fitted(Bar, "track", 0, At(CharacterListWindow.BarWide, CharacterListWindow.BarTrack));
    }

    /// <summary>The point of the screen at the middle of a row, for scripted clicks; null while it is scrolled out.</summary>
    internal Vector2? RowPoint(int row)
    {
        var l = win.List;
        if (row < l.First || row >= l.End) return null;
        return GetGlobalTransformWithCanvas() * At(l.X + l.Width / 2, l.YOf(row) + CharacterListWindow.RowHeight / 2.0);
    }

    /// <summary>The point of the screen on the picked row's arrow, for scripted clicks; null where it cannot be pressed.</summary>
    internal Vector2? ArrowPoint(bool down) => win.PlaceOf(new((int)(down ? CharacterListSpot.MoveDown : CharacterListSpot.MoveUp), 0)) is { Off: false } p
        ? GetGlobalTransformWithCanvas() * At(p.X + p.Width / 2, p.Y + p.Height / 2) : null;

    protected override string BarOf(int list) => Bar;
    protected override bool HasLight => false;

    // ---- the panel

    protected override void Make()
    {
        ground = NewLayer(); light = NewLayer(true);
        base.Make();
    }

    static string Light(NativePictures p) => (p.ClassOf(Dialog, "m_content") ?? "") + "/m_eff";

    static readonly Color half = new(1, 1, 1, 0.5f), sign = new(1, 1, 1, 0.75f);

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        ground.Clear();
        DrawPicture(ground, Panel(pics), Vector2.Zero);
        if (!lit) pics.Sweep(Light(pics)).Draw(light);
        lit = true;
        var title = At(42, 96);
        DrawPicture(back, TitleLines(pics), title, add: true);
        DrawText(back, Named(TitleText(pics), TextField), assets.Str("$s_charselect_title"), title);
        DrawServer(back);
        if (win.MoveAt is { } y) pics.Get(MoveGround, 0, moveSize).Draw(front.Id, At(CharacterListWindow.ListX - 38, y + 14), half);
        for (int i = 0; i < win.Corners; i++)
        {
            var (x, top) = win.Corner(i);
            pics.Get(i switch { 0 => ExitIcon, 1 => OptionIcon, _ => RegionIcon }).Draw(Over.Id, At(x, top) + CornerAt + At(24, 12), sign);
        }
        if (view.Health && pics.Has(HealthPicture)) DrawPicture(back, pics.Get(HealthPicture), At(win.HealthAt.X, win.HealthAt.Y));
    }

    const float ServerSize = 40;
    /// <summary>The sign of the server's load and its name with the channel's, a line with markup, under the title.</summary>
    void DrawServer(DrawLayer back)
    {
        var t = Named(ServerText(pics), "m_serverName");
        if (view.ServerIcon.Length > 0) GroundIcon(new Rect2((float)CharacterListWindow.ListX + 3, t.Rect.GetCenter().Y - ServerSize / 2 - 2, ServerSize, ServerSize), view.ServerIcon);
        float wide = (float)(CharacterListWindow.ListX + CharacterListWindow.RowWidth) - t.Rect.Position.X;
        DrawRich(back, t with { Rect = new Rect2(t.Rect.Position, wide, t.Rect.Size.Y) }, view.Server, new Vector2(0, 3), shrinks: true);
    }

    static readonly Vector2 StartAt = new(-6, -5);
    /// <summary>Where a corner button's symbol begins, seen from its place.</summary>
    static readonly Vector2 CornerAt = new(-3, -2);

    protected override Face? FaceOf(in Place p) => (CharacterListSpot)p.Part switch
    {
        CharacterListSpot.Start => new(StartButton, win.StartWord) { Off = StartAt },
        CharacterListSpot.Delete => new(DeleteButton),
        CharacterListSpot.ServerList => new(ServersButton),
        CharacterListSpot.MoveUp => new(UpArrow),
        CharacterListSpot.MoveDown => new(DownArrow),
        CharacterListSpot.FinalDelete => new(RowButton, "$s_charselect_final_delete"),
        CharacterListSpot.Restore => new(RowButton, "$s_charselect_revival_char"),
        CharacterListSpot.CancelDelete => new(RowButton, "$s_charselect_cancle_delete"),
        CharacterListSpot.Exit => new(Corner, "$s_serverlist_exit") { Off = CornerAt, Middle = true },
        CharacterListSpot.Option => new(Corner, "$s_serverlist_option") { Off = CornerAt, Middle = true },
        CharacterListSpot.RegionList => new(Corner, "$s_regionlist_prev") { Off = CornerAt, Middle = true },
        CharacterListSpot.Burning => new(BurningButton, "$s_burning_levelup_event_desc_btn") { Part = burningFace, Off = At(-2.1, -3.15) },
        _ => null,
    };

    // ---- the rows

    static readonly Rect2 portrait = Box(10, 11, 50, 50);
    static readonly Vector2 jobAt = new(67, 35), burningAt = new(37, 6), waitAt = new(4, 4);

    protected override void DrawRow(int list, int index, RowView v)
    {
        bool picked = view.Picked == index, over = win.RowUnder == index;
        if (!view.IsCharacter(index)) { DrawEmpty(index, v, picked, over); return; }
        var r = view.Rows[index];
        bool waits = r.Delete != CharacterDelete.None;
        DrawPicture(v.Under, Ground(pics, Row, waits ? "disabled" : picked ? over ? "selected_over" : "selected_up" : over ? "over" : "up"), Vector2.Zero);
        DrawPicture(v.Under, ChildAt(pics, Row, "m_profileBg", waits ? Off : picked ? Picked : Usual), Vector2.Zero);
        var texts = Texts(pics, picked);
        Line("m_name", r.Name); Line("m_levelJob", r.LevelJob); Line("m_date", r.Date); Line("m_pos", r.Place);
        string signs = picked ? JobPicked : Job;
        if (pics.Timeline(signs).Labels.TryGetValue("_" + r.Job.ToString(CultureInfo.InvariantCulture), out int f)) DrawPicture(v.Under, pics.Get(signs, f), jobAt);
        if (!string.IsNullOrEmpty(r.Picture)) RowIcon(v, portrait, r.Picture, waits ? dimmed : null);
        if (r.Burning) DrawPicture(waits ? v.Under : v.Over, pics.Get(BurningSign), burningAt);
        if (!waits) return;
        DrawPicture(v.Under, WaitGround(pics), waitAt);
        DrawWrapped(v.Over, Named(Only(pics, Wait(pics), "m_label"), "m_label"), r.Delete == CharacterDelete.Ready ? assets.Str("$s_charselect_enable_delete") : r.Wait, waitAt);

        void Line(string name, string s) { var t = Named(texts, name); DrawTextWithin(v.Under, t, s ?? "", Vector2.Zero, t.Rect.Size.X - 4); }
    }

    /// <summary>A portrait under the dark ground of a character that waits for its deletion: the ground lies under all portraits here.</summary>
    static readonly Color dimmed = new(0.4f, 0.4f, 0.4f);

    void DrawEmpty(int index, RowView v, bool picked, bool over)
    {
        bool locked = view.IsLocked(index);
        string state = locked ? "disabled" : picked ? over ? "selected_over" : "selected_up" : over ? "over" : "up";
        DrawPicture(v.Under, Ground(pics, Empty, state), Vector2.Zero);
        if (locked) { DrawPicture(v.Under, Lock(pics), Vector2.Zero); return; }
        var t = Named(EmptyText(pics, state), TextField);
        DrawTextWithin(v.Under, t, assets.Str("$s_charselect_create_newchar"), Vector2.Zero, t.Rect.Size.X - 4, middle: true);
    }
}
