using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

/// <summary>The revival dialog's places for the pad's focus.</summary>
public sealed partial class RevivalWindow
{
    internal void PadPlaces(PadParts into)
    {
        void Place(RevivalSpot spot, (double X, double Y, double W, double H) b) => into.Add(spot, 0, b.X, b.Y, b.W, b.H);
        into.Begin();
        if (CouponEnabled) Place(RevivalSpot.Coupon, CouponBox);
        Place(RevivalSpot.Free, ButtonBox(1));
        if (Paid) Place(RevivalSpot.Paid, ButtonBox(2));
    }

    /// <summary>What a button would do now, the price and the coupon with it.</summary>
    internal long PadThing(RevivalSpot on) => on switch
    {
        RevivalSpot.Free => 1L + (uint)string.GetHashCode(LabelOf(1)),
        RevivalSpot.Paid => 1L + (uint)string.GetHashCode(LabelOf(2)) + (CouponOn ? 1L << 32 : 0),
        _ => 0,
    };

    internal void Light(RevivalSpot on) => SetHover(on);

    internal void PadClick(RevivalSpot on)
    {
        if (Enabled(on)) Click(on);
    }
}

/// <summary>The revival dialog with the pad.</summary>
public sealed partial class RevivalWindowHost
{
    protected override bool HasPadPlaces => true;
    protected override void PadPlaces(PadParts into) => Window.PadPlaces(into);
    protected override (int Kind, int Index) PadFirst => ((int)RevivalSpot.Free, 0);
    protected override long PadThing(in PadPart p) => Window.PadThing((RevivalSpot)p.Kind);
    protected override void PadLight(in PadPart p) => Window.Light((RevivalSpot)p.Kind);
    protected override string PadItemSlot(in PadPart p) => null;

    /// <summary>The dialog comes by itself, in a fight, and the focus with it: a revive that would go out at once is asked for first, so
    /// that a press meant for the fight is no answer. The one for merat, the way out of a dungeon and the way to another field have the
    /// game's own question.</summary>
    protected override void PadPress(in PadPart p, PadMenu menu)
    {
        var on = (RevivalSpot)p.Kind;
        if (!Window.Enabled(on)) return;
        bool asksItself = on switch
        {
            RevivalSpot.Free => controller.FreeAsks,
            RevivalSpot.Paid => controller.PaidMode == 1 && !Window.CouponOn,
            _ => true,
        };
        if (asksItself) { Window.PadClick(on); return; }
        long thing = Window.PadThing(on);
        menu.Ask(Localize(RevivalState.TitleKey), Common("s_word_no", "no"), Window.LabelOf(on == RevivalSpot.Free ? 1 : 2),
            () => { if (Window.PadThing(on) == thing) Window.PadClick(on); });
    }
}
