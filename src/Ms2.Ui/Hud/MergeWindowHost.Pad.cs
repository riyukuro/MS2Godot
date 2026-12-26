using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

/// <summary>The item merge window with the pad: confirm picks an item or a crystal, and the button asks once before it takes the materials
/// or lets one of the two values go where the game itself does not ask, since a confirm pressed twice would do so by itself.</summary>
public sealed partial class MergeWindowHost
{
    static MergeHit HitOf(in PadPart p) => new((MergePart)p.Kind, p.Index);

    protected override bool HasPadPlaces => true;
    protected override object PadPage => Window.PadPage;
    protected override void PadPlaces(PadParts into) => Window.PadPlaces(into);
    protected override (int Kind, int Index) PadFirst => ((int)Window.PadFirst.Part, Window.PadFirst.Index);
    protected override long PadThing(in PadPart p) => (MergePart)p.Kind switch
    {
        MergePart.Item or MergePart.Crystal => ItemIn(Window.BindingOf(HitOf(p))),
        MergePart.Submit => 1 + (int)Window.Phase,
        _ => 0,
    };
    protected override int PadPlaceOf(int kind, long thing) => (MergePart)kind is MergePart.Item or MergePart.Crystal ? Window.PlaceOfItem((MergePart)kind, thing) : -1;
    protected override void PadLight(in PadPart p) => Window.Light(HitOf(p), p.MiddleX, p.MiddleY);

    protected override string PadWord(in PadPart p) => !Window.Enabled(HitOf(p)) ? null : (MergePart)p.Kind switch
    {
        MergePart.Submit => ButtonWord,
        MergePart.Item or MergePart.Crystal or MergePart.Value => PadOwn("choose"),
        _ => null,
    };

    /// <summary>What the button does; its own label is the price while the lists are out.</summary>
    string ButtonWord => Localize(Window.Merging ? Window.ButtonLabel : MergeWindowState.MergeText);

    protected override void PadPress(in PadPart p, PadMenu menu)
    {
        var on = HitOf(p);
        if (on.Part != MergePart.Submit || !(Window.Merging ? Window.Outcome.Choice : controller.MergesUnasked)) { Window.Click(on); return; }
        if (!Window.ButtonOn) return;
        string label = ButtonWord;
        var asked = Asked();
        // only what was asked about is done
        menu.Ask(label, Common("s_word_no", "no"), label, () => { if (Asked() == asked) Window.Click(on); });
    }

    (MergePhase, long, long, bool) Asked() => (Window.Phase, Window.Board.Item, Window.Board.Crystal, Window.KeepNew);

    protected override bool PadHasLines(in PadPart p) => false;
    protected override bool PadCancel() => false;
    protected override bool PadScroll(in PadPart p, int rows) => Window.ScrollBy(HitOf(p), rows);
}
