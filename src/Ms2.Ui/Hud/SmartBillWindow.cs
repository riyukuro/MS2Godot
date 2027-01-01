using Ms2.Net.Packets;
using Ms2.Ui.Items;
using Ms2.Ui.Shop;

namespace Ms2.Ui.Hud;

public enum SmartBillSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Item, Ok, Cancel }

/// <summary>What was asked to be bought from an offer and has no answer yet. The answer does not say what it is about, and the server gives
/// them in the order it was asked: each belongs to the oldest one. They outlive the window, so an answer is never taken for that of another
/// offer.</summary>
public sealed class SmartBillAsks
{
    /// <summary>So long an answer is still taken for that of the ask, in seconds.</summary>
    public const double Keeps = 30;
    readonly OnceEach once = new();
    readonly Queue<(SmartRecommendItem Item, long At)> asked = new();

    public Func<long> Now { get => once.Now; set => once.Now = value; }
    /// <summary>The offer was asked for a moment ago: it cannot be asked for again.</summary>
    public bool Out(SmartRecommendItem item) => item != null && once.Out(item.Code);
    public bool Begin(SmartRecommendItem item)
    {
        if (!once.Begin(item.Code)) return false;
        asked.Enqueue((item, Now()));
        return true;
    }

    /// <summary>An answer came: the offer that was bought by it, null when it was refused or nothing was asked.</summary>
    public SmartRecommendItem Bought(SmartRecommendBillingReply reply)
    {
        while (asked.TryDequeue(out var a))
        {
            if (Now() - a.At > Keeps * 1000) continue;
            once.End(a.Item.Code);
            return reply.Accepted ? a.Item : null;
        }
        return null;
    }

    /// <summary>Each frame: whether one waited too long and may be asked for again.</summary>
    public bool Expire() => once.Expire();
    public void Clear() { once.Clear(); asked.Clear(); }
}

/// <summary>The bill of an offer (UISmartRecommendBillingDialog), whoever draws it: what is bought, what it costs and what a press
/// reports. A press counts once the price was seen, and once until its answer came.</summary>
public sealed class SmartBillView : WindowView
{
    public const string Title = "$s_smart_recommend_billing_title", PriceLabel = "$s_smart_recommend_billing_price", OkLabel = "$s_smart_recommend_billing_confirm", CancelLabel = "$s_common_cancel";

    public ItemInfoSlot Item { get; private set; }
    public string Name { get; private set; } = "";
    /// <summary>What the shop says of it.</summary>
    public string About { get; private set; } = "";
    /// <summary>The mesos, or the item it is traded for with its number.</summary>
    public string Cost { get; private set; } = "";
    public bool ByMesos { get; private set; }
    /// <summary>Whether it was asked for and the answer is not there.</summary>
    public Func<bool> Asked = static () => false;

    readonly RestedPress press = new();
    /// <summary>The button that pays is off.</summary>
    public bool Waits => press.Waits || Asked();
    public bool Runs => press.Waits;
    public Action<BillChange> Moved = static _ => { };

    public void Show(ItemInfoSlot item, string name, string about, string cost, bool byMesos)
    {
        (Item, Name, About, Cost, ByMesos) = (item, name ?? "", about ?? "", cost ?? "", byMesos);
        press.Shown();
        Moved(BillChange.All);
    }

    public void Run(double dt) { if (press.Run(dt)) Moved(BillChange.Buttons); }
    /// <summary>It was asked for, or the answer came.</summary>
    public void AskedChanged() => Moved(BillChange.Buttons);

    public void PickOk() { if (press.Meant() && !Asked()) Tell("OnConfirm"); }
    /// <summary>Goes back at any time.</summary>
    public void PickCancel() => Tell("OnCancel");
}

/// <summary>The bill for a mouse, in the places of uismartrecommendbillingdialog.gfx.</summary>
public sealed class SmartBillWindow : PlacedWindow
{
    public const double W = 358, H = 309, ItemX = 148.95, ItemY = 63.95, ItemSize = 60, ButtonY = 256, OkX = 73, CancelX = 179, ButtonWide = 106, ButtonHigh = 42;

    static readonly PressSounds sounds = PressSounds.Of((SmartBillSpot.None, "nothing"), (SmartBillSpot.Body, "the paper"), (SmartBillSpot.Bar, "it has no bar"), (SmartBillSpot.Item, "an item's tooltip"));

    public SmartBillView View { get; }

    public SmartBillWindow(SmartBillView view)
    {
        View = view;
        view.CentredSize = (357.95, 307);
        view.Moved = what => Relay((what & ~BillChange.Buttons) == 0 ? PlacedMarks.States : PlacedMarks.States | PlacedMarks.Content);
    }

    public override double Width => W;
    public override double Height => H;
    public override double BarHeight => 0;
    public override PressSounds Sounds => sounds;
    public static PressSounds PartSounds => sounds;
    public override string PressSound(double x, double y) => View.Waits && HitTest(x, y).Part == (int)SmartBillSpot.Ok ? null : base.PressSound(x, y);

    protected override void Lay(PlaceList into)
    {
        if (View.Item != null) into.Add((int)SmartBillSpot.Item, 0, ItemX, ItemY, ItemSize, ItemSize);
        into.Begin();
        into.Add((int)SmartBillSpot.Ok, 0, OkX, ButtonY, ButtonWide, ButtonHigh, HashCode.Combine(View.Item, View.Cost, View.Waits));
        into.Add((int)SmartBillSpot.Cancel, 0, CancelX, ButtonY, ButtonWide, ButtonHigh);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((SmartBillSpot)hit.Part)
        {
            case SmartBillSpot.Ok: View.PickOk(); break;
            case SmartBillSpot.Cancel: View.PickCancel(); break;
        }
    }

    protected override bool Runs => View.Runs;
    protected override void Run(double dt) => View.Run(dt);

    public override string PadWord(PlaceHit hit) => (SmartBillSpot)hit.Part == SmartBillSpot.Item ? null : "ok";
    public override (int Part, int Index) PadFirst => ((int)SmartBillSpot.Ok, 0);
}

/// <summary>The stage side of <see cref="SmartBillWindow"/>.</summary>
public sealed class SmartBillWindowHost : PlacedWindowHost
{
    public readonly SmartBillWindow Window;

    public SmartBillWindowHost(SmartRecommendBillingDialogController controller) : this(controller, new SmartBillWindow(new SmartBillView())) { }

    SmartBillWindowHost(SmartRecommendBillingDialogController controller, SmartBillWindow window) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        controller.Native = window.View;
    }

    protected override void ShowTooltip(in Place at)
    {
        if ((SmartBillSpot)at.Part == SmartBillSpot.Item && Window.View.TipOf(Window.View.Item) is { Count: > 0 } tip) Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
    }
}
