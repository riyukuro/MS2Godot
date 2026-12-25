using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

/// <summary>The limit break and the transfer window with the pad: confirm puts an item on the board, and the button asks once before
/// it pays, since a confirm pressed twice would do so by itself.</summary>
public sealed partial class BoardWindowHost
{
    static BoardHit HitOf(in PadPart p) => new((BoardPart)p.Kind, p.Index);

    protected override bool HasPadPlaces => true;
    protected override void PadPlaces(PadParts into) => Window.PadPlaces(into);
    protected override (int Kind, int Index) PadFirst => ((int)BoardPart.Item, Window.ItemScroll.First * BoardWindow.Columns);
    protected override long PadThing(in PadPart p) => (BoardPart)p.Kind == BoardPart.Item ? ItemIn(Window.BindingOf(HitOf(p))) : 0;
    protected override void PadLight(in PadPart p) => Window.Light(HitOf(p), p.MiddleX, p.MiddleY);
    protected override string PadWord(in PadPart p) =>
        (BoardPart)p.Kind == BoardPart.Submit ? Window.ButtonOn ? Localize(Window.ButtonLabel) : null : Window.CanChoose ? base.PadWord(p) : null;

    protected override void PadPress(in PadPart p, PadMenu menu)
    {
        var on = HitOf(p);
        if (on.Part != BoardPart.Submit || Window.Phase != BoardPhase.Chosen) { Window.Click(on); return; }
        if (!Window.ButtonOn || Window.Shown is not { } shown) return;
        string label = Localize(Window.ButtonLabel);
        // only what was asked about is paid for
        menu.Ask($"{label}: {shown.Name}", Common("s_word_no", "no"), label, () => { if (Window.Shown == shown) Window.Click(on); });
    }

    protected override bool PadHasLines(in PadPart p) => false;
    protected override string PadItemSlot(in PadPart p) => null;
    protected override bool PadScroll(in PadPart p, int rows) => Window.ScrollBy(rows);
}
