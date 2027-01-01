using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The two teams' scores in the window drawn by the engine.</summary>
public sealed partial class PvPTeamScoreDialogController
{
    PvpTeamScoreView native;
    /// <summary>What the engine draws; null while the movie shows the scores.</summary>
    public PvpTeamScoreView Native
    {
        get => native;
        set
        {
            native = value;
            if (value != null) value.Toggle = () => ToggleResult?.Invoke();
        }
    }

    public override AsObject FindEntity() => Native?.Open(Host) ?? base.FindEntity();
}
