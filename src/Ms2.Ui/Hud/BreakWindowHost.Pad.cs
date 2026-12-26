using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

/// <summary>The dismantle and the donation window with the pad: confirm on a listed item takes it out, and the button asks once before
/// it takes them apart where the game itself does not ask, since a confirm pressed twice would do so by itself.</summary>
public sealed partial class BreakWindowHost
{
    static BreakHit HitOf(in PadPart p) => new((BreakPart)p.Kind, p.Index);

    protected override bool HasPadPlaces => true;
    protected override object PadPage => Window.PadPage;
    protected override void PadPlaces(PadParts into) => Window.PadPlaces(into);
    protected override (int Kind, int Index) PadFirst => ((int)Window.PadFirst.Part, Window.PadFirst.Index);
    protected override long PadThing(in PadPart p) => (BreakPart)p.Kind switch
    {
        BreakPart.Item => ItemIn(Window.BindingOf(HitOf(p))),
        BreakPart.Submit => 1 + (int)Window.Phase,
        _ => 0,
    };
    protected override int PadPlaceOf(int kind, long thing) => (BreakPart)kind == BreakPart.Item ? Window.PlaceOfItem(thing) : -1;
    protected override void PadLight(in PadPart p) => Window.Light(HitOf(p), p.MiddleX, p.MiddleY);

    protected override string PadWord(in PadPart p) => !Window.Enabled(HitOf(p)) ? null : (BreakPart)p.Kind switch
    {
        BreakPart.Submit => Localize(Window.ButtonLabel),
        BreakPart.Many => Localize("$s_itembreak_bundle_register"),
        BreakPart.Item => Window.CanChange ? PadOwn("take") : null,
        BreakPart.Result or BreakPart.Preview => null,
        _ => PadOwn("choose"),
    };

    protected override void PadPress(in PadPart p, PadMenu menu)
    {
        var on = HitOf(p);
        if (on.Part != BreakPart.Submit || Window.Phase == BreakPhase.Result || !controller.StartsUnasked) { Window.PadClick(on); return; }
        if (!Window.ButtonOn) return;
        string label = Localize(Window.ButtonLabel);
        long asked = controller.ListedMark;
        // only the list that was asked about is taken apart
        menu.Ask(label, Common("s_word_no", "no"), label, () => { if (controller.ListedMark == asked) Window.PadClick(on); });
    }

    protected override bool PadHasLines(in PadPart p) => false;
    protected override bool PadCancel() => Window.StepBack();
    protected override bool PadScroll(in PadPart p, int rows) => Window.ScrollBy(HitOf(p), rows);
}
