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
        ItemScrollPart.Slot => Window.CanChange ? PadOwn("take") : null,
        _ => null,
    };

    protected override void PadPress(in PadPart p, PadMenu menu)
    {
        var on = HitOf(p);
        if (on.Part == ItemScrollPart.Slot) { Window.TakeOut(on); return; }
        if (on.Part != ItemScrollPart.Submit || controller.AsksFirst) { Window.Click(on); return; }
        if (!Window.ButtonOn) return;
        string label = Localize(Window.Board.Label);
        long asked = Window.Board.Item;
        // only what was asked about is done
        menu.Ask(label, Common("s_word_no", "no"), label, () => { if (Window.Board.Item == asked) Window.Click(on); });
    }

    protected override bool PadHasLines(in PadPart p) => false;
    protected override string PadItemSlot(in PadPart p) => null;
}
