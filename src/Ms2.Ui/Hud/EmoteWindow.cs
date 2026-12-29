using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

public enum EmoteSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Emote, Key, Star, Search, Magnifier, Cross, FavoriteOnly, Order }

/// <summary>
/// The window of the emotes for a mouse, in the places of the original's: a grid with a picture for each, under it the key it is on, and
/// in the corner the mark of a favourite. A press on a picture does the emote; held and moved, the picture goes to a quick slot.
/// </summary>
public sealed class EmoteWindow : PlacedWindow
{
    /// <summary>The places that are not alike in the four windows: alone and for two, Korean and global.</summary>
    public readonly record struct Corners(double Width, double Height, double CloseX, double ListX, double ListY, double ListHeight, double BarX, double BarY, double BarHeight, double SearchX, double SearchY, double StarX, double StarY);
    static readonly Corners alone = new(481, 540, 444, 17, 109, 416, 445, 107, 417, 17, 70, 408, 71),
        alone2 = new(410, 398, 373, 17, 70, 312, 374, 68, 313.01, 0, 0, 0, 0),
        two = new(485, 486.9, 448, 17, 111.45, 350, 449, 110, 360, 15, 73, 411, 74),
        two2 = new(410, 369.9, 373, 17, 69.45, 280, 374, 68, 285, 0, 0, 0, 0);

    public const double OverTitle = 12, StepX = 71, TileWidth = 68, SlotIn = 3, SlotSize = 62, KeyY = 68, KeyWidth = 62, KeyHeight = 30, StarIn = 4, StarSize = 22,
        SearchWidth = 263.97, SearchHeight = 30, TextX = 5, TextY = 5, MagnifierX = 237, MagnifierY = 3, CrossX = 212, OrderX = 30, BarWide = 24, Arrow = 25;

    static readonly PressSounds sounds = PressSounds.Of(
        (EmoteSpot.None, "nothing"), (EmoteSpot.Body, "the panel"), (EmoteSpot.Bar, "the title bar"), (EmoteSpot.Track, "the bar itself"), (EmoteSpot.Search, "a text field"));

    public EmoteView View { get; }
    public Corners At { get; }
    public static Corners PlacesOf(bool couple, bool gms2) => couple ? gms2 ? two2 : two : gms2 ? alone2 : alone;
    /// <summary>What the original's counts at the bottom of the screen, in whole units: the picture over its title too.</summary>
    internal static float CountedHeight(bool couple, EmoteView view) => (float)(Math.Round(PlacesOf(couple, view.Gms2).Height + OverTitle) * view.Fit);
    /// <summary>From a row to the next.</summary>
    public double StepY => View.Couple ? 70 : 104;
    public double TileHigh => StepY - (StepX - TileWidth);
    public RowList Grid => Lists[0];
    /// <summary>An emote's picture was pulled away from its place, on the way to a quick slot.</summary>
    public Action<uint> EmoteDrag = static _ => { };

    public EmoteWindow(EmoteView view) : base(1)
    {
        View = view;
        At = PlacesOf(view.Couple, view.Gms2);
        Grid.Place(At.ListX, At.ListY, StepX * view.Columns, At.ListHeight);
        Grid.Bar.Place(At.BarX, At.BarY, BarWide, Arrow, At.BarHeight - 2 * Arrow);
        // the picture that stands over the title counts
        view.CentredSize = (At.Width, At.Height + OverTitle);
        view.AtLeft = true;
        view.Moved = Changes;
        view.Back = Back;
        Fill();
    }

    public override double Width => At.Width;
    public override double Height => At.Height;
    public override PressSounds Sounds => sounds;

    void Changes(EmoteChange what)
    {
        if ((what & EmoteChange.List) != 0) Fill();
        else if ((what & EmoteChange.Keys) != 0) Grid.MarkAll();
        Relay(what == EmoteChange.Search ? PlacedMarks.Search | PlacedMarks.States : PlacedMarks.All & ~PlacedMarks.Own);
    }

    void Fill()
    {
        Grid.SetRows(View.Rows, StepY);
        if (View.Newest != shown && View.IndexOf(shown = View.Newest) is >= 0 and var i) Grid.Show(i / View.Columns, StepY);
    }
    uint shown;

    void Put(PlaceList into, EmoteSpot part, int index, double x, double y, double w, double h, long thing = 0, bool off = false, bool pad = true) =>
        into.Add((int)part, index, x, y, w, h, thing, off, FingerHit.Target, pad);

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        if (View.HasTools)
        {
            Put(into, EmoteSpot.Search, 0, At.SearchX, At.SearchY, SearchWidth, SearchHeight);
            if (View.Search.Length > 0) Put(into, EmoteSpot.Cross, 0, At.SearchX + CrossX, At.SearchY + MagnifierY + 1, 23, 23);
            Put(into, EmoteSpot.Magnifier, 0, At.SearchX + MagnifierX, At.SearchY + MagnifierY, 24, 25, pad: false);
            Put(into, EmoteSpot.FavoriteOnly, 0, At.StarX, At.StarY, 28, 29);
            Put(into, EmoteSpot.Order, 0, At.StarX + OrderX, At.StarY, 28, 29);
        }
        into.Begin(0);
        for (int row = Grid.First; row < Grid.End; row++)
        {
            into.In(row);
            double y = Grid.YOf(row);
            for (int c = 0, i = row * View.Columns; c < View.Columns && i < View.Emotes.Count; c++, i++)
            {
                var e = View.Emotes[i];
                double x = At.ListX + c * StepX;
                Put(into, EmoteSpot.Emote, i, x + SlotIn, y + SlotIn, SlotSize, SlotSize, e.Id);
                if (View.HasKeys) Put(into, EmoteSpot.Key, i, x + SlotIn, y + KeyY, KeyWidth, KeyHeight, e.Id);
                if (View.HasTools) Put(into, EmoteSpot.Star, i, x + StarIn, y + StarIn, StarSize, StarSize, e.Id, pad: false);
            }
        }
        into.Begin();
        Put(into, EmoteSpot.Close, 0, At.CloseX, 16, 26, 27);
    }

    /// <summary>The emote's picture or the star in its corner, which has no words of its own.</summary>
    public static bool InTile(PlaceHit hit) => (EmoteSpot)hit.Part is EmoteSpot.Emote or EmoteSpot.Star;
    /// <summary>The emote whose picture is lit, -1 for none: also from its star and from its key.</summary>
    public int LitEmote => InTile(Hover) || (EmoteSpot)Hover.Part == EmoteSpot.Key ? Hover.Index : -1;
    protected override bool KeepsItsTooltip(int part) => (EmoteSpot)part is EmoteSpot.Emote or EmoteSpot.Star;

    public Emote On(PlaceHit hit) => (EmoteSpot)hit.Part is EmoteSpot.Emote or EmoteSpot.Key or EmoteSpot.Star && hit.Index < View.Emotes.Count ? View.Emotes[hit.Index] : null;

    PlaceHit last;
    uint lastAt;
    /// <summary>Two clicks on one emote this short after each other are a double click (ms).</summary>
    const uint Twice = 400;

    protected override void Click(PlaceHit hit, bool shift)
    {
        bool twice = hit.Equals(last) && Now() - lastAt < Twice;
        (last, lastAt) = twice ? (default, 0) : (hit, Now());
        switch ((EmoteSpot)hit.Part)
        {
            // the global version's window takes a double click for it
            case EmoteSpot.Emote: if (!View.Gms2 || twice) Use(hit); break;
            case EmoteSpot.Key: if (On(hit) is { } k) View.WaitForKey(k.Id); break;
            case EmoteSpot.Star: if (On(hit) is { } s) View.PickFavorite(s.Id); break;
            case EmoteSpot.Magnifier: View.PickSearch(); break;
            case EmoteSpot.Cross: View.ClearSearch(); break;
            case EmoteSpot.FavoriteOnly: View.PickFavoriteOnly(); break;
            case EmoteSpot.Order: View.PickOrder(); break;
        }
    }

    /// <summary>Does the emote of a place, if it has one.</summary>
    public void Use(PlaceHit hit) { if (On(hit) is { } e) View.Use(e.Id); }

    public override bool HasRightClick(PlaceHit hit) => View.HasKeys && (EmoteSpot)hit.Part == EmoteSpot.Emote;
    protected override void RightClick(PlaceHit hit, double x, double y) { if (ShiftDown() && On(hit) is { } e) View.Preview(e.Id); }

    /// <summary>A press anywhere but on the field of the emote that waits for its key ends the wait.</summary>
    protected override void PressBegins(PlaceHit on)
    {
        if (View.Waiting != 0 && !((EmoteSpot)on.Part == EmoteSpot.Key && On(on)?.Id == View.Waiting)) View.EndWait();
    }
    public override bool Back()
    {
        if (View.Waiting == 0) return false;
        View.EndWait();
        return true;
    }

    protected override bool PulledAway(PlaceHit part)
    {
        if ((EmoteSpot)part.Part != EmoteSpot.Emote || On(part) is not { } e) return false;
        EmoteDrag(e.Id);
        return true;
    }

    // ---- the search

    protected override int FieldPart => View.HasTools ? (int)EmoteSpot.Search : -1;
    protected override void Typed() => Relay(PlacedMarks.Search | PlacedMarks.States);

    // ---- the pad

    public override string PadWord(PlaceHit hit) => (EmoteSpot)hit.Part switch
    {
        EmoteSpot.Emote => "$s_ms2godot_bag_use",
        EmoteSpot.Search => null,
        _ => "ok",
    };
    public override (int Part, int Index) PadFirst => View.Emotes.Count > 0 ? ((int)EmoteSpot.Emote, Grid.First * View.Columns) : ((int)EmoteSpot.Close, 0);
}
