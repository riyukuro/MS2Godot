using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

/// <summary>The socket window with the pad: confirm puts an item on the page or changes the page, and the button asks once before it
/// pays, since a confirm pressed twice would do so by itself. The swap has the original's own question.</summary>
public sealed partial class SocketWindowHost
{
    static SocketHit HitOf(in PadPart p) => new((SocketPart)p.Kind, p.Index);

    protected override bool HasPadPlaces => true;
    protected override void PadPlaces(PadParts into) => Window.PadPlaces(into);
    protected override (int Kind, int Index) PadFirst => ((int)SocketPart.Item, Window.IndexOf(0, 0));
    protected override long PadThing(in PadPart p) =>
        (SocketPart)p.Kind is SocketPart.Item or SocketPart.Second ? ItemIn(Window.BindingOf(HitOf(p))) : 0;
    protected override void PadLight(in PadPart p) => Window.Light(HitOf(p), p.MiddleX, p.MiddleY);
    protected override string PadWord(in PadPart p) => (SocketPart)p.Kind switch
    {
        SocketPart.Submit => Window.ButtonOn ? Localize(Window.ButtonLabel) : null,
        SocketPart.Item or SocketPart.Second or SocketPart.Take => Window.CanChoose ? base.PadWord(p) : null,
        _ => base.PadWord(p),
    };

    protected override void PadPress(in PadPart p, PadMenu menu)
    {
        var on = HitOf(p);
        // the swap always has a question of its own, and a notice stands where nothing can be paid for
        if (on.Part != SocketPart.Submit || Window.Tab == SocketWindowState.Swap || Window.IsResult || Window.Board.Notice.Length > 0) { Window.Click(on); return; }
        if (!Window.ButtonOn) return;
        var board = Window.Board;
        string label = Localize(Window.ButtonLabel);
        // only what was asked about is paid for
        menu.Ask($"{label}: {board.Name}", Common("s_word_no", "no"), label, () => { if (Window.Board == board) Window.Click(on); });
    }

    protected override bool PadHasLines(in PadPart p) => false;
    protected override string PadItemSlot(in PadPart p) => null;
    protected override bool PadScroll(in PadPart p, int rows) => Window.ScrollBy((SocketPart)p.Kind, rows);
    protected override bool PadHasTabs => Window.Tabs.Count > 1;
    protected override bool PadTab(int by) => Window.StepTab(by);
}
