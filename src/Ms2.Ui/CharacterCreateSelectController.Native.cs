using Ms2.Avm2;
using Ms2.Ui.Hud;

namespace Ms2.Ui;

/// <summary>The job page drawn by the engine, or as the phone's page, in place of the movie.</summary>
public sealed partial class CharacterCreateSelectController
{
    JobChoiceView native;
    public JobChoiceView Native
    {
        get => native;
        set
        {
            native = value;
            if (value != null) value.Takes = () => !leaving && Host?.Entity != null && Rt.ToBoolean(Host.Get(Host.Entity, "mouseChildren"));
        }
    }

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };

    /// <summary>The page covers the whole stage and is as large as on the original's: its own size, larger on a tall stage.</summary>
    protected override bool AlignEntity(double stageW, double stageH)
    {
        if (Native is not { } n) return base.AlignEntity(stageW, stageH);
        if (n.CoversStage) return true;
        double r = JobChoiceWindow.Scale(stageW, stageH);
        Host.Set(Host.Entity, "scaleX", r);
        Host.Set(Host.Entity, "scaleY", r);
        Host.Set(Host.Entity, "x", 0.0);
        Host.Set(Host.Entity, "y", 0.0);
        n.SetStage(stageW / r, stageH / r);
        return true;
    }
}
