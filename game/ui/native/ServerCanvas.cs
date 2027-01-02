using Godot;
using Ms2.Ui.Launch;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// Draws the desktop's window of the server list (<see cref="ServerWindow"/>) with the art of the client's own server list, its shared
/// window parts and its message box. It lies in the units of the movies; the scene scales it. Nothing runs while nothing changes, but
/// the light in the title bar, which the rendering server moves by itself.
/// </summary>
public sealed partial class ServerCanvas : NativeWindowCanvas
{
    public const string Movie = "uiserverlistdialog", BoxMovie = "uimessagebox";
    const string Frame = "export_dialog_bg", Panel = "export_bg_02", Title = "export_label_title", Icon = "export_common_menu_worldmap", Row = "serverlist_renderer_server",
        Signal = "UIServerListDialog_fla.bg_sever_box_16", Small = "export_btn_type_a", Wide = "export_btn_type_a_186", Big = "export_btn_type_b_228_79",
        Corner = "export_icon_btn_lobby", Input = "export_input_text_common", Exit = "export_btn_exit", Bar = "export_scroll", Track = "track",
        OptionIcon = "export_lobbyicon_option", QuitIcon = "export_lobbyicon_exit", Tip = "export_common_tooltip_tooltipText", Box = "msgbox_ok_title", ErrorBox = "msgbox_input_showerror";
    const float Pitch = 7;      // from one bar of the signal to the next
    static readonly StringName NodeName = "ServerCanvas";
    static readonly Color Dark = Hex(0x303030), Soft = Hex(0x6a6f76), Faint = Hex(0x8f959c), Gold = Hex(0xb87800), Shade = new(0, 0, 0, 0.5f), Ring = Hex(0xffd200), Ground = new(1, 1, 1, 0.5f), Behind = Hex(0x8d949c) with { A = 0.8f };
    static readonly ServerSpot[] Buttons = { ServerSpot.Add, ServerSpot.Edit, ServerSpot.Remove, ServerSpot.Refresh, ServerSpot.Single, ServerSpot.Connect, ServerSpot.Options, ServerSpot.Quit, ServerSpot.Close, ServerSpot.Discord, ServerSpot.Website };

    readonly ServerWindow win;
    readonly NativeWindowArt boxArt;
    readonly Part[] rows = new Part[ServerWindow.MostRows], buttons = new Part[Buttons.Length], fields = new Part[2], answers = new Part[3];
    DrawLayer back, light, sweep, front, info, note, track, wordsTrack, ring, tip, shade, ask, askRing;
    Part up, down, thumb, wordsUp, wordsDown, wordsThumb, files, filesSet, webForget, packForget;
    bool boxClosed, wide;
    /// <summary>A server's picture by its hash, null while it is not there.</summary>
    internal Func<string, Texture2D> PictureOf { get; set; } = static _ => null;
    /// <summary>One of the game's own pictures (<see cref="ServerBrowser.RatesPicture"/>), null where the player's files have none.</summary>
    internal Func<string, Texture2D> IconOf { get; set; } = static _ => null;
    Texture2D shown;        // the layer draws it by its number only
    readonly Texture2D[] marks = new Texture2D[ServerWindow.MostRows];

    public ServerCanvas(ServerWindow win, UiAssets assets, NativeWindowArt art, NativeWindowArt boxArt, Action<string> missing)
        : base(Movie, null, win, assets, art, null, missing)
    {
        (this.win, this.boxArt) = (win, boxArt);
        Name = NodeName;
        boxArt.Opened();
        TreeExiting += CloseBox;
    }

    void CloseBox() { if (boxClosed) return; boxClosed = true; boxArt.Closed(); }

    static Color Hex(uint c) => new((c >> 16 & 255) / 255f, (c >> 8 & 255) / 255f, (c & 255) / 255f);
    static Vector2 At(double x, double y) => new((float)x, (float)y);
    static Rect2 R(in ServerBox b) => new((float)b.X, (float)b.Y, (float)b.W, (float)b.H);

    // ---- the pictures

    static readonly Vector2 TrackSize = At(ServerWindow.BarWidth, ServerWindow.ListHeight - 50);
    static NativePicture Lit(NativePictures p) => p.Part(Signal, "lit", static (n, _) => n == null, p.FrameOf(Signal, "comfort"), Transform2D.Identity, null, 5);
    static NativePicture Unlit(NativePictures p) => p.Part(Signal, "unlit", static (n, _) => n == null, 0, Transform2D.Identity, null, int.MinValue, 4);
    static NativePicture PanelOf(NativePictures p, in ServerBox box) => p.Stretch(Panel, (float)box.W, (float)box.H);
    static string SymbolOf(ServerSpot b) => b switch
    {
        ServerSpot.Single => Wide, ServerSpot.Connect => Big, ServerSpot.Options or ServerSpot.Quit => Corner, ServerSpot.Close => Exit, _ => Small,
    };

    public static void Ask(NativePictures p)
    {
        foreach (double w in new[] { ServerWindow.Width, ServerWindow.WideWidth }) p.Stretch(Frame, (float)w, (float)ServerWindow.Height);
        foreach (var box in new[] { ServerWindow.Panel, ServerWindow.WidePanel, ServerWindow.InfoPanel }) PanelOf(p, box);
        AskTitleLight(p);
        foreach (string s in new[] { Title, Icon, OptionIcon, QuitIcon }) p.Get(s);
        foreach (string s in new[] { Small, Wide, Big, Corner, Exit, Input, Up, Down, Thumb }) Rests(p, s);
        foreach (double w in new[] { ServerWindow.RowWidth, ServerWindow.WideList - 2 * ServerWindow.RowX }) Rests(p, Row, f => p.Fitted(Row, "m_bg", f, At(w, (ServerWindow.ListHeight + ServerWindow.RowGap) / ServerWindow.MostRows - ServerWindow.RowGap)));
        Only(p, Row, "textField"); Only(p, Signal, "textField");
        Lit(p); Unlit(p);
        p.Fitted(Bar, Track, 0, TrackSize);
        p.Get(Tip + "/m_panel");
    }

    public static void AskBoxes(NativePictures p)
    {
        foreach (string s in new[] { "m_title", "m_msg" }) Only(p, Box, s);
        Only(p, ErrorBox, "m_errorMsg");
    }

    // ---- the texts: fields of the client's movies at places of this window

    static PictureText First(NativePicture p) => p.Texts.Count > 0 ? p.Texts[0] : new PictureText("", new Rect2(0, 0, 1, 1), default, Vector2.One, new PaintStyle(null, null), "");
    PictureText large, right;
    double sized;
    // larger texts grow by the box they get in this window's rows, which grow with them, and not by the movie's
    PictureText Large => large ??= InRow(First(Only(pics, Row, "textField")));            // 24, left
    PictureText Right => right ??= InRow(First(Only(pics, Signal, "textField")));         // 18, right
    PictureText InRow(PictureText t) => Over(t, 0, 0, 290, 28 * win.TextScale);
    PictureText Plain => First(pics.Get(Input));                         // 15, left, for a dark ground
    PictureText small;
    /// <summary>The small lines on the light list: the row's own letters at the size of the client's small texts.</summary>
    PictureText Fine => small ??= Large is var t ? t with { Style = t.Style.OfSize(15) } : null;
    PictureText Centred => First(pics.Get(Wide));                        // 16, middle
    PictureText OfBox(string name) => First(Only(boxArt.Pictures, name == "m_errorMsg" ? ErrorBox : Box, name));

    /// <summary>The field put over a box: its text begins (or ends) at the box's edge.</summary>
    static PictureText Over(PictureText t, double x, double y, double w, double h) => t with { Rect = new Rect2((float)x - 2, (float)y, (float)w + 4, (float)h), Start = Vector2.Zero };

    /// <summary>A name from a server is made smaller down to this share of its size, and ends in dots when it is longer still.</summary>
    internal const float LeastName = .75f;

    /// <summary>One line in the middle of its box's height, made smaller when it has no room.</summary>
    void Put(DrawLayer l, PictureText t, string s, double x, double y, double w, double h, Color? color = null) =>
        DrawTextWithin(l, Over(t, x, y, w, h), s, Vector2.Zero, (float)w, color, true);

    /// <summary>A line too long for its room gets smaller, but not under this part of its size: then it is cut and says so.</summary>
    string Cut(PictureText t, string s, double w, double least = 0.75)
    {
        if (TextWidth(t, s) * least <= w) return s;
        int fits = 0, over = s.Length;
        while (over - fits > 1)
        {
            int half = (fits + over) / 2;
            if (TextWidth(t, s[..half] + "…") * least <= w) fits = half; else over = half;
        }
        return s[..(fits > 0 && char.IsHighSurrogate(s[fits - 1]) ? fits - 1 : fits)] + "…";
    }

    // ---- layers, from the back to the front

    protected override void Make()
    {
        back = NewLayer();
        light = NewLayer();
        sweep = NewLayer(true);
        front = NewLayer();
        info = NewLayer();
        for (int i = 0; i < rows.Length; i++) rows[i] = NewPart(Row, i, DrawRow);
        track = NewLayer();
        up = NewPart(Up, 0, p => DrawPicture(p.Layer, pics.Get(Up, p.Frame), At(win.Scroll.X, win.Scroll.Y)));
        down = NewPart(Down, 0, p => DrawPicture(p.Layer, pics.Get(Down, p.Frame), At(win.Scroll.X, win.Scroll.Y + win.Scroll.Arrow + win.Scroll.Track)));
        thumb = NewPart(Thumb, 0, p => DrawPicture(p.Layer, pics.Get(Thumb, p.Frame, new Transform2D(new Vector2(1, 0), new Vector2(0, (float)(win.Scroll.ThumbHeight / 25)), Vector2.Zero)),
            At(win.Scroll.X, win.Scroll.ThumbY)));
        wordsTrack = NewLayer();
        wordsUp = NewPart(Up, 1, p => DrawPicture(p.Layer, pics.Get(Up, p.Frame), At(win.Words.X, win.Words.Y)));
        wordsDown = NewPart(Down, 1, p => DrawPicture(p.Layer, pics.Get(Down, p.Frame), At(win.Words.X, win.Words.Y + win.Words.Arrow + win.Words.Track)));
        wordsThumb = NewPart(Thumb, 1, p => DrawPicture(p.Layer, pics.Get(Thumb, p.Frame, new Transform2D(new Vector2(1, 0), new Vector2(0, (float)(win.Words.ThumbHeight / 25)), Vector2.Zero)),
            At(win.Words.X, win.Words.ThumbY)));
        for (int i = 0; i < buttons.Length; i++) buttons[i] = NewPart(SymbolOf(Buttons[i]), (int)Buttons[i], DrawButton);
        note = NewLayer();
        ring = NewLayer();
        tip = NewLayer();
        shade = NewLayer();
        ask = NewLayer();
        for (int i = 0; i < fields.Length; i++) fields[i] = NewPart(Input, (int)ServerSpot.Name + i, p => DrawPicture(p.Layer, InputOf(p.Frame), At(win.BoxOf((ServerSpot)p.Index).X, win.BoxOf((ServerSpot)p.Index).Y)));
        files = NewPart(Input, (int)ServerSpot.Files, DrawFiles);
        filesSet = NewPart(Small, (int)ServerSpot.FilesSet, DrawButton);
        webForget = NewPart(Small, (int)ServerSpot.WebForget, DrawButton);
        packForget = NewPart(Small, (int)ServerSpot.PackForget, DrawButton);
        for (int i = 0; i < answers.Length; i++) answers[i] = NewPart(Small, (int)ServerSpot.Also + i, DrawButton);
        askRing = NewLayer();
    }

    NativePicture InputOf(int frame) => pics.Stretch(Input, (float)win.BoxOf(ServerSpot.Name).W, (float)ServerWindow.FieldHeight, "face", static (n, _) => n == null, frame);

    static NativePicture FilesBox(NativePictures p, int frame) =>
        p.Stretch(Input, (float)(ServerWindow.AskWidth - ServerWindow.FieldX - 26 - ServerWindow.FilesSetWidth - ServerWindow.FilesGap), (float)ServerWindow.FieldHeight, "face", static (n, _) => n == null, frame);

    void DrawFiles(Part p)
    {
        var box = win.BoxOf(ServerSpot.Files);
        DrawPicture(p.Layer, FilesBox(pics, p.Frame), At(box.X, box.Y));
        Put(p.Layer, Plain, win.List.FilesText, box.X + 10, box.Y, box.W - 20, box.H);
    }

    string StateOf(ServerSpot part, int row = 0) => !win.Enabled(part) ? "disabled" : win.Hover != (part, row) ? "up" : win.Pressed == (part, row) ? "down" : "over";

    protected override void Fill()
    {
        win.Drawn();
        if (sized != win.TextScale) (sized, large, right) = (win.TextScale, null, null);
        if (!Filled || wide != win.Wide) DrawBack();
        for (int i = 0; i < rows.Length; i++)
        {
            int row = win.Scroll.First + i;
            if (i >= win.ShownRows || row >= win.List.Count) { Hide(rows[i]); continue; }
            string state = StateOf(ServerSpot.Row, row);
            Show(rows[i], row == win.List.Chosen ? "selected_" + state : state);
        }
        DrawFront();
        DrawBar();
        DrawInfo();
        DrawWordsBar();
        for (int i = 0; i < buttons.Length; i++)
            if (Buttons[i] is ServerSpot.Discord or ServerSpot.Website && !win.Shows(Buttons[i])) Hide(buttons[i]); else Show(buttons[i], StateOf(Buttons[i]));
        DrawRing(ring, !win.Asking);
        DrawTip();
        DrawAsk();
        if (Filled) return;
        boxArt.Drawn();
    }

    void DrawBack()
    {
        wide = win.Wide;
        back.Clear(); light.Clear(); sweep.Clear();
        // the client's frame is half clear, made for the game's fields behind it; over the login's bright pictures it gets a ground
        RenderingServer.CanvasItemAddRect(back.Id, new Rect2(3, 3, (float)win.FullWidth - 6, (float)ServerWindow.Height - 6), Behind, false);
        DrawPicture(back, pics.Stretch(Frame, (float)win.FullWidth, (float)ServerWindow.Height), Vector2.Zero);
        DrawPicture(back, PanelOf(pics, win.ListPanel), At(win.ListPanel.X, win.ListPanel.Y));
        if (wide) DrawPicture(back, PanelOf(pics, ServerWindow.InfoPanel), At(ServerWindow.InfoPanel.X, ServerWindow.InfoPanel.Y));
        DrawTitleLight(light, sweep);
    }

    void DrawFront()
    {
        front.Clear(); note.Clear();
        var icon = pics.Get(Icon);
        DrawPicture(front, icon, At(ServerWindow.Side, ServerWindow.TitleHeight / 2) - new Vector2(icon.Bounds.Position.X, icon.Bounds.GetCenter().Y));
        double left = ServerWindow.Side + icon.Bounds.Size.X + 10;
        Put(front, First(pics.Get(Title)), win.List.Text(LaunchText.Title), left, 0, win.BoxOf(ServerSpot.Close).X - left - 10, ServerWindow.TitleHeight);
        if (win.List.Count > 0)
        {
            var (name, game, players, signal) = Columns(win.RowBox(0));
            Head(LaunchText.Name, name); Head(LaunchText.Game, game); Head(LaunchText.Signal, signal, true);
            if (win.Wide) Head(LaunchText.Players, players);
        }
        else
        {
            double middle = ServerWindow.ListY + ServerWindow.ListHeight / 2, w = win.FullRowWidth - 40;
            Put(front, Centred, win.List.Text(LaunchText.Empty), ServerWindow.RowX + 20, middle - 34, w, 30, Dark);
            Put(front, Centred, win.List.Text(LaunchText.EmptyHint), ServerWindow.RowX + 20, middle + 2, w, 30, Soft);
        }
        double x = win.BoxOf(ServerSpot.Refresh).Right + 14;
        if (win.List.Note.Length > 0) DrawNote(win.List.Note, x);
    }

    /// <summary>The columns of a row: from and to.</summary>
    ((double X, double W) Name, (double X, double W) Game, (double X, double W) Players, (double X, double W) Signal) Columns(ServerBox row)
    {
        double end = row.Right - ServerWindow.RowEnd, signal = end - ServerWindow.SignalWidth, players = win.Wide ? signal - 12 - ServerWindow.PlayersWidth : signal,
            game = players - 12 - ServerWindow.GameWidth, name = row.X + ServerWindow.NameX;
        return ((name, game - 12 - name), (game, ServerWindow.GameWidth), (players, ServerWindow.PlayersWidth), (signal, ServerWindow.SignalWidth));
    }

    /// <summary>The panel beside the list: what the chosen server tells of itself. Its words are a stranger's and drawn as they are.</summary>
    void DrawInfo()
    {
        info.Clear();
        shown = null;
        if (!DrawWords()) win.SizeWords(default, 0, 1);
    }

    /// <summary>True when the server has words of its own, which then have their place.</summary>
    bool DrawWords()
    {
        if (!win.Wide || win.List.Chosen < 0) return false;
        var (list, row, box) = (win.List, win.List.Chosen, ServerWindow.InfoPanel);
        Put(info, Fine, list.Text(LaunchText.InfoFrom), box.X + ServerWindow.NameX + ServerWindow.ListEdge, ServerWindow.HeadY, box.W - 2 * ServerWindow.NameX, ServerWindow.HeadHeight, Soft);
        double x = box.X + 20, w = box.W - 40;
        if (list.InfoOf(row) is not { } said)
        {
            Paragraph(info, Over(Centred, x, box.Y + 20, w, box.H - 40), list.InfoMissing(row), Soft);
            return false;
        }
        double y = ServerWindow.PictureBox.Y;
        if (said.Picture.Length > 0 && PictureOf(said.Picture) is { } picture)
        {
            var place = ServerWindow.PictureBox;
            shown = picture;
            var size = picture.GetSize();
            size *= Math.Min((float)place.W / size.X, (float)place.H / size.Y);
            RenderingServer.CanvasItemAddTextureRect(info.Id, new Rect2(At(place.X + place.W / 2 - size.X / 2, place.Y), size), picture.GetRid());
            y += size.Y;
        }
        y += 8;
        double line = 28 * win.TextScale, small = 20 * win.TextScale;
        Put(info, Large, Cut(Large, list.NameOf(row), w), x, y, w, line, Dark);
        y += line;
        string players = list.PlayersLine(row);
        if (players.Length > 0) { Put(info, Fine, players, x, y, w, small, Gold); y += small; }
        y += 8;
        if (said.Text.Length == 0) return false;
        // one size whatever the length: what does not fit is scrolled, by whole lines
        double room = box.Bottom - 8 - y;
        var (words, block) = Broken(said.Text, x, y, w, room);
        int fit = block.WholeLines((float)room - 4);
        if (fit < block.Count)
        {
            (words, block) = Broken(said.Text, x, y, box.Right - ServerWindow.ListEdge - ServerWindow.BarWidth - 6 - x, room);
            fit = block.WholeLines((float)room - 4);
        }
        win.SizeWords(new ServerBox(x, y, w, room), block.Count, fit);
        int first = win.Words.First;
        DrawText(info, words, block.Part(first, fit), new Rect2(words.Rect.Position - new Vector2(0, block.Pitch * first), words.Rect.Size));
        return true;
    }

    (PictureText Text, RichText Block) Broken(string s, double x, double y, double w, double h)
    {
        var t = Over(Fine, x, y, w, h);
        t = t with { Style = t.Style.Wrapped() };
        return (t, LayOut(t, Html(s, Dark), t.Rect.Size.X));
    }

    static string Html(string s, Color color) => "<font color='#" + color.ToHtml(false) + "'>" + s.Replace("&", "&amp;").Replace("<", "&lt;") + "</font>";

    void DrawWordsBar()
    {
        wordsTrack.Clear();
        if (!win.HasWordsBar) { Hide(wordsUp); Hide(wordsDown); Hide(wordsThumb); return; }
        DrawPicture(wordsTrack, pics.Fitted(Bar, Track, 0, At(ServerWindow.BarWidth, win.Words.Track)), At(win.Words.X, win.Words.Y + win.Words.Arrow));
        Show(wordsUp, StateOf(ServerSpot.WordsBar, (int)Ms2.Ui.Hud.ScrollPart.Up));
        Show(wordsDown, StateOf(ServerSpot.WordsBar, (int)Ms2.Ui.Hud.ScrollPart.Down));
        Show(wordsThumb, win.Words.Dragging ? "down" : StateOf(ServerSpot.WordsBar, (int)Ms2.Ui.Hud.ScrollPart.Thumb));
    }

    // ---- the tip of the rates

    const double TipSide = 12, TipEdge = 9, TipGap = 24, TipPart = 6;
    /// <summary>In the panel of the game's own tips: a line for each of the rates, the name at the left and the value at the right, and
    /// under them until when they count and how long that is.</summary>
    void DrawTip()
    {
        tip.Clear();
        if (!win.TipShown) return;
        var (list, row, t) = (win.List, win.TipRow, Plain);
        var rows = list.RatesRows(row);
        if (rows.Count == 0) return;
        double line = Math.Ceiling(20 * win.TextScale), widest = 0;
        string[] parts = list.RatesUntilParts(row);
        string until = string.Concat(parts), left = "";
        if (until.Length > 0) left = Clock(list.RatesLeft(row) ?? 0);
        foreach (var (name, value) in rows) widest = Math.Max(widest, TextWidth(t, name) + TipGap + TextWidth(t, value));
        string leftName = list.Text(LaunchText.RatesEndsIn);
        if (until.Length > 0)
        {
            // as wide as its widest digits: it does not change with every second
            double digits = 0;
            for (char c = '0'; c <= '9'; c++) digits = Math.Max(digits, TextWidth(t, Same(left, c)));
            widest = Math.Max(widest, Math.Max(TextWidth(t, until), TextWidth(t, leftName) + TipGap + digits));
        }
        double inner = Math.Min(Math.Ceiling(widest) + 2, win.Screen.W - 2 * (TipSide + ServerWindow.TipGap)), w = inner + 2 * TipSide,
            h = 2 * TipEdge + rows.Count * line + (until.Length > 0 ? TipPart + 2 * line : 0);
        var box = win.TipPlace(w, h);
        DrawPicture(tip, pics.Stretch(Tip + "/m_panel", (float)w, (float)h), At(box.X, box.Y));
        double x = box.X + TipSide, y = box.Y + TipEdge;
        void Line(string name, string value)
        {
            double wide = Math.Min(TextWidth(t, value) + 1, inner / 2);
            Put(tip, t, name, x, y, inner - wide - 4, line, Colors.White);
            Put(tip, t, value, x + inner - wide, y, wide, line, Ring);
            y += line;
        }
        foreach (var (name, value) in rows) Line(name, value);
        if (until.Length == 0) return;
        y += TipPart;
        foreach (var (s, at, value) in ServerBrowser.Placed(parts, s => TextWidth(t, s))) Put(tip, t, s, x + at, y, inner - at, line, value ? Ring : Colors.White);
        y += line;
        Line(leftName, left);
    }

    static string Clock(int seconds) => RestartWords.Clock(seconds);
    static string Same(string s, char digit) => string.Concat(s.Select(c => char.IsAsciiDigit(c) ? digit : c));

    void Head(string key, (double X, double W) column, bool right = false)
    {
        string s = win.List.Text(key);
        double w = right ? Math.Min(column.W, TextWidth(Fine, s)) : column.W;
        Put(front, Fine, s, column.X + (right ? column.W - w : 0), ServerWindow.HeadY, w + (right ? 1 : 0), ServerWindow.HeadHeight, Soft);
    }

    /// <summary>Beside the small buttons, in two lines when it is long.</summary>
    void DrawNote(string s, double x)
    {
        double w = win.ListWidth - ServerWindow.Side - x;
        bool informs = win.List.NoteInforms;   // the outline of the error letters fills small Chinese ones: only an error has it
        var t = Over(informs ? Centred : OfBox("m_errorMsg"), x, ServerWindow.ButtonY, w, ServerWindow.ButtonHeight);
        Paragraph(note, t, s, informs ? Dark : Hex(0xc03a2b));
    }

    /// <summary>A text broken into lines, in the middle of its field, made smaller when it is higher than that.</summary>
    void Paragraph(DrawLayer l, PictureText t, string s, Color color, bool top = false)
    {
        t = t with { Style = t.Style.Wrapped() };
        var block = LayOut(t, Html(s, color), t.Rect.Size.X);
        float room = t.Rect.Size.Y;
        if (block.Height + 4 > room) { DrawLaid(l, t, block, Vector2.Zero, true); return; }
        DrawText(l, t, block, new Rect2(t.Rect.Position + new Vector2(0, top ? 0 : (room - 4 - block.Height) / 2), t.Rect.Size));
    }

    void DrawRow(Part p)
    {
        int row = win.Scroll.First + p.Index;
        if (row >= win.List.Count) return;
        var (l, list, box) = (p.Layer, win.List, win.RowBox(p.Index));
        // the client's row has no ground of its own while it rests; on the panel it gets a pale one
        if (row != list.Chosen) RenderingServer.CanvasItemAddRect(l.Id, R(box), Ground, false);
        DrawPicture(l, pics.Fitted(Row, "m_bg", p.Frame, At(box.W, box.H)), At(box.X, box.Y));
        var state = list.StateOf(row);
        bool on = row == list.Chosen, off = state == ServerState.Down && !on;
        Color main = off ? Soft : Dark, sub = on ? Hex(0x5c4a10) : off ? Faint : Soft;
        var (name, game, players, signal) = Columns(box);
        if (win.Wide) Put(l, Fine, list.PlayersText(row), players.X, box.Y, players.W, box.H, main);
        string mark = list.IsLast(row) ? list.Text(LaunchText.LastPlayed) : "";
        double markWidth = mark.Length == 0 ? 0 : Math.Min(TextWidth(Fine, mark) + 1, name.W * 0.45);
        double whole = TextWidth(Large, list.NameOf(row));
        // the mark stands behind the name, or behind the address when the name needs the room
        bool lower = markWidth > 0 && whole + 12 + markWidth > name.W;
        // the name and the address under it are one block in the middle of the row
        double high = 28 * win.TextScale, low = 18 * win.TextScale;
        double top = box.Y + (box.H - high - low - 1) / 2, room = name.W;
        double address = Math.Min(room - (lower ? markWidth + 12 : 0), TextWidth(Fine, list.AddressOf(row)) + 1);
        Put(l, Large, Cut(Large, list.NameOf(row), room), name.X, top, room, high, main);
        Put(l, Fine, Cut(Fine, list.AddressOf(row), address, 1), name.X, top + high - 1, address, low, sub);
        if (markWidth > 0) Put(l, Fine, mark, name.X + (lower ? address : whole) + 12, lower ? top + high - 1 : top + 2, markWidth, lower ? low : high, on ? Hex(0x5c4a10) : Gold);
        // the server's own game files stand under its version, on the line of the address
        string files = list.FilesOf(row);
        if (files.Length == 0) Put(l, Fine, list.KindText(row), game.X, box.Y, game.W, box.H, main);
        else
        {
            Put(l, Fine, list.KindText(row), game.X, top, game.W, high, main);
            Put(l, Fine, files, game.X, top + high - 1, game.W, low, sub);
        }
        // the bars stand at the end, the words before them
        double bars = signal.X + signal.W - (3 * Pitch + 5), words = bars - 10 - signal.X, y = box.Y + (box.H - 20) / 2;
        DrawPicture(l, Unlit(pics), At(bars, y));
        for (int i = 0; i < list.BarsOf(row); i++) DrawPicture(l, Lit(pics), At(bars + i * Pitch, y));
        // a server with other rates than 1x has a picture where the column begins
        double from = signal.X;
        marks[p.Index] = list.RatesPicture(row) is { } picture ? IconOf(picture) : null;
        if (marks[p.Index] is { } sign)
        {
            var place = win.IconBox(p.Index);
            RenderingServer.CanvasItemAddTextureRect(l.Id, R(place), sign.GetRid());
            from = place.Right + ServerWindow.IconRoom;
            words -= from - signal.X;
        }
        string ms = list.MsText(row);
        if (ms.Length == 0) { Put(l, Right, list.StateText(row), from, box.Y, words, box.H, main); return; }
        Put(l, Right, list.StateText(row), from, top, words, high, main);
        double w = Math.Min(words, TextWidth(Fine, ms) + 1);
        Put(l, Fine, ms, from + words - w, top + high - 1, w, low, sub);
    }

    void DrawBar()
    {
        track.Clear();
        if (!win.HasBar) { Hide(up); Hide(down); Hide(thumb); return; }
        DrawPicture(track, pics.Fitted(Bar, Track, 0, TrackSize), At(win.Scroll.X, win.Scroll.Y + win.Scroll.Arrow));
        Show(up, StateOf(ServerSpot.Bar, (int)Ms2.Ui.Hud.ScrollPart.Up));
        Show(down, StateOf(ServerSpot.Bar, (int)Ms2.Ui.Hud.ScrollPart.Down));
        Show(thumb, win.Scroll.Dragging ? "down" : StateOf(ServerSpot.Bar, (int)Ms2.Ui.Hud.ScrollPart.Thumb));
    }

    void DrawButton(Part p)
    {
        var part = (ServerSpot)p.Index;
        var box = win.BoxOf(part);
        var pic = pics.Part(p.Symbol, "face", static (n, _) => n == null, p.Frame, Transform2D.Identity);
        DrawPicture(p.Layer, pic, At(box.X, box.Y));
        if (part == ServerSpot.Close) return;
        var whole = pics.Get(p.Symbol, p.Frame);
        var t = First(whole);
        string label = part switch
        {
            ServerSpot.FilesSet => win.List.FilesButton, ServerSpot.WebForget => win.List.Text(LaunchText.WebForget), ServerSpot.PackForget => win.List.PackButton, ServerSpot.Also => win.List.AlsoText, ServerSpot.Yes => win.List.YesText, ServerSpot.No => win.List.NoText,
            _ => win.List.Text(part switch
            {
                ServerSpot.Add => LaunchText.Add, ServerSpot.Edit => LaunchText.Edit, ServerSpot.Remove => LaunchText.Remove, ServerSpot.Refresh => LaunchText.Refresh,
                ServerSpot.Single => LaunchText.Single, ServerSpot.Connect => LaunchText.Connect, ServerSpot.Options => LaunchText.Options,
                ServerSpot.Discord => LaunchText.Discord, ServerSpot.Website => LaunchText.Website, _ => LaunchText.Quit,
            }),
        };
        if (part is ServerSpot.Options or ServerSpot.Quit)
        {
            var icon = pics.Get(part == ServerSpot.Options ? OptionIcon : QuitIcon);
            DrawPicture(p.Layer, icon, At(box.X + box.W / 2, box.Y + 29) - icon.Bounds.GetCenter());
            Put(p.Layer, t, label, box.X + 5, box.Y + 48, box.W - 10, 24);
            return;
        }
        // a button's letters go down with it
        Put(p.Layer, t, label, box.X + 8, box.Y + (p.State == "down" ? 1 : 0), box.W - 16, box.H);
    }

    void DrawRing(DrawLayer l, bool shows)
    {
        l.Clear();
        if (!shows || !win.KeysUsed || win.Focus is ServerSpot.None or ServerSpot.Name or ServerSpot.Address) return;
        var r = R(win.BoxOf(win.Focus)).Grow(win.Focus == ServerSpot.Row ? 0 : 3);
        Outline(l, r, 3, new Color(0, 0, 0, 0.55f));
        Outline(l, r.Grow(-0.5f), 2, Ring);
    }

    internal static void Outline(DrawLayer l, Rect2 r, float w, Color c) => Outline(l.Id, r, w, c);

    internal static void Outline(Rid item, Rect2 r, float w, Color c)
    {
        RenderingServer.CanvasItemAddRect(item, new Rect2(r.Position, new Vector2(r.Size.X, w)), c, false);
        RenderingServer.CanvasItemAddRect(item, new Rect2(r.Position.X, r.End.Y - w, r.Size.X, w), c, false);
        RenderingServer.CanvasItemAddRect(item, new Rect2(r.Position.X, r.Position.Y + w, w, r.Size.Y - 2 * w), c, false);
        RenderingServer.CanvasItemAddRect(item, new Rect2(r.End.X - w, r.Position.Y + w, w, r.Size.Y - 2 * w), c, false);
    }

    // ---- the question, as the client's message box stands

    void DrawAsk()
    {
        shade.Clear(); ask.Clear();
        DrawRing(askRing, win.Asking);
        if (!win.Asking)
        {
            foreach (var p in fields) Hide(p);
            foreach (var p in answers) Hide(p);
            Hide(files); Hide(filesSet); Hide(webForget); Hide(packForget);
            return;
        }
        RenderingServer.CanvasItemAddRect(shade.Id, R(win.Screen), Shade, false);
        var (box, list) = (win.AskBox, win.List);
        var from = boxArt.Pictures;
        DrawPicture(ask, from.Fitted(Box, "m_bg", 0, At(box.W, box.H)), At(box.X, box.Y));
        double top = list.HasFields ? ServerWindow.AskTitle : ServerWindow.AskMargin, m = ServerWindow.AskMargin;
        DrawPicture(ask, from.Fitted(Box, "m_blackBg", 0, At(box.W - 2 * m, box.H - top - ServerWindow.AskFoot)), At(box.X + m, box.Y + top));
        if (list.HasFields)
        {
            Put(ask, OfBox("m_title"), list.QuestionTitle, box.X + 24, box.Y, box.W - 48, ServerWindow.AskTitle);
            foreach (var part in new[] { ServerSpot.Name, ServerSpot.Address })
            {
                var f = win.BoxOf(part);
                Put(ask, Plain, list.Text(part == ServerSpot.Name ? LaunchText.Name : LaunchText.Address), box.X + 24, f.Y, f.X - box.X - 36, f.H);
                Show(fields[part - ServerSpot.Name], win.Focus == part ? "focused" : win.Hover.Part == part ? "over" : "default");
            }
            var own = win.BoxOf(ServerSpot.Files);
            Put(ask, Plain, list.Text(LaunchText.Files), box.X + 24, own.Y, own.X - box.X - 36, own.H);
            Show(files, win.Hover.Part == ServerSpot.Files ? "over" : "default");
            Show(filesSet, StateOf(ServerSpot.FilesSet));
            double last = own.Bottom;
            void Line(bool there, Part button, string label, string text)
            {
                if (!there) { Hide(button); return; }
                var forget = win.BoxOf((ServerSpot)button.Index);
                last += ServerWindow.FieldStep;
                double line = last - own.H;
                Put(ask, Plain, list.Text(label), box.X + 24, line, own.X - box.X - 36, own.H);
                double room = forget.X - own.X - 20;
                Put(ask, Plain, Shortened(Plain, text, (float)room, LeastName), own.X + 10, line, room, own.H);
                Show(button, StateOf((ServerSpot)button.Index));
            }
            Line(list.HasWeb, webForget, LaunchText.Web, list.WebText);
            Line(list.HasPack, packForget, LaunchText.Pack, list.PackText);
            string said = list.Error.Length > 0 ? list.Error : list.Hint;
            if (said.Length > 0) Paragraph(ask, Over(OfBox("m_errorMsg"), box.X + 24, last + 6, box.W - 48, ServerWindow.ErrorHeight), said, list.Error.Length > 0 ? Hex(0xff5f5f) : Hex(0xc8ccd2));
        }
        else
        {
            foreach (var p in fields) Hide(p);
            Hide(files); Hide(filesSet); Hide(webForget); Hide(packForget);
            Paragraph(ask, Over(OfBox("m_msg"), box.X + 24, box.Y + top + 6, box.W - 48, box.H - top - ServerWindow.AskFoot - 12), list.QuestionText, Colors.White);
        }
        foreach (var p in answers) if ((ServerSpot)p.Index != ServerSpot.Also || win.HasAlso) Show(p, StateOf((ServerSpot)p.Index)); else Hide(p);
    }

    /// <summary>How the letters in the dialog's fields are drawn, for the text fields over them.</summary>
    internal (string Font, float Size) FieldText => (Plain.Style.FontClass, StyleOf(Plain).Size);
}
