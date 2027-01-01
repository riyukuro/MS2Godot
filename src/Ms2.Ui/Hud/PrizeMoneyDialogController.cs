namespace Ms2.Ui.Hud;

/// <summary>
/// UIPrizeMoneyDialog (client/ms2/uiprizemoneydialog.cpp, UI id 0x4f46, type name "PrizeMoneyDialog", movie uiprizemoneydialog):
/// the UGC OX quiz event's two prize amounts, the total and the share of each winner. HomeAction kind 10 stage packets
/// (FUN_140e00b40, unit_140dfef30_ugcoxevent.cpp:533) open it and set the amounts. Not closable (SetFlag(1, 1), <see cref="NotClosable"/>), no tween; the
/// dialog object outlives its movie, so amounts set before the open show at the load.
/// </summary>
public sealed class PrizeMoneyDialogController : UiController
{
    public override string Movie => "uiprizemoneydialog";
    public override string TypeName => Name;
    /// <summary>The ctor's SetFlag(1, 1) (uiprizemoneydialog.cpp:37): the Esc key and CloseAllDialogs pass it by (UIDialog::vfunc_13,
    /// uidialog.cpp:848; CUIService::IsDialogClosable, uiservice.cpp:1009).</summary>
    public override bool NotClosable => true;
    public const string Name = "PrizeMoneyDialog";
    public const int UiId = 0x4f46;

    protected override string EntityMethod => "setPrizeMoney";
    /// <summary>The ctor sets no tween.</summary>
    protected override bool TweenEnabled => false;
    protected override bool HasDragBar => PartHost != null || base.HasDragBar;

    /// <summary>SetPrizeMoney's two amounts (0 from the ctor).</summary>
    public long Total { get; private set; }
    public long PerWinner { get; private set; }

    /// <summary>What the engine draws; null with the original movie.</summary>
    public NativePrizeMoney Panel { get; private set; }

    /// <summary>OnLoadComplete @0x140e78270: UIDialog's, then UpdatePrizeMoney.</summary>
    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        Panel = PartHost == null ? null : new NativePrizeMoney(Host, PartHost.Entity);
        UpdatePrizeMoney();
    }

    /// <summary>vfunc_43 @0x140e782a0: UIDialog's, then align (1, 0, 0x44).</summary>
    public override void Layout(double stageW, double stageH)
    {
        base.Layout(stageW, stageH);
        if (Host?.Entity != null) Host.Align(Host.Entity, 1, 0, 0x44);
    }

    /// <summary>SetPrizeMoney @0x140e78330: both amounts kept, then UpdatePrizeMoney.</summary>
    public void SetPrizeMoney(long total, long perWinner)
    {
        Total = total;
        PerWinner = perWinner;
        UpdatePrizeMoney();
    }

    /// <summary>UpdatePrizeMoney @0x140e78380: with the movie, setPrizeMoney of both amounts as grouped number text (FUN_1409404f0).</summary>
    void UpdatePrizeMoney()
    {
        if (Host?.Entity == null) return;
        string total = AchieveTexts.Group(Total), perWinner = AchieveTexts.Group(PerWinner);
        if (Panel != null) Panel.Show(total, perWinner);
        else Host.Invoke(Host.Entity, "setPrizeMoney", total, perWinner);
    }
}
