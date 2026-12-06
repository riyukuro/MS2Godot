using Ms2.Avm2;
using Ms2.Net.Packets;

namespace Ms2.Ui.Hud;

/// <summary>
/// UIQuizOXSelectDialog (client/ms2/uiquizoxselectdialog.cpp, UI id 0x4f45, type name "QuizOXSelectDialog", movie
/// uiquizoxselectdialog): the O / X buttons an entrant answers with while the host's stage 3 runs (FUN_140e010c0 opens it for
/// mode 3). The ctor sets SetFlag(1, 1).
/// </summary>
public sealed class QuizOxSelectDialogController : UiController
{
    public const int UiId = 0x4f45;
    public const string Name = "QuizOXSelectDialog";

    public override string Movie => "uiquizoxselectdialog";
    public override string TypeName => Name;
    protected override string EntityMethod => "OnAnswerO";
    public override bool NotClosable => true;

    /// <summary>The HomeAction send (SendOp 0x90).</summary>
    public Action<UgcOxRequest> Send = _ => { };

    /// <summary>vfunc_43: UIDialog's, then the entity aligned (0, 0, -300).</summary>
    public override void Layout(double stageW, double stageH)
    {
        base.Layout(stageW, stageH);
        if (Host?.Entity != null) Host.Align(Host.Entity, 0, 0, -300);
    }

    /// <summary>"OnClickAnswer" with an argument: SendAnswer(PopInt), HomeAction 10, 0xb and the byte.</summary>
    public override bool OnCallback(string name, object[] args)
    {
        if (base.OnCallback(name, args)) return true;
        if (!string.Equals(name, "OnClickAnswer", StringComparison.OrdinalIgnoreCase)) return false;
        if (args is { Length: > 0 }) Send(new UgcOxAnswer((byte)Rt.ToInt32(args[0])));
        return true;
    }
}
