using System;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Skills;

namespace Ms2Godot.Ui;

/// <summary>
/// The Mushking Royale game windows on the manager's events (the restored client's MushkingUI, survivalkilllogdialog.cpp and
/// survivalgameresultdialog.cpp): the game start (Survival 0x13) opens the kill log HUD UISurvivalKillLogDialog (0x4fc5), the kill
/// feed (0x19) and the counts (0x1a, 0x1b) update it, the game finish (0x14) and a field change close it, and the result (0x11)
/// opens UISurvivalGameResultDialog (0x4fc4). Both controllers are kept for the session (the client registers one object of each),
/// so a kill that comes before the HUD's movie waits in it.
/// </summary>
public partial class HudScene
{
    SurvivalKillLogDialogController survivalKillLog;
    MovieDialog survivalKillLogMovie;
    SurvivalGameResultDialogController survivalResult;
    MovieDialog survivalResultMovie;
    Action unwatchSurvivalGame;

    /// <summary>The kill log while open, for checks.</summary>
    public SurvivalKillLogDialogController SurvivalKillLog => survivalKillLog is { IsClosed: false } && survivalKillLogMovie != null ? survivalKillLog : null;
    /// <summary>The result window while open, for checks.</summary>
    public SurvivalGameResultDialogController SurvivalResult => survivalResult is { IsClosed: false } && survivalResultMovie != null ? survivalResult : null;

    void WatchSurvivalGame(MapleSurvivalManager m)
    {
        UnwatchSurvivalGame();
        Action onResult = OnSurvivalResult;
        Action onStart = OnSurvivalGameStart;
        Action<bool> onFinish = OnSurvivalGameFinish;
        Action<SurvivalKill> onKill = k => EnsureSurvivalKillLog(m).AddKill(k.Killer, k.Victim);
        Action onAlive = () => SurvivalKillLog?.RefreshStatus();
        Action<bool> onCounts = _ => SurvivalKillLog?.RefreshStatus();
        m.ResultReceived += onResult;
        m.GameStarted += onStart;
        m.GameFinished += onFinish;
        m.Killed += onKill;
        m.SurvivorsChanged += onAlive;
        m.KillCountsChanged += onCounts;
        unwatchSurvivalGame = () =>
        {
            m.ResultReceived -= onResult;
            m.GameStarted -= onStart;
            m.GameFinished -= onFinish;
            m.Killed -= onKill;
            m.SurvivorsChanged -= onAlive;
            m.KillCountsChanged -= onCounts;
            DropSurvivalMovie(ref survivalKillLogMovie);
            DropSurvivalMovie(ref survivalResultMovie);
            survivalKillLog = null;
            survivalResult = null;
        };
    }

    void UnwatchSurvivalGame()
    {
        unwatchSurvivalGame?.Invoke();
        unwatchSurvivalGame = null;
    }

    static void DropSurvivalMovie(ref MovieDialog m)
    {
        if (m == null) return;
        m.Host.Unload();
        m.QueueFree();
        m = null;
    }

    int? SurvivalFieldId => Net.LiveSession.Instance?.FieldId;

    /// <summary>The kill log's C++ side over the manager, made once (RegisterGameDialogs).</summary>
    SurvivalKillLogDialogController EnsureSurvivalKillLog(MapleSurvivalManager m)
    {
        if (survivalKillLog != null && survivalKillLog.Survival == m) return survivalKillLog;
        DropSurvivalMovie(ref survivalKillLogMovie);
        var c = survivalKillLog = new SurvivalKillLogDialogController(m)
        {
            ChatLine = (text, kind) => { if (!string.IsNullOrEmpty(text)) ChatLog.AddSystemLine(text, kind); },
            Sound = key => FieldAudio.Instance?.PlayUi(key),
            Common = id => hudModel?.Tables?.Common(id) ?? "",
            MyName = () => hudModel?.HasLocalPlayer == true ? hudModel.Player.Name : null,
            CharacterIdByName = SurvivalCharacterIdByName,
        };
        c.Unloaded += () => { if (survivalKillLog == c) DropSurvivalMovie(ref survivalKillLogMovie); };
        return c;
    }

    /// <summary>WorldService::FindProxyObjectByName(name)->GetCharacterId(): a player of the field by name, 0 when none.</summary>
    static long SurvivalCharacterIdByName(string name)
    {
        if (string.IsNullOrEmpty(name) || Net.LiveSession.Instance is not { } live) return 0;
        foreach (var u in live.FieldUsers())
            if (u.Name == name) return u.CharacterId;
        return 0;
    }

    /// <summary>OpenDialog(0x4fc5) when it is not open.</summary>
    void OpenSurvivalKillLog(SurvivalKillLogDialogController c)
    {
        if (!c.IsClosed && survivalKillLogMovie != null) return;
        DropSurvivalMovie(ref survivalKillLogMovie);
        survivalKillLogMovie = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        uiRoot.AddChild(survivalKillLogMovie);
    }

    /// <summary>KillLog_OnGameStart (mode 0x13, survivalkilllogdialog.cpp:280-296): the HUD opens on the current field, the killer is
    /// cleared, the play info shown and the counts refreshed.</summary>
    void OnSurvivalGameStart()
    {
        var c = EnsureSurvivalKillLog(Survival);
        c.FieldId = SurvivalFieldId ?? 0;
        OpenSurvivalKillLog(c);
        c.OnGameStart();
    }

    /// <summary>Observer_OnGameFinish (mode 0x14, survivalobserverdialog.cpp:204-214): CloseGameHud.</summary>
    void OnSurvivalGameFinish(bool localIn)
    {
        CloseSurvivalGameHud();
    }

    /// <summary>UISurvivalKillLogDialog::CloseGameHud (survivalkilllogdialog.cpp:68-78): the game is off and the kill log closes.
    /// STILL-OPEN: the storm bar (UIStormBar) is not ported.</summary>
    void CloseSurvivalGameHud()
    {
        if (survivalKillLog == null) return;
        survivalKillLog.EndGame();
        if (SurvivalKillLog is { } open) open.Close();
    }

    /// <summary>UISurvivalKillLogDialog::vfunc_72 each frame (survivalkilllogdialog.cpp:153-172): a field other than the one the HUD
    /// opened on closes the game HUD.</summary>
    void SurvivalGameTick()
    {
        if (survivalKillLog == null) return;
        if (SurvivalKillLog != null && (SurvivalFieldId is not int fid || fid != survivalKillLog.FieldId)) CloseSurvivalGameHud();
    }

    /// <summary>Result_Show / UISurvivalGameResultDialog::OnShow (mode 0x11, survivalgameresultdialog.cpp:336-359): an open revival
    /// window closes, the window opens if it is not open, keeps the field and fills.</summary>
    void OnSurvivalResult()
    {
        if (RevivalOpen) revival.Close();
        var c = EnsureSurvivalResult(Survival);
        if (c.IsClosed || survivalResultMovie == null)
        {
            DropSurvivalMovie(ref survivalResultMovie);
            survivalResultMovie = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
            uiRoot.AddChild(survivalResultMovie);
        }
        c.Show();
    }

    SurvivalGameResultDialogController EnsureSurvivalResult(MapleSurvivalManager m)
    {
        if (survivalResult != null && survivalResult.Survival == m) return survivalResult;
        DropSurvivalMovie(ref survivalResultMovie);
        var c = survivalResult = new SurvivalGameResultDialogController(m)
        {
            CommonByKey = key => hudModel?.Tables?.Common(key) ?? "",
            Notice = text => { if (!string.IsNullOrEmpty(text)) ChatLog.ShowSystemNotice?.Invoke(text, 1, true); },
            Table = () => hudModel?.Tables?.MapleSurvival,
            FeatureEnabled = id => hudModel?.IsFeatureEnabled(id) == true,
            HasLocalPlayer = () => hudModel?.HasLocalPlayer == true,
            FieldId = () => SurvivalFieldId ?? 0,
            KillerId = () => survivalKillLog?.KillerId ?? 0,
            HidePlayInfo = () => survivalKillLog?.SetVisiblePlayInfo(false),
            // OnWatch (survivalgameresultdialog.cpp:191-194): SpectateMushtopia u8 0 + the killer kept by the kill log.
            Watch = id => Net.LiveSession.Instance?.SendMinigame(new SpectateMushtopiaWatch(id)),
            // vfunc_67 (survivalgameresultdialog.cpp:202-215): RequestMoveField u8 1.
            Leave = () => Net.LiveSession.Instance?.SendTalk(new RequestMoveFieldLeave()),
        };
        c.Unloaded += () => { if (survivalResult == c) DropSurvivalMovie(ref survivalResultMovie); };
        return c;
    }
}
