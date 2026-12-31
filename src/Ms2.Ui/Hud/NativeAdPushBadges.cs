using System;
using System.Collections.Generic;
using Ms2.Avm2;
using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>The minimized limited offers in their corner without their movie (ours): one card for each in a row
/// that ends at the stack's own place, with the package in its slot, the button that opens it again and the time that is left. The stack is one sprite, so the controller places, saves and aligns it as it does
/// the movie's; it goes along with the mouse by the cards' ground.</summary>
public sealed class NativeAdPushBadges : NativeHudPart
{
    public const double Width = 94, Height = 120;
    /// <summary>From one card's left edge to the next one's.</summary>
    public const double Step = 98;
    public static readonly RectD SlotBox = new(17, 32, 60, 60), OpenBox = new(68, 4.5, 21, 21);

    public enum Spot { Ground, Slot, Open }

    /// <summary>One minimized offer.</summary>
    public sealed class Badge
    {
        internal Badge(int id, string icon, bool showTime)
        {
            (Id, Icon, ShowTime) = (id, icon ?? "", showTime);
            Look.Read(Icon.Length > 0 ? new List<(string, object)> { ("iconPath", Icon) } : null);
            Hits = Array.ConvertAll(Enum.GetValues<Spot>(), s => new Hit(this, s));
        }

        public int Id { get; }
        public string Icon { get; }
        public bool ShowTime { get; }
        public string Time { get; internal set; } = "";
        public bool Shown { get; internal set; } = true;
        public BagSlotLook Look { get; } = new();
        internal Hit[] Hits { get; }
    }

    /// <summary>What the mouse can meet: a place of one card.</summary>
    public sealed record Hit(Badge Of, Spot Spot);

    readonly List<Badge> all = new(), shown = new();
    readonly AsPlainFunction up, move;
    Hit over, down, pressed;
    bool dragging;

    /// <summary>The cards that are shown, from the left, the oldest first.</summary>
    public IReadOnlyList<Badge> Shown => shown;
    /// <summary>The row's width: it ends at the stack's own place, so a new card pushes the others to the left.</summary>
    public double Row => shown.Count == 0 ? 0 : (shown.Count - 1) * Step + Width;
    /// <summary>The row has another size.</summary>
    public Action Resized = static () => { };
    /// <summary>The last press moved the stack.</summary>
    public bool Moved { get; private set; }
    public bool Dragging => dragging;
    /// <summary>The card's own button was pressed: its offer opens again.</summary>
    public Action<int> Opened = static _ => { };

    protected override int TooltipId => -45;

    public NativeAdPushBadges(UiHost host, NativePartHost own) : base(host, own.Entity)
    {
        Root.name = "m_limitedBundle";
        up = new AsPlainFunction(host.RT, new NativeMethod("badge release", (_, _) => { LetGo(true); return Rt.Undef; }));
        move = new AsPlainFunction(host.RT, new NativeMethod("badge drag", (_, _) => { Drag(); return Rt.Undef; }));
        Listen("mouseDown", Down);
        MovedBy(hit => hit is Hit { Spot: Spot.Ground } && !Phone);
    }

    public static NativePartHost NewHost(AdPushDialogController c) => new(c, NativeSystemText.StageW, NativeSystemText.StageH);

    /// <summary>How much larger than on a PC the cards are on a phone, 0 for a PC's.</summary>
    public double PhoneSize
    {
        get => phone;
        set
        {
            if (value == phone) return;
            phone = value;
            LetGo(false);
            Root.scaleX = Root.scaleY = Phone ? value : 1;
            Placed();
        }
    }
    double phone;
    public bool Phone => phone > 0;
    /// <summary>The lesser side of what a finger presses, in the card's own units: a finger's card is a button as a whole.</summary>
    public const double PhonePress = Width;

    // ---- the cards

    internal Badge Add(int id, string icon, bool showTime)
    {
        var b = new Badge(id, icon, showTime);
        all.Add(b);
        Relist();
        return b;
    }

    internal void Remove(Badge b)
    {
        if (!all.Remove(b)) return;
        if (down?.Of == b) LetGo(false);
        if (pressed?.Of == b) pressed = null;
        Relist();
    }

    internal void Show(Badge b, bool on)
    {
        if (b.Shown == on) return;
        b.Shown = on;
        if (!on && down?.Of == b) LetGo(false);
        Relist();
    }

    internal void SetTime(Badge b, string time)
    {
        if (b.Time == time) return;
        b.Time = time ?? "";
        if (b.Shown && b.ShowTime) Mark();
    }

    void Relist()
    {
        shown.Clear();
        foreach (var b in all) if (b.Shown) shown.Add(b);
        Placed();
    }

    /// <summary>The stack has another size: what is under the mouse is another thing, and its place goes by it.</summary>
    void Placed()
    {
        HitsChanged();
        if (over != null && !shown.Contains(over.Of)) over = null;
        Resized();
        Mark();
    }

    public override void MarkAll() => Mark();

    // ---- the mouse

    protected override void AddHits(AsGraphics g)
    {
        for (int i = 0; i < shown.Count; i++) g.drawRect(i * Step - Row, 0, Width, Height);
    }

    public override object At(double x, double y)
    {
        x += Row;
        if (x < 0 || y < 0 || y >= Height) return null;
        int at = (int)(x / Step);
        if (at >= shown.Count) return null;
        x -= at * Step;
        if (x >= Width) return null;
        var b = shown[at];
        return b.Hits[(int)(Phone || In(OpenBox) ? Spot.Open : In(SlotBox) ? Spot.Slot : Spot.Ground)];

        bool In(RectD r) => x >= r.X && x < r.X + r.W && y >= r.Y && y < r.Y + r.H;
    }

    /// <summary>The card whose slot is lit, -1 for none.</summary>
    public int SlotOver => over is { Spot: Spot.Slot } h ? shown.IndexOf(h.Of) : -1;
    /// <summary>How a card's button looks: "up", "over" or "down".</summary>
    public string ButtonLook(int card) => over is not { Spot: Spot.Open } h || h.Of != shown[card] ? "up" : ReferenceEquals(down, h) ? "down" : "over";

    protected override void HoverChanged(object hit)
    {
        if (ReferenceEquals(hit, over)) return;
        over = hit as Hit;
        Mark();
    }

    void Down()
    {
        LetGo(false);
        if (UnderMouse() is not Hit hit) return;
        down = pressed = hit;
        Host.Player.Stage.addEventListener("mouseUp", up);
        if (hit.Spot == Spot.Open) UiSound.Play(UiSound.ButtonClick);
        QuietTip(hit);
        // a phone's layout says where the stack stands
        if (hit.Spot == Spot.Ground && !Phone)
        {
            dragging = true;
            Moved = false;
            (grabX, grabY) = (Root.x - Host.Player.MouseX, Root.y - Host.Player.MouseY);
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
        var (x, y) = Kept(grabX + Host.Player.MouseX, grabY + Host.Player.MouseY);
        Moved |= x != Root.x || y != Root.y;
        (Root.x, Root.y) = (x, y);
    }

    /// <summary>The stack's place nearest to this one that keeps every card on the stage. The original lets the cards at the row's left end go
    /// off it.</summary>
    internal (double X, double Y) Kept(double x, double y)
    {
        double wide = Row * Root.scaleX, high = Height * Root.scaleY;
        var stage = Host.Player.Stage;
        var (left, top) = DockPolicy.Place(x - wide, y, wide, high, stage.stageWidth, stage.stageHeight, DockPolicy.Below(Host.Model));
        return (left + wide, top);
    }

    /// <summary>The same for a place that no mouse chose: nothing draws it to the stage's edge.</summary>
    internal (double X, double Y) OnStage(double x, double y)
    {
        double wide = Row * Root.scaleX, high = Height * Root.scaleY;
        var stage = Host.Player.Stage;
        return (Math.Max(wide, Math.Min(x, stage.stageWidth)), Math.Max(0, Math.Min(y, stage.stageHeight - DockPolicy.Below(Host.Model) - high)));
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
        if (ReferenceEquals(hit, pressed)) Press(hit);
    }

    public override void Press(object hit)
    {
        if (hit is Hit { Spot: Spot.Open } h) Opened(h.Of.Id);
    }

    readonly object[] asked = new object[1];

    public override AsTooltip TooltipOf(object hit)
    {
        if (Phone || hit is not Hit { Spot: Spot.Slot } h) return null;
        asked[0] = (double)h.Of.Id;
        if (Host.Controller.GetTooltip(asked) is not { Count: > 0 } found) return null;
        var tip = new AsTooltip();
        foreach (var (key, value) in found) tip[key] = value;
        return tip;
    }

    public override RectD PlaceOf(object hit)
    {
        if (hit is not Hit h) return default;
        double left = Math.Max(0, shown.IndexOf(h.Of)) * Step - Row;
        var box = h.Spot switch
        {
            Spot.Slot => SlotBox,
            Spot.Open when !Phone => OpenBox,
            _ => new RectD(0, 0, Width, Height),
        };
        return box with { X = box.X + left };
    }

    public override void Remove()
    {
        LetGo(false);
        base.Remove();
    }
}
