using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>What is picked up by itself in the window drawn by the engine: the same values as the movie gets, and the same callbacks.</summary>
public sealed partial class ItemGetOptionDialogController
{
    /// <summary>The window drawn by the engine; null while the movie shows them.</summary>
    public LootOptionView Native { get; set; }

    /// <summary>Another window takes the place of the open one: what was changed in it stays.</summary>
    public void ShowAgain() => again = true;
    bool again;

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);

    void ShowNative()
    {
        var o = Options;
        bool pet = Feature(0x8d), gem = Feature(0x2e), merat = !RegionCn();
        Native.Show(k => k switch
        {
            LootKind.Equip => o.Equip,
            LootKind.GemStone => gem ? o.GemStone : null,
            LootKind.Consume => o.Consume,
            LootKind.Etc => o.Etc,
            LootKind.Meso => o.Meso,
            LootKind.Merat => merat ? o.Merat : null,
            LootKind.Token => o.Token,
            LootKind.Other => o.Other,
            LootKind.Pet => pet ? o.Pet : null,
            _ => null,
        }, o.EquipGrade is >= 1 and <= GradeRows ? o.EquipGrade - 1 : 0);
    }
}
