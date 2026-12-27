using Ms2.Avm2;
using Ms2.Ui.Hud;

namespace Ms2.Ui;

/// <summary>The login form drawn by the engine: the same calls and answers as the movie has.</summary>
public sealed partial class LoginDialogController
{
    /// <summary>The form drawn by the engine, with a mouse or on a phone; null while the movie shows it.</summary>
    public LoginView Native { get; set; }

    public override AsObject FindEntity()
    {
        if (Native == null) return base.FindEntity();
        var form = Native.Open(Host);
        // the two lines are members of the form, as in the movie
        foreach (var line in new[] { "m_inputID", "m_inputPW" }) Host.Set(form, line, Host.Invoke(form, "getChildByName", line));
        return form;
    }
    public override bool CoversStage => Native is { CoversStage: true };

    /// <summary>Ours: an account was made from the login screen. Its name goes into the form, whose password is empty then.</summary>
    /// <param name="hidden">The name is not to be read there (streamer mode).</param>
    public void TakeMade(string id, bool hidden = false)
    {
        if (Host?.Entity == null) return;
        IdHidden = hidden;
        if (Native != null) { Native.TakeMade(id); return; }
        SetInputText("m_inputID", id);
        SetInputText("m_inputPW", "");
    }

    protected override bool AlignEntity(double stageW, double stageH)
    {
        if (Native == null) return base.AlignEntity(stageW, stageH);
        Native.Placing(stageW, stageH);
        return true;
    }
}
