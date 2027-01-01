using Ms2.Avm2;
using Ms2.Ui.Skills;

namespace Ms2.Ui.Hud;

/// <summary>The job advancement in the window drawn by the engine.</summary>
public sealed partial class ChangeJobDialogController
{
    ChangeJobView native;
    /// <summary>The window drawn by the engine; null while the movie shows it.</summary>
    public ChangeJobView Native
    {
        get => native;
        set
        {
            native = value;
            if (value != null) value.TipOfSkill = TipOfSkill;
        }
    }

    /// <summary>The skill's name (the phone's cards carry it; the movie shows it in the tooltip only).</summary>
    public Func<uint, string> SkillName = static _ => "";

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);
    protected override void FitTo(double stageW, double stageH) => Native?.FitTo(stageW, stageH);
    public override void Layout(double stageW, double stageH)
    {
        if (Native is { } n) n.Layout(this, base.Layout, stageW, stageH); else base.Layout(stageW, stageH);
    }
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();

    void Fill(ChangeJobData d)
    {
        var skills = new List<PreviewSkill>(d.Skills1.Count + d.Skills2.Count);
        Row(d.Skills1, 0);
        Row(d.Skills2, ChangeJobView.Across);
        Native.SetJob(d.ChangeSubJobCode, d.JobName, d.Desc, d.SkillDesc1, d.SkillDesc2, d.Movie, skills);

        // a skill the table lacks leaves no gap: the next one takes its place
        void Row(IReadOnlyList<uint> ids, int first)
        {
            int n = 0;
            foreach (uint id in ids)
                if (n < ChangeJobView.Across && SkillData(id) is { } s) skills.Add(new PreviewSkill(first + n++, id, SkillName(id) ?? "", "", s.Icon ?? ""));
        }
    }

    AsTooltip TipOfSkill(int place)
    {
        if (Native != null)
            foreach (var s in Native.Skills) if (s.Place == place) return SkillTooltip(s.Id);
        return null;
    }
}
