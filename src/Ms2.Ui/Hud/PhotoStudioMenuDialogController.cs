namespace Ms2.Ui.Hud;

/// <summary>
/// UIPhotoStudioMenuDialog (UI id 0x4f8f, uiphotostudiomenudialog.cpp @0x140e75ea0-0x140e76340):
/// opened by FieldProperty 11 (FieldPropertyPhotoStudioCli::vfunc_4 @0x140b27d00, fieldpropertycli.cpp:248) and
/// closed by its vfunc_5 (@0x140b27d30, :250). Uses movie <c>uihomemenudialog</c> (<c>GetTypeName() == "HomeMenuDialog"</c>)
/// in its <c>"other"</c> state, with OnScreenshot (TakeScreenshotJpg) and OnFreeCamera (CameraMgr pending mode 6 / 2 +
/// UICameraModeHelpDialog 0x4f3e).
/// </summary>
public sealed class PhotoStudioMenuDialogController : UiController
{
    public const int UiId = 0x4f8f;
    public const int CameraHelpDialogId = 0x4f3e;

    public override string Movie => "uihomemenudialog";
    protected override string EntityMethod => "setState";
    public override string TypeName => "HomeMenuDialog";   // UIPhotoStudioMenuDialog::GetTypeName @0x140e75f80
    public override bool KeysWhileTextFocused => true;     // FUN_1422dc3b0(1) in ctor (uiphotostudiomenudialog.cpp:43)
    protected override bool TweenEnabled => false;
    public override bool AlwaysOn => true;                 // SetFlag(0, 1) in ctor (uiphotostudiomenudialog.cpp:44)

    /// <summary>m_bFreeCamera (ctor sets 0, vfunc_67 resets it).</summary>
    public bool FreeCamera { get; private set; }

    /// <summary>CameraMgr::GetModeType() == 1 (FUN_140e761b0, uiphotostudiomenudialog.cpp:107-111) or free camera active.</summary>
    public Func<bool> IsFreeCameraMode = () => false;
    /// <summary>UIPhotoStudioMenuDialog::SetFreeCamera (@0x140e76270): on sets mode 6 + opens 0x4f3e; off sets mode 2 + closes 0x4f3e.</summary>
    public Action<bool> FreeCameraChanged = _ => { };
    /// <summary>UIPhotoStudioMenuDialog::OnScreenshot (@0x140e76130): TakeScreenshotJpg(0, 1).</summary>
    public Action ScreenshotRequested = () => { };
    /// <summary>Test seam for m_30->Invoke(name, args).</summary>
    public Action<string, object[]> CallMovie;
    /// <summary>Test seam for GetChild("m_freeCamera").</summary>
    public Func<string, object> ChildButton;
    /// <summary>Test seam for setting button properties.</summary>
    public Action<object, string, object> SetMember;

    /// <summary>OnLoadComplete (@0x140e76000, uiphotostudiomenudialog.cpp:62-69): setState("other") and sync m_freeCamera.</summary>
    public override void OnLoadComplete()
    {
        if (Host != null) base.OnLoadComplete();
        Call("setState", "other");
        RefreshFreeCameraButton();
    }

    /// <summary>FUN_140e761b0 (@0x140e761b0, uiphotostudiomenudialog.cpp:107-111).</summary>
    public void RefreshFreeCameraButton()
    {
        var btn = ChildButton != null ? ChildButton("m_freeCamera") : Host?.Child("m_freeCamera");
        if (btn == null) return;
        bool selected = IsFreeCameraMode();
        FreeCamera = selected;
        if (SetMember != null) SetMember(btn, "selected", selected);
        else Host?.Set(btn, "selected", selected);
    }

    /// <summary>vfunc_28 (@0x140e76090, uiphotostudiomenudialog.cpp:72-92): OnScreenshot and OnFreeCamera.</summary>
    public override bool OnCallback(string name, object[] args)
    {
        if (string.Equals(name, "OnScreenshot", StringComparison.OrdinalIgnoreCase))
        {
            OnScreenshot();
            return true;
        }
        if (string.Equals(name, "OnFreeCamera", StringComparison.OrdinalIgnoreCase))
        {
            SetFreeCamera(!FreeCamera);
            return true;
        }
        return base.OnCallback(name, args);
    }

    /// <summary>OnScreenshot (@0x140e76130, uiphotostudiomenudialog.cpp:95-98).</summary>
    public void OnScreenshot() => ScreenshotRequested?.Invoke();

    /// <summary>SetFreeCamera (@0x140e76270, uiphotostudiomenudialog.cpp:114-127).</summary>
    public void SetFreeCamera(bool on)
    {
        FreeCamera = on;
        FreeCameraChanged?.Invoke(on);
    }

    /// <summary>vfunc_67 (@0x140e75fd0, uiphotostudiomenudialog.cpp:55-60): resets m_bFreeCamera = 0 and closes.</summary>
    public override void Close()
    {
        FreeCamera = false;
        if (Host != null) base.Close();
    }

    void Call(string name, params object[] args)
    {
        if (CallMovie != null) CallMovie(name, args);
        else Host?.Invoke(Host.Entity, name, args);
    }
}
