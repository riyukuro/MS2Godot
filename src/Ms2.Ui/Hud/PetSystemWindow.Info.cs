namespace Ms2.Ui.Hud;

/// <summary>The first page: the pet at the player's side, its values, what it can do and its bag.</summary>
public sealed partial class PetSystemWindow
{
    public const double PetX = 22, PetY = 257, PetWidth = 269, PetHeight = 368;
    public const double RenameX = 25, RenameY = 183, RenameWidth = 78, RenameHeight = 27, SlotX = 32, SlotY = 114, SlotSize = 60;
    public const double OptionX = 333, OptionY = 166.5, OptionWidth = 240, OptionHeight = 237, OptionBarX = 582, ListBarY = 159, ListBarHeight = 252;
    public const double TalentX = 609, TalentY = 168, TalentWidth = 264, TalentHigh = 78, TalentHeight = 3 * TalentHigh, TalentBarX = 873;
    /// <summary>The movie's list draws its rows as wide as the list, which is a little more than the 261 they are made for.</summary>
    public const double TalentStretch = TalentWidth / 261;
    public const double TalentButtonX = 228 * TalentStretch, TalentButtonY = 4, TalentButtonWidth = 28, TalentButtonHeight = 29;
    public const double BagX = 346, BagY = 475, CellStep = 63, BagHeight = 2 * CellStep - 3, BagBarX = 873, BagBarY = 459, BagBarHeight = 154;
    public const int BagInRow = 8;

    /// <summary>The text of the pet's values is one row as high as it is.</summary>
    public RowList Options => Lists[0];
    public RowList Talents => Lists[1];
    public RowList Bag => Lists[2];

    void InfoLists()
    {
        PlaceList(0, OptionX, OptionY, OptionWidth, OptionHeight, OptionBarX, ListBarY, ListBarHeight);
        PlaceList(1, TalentX, TalentY, TalentWidth, TalentHeight, TalentBarX, ListBarY, ListBarHeight);
        PlaceList(2, BagX, BagY, BagInRow * CellStep, BagHeight, BagBarX, BagBarY, BagBarHeight);
    }

    string options;
    void MovedInfo(bool turned)
    {
        var info = View.Info;
        if (!info.Has) { Options.Hide(); Talents.Hide(); Bag.Hide(); options = null; cooling = false; return; }
        if (turned || options != info.Options || Options.Hidden) { options = info.Options; Options.SetRows(1, OptionHeight); if (turned) Options.Bar.MoveTo(0); }
        Fill(Talents, info.Talents.Count, TalentHigh);
        if (info.HasBag) Fill(Bag, (info.Bag.Count + BagInRow - 1) / BagInRow, CellStep, SlotSize); else Bag.Hide();
        cooling = info.Bag.Any(static c => c.Remain > 0);
    }

    /// <summary><paramref name="last"/>: how high the last row is where the space under it does not count.</summary>
    static void Fill(RowList list, int rows, double high, double last = 0)
    {
        if (list.Count != rows || list.Hidden) list.SetRows(rows, high, end: last > 0 ? last - high : 0);
        list.MarkAll();
    }

    /// <summary>How high the text of the values is is known once it is laid out.</summary>
    public void SetOptions(double height)
    {
        height = Math.Max(height, OptionHeight);
        if (Options.Count == 0 || Options.Top(1) == height) return;
        int at = Options.Bar.First;
        Options.SetRows(1, height);
        Options.Bar.MoveTo(at);
        Relay(PlacedMarks.States | PlacedMarks.Scrolled);
    }

    void LayInfo(PlaceList into)
    {
        Put(into, PetSpot.Pet, 0, PetX, PetY, PetWidth, PetHeight);
        var info = View.Info;
        Put(into, PetSpot.Rename, 0, RenameX, RenameY, RenameWidth, RenameHeight, 0, !info.CanRename);
        if (!info.Has) return;
        Put(into, PetSpot.Slot, 0, SlotX, SlotY, SlotSize, SlotSize, Uid(info.Slot));
        into.Begin(1);
        for (int i = 0; i < info.Talents.Count; i++)
        {
            into.In(i);
            // beside its button, so that a pad finds both
            Put(into, PetSpot.TalentIcon, i, TalentX, Talents.YOf(i), info.Talents[i].Press != null ? TalentButtonX : TalentWidth, TalentHigh, i + 1);
            if (info.Talents[i].Press != null) Put(into, PetSpot.Talent, i, TalentX + TalentButtonX, Talents.YOf(i) + TalentButtonY, TalentButtonWidth, TalentButtonHeight, i + 1);
        }
        if (!info.HasBag) return;
        into.Begin(2);
        for (int i = 0; i < info.Bag.Count; i++)
        {
            into.In(i / BagInRow);
            Put(into, PetSpot.Cell, i, BagX + i % BagInRow * CellStep, Bag.YOf(i / BagInRow), SlotSize, SlotSize, Uid(info.Bag[i]));
        }
    }

    PetCell InfoCell(PlaceHit hit) => (PetSpot)hit.Part switch
    {
        PetSpot.Slot => View.Info.Slot,
        PetSpot.Cell => (uint)hit.Index < (uint)View.Info.Bag.Count ? View.Info.Bag[hit.Index] : null,
        _ => null,
    };

    void ClickInfo(PlaceHit hit)
    {
        switch ((PetSpot)hit.Part)
        {
            case PetSpot.Rename: View.Rename(); break;
            case PetSpot.Talent: View.PressTalent(hit.Index); break;
            case PetSpot.Slot or PetSpot.Cell when UsesSlots && CellOf(hit) is { Slot: not null } cell && Second(cell): View.UseSlot(cell, 0); break;
        }
    }

    void RunInfo(float dt)
    {
        var bag = View.Info.Bag;
        bool any = false;
        for (int i = 0; i < bag.Count; i++)
        {
            var c = bag[i];
            if (c.Remain <= 0) continue;
            float was = c.Remain;
            c.Remain = Math.Max(0, was - dt);
            any |= c.Remain > 0;
            if (BagWindow.CooldownStep(was, c.Total) == BagWindow.CooldownStep(c.Remain, c.Total) && BagWindow.TextStep(was) == BagWindow.TextStep(c.Remain)) continue;
            Bag.Mark(i / BagInRow);
            Relay(PlacedMarks.Scrolled);
        }
        cooling = any;
    }

    (int, int) InfoFirst => View.Info is { Has: true, HasBag: true } ? ((int)PetSpot.Cell, 0) : View.Info.Has ? ((int)PetSpot.Slot, 0) : ((int)PetSpot.Tab, 0);

    /// <summary>What the mouse is told over a part that is no item slot, null for nothing.</summary>
    public string TextOver(PlaceHit hit) => (PetSpot)hit.Part switch
    {
        // the whole line and its button tell the same, for another player's pet what the talent is
        PetSpot.Talent or PetSpot.TalentIcon when (uint)hit.Index < (uint)View.Info.Talents.Count => View.Info.Talents[hit.Index] is var t && t.PressTip is { Length: > 0 } tip ? tip : t.About,
        _ => null,
    };
}
