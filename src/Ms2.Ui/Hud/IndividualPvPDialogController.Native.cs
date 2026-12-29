using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>The same window drawn by the engine.</summary>
public sealed partial class IndividualPvPDialogController
{
    ArenaView native;
    /// <summary>The window drawn by the engine; null while the movie shows it.</summary>
    public ArenaView Native
    {
        get => native;
        set
        {
            native = value;
            if (value == null) return;
            value.Pick = OnClickArena;
            value.Do = act =>
            {
                if (act == ArenaAct.Register) OnRegister();
                else if (act == ArenaAct.Unregister) OnUnregister();
                else if (act == ArenaAct.Join) OnJoin();
            };
        }
    }

    /// <summary>The original's counts less than its frame.</summary>
    protected override float? CountedHeight => Native is { } v ? (float)(573 * v.Fit) : null;

    ItemInfoSlot SlotOf(string binding) => binding.Length > 0 ? Model.ItemSlots.GetValueOrDefault(binding) : null;

    /// <summary>What the load does with the movie's buttons: the arenas' names, the arena of the last time, and the one that is being rebuilt.</summary>
    void LoadNative()
    {
        native.Model = Model;
        arenas.Clear();
        for (int i = 1; i <= ArenaView.Arenas; i++)
        {
            if (Arenas?.Get(i) is not { } row) break;
            arenas[i] = native;
            native.ShowName(i, ArenaText(row.NameId), Common(NoWaitLabel));
        }
        if (arenas.Count == 0) return;
        if (LastPage == 2) LastPage = 1;
        SelectArena(LastPage < 4 && 1 < LastPage && arenas.ContainsKey(LastPage) ? LastPage : 1);
        UpdateWaitTimeLabels();
        native.Shut(2, RenovationLabel);
    }

    public override Ms2.Avm2.AsObject FindEntity() => Native?.Open(Host) ?? base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    protected override void FitTo(double stageW, double stageH) => Native?.FitTo(stageW, stageH);
    public override void Layout(double stageW, double stageH)
    {
        if (Native is { } n) n.Layout(this, base.Layout, stageW, stageH); else base.Layout(stageW, stageH);
    }
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);
}
