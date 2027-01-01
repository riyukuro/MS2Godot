using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The story book viewer's native side.</summary>
public sealed partial class CartoonDialogController
{
    /// <summary>What a native viewer shows and tells; null while the original movie plays.</summary>
    public CartoonView Native { get; set; }

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();

    public override bool CoversStage => Native is { CoversStage: true };

    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);

    protected override bool KeepsMovedPlace => true;

    protected override void FitTo(double stageW, double stageH) => Native?.FitTo(stageW, stageH);

    public override void Layout(double stageW, double stageH)
    {
        if (Native is { } n) n.Layout(this, base.Layout, stageW, stageH);
        else base.Layout(stageW, stageH);
    }

    /// <summary>The kind of the open book. Another one's paper has another size: the window keeps its middle where it was (the movie, whose papers
    /// lie in one large box, stands still).</summary>
    void NativeType(CartoonView n, int type)
    {
        var was = n.CentredSize;
        if (n.CoversStage || Host is not { Entity: not null, Player: { } p }) { n.SetType(type); return; }
        double fit = n.Fit;
        n.SetType(type);
        if (n.CentredSize == was) return;
        n.FitTo(p.StageW, p.StageH);
        var (x, y) = Position();
        SetPosition((float)(x + (was.Width * fit - n.CentredSize.Width * n.Fit) / 2), (float)(y + (was.Height * fit - n.CentredSize.Height * n.Fit) / 2));
        Resize(p.StageW, p.StageH, p.StageW, p.StageH);
    }
}
