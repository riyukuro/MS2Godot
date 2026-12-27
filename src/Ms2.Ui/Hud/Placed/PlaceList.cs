using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

/// <summary>The parts every <see cref="PlacedWindow"/> has. A window's own enum begins with the same names in this order, so its sounds
/// (<see cref="PressSounds"/>) and its marks count from one list.</summary>
public static class WindowPart
{
    public const int None = 0, Body = 1, Bar = 2, Close = 3, Up = 4, Down = 5, Thumb = 6, Track = 7, First = 8;
}

/// <summary>A part of a placed window and which one of its kind: a row's number, a button's.</summary>
public readonly record struct PlaceHit(int Part, int Index = 0)
{
    // the generated comparison goes through a comparer per type, which a release build compiles at the first open
    public bool Equals(PlaceHit o) => Part == o.Part && Index == o.Index;
    public override int GetHashCode() => Part << 20 ^ Index;
    public bool Any => Part != WindowPart.None;
}

/// <summary>Where a link of a text stands. The window learns it from whoever lays the text out.</summary>
public readonly record struct LinkBox(string Address, double X, double Y, double Width, double Height);

/// <summary>Where a part is now, in the window's units, and what is on it.</summary>
public struct Place
{
    public int Part, Index;
    public double X, Y, Width, Height;
    /// <summary>What the place shows (a trophy's number): a press ends where it began only while this stays the same.</summary>
    public long Thing;
    /// <summary>It is there and cannot be used now.</summary>
    public bool Off;
    /// <summary>The pad's focus stands on it.</summary>
    public bool Pad;
    public FingerHit Finger;
    /// <summary>The list and its row the place moves with, -1 for a place of the window itself.</summary>
    public int List, Row;
    public int Area;

    public readonly PlaceHit Hit => new(Part, Index);
    public readonly double Right => X + Width;
    public readonly double Bottom => Y + Height;
    public readonly bool Has(double x, double y) => x >= X && y >= Y && x < X + Width && y < Y + Height;
}

/// <summary>
/// The places of a window as they stand, each named once: the mouse, a finger, the pad and the canvas all read this list. A later place
/// lies over an earlier one. It is filled again and again, which costs no memory.
/// </summary>
public sealed class PlaceList
{
    readonly List<Place> places = new();
    readonly List<int> areas = new();       // the list an area scrolls with, -1 for none
    int list = -1, row = -1;

    public int Count => places.Count;
    public Place this[int i] => places[i];
    public int Areas => areas.Count;
    public int ListOf(int area) => areas[area];
    /// <summary>The first place of the box that lies over the window, or the count without one. While <see cref="Alone"/> nothing else takes the mouse.</summary>
    public int Over { get; private set; } = int.MaxValue;
    public bool Alone { get; private set; }
    /// <summary>A list belongs to that box: one of the box's areas scrolls with it, also one whose rows have no places.</summary>
    public bool HasOver(int which)
    {
        for (int i = overArea; i < areas.Count; i++) if (areas[i] == which) return true;
        return false;
    }
    int overArea = int.MaxValue;

    public void Clear() { places.Clear(); areas.Clear(); (list, row, Over, overArea, Alone) = (-1, -1, int.MaxValue, int.MaxValue, false); }

    /// <summary>The places from here on are in an area of their own: a direction of the pad stays in it as long as it can.</summary>
    public PlaceList Begin() { areas.Add(-1); (list, row) = (-1, -1); return this; }
    /// <summary>An area that scrolls; its places are said row by row (<see cref="In"/>).</summary>
    public PlaceList Begin(int scrolls) { areas.Add(scrolls); (list, row) = (scrolls, -1); return this; }
    /// <summary>The places from here on move with a row of the area's list.</summary>
    public void In(int listRow) => row = listRow;
    /// <summary>The places from here on lie in a box over the window.</summary>
    public PlaceList Above(bool alone) { (Over, overArea, Alone) = (places.Count, areas.Count, alone); return Begin(); }

    public void Add(int part, int index, double x, double y, double width, double height, long thing = 0, bool off = false, FingerHit finger = FingerHit.Target, bool pad = true)
    {
        if (areas.Count == 0) Begin();
        places.Add(new Place
        {
            Part = part, Index = index, X = x, Y = y, Width = width, Height = height, Thing = thing, Off = off, Pad = pad,
            Finger = off ? FingerHit.None : finger, List = list, Row = row, Area = areas.Count - 1,
        });
    }

    public int Find(PlaceHit hit)
    {
        for (int i = 0; i < places.Count; i++) if (places[i].Part == hit.Part && places[i].Index == hit.Index) return i;
        return -1;
    }

    /// <summary>The topmost place at a point, -1 for none. A place in a list counts only inside of its view.</summary>
    public int At(double x, double y, IReadOnlyList<RowList> lists)
    {
        for (int i = places.Count - 1; i >= 0; i--)
        {
            if (Alone && i < Over) return -1;
            var p = places[i];
            if (p.Has(x, y) && (p.List < 0 || lists[p.List].Has(x, y))) return i;
        }
        return -1;
    }
}

/// <summary>
/// A list of a window whose rows have their own heights. It scrolls by single pixels and tells which rows show, so a window makes only
/// those: a list of thousands costs what its page costs.
/// </summary>
public sealed class RowList
{
    public double X { get; private set; }
    public double Y { get; private set; }
    public double Width { get; private set; }
    public double Height { get; private set; }
    public readonly ListScroll Bar = new();
    /// <summary>The rows stand side by side: a row's "top" is its left end, and the list goes to the left and right.</summary>
    public bool Sideways;
    /// <summary>How far a row's picture goes beyond the row.</summary>
    public double Reach;
    double Along => Sideways ? Width : Height;
    /// <summary>The window shows a page without this list: it takes no mouse and draws nothing.</summary>
    public bool Hidden { get; private set; }
    public void Hide() { if (Count > 0) SetRows(0, 1); Hidden = true; }

    // the top of each row and, last, the end of the list; null while all rows are as high
    double[] tops = new double[1];
    double step;
    public int Count { get; private set; }
    /// <summary>Goes up when the rows are others, so whoever drew them draws them again.</summary>
    public int Version { get; private set; }
    int marked = -1;
    /// <summary>The one row that is to be drawn again, -1 for none; taking it clears it.</summary>
    public int TakeMarked() { int m = marked; marked = -1; return m; }

    public void Place(double x, double y, double width, double height) => (X, Y, Width, Height) = (x, y, width, height);
    public bool Has(double x, double y) => !Hidden && x >= X && y >= Y && x < X + Width && y < Y + Height;

    /// <summary>The rows from now on. <paramref name="high"/> says how far it is from a row to the next, null: <paramref name="each"/>
    /// for all. <paramref name="end"/> is what the last row needs beyond that.</summary>
    public void SetRows(int count, double each, Func<int, double> high = null, double end = 0)
    {
        Count = count;
        Hidden = false;
        Version++;
        marked = -1;
        step = high == null ? each : 0;
        double y = count * each;
        if (high != null)
        {
            if (tops.Length < count + 1) tops = new double[Math.Max(count + 1, 2 * tops.Length)];
            y = 0;
            for (int i = 0; i < count; i++) { tops[i] = y; y += high(i); }
            tops[count] = y;
        }
        Bar.Unit = Math.Max(1, (int)Math.Round(each));
        Bar.SetRows((int)Math.Ceiling(count == 0 ? 0 : y + end), (int)Along);
    }

    /// <summary>A row shows something else and is as high as before.</summary>
    public void Mark(int row) { if (marked >= 0 && marked != row) Version++; else marked = row; }
    /// <summary>All rows show something else.</summary>
    public void MarkAll() => Version++;

    /// <summary>A row's top from the list's beginning.</summary>
    public double Top(int row) => step > 0 ? Math.Clamp(row, 0, Count) * step : tops[Math.Clamp(row, 0, Count)];
    /// <summary>Where a row stands in the window now.</summary>
    public double YOf(int row) => Sideways ? Y : Y + Top(row) - Bar.First;
    public double XOf(int row) => Sideways ? X + Top(row) - Bar.First : X;

    /// <summary>The row at a height of the list, the nearest one beyond its ends.</summary>
    public int RowAt(double top)
    {
        if (Count == 0) return 0;
        if (step > 0) return Math.Clamp((int)(top / step), 0, Count - 1);
        int low = 0, high = Count - 1;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            if (tops[middle] <= top) low = middle; else high = middle - 1;
        }
        return low;
    }

    /// <summary>The first row that shows, and the one after the last.</summary>
    public int First => RowAt(Bar.First - Reach);
    public int End => Count == 0 ? 0 : RowAt(Bar.First + Along + Reach - 0.5) + 1;

    /// <summary>Moves the list until a row shows whole, or from its top on when it is higher than the view.</summary>
    public void Show(int row, double height)
    {
        double top = Top(row);
        if (top < Bar.First || height >= Along) Bar.MoveTo((int)Math.Floor(top));
        else if (top + height > Bar.First + Along) Bar.MoveTo((int)Math.Ceiling(top + height - Along));
    }
    /// <summary>Moves the list until a row stands in the middle, as far as the list goes.</summary>
    public void Centre(int row) => Bar.MoveTo((int)Math.Round((Top(row) + Top(row + 1) - Along) / 2));
}
