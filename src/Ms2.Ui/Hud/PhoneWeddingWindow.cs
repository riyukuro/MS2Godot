using Ms2.Ui.Items;
using Ms2.Avm2.Flash;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The couple's window laid out for fingers: the couple with its picture and its intimacy left, the two notes, the missions or the skills
/// right. What it shows and what a tap does is <see cref="WeddingView"/>'s, as for the window with a mouse.
/// </summary>
public sealed class PhoneWeddingWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double CoupleWidth = 800, MissionHigh = 240, SkillHigh = 240, ButtonWidth = 270, PictureSize = 330;
    public const string TitlePicture = "uiweddingdialog#UIWeddingDialog_PageSkill_renderer/m_weddingIcon", NoPicture = "uiweddingdialog#UIWeddingDialog/m_profile", Pencil = "uiweddingdialog#UIWeddingDialog_edit";
    public static readonly string[] Pictures = [TitlePicture, NoPicture, Pencil];
    const uint Rose = 0xffb3c6, HintInk = 0x9aa3ae;

    readonly PhoneArea couple, page;
    public WeddingView View { get; } = new();
    public override WindowView Shown => View;
    public PhoneArea Couple => couple;
    public PhoneArea Page => page;

    /// <summary>Where the words of the own note stand, and their size.</summary>
    public PhoneRect NoteBox { get; private set; }
    public int LetterSize => M.S(46);
    public int LetterPitch => PhoneKit.LinePitch(LetterSize);
    /// <summary>The writing began, ended or its place changed.</summary>
    public Action FieldDue = static () => { };
    /// <summary>The note that is written was tapped, from the corner of its words.</summary>
    public Action<double, double> NoteTapped = static (_, _) => { };

    public PhoneWeddingWindow(PhoneKit kit) : base(kit)
    {
        int left = M.S(CoupleWidth);
        couple = AddArea("couple", Inside.X, left);
        page = AddArea("page", Inside.X + left + M.Gap, Inside.W - left - M.Gap, true);
        View.Moved = Changes;
        Take(View);
        // the note that is written is the innermost thing open
        View.Back = () =>
        {
            if (!View.Writing || PopupName != null) return StepBack();
            View.Drop();
            return true;
        };
    }

    public override void Start() { SetTitle(T("$s_wedding_dialog_title"), TitlePicture); MarkAll(); }

    int turn = -1;
    void Changes(WeddingChange what)
    {
        if ((what & (WeddingChange.Head | WeddingChange.Waits)) != 0) Mark(couple);
        var own = View.Tab switch { WeddingPage.Message => WeddingChange.Notes, WeddingPage.Mission => WeddingChange.Missions, _ => WeddingChange.Skills };
        if ((what & (own | WeddingChange.Tabs | WeddingChange.Waits)) != 0) Mark(page);
        if (turn != View.Turn)
        {
            turn = View.Turn;
            page.List.Scroll.Jump(0);
            if (PopupName != null) ClosePopup();
        }
        if ((what & WeddingChange.Notes) != 0) FieldDue();
    }

    protected override void Build(PhoneArea area)
    {
        if (area == couple) BuildCouple(); else if (area == page) BuildPage();
    }

    // ---- the couple

    void BuildCouple()
    {
        var c = ContentOf(couple);
        int g = M.Gap, picture = M.S(PictureSize), x = c.X + picture + 2 * g, room = c.Right - x, bottom = FootTop + M.Foot;
        var card = new PhonePart { Name = "names", Kind = PhoneKind.Panel, Look = PhoneLook.Card, Box = new PhoneRect(c.X, c.Y, c.W, picture + 2 * g) };
        card.Icons.Add(new PhoneIcon(View.Head.Picture is { Length: > 0 } own ? own : NoPicture, new PhoneRect(c.X + g, c.Y + g, picture, picture)) { Cut = true });
        couple.Parts.Add(card);
        int half = card.Box.H / 2;
        Lines(couple, "couple", View.Head.Names, M.S(42), PhoneKit.White, new PhoneRect(x, c.Y + g, room - g, half - g), 3);
        Lines(couple, "days", View.Head.Days, M.S(38), Rose, new PhoneRect(x, c.Y + half, room - g, half / 2 - g), 2);
        Lines(couple, "anniversary", View.Head.Anniversary, M.S(34), Soft, new PhoneRect(x, c.Y + half + half / 2 - g, room - g, half / 2), 2);

        int y = card.Box.Bottom + g, high = M.S(170);
        var love = new PhonePart { Name = "intimacy", Kind = PhoneKind.Panel, Look = PhoneLook.Card, Box = new PhoneRect(c.X, y, c.W, high) };
        double grade = Kit.Put(love, PhoneMarkup.Text(View.Love.Grade), M.S(42), Rose, c.Right - 2 * g, y + M.S(50), c.W / 3, align: PhoneAlign.Right);
        Kit.Put(love, PhoneMarkup.Text(View.Love.Exp), M.S(40), PhoneKit.White, c.X + 2 * g, y + M.S(50), c.W - 6 * g - Math.Max(grade, c.W / 4));
        couple.Parts.Add(love);
        Gauge(couple.Parts, "intimacy", new PhoneRect(c.X + 2 * g, y + M.S(94), c.W - 4 * g, M.S(46)), View.Love.Part, "");   // the line above says the numbers
        y += high + g;

        if (View.Head.Divorce)
        {
            var ask = new PhonePart { Name = "divorce", Kind = PhoneKind.Panel, Look = PhoneLook.Card, Box = new PhoneRect(c.X, y, c.W, M.Foot + 2 * g) };
            couple.Parts.Add(ask);
            int wide = Math.Max(M.S(ButtonWidth), M.Tap);
            Lines(couple, "asked", T("$s_wedding_dialog_divorce_request_"), M.S(38), PhoneKit.White, new PhoneRect(c.X + 2 * g, y + g, c.W - wide - 5 * g, ask.Box.H - 2 * g), 3);
            couple.Parts.Add(Kit.Button("divorce ok", new PhoneRect(c.Right - g - wide, y + g, wide, M.Foot), T("$s_wedding_dialog_divorce"), View.Divorce, PhoneLook.Yellow, View.CanDivorce ? null : T(WaitLabel), M.S(40)));
        }
        Kit.ButtonRow(couple.Parts, "couple", new PhoneRect(c.X, bottom - M.Foot, c.W, M.Foot),
        [
            new("picture", T("$s_wedding_dialog_picture_change"), View.PictureAsked),
            new("history", T("$s_wedding_affinity_title"), View.HistoryAsked),
        ], M.S(40));
    }

    static string Whole(double n) => Number((long)Math.Floor(n));

    /// <summary>A text in its room, from its left edge on and in the middle of its height, in as many lines as fit.</summary>
    void Lines(PhoneArea a, string name, string text, int size, uint color, PhoneRect room, int most)
    {
        var (lines, fit) = Kit.Fit(PhoneMarkup.Text(text ?? "").Replace('\n', ' '), size, room.W, room.H, most);
        int pitch = PhoneKit.LinePitch(fit), first = room.Y + room.H / 2 - (lines.Length - 1) * pitch / 2;
        for (int i = 0; i < lines.Length; i++) a.Parts.Add(Kit.Text(i == 0 ? name : name + " " + Id(i), lines[i], fit, color, room.X, first + i * pitch, width: room.W));
    }

    // ---- the pages

    void BuildPage()
    {
        var c = ContentOf(page);
        var cells = new List<PhoneKit.Cell>();
        for (int i = 0; i < View.Tabs.Count; i++)
        {
            int n = i;
            cells.Add(new("tab " + Id(i), PhoneMarkup.Text(View.Tabs[i]), () => View.Pick(n)));
        }
        Kit.TabRow(page.Parts, "tabs", new PhoneRect(c.X, c.Y, c.W, M.Foot), cells, (int)View.Tab, M.S(42));
        int y = c.Y + M.Foot + M.Gap;
        var room = new PhoneRect(c.X, y, c.W, FootTop + M.Foot - y);
        switch (View.Tab)
        {
            case WeddingPage.Message: BuildNotes(room); break;
            case WeddingPage.Mission: BuildMissions(room); break;
            case WeddingPage.Skill: BuildSkills(room); break;
        }
    }

    void BuildNotes(PhoneRect room)
    {
        page.List.View = default;
        int g = M.Gap, half = (room.W - g) / 2;
        // the notes stay in the upper half: the keyboard takes the lower one
        int high = Math.Min(room.H, M.Foot + 2 * g + M.S(110) + 5 * LetterPitch);
        Note("theirs", "$s_wedding_dialog_partner_message", new PhoneRect(room.X, room.Y, half, high), false);
        Note("mine", "$s_wedding_dialog_my_message", new PhoneRect(room.X + half + g, room.Y, half, high), true);
    }

    void Note(string name, string title, PhoneRect box, bool own)
    {
        int g = M.Gap, head = M.S(100);
        var card = new PhonePart { Name = name, Kind = PhoneKind.Panel, Look = own && View.Writing ? PhoneLook.CardOn : PhoneLook.Card, Box = box };
        Kit.Put(card, PhoneMarkup.Text(T(title)), M.S(42), Rose, box.X + box.W / 2, box.Y + head / 2, box.W - 4 * g, align: PhoneAlign.Middle);
        page.Parts.Add(card);
        var words = new PhoneRect(box.X + 2 * g, box.Y + head, box.W - 4 * g, box.H - head - (own ? M.Foot + 2 * g : g));
        if (!own) { Words(name, View.Theirs, PhoneKit.White, words); return; }
        NoteBox = words;
        if (View.Writing)
        {
            // the field's paper stands out around the words, which stay where they were read
            var paper = new PhoneRect(words.X - g, words.Y - M.S(16), words.W + 2 * g, words.H + M.S(16) + g / 2);
            page.Parts.Add(new PhonePart { Name = "words", Kind = PhoneKind.Field, Look = PhoneLook.Clear, Box = paper, Tap = () => NoteTapped(LastTap.X - words.X, LastTap.Y - words.Y) });
            FieldDue();
        }
        else if (View.Mine.Length > 0) Words(name, View.Mine, PhoneKit.White, words);
        else Words(name, PhoneMarkup.Text(T("$s_wedding_dialog_default_message")), HintInk, words);
        var foot = new PhoneRect(box.X + g, box.Bottom - g - M.Foot, box.W - 2 * g, M.Foot);
        if (View.Writing)
            Kit.ButtonRow(page.Parts, "write", foot,
            [
                new("cancel", T("$s_wedding_dialog_message_cancel"), View.Drop),
                new("save", T("$s_wedding_dialog_message_save"), View.Save, Look: PhoneLook.Yellow),
            ], M.S(42));
        else page.Parts.Add(Kit.Button("write", foot, "", View.Write, PhoneLook.Grey, View.CanWrite ? null : T(WaitLabel), icon: Pencil, iconHeight: M.S(80)));
    }

    /// <summary>A note's lines from the top, each in the middle: the player's own breaks count, and what is too much gets smaller.</summary>
    void Words(string name, string text, uint color, PhoneRect box)
    {
        int size = LetterSize;
        var lines = Broken(size);
        while (lines.Count > box.H / PhoneKit.LinePitch(size) && size > M.S(12)) lines = Broken(--size);
        int pitch = PhoneKit.LinePitch(size);
        for (int i = 0; i < lines.Count; i++)
            if (lines[i].Length > 0) page.Parts.Add(Kit.Text(name + " " + Id(i), lines[i], size, color, box.X + box.W / 2, box.Y + pitch / 2 + i * pitch, PhoneAlign.Middle, box.W));

        List<string> Broken(int at)
        {
            var rows = new List<string>();
            foreach (string given in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
            {
                if (given.Length == 0) { rows.Add(""); continue; }
                foreach (var row in Kit.Wrap([new PhoneRun(given, color)], at, box.W)) rows.Add(row[0].Text);
            }
            return rows;
        }
    }

    void BuildMissions(PhoneRect room)
    {
        var l = page.List;
        int g = M.Gap, slot = Math.Max(M.S(140), M.Tap), button = Math.Max(M.S(ButtonWidth), M.Tap);
        int high = Rows(l, room, Math.Max(M.S(MissionHigh), M.Tap + 2 * g), View.Missions.Count);
        for (int i = 0; i < View.Missions.Count; i++)
        {
            var m = View.Missions[i];
            string key = Id(m.Id);
            int y = i * l.Row, right = l.View.W - g;
            var p = Card("mission " + key, new PhoneRect(0, y, l.View.W, high), null, m.Satisfied && !m.Taken ? PhoneLook.CardOn : PhoneLook.Card);
            int item = right - button - 2 * (g + slot), text = item - 3 * g;
            string say = PhoneMarkup.Text(m.Text).Replace('\n', ' '), gain = m.Exp > 0 ? T("$s_wedding_affinity_title") + " +" + Whole(m.Exp) : "";
            var (lines, size) = Kit.Fit(say, M.S(42), text, high - (gain.Length > 0 ? M.S(90) : 2 * g), 2);
            int pitch = PhoneKit.LinePitch(size), first = y + (high - (gain.Length > 0 ? M.S(70) : 0)) / 2 - (lines.Length - 1) * pitch / 2;
            for (int n = 0; n < lines.Length; n++) Kit.Put(p, lines[n], size, m.Satisfied ? PhoneKit.OffInk : PhoneKit.White, 2 * g, first + n * pitch, text);
            if (gain.Length > 0) Kit.Put(p, gain, M.S(36), m.Taken ? PhoneKit.OffInk : Rose, 2 * g, y + high - M.S(44), text);
            l.Parts.Add(p);
            Gift(m.First, "first", 0);
            Gift(m.Second, "second", 1);
            var box = new PhoneRect(right - button, y + (high - M.Tap) / 2, button, M.Tap);
            if (m.Taken) { Kit.Put(p, "\u2713", M.S(60), Good, box.X + button / 2, box.Y + box.H / 2, button, align: PhoneAlign.Middle); continue; }
            l.Parts.Add(Kit.Button("claim " + key, box, T("$s_achieve_reward_accept"), () =>
            {
                for (int n = 0; n < View.Missions.Count; n++) if (View.Missions[n].Id == m.Id) { View.Take(n); return; }
            }, PhoneLook.Yellow, View.CanTake(i) ? null : m.Satisfied ? T(WaitLabel) : say, M.S(40)));

            void Gift(ItemInfoSlot gift, string name, int at)
            {
                if (gift != null) l.Parts.Add(ItemAt(name + " " + key, new PhoneRect(item + at * (slot + g), y + (high - slot) / 2, slot, slot), gift, page));
            }
        }
        Barred(page);
    }

    void BuildSkills(PhoneRect room)
    {
        var l = page.List;
        int g = M.Gap, icon = Math.Max(M.S(150), M.Tap), button = Math.Max(M.S(ButtonWidth), M.Tap);
        int high = Rows(l, room, Math.Max(M.S(SkillHigh), icon + 2 * g), View.Skills.Count);
        for (int i = 0; i < View.Skills.Count; i++)
        {
            var s = View.Skills[i];
            string key = Id(s.Id);
            int y = i * l.Row, x = icon + 3 * g, right = l.View.W - 2 * g - (s.Item ? button + g : 0);
            var p = Card("skill " + key, new PhoneRect(0, y, l.View.W, high), () => ShowText(View.SkillTip(s.Id), page, s.Icon));
            p.Icons.Add(new PhoneIcon(s.Icon, new PhoneRect(g, y + (high - icon) / 2, icon, icon), s.Active ? 0xffffffu : 0x808080u));
            Kit.Put(p, PhoneMarkup.Text(s.Name), M.S(44), s.Active ? PhoneKit.White : PhoneKit.OffInk, x, y + high / 2 - M.S(34), right - x);
            string status = s.Status.Length > 0 ? s.Status + "   " : "";
            Kit.Put(p, status + PhoneMarkup.Text(s.Level), M.S(38), s.Active ? PhoneKit.Gold : PhoneKit.OffInk, x, y + high / 2 + M.S(36), right - x);
            l.Parts.Add(p);
            if (!s.Item) continue;
            l.Parts.Add(Kit.Button("receive " + key, new PhoneRect(l.View.W - g - button, y + (high - M.Tap) / 2, button, M.Tap), T("$s_wedding_dialog_skill_receive"), () =>
            {
                for (int n = 0; n < View.Skills.Count; n++) if (View.Skills[n].Id == s.Id) { View.Receive(n); return; }
            }, PhoneLook.Yellow, View.CanReceive(i) ? null : s.Active ? T(WaitLabel) : PhoneMarkup.Text(s.Level), M.S(40)));
        }
        Barred(page);
    }
}

/// <summary>The page on the stage of the dialogs, with the runtime's own field over the note while it is written.</summary>
public sealed class PhoneWeddingHost : PhoneProgressHost
{
    public readonly PhoneWeddingWindow Window;
    public readonly WeddingNoteField Note;
    (double X, double Y, double Scale) stage = (0, 0, 1);

    public PhoneWeddingHost(WeddingDialogController c, PhoneWeddingWindow page) : base(c, page, () => { if (c.Native == page.View) c.Native = null; })
    {
        Window = page;
        Note = new WeddingNoteField(page.View) { PlaceOwn = PlaceText };
        page.FieldDue = Note.Follow;
        page.NoteTapped = PutCaret;
        c.Native = page.View;
    }

    protected override void Built(AsMovieClip e)
    {
        base.Built(e);
        Note.Make(name => TextInput(e, name, Window.LetterSize, 0), Player, Listen);
    }

    protected override void Placed(double x, double y, double scale)
    {
        stage = (x, y, scale);
        Note?.Follow();
    }

    void PlaceText(AsTextField field)
    {
        var box = Window.NoteBox;
        Note.Style(Window.LetterSize, WeddingNoteField.LeadingFor(Window.LetterSize, Window.LetterPitch), PhoneKit.White);
        field.scaleX = field.scaleY = 1 / stage.Scale;
        var (left, top) = TextAt(field, box.X, box.Y, Window.LetterPitch, Window.LetterSize);
        (field.x, field.y) = ((left - stage.X) / stage.Scale, (top - stage.Y) / stage.Scale);
        (field.width, field.height) = (box.W + 2 * FieldMargin, box.H + 2 * FieldMargin);
    }

    /// <summary>The caret goes where the note was tapped.</summary>
    void PutCaret(double x, double y)
    {
        if (Note.Field is not { visible: true } field) return;
        int first = field.scrollV, at = field.CursorPosAtPoint(x + FieldMargin, y + FieldMargin);
        Note.Focus();
        field.setSelection(at, at);
        field.scrollV = first;
    }
}
