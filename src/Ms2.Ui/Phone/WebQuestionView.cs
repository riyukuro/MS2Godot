using System.Globalization;
using Ms2.Formats.World;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Phone;

/// <summary>
/// The question before a web address opens (<see cref="WebQuestions"/>), in our words: who wants it, the site on lines of its
/// own, what is special about the address, and the whole address. Nothing in it comes from the server but the address, and that
/// is drawn letter by letter as plain text: this window knows no markup. Nothing is cut: a long address is wrapped, and one that
/// needs more room than there is scrolls and says so.
/// </summary>
public sealed class WebQuestionView : SmallWindow
{
    /// <summary>"Open" takes no press before this: the window can come up under a finger or a mouse that is already on its way.</summary>
    public const double WaitSeconds = 0.7;
    /// <summary>The most one frame counts of it: during a longer one nobody saw the window.</summary>
    const double LongestFrame = 0.1;
    const int Words = 760, Gap = 16;

    readonly WebAsk ask;
    double wait = WaitSeconds, chosen;
    bool always;

    public WebQuestionView(WebAsk ask)
    {
        this.ask = ask;
        List = new PhoneList();
    }

    public override int ReferenceWidth => 1700;
    public override int ReferenceHeight => TitleBar + Gap + Words + Gap + Cell + Gap + Edge;
    public override DesktopSize Desktop => base.Desktop with { Width = 1900, Height = 1300 };
    public override bool OverAll => true;
    protected override string Title => OwnWords.Of("Open a web page?");
    protected override string FirstFocus => "no";
    /// <summary>Enter and the pad's A alone are a no: nobody opens a page by typing on.</summary>
    public override PhonePart Default => Find("no");
    protected override int CellRows => 1;

    /// <summary>What is said about the address, in the order it stands there.</summary>
    public static IEnumerable<string> Notes(WebAddress a)
    {
        if (a.HasUser) yield return OwnWords.Of("The text before the @ is not the site.");
        if (a.OtherAlphabet) yield return OwnWords.Of("The name of the site is written in another alphabet (xn--). Its letters can look like those of a site you know.");
        if (a.OddPort) yield return OwnWords.Of("The site uses the unusual port {0}.", a.Port.ToString(CultureInfo.InvariantCulture));
        if (a.OwnNetwork) yield return OwnWords.Of("The site is on your own computer or network.");
        if (!a.Https) yield return OwnWords.Of("The connection is not encrypted (http).");
    }

    static string Who(WebReason reason) => reason switch
    {
        WebReason.Press => OwnWords.Of("The button you pressed opens this address. The server can choose where it leads."),
        WebReason.ChatLink => OwnWords.Of("Another player wrote this address in the chat."),
        WebReason.Player => OwnWords.Of("Another player put this address here."),
        _ => OwnWords.Of("The server wants to open this address."),
    };

    protected override void Build()
    {
        var panel = Roomy ? new PhoneRect(Inside.X, Inside.Y, Inside.W, Inside.H - M.Gap - CellHeight) : Row(0, Words);
        Parts.Add(new PhonePart { Name = "words", Kind = PhoneKind.Panel, Look = PhoneLook.Panel, Box = panel });
        int side = 2 * M.TextMargin;
        var room = new PhoneRect(panel.X + side, panel.Y + M.Gap, panel.W - 2 * side, panel.H - 2 * M.Gap);
        Fill(room);
        if (List.Content > room.H)
        {
            // what does not fit says so above the text, where it stays
            int size = M.Text(NoteSize), pitch = PhoneKit.LinePitch(size), y = room.Y;
            foreach (string line in Lines(OwnWords.Of("The address is long: scroll to read all of it."), size, room.W))
            {
                Parts.Add(Kit.Text("long " + y, line, size, PhoneKit.Gold, room.X, y + pitch / 2));
                y += pitch;
            }
            y += M.Gap;
            Fill(new PhoneRect(room.X, y, room.W, room.Bottom - y));
            List.Bar = new PhoneRect(panel.Right - M.S(20), List.View.Y, M.S(8), List.View.H);
        }
        List.Sized();
        Buttons(Below(panel, CellHeight));
    }

    IEnumerable<string> Lines(string s, int size, int width) => Kit.Wrap(new[] { new PhoneRun(s, PhoneKit.White) }, size, width).Select(l => string.Concat(l.Select(r => r.Text)));

    void Fill(PhoneRect room)
    {
        List.Clear();
        List.View = room;
        List.Bar = default;
        int y = 0;
        void Say(string name, string s, int size, uint color)
        {
            int pitch = PhoneKit.LinePitch(size), n = 0;
            foreach (string line in Lines(s, size, room.W))
            {
                List.Parts.Add(Kit.Text($"{name} {n++}", line, size, color, 0, y + pitch / 2));
                y += pitch;
            }
            y += M.Gap / 2;
        }
        int small = M.Text(NoteSize);
        Say("who", Who(ask.Reason), small, PhoneKit.White);
        Say("site", ask.Address.Site, M.Text(TitleSize), PhoneKit.Gold);
        int i = 0;
        foreach (string note in Notes(ask.Address)) Say("note" + i++, note, small, PhoneKit.InField);
        y += M.Gap / 2;
        Say("address", ask.Address.Target, small, PhoneKit.White);
        List.Content = y;
    }

    void Buttons(PhoneRect row)
    {
        int size = M.Text(LabelSize), first = Parts.Count, left = 0;
        PhonePart tick = null;
        if (ask.CanRemember)
        {
            left = (int)(row.W * 0.46);
            tick = new PhonePart
            {
                Name = "always", Kind = PhoneKind.Button, Look = PhoneLook.None, Box = new PhoneRect(row.X, row.Y, left, row.H), Row = "buttons",
                Tap = () => { if (wait > 0) return; always = !always; Mark(); },
            };
            left += M.Gap;
        }
        // one size for all three: the smallest that one of them needs
        for (int before = 0; before != size;)
        {
            before = size;
            Parts.RemoveRange(first, Parts.Count - first);
            if (tick != null) Parts.Add(Kit.Face(tick, OwnWords.Of("Always open this site"), size, PhoneKit.White, always ? TickOn : TickOff, M.S(72)));
            Kit.ButtonRow(Parts, "buttons", new PhoneRect(row.X + left, row.Y, row.W - left, row.H), new PhoneKit.Cell[]
            {
                new("yes", OwnWords.Of("Open"), () => Answer(true), wait > 0 ? OwnWords.Of("Open") : null),
                new("no", OwnWords.Of("Do not open"), () => Answer(false), Look: PhoneLook.Yellow),
            }, size);
            for (int i = first; i < Parts.Count; i++) if (Parts[i].Texts.Count > 0) size = Math.Min(size, Parts[i].Texts[0].Size);
        }
    }

    void Answer(bool yes)
    {
        if (yes && (wait > 0 || Focus?.Name == "yes" && chosen > 0)) return;
        // closing first: an address that opens a window of ours finds this one gone
        answered = true;
        Close();
        ask.Answer(yes, always);
    }

    bool answered;

    public override bool Ticks => wait > 0 || chosen > 0;
    /// <summary>The player may be walking with the keys or the stick when the window comes: that chooses nothing here.</summary>
    public override bool Listens => wait <= 0;
    public override bool HeldKeys => false;

    /// <summary>"Open" chosen by key or pad takes its press after the same time again: a step to the side and a jump are no yes.</summary>
    protected override void Focused() => chosen = Focus?.Name == "yes" ? WaitSeconds : 0;

    public override void Tick(double seconds)
    {
        seconds = Math.Min(seconds, LongestFrame);
        chosen -= seconds;
        if (wait <= 0) return;
        wait -= seconds;
        if (wait <= 0) Mark();
    }

    /// <summary>However it goes, it is a no unless "Open" was pressed.</summary>
    public override void Leaving() { if (!answered) ask.Answer(false, false); }
}
