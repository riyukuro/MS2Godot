using System.Globalization;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The Esc menu laid out for fingers: its lines on the left, and the channels beside them, so that a change of channel is one tap.
/// The rules are <see cref="SystemMenuState"/>'s, as for the window with a mouse.
/// </summary>
public sealed class PhoneSystemMenuWindow : PhoneWindow
{
    public const int LayoutWidth = PhonePartySearchWindow.LayoutWidth;

    sealed class Form(PhoneSystemMenuWindow w) : SystemMenuState
    {
        public override (double Width, double Height) CentredSize => (w.M.Screen.Width, w.M.Screen.Height);
        public override bool CoversStage => true;
        public override bool StepBack() => w.StepBack();
        protected override void Mark(Dirty what)
        {
            if ((what & (Dirty.Panel | Dirty.Entries)) != 0) w.Mark(w.lines);
            if ((what & (Dirty.Channel | Dirty.List)) != 0) w.Mark(w.channels);
        }
        public void Tap(SystemMenuEntry entry) => PickEntry(entry);
        public void Tap(int row) => PickChannel(row);
    }

    /// <summary>The lines that can stand over the one that leads back.</summary>
    const int MostLines = 5, MostColumns = 4;
    readonly PhoneArea lines, channels;
    readonly Form form;
    public SystemMenuState Menu => form;
    public PhoneArea Lines => lines;
    public PhoneArea Channels => channels;
    /// <summary>Gives the text of a "$key" in the player's language.</summary>
    public Func<string, string> Translate = static k => k;

    public PhoneSystemMenuWindow(PhoneKit kit) : base(kit)
    {
        int left = Inside.W * 2 / 5;
        lines = AddArea("lines", Inside.X, left);
        channels = AddArea("channels", Inside.X + left + M.Gap, Inside.W - left - M.Gap, true);
        CloseEdges = new PhoneRect(Inside.Right - M.S(PhonePartySearchWindow.CloseWidth), 0, M.S(PhonePartySearchWindow.CloseWidth), M.Button);
        form = new Form(this);
    }

    string T(string key) => Translate(key);

    /// <summary>The words that wait for the translator.</summary>
    public void Start() { SetTitle(T("$s_systemmenu_dragbar"), null); MarkAll(); }
    /// <summary>The window is gone from its stage.</summary>
    public void Closed() => Rest();

    protected override void Build(PhoneArea area)
    {
        if (area == lines) BuildLines(); else if (area == channels) BuildChannels();
    }

    void BuildLines()
    {
        var c = ContentOf(lines);
        // the lines keep their size whether or not there is a way out of the field; the one that leads back stands at the foot
        int bottom = FootOf(lines).Bottom, high = (bottom - c.Y - MostLines * M.Gap) / (MostLines + 1), n = 0;
        foreach (var entry in form.Entries)
        {
            if (entry == SystemMenuEntry.Channel) continue;
            bool back = entry == SystemMenuEntry.Resume;
            var box = back ? new PhoneRect(c.X, bottom - high, c.W, high) : new PhoneRect(c.X, c.Y + n++ * (high + M.Gap), c.W, high);
            var line = Kit.Button(entry.ToString(), box, SystemMenuState.LabelOf(entry) is { } key ? T(key) : form.LeaveText, () => form.Tap(entry), back ? PhoneLook.Yellow : PhoneLook.Grey, size: M.Big);
            line.Dot = entry == SystemMenuEntry.Option && form.RedCircle;
            lines.Parts.Add(line);
        }
    }

    (int Chosen, int Count) shown = (-1, 0);

    void BuildChannels()
    {
        var c = ContentOf(channels);
        int head = M.S(84), bottom = FootOf(channels).Bottom;
        string name = form.Prefix.Trim() is { Length: > 0 } group ? T("$s_systemmenu_channel") + "  " + group : T("$s_systemmenu_channel");
        channels.Parts.Add(Kit.Text("heading", name, M.S(42), PhoneKit.Gold, c.X + M.Gap, c.Y + head / 2, width: c.W - 2 * M.Gap));

        var list = channels.List;
        list.Clear();
        list.Rim = M.Rim;
        var rows = form.Channels;
        double widest = 0;
        for (int i = 0; i < rows.Count; i++) widest = Math.Max(widest, Kit.Width(rows[i].Loaded, M.Big));
        int columns = Math.Clamp((int)((c.W + M.Gap) / (widest + 5 * M.Gap)), 1, MostColumns), room = bottom - c.Y - head;
        // whole rows and columns that fill the panel to its foot
        int whole = Math.Max(1, (room + M.Gap) / (M.Foot + M.Gap)), pitch = (room + M.Gap) / whole, high = pitch - M.Gap;
        int wide = (c.W - (columns - 1) * M.Gap) / columns, used = columns * (wide + M.Gap) - M.Gap, tall = whole * pitch - M.Gap;
        list.View = new PhoneRect(c.X + (c.W - used) / 2, bottom - tall, used, tall);
        for (int i = 0; i < rows.Count; i++)
        {
            int row = i;
            var box = new PhoneRect(i % columns * (wide + M.Gap), i / columns * pitch, wide, high);
            var cell = Kit.Button("channel " + rows[i].Id.ToString(CultureInfo.InvariantCulture), box, rows[i].Loaded, () => form.Tap(row), i == form.Chosen ? PhoneLook.CellOn : PhoneLook.Cell, size: M.Big);
            cell.Chosen = i == form.Chosen;
            list.Parts.Add(cell);
        }
        list.Row = pitch;
        list.Content = Math.Max(0, (rows.Count + columns - 1) / columns * pitch - M.Gap);
        list.Bar = list.Content > list.View.H ? new PhoneRect(channels.Box.Right - M.S(11), list.View.Y, M.S(6), list.View.H) : default;
        list.Sized();
        // the channel the player is on is in sight; a list that only got other numbers stays where the finger left it
        if (shown != (form.Chosen, rows.Count) && list.Find("channel " + (form.Chosen < rows.Count ? rows[form.Chosen].Id.ToString(CultureInfo.InvariantCulture) : "")) is { } on)
        {
            list.Show(on);
            shown = (form.Chosen, rows.Count);
        }
    }
}
