using System;
using System.Collections.Generic;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The pad's menu bar, drawn from <see cref="NativeGamePadMenu"/> with the clips of the player's own movie file: words and
/// pictures are drawn once, then only their layers move and fade.</summary>
public sealed partial class GamePadMenuCanvas : NativeWindowCanvas
{
    public const string Movie = "uigamepadmenudialog";
    static readonly StringName NodeName = "GamePadMenu";
    const string Root = "UIGamePadMenuDialog", Shade = Root + "/m_bg", Frame = Root + "_group", Button = Root + "_dropdown_group", List = Root + "_list", Entry = Root + "_renderer",
        Inner = "m_button", Tag = "tag", Face = "m_layerBtn/m_layerBtn", Icon = "m_icon", Text = "textField";
    static readonly NoticeFilm.Rules FrameRules = new() { Holes = [Inner, Tag] };
    static readonly NoticeFilm.Rules ButtonRules = new() { States = [Face], Without = ["m_notifyCount", "m_notifyUp", "m_notifyNew", "m_hitArea"], CutsShapes = true };
    static readonly NoticeFilm.Rules EntryRules = new() { Holes = [Icon], Without = [Text, "m_notifyCount", "m_notifyUp", "m_notifyNew", "m_event"] };
    /// <summary>The frames a look begins at: the cursor on a group, a row's looks by their names.</summary>
    const int GroupChosen = 40, FieldDepth = 5;
    static int FirstOf(string look) => look switch { "up" => 0, "disabled" => 30, "selected_up" => 40, _ => 70 };
    /// <summary>The movie puts a row's text this much higher than its field stands in the library.</summary>
    static readonly Vector2 RowTextAt = new(0, -2);
    /// <summary>What a text field keeps free at each side, and the room a caption has between two groups.</summary>
    const float Rim = 2, CaptionRoom = (float)NativeGamePadMenu.Apart - 8;

    sealed class GroupLook
    {
        public DrawLayer Root, Caption;
        public NoticeFilm Frame, Button;
        public NativeGamePadMenu.Group Shown;
    }

    sealed class RowLook
    {
        public DrawLayer Root, Words;
        public NoticeFilm Film;
        public MenuIcon Icon;
        public NativeGamePadMenu.Row Shown;
        public string Look;
    }

    readonly NativeGamePadMenu menu;
    readonly List<GroupLook> groups = [];
    readonly List<RowLook> rows = [];
    DrawLayer shade, bar, list, ground;
    PictureText tag;
    NativeGamePadMenu.Group open;
    float rowGrown = 1, captionSize = 1;

    public GamePadMenuCanvas(NativeGamePadMenu menu, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, menu, assets, art, image, missing)
    {
        this.menu = menu;
        Name = NodeName;
    }

    public static void Ask(NativePictures pics)
    {
        pics.Get(Shade);
        NoticeFilm.Ask(pics, Frame, FrameRules);
        NoticeFilm.Ask(pics, Button, ButtonRules);
        NoticeFilm.Ask(pics, Entry, EntryRules);
        foreach (int f in (ReadOnlySpan<int>)[0, 30, 40]) pics.FieldAt(Entry, FieldDepth, f);
        Only(pics, Frame, Tag);
        pics.Get(List + "/bg");
        MenuIcon.Ask(pics);
    }

    protected override void Make()
    {
        DrawPicture(shade = NewLayer(), pics.Get(Shade), Vector2.Zero);
        bar = NewLayer();
        list = NewLayer(bar);
        ground = NewLayer(list);
        tag = Only(pics, Frame, Tag).Texts[0];
    }

    protected override void Fill()
    {
        if (menu.TakeAnew()) Lay();
        for (int i = 0; i < menu.Groups.Count; i++)
        {
            if (i >= groups.Count) groups.Add(NewGroup());
            var (look, g) = (groups[i], menu.Groups[i]);
            if (look.Shown != g)
            {
                look.Shown = g;
                Put(look.Root, new Transform2D(0, new Vector2((float)NativeGamePadMenu.Left(g), 0)));
                // the later ones lie under the earlier, all under none of the list
                Order(look.Root, 100 - i);
                look.Button.Pose(Face, g.Name);
                WriteCaptions();
            }
            look.Frame.Show(g.Came);
            look.Button.Show(g == menu.Open ? GroupChosen + g.Age : g.Age);
        }
        for (int i = menu.Groups.Count; i < groups.Count; i++) RenderingServer.CanvasItemSetVisible(groups[i].Root.Id, false);
        FillList();
        menu.Drawn();
    }

    /// <summary>The stage has another size, or the letters.</summary>
    void Lay()
    {
        var (w, h) = menu.Stage;
        var size = pics.Get(Shade).Bounds.Size;
        Put(shade, new Transform2D(new Vector2((float)(w + 1) / size.X, 0), new Vector2(0, (float)(h + 1) / size.Y), Vector2.Zero));
        var (x, y) = menu.Bar;
        Put(bar, new Transform2D(0, Vector2.One * (float)menu.Unit, 0, new Vector2((float)x, (float)y)));
        open = null;
        WriteCaptions();
    }

    GroupLook NewGroup()
    {
        var root = NewLayer(bar);
        var frame = new NoticeFilm(this, pics, root, Frame, FrameRules);
        return new() { Root = root, Frame = frame, Button = new(this, pics, frame.Hole(Inner), Button, ButtonRules), Caption = NewLayer(root) };
    }

    // ---- the captions, all in one size

    protected override PaintStyle StyleOf(PictureText t) => t.Name switch
    {
        Tag => t.Style,
        Text => LargeText ? t.Style.Sized(t.Style.Grown * rowGrown) : t.Style,
        _ => base.StyleOf(t),
    };

    protected override bool HasRoom(PictureText t) => true;

    /// <summary>A word that has no room under its picture goes on over the space beside it, and only then the captions get smaller.</summary>
    void WriteCaptions()
    {
        float own = tag.Style.Size, size = own * base.StyleOf(tag).Grown / tag.Style.Grown, room = tag.Rect.Size.X - 2 * Rim;
        double Width(double s, string word) => TextWidth(tag with { Style = tag.Style.Sized((float)s / own) }, word);
        bool wide = false;
        foreach (var g in menu.Groups) wide |= GameMenuCaptions.Fit(g.Caption, size, room, Width) < size;
        if (wide) room = CaptionRoom;
        foreach (var g in menu.Groups) size = (float)GameMenuCaptions.Fit(g.Caption, size, room, Width);
        captionSize = size / own;
        var t = tag with { Style = tag.Style.Sized(captionSize).Wrapped(), Rect = new Rect2(tag.Rect.GetCenter().X - room / 2 - Rim, tag.Rect.Position.Y, room + 2 * Rim, tag.Rect.Size.Y) };
        foreach (var look in groups)
        {
            look.Caption.Clear();
            if (look.Shown is not { Caption.Length: > 0 } g) continue;
            // it stands on the foot of its field
            var block = BlockOf(t, Plain(g.Caption));
            DrawBlock(look.Caption, t, block, new Vector2(0, t.Rect.Size.Y - 2 * Rim - block.Height));
        }
    }

    // ---- the open list

    void FillList()
    {
        if (open != menu.Open)
        {
            open = menu.Open;
            foreach (var r in rows) (r.Shown, r.Look) = (null, null);
            ground.Clear();
            if (open is { Rows.Length: > 0 })
            {
                var size = menu.ListBox(open).Box;
                DrawPicture(ground, pics.Fitted(List, "bg", 0, new Vector2((float)size.W, (float)size.H)), Vector2.Zero);
                var t = pics.FieldAt(Entry, FieldDepth, 0);
                rowGrown = 1;
                if (LargeText) rowGrown = LargestFor(t with { Style = t.Style.Wrapped() }, open.Rows.Length, i => menu.WordsOf(open.Rows[i]), grown => rowGrown = grown);
            }
        }
        int count = open?.Rows.Length ?? 0;
        RenderingServer.CanvasItemSetVisible(list.Id, count > 0);
        if (count == 0) return;
        var (box, alpha) = menu.ListBox(open);
        Put(list, (new Transform2D(0, new Vector2((float)box.X, (float)box.Y)), (float)alpha));
        while (rows.Count < count) rows.Add(NewRow());
        for (int i = 0; i < rows.Count; i++)
        {
            var look = rows[i];
            RenderingServer.CanvasItemSetVisible(look.Root.Id, i < count);
            if (i >= count) continue;
            var r = open.Rows[i];
            if (look.Shown != r)
            {
                look.Shown = r;
                var at = menu.RowBox(open, i);
                Put(look.Root, new Transform2D(0, new Vector2((float)at.X, (float)at.Y)));
                look.Icon.Show(pics, r.Name);
            }
            int first = FirstOf(r.Look);
            look.Film.Show(first + r.Age);
            if (look.Look == r.Look) continue;
            look.Look = r.Look;
            look.Words.Clear();
            var field = pics.FieldAt(Entry, FieldDepth, Math.Min(first, FirstOf("selected_up")));
            DrawAllLines(look.Words, field, menu.WordsOf(r), RowTextAt + (pics.TransformAt(Entry, Text, first)?.Origin ?? Vector2.Zero), centred: true);
        }
    }

    RowLook NewRow()
    {
        var root = NewLayer(list);
        var film = new NoticeFilm(this, pics, root, Entry, EntryRules);
        return new() { Root = root, Film = film, Icon = new(this, film.Hole(Icon)), Words = NewLayer(root) };
    }
}
