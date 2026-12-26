using Ms2.Formats.Options;
using Ms2.Ui.Items;
using Ms2.Ui.Pad;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

/// <summary>The window of a reward box drawn by the engine, on the stage of the dialogs (<see cref="NativeWindowHost"/>). Its slots are the
/// item slots its controller binds for the movie too.</summary>
public abstract class RewardWindowHost : NativeWindowHost
{
    readonly RewardWindow window;
    protected UiController Controller { get; }

    protected RewardWindowHost(UiController controller, RewardWindow window)
        : base(controller.Movie, window, StoreWindowHost.StageWidth, StoreWindowHost.StageHeight)
    {
        (Controller, this.window) = (controller, window);
        window.Opening = Build;
        window.Hovered = OnHover;
        window.CloseAsked = () => Send("onCloseDialog");
        window.WindowDrag = StartWindowDrag;
        window.WindowDrop = StopWindowDrag;
        window.SlotLinked = binding => Send("notifySlotShiftClick", binding);
        window.SlotUsed = binding => Send("notifySlotUse", binding, 1);
        window.SlotMembers = (binding, members) => Members(Host, binding, members);
        if (window.List is { } list) list.ScrollSpeed = () => Host?.Model.EffectiveUiScrollSpeed ?? UiScrollOptions.DefaultStep;
    }

    public string Movie => Controller.Movie;

    static ItemInfoSlot SlotOf(UiHost host, string binding) => binding != null && host?.Model.ItemSlots.TryGetValue(binding, out var slot) == true ? slot : null;

    /// <summary>What a bound slot shows, for every layout.</summary>
    internal static bool Members(UiHost host, string binding, List<(string, object)> members) =>
        SlotOf(host, binding) is { } slot && slot.Members(members, host.Model, host.Model.ItemSlotSources);

    /// <summary>Which item stands in a slot; one that is only shown has no number of its own.</summary>
    internal static long ItemOf(UiHost host, string binding) => SlotOf(host, binding)?.Item is { } item ? item.Uid != 0 ? item.Uid : item.ItemId : 0;

    protected override (double Width, double Height, double BarWidth, double BarHeight) Sizes => (window.Width, window.Height, window.BarAt.Width, window.BarAt.Height);
    protected override (double X, double Y, double BarX, double BarY) Places => (0, 0, window.BarAt.X, window.BarAt.Y);
    protected override bool BarAt(double x, double y) => window.HitTest(x, y).Part == RewardPart.Bar;
    protected override string SlotAt(double x, double y) => window.BindingOf(window.HitTest(x, y));
    protected override long ItemIn(string binding) => ItemOf(Host, binding);

    /// <summary>A finger beside this button means something else: it spends what cannot be had back.</summary>
    protected virtual bool Spends(RewardHit h) => h.Part == RewardPart.Button;

    protected override WindowLook? Finds(double x, double y)
    {
        var h = window.HitTest(x, y);
        bool on = window.Enabled(h);
        return h.Part switch
        {
            RewardPart.Slot or RewardPart.Tile => new(FingerHit.Target, FingerSpot.Slot, window.List is { Last: > 0 } ? window.BoxOf(h).Height : 0),
            RewardPart.Button => new(!on ? FingerHit.None : Spends(h) ? FingerHit.Risky : FingerHit.Target, FingerSpot.Plain, Off: !on),
            RewardPart.Close => new(FingerHit.Risky, FingerSpot.Plain),
            >= RewardPart.Up and <= RewardPart.Track => new(on && window.List.Last > 0 ? FingerHit.Target : FingerHit.None, FingerSpot.Handle, Off: !on),
            RewardPart.Figure => new(FingerHit.None, FingerSpot.Turn),
            _ => new(FingerHit.None, FingerSpot.Plain),
        };
    }

    void OnHover(RewardHit from, RewardHit to)
    {
        string name = window.BindingOf(to);
        if (!NextTooltip(from == to, ItemIn(name))) return;
        var box = window.BoxOf(to);
        if (name != null && Controller.GetSlotTooltip(name) is { Count: > 0 } tip) Tooltip(Host.ToAs(tip), box.X, box.Y, box.Width, box.Height);
        else if (TextTip(to) is { Length: > 0 } text) TextTooltip(text, box.X, box.Y, box.Width, box.Height, 1);
    }

    /// <summary>What a button says about itself; null for nothing.</summary>
    protected virtual string TextTip(RewardHit h) => null;

    // ---- the pad

    static RewardHit HitOf(in PadPart p) => new((RewardPart)p.Kind, p.Index);

    protected override bool HasPadPlaces => true;
    protected override void PadPlaces(PadParts into) => window.PadPlaces(into);
    protected override long PadThing(in PadPart p) => ItemIn(window.BindingOf(HitOf(p)));
    protected override void PadLight(in PadPart p) => window.Light(HitOf(p), p.MiddleX, p.MiddleY);

    /// <summary>What confirm does on a tile or a button, in a word.</summary>
    protected abstract string WordOf(RewardHit h);
    /// <summary>What the pad asks before it presses a button, since a confirm pressed twice would press it by itself; null where nothing is lost.</summary>
    protected virtual string QuestionOf(RewardHit h) => null;
    /// <summary>What was asked about is still what the button does.</summary>
    protected virtual object AskedOf(RewardHit h) => null;

    protected override string PadWord(in PadPart p) => HitOf(p) is var h && h.Part is RewardPart.Tile or RewardPart.Button && window.Enabled(h) ? WordOf(h) : null;

    protected override void PadPress(in PadPart p, PadMenu menu)
    {
        var on = HitOf(p);
        if (!window.Enabled(on)) return;
        if (QuestionOf(on) is not { } question) { window.Click(on); return; }
        var asked = AskedOf(on);
        menu.Ask(question, Common("s_word_no", "no"), WordOf(on), () => { if (window.Enabled(on) && Equals(asked, AskedOf(on))) window.Click(on); });
    }

    protected override bool PadHasLines(in PadPart p) => false;
    protected override string PadItemSlot(in PadPart p) => null;
    protected override bool PadScroll(in PadPart p, int rows) => window.ScrollBy(rows);
}
