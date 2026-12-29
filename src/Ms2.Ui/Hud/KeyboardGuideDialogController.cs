using Ms2.Avm2;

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

    /// <summary>What the drawn window shows (<see cref="KeyboardGuideWindow"/>); null while the movie is shown.</summary>
    public KeyboardGuideModel Native { get; set; }
    KeyTable followed;

    /// <summary>The original counts only the bar of the sheet.</summary>
    protected override float? CountedHeight => Native != null ? 40 : null;
    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();

    protected override bool AlignEntity(double stageW, double stageH)
    {
        if (Native == null) return base.AlignEntity(stageW, stageH);
        var (w, h) = Native.CentredSize;
        Host.Set(Host.Entity, "x", (stageW - w) / 2);
        Host.Set(Host.Entity, "y", Math.Max(0, (stageH - h) / 2));
        return true;
    }

    public override void OnLoadComplete()
    {
        base.OnLoadComplete();                 // UIDialog::OnLoadComplete
        GuideType = DeviceName();
        if (Native == null)
        {
            Host.Invoke(Host.Entity, "guideType", GuideType);   // m_30->Invoke("guideType", GetInputDeviceName())
            return;
        }
        Unfollow();
        followed = Model.Keys;
        if (followed != null) followed.ActionKeyMapsRebuilt += ShowKeys;
        ShowKeys();
    }

    /// <summary>Ours: the drawn sheet follows the player's own keys, also while it is open.</summary>
    void ShowKeys() => Native?.Show(GuideType, Model.Keys);

    void Unfollow()
    {
        if (followed != null) followed.ActionKeyMapsRebuilt -= ShowKeys;
        followed = null;
    }

    protected internal override void OnUnload()
    {
        Unfollow();
        base.OnUnload();
    }
}
