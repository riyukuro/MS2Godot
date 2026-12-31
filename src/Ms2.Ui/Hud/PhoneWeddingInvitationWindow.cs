using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The wedding invitation laid out for fingers: the card on the left, who gets one on the right with the buttons to pick people and to send.
/// What it shows and reports is <see cref="WeddingInvitationView"/>'s, as for the window with a mouse.
/// </summary>
public sealed class PhoneWeddingInvitationWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    public static readonly string[] Pictures = [PhoneWeddingWindow.TitlePicture];

    readonly PhoneArea card, people;
    public WeddingInvitationView View { get; } = new();
    public override WindowView Shown => View;
    /// <summary>The names of those who get an invitation.</summary>
    public PhoneArea People => people;
    public PhoneArea CardArea => card;

    public PhoneWeddingInvitationWindow(PhoneKit kit) : base(kit)
    {
        int wide = (Inside.W - M.Gap) / 2;
        card = AddArea("card", Inside.X, wide, true);
        people = AddArea("people", Inside.X + wide + M.Gap, Inside.W - wide - M.Gap, true);
        View.Moved = MarkAll;
        Take(View);
    }

    public override void Start() { SetTitle(T(WeddingInvitationView.Title), PhoneWeddingWindow.TitlePicture); MarkAll(); }

    protected override void Build(PhoneArea area)
    {
        if (area == card) BuildCard();
        else BuildPeople();
    }

    /// <summary>The list of an area as one page of free parts.</summary>
    PhoneList Page(PhoneArea area, int y, int bottom)
    {
        var c = ContentOf(area);
        var l = area.List;
        l.Clear();
        l.View = new PhoneRect(c.X, y, c.W, bottom - y);
        (l.Row, l.Rim) = (0, M.Rim);
        return l;
    }

    void BuildCard()
    {
        int g = M.Gap;
        var l = Page(card, ContentOf(card).Y, FootTop + M.Foot);
        var t = View.Card;
        int wide = l.View.W - 2 * g, y = g;
        y = Kit.Paragraph(l.Parts, "couple", [new PhoneRun(PhoneMarkup.Text(t.Groom), PhoneKit.Gold), new PhoneRun(PhoneMarkup.Text("  ♥  "), Heart), new PhoneRun(PhoneMarkup.Text(t.Bride), PhoneKit.Gold)], M.Text(50), g, y, wide) + g;
        y = Kit.Paragraph(l.Parts, "words", [new PhoneRun(PhoneMarkup.Text(t.Words), PhoneKit.White)], M.Text(42), g, y, wide) + 2 * g;
        y = Line(l, "hall", T(WeddingInvitationView.HallLabel), t.Hall, y, wide);
        y = Line(l, "date", T(WeddingInvitationView.DateLabel), t.Date, y, wide);
        l.Content = y;
        Barred(card);
    }
    const uint Heart = 0xff7fa8;

    int Line(PhoneList l, string name, string label, string value, int y, int wide)
    {
        int g = M.Gap;
        y = Kit.Paragraph(l.Parts, name + " label", [new PhoneRun(PhoneMarkup.Text(label), Soft)], M.Text(36), g, y, wide);
        return Kit.Paragraph(l.Parts, name, [new PhoneRun(PhoneMarkup.Text(value), PhoneKit.White)], M.Text(42), g, y, wide) + g;
    }

    void BuildPeople()
    {
        int g = M.Gap;
        var c = ContentOf(people);
        var foot = FootOf(people);
        int y = Kit.Paragraph(people.Parts, "heading", [new PhoneRun(PhoneMarkup.Text(T(WeddingGuestView.Title)), PhoneKit.Gold)], M.Text(46), c.X + g, c.Y, c.W - 2 * g) + g;
        var l = Page(people, y, FootTop - g);
        if (View.Receivers.Length != 0) l.Content = Kit.Paragraph(l.Parts, "names", [new PhoneRun(PhoneMarkup.Text(View.Receivers), PhoneKit.White)], M.Text(42), g, g, l.View.W - 2 * g) + g;
        Barred(people);
        bool waits = View.Waits();
        Kit.ButtonRow(people.Parts, "foot", foot,
        [
            new("add", T(WeddingInvitationView.AddLabel), () => View.PopupAsked()),
            new("send", T(WeddingInvitationView.SendLabel), View.Send, waits ? T(WaitLabel) : null, Look: PhoneLook.Yellow),
        ], M.S(44));
    }
}

/// <summary>The page on the stage of the dialogs.</summary>
public sealed class PhoneWeddingInvitationHost : PhoneProgressHost
{
    public PhoneWeddingInvitationHost(WeddingInvitationDialogController c, PhoneWeddingInvitationWindow page) : base(c, page, () => { if (c.Native == page.View) c.Native = null; }) => c.Native = page.View;
}
