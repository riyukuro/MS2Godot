using Ms2.Ui.Hud;

namespace Ms2.Ui.Launch;

public enum ServerDataSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Yes, No }

/// <summary>Which of the question's two buttons the keys and the pad stand on, one rule for the window and for the page on a phone.</summary>
public sealed class ServerDataKeys(IAskForm form)
{
    int step;
    string yes, no;

    public ServerDataSpot At { get; private set; }
    /// <summary>The player goes by keys: the button they stand on is marked.</summary>
    public bool Used { get; private set; }

    public bool Has(ServerDataSpot spot) => spot == ServerDataSpot.Yes ? form.YesText.Length > 0 : spot == ServerDataSpot.No && form.NoText.Length > 0;

    /// <summary>The form shows something else. Enter begins on the first button, but never on the one that stops what is under way.</summary>
    public void Follow()
    {
        if (step == form.StepKey && yes == form.YesText && no == form.NoText) return;
        (step, yes, no) = (form.StepKey, form.YesText, form.NoText);
        At = Has(ServerDataSpot.Yes) ? ServerDataSpot.Yes : Has(ServerDataSpot.No) && !form.Works ? ServerDataSpot.No : ServerDataSpot.None;
    }

    public void Step(int by)
    {
        Used = true;
        bool first = Has(ServerDataSpot.Yes), second = Has(ServerDataSpot.No);
        if (first && second) At = At == ServerDataSpot.None ? by > 0 ? ServerDataSpot.Yes : ServerDataSpot.No : At == ServerDataSpot.Yes ? ServerDataSpot.No : ServerDataSpot.Yes;
        else At = first ? ServerDataSpot.Yes : second ? ServerDataSpot.No : ServerDataSpot.None;
    }

    public void Press(ServerDataSpot spot)
    {
        if (!Has(spot)) return;
        if (spot == ServerDataSpot.Yes) form.Yes(); else form.No();
    }
}

/// <summary>The question about a server's own data (<see cref="ServerDataForm"/>) as a window for a mouse, the keys and a pad. It has one size in
/// all its steps, so nothing jumps while the data loads.</summary>
public sealed class ServerDataWindow : PlacedWindow
{
    public const double Wide = 560, High = 330, Side = 22, TitleY = 10, TitleHeight = 34, NameY = 50, NameHeight = 28, LineY = 84, LineHeight = 60, SizeY = 148, SizeHeight = 22, WhatY = 174, WhatHeight = 44,
        NoteY = 224, NoteHeight = 36, BarY = 158, BarThick = 12, CountY = 178, CountHeight = 22, ButtonWidth = 180, ButtonHeight = 42, ButtonGap = 14, ButtonY = High - 16 - ButtonHeight;

    static readonly PressSounds sounds = PressSounds.Of((ServerDataSpot.None, "nothing"), (ServerDataSpot.Body, "the ground"), (ServerDataSpot.Bar, "it has no bar"));

    /// <summary>Plays a sound by its name: no host does it for this window.</summary>
    public Action<string> Sound = UiSound.PlayName;
    public readonly IAskForm Form;
    public readonly ServerDataKeys Keys;

    public ServerDataWindow(IAskForm form)
    {
        (Form, Keys) = (form, new ServerDataKeys(form));
        Keys.Follow();
    }

    /// <summary>The form shows something else.</summary>
    public void Follow()
    {
        Keys.Follow();
        Relay();
    }

    public override double Width => Wide;
    public override double Height => High;
    public override double BarHeight => 0;
    public override PressSounds Sounds => sounds;

    /// <summary>The line has the room of what the step does not say: down to the buttons when nothing stands under it.</summary>
    public (double Y, double Height) LineRoom => Form.What.Length > 0 || Form.HasBar || Form.SizeText.Length > 0 ? (LineY, LineHeight) : (LineY, WhatY + WhatHeight - LineY);

    protected override void Lay(PlaceList into)
    {
        bool yes = Keys.Has(ServerDataSpot.Yes), no = Keys.Has(ServerDataSpot.No);
        double x = (Wide - (yes && no ? 2 * ButtonWidth + ButtonGap : ButtonWidth)) / 2;
        long step = Form.StepKey;       // a press that began on another step's button does nothing
        if (yes) { into.Add((int)ServerDataSpot.Yes, 0, x, ButtonY, ButtonWidth, ButtonHeight, step); x += ButtonWidth + ButtonGap; }
        if (no) into.Add((int)ServerDataSpot.No, 0, x, ButtonY, ButtonWidth, ButtonHeight, step);
    }

    protected override void Click(PlaceHit hit, bool shift) => Keys.Press((ServerDataSpot)hit.Part);
    public override (int Part, int Index) PadFirst => ((int)Keys.At, 0);
    public override bool Back() { Form.Back(); return true; }

    public void Step(int by) { Keys.Step(by); Mark(PlacedMarks.Content); }
    public void Enter()
    {
        if (Keys.At == ServerDataSpot.None) return;
        Sound(UiSound.ButtonClick);
        Keys.Press(Keys.At);
    }
}
