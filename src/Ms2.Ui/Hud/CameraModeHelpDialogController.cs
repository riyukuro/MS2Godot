using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>
/// UICameraModeHelpDialog (dialog 0x4f3e, movie uicameramodehelpdialog, GetTypeName "CameraModeHelpDialog", uicameramodehelpdialog.cpp:40-47):
/// the help the home menu's free camera opens (UIHomeMenuDialog::SetFreeCamera, uihomemenudialog.cpp:668-672) and the photo studio menu
/// opens (uiphotostudiomenudialog.cpp:120). It is a plain overlay with a drag bar: no buttons, no host.
/// <para>STILL-OPEN: vfunc_43 (@0x140e05360, :52-57) calls the movie entity's vfunc_2(6, -300, 0) (an ASGameEntity method, not recovered)
/// after the dialog's own load step.</para>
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
}
