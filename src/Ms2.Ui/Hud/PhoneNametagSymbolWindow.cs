using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The name's symbols laid out for fingers: cards with what each asks for. A tap chooses one, the button below puts it over the
/// name; a held finger, or a tap on one that is not earned, tells about it.</summary>
public sealed class PhoneNametagSymbolWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double LeastWidth = 900, Picture = 96;
    /// <summary>A symbol by the name of its picture.</summary>
    const string Sign = "commonNameTag#nametag_medium_mark_", Earned = "@normal";
    /// <summary>The game's data names the symbols: all the movie has, as they are before and after they are earned.</summary>
    public static readonly string[] Pictures = [Sign + "*", Sign + "*" + Earned];
    const uint Dim = 0x9a9a9a;

    readonly PhoneArea list;
    public PhoneArea List => list;
    public NametagSymbolView View { get; }
    public override WindowView Shown => View;

    public PhoneNametagSymbolWindow(PhoneKit kit, NametagSymbolView view) : base(kit)
    {
        View = view;
        list = AddArea("symbols", Inside.X, Inside.W, true);
        view.Moved = () => Mark(list);
        Take(view);
    }

    public override void Start()
    {
        SetTitle(T("$s_nametag_symbol_title"), null);
        MarkAll();
    }

    protected override void Build(PhoneArea area)
    {
        if (area != list) return;
        int g = M.Gap;
        var content = ContentOf(list);
        var l = list.List;
        int columns = Math.Max(1, (content.W + g) / (M.S(LeastWidth) + g)), wide = (content.W - (columns - 1) * g) / columns, count = View.Symbols.Count, rows = (count + columns - 1) / columns;
        int pic = M.S(Picture), name = M.S(44), size = M.S(36), line = PhoneKit.LinePitch(size), high = Rows(l, content, Math.Max(M.Tap, PhoneKit.LinePitch(name) + 2 * line + 2 * g), rows);
        for (int i = 0; i < count; i++)
        {
            int row = i;
            var s = View.Symbols[i];
            var p = Card("symbol " + Id(s.Id), new PhoneRect(i % columns * (wide + g), i / columns * l.Row, wide, high), () => View.Choose(row), i == View.Chosen ? PhoneLook.CardOn : PhoneLook.Card);
            (p.Hold, p.Key) = (() => About(row), i == View.Chosen ? "on" : "");
            p.Icons.Add(new PhoneIcon(IconOf(s), new PhoneRect(p.Box.X + g, p.Box.Y + (high - pic) / 2, pic, pic), s.Locked ? Dim : PhoneKit.White));
            int x = p.Box.X + 2 * g + pic, room = wide - 3 * g - pic;
            var lines = string.IsNullOrEmpty(s.Text) ? [] : Kit.Fit(PhoneMarkup.Text(s.Text).Replace('\n', ' '), size, room, 2 * line + M.S(8), 2).Lines;
            int y = p.Box.Y + high / 2 - (PhoneKit.LinePitch(name) + lines.Length * line) / 2;
            Kit.Put(p, PhoneMarkup.Text(s.Title), name, s.Locked ? PhoneKit.Quiet : PhoneKit.White, x, y + PhoneKit.LinePitch(name) / 2, room, cut: true);
            y += PhoneKit.LinePitch(name);
            foreach (string text in lines) { Kit.Put(p, text, size, PhoneKit.Quiet, x, y + line / 2, room, cut: true); y += line; }
            l.Parts.Add(p);
        }
        Barred(list);
        if (!shown && count > 0) { shown = true; l.Scroll.Jump(Math.Clamp(View.Chosen / columns * l.Row, 0, Math.Max(0, l.Content - l.View.H))); }
        Kit.ButtonRow(list.Parts, "foot", FootOf(list), [new("accept", T("$s_common_confirm"), View.Accept, Look: PhoneLook.Yellow)], M.S(46));
    }
    bool shown;

    static string IconOf(in NameSymbol s) => Sign + s.Icon + (s.Locked ? "" : Earned);

    void About(int row)
    {
        var s = View.Symbols[row];
        Sheet.Clear();
        (Sheet.Name, Sheet.Slot) = (PhoneMarkup.Text(s.Title), 0);
        foreach (string text in new[] { s.Text, s.Buff })
            if (!string.IsNullOrEmpty(text)) foreach (string part in PhoneMarkup.Text(text).Split('\n')) if (part.Length > 0) Sheet.Lines.Add(new PhoneLine(PhoneLineKind.Main, part, text == s.Buff ? Good : Soft));
        ShowSheet(list, p => p.Icons.Add(new PhoneIcon(IconOf(s), p.Box.Less(M.S(14)))));
    }
}
