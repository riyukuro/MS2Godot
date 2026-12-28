using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The symbols in the window drawn by the engine: the same rows as the movie gets.</summary>
public partial class NametagSymbolSettingController
{
    /// <summary>The window drawn by the engine; null while the movie shows them.</summary>
    public NametagSymbolView Native { get; set; }

    ushort? kept;
    /// <summary>Another window takes the place of the open one: the symbol chosen in it stays chosen.</summary>
    public void ShowAgain()
    {
        int row = Native?.Chosen ?? (Host.Child("m_list") is { } list ? Rt.ToInt32(Host.Get(list, "selectedIndex")) : -1);
        kept = (uint)row < (uint)rows.Count ? rows[row] : null;
    }

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);
}
