using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The fishing book in the window drawn by the engine: the same fish and texts as the movie gets.</summary>
public sealed partial class FishingBookController
{
    /// <summary>The window drawn by the engine; null while the movie shows the book.</summary>
    public FishingBookView Native
    {
        get => native;
        set
        {
            native = value;
            if (value == null) return;
            value.Follow = address => MailWindowHost.Follow(this, address);
            value.GaugeTip = () => GetTooltip([]);
        }
    }
    FishingBookView native;

    /// <summary>Escape shuts what is open in the window before the window.</summary>
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);

    /// <summary>The habitat, the page and the fish that show, kept while an open book changes its form.</summary>
    (int Tab, int Page, uint Fish)? kept;
    uint shown;
    public void Keep() => kept = (tab, page, shown);

    void ShowNative()
    {
        Native.Model = Model;
        var (atTab, atPage, fish) = kept ?? default;
        kept = null;
        // the phone lists the whole habitat: the window opens at the page of the fish that shows
        int at = fish == 0 ? -1 : SortedIds(atTab).IndexOf(fish);
        (tab, page) = (atTab, at < 0 ? atPage : at / PageSize);
        Fill(tab);
        SetFisher();
        int place = 0;
        for (int i = 0; i < PageSize; i++) if (Native.At(i)?.Id == fish) place = i;
        Native.PickPlace(place);
        if (fish != 0 && shown != fish) SetFish(fish);
    }

    void FillNative(List<uint> ids)
    {
        var fish = new List<BookFish>(ids.Count);
        foreach (uint id in ids) if (Table.Get(id) is { } data) fish.Add(new(id, data.IconPath, IsFishKnown(id), data.Rank, FishMedal(id), IsFishNew(id)));
        Native.SetFish(tab, page, fish, NewTabs());
    }
}
