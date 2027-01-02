using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Launch;

/// <summary>The question about a server's own data (<see cref="ServerDataForm"/>) as a page for fingers: the words in the middle, the buttons side by
/// side at the page's end.</summary>
public sealed class ServerDataPhoneWindow : PhoneWindow
{
    public const int LayoutWidth = PhoneLoginWindow.LayoutWidth;
    /// <summary>The smallest height of what is tapped here, in the phone's own units of 1/160 inch.</summary>
    const double LeastHigh = 48;

    public readonly IAskForm Form;
    public readonly ServerDataKeys Keys;
    readonly PhoneArea page;
    public PhoneArea Page => page;

    public ServerDataPhoneWindow(IAskForm form, PhoneKit kit) : base(kit)
    {
        (Form, Keys) = (form, new ServerDataKeys(form));
        Keys.Follow();
        page = AddArea("page", Inside.X, Inside.W, list: true);
        TitleBack = AskClose;
        SetTitle(form.Title, "back");
    }

    /// <summary>The form shows something else.</summary>
    public void Follow()
    {
        Keys.Follow();
        Mark(page);
    }

    public int High => Math.Max(M.Foot, (int)Math.Ceiling(LeastHigh * M.Screen.Dpi / 160));

    protected override void Build(PhoneArea a)
    {
        int g = M.Gap, high = High, wide = Math.Min(M.S(1700), a.Box.W - 4 * g), left = a.Box.X + (a.Box.W - wide) / 2;
        var list = a.List;
        list.Clear();
        var foot = new PhoneRect(left, a.Box.Bottom - 2 * g - high, wide, high);
        bool yes = Keys.Has(ServerDataSpot.Yes), no = Keys.Has(ServerDataSpot.No);
        int one = yes && no ? (wide - 2 * g) / 2 : wide;
        if (yes) Put(ServerDataSpot.Yes, "yes", new PhoneRect(foot.X, foot.Y, one, high), Form.YesText, PhoneLook.Yellow);
        if (no) Put(ServerDataSpot.No, "no", new PhoneRect(foot.Right - one, foot.Y, one, high), Form.NoText, PhoneLook.Grey);

        int y = 0;
        Say("pack", Form.Subject, 50, PhoneKit.White);
        Say("line", Form.Line, 44, Form.Warns ? PhoneKit.Bad : PhoneKit.OnCell);
        if (Form.HasBar)
        {
            var box = new PhoneRect(0, y + g, wide, M.S(28));
            var bar = new PhonePart { Name = "bar", Kind = PhoneKind.Picture, Box = box };
            int done = (int)Math.Round(box.W * Form.Part);
            if (done < box.W) bar.Icons.Add(new PhoneIcon(PhoneIcon.Fill, new PhoneRect(box.X + done, box.Y, box.W - done, box.H), PhoneKit.Ink));
            if (done > 0) bar.Icons.Add(new PhoneIcon(PhoneIcon.Fill, new PhoneRect(box.X, box.Y, done, box.H), 0xffc21a));
            list.Parts.Add(bar);
            y = box.Bottom + 2 * g;
            // its room stays while there is nothing to count, so nothing jumps
            if (Form.Progress.Length > 0) Say("count", Form.Progress, 40, PhoneKit.OnCell); else y += PhoneKit.LinePitch(M.Text(40)) + g;
        }
        Say("size", Form.SizeText, 44, PhoneKit.White);
        Say("what", Form.What, 38, PhoneKit.OnCell);
        Say("note", Form.Note, 36, PhoneKit.Quiet);
        if (y > 0) y -= g;
        int top = a.Box.Y + g;
        var view = new PhoneRect(left, top, wide, foot.Y - g - top);
        // what fits stands in the middle of its room
        if (y < view.H) view = new PhoneRect(view.X, view.Y + (view.H - y) / 2, view.W, y);
        list.Rim = M.Rim;
        (list.View, list.Content, list.Row) = (view, y, 0);
        list.Sized();

        void Put(ServerDataSpot spot, string name, PhoneRect box, string label, PhoneLook look)
        {
            var b = Kit.Button(name, box, label, () => Keys.Press(spot), look, null, M.S(56));
            b.Key = Form.StepKey.ToString(System.Globalization.CultureInfo.InvariantCulture);       // a tap that began on another step's button does nothing
            b.Chosen = Keys.Used && Keys.At == spot;
            a.Parts.Add(b);
        }

        void Say(string name, string s, int size, uint color)
        {
            if (s.Length == 0) return;
            size = M.Text(size);
            int pitch = PhoneKit.LinePitch(size);
            var lines = s.Split('\n').SelectMany(part => Kit.Wrap(new[] { new PhoneRun(part, color) }, size, wide)).ToList();
            for (int i = 0; i < lines.Count; i++, y += pitch)
                list.Parts.Add(Kit.Text(name + " " + i, string.Concat(lines[i].Select(static r => r.Text)), size, color, wide / 2, y + pitch / 2, PhoneAlign.Middle, wide));
            y += g;
        }
    }

    protected override void AskClose() => Form.Back();

    public void Step(int by) { Keys.Step(by); Mark(page); }

    public void Enter()
    {
        if (Keys.At == ServerDataSpot.None) return;
        Click?.Invoke();
        Keys.Press(Keys.At);
    }
}
