using System;
using System.Collections.Generic;
using Ms2.Avm2.Flash;
using Ms2.Ui.Phone;
using Ms2.Ui.Shop;

namespace Ms2.Ui.Hud;

/// <summary>
/// The salon laid out for fingers: at the right the looks or the colours, with the cost and the button that pays under them at the thumb; at
/// the left what can be changed at the look, with the film that shows how. The character stands between them, for the hand to turn.
/// </summary>
public sealed class PhoneBeautyWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2560;
    public static readonly string[] Pictures = [];
    const int TilesInRow = 5;
    const uint SkinGround = 0xf3c9a5, TileGround = 0x4a4d52, SaleInk = 0xffd200;

    readonly PhoneArea panel, content, side, options;
    readonly PhoneRect room;
    PhoneRect film;
    bool colorPage;

    public BeautyView View { get; } = new();
    public override WindowView Shown => View;
    public PhoneArea Content => content;
    public PhoneArea Options => options;
    /// <summary>The page of the colours is open; one that has only looks or only colours has no choice.</summary>
    public bool ShowsColors => View.HasColors && (colorPage || !View.HasLooks);
    internal PhoneRect Side => side.Hidden ? default : side.Box;

    // ---- the search over the looks (an extended server's)

    /// <summary>The line the host writes the search in.</summary>
    public PhoneTextLine Line { get; set; }
    public int SearchTextSize => M.S(42);
    bool Finding => View.Page != 0 && !View.Choosing && !ShowsColors && View.CanFind;
    /// <summary>The row of the search, over the looks; no width = none.</summary>
    internal PhoneRect FindBox => Finding ? new PhoneRect(room.X, room.Y, room.W, M.Button) : default;
    /// <summary>Where the search text is written: between the magnifier and the cross that clears it.</summary>
    internal PhoneRect FindText
    {
        get
        {
            var b = FindBox;
            return b.Empty ? default : new PhoneRect(b.X + M.Button, b.Y, b.W - M.Button - (View.Find.Length > 0 ? M.Button : 2 * M.Gap), b.H);
        }
    }
    PhoneRect Room => Finding ? new PhoneRect(room.X, room.Y + M.Button + M.Gap, room.W, room.H - M.Button - M.Gap) : room;
    public void FindTyped() { View.SetFind(Line?.Text ?? ""); content.List.Scroll.Jump(0); Mark(panel); }
    public void FindFocus() => Mark(panel);
    protected override bool LeaveSearch()
    {
        if (Line is not { Focused: true } line) return false;
        line.Focus(false);
        return true;
    }

    public PhoneBeautyWindow(PhoneKit kit) : base(kit, dims: false)
    {
        int edge = M.S(28), g = M.Gap, top = M.SafeTop + edge, bottom = M.SafeBottom - edge;
        int width = Math.Min(M.S(1180), M.SafeRight - M.Screen.Width / 2), left = M.SafeRight - width;
        panel = AddArea("panel", 0, 0);
        panel.Look = PhoneLook.Window;
        panel.Box = new PhoneRect(left, 0, M.Screen.Width - left, M.Screen.Height);
        int under = top + M.Button + g, foot = bottom - M.Foot - g - M.Button;
        int right = Math.Min(M.SafeRight, M.Screen.Width - edge);
        room = new PhoneRect(left + edge, under, right - left - edge, foot - g - under);
        content = AddArea("content", 0, 0, list: true);
        content.Look = PhoneLook.None;
        content.Box = room;
        side = AddArea("change", 0, 0);
        side.Look = PhoneLook.Window;
        side.Box = new PhoneRect(M.SafeLeft + edge, top, Math.Min(M.S(820), M.Screen.Width * 34 / 100 - M.SafeLeft - edge), bottom - top);
        options = AddArea("options", 0, 0, list: true);
        options.Look = PhoneLook.None;
        options.Box = side.Box;
        View.Moved = MarkAll;
        View.Slid = () => { Mark(options); if (ShowsColors) Mark(content); };
        Take(View);
    }

    public override void Start() => MarkAll();
    protected override bool Framed => false;
    protected override PhoneRect Covers => panel.Box;
    protected override void AskClose() => View.Close();
    public override void Advance(double dt) { base.Advance(dt); if (View.Rests) View.Run(dt); }
    public override (PhoneArea Area, PhoneRect Box, string Movie)? Film => (side, film, side.Hidden ? "" : View.Film);

    /// <summary>Why nothing can be pressed now, null where it can: the bill lies over the salon, or an answer is on its way.</summary>
    string Off => View.Takes() ? null : "";

    protected override void BeforeSettle()
    {
        base.BeforeSettle();
        // the film is about what the hand does with the look: both show together
        if (!Finding && Line is { Focused: true } open) open.Focus(false);
        content.Box = Room;
        side.Hidden = options.Hidden = View.Custom == null || View.Choosing;
        if (side.Hidden) { film = default; return; }
        int g = M.Gap, pad = 2 * g, wide = side.Box.W - 2 * pad, high = View.Film.Length == 0 ? 0 : Math.Min((int)(wide * BeautyWindow.FilmHeight / BeautyWindow.FilmWidth), side.Box.H * 36 / 100);
        int across = (int)(high * BeautyWindow.FilmWidth / BeautyWindow.FilmHeight);
        film = new PhoneRect(side.Box.X + (side.Box.W - across) / 2, side.Box.Y + pad, across, high);
        int from = (high == 0 ? side.Box.Y + pad : film.Bottom + g) + M.Text(56) + g;
        options.Box = new PhoneRect(side.Box.X + pad, from, wide, side.Box.Bottom - pad - from);
    }

    protected override void Build(PhoneArea area)
    {
        if (area == panel) BuildPanel();
        else if (area == content) BuildContent();
        else if (area == side) BuildSide();
        else if (area == options) BuildOptions();
    }

    void BuildPanel()
    {
        int g = M.Gap, top = M.SafeTop + M.S(28), h = M.Button, bottom = M.SafeBottom - M.S(28), foot = bottom - M.Foot;
        panel.Parts.Add(new PhonePart { Name = "paper", Kind = PhoneKind.Panel, Look = PhoneLook.Panel, Box = panel.Box });
        if (View.Page == 0) return;
        if (!View.Choosing) panel.Parts.Add(Kit.Button("close", new PhoneRect(room.Right - h, top, h, h), null, View.Close, icon: "close", iconHeight: M.S(64)));
        int head = room.W - h - g;
        if (View.HasLooks && View.HasColors && !View.Choosing)
            Kit.TabRow(panel.Parts, "head", new PhoneRect(room.X, top, head, h), [new("looks", T(View.LooksTitle), () => Turn(false)), new("colors", T(View.ColorsTitle), () => Turn(true))], colorPage ? 1 : 0, M.S(44));
        else panel.Parts.Add(Kit.Text("title", T(View.Choosing ? BeautyView.ChoiceTitle : View.HasLooks ? View.LooksTitle : View.ColorsTitle), M.Text(50), PhoneKit.White, room.X + g, top + h / 2, width: head - g));
        if (View.Choosing)
        {
            panel.Parts.Add(Kit.Button("take", new PhoneRect(room.X, foot, room.W, M.Foot), T(BeautyView.ChoiceWord), View.TakeChoice, PhoneLook.Yellow, why: Off, size: M.S(52), row: "foot"));
            return;
        }
        if (Finding) BuildFind();
        var bar = Card("fee", new PhoneRect(room.X, foot - g - M.Button, room.W, M.Button), View.Bill() == null ? null : TellBill);
        int middle = bar.Box.Y + bar.Box.H / 2;
        int begins = PhonePrice.Put(Kit, bar, View.Fee.Price ?? "", M.S(48), PhoneKit.White, bar.Box.Right - 2 * g, middle, bar.Box.W / 2 - 2 * g);
        if (!string.IsNullOrEmpty(View.Fee.Was)) begins = PhonePrice.Put(Kit, bar, View.Fee.Was, M.S(40), Soft, begins - g, middle, bar.Box.W / 5, struck: true);
        string said = T(BeautyView.FeeWord) + (View.Fee.Sale ? "  " + PhoneMarkup.Text(T(BeautyView.SaleWord)) : "");
        Kit.Put(bar, said, M.S(44), View.Fee.Sale ? SaleInk : PhoneKit.White, bar.Box.X + 2 * g, middle, begins - bar.Box.X - 3 * g);
        panel.Parts.Add(bar);
        int reset = Math.Min(M.S(400), room.W * 40 / 100);
        panel.Parts.Add(Kit.Button("reset", new PhoneRect(room.X, foot, reset, M.Foot), T(BeautyView.ResetWord), View.Reset, why: View.CanReset ? Off : "", size: M.S(46), row: "foot"));
        panel.Parts.Add(Kit.Button("save", new PhoneRect(room.X + reset + g, foot, room.W - reset - g, M.Foot), T(View.SaveWord), View.Save, PhoneLook.Yellow, why: View.CanSave ? Off : "", size: M.S(52), row: "foot"));
    }

    void BuildFind()
    {
        var b = FindBox;
        var field = new PhonePart { Name = "find", Kind = PhoneKind.Field, Look = PhoneLook.Field, Box = b, Row = "find", Tap = () => Line?.Focus(true) };
        int s = M.S(52), middle = b.Y + b.H / 2;
        double shape = Kit.Font.Shape("search");
        int w = Math.Max(1, (int)Math.Round(s * (shape > 0 ? shape : 1)));
        field.Icons.Add(new PhoneIcon("search", new PhoneRect(b.X + (M.Button - w) / 2, middle - s / 2, w, s), PhoneKit.InField));
        var t = FindText;
        // a text being written is drawn by its field
        if (Line is not { Focused: true })
        {
            string hint = T(BeautyView.FindWord), text = View.Find.Length > 0 ? View.Find : Ms2.Ui.SearchHint.Whole(hint, Kit.Width(hint, SearchTextSize), t.W);
            field.Label = Kit.Cut(text, SearchTextSize, t.W);
            field.LabelSize = SearchTextSize;
            field.Texts.Add(new PhoneText(field.Label, field.LabelSize, View.Find.Length > 0 ? PhoneKit.White : PhoneKit.InField, t.X, middle));
        }
        panel.Parts.Add(field);
        if (View.Find.Length == 0) return;
        var clear = new PhonePart { Name = "clear find", Kind = PhoneKind.Button, Look = PhoneLook.None, Box = new PhoneRect(b.Right - M.Button, b.Y, M.Button, b.H), Tap = () => { Line?.SetText(""); FindTyped(); } };
        panel.Parts.Add(Kit.Face(clear, null, 0, 0, "close", M.S(44), iconColor: PhoneKit.OnCell));
    }

    void Turn(bool colors) { if (colorPage == colors) return; colorPage = colors; content.List.Scroll.Jump(0); MarkAll(); }

    void TellBill()
    {
        if (View.Bill() is not { } bill) return;
        Sheet.Clear();
        Sheet.Name = PhoneMarkup.Text(bill.Category);
        Sheet.Lines.Add(new PhoneLine(PhoneLineKind.Main, PhoneMarkup.Text(bill.Detail), PhoneKit.White, PhoneMarkup.Text(bill.PriceText), PhoneKit.Gold));
        ShowSheet(content, static _ => { });
    }

    void BuildContent()
    {
        var l = content.List;
        l.Clear();
        l.Rim = M.Rim;
        var room = Room;
        l.View = new PhoneRect(room.X, room.Y, room.W - M.S(20), room.H);
        int y = View.Page == 0 ? 0 : View.Choosing ? BuildChoice(l) : ShowsColors ? BuildColors(l) : BuildLooks(l);
        l.Row = M.Tap + M.Gap;
        l.Content = Math.Max(0, y - M.Gap);
        l.Bar = l.Content > l.View.H ? new PhoneRect(room.Right - M.S(6), room.Y, M.S(6), room.H) : default;
        l.Sized();
    }

    /// <summary>What the tooltip of the window with a mouse says of the chosen one: its name, what it asks for, and what it costs.</summary>
    int Told(PhoneList l, object tip, string name)
    {
        string text = tip is IDictionary<string, object> t && t.TryGetValue("text", out var v) ? v as string ?? "" : name ?? "";
        int size = M.Text(42), line = PhoneKit.LinePitch(size), y = 0;
        foreach (string row in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            string plain = PhoneMarkup.Text(row).Trim();
            if (plain.Length == 0) continue;
            l.Parts.Add(Kit.Text("told " + Id(y), plain, size, y == 0 ? PhoneKit.White : Soft, 0, y + line / 2, width: l.View.W));
            y += line;
        }
        return y == 0 ? 0 : y + M.Gap;
    }

    int BuildLooks(PhoneList l)
    {
        int g = M.Gap, width = l.View.W, y = 0;
        if (View.Special) y = Kit.Paragraph(l.Parts, "about", [new PhoneRun(PhoneMarkup.Text(T(BeautyView.RandomWord)), PhoneKit.White)], M.Text(40), 0, 0, width) + g;
        else if (View.Chosen >= 0 && View.Looks[View.Chosen] is var chosen) y = Told(l, View.LookTip(chosen.Index), chosen.Name);
        if (View.NoneWord is { } none) y = Kit.Paragraph(l.Parts, "none", [new PhoneRun(PhoneMarkup.Text(T(none)), Soft)], M.Text(44), 0, y + g, width) + g;
        int columns = Math.Clamp((width + g) / (M.Tap + g), 1, TilesInRow), tile = (width - (columns - 1) * g) / columns;
        for (int i = 0; i < View.Looks.Count; i++)
        {
            int index = i;
            var look = View.Looks[i];
            var box = new PhoneRect(i % columns * (tile + g), y + i / columns * (tile + g), tile, tile);
            l.Parts.Add(TileOf("look " + Id(i), look, box, i == View.Chosen, () => View.Pick(index), "looks"));
        }
        y += (View.Looks.Count + columns - 1) / columns * (tile + g);
        if (View.Kind == BeautyShopDialogController.KindHair)
        {
            l.Parts.Add(Tick("cap", new PhoneRect(0, y, width, M.Button), BeautyView.CapWord, View.Cap, View.ToggleCap, why: View.CanCap ? Off : ""));
            y += M.Button + g;
        }
        return Fighting(l, y);
    }

    /// <summary>The tick that shows the salon figure's fighting face (an extended server's), under what the page lists.</summary>
    int Fighting(PhoneList l, int y)
    {
        if (!View.CanFight) return y;
        l.Parts.Add(Tick("fight", new PhoneRect(0, y, l.View.W, M.Button), BeautyView.FightWord, View.Fight, View.ToggleFight));
        return y + M.Button + M.Gap;
    }

    PhonePart TileOf(string name, BeautyLook look, PhoneRect box, bool on, Action tap, string row)
    {
        var p = new PhonePart { Name = name, Kind = PhoneKind.Field, Look = on ? PhoneLook.CardOn : PhoneLook.Card, Box = box, Clicks = true, Tap = tap, Chosen = on, Why = Off, Row = row };
        var inner = box.Less(M.S(on ? 10 : 6));
        int sign = M.S(48), line = M.S(34);
        p.Icons.Add(new PhoneIcon(PhoneIcon.Fill, inner, look.SkinGround ? SkinGround : TileGround));
        if (!string.IsNullOrEmpty(look.Icon)) p.Icons.Add(new PhoneIcon(look.Icon, inner) { WhenRead = true });
        if (look.Editable) p.Icons.Add(new PhoneIcon("gear", new PhoneRect(inner.Right - sign, inner.Bottom - sign, sign, sign), PhoneKit.White));
        if (look.Locked) p.Icons.Add(new PhoneIcon("lock", new PhoneRect(inner.X, inner.Bottom - sign, sign, sign), PhoneKit.White));
        string said = look.Worn ? "MY" : look.SaleTag > 0 && look.SaleTag < tags.Length ? T(tags[look.SaleTag]) : null;
        if (said == null) return p;
        // what the window with a mouse has as a ribbon over the corner
        p.Icons.Add(new PhoneIcon(PhoneIcon.Fill, new PhoneRect(inner.X, inner.Y, inner.W, line + M.S(8)), look.Worn ? 0xa02020u : 0x7a3fb0u));
        Kit.Put(p, PhoneMarkup.Text(said), line, PhoneKit.White, inner.X + inner.W / 2, inner.Y + (line + M.S(8)) / 2, inner.W - M.S(8), align: PhoneAlign.Middle);
        return p;
    }
    static readonly string[] tags = ["", "$s_saletag_new", "$s_saletag_hot", "$s_saletag_event", "$s_saletag_sale", "$s_saletag_special"];

    int BuildColors(PhoneList l)
    {
        var f = View.Colors;
        if (f.Refusal != null) return Kit.Paragraph(l.Parts, "refusal", [new PhoneRun(PhoneMarkup.Text(T(f.Refusal)), Soft)], M.Text(44), 0, M.Gap, l.View.W) + M.Gap;
        int y = 0;
        if (!f.Mixing && f.Chosen >= 0) y = Told(l, View.ColorTip(f.Chosen), null);
        return Fighting(l, PhoneColorField.Build(Kit, l.Parts, f, y, l.View.W, !View.IsSkin, T(BeautyView.BasicWord), T(BeautyView.OwnWord), Off));
    }

    int BuildChoice(PhoneList l)
    {
        int g = M.Gap, width = l.View.W, tile = Math.Max(M.S(300), 2 * M.Tap), y = 0;
        for (int i = 0; i < 2; i++)
        {
            bool now = i == 1, on = View.TakesNew == now;
            var look = now ? View.New : View.Old;
            var card = Card("choice " + Id(i), new PhoneRect(0, y, width, tile + 2 * g), () => View.LookAt(now), on ? PhoneLook.CardOn : PhoneLook.Card);
            (card.Chosen, card.Why, card.Row) = (on, Off, "choices");
            var inner = new PhoneRect(g, y + g, tile, tile);
            card.Icons.Add(new PhoneIcon(PhoneIcon.Fill, inner, look.SkinGround ? SkinGround : TileGround));
            if (!string.IsNullOrEmpty(look.Icon)) card.Icons.Add(new PhoneIcon(look.Icon, inner) { WhenRead = true });
            string[] rows = look.Name.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            int size = M.S(46), pitch = PhoneKit.LinePitch(size), x = inner.Right + 2 * g;
            for (int k = 0; k < rows.Length; k++) Kit.Put(card, PhoneMarkup.Text(rows[k]), size, k == 0 && rows.Length > 1 ? PhoneKit.Gold : PhoneKit.White, x, y + g + tile / 2 + (2 * k - rows.Length + 1) * pitch / 2, width - x - g);
            l.Parts.Add(card);
            y += tile + 3 * g;
        }
        return Kit.Paragraph(l.Parts, "notice", [new PhoneRun(PhoneMarkup.Text(T(BeautyView.ChoiceNotice)), PhoneKit.White)], M.Text(40), 0, y, width) + g;
    }

    void BuildSide()
    {
        if (View.Custom is not { } c) return;
        side.Parts.Add(new PhonePart { Name = "paper", Kind = PhoneKind.Panel, Look = PhoneLook.Panel, Box = side.Box });
        if (film.H > 0)
        {
            var ground = new PhonePart { Name = "film", Kind = PhoneKind.Picture, Look = PhoneLook.None, Box = film };
            ground.Icons.Add(new PhoneIcon(PhoneIcon.Fill, film, 0xffffff));
            side.Parts.Add(ground);
        }
        side.Parts.Add(Kit.Text("change name", c.Name, M.Text(48), PhoneKit.White, options.Box.X, options.Box.Y - M.Gap - M.Text(56) / 2, width: options.Box.W));
    }

    void BuildOptions()
    {
        var l = options.List;
        l.Clear();
        l.Rim = M.Rim;
        l.View = new PhoneRect(options.Box.X, options.Box.Y, options.Box.W - M.S(20), options.Box.H);
        int y = View.Custom is { } c ? PhoneCustomRows.Build(Kit, l.Parts, c, 0, l.View.W, T, Off) : 0;
        l.Row = PhoneKit.LinePitch(M.Text(42));
        l.Content = Math.Max(0, y - M.Gap);
        l.Bar = l.Content > l.View.H ? new PhoneRect(options.Box.Right - M.S(6), options.Box.Y, M.S(6), options.Box.H) : default;
        l.Sized();
    }
}

/// <summary>The stage side of <see cref="PhoneBeautyWindow"/>: only its panels take a finger, the rest of the screen turns the character.</summary>
public sealed class PhoneBeautyHost : PhoneProgressHost
{
    readonly PhoneBeautyWindow page;
    AsSprite side;
    PhoneTextLine line;
    (double X, double Y, double Scale) place = (0, 0, 1);

    public PhoneBeautyHost(BeautyShopDialogController controller, PhoneBeautyWindow page) : base(controller, page, () => { if (controller.Native == page.View) controller.Native = null; })
    {
        this.page = page;
        controller.Native = page.View;
        page.View.Moved += Fit;
    }

    protected override void Built(AsMovieClip e)
    {
        base.Built(e);
        side = Box(e, "m_custom", 1, 1);
        line = WrittenLine(e, "m_find", page.SearchTextSize, BeautyView.FindChars);
        page.Line = line;
        line.Changed += () => { page.FindTyped(); PlaceAgain(); };
        line.FocusChanged += _ => { page.FindFocus(); PlaceAgain(); };
        page.View.Moved += SyncFind;
        Fit();
    }

    // what a new look list starts with is an empty search
    void SyncFind()
    {
        if (line != null && !line.Focused && line.Text != page.View.Find) line.SetText(page.View.Find);
        PlaceAgain();
    }

    protected override void Placed(double x, double y, double scale)
    {
        place = (x, y, scale);
        Fit();
        if (line != null && !page.FindText.Empty) PlaceField(line.Field, page.FindText, page.SearchTextSize);
    }

    void Fit()
    {
        if (side == null) return;
        var r = page.Side;
        side.visible = !r.Empty;
        CreateWindowHost.Put(side, (r.X - place.X) / place.Scale, (r.Y - place.Y) / place.Scale, Math.Max(1, r.W) / place.Scale, Math.Max(1, r.H) / place.Scale);
    }
}
