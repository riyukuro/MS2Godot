using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The result of a battle in the window drawn by the engine.</summary>
public sealed partial class PvPResultDialogController
{
    PvpResultView native;
    /// <summary>What the engine draws; null while the movie shows the result.</summary>
    public PvpResultView Native
    {
        get => native;
        set
        {
            native = value;
            if (value != null) value.Leave = Close;
        }
    }

    public override AsObject FindEntity() => Native?.Open(Host) ?? base.FindEntity();
}
