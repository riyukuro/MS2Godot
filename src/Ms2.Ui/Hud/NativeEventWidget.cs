using System.Text.RegularExpressions;
using Ms2.Avm2;
using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>
/// An event's small widget without its movie (ours): <see cref="EventWidgetController"/> says what it shows, a canvas draws it. A
/// title, the reward's slot and how far the player is; once that is full the reward's button stands in the gauge's place and a light
/// runs round the slot. The ground moves the widget, the slot opens the event's window. Places and presses are measured on the running
/// movie; between two answers of the controller nothing runs here.
/// </summary>
public sealed class NativeEventWidget : NativeHudPart
{
    /// <summary>What a press can meet. The gauge takes the mouse and does nothing with it.</summary>
    public enum Spot { Ground, Gauge, Slot, Reward }

    /// <summary>The widget on a PC, and its parts in it.</summary>
    public const double Width = 68, Height = 120, GaugeY = 93, GaugeHeight = 20, ButtonHeight = 21, GaugeWidth = 56;
    public static readonly RectD SlotBox = new(4, 30, 60, 60);
    /// <summary>A finger's widget: the ground reaches further down, and all of it below the slot is the reward's button.</summary>
    public const double PhoneHeight = 150;
    static readonly RectD PhoneReward = new(0, 92, Width, PhoneHeight - 92);
    /// <summary>The lesser side of what a finger presses, in the widget's own units.</summary>
    public const double PhonePress = 58;

    readonly AsSprite clip;
    readonly NativePartHost own;
    readonly Func<uint> now;
    readonly AsPlainFunction up, move;
    readonly List<(string, object)> members = new();
    Spot? over, down, pressed;
    bool dragging;

    public string Title { get; private set; } = "";
    public string Progress { get; private set; } = "";
    /// <summary>How much of the gauge is full, 0 to 1.</summary>
    public double Part { get; private set; }
    /// <summary>The reward can be taken.</summary>
    public bool Full { get; private set; }
    public BagSlotLook Look { get; } = new();
    string binding = "";

    protected override int TooltipId => -19;

    /// <param name="now">The clock, in ms.</param>
    public NativeEventWidget(UiHost host, NativePartHost own, Func<uint> now) : base(host, own.Entity)
    {
        (this.own, clip, this.now) = (own, own.Entity, now);
        up = new AsPlainFunction(host.RT, new NativeMethod("widget release", (_, _) => { LetGo(true); return Rt.Undef; }));
        move = new AsPlainFunction(host.RT, new NativeMethod("widget drag", (_, _) => { Drag(); return Rt.Undef; }));
        Listen("mouseDown", Down);
        MovedBy(hit => hit is Spot.Ground && !Phone);
        HitsChanged();
    }

    public static NativePartHost NewHost(EventWidgetController c)
    {
        var host = new NativePartHost(c, NativeSystemText.StageW, NativeSystemText.StageH);
        host.SetArea(new RectD(0, 0, Width, Height));
        return host;
    }

    /// <summary>How much larger than on a PC the widget is on a phone, 0 for a PC's.</summary>
    public double PhoneSize
    {
        get => phone;
        set
        {
            if (value == phone) return;
            phone = value;
            LetGo(false);
            clip.scaleX = clip.scaleY = Phone ? value : 1;
            own.SetArea(new RectD(0, 0, Width, High));
            HitsChanged();
            Host.Model?.AlignWidgets?.RequestLayout(false);     // the row of widgets it stands in goes by its width
            Mark();
        }
    }
    double phone;
    public bool Phone => phone > 0;
    public double High => Phone ? PhoneHeight : Height;
    /// <summary>The upper edge of the gauge, or of the button in its place.</summary>
    public double FootY => !Phone ? GaugeY : PhoneReward.Y + (PhoneReward.H - 6 - (Full ? ButtonHeight : GaugeHeight)) / 2;

    static readonly Regex Tags = new("<[^>]*>");

    /// <summary>What the widget's data says, as the movie takes it.</summary>
    internal void Show(string title, string binding, int current, int most, string progress, Func<string, List<(string, object)>, bool> slotMembers)
    {
        bool another = binding != this.binding;
        if (title is ['$', ..]) title = Host.Player.Translate?.Invoke(title) ?? title;
        Title = Tags.Replace(title ?? "", "");
        this.binding = binding ?? "";
        members.Clear();
        Look.Read(this.binding.Length > 0 && slotMembers(this.binding, members) && BagSlotLook.Text(members, "iconPath") is { Length: > 0 } ? members : null);
        Full = current >= most;
        Part = most > 0 ? Math.Clamp((double)current / most, 0, 1) : 0;
        Progress = progress ?? "";
        asked = false;                                      // an answer came, or another reward stands here
        HitsChanged();
        if (another) TipAgain();
        Mark();
    }

    public override void MarkAll() => Mark();

    // ---- the mouse

    static readonly object[] Hits = Array.ConvertAll(Enum.GetValues<Spot>(), static s => (object)s);
    RectD GaugeBox => new(4, FootY, 60, GaugeHeight);
    RectD RewardBox => Phone ? PhoneReward : new RectD(4, GaugeY, 60, ButtonHeight);

    protected override void AddHits(AsGraphics g) => g.drawRect(0, 0, Width, High);

    public override object At(double x, double y)
    {
        if (!In(new RectD(0, 0, Width, High))) return null;
        return Hits[(int)(Full && In(RewardBox) ? Spot.Reward : In(SlotBox) ? Spot.Slot : !Full && In(GaugeBox) ? Spot.Gauge : Spot.Ground)];

        bool In(RectD b) => x >= b.X && x < b.X + b.W && y >= b.Y && y < b.Y + b.H;
    }

    public bool SlotOver => over == Spot.Slot;
    /// <summary>How the reward's button looks: "up", "over" or "down".</summary>
    public string ButtonLook => over != Spot.Reward ? "up" : down == Spot.Reward ? "down" : "over";

    protected override void HoverChanged(object hit)
    {
        var spot = hit as Spot?;
        if (spot == over) return;
        over = spot;
        Mark();
    }

    void Down()
    {
        LetGo(false);
        if (UnderMouse() is not Spot spot) return;
        down = pressed = spot;
        Host.Player.Stage.addEventListener("mouseUp", up);
        if (spot == Spot.Reward) UiSound.Play(UiSound.ButtonClick);
        QuietTip(Hits[(int)spot]);
        // a phone's layout says where the widget stands
        if (spot == Spot.Ground && !Phone)
        {
            dragging = true;
            (grabX, grabY) = (clip.x - Host.Player.MouseX, clip.y - Host.Player.MouseY);
            Host.Player.Stage.addEventListener("mouseMove", move);
            Tell("OnStartDrag");
        }
        Tell("OnTopMostLayer");
        Mark();
    }

    double grabX, grabY;

    void Drag()
    {
        // places given by the touch layout are not the player's to move
        if (Host.Player.HostLoader is { } shift && (shift.Matrix.Tx != 0.0 || shift.Matrix.Ty != 0.0)) return;
        var stage = Host.Player.Stage;
        (clip.x, clip.y) = DockPolicy.Place(grabX + Host.Player.MouseX, grabY + Host.Player.MouseY, Width, Height, stage.stageWidth, stage.stageHeight, DockPolicy.Below(Host.Model));
    }

    void LetGo(bool tell)
    {
        if (down == null) return;
        Host.Player.Stage.removeEventListener("mouseUp", up);
        down = null;
        bool dragged = dragging;
        dragging = false;
        if (dragged)
        {
            Host.Player.Stage.removeEventListener("mouseMove", move);
            if (tell) Tell("OnStopDrag");
        }
        Mark();
    }

    void Tell(string call) => Host.Player.External?.Invoke(Host.Id, new object[] { call });

    /// <summary>A button let go over something else than it went down on was not pressed.</summary>
    protected override void Clicked(object hit)
    {
        if (hit as Spot? == pressed) Press(hit);
    }

    // a second press while the first one's answer is on its way asks for nothing
    bool asked;
    uint askedAt;
    /// <summary>The time after which a press asks again when no answer came.</summary>
    const uint AskAgain = 3000;

    public override void Press(object hit)
    {
        switch (hit)
        {
            case Spot.Slot: Tell("onOpenUI"); break;
            case Spot.Reward when Full:
                if (asked && unchecked(now() - askedAt) < AskAgain) return;
                (asked, askedAt) = (true, now());
                Tell("onClickReward");
                break;
        }
    }

    public override AsTooltip TooltipOf(object hit) =>
        hit is Spot.Slot && binding.Length > 0 && Host.Controller.GetSlotTooltip(binding) is AsTooltip { Count: > 0 } tip ? tip : null;

    public override RectD PlaceOf(object hit) => hit switch
    {
        Spot.Slot => SlotBox,
        Spot.Reward => RewardBox,
        Spot.Gauge => GaugeBox,
        _ => new RectD(0, 0, Width, High),
    };

    public override void Remove()
    {
        LetGo(false);
        base.Remove();
    }
}
