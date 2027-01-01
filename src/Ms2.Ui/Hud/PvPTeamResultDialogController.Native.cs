using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The result of a team battle in the window drawn by the engine.</summary>
public sealed partial class PvPTeamResultDialogController
{
    PvpTeamResultView native;
    /// <summary>What the engine draws; null while the movie shows the result.</summary>
    public PvpTeamResultView Native
    {
        get => native;
        set
        {
            native = value;
            if (value != null) value.Leave = Close;
        }
    }

    public override AsObject FindEntity()
    {
        if (Native == null) return base.FindEntity();
        Native.Model = Host.Model;
        return Native.Open(Host);
    }
}
