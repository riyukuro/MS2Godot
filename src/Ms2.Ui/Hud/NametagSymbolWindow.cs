using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

public enum SymbolSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Symbol, Info, Accept, Cancel }

/// <summary>The window of the name's symbols for a mouse, in the places of the original's: a list of them with OK and Cancel below.</summary>
public sealed class NametagSymbolWindow : PlacedWindow
{
    public const double Wide = 484, High = 704, ListX = 9, ListY = 39, RowWide = 439, RowHigh = 76, CardHigh = 74, ListHigh = 608, BarHigh = 607, BarX = 451, InfoX = 409, InfoSize = 32,
        ButtonY = 653, AcceptX = 136, CancelX = 242, ButtonWide = 106, ButtonHigh = 42;

    static readonly PressSounds sounds = PressSounds.Of(
        (SymbolSpot.None, "nothing"), (SymbolSpot.Body, "the panel"), (SymbolSpot.Bar, "the title bar"), (SymbolSpot.Track, "the bar itself"), (SymbolSpot.Info, "a sign with a tooltip"));

    public NametagSymbolView View { get; }
    public RowList List => Lists[0];

    public NametagSymbolWindow(NametagSymbolView view) : base(1)
    {
        View = view;
        view.CentredSize = (Wide, High);
        view.Moved = Fill;
        List.Place(ListX, ListY, RowWide, ListHigh);
        List.Bar.Place(BarX, ListY, EmoteWindow.BarWide, EmoteWindow.Arrow, BarHigh - 2 * EmoteWindow.Arrow);
        // the original's thumb is as long for every list
        List.Bar.MinThumb = List.Bar.MaxThumb = List.Bar.Track / 2;
    }

    public override double Width => Wide;
    public override double Height => High;
    public override double BarHeight => 35;
    public override PressSounds Sounds => sounds;

    void Fill()
    {
        bool first = List.Count == 0;
        if (List.Count != View.Symbols.Count) List.SetRows(View.Symbols.Count, RowHigh);
        else List.MarkAll();
        if (first) List.Show(View.Chosen, RowHigh);
        Relay(PlacedMarks.All & ~PlacedMarks.Own);
    }

    protected override void Lay(PlaceList into)
    {
        into.Begin(0);
        for (int i = List.First; i < List.End; i++)
        {
            into.In(i);
            var s = View.Symbols[i];
            into.Add((int)SymbolSpot.Symbol, i, ListX, List.YOf(i), RowWide, CardHigh, s.Id, false, FingerHit.Target, true);
            if (s.Buff != null) into.Add((int)SymbolSpot.Info, i, ListX + InfoX, List.YOf(i), InfoSize, InfoSize, s.Id, false, FingerHit.Target, true);
        }
        into.Begin();
        into.Add((int)SymbolSpot.Accept, 0, AcceptX, ButtonY, ButtonWide, ButtonHigh, 0, false, FingerHit.Target, true);
        into.Add((int)SymbolSpot.Cancel, 0, CancelX, ButtonY, ButtonWide, ButtonHigh, 0, false, FingerHit.Target, true);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((SymbolSpot)hit.Part)
        {
            case SymbolSpot.Symbol: View.Choose(hit.Index); break;
            case SymbolSpot.Accept: View.Accept(); break;
            case SymbolSpot.Cancel: View.Cancel(); break;
        }
    }

    public override (int Part, int Index) PadFirst => ((int)SymbolSpot.Symbol, View.Chosen);
}
