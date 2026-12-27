using Ms2.Avm2;
using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>
/// The caption of the action key without its movie (ours): <see cref="ActionTooltipController"/> says what it shows and where it
/// stands, a canvas draws it. Two fields that are on no stage measure the key's name and the caption in the sizes their letters are
/// drawn in: the button of the key, the caption beside it and the panel follow from them. It takes no mouse.
/// </summary>
public sealed class NativeActionTooltip : NativeHudPart
{
    /// <summary>The kinds that stand a picture in the place of the key.</summary>
    public const string Watch = "watch", Lock = "lock";
    /// <summary>The frames of the movie, from 0: it comes in up to <see cref="Standing"/>, goes from <see cref="Leaving"/> on, and
    /// <see cref="Gone"/> has nothing in it.</summary>
    public const int Standing = 20, Leaving = 21, Gone = 36;
    public const double LeastPanel = 219, PanelH = 36;
    public const double KeyY = 7, KeyH = 30, NameY = 8, NameH = 23;
    /// <summary>The key's button and where the caption starts: for one letter, beside a picture, and for a finger, which has no key.</summary>
    public const double OneLetterButton = 32;
    const double OneLetterX = 8, OneLetterW = 24, LongX = 10, BesidePicture = 35, FingerX = 14;
    const double ButtonGap = 7, OneLetterGap = 9, FieldMore = 5, ButtonMore = 12, PanelMore = 9;
    /// <summary>The size the movie reports, whatever its texts are. A wider caption reports its own width: the movie's runs off the
    /// screen's right edge.</summary>
    public const double Reported = 295;
    const double Height = 37;
    const double KeySize = 18, KeyLeading = 7, NameSize = 15, NameLeading = 2;

    readonly Func<uint> now;
    readonly TextRuler key, name;
    readonly Action<RectD> room;
    NoticeClock clock;
    double keyDrawn, nameDrawn;

    /// <summary>The key's name (html: a pad's key is a sign) and the caption (html).</summary>
    public string KeyText { get; private set; } = "";
    public string Text { get; private set; } = "";
    public string Kind { get; private set; } = "key";
    /// <summary>A finger plays: the caption alone.</summary>
    public bool Finger { get; private set; }
    /// <summary>The frame of the movie, from 0.</summary>
    public int Frame { get; private set; } = Gone;

    /// <summary>The key has its button and name.</summary>
    public bool HasKey => !Finger && Kind is not (Watch or Lock);
    /// <summary>A pad's key is a picture of its button: it stands without the keyboard's key behind it, and higher.</summary>
    public bool HasButton => HasKey && !KeyText.Contains("Img Src", StringComparison.Ordinal);
    const double SignY = 2;
    public double ButtonW { get; private set; }
    /// <summary>The boxes of the two texts, and the panel's width.</summary>
    public RectD KeyBox { get; private set; }
    public RectD NameBox { get; private set; }
    public double PanelW { get; private set; } = LeastPanel;

    protected override int TooltipId => -26;

    /// <param name="room">Told the room the caption takes: the controller keeps that on the screen.</param>
    public NativeActionTooltip(UiHost host, AsDisplayObject clip, Func<uint> now, Action<RectD> room) : base(host, clip)
    {
        (this.now, clock, this.room) = (now, new(now()), room);
        key = new(host, new RectD(-2, -2, OneLetterW, KeyH), KeySize, KeyLeading);
        name = new(host, new RectD(-2, -2, 164, NameH), NameSize, NameLeading);
        HitsChanged();
    }

    public static NativePartHost NewHost(ActionTooltipController c)
    {
        var host = new NativePartHost(c, NativeSystemText.StageW, NativeSystemText.StageH);
        host.SetArea(new RectD(0, 0, Reported, Height));
        return host;
    }

    /// <summary>The caption comes in, also when one is there already.</summary>
    internal void Show(string keyText, string text, string kind, bool finger)
    {
        if (keyText != KeyText || text != Text || kind != Kind || finger != Finger)
        {
            (KeyText, Text, Kind, Finger) = (keyText, text, kind, finger);
            keyDrawn = nameDrawn = 0;
            Arrange();
            MarkAll();
        }
        Go(0);
    }

    internal void Hide() => Go(Leaving);

    void Go(int frame)
    {
        Frame = frame;
        clock.Rest(now());
        Mark();
    }

    /// <summary>The sizes the canvas draws the letters in.</summary>
    public void Letters(double keySize, double nameSize)
    {
        if (!key.Letters(keySize) & !name.Letters(nameSize)) return;
        keyDrawn = nameDrawn = 0;
        Arrange();
    }

    /// <summary>The widths the canvas laid the two texts out in. They count where they are more than measured.</summary>
    public void Holds(double keyWidth, double nameWidth)
    {
        if (keyWidth <= keyDrawn && nameWidth <= nameDrawn) return;
        (keyDrawn, nameDrawn) = (Math.Max(keyDrawn, keyWidth), Math.Max(nameDrawn, nameWidth));
        Arrange();
    }

    void Arrange()
    {
        double keyW = HasKey ? Math.Max(key.WidthOf(KeyText), keyDrawn) : 0, nameW = Math.Max(name.WidthOf(Text), nameDrawn) + FieldMore;
        double x;
        if (Finger && Kind is not (Watch or Lock)) x = FingerX;
        else if (!HasKey) x = BesidePicture;
        else if (KeyText.Length <= 1)
        {
            ButtonW = OneLetterButton;
            KeyBox = new RectD(OneLetterX, KeyY, OneLetterW, KeyH);
            x = OneLetterButton + OneLetterGap;
        }
        else
        {
            KeyBox = new RectD(LongX, HasButton ? KeyY : SignY, keyW + FieldMore, KeyH);
            ButtonW = KeyBox.W + ButtonMore;
            x = ButtonW + ButtonGap;
        }
        NameBox = new RectD(x, NameY, nameW, NameH);
        // a caption alone is as wide as its words, with the same edge on both sides
        double panel = x == FingerX ? FingerX + nameW + FingerX - (FieldMore - 2) : Math.Max(LeastPanel, x + nameW + PanelMore);
        if (panel == PanelW) return;
        PanelW = panel;
        room(new RectD(0, 0, Math.Max(Reported, panel), Height));
    }

    bool anew = true;
    public override void MarkAll() { anew = true; Mark(); }

    /// <summary>The texts are to be written again (once).</summary>
    public bool TakeAnew() { bool was = anew; anew = false; return was; }

    /// <summary>A frame of the display.</summary>
    public void Step()
    {
        if (Frame is Standing or Gone) return;
        for (int n = clock.Frames(now()); n > 0 && Frame is not (Standing or Gone); n--) Frame++;
        Mark();
    }

    protected override void AddHits(AsGraphics g) { }
    public override object At(double x, double y) => null;
    public override AsTooltip TooltipOf(object hit) => null;
    public override RectD PlaceOf(object hit) => new(0, 0, PanelW, PanelH);
}
