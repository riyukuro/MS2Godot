using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The attendance laid out for fingers: the events with what their buttons do left, under the thumb, the days of the chosen one right.
/// What it shows and what a tap does is <see cref="AttendGiftView"/>'s, as for the window with a mouse.
/// </summary>
public sealed class PhoneAttendGiftWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double EventsWidth = 760, EventHigh = 150;
    public const string TitlePicture = "component_v1#export_common_mainmanu@440";
    public static readonly string[] Pictures = [TitlePicture];

    readonly PhoneArea events, days;
    public AttendGiftView View { get; } = new();
    public override WindowView Shown => View;
    public PhoneArea Events => events;
    public PhoneArea Days => days;

    public PhoneAttendGiftWindow(PhoneKit kit) : base(kit)
    {
        int left = M.S(EventsWidth);
        events = AddArea("events", Inside.X, left);
        days = AddArea("days", Inside.X + left + M.Gap, Inside.W - left - M.Gap);
        View.Moved = Changes;
        Take(View);
    }

    public override void Start() { SetTitle(T("$s_attend_gift_title"), TitlePicture); MarkAll(); }

    int shown = -1;
    void Changes()
    {
        Mark(events);
        Mark(days);
        if (shown == View.Chosen) return;
        shown = View.Chosen;
        if (PopupName != null) ClosePopup();
    }

    protected override void Build(PhoneArea area)
    {
        if (area == events) BuildEvents(); else if (area == days) BuildDays();
    }

    void BuildEvents()
    {
        var content = ContentOf(events);
        int g = M.Gap, y = content.Y, high = Math.Max(M.S(EventHigh), M.Tap);
        for (int i = 0; i < View.Events.Count; i++)
        {
            int n = i;
            bool on = i == View.Chosen;
            string[] lines = View.Events[i].Split('\n', 2);
            var p = Card("event " + Id(i), new PhoneRect(content.X, y, content.W, high), View.Single || on ? null : () => View.PickEvent(n), on ? PhoneLook.CardOn : PhoneLook.Card);
            p.Chosen = on;
            if (lines.Length > 1) Kit.Put(p, lines[1], M.S(42), PhoneKit.White, p.Box.X + 2 * g, y + high / 2 - M.S(28), content.W - 4 * g);
            Kit.Put(p, lines[0], M.S(36), Soft, p.Box.X + 2 * g, y + high / 2 + M.S(lines.Length > 1 ? 32 : 0), content.W - 4 * g);
            events.Parts.Add(p);
            y += high + g;
        }
        y = Kit.Paragraph(events.Parts, "period", [new PhoneRun(PhoneMarkup.Text(View.Period), PhoneKit.White)], M.S(36), content.X + g, y + g, content.W - 2 * g);

        int foot = FootTop;
        var buttons = new List<PhoneKit.Cell>();
        if (View.PayLabel is { } pay) buttons.Add(new("pay", PhoneMarkup.Text(pay).Trim(), View.Pay, View.CanPay ? null : T(WaitLabel), CoinOf(pay), PhoneLook.Yellow));
        if (View.UseLabel is { } use) buttons.Add(new("use", PhoneMarkup.Text(use), View.Use, View.CanUse ? null : PhoneMarkup.Text(use), Look: PhoneLook.Yellow));
        if (buttons.Count > 0) Kit.ButtonRow(events.Parts, "buttons", FootOf(events), buttons, M.S(40), M.S(50));
        else foot += M.Foot;
        if (View.HasDetail)
        {
            int tall = FootOf(events).H;
            foot -= tall + (buttons.Count > 0 ? g : 0);
            events.Parts.Add(Kit.Button("detail", new PhoneRect(content.X, foot, content.W, tall), T("$s_attend_gift_detail"), View.Detail, size: M.S(40)));
        }
        var (note, size) = Kit.Fit(PhoneMarkup.Text(T("$s_attend_gift_message")), M.S(36), content.W - 2 * g, M.S(140), 3);
        int pitch = PhoneKit.LinePitch(size);
        if (foot - g - note.Length * pitch < y) return;
        for (int i = 0; i < note.Length; i++)
            events.Parts.Add(Kit.Text("note " + Id(i), note[i], size, Soft, content.X + g, foot - g - (note.Length - i) * pitch + pitch / 2, width: content.W - 2 * g));
    }

    /// <summary>The coin a button's words begin with.</summary>
    static string CoinOf(string label) => label.Contains("icon_merat", StringComparison.Ordinal) ? "export_icon_merat" : label.Contains("icon_meso", StringComparison.Ordinal) ? "export_icon_meso" : null;

    void BuildDays()
    {
        const int across = AttendGiftWindow.InRow, down = AttendGiftDialogController.SlotCount / across;
        var content = ContentOf(days);
        int g = M.Gap, high = (FootTop + M.Foot - content.Y - (down - 1) * g) / down, line = M.S(60) + g, slot = Math.Min(high - line - g / 2, Math.Max(M.S(170), M.Tap));
        for (int i = 0; i < View.Days.Count; i++)
        {
            var d = View.Days[i];
            int x = content.X + (int)Math.Round(i % across * (content.W + g) / (double)across), right = content.X + (int)Math.Round((i % across + 1) * (content.W + g) / (double)across) - g, y = content.Y + i / across * (high + g);
            var p = Card("day " + Id(i + 1), new PhoneRect(x, y, right - x, high), d.Gift == null ? null : () => ShowItem(d.Gift, days), d.Now ? PhoneLook.CardOn : PhoneLook.Card);
            int room = (right - x) / 2 - 2 * g;
            Kit.Put(p, Id(i + 1), M.S(42), d.Past ? PhoneKit.OffInk : PhoneKit.Gold, x + 2 * g, y + line - M.S(30), room);
            if (d.Taken) Kit.Put(p, "\u2713", M.S(50), Good, right - 2 * g, y + line - M.S(30), room, align: PhoneAlign.Right);
            days.Parts.Add(p);
            if (d.Gift != null) days.Parts.Add(ItemAt("item " + Id(i + 1), new PhoneRect(x + (right - x - slot) / 2, y + line + (high - line - slot) / 2, slot, slot), d.Gift, days));
        }
    }
}
