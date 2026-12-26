using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

/// <summary>A scroll's window with the pad: confirm on its slot takes the item out, and the button asks once before it uses the scroll up
/// where the game itself does not ask, since a confirm pressed twice would do so by itself.</summary>
public sealed partial class ScrollWindowHost
{
    static ScrollHit HitOf(in PadPart p) => new((ItemScrollPart)p.Kind, p.Index);

    protected override bool HasPadPlaces => true;
    protected override void PadPlaces(PadParts into) => Window.PadPlaces(into);
    protected override (int Kind, int Index) PadFirst => ((int)ItemScrollPart.Submit, 0);
    protected override long PadThing(in PadPart p) => (ItemScrollPart)p.Kind == ItemScrollPart.Slot ? ItemIn(Window.BindingOf(HitOf(p))) : 0;
    protected override void PadLight(in PadPart p) => Window.Light(HitOf(p), p.MiddleX, p.MiddleY);

    protected override string PadWord(in PadPart p) => (ItemScrollPart)p.Kind switch
    {
        ItemScrollPart.Submit => Window.ButtonOn ? Localize(Window.Board.Label) : null,
        ItemScrollPart.Slot => Window.CanChange && ItemIn(Window.BindingOf(HitOf(p))) != 0 ? PadOwn("take") : null,
        ItemScrollPart.Count when Window.CanCount => Window.CountText is { Focused: true } ? base.PadWord(p) : PadOwn("type"),
        ItemScrollPart.CountStep when Window.CanCount => PadOwn("choose"),
        _ => null,
    };

    protected override void PadPress(in PadPart p, PadMenu menu)
    {
        var on = HitOf(p);
        if (on.Part == ItemScrollPart.Slot) { Window.TakeOut(on); return; }
        if (on.Part == ItemScrollPart.Count) { if (!Window.EndTyping()) Window.TypeCount(); return; }
        if (on.Part != ItemScrollPart.Submit || controller.AsksFirst) { Window.Click(on); return; }
        if (!Window.ButtonOn) return;
        string label = Localize(Window.Board.Label);
        var asked = Window.Board;
        // only what was asked about is done
        menu.Ask(label, Common("s_word_no", "no"), label, () => { if (Window.Board is var now && now.Item == asked.Item && now.Count == asked.Count && now.Price == asked.Price) Window.Click(on); });
    }

    protected override bool PadCancel() => Window.EndTyping();
    protected override bool PadAdjusts(in PadPart p) => (ItemScrollPart)p.Kind == ItemScrollPart.Count && Window.CanCount;
    protected override bool PadAdjust(in PadPart p, int by)
    {
        if (!PadAdjusts(p)) return false;
        Window.EndTyping();
        Window.AddCount(by);
        return true;
    }

    protected override bool PadHasLines(in PadPart p) => false;
    protected override string PadItemSlot(in PadPart p) => null;
}
