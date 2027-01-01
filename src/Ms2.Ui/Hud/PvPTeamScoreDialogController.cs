namespace Ms2.Ui.Hud;

/// <summary>
/// UIPvPTeamScoreDialog (client/ms2/uipvpteamscoredialog.cpp, UI id 0x4ed3, type name "PvPTeamScoreDialog", movie
/// uipvpteamscoredialog): the team PvP's two scores at the top. The trigger's Dialog kind 4 opens it with the trigger timer
/// (triggerservice.cpp:620-629); Pvp 0x6c updates it (Unk_PvpEntryBlock::OnMessage, unit_14101b7f0_pvpteammembertables.cpp:84);
/// Pvp 0x6e closes it. The ctor sets SetFlag(1, 1) and no tween.
/// </summary>
public sealed partial class PvPTeamScoreDialogController : UiController
{
    public PvPTeamScoreDialogController(Ms2.Ui.Skills.PvpTeamTables teams) => Teams = teams;

    public override string Movie => "uipvpteamscoredialog";
    protected override string EntityMethod => "updateScore";
    /// <summary>GetTypeName.</summary>
    public override string TypeName => Name;
    public const string Name = "PvPTeamScoreDialog";
    public const int UiId = 0x4ed3;
    /// <summary>SetFlag(1, 1) in the ctor: CloseAllDialogs and the Esc key pass it by.</summary>
    public override bool NotClosable => true;
    protected override bool TweenEnabled => false;

    public Ms2.Ui.Skills.PvpTeamTables Teams { get; }

    /// <summary>OnShowResult: CUIService::ToggleDialog(0x4ed2), the team result dialog.</summary>
    public Action ToggleResult = () => { };

    /// <summary>The scores the last updateScore had, for checks.</summary>
    public (int Red, int Blue)? LastScores { get; private set; }

    /// <summary>OnLoadComplete: UIDialog's, then the scores (FUN_141346960).</summary>
    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        UpdateScore();
    }

    /// <summary>vfunc_43: UIDialog's, then align (2, 0, -250).</summary>
    public override void Layout(double stageW, double stageH)
    {
        if (Native != null) Native.Layout(this, Place, stageW, stageH);
        else Place(stageW, stageH);
    }

    void Place(double stageW, double stageH)
    {
        base.Layout(stageW, stageH);
        if (Native is { CoversStage: true }) return;     // a phone's page lies on the whole screen
        if (Host?.Entity != null) Host.Align(Host.Entity, 2, 0, -250);
    }

    /// <summary>vfunc_28: OnShowResult toggles the result dialog, OnClose closes.</summary>
    public override bool OnCallback(string name, object[] args)
    {
        if (string.Equals(name, "OnShowResult", StringComparison.OrdinalIgnoreCase)) { ToggleResult(); return true; }
        if (string.Equals(name, "OnClose", StringComparison.OrdinalIgnoreCase)) { Close(); return true; }
        return false;
    }

    /// <summary>FUN_141346960: needs the movie; updateScore(red, blue) from the team tables' scores (GetTeamScores).</summary>
    public void UpdateScore()
    {
        if (Host?.Entity == null) return;
        var (red, blue) = Teams.Scores;
        LastScores = (red, blue);
        if (Native != null) Native.ShowScores(red, blue);
        else Host.Invoke(Host.Entity, "updateScore", red, blue);
    }
}
