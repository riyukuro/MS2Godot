using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>What the line over a watched player says, of the party's and of the survival round's: whom the camera follows, a message of the game and how to stop.</summary>
public sealed class WatchView(string targetKey, string leaveKey) : WindowView
{
    public const string CentreKey = "$s_observe_observing_center";
    public readonly string TargetKey = targetKey, LeaveKey = leaveKey;
    public Action Moved = static () => { };
    /// <summary>What the Esc key does here.</summary>
    public Action Leave = static () => { };

    public string Name { get; private set; } = "";
    /// <summary>The camera follows a middle, no player.</summary>
    public bool Centre { get; private set; }
    public string Message { get; private set; } = "";

    public void Show(string name, bool centre = false) { if (name == Name && centre == Centre) return; (Name, Centre) = (name, centre); Moved(); }
    public void Say(string message) { if (message == Message) return; Message = message; Moved(); }

    /// <summary>The line, empty when the version has no text for it.</summary>
    public string Line(Func<string, string> words)
    {
        if (!Centre) return Ms2.Quest.ClientFormat.Format(words(TargetKey), Name);
        string said = words(CentreKey);
        return said == CentreKey ? "" : said;
    }
}

public enum WatchSpot { None, Body, Bar }

/// <summary>That line on a PC: it takes no press, the key is named beside it.</summary>
public sealed class WatchWindow : PlacedWindow
{
    public WatchView View { get; }
    /// <summary>The middle of the line, null: over the key's line.</summary>
    public readonly double? Middle;
    /// <summary>The line's place and that of the key's sign, from the window's corner.</summary>
    public readonly double LineY, KeyX, KeyY;

    WatchWindow(WatchView view, double wide, double high, double? middle, double lineY, double keyX, double keyY)
    {
        (View, Middle, LineY, KeyX, KeyY) = (view, middle, lineY, keyX, keyY);
        view.CentredSize = (wide, high);
        view.Moved = () => Relay(PlacedMarks.All);
    }

    public static WatchWindow OfParty(WatchView view)
    {
        view.FromBottom = 365;
        return new(view, 254, 115, null, -2, 0, 45);
    }
    public static WatchWindow OfSurvival(WatchView view) => new(view, 1024, 571, 512, 456, 388, 503);

    static readonly PressSounds sounds = PressSounds.Of((WatchSpot.None, "nothing"), (WatchSpot.Body, "the line"), (WatchSpot.Bar, "the line"));
    // nothing of it is in the mouse's way
    public override double Width => 0;
    public override double Height => 0;
    public override double BarHeight => 0;
    public override PressSounds Sounds => sounds;
    protected override void Lay(PlaceList into) => into.Begin();
    protected override void Click(PlaceHit hit, bool shift) { }
}

public sealed class WatchWindowHost : PlacedWindowHost
{
    public readonly WatchWindow Window;

    public WatchWindowHost(string movie, WatchWindow window, Action released) : base(movie, window)
    {
        Window = window;
        Join(window.View, released);
    }
}

/// <summary>That line on a phone: a small card with the button that stops.</summary>
public sealed class PhoneWatchWindow : PhoneCardWindow
{
    public const int LayoutWidth = 2300;
    const int LineWide = 620, ButtonWide = 300;

    public WatchView View { get; }
    public override WindowView Shown => View;

    public PhoneWatchWindow(PhoneKit kit, WatchView view) : base(kit)
    {
        View = view;
        Take(view);
        view.Moved = Renew;
    }

    public override void Start() => Renew();

    string Said => PhoneMarkup.Text(View.Message.Length > 0 ? View.Message : View.Line(T));
    int Button => M.S(ButtonWide);
    protected override int Shapes => 2;
    protected override (int W, int H) SizeOf(int shape)
    {
        int g = M.Gap, line = Math.Clamp((int)Math.Ceiling(Kit.Width(Said, M.Text(38))) + 2 * g, M.S(LineWide) / 2, M.S(LineWide));
        return shape == 0 ? (line + Button + 3 * g, M.Button + 2 * g) : (Math.Max(line, Button) + 2 * g, 2 * M.Button + 3 * g);
    }

    protected override void BuildCard(PhoneRect box)
    {
        int g = M.Gap;
        bool beside = Shape == 0;
        var line = new PhoneRect(box.X, box.Y, beside ? box.W - Button - g : box.W, M.Button);
        // a long one gets smaller instead of running out of the card
        var (lines, size) = Kit.Fit(Said, M.Text(38), line.W - 2 * g, line.H, 3);
        Kit.Said(Area.Parts, "says", string.Join('\n', lines), size, View.Message.Length > 0 ? PhoneKit.Gold : PhoneKit.White, line, line.W - 2 * g);
        var at = beside ? new PhoneRect(box.Right - Button, box.Y, Button, M.Button) : new PhoneRect(box.X + (box.W - Button) / 2, box.Y + M.Button + g, Button, M.Button);
        Area.Parts.Add(Kit.Button("leave", at, PhoneMarkup.Text(T(View.LeaveKey).Trim()), () => View.Leave(), PhoneLook.Yellow, size: M.S(40)));
    }
}
