using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// A small card of a phone that leaves the game in view: it has no title and no frame of the page's size, and the scene says where there is
/// room for it. It has some shapes, the best one first, and takes the first that finds room: beside everything, else beside what is needed.
/// </summary>
public abstract class PhoneCardWindow : PhoneProgressWindow
{
    protected PhoneArea Area { get; }
    readonly List<PhoneRect> taken = new();
    PhoneRect room;
    int needed;
    bool unplaced = true;

    protected PhoneCardWindow(PhoneKit kit) : base(kit, 0)
    {
        Area = AddArea("card", 0, 0);
        (Area.Look, Area.Hidden, Bar.Hidden) = (PhoneLook.None, true, true);
    }

    /// <summary>Where it stands, empty before it was placed.</summary>
    public PhoneRect Stands => Area.Hidden ? default : Area.Box;
    /// <summary>The shape it has now.</summary>
    protected int Shape { get; private set; }
    protected abstract int Shapes { get; }
    /// <summary>How many of them, the last ones, say less than the others: only for a screen where none of the others has room.</summary>
    protected virtual int Spare => 0;
    /// <summary>Whether what stands on the screen matters more than it: then it stays away where no shape has room, else it stands at the top, over that.</summary>
    protected virtual bool Yields => false;
    protected abstract (int W, int H) SizeOf(int shape);
    protected abstract void BuildCard(PhoneRect box);

    protected override bool Framed => false;
    protected override PhoneRect Covers => Stands;
    protected override PhoneRect NoteBeside => Stands;

    /// <summary>It shows something else and may have another size.</summary>
    protected void Renew() { unplaced = true; MarkAll(); Wake(); }

    /// <summary>The screen's room for the card, and what stands in it: the first <paramref name="needed"/> are kept free before the others.
    /// Nothing is done while nothing moved.</summary>
    public void Place(PhoneRect room, IReadOnlyList<PhoneRect> taken, int needed)
    {
        bool same = room == this.room && needed == this.needed && taken.Count == this.taken.Count;
        for (int i = 0; same && i < taken.Count; i++) same = taken[i] == this.taken[i];
        if (same) return;
        (this.room, this.needed) = (room, needed);
        this.taken.Clear();
        this.taken.AddRange(taken);
        Renew();
    }

    protected override void BeforeSettle()
    {
        if (!unplaced) return;
        unplaced = false;
        var before = Touched;
        var box = room.Empty ? default : Free();
        (Area.Box, Area.Hidden) = (box, box.Empty);
        if (Touched != before) TouchedChanged?.Invoke();
    }

    PhoneRect Free()
    {
        for (int count = taken.Count; ; count = needed)
        {
            var kept = count == taken.Count ? taken : taken.GetRange(0, count);
            bool last = count <= needed;
            for (Shape = 0; Shape < (last ? Shapes : Shapes - Spare); Shape++)
            {
                var (w, h) = SizeOf(Shape);
                if (PhoneHouseRoom.Free(room, kept, h, w, w, M.Gap) is { Empty: false } box) return box;
            }
            if (last) break;
        }
        Shape = Shapes - 1;
        if (Yields) return default;
        // over what stands there, at the top
        var (wide, high) = SizeOf(Shape);
        return new PhoneRect(room.X + (room.W - wide) / 2, room.Y, wide, high);
    }

    protected override void Build(PhoneArea area)
    {
        if (area != Area || Area.Hidden) return;
        Area.Parts.Add(new PhonePart { Name = "window", Kind = PhoneKind.Panel, Look = PhoneLook.Clear, Box = Area.Box });
        BuildCard(Area.Box.Less(M.Gap));
    }
}
