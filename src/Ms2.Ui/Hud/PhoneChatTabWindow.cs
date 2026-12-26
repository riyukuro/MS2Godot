using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The settings of a chat tab laid out for fingers: at the left its name and how the chat looks, at the right the messages it
/// shows, each group under its own switch.</summary>
public sealed class PhoneChatTabWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double SwitchLeast = 520;

    readonly PhoneArea look, messages;
    public PhoneArea Look => look;
    public PhoneArea Messages => messages;
    public ChatTabView View { get; }
    public override WindowView Shown => View;
    /// <summary>The name's field is elsewhere.</summary>
    public Action PlacesChanged = static () => { };

    public PhoneChatTabWindow(PhoneKit kit, ChatTabView view) : base(kit)
    {
        View = view;
        int wide = (Inside.W - M.Gap) * 9 / 20;
        look = AddArea("look", Inside.X, wide, true);
        messages = AddArea("messages", Inside.X + wide + M.Gap, Inside.W - wide - M.Gap, true);
        view.Moved = () => { Mark(look); Mark(messages); };
        Take(view);
    }

    public override void Start()
    {
        SetTitle(T(ChatTabView.TitleLabel), null);
        MarkAll();
        PlacesChanged();
    }

    protected override bool LeaveSearch()
    {
        if (View.Line is not { Focused: true } line) return false;
        line.Focus(false);
        return true;
    }

    protected override void Build(PhoneArea area)
    {
        if (area == look) BuildLook(); else if (area == messages) BuildMessages();
    }

    // ---- the name and the look

    public int NameSize => M.S(46);
    int Letters => M.S(42);
    PhoneRect NameLine => new(look.Box.X + M.Gap, look.Box.Y + M.Gap, look.Box.W - 2 * M.Gap, M.Tap);
    int NameWidth => Math.Min(NameLine.W / 2, (int)Math.Ceiling(Kit.Width(T(ChatTabView.NameLabel), Letters)) + 3 * M.Gap);
    PhoneRect NameBox => NameLine is var b ? b with { X = b.X + NameWidth, W = b.W - NameWidth } : default;
    /// <summary>Where the name is written.</summary>
    public PhoneRect NameTextBox => NameBox is var b ? new PhoneRect(b.X + 2 * M.Gap, b.Y, b.W - 4 * M.Gap, b.H) : default;

    void BuildLook()
    {
        int g = M.Gap;
        bool writes = View.Line is { Focused: true };
        look.Parts.Add(Kit.Text("name label", T(ChatTabView.NameLabel), Letters, PhoneKit.Gold, NameLine.X + g, NameLine.Y + NameLine.H / 2, width: NameWidth - 2 * g));
        var field = new PhonePart { Name = "name", Kind = PhoneKind.Field, Look = PhoneLook.Field, Box = NameBox, Chosen = writes, Tap = () => View.Line?.Focus(true) };
        // a text being written is drawn by its field
        if (!writes && View.Name is { Length: > 0 } text)
        {
            var t = NameTextBox;
            string s = Kit.Cut(text, NameSize, t.W);
            field.Texts.Add(new PhoneText(s, NameSize, PhoneKit.White, t.X + Kit.Written(s, NameSize) - Kit.Written("H", NameSize), t.Y + t.H / 2));
        }
        look.Parts.Add(field);

        var l = look.List;
        l.Clear();
        l.Rim = M.Rim;
        // the frame of the name being written reaches into the gap
        int top = NameLine.Bottom + 2 * g;
        l.View = new PhoneRect(NameLine.X, top, NameLine.W, look.Box.Bottom - g - top);
        l.Row = M.Tap + g;
        int w = l.View.W, y = 0, label = Math.Min(w * 2 / 5, (int)Math.Ceiling(Math.Max(Kit.Width(T(ChatTabView.AlphaLabel), Letters), Kit.Width(T(ChatTabView.FontLabel), Letters))) + 4 * g);
        y = Slide("alpha", ChatTabView.AlphaLabel, View.Alpha + "%", View.AlphaShare, View.PickAlpha, y);
        y = Slide("font", ChatTabView.FontLabel, Id(View.FontSize), View.FontShare, View.PickFont, y);
        l.Parts.Add(Kit.Text("damage", T(ChatTabView.DamageLabel), Letters, PhoneKit.Gold, g, y + M.S(34), width: w - 2 * g));
        y += M.S(68);
        int half = (w - g) / 2;
        l.Parts.Add(Tick("show", new PhoneRect(0, y, half, M.Tap), ChatTabView.ShowLabel, View.ShowsDamage, () => View.PickDamage(true), PhoneOptionWindow.DotOn, PhoneOptionWindow.DotOff));
        l.Parts.Add(Tick("hide", new PhoneRect(half + g, y, w - half - g, M.Tap), ChatTabView.HideLabel, !View.ShowsDamage, () => View.PickDamage(false), PhoneOptionWindow.DotOn, PhoneOptionWindow.DotOff));
        y += l.Row;
        l.Parts.Add(Tick("entire", new PhoneRect(0, y, w, M.Tap), ChatTabView.EntireLabel, View.Entire, View.PickEntire));
        l.Content = y + M.Tap;
        Barred(look);

        int Slide(string name, string key, string value, double share, Action<double> pick, int at)
        {
            var card = Card(name, new PhoneRect(0, at, w, M.Tap), null);
            Kit.Put(card, T(key), Letters, PhoneKit.White, 2 * g, at + M.Tap / 2, label - 3 * g);
            int number = (int)Math.Ceiling(Kit.Width("100%", Letters)) + 3 * g;
            Kit.Put(card, value, Letters, PhoneKit.Gold, w - 2 * g, at + M.Tap / 2, number, align: PhoneAlign.Right);
            l.Parts.Add(card);
            Kit.Slider(l.Parts, name, new PhoneRect(label, at, w - label - number - g, M.Tap), share, pick);
            return at + l.Row;
        }
    }

    // ---- the messages

    readonly List<(ChatSwitch Of, int Row, int Column, bool Whole)> places = new();

    void BuildMessages()
    {
        int g = M.Gap;
        var content = ContentOf(messages);
        var l = messages.List;
        int columns = Math.Max(1, (content.W + g) / (M.S(SwitchLeast) + g)), wide = (content.W - (columns - 1) * g) / columns, row = 0, column = 0;
        places.Clear();
        for (int i = 0; i < ChatTabView.Count; i++)
        {
            var s = (ChatSwitch)i;
            if (!View.Has(s)) continue;
            // one that stands for others has a line of its own
            bool whole = ChatTabView.LineOf(s).Depth == 0 || s == ChatSwitch.Community;
            if (whole && column > 0 || column == columns) (row, column) = (row + 1, 0);
            places.Add((s, row, column, whole));
            // the one after the community's own begins a line
            if (whole || s == ChatSwitch.OtherNews) (row, column) = (row + 1, 0); else column++;
        }
        int high = Rows(l, content, M.Tap, column > 0 ? row + 1 : row);
        foreach (var (s, at, c, whole) in places)
        {
            var line = ChatTabView.LineOf(s);
            var box = new PhoneRect(c * (wide + g), at * l.Row, whole ? content.W : wide, high);
            l.Parts.Add(Tick("switch " + Id((int)s), box, line.Label, View.On(s), () => View.Press(s), look: line.Depth == 0 ? PhoneLook.CellOn : PhoneLook.Cell));
        }
        Barred(messages);
        Kit.ButtonRow(messages.Parts, "foot", FootOf(messages), [new("apply", T(ChatTabView.ApplyLabel), View.Apply, View.CanApply ? null : ""), new("accept", T(ChatTabView.OkLabel), View.Ok, Look: PhoneLook.Yellow)], M.S(46));
    }
}
