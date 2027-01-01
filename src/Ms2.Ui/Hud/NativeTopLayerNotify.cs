using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>
/// The announcement over all windows without its movie (ours): <see cref="TopLayerNotifyController"/> says what, a canvas draws it.
/// The text fades in, stands until its time from the call is over, fades out and is gone; a new one at any time takes its place and
/// starts from the beginning. The times are measured on the running movie of both data sets, frame by frame.
/// </summary>
public sealed class NativeTopLayerNotify : NativeHudPart
{
    /// <summary>The text's field in the clip's own space.</summary>
    public static readonly RectD Room = new(0, 0, 1780, 64);
    /// <summary>The frames of the movie's timeline, from 0: the text stands, it leaves, it is gone.</summary>
    public const int Stands = 29, Leaves = 30, Last = 59;

    readonly Func<uint> now;
    NoticeClock clock;
    uint began;
    long lasts;

    public string Text { get; private set; } = "";
    /// <summary>The frame of the movie's timeline, from 0; -1: nothing shows.</summary>
    public int Frame { get; private set; } = -1;
    /// <summary>The text has faded out.</summary>
    public Action Gone;

    protected override int TooltipId => -21;

    public NativeTopLayerNotify(UiHost host, AsDisplayObject clip, Func<uint> now) : base(host, clip) => (this.now, clock) = (now, new(now()));

    public static NativePartHost NewHost(TopLayerNotifyController c)
    {
        var host = new NativePartHost(c, NativeSystemText.StageW, NativeSystemText.StageH);
        host.SetArea(Room);
        return host;
    }

    /// <summary>Shows <paramref name="text"/> for <paramref name="ms"/>, from a frame of its way in on.</summary>
    public void Show(string text, int ms, int from = 0)
    {
        (Text, lasts, Frame, began) = (text, ms, from, now());
        clock.Rest(began);
        Mark();
    }

    Phone.NoticeRoom? room;
    /// <summary>What a phone's screen leaves the text; null: it stands where the client has it.</summary>
    public Phone.NoticeRoom? PhoneRoom
    {
        get => room;
        set
        {
            if (room == value) return;
            room = value;
            MarkAll();
        }
    }

    /// <summary>The units its rows take from the field's top down, told by the canvas.</summary>
    public double High;

    bool anew;
    public override void MarkAll() { anew = true; Mark(); }

    /// <summary>The text is to be written again (once): the size of the letters or of the screen's pixels changed.</summary>
    public bool TakeAnew() { bool was = anew; anew = false; return was; }

    /// <summary>A frame of the display.</summary>
    public void Step()
    {
        for (int n = clock.Frames(now(), PicturesComing); n > 0; n--) Turn();
    }

    /// <summary>A frame of the movie.</summary>
    internal void Turn()
    {
        if (Frame < 0) return;
        if (Frame < Leaves && unchecked(now() - began) >= lasts) Frame = Leaves;
        if (Frame == Stands) return;
        Mark();
        if (++Frame < Last) return;
        Frame = -1;
        Gone?.Invoke();
    }

    protected override void AddHits(AsGraphics g) { }
    public override object At(double x, double y) => null;
    public override AsTooltip TooltipOf(object hit) => null;
    public override RectD PlaceOf(object hit) => default;
}
