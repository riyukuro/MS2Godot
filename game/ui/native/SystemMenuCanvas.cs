using Godot;
using Ms2.Ui.Hud;
using Dirty = Ms2.Ui.Hud.SystemMenuState.Dirty;

namespace Ms2Godot.Ui.Native;

/// <summary>The Esc menu drawn natively: the picture of <see cref="SystemMenuWindowHost"/>'s window (<see cref="NativeWindowCanvas"/>).</summary>
public sealed partial class SystemMenuCanvas : NativeWindowCanvas
{
    public const string Movie = "uisystemmenudialog";
    const string Dialog = "SystemMenuDialog", Panel = Dialog + "/m_bg", Line = Dialog + "/m_graphic", RedCircle = "m_redCircle", TextField = "textField";
    const string DropDown = "export_dropdown_ani", ListGround = "export_scrollinglist_black", ListRow = "export_renderer_dropdown", Bar = "export_scroll";
    const string BarUp = Bar + "/upArrow", BarDown = Bar + "/downArrow", BarThumb = Bar + "/thumb", BarTrack = "track";
    /// <summary>The panel and the title lie under the first of the lines.</summary>
    const int GroundsTo = 4, MostLines = 7;
    static readonly StringName NodeName = "SystemMenuCanvas";

    readonly SystemMenuWindow win;
    readonly Part[] lines = new Part[MostLines], rows = new Part[SystemMenuWindow.MostRows];
    readonly DrawLayer[] lights = new DrawLayer[MostLines];
    DrawLayer back, list;
    Part box, up, down, thumb;

    public SystemMenuCanvas(SystemMenuWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        Name = NodeName;
    }

    static Vector2 At(double x, double y) => new((float)x, (float)y);
    static Vector2 At((double X, double Y, double Width, double Height) box) => At(box.X, box.Y);
    static Transform2D Scaled(double x, double y) => new(new Vector2((float)x, 0), new Vector2(0, (float)y), Vector2.Zero);
    /// <summary>The box is twice as wide as its picture: its arrow keeps its size at the right end, its words start twice as far in.</summary>
    static readonly Transform2D BoxSize = Scaled(SystemMenuWindow.BoxWidth / 90, 1);
    const float BoxTextX = 10, BoxArrow = 34, RowTextX = 9;
    static Transform2D RowSize(double width) => Scaled(width / 171, 1);
    static Transform2D ListSize(double height) => Scaled(SystemMenuWindow.BoxWidth / 20, height / 20);

    // ---- the pictures

    static NativePicture Ground(NativePictures p, double height) => p.Stretch(Panel, (float)SystemMenuWindow.Width, (float)height);
    static NativePicture Title(NativePictures p) => p.Part(Dialog, "title", static (name, _) => string.IsNullOrEmpty(name), 0, Transform2D.Identity, to: GroundsTo);
    /// <summary>A line without its mark for something new, which is there in every state.</summary>
    static NativePicture LineOf(NativePictures p, int frame) => p.Part(Line, "line", static (name, _) => name != RedCircle, frame, Transform2D.Identity);
    static NativePicture Track(NativePictures p) => p.Fitted(Bar, BarTrack, 0, At(SystemMenuWindow.BarWidth, SystemMenuWindow.MostRows * SystemMenuWindow.RowHeight - 2 * SystemMenuWindow.ArrowHeight));

    /// <summary>Everything the menu can show.</summary>
    public static void Ask(NativePictures p)
    {
        Ground(p, SystemMenuWindow.WholeHeight);
        Ground(p, SystemMenuWindow.WholeHeight - SystemMenuWindow.Pitch);
        Title(p);
        Rests(p, Line, f => LineOf(p, f));
        if (p.PlaceOf(Line, RedCircle) != null) Only(p, Line, RedCircle);
        foreach (string s in new[] { BarUp, BarDown, BarThumb }) Rests(p, s);
        Rests(p, DropDown, f => { p.Get(DropDown, f, BoxSize); p.Get(DropDown, f); });
        Rests(p, ListRow, f => { p.Get(ListRow, f, RowSize(SystemMenuWindow.BarX - SystemMenuWindow.RowX)); p.Get(ListRow, f); });
        p.Get(ListGround, 0, ListSize(SystemMenuWindow.MostRows * SystemMenuWindow.RowHeight + 2));
        Track(p);
    }

    PictureText Named(NativePicture p, string name)
    {
        foreach (var t in p.Texts) if (t.Name == name) return t;
        pics.Fail("no text field " + name);
        return new PictureText(name, new Rect2(0, 0, 1, 1), default, Vector2.One, new PaintStyle(null, null), "");
    }

    // ---- layers, from the back to the front

    protected override void Make()
    {
        back = NewLayer();
        for (int i = 0; i < MostLines; i++)
        {
            lines[i] = NewPart(Line, i, DrawLine);
            lights[i] = NewLayer(true);
        }
        box = NewPart(DropDown, 0, DrawBox);
        list = NewLayer();
        for (int i = 0; i < rows.Length; i++) rows[i] = NewPart(ListRow, i, DrawRow);
        up = NewPart(BarUp, 0, p => DrawPicture(p.Layer, pics.Get(BarUp, p.Frame), At(win.Scroll.X, win.Scroll.Y)));
        down = NewPart(BarDown, 0, p => DrawPicture(p.Layer, pics.Get(BarDown, p.Frame), At(win.Scroll.X, win.Scroll.Y + win.Scroll.Arrow + win.Scroll.Track)));
        thumb = NewPart(BarThumb, 0, DrawThumb);
    }

    string StateOf(SystemMenuSpot part, int index = 0)
    {
        var hit = new SystemMenuHit(part, index);
        // a thumb that is held stays down wherever the mouse goes
        return win.Pressed == hit && (win.Hover == hit || part == SystemMenuSpot.ListThumb) ? "down" : win.Hover == hit ? "over" : "up";
    }

    protected override void Fill()
    {
        var d = win.TakeDirty();
        if ((d & Dirty.Panel) != 0) DrawBack();
        if ((d & (Dirty.Panel | Dirty.Entries)) != 0) ShowLines((d & Dirty.Panel) != 0);
        if ((d & Dirty.Channel) != 0)
        {
            box.State = null;
            if (win.BoxOpen) Show(box, (win.ListOpen ? "selected_" : "") + StateOf(SystemMenuSpot.Box)); else Hide(box);
        }
        if ((d & (Dirty.List | Dirty.Channel)) != 0) DrawList();
    }

    void ShowLines(bool anew)
    {
        for (int i = 0; i < MostLines; i++)
        {
            if (i >= win.Entries.Count) { Hide(lines[i]); lights[i].Clear(); continue; }
            if (anew) lines[i].State = null;
            string state = StateOf(SystemMenuSpot.Entry, i);
            if (lines[i].State != state) Show(lines[i], state);
        }
    }

    // ---- what they show

    void DrawBack()
    {
        back.Clear();
        DrawPicture(back, Ground(pics, win.Height), Vector2.Zero);
        var title = Title(pics);
        DrawPicture(back, title, Vector2.Zero);
        foreach (var t in title.Texts) DrawTextWithin(back, t, assets.Str(t.Initial), Vector2.Zero, t.Rect.Size.X - 4);
    }

    void DrawLine(Part p)
    {
        var entry = win.Entries[p.Index];
        var at = At(win.EntryBox(p.Index));
        var pic = LineOf(pics, p.Frame);
        DrawPicture(p.Layer, pic, at);
        lights[p.Index].Clear();
        if (pic.HasAdd) DrawPicture(lights[p.Index], pic, at, true);
        var t = Named(pic, TextField);
        DrawTextWithin(p.Layer, t, SystemMenuState.LabelOf(entry) is { } key ? assets.Str(key) : win.LeaveText, at, t.Rect.Size.X - 4);
        if (entry == SystemMenuEntry.Option && win.RedCircle && pics.PlaceOf(Line, RedCircle) != null) DrawPicture(p.Layer, Only(pics, Line, RedCircle), at);
    }

    void DrawBox(Part p)
    {
        var at = At(win.ChannelBox);
        DrawPicture(p.Layer, pics.Get(DropDown, p.Frame, BoxSize), at);
        var t = Named(pics.Get(DropDown, p.Frame), TextField);
        float room = (float)SystemMenuWindow.BoxWidth - BoxTextX - BoxArrow;
        DrawTextWithin(p.Layer, t with { Rect = new Rect2(BoxTextX, t.Rect.Position.Y, room, t.Rect.Size.Y) }, win.ChannelText, at, room - 4);
    }

    void DrawList()
    {
        list.Clear();
        bool bar = win.ListOpen && win.HasBar;
        if (win.ListOpen) DrawPicture(list, pics.Get(ListGround, 0, ListSize(win.List.Height)), At(win.List));
        if (bar) DrawPicture(list, Track(pics), At(win.Scroll.X, win.Scroll.Y + win.Scroll.Arrow));
        for (int i = 0; i < rows.Length; i++)
        {
            int row = win.Scroll.First + i;
            rows[i].State = null;
            if (!win.ListOpen || i >= win.RowsShown) { Hide(rows[i]); continue; }
            string state = StateOf(SystemMenuSpot.Row, row);
            Show(rows[i], row == win.Chosen ? "selected_" + state : state);
        }
        ShowBar(up, SystemMenuSpot.ListUp, win.Scroll.First > 0);
        ShowBar(down, SystemMenuSpot.ListDown, win.Scroll.First < win.Scroll.Last);
        ShowBar(thumb, SystemMenuSpot.ListThumb, true);
        void ShowBar(Part part, SystemMenuSpot spot, bool moves)
        {
            part.State = null;
            if (bar) Show(part, moves ? StateOf(spot) : "disabled"); else Hide(part);
        }
    }

    void DrawRow(Part p)
    {
        int row = win.Scroll.First + p.Index;
        var at = At(win.List) + At(SystemMenuWindow.RowX, 1 + p.Index * SystemMenuWindow.RowHeight);
        DrawPicture(p.Layer, pics.Get(ListRow, p.Frame, RowSize(win.RowWidth)), at);
        var t = Named(pics.Get(ListRow, p.Frame), TextField);
        float room = (float)win.RowWidth - RowTextX;
        DrawTextWithin(p.Layer, t with { Rect = new Rect2(RowTextX, t.Rect.Position.Y, room, t.Rect.Size.Y) }, win.Channels[row].Loaded, at, room);
    }

    void DrawThumb(Part p) =>
        DrawPicture(p.Layer, pics.Get(BarThumb, p.Frame, Scaled(1, win.Scroll.ThumbHeight / pics.Get(BarThumb).Bounds.Size.Y)), At(win.Scroll.X, win.Scroll.ThumbY));
}
