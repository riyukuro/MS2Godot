namespace Ms2.Ui.Hud;

/// <summary>
/// UIKeyboardGuideDialog (dialog 0x4f0f, movie uikeyboardguidedialog, GetTypeName "KeyboardGuideDialog", uikeyboardguidedialog.cpp:34-40):
/// the key layout sheet the upper HUD's keyboard guide button toggles (UIUpperHudDialog::OnKeyboardGuideClick @0x141356df0, uiupperhuddialog.cpp:513-516, CUIService::ToggleDialog(0x4f0f)). It has no buttons the client answers: OnLoadComplete
/// (@0x140f840e0, :41-46) runs the dialog's own load step and then invokes guideType(GetInputDeviceName()) on the movie entity, so the
/// sheet shows the layout of the device in use (xbox / dualshock / steam / mouse / keyboard).
/// </summary>
public sealed class KeyboardGuideDialogController : UiController
{
    public const int UiId = 0x4f0f;

    public override string Movie => "uikeyboardguidedialog";
    protected override string EntityMethod => "guideType";
    public override string TypeName => "KeyboardGuideDialog";   // GetTypeName (:34-40)

    /// <summary>GetInputDeviceName (<see cref="PadKinds.InputDeviceName"/>), read each time the dialog loads; the host fills in the pad
    /// kind and the mouse mode (MS2InputService::GetPadFamily, CMouseController::HasMode).</summary>
    public Func<string> DeviceName = () => PadKinds.InputDeviceName(PadKinds.None, false);

    /// <summary>The name last sent to the movie's guideType (for tests and the host).</summary>
    public string GuideType { get; private set; }

    public override void OnLoadComplete()
    {
        base.OnLoadComplete();                 // UIDialog::OnLoadComplete
        GuideType = DeviceName();
        Host.Invoke(Host.Entity, "guideType", GuideType);   // m_30->Invoke("guideType", GetInputDeviceName())
    }
}
