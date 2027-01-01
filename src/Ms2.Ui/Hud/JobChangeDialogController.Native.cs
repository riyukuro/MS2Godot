using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The preview of a job in the window drawn by the engine.</summary>
public sealed partial class JobChangeDialogController
{
    JobChangeView native;
    /// <summary>The window drawn by the engine; null while the movie shows it.</summary>
    public JobChangeView Native
    {
        get => native;
        set { native = value; if (value != null) value.TipOfSkill = place => GetTooltip([SkillPart + place.ToString(System.Globalization.CultureInfo.InvariantCulture)]); }
    }
    const string SkillPart = "m_skill";

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);
    protected override void FitTo(double stageW, double stageH) => Native?.FitTo(stageW, stageH);
}
