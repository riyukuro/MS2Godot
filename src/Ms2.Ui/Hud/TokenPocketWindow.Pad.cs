using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

/// <summary>The token pocket's places for the pad's focus: the rows, for what they say, and the close button.</summary>
public sealed partial class TokenPocketWindow
{
    internal void PadPlaces(PadParts into)
    {
        into.Begin();
        into.Add(TokenPocketPart.Close, 0, Close.X, Close.Y, Close.W, Close.H);
        into.Begin();
        for (int i = 0; i < Model.Rows.Count; i++)
        {
            var at = RowBox(i);
            into.Add(TokenPocketPart.Row, i, at.X, at.Y, at.W, at.H);
        }
    }

    internal void Light(TokenPocketHit on) => Look(on, default);
    internal void PadClick(TokenPocketHit on) { if (Takes(on.Part)) Click(on); }
}

public sealed partial class TokenPocketWindowHost
{
    static TokenPocketHit HitOf(in PadPart p) => new((TokenPocketPart)p.Kind, p.Index);

    protected override bool HasPadPlaces => true;
    protected override void PadPlaces(PadParts into) => Window.PadPlaces(into);
    protected override (int Kind, int Index) PadFirst => ((int)TokenPocketPart.Row, 0);
    protected override long PadThing(in PadPart p) => 0;
    protected override void PadLight(in PadPart p) => Window.Light(HitOf(p));
    protected override string PadWord(in PadPart p) => (TokenPocketPart)p.Kind == TokenPocketPart.Close ? PadOwn("close") : null;
    protected override void PadPress(in PadPart p, PadMenu menu) => Window.PadClick(HitOf(p));
    protected override string PadItemSlot(in PadPart p) => null;
}
