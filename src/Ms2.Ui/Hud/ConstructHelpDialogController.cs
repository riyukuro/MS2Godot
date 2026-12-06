namespace Ms2.Ui.Hud;

/// <summary>
/// UIConstructHelpDialog (dialog 0x4e85, movie uiconstructhelpdialog, GetTypeName "ConstructHelpDialog", uiconstructhelpdialog.cpp:56-60):
/// the housing build HUD MyPC::vfunc_135 (@0x1415238d0, mypc.cpp:1364-1397) opens when the pc enters the cube mode (not for craft mode 2)
/// and closes when it leaves it. The ctor (@0x141905eb0) turns the tween on. OnLoadComplete (@0x141906000, :69-78) invokes
/// setMode(!CubeMapInformationService::FUN_1410c35c0()) on the movie entity once the service exists (the plot mode 1 of the
/// field's home gives false). The movie raises nothing of its own: vfunc_28 (@0x141906140, :93-100) answers FUN_1418fc760's
/// OnGameExit and OnGameOption (uichatballoon.cpp:463) after UIDialog's.
/// <para>STILL-OPEN: vfunc_43 (@0x1419061b0, :104-130) calls the movie entity's vfunc_2(6, y, flags), an ASGameEntity method that is not
/// recovered (UICameraModeHelpDialog calls it with (6, -300, 0) too): (6, 0, 0x21) when the world's FUN_141bcb1a0 holds, the pc owns the
/// home (FUN_1418fd280) and the helper set (f430) is empty, else (6, -300, 0); <see cref="HelpPlacement"/> keeps that choice. The message box
/// answer (OnMessage @0x141906380, FUN_14151f200) and the enter and leave sounds (DAT_143ae10a8, DAT_143ae14b8) are not recovered either.</para>
/// </summary>
public sealed class ConstructHelpDialogController : UiController
{
    public const int UiId = 0x4e85;

    public override string Movie => "uiconstructhelpdialog";
    protected override string EntityMethod => "setMode";
    public override string TypeName => "ConstructHelpDialog";   // GetTypeName (:56-60)

    /// <summary>CubeMapInformationService::FUN_1410c35c0 (the field home's plot mode is 1); null when the service is not there
    /// (OnLoadComplete returns before the invoke, :72-73).</summary>
    public Func<bool?> PlotMode = () => null;

    /// <summary>The own pc owns this home and it has no build helper (f430, FUN_1410d5930 collects it under the name kVisitors; vfunc_43, :117-131).</summary>
    public Func<bool> OwnHomeWithoutHelpers = () => false;

    /// <summary>OnGameExit (FUN_1418fc760, uichatballoon.cpp:463): the quit message box 0x288.</summary>
    public event Action GameExit;
    /// <summary>OnGameOption (FUN_1418fc760): the options dialog.</summary>
    public event Action GameOption;

    /// <summary>What setMode last got (for tests and the host); null before the invoke.</summary>
    public bool? Mode { get; private set; }

    /// <summary>The vfunc_2(6, y, flags) pair vfunc_43 picks: (0, 0x21) or (-300, 0).</summary>
    public (int Y, int Flags) HelpPlacement => OwnHomeWithoutHelpers() ? (0, 0x21) : (-300, 0);

    public override void OnLoadComplete()
    {
        base.OnLoadComplete();                 // UIDialog::OnLoadComplete
        if (PlotMode() is not { } plot) return;
        Mode = !plot;
        Host.Invoke(Host.Entity, "setMode", Mode.Value);   // m_30->Invoke("setMode", !FUN_1410c35c0())
    }

    public override bool OnCallback(string name, object[] args)
    {
        if (Is(name, "OnGameExit")) { GameExit?.Invoke(); return true; }
        if (Is(name, "OnGameOption")) { GameOption?.Invoke(); return true; }
        return false;
    }

    static bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
