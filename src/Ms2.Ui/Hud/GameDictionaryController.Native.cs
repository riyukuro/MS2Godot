using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The dictionary in the window drawn by the engine: the same entries and texts as the movie gets.</summary>
public sealed partial class GameDictionaryController
{
    /// <summary>The window drawn by the engine; null while the movie shows the dictionary.</summary>
    public GameDictionaryView Native
    {
        get => native;
        set
        {
            native = value;
            if (value != null) value.Follow = address => MailWindowHost.Follow(this, address);
        }
    }
    GameDictionaryView native;

    /// <summary>Escape shuts what is open in the window before the window.</summary>
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);

    /// <summary>The entry that shows, kept while an open window changes its form; what is written goes on as what is searched for.</summary>
    Entry chosen, kept;
    public override void Keep()
    {
        kept = chosen;
        search = Native?.Search ?? (Host.Child("m_inputSearch") is { } input ? Str(Host.Get(input, "text")) : search);
    }

    void ShowNative()
    {
        Native.Model = Model;
        Native.SetSearch(search);
        Fill();
        PickKept();
        SelectFirstRow();
    }

    void PickKept()
    {
        if (kept is not { } e) return;
        kept = null;
        if (Native == null) return;
        for (int i = 0; i < Native.Rows.Count; i++) if (e.Same(Native.Rows[i])) { Native.PickRow(i); return; }
    }
}
