using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>
/// UICameraModeHelpDialog (dialog 0x4f3e, movie uicameramodehelpdialog, GetTypeName "CameraModeHelpDialog", uicameramodehelpdialog.cpp:40-47):
/// the help the home menu's free camera opens (UIHomeMenuDialog::SetFreeCamera, uihomemenudialog.cpp:668-672) and the photo studio menu
/// opens (uiphotostudiomenudialog.cpp:120). It is a plain overlay with a drag bar: no buttons, no host.
/// <para>vfunc_43 (@0x140e05360, :40-46), the layout pass: UIDialog's first, then the movie entity goes to the top right less 300
/// by ASDisplayObject::vfunc_2(6, -300, 0) (<see cref="UiHost.Align"/>).</para>
/// </summary>
public class CameraModeHelpDialogController : UiController
{
    public const int UiId = 0x4f3e;

    public override string Movie => "uicameramodehelpdialog";
    /// <summary>Unused: the movie class adds no public method, see FindEntity.</summary>
    protected override string EntityMethod => "";
    const string EntityClass = "UICameraHelpDialog";

    /// <summary>The movie's entity is found by its class (UICameraHelpDialog, in the root).</summary>
    public override AsObject FindEntity()
    {
        static Ms2.Avm2.Flash.AsDisplayObject Walk(Ms2.Avm2.Flash.AsDisplayObject o)
        {
            if (o.Class?.Name == EntityClass) return o;
            if (o is Ms2.Avm2.Flash.AsContainer c) foreach (var k in c.Children) if (Walk(k) is { } r) return r;
            return null;
        }
        return Host.Player.Root == null ? null : Walk(Host.Player.Root);
    }
    public override string TypeName => "CameraModeHelpDialog";

    /// <summary>vfunc_43 (@0x140e05360): UIDialog's layout, then with the movie entity vfunc_2(6, -300, 0).</summary>
    public override void Layout(double stageW, double stageH)
    {
        base.Layout(stageW, stageH);
        if (Host?.Entity is { } e) Host.Align(e, 6, -300, 0);
    }
}
