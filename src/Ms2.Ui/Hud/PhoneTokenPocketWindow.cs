using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The token pocket laid out for fingers: a panel in the middle of the darkened screen, with a row per currency: sign, name, amount.
/// A finger cannot stay over a row to ask what it is, so a tap opens the row and the text stands under it.
/// </summary>
public sealed class PhoneTokenPocketWindow : PhoneWindow
{
    /// <summary>The width the layout needs at the reference height, between the safe edges.</summary>
    public const int LayoutWidth = PhoneMenuWindow.LayoutWidth;
    public static readonly string[] Pictures = [.. TokenCurrency.Signs];
    const string Form = "pocket";
    const uint Told = 0xc8c8c8;

    public TokenPocketModel Model { get; }
    /// <summary>The client's text for a key.</summary>
    public Func<string, string> Translate = static key => key;
    /// <summary>The currency whose text is shown, 0 for none.</summary>
    public int Opened { get; private set; }

    protected override bool Framed => false;
    protected override void Build(PhoneArea area) { }

    public PhoneTokenPocketWindow(PhoneKit kit) : base(kit) =>
        Model = new TokenPocketModel { CoversStage = true, Size = () => (M.Screen.Width, M.Screen.Height), Changed = Refresh };

    public void Start() => OpenPopup(Form, new PhoneRect(0, 0, M.Screen.Width, M.Screen.Height), Lay);
    public void Closed() { left = true; Rest(); }
    public void Refresh() { if (PopupName == Form) Mark(Popup); }

    bool left;
    /// <summary>Back and a tap beside the panel close it.</summary>
    protected override void PopupClosed() { if (!left) CloseAsked?.Invoke(); }

    void Turn(int currency)
    {
        Opened = Opened == currency ? 0 : currency;
        Refresh();
    }

    int TextSize => M.Text(38);

    void Lay()
    {
        int g = M.Gap, wide = Math.Min(M.S(1100), M.SafeRight - M.SafeLeft - 2 * g), inner = wide - 2 * g, title = M.Foot;
        int row = M.Hit(96), pitch = row + M.RowGap, written = inner - 4 * g;
        // room is kept for the longest text, so that the rows stay where they are when one is opened
        int most = 0, open = 0;
        var told = new List<PhoneRun[]>();
        foreach (var r in Model.Rows)
        {
            var lines = TextOf(r, written);
            int h = lines.Count == 0 ? 0 : lines.Count * PhoneKit.LinePitch(TextSize) + 2 * g;
            most = Math.Max(most, h);
            if (r.Currency == Opened) (told, open) = (lines, h);
        }
        int content = Math.Max(0, Model.Rows.Count * pitch - M.RowGap), room = M.SafeBottom - M.SafeTop - 2 * g, frame = 2 * g + title + g;
        int high = Math.Min(room, frame + content + open), whole = Math.Min(room, frame + content + most);
        int x = M.SafeLeft + (M.SafeRight - M.SafeLeft - wide) / 2, y = M.SafeTop + g + (room - whole) / 2;
        var inside = PopupPanel(x, y, wide, high);
        Popup.Parts.Add(Kit.Text("title", Translate("$s_token_pocket_title"), M.Big, PhoneKit.Gold, inside.X + inside.W / 2, inside.Y + title / 2, PhoneAlign.Middle, inner - 2 * g));
        Popup.Parts.Add(Kit.Divider(inside.X, inside.Y + title, inside.W));

        var list = Popup.List;
        int top = inside.Y + title + g;
        list.View = new PhoneRect(inside.X, top, inside.W, inside.Bottom - top);
        list.Row = open > 0 ? 0 : pitch;      // an opened text is no whole number of rows: the list then rests anywhere
        list.Content = content + open;
        list.Bar = new PhoneRect(Popup.Box.Right - M.S(11), top, M.S(6), list.View.H);
        int at = 0, sign = M.S(56), widest = 0;
        bool below = false;
        foreach (var r in Model.Rows) widest = Math.Max(widest, SignWidth(r, sign));
        foreach (var r in Model.Rows)
        {
            bool on = r.Currency == Opened;
            int currency = r.Currency, middle = at + row / 2, w = SignWidth(r, sign);
            var p = new PhonePart
            {
                Name = "token " + currency, Kind = PhoneKind.Button, Look = on ? PhoneLook.CardOn : PhoneLook.Card,
                Box = new PhoneRect(0, at, inner, row), Row = below ? "tokens below" : "tokens", Key = r.TextKey, Tap = () => Turn(currency),
            };
            if (w > 0) p.Icons.Add(new PhoneIcon(r.Icon, new PhoneRect(2 * g, middle - sign / 2, w, sign)));
            double taken = Kit.Put(p, r.Amount, M.Big, PhoneKit.White, inner - 2 * g, middle, inner * 0.5, align: PhoneAlign.Right);
            int from = 2 * g + widest + 2 * g;
            Kit.Put(p, NameOf(Translate(r.TextKey)), M.S(44), PhoneKit.OnCell, from, middle, inner - 2 * g - taken - 2 * g - from);
            list.Parts.Add(p);
            at += pitch;
            if (!on || told.Count == 0) continue;
            int line = PhoneKit.LinePitch(TextSize), ty = at + g - M.RowGap;
            for (int i = 0; i < told.Count; i++, ty += line) list.Parts.Add(Kit.Line("text " + i, told[i], TextSize, 2 * g, ty, line));
            list.Sized();
            list.Show(new PhonePart { Name = "opened", Box = new PhoneRect(0, p.Box.Y, inner, Math.Min(row + open, list.View.H)) });
            at += open;
            below = true;
        }
        if (open > 0 || list.Scroll.Held || list.Scroll.Running) return;
        list.Sized();
        if (list.Scroll.Offset < list.Scroll.Max) list.Scroll.Jump(list.Scroll.Offset / pitch * pitch);     // shut again: at whole rows
    }

    int SignWidth(in TokenPocketRow r, int high) => (int)Math.Round(high * Kit.Font.Shape(r.Icon));

    /// <summary>What a currency is for: its text without the name it begins with.</summary>
    List<PhoneRun[]> TextOf(in TokenPocketRow r, int width)
    {
        var lines = new List<PhoneRun[]>();
        var text = PhoneMarkup.Plain(Translate(r.TextKey), Told);
        for (int i = 1; i < text.Count; i++) lines.AddRange(Kit.Wrap(text[i].Runs, TextSize, width));
        return lines;
    }

    /// <summary>A currency's name: its text begins with it, in a colour of its own.</summary>
    public static string NameOf(string text) => PhoneMarkup.Plain(text, 0) is [{ Runs: [var first, ..] }, ..] ? first.Text.Trim() : "";
}
