using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The quests of an alliance laid out for fingers: the officer with the player's fame left, the quests right with their buttons under the
/// thumb. What it shows and what a tap does is <see cref="AllianceQuestView"/>'s, as for the window with a mouse.
/// </summary>
public sealed class PhoneAllianceQuestWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double OfficerWidth = 700, RowHigh = 264, ButtonsWidth = 330, FootText = 42;
    const uint Filled = 0x4f9be0, Speaker = 0xbdff64;
    public const string TitlePicture = "component_v1#export_common_mainmanu@500";
    public static readonly string[] Pictures = [TitlePicture, Ticket];

    readonly PhoneArea officer, quests;
    public PhoneArea Officer => officer;
    public PhoneArea Quests => quests;
    public AllianceQuestView View { get; } = new();
    public override WindowView Shown => View;

    public PhoneAllianceQuestWindow(PhoneKit kit) : base(kit)
    {
        int left = M.S(OfficerWidth);
        officer = AddArea("officer", Inside.X, left);
        quests = AddArea("quests", Inside.X + left + M.Gap, Inside.W - left - M.Gap, true);
        View.Moved = Changes;
        Take(View);
    }

    public override void Start() { SetTitle(View.Title, TitlePicture); MarkAll(); }

    void Changes(AllianceChange what)
    {
        if ((what & AllianceChange.Head) != 0) SetTitle(View.Title, TitlePicture);
        if ((what & (AllianceChange.Head | AllianceChange.Officer)) != 0) Mark(officer);
        if ((what & AllianceChange.Rows) != 0) Mark(quests);
    }

    protected override void Build(PhoneArea area) { if (area == officer) BuildOfficer(); else if (area == quests) BuildQuests(); }

    void BuildOfficer()
    {
        var content = ContentOf(officer);
        int g = M.Gap, y = content.Y + M.S(30);
        officer.Parts.Add(Kit.Text("fame", PhoneMarkup.Text(View.Fame), M.S(42), PhoneKit.White, content.X + g, y, width: content.W - 2 * g));
        var gauge = new PhoneRect(content.X, y + M.S(40), content.W, M.S(56));
        var bar = new PhonePart { Name = "points", Kind = PhoneKind.Field, Look = PhoneLook.Field, Box = gauge };
        var inner = gauge.Less(M.S(5));
        if (View.Share > 0) bar.Icons.Add(new PhoneIcon(PhoneIcon.Fill, inner with { W = Math.Max(1, (int)Math.Round(inner.W * View.Share)) }, Filled));
        bar.Texts.Add(new PhoneText(View.Points, M.S(36), PhoneKit.White, gauge.X + gauge.W / 2, gauge.Y + gauge.H / 2, PhoneAlign.Middle, M.S(3)));
        officer.Parts.Add(bar);
        y = gauge.Bottom + g;
        // the words have the room they need, the officer what is left
        var words = PhoneMarkup.Paragraphs(View.Says, PhoneKit.White);
        int size = M.S(38), pitch = PhoneKit.LinePitch(size), room = content.W - 2 * g, lines = 0;
        foreach (var w in words) lines += Math.Max(1, Kit.Wrap(w, size, room).Count);
        int said = M.S(70) + lines * pitch + g, high = Math.Min(content.W, content.Bottom - y - said);
        if (View.Picture.Length > 0 && high >= M.S(120))
        {
            var card = Card("officer", new PhoneRect(content.X, y, content.W, high), View.Talk);
            int wide = (int)Math.Round(high * AllianceQuestWindow.OfficerWide / AllianceQuestWindow.OfficerHigh);
            card.Icons.Add(new PhoneIcon(View.Picture, new PhoneRect(content.X + (content.W - wide) / 2, y, wide, high)));
            officer.Parts.Add(card);
            y += high;
        }
        officer.Parts.Add(Kit.Text("name", PhoneMarkup.Text(View.Name), M.S(44), Speaker, content.X + g, y + M.S(38), width: room));
        y += M.S(70);
        int n = 0;
        foreach (var w in words) y = w.Count == 0 ? y + pitch : Kit.Paragraph(officer.Parts, "says " + Id(n++), w, size, content.X + g, y, room);
        officer.Parts.Add(Kit.Button("shop", FootOf(officer), T(AllianceQuestView.ShopLabel), View.Shop, PhoneLook.Grey, size: M.S(FootText)));
    }

    void BuildQuests()
    {
        var content = ContentOf(quests);
        var l = quests.List;
        int g = M.Gap;
        Kit.ButtonRow(quests.Parts, "all", FootOf(quests),
        [
            new("take all", T(AllianceQuestView.TakeAllLabel), View.TakeAll, View.CanTakeAll ? null : ""),
            new("end all", T(AllianceQuestView.EndAllLabel), View.EndAll, View.CanEndAll ? null : ""),
        ], M.S(FootText), M.S(50));
        if (View.Lacks.Length > 0)
        {
            Rows(l, content, content.H, 0);
            Kit.Said(quests.Parts, "lacks", PhoneMarkup.Lines(View.Lacks), M.S(46), Soft, content, content.W - 4 * g);
            Barred(quests);
            return;
        }
        // two buttons over each other need their height; without a ticket more quests are seen
        bool tickets = false;
        foreach (var r in View.Rows) tickets |= r.Ticket.Length > 0;
        int high = Rows(l, content, Math.Max(M.S(RowHigh), tickets ? 2 * M.Tap + 3 * g : M.Tap + 2 * g), View.Rows.Count), buttons = M.S(ButtonsWidth), slot = Math.Max(M.S(130), M.Tap);
        for (int i = 0; i < View.Rows.Count; i++)
        {
            int row = i;
            var r = View.Rows[i];
            string key = Id(r.Id);
            int top = i * l.Row, letter = r.Grade.Length == 1 ? M.S(96) : 0, x = 2 * g + letter, right = content.W - buttons - 2 * g;
            var p = Card("quest " + key, new PhoneRect(0, top, content.W, high), null, r.Covered ? PhoneLook.Cell : PhoneLook.Card);
            if (letter > 0) Kit.Put(p, r.Grade, M.S(76), PhoneKit.Gold, 2 * g + letter / 2 - g, top + high / 2, letter, align: PhoneAlign.Middle);
            int items = r.Items.Count * (slot + g), room = right - items - x - g;
            uint ink = r.Covered ? Soft : PhoneKit.White;
            Kit.Put(p, PhoneMarkup.Text(r.Name), M.S(44), PhoneKit.Gold, x, top + M.S(44), room);
            // under its name what is asked for, in two lines, and at the foot what it gives
            var (text, size) = Kit.Fit(PhoneMarkup.Text(r.Text), M.S(36), room, high - M.S(150), 3);
            int pitch = PhoneKit.LinePitch(size), first = top + (high - M.S(8)) / 2 - (text.Length - 1) * pitch / 2;
            for (int k = 0; k < text.Length; k++) p.Texts.Add(new PhoneText(text[k], size, ink, x, first + k * pitch));
            Kit.Put(p, PhoneMarkup.Text(r.Reward), M.S(36), Good, x, top + high - M.S(38), room);
            l.Parts.Add(p);
            for (int k = 0; k < r.Items.Count; k++) l.Parts.Add(ItemAt("item " + key + " " + Id(k), new PhoneRect(right - items + k * (slot + g), top + (high - slot) / 2, slot, slot), r.Items[k], quests, "items " + key));
            var place = new PhoneRect(content.W - buttons - g, top + g, buttons, high - 2 * g);
            if (r.Covered)
            {
                string why = PhoneMarkup.Lines(r.Cover);
                Kit.Said(l.Parts, "why " + key, why, M.S(34), Soft, place, why.Contains('\n') ? place.W : Kit.EvenWidth(why, M.S(34), place.W));
                continue;
            }
            string wait = r.Waits ? T(WaitLabel) : null;
            bool two = r.Ticket.Length > 0;
            int tall = two ? (place.H - g) / 2 : Math.Min(place.H, Math.Max(M.S(120), M.Tap));
            l.Parts.Add(Kit.Button("take " + key, new PhoneRect(place.X, two ? place.Y : top + (high - tall) / 2, place.W, tall), r.Button, () => { if (row < View.Rows.Count && View.Rows[row].Id == r.Id) View.Press(row); }, PhoneLook.Yellow, wait ?? (r.Enabled ? null : "")));
            if (two) l.Parts.Add(Kit.Button("ticket " + key, new PhoneRect(place.X, place.Bottom - tall, place.W, tall), PhoneMarkup.Text(r.Ticket), () => { if (row < View.Rows.Count && View.Rows[row].Id == r.Id) View.Pay(row); }, why: wait, icon: Ticket));
        }
        Barred(quests);
    }
    const string Ticket = "uialliancequestdialog#UIAllianceQuestDialog_coupon_btn/m_icon";
}
