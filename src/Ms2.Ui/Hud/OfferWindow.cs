using Ms2.Avm2.Flash;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

public enum OfferSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Item, Buy, Next }

/// <summary>The offer that comes in at the edge of the screen (UISmartRecommendNotifyDialog), whoever draws it: what is offered, how far it
/// has come in or gone, and what a press reports.</summary>
public sealed class OfferView : WindowView
{
    /// <summary>The frames of the original's clip: it stands from the one, and goes from the other to the last.</summary>
    public const int Stands = 38, Goes = 39, Last = 59;
    /// <summary>The first frame its buttons are there in full.</summary>
    public const int Usable = 17;
    const double Fps = 60, LongestStep = 0.05;

    public ItemInfoSlot Item { get; private set; }
    public string Words { get; private set; } = "";
    public string BuyLabel { get; private set; } = "";
    /// <summary>Which of the two helpers stands beside it.</summary>
    public int Helper { get; private set; }
    public double Frame { get; private set; }
    public bool Open { get; private set; }
    bool goes;

    /// <summary>It is drawn as it stands and goes at once (the card of a phone).</summary>
    public bool Still;
    public Action Changed = static () => { };
    public Action Posed = static () => { };

    public bool Moves => Open && !Still && (goes || Frame < Stands);
    public bool CanPress => Open && !goes && (Still || Frame >= Usable);

    /// <param name="stands">It came in before, in another form of the window.</param>
    public void Show(ItemInfoSlot item, string words, string buyLabel, int helper, bool stands = false)
    {
        (Item, Words, BuyLabel, Helper) = (item, words ?? "", buyLabel ?? "", helper);
        (Open, goes, Frame) = (true, false, stands ? Stands : 0);
        Changed();
    }

    public void Hide()
    {
        if (!Open || goes) return;
        goes = true;
        Frame = Goes;
        Changed();
        if (Still) Gone();
    }

    void Gone() { Open = false; Tell("OnCloseComplete"); }

    /// <summary>Lets <paramref name="dt"/> seconds pass. The frame that built the offer is long and skips nothing.</summary>
    public void Advance(double dt)
    {
        if (!Moves) return;
        bool could = CanPress;
        Frame = Math.Min(goes ? Last : Stands, Frame + Math.Min(dt, LongestStep) * Fps);
        Posed();
        if (could != CanPress) Changed();
        if (goes && Frame >= Last) Gone();
    }

    public void Buy() { if (CanPress) Tell("OnBuy"); }
}

/// <summary>The offer for a mouse, in the places of uismartrecommendnotifydialog.gfx. The helper stands out over the clip's own point.</summary>
public sealed class OfferWindow : PlacedWindow
{
    /// <summary>What the clip takes above its point, and what the client counts of it when it puts it into the corner.</summary>
    public const double Over = 94, W = 485, H = 272, CornerHigh = 256;
    public const double ButtonY = Over + 124, ButtonHigh = 42, BuyX = 88, BuyWide = 101, NextX = 191, NextWide = 71, ItemX = 143, ItemY = Over + 24.45, ItemSize = 60;

    static readonly PressSounds sounds = PressSounds.Of((OfferSpot.None, "nothing"), (OfferSpot.Body, "the band"), (OfferSpot.Bar, "it has no bar"), (OfferSpot.Item, "an item's tooltip"));

    public OfferView View { get; }

    public OfferWindow(OfferView view)
    {
        View = view;
        view.Changed = () => Relay(PlacedMarks.All);
        view.Posed = () => Mark(PlacedMarks.Own);
    }

    public override double Width => W;
    public override double Height => H;
    public override double BarHeight => 0;
    public override PressSounds Sounds => sounds;
    public static PressSounds PartSounds => sounds;

    protected override void Lay(PlaceList into)
    {
        if (!View.Open) return;
        into.Add((int)OfferSpot.Item, 0, ItemX, ItemY, ItemSize, ItemSize, off: !View.CanPress);
        into.Begin();
        into.Add((int)OfferSpot.Buy, 0, BuyX, ButtonY, BuyWide, ButtonHigh, off: !View.CanPress);
        into.Add((int)OfferSpot.Next, 0, NextX, ButtonY, NextWide, ButtonHigh, off: !View.CanPress);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((OfferSpot)hit.Part)
        {
            case OfferSpot.Buy: View.Buy(); break;
            case OfferSpot.Next: View.Hide(); break;
        }
    }

    protected override bool Runs => View.Moves;
    protected override void Run(double dt) => View.Advance(dt);

    public override string PadWord(PlaceHit hit) => (OfferSpot)hit.Part == OfferSpot.Item ? null : "ok";
    public override (int Part, int Index) PadFirst => ((int)OfferSpot.Buy, 0);
}

/// <summary>The stage side of <see cref="OfferWindow"/>.</summary>
public sealed class OfferWindowHost : PlacedWindowHost
{
    public readonly OfferWindow Window;

    public OfferWindowHost(SmartRecommendNotifyDialogController controller) : this(controller, new OfferWindow(new OfferView())) { }

    OfferWindowHost(SmartRecommendNotifyDialogController controller, OfferWindow window) : base(controller.Movie, window)
    {
        Window = window;
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        controller.Native = window.View;
        controller.NativePlace = (w, h) => { if (Entity != null) (Entity.x, Entity.y) = At(w, h); };
    }

    /// <summary>Where the client puts the clip, less what stands out above it (vfunc_43, uismartrecommendbillingdialog.cpp:304).</summary>
    public static (double X, double Y) At(double w, double h) => ((int)w - OfferWindow.W + 40, (int)h - OfferWindow.CornerHigh - 70 - OfferWindow.Over);

    /// <summary>It comes to the player, who is in the game.</summary>
    protected override bool PadEntersByItself => false;
    protected override void ShowTooltip(in Place at)
    {
        if ((OfferSpot)at.Part == OfferSpot.Item && Window.View.TipOf(Window.View.Item) is { Count: > 0 } tip) Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
    }
}
