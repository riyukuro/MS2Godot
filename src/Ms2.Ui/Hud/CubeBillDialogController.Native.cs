using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The bill of a piece in the window drawn by the engine.</summary>
public sealed partial class CubeBillDialogController
{
    /// <summary>The window drawn by the engine; null while the movie shows the bill.</summary>
    public CubeBillView Native { get; set; }

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    public override bool CoversStage => Native is { CoversStage: true };
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);

    /// <summary>What <see cref="Members"/> gives the movie, as lines.</summary>
    void FillNative()
    {
        var lines = new List<CubeBillView.Line>();
        foreach (var (key, value) in Members())
        {
            if (value is not List<object> parts)
            {
                lines.Add(new(key switch { "meso" => CubeBillView.MesoLabel, "redmerat" => CubeBillView.RedMeratLabel, _ => CubeBillView.MeratLabel }, (string)value, false));
                continue;
            }
            foreach (Dictionary<string, object> part in parts) lines.Add(new((string)part["name"], (string)part["money"], true));
        }
        Native.Show(bill.Cost.Preview, Description(), lines);
    }

    /// <summary>The open bill can take another form.</summary>
    public bool CanShowAgain => !IsClosed && !CloseAsked;
}
