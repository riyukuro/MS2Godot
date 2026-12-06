using Ms2.Net.Packets;

namespace Ms2.Ui.Hud;

/// <summary>
/// UIQuizOXWelcomeDialog (client/ms2/uiquizoxwelcomedialog.cpp, UI id 0x4f48, type name "QuizOXWelcomeDialog", movie
/// uiquizoxwelcomedialog): the welcome window of the UGC OX quiz event (stage step 10, FUN_140e00d90 / FUN_140e00f00 of
/// unit_140dfef30_ugcoxevent.cpp). The host sees the start button. The ctor sets SetFlag(1, 1), m_bHost is 0.
/// </summary>
public sealed class QuizOxWelcomeDialogController : UiController
{
    public const int UiId = 0x4f48;
    public const string Name = "QuizOXWelcomeDialog";

    public override string Movie => "uiquizoxwelcomedialog";
    public override string TypeName => Name;
    protected override string EntityMethod => "SetHost";
    public override bool NotClosable => true;

    /// <summary>The HomeAction send (SendOp 0x90).</summary>
    public Action<UgcOxRequest> Send = _ => { };

    /// <summary>m_bHost.</summary>
    public bool IsHost { get; private set; }

    /// <summary>SetHost(bool): stores it and calls the movie's "SetHost" with 1 or 0.</summary>
    public void SetHost(bool host)
    {
        IsHost = host;
        if (Host?.Entity != null) Host.Invoke(Host.Entity, "SetHost", host ? 1 : 0);
    }

    /// <summary>OnLoadComplete: UIDialog's, then SetHost(m_bHost).</summary>
    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        SetHost(IsHost);
    }

    /// <summary>vfunc_43: UIDialog's, then the entity aligned (0, 0, 0).</summary>
    public override void Layout(double stageW, double stageH)
    {
        base.Layout(stageW, stageH);
        if (Host?.Entity != null) Host.Align(Host.Entity, 0, 0, 0);
    }

    /// <summary>"OnClickStart": SendStartQuiz, HomeAction 10, 7.</summary>
    public override bool OnCallback(string name, object[] args)
    {
        if (base.OnCallback(name, args)) return true;
        if (!string.Equals(name, "OnClickStart", StringComparison.OrdinalIgnoreCase)) return false;
        Send(new UgcOxRequest(UgcOxRequest.SubStart));
        return true;
    }
}
