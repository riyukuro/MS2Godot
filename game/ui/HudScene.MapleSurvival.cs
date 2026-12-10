using System;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Skills;

namespace Ms2Godot.Ui;

/// <summary>
/// Mushking Royale: the session's <see cref="MapleSurvivalManager"/> (CMapleSurvivalManager) and the lobby UIMapleSurvivalDialog
/// (0x4fc0, movie uimaplesurvivaldialog) as <see cref="MapleSurvivalDialogController"/>. The game menu entry 50 "survival"
/// toggles the lobby (the entry has no click action, so CUIService::ToggleDialog of its dialog id). The manager's state and season
/// changes refresh an open lobby (MushkingUI Lobby_OnState / Lobby_OnSeason, the restored client's maplesurvival.cpp).
/// </summary>
public partial class HudScene
{
    MapleSurvivalDialogController mapleSurvivalLobby;   // its C++ side, kept between opens
    MovieDialog mapleSurvivalMovie;                     // from open until the close's unload
    MapleSurvivalManager offlineSurvival;               // without a game server: a manager that sends nothing
    Action unwatchMapleSurvival;

    /// <summary>The manager the windows read: the session's, else an offline one.</summary>
    MapleSurvivalManager Survival => Net.LiveSession.Instance?.MapleSurvival ?? (offlineSurvival ??= HostSurvival(new MapleSurvivalManager()));

    /// <summary>The lobby while open, for checks.</summary>
    public MapleSurvivalDialogController MapleSurvivalLobby => mapleSurvivalLobby != null && !mapleSurvivalLobby.IsClosed && mapleSurvivalMovie != null ? mapleSurvivalLobby : null;

    /// <summary>The manager's host calls: the strings, ShowSystemNotice(text, 2, 1), the system sounds and the pass mode feature.
    /// The HUD model is made after the session is watched, so each is looked up when used.</summary>
    MapleSurvivalManager HostSurvival(MapleSurvivalManager m)
    {
        m.CommonByKey = key => hudModel?.Tables?.Common(key) ?? "";
        m.Common = id => hudModel?.Tables?.Common(id) ?? "";
        m.SystemLine = text => { if (!string.IsNullOrEmpty(text)) ChatLog.ShowSystemNotice?.Invoke(text, 2, true); };
        m.Sound = key => FieldAudio.Instance?.PlayUi(key);
        m.PassMode = () => hudModel?.IsFeatureEnabled(MapleSurvivalManager.PassModeFeature) == true;
        return m;
    }

    void WatchMapleSurvival()
    {
        unwatchMapleSurvival?.Invoke();
        unwatchMapleSurvival = null;
        var m = HostSurvival(Survival);
        Action onState = () => MapleSurvivalLobby?.RefreshState();
        Action onSeason = () => MapleSurvivalLobby?.RefreshSeason();
        m.StateChanged += onState;
        m.LobbySeasonChanged += onSeason;
        WatchSurvivalGame(m);
        unwatchMapleSurvival = () =>
        {
            UnwatchSurvivalGame();
            m.StateChanged -= onState;
            m.LobbySeasonChanged -= onSeason;
            if (mapleSurvivalMovie != null) { mapleSurvivalMovie.Host.Unload(); mapleSurvivalMovie.QueueFree(); mapleSurvivalMovie = null; }
            mapleSurvivalLobby = null;
        };
    }

    void UnwatchMapleSurvival()
    {
        unwatchMapleSurvival?.Invoke();
        unwatchMapleSurvival = null;
        UnwatchSurvivalGame();           // already run by the lobby's unwatch above; named here so the teardown reaches it plainly
    }

    void ToggleMapleSurvival()
    {
        if (MapleSurvivalLobby is { } open) { open.Close(); return; }
        OpenMapleSurvival();
    }

    /// <summary>OpenDialog(0x4fc0): the lobby movie over the manager; its OnLoadComplete shows the state and the season.</summary>
    void OpenMapleSurvival()
    {
        if (MapleSurvivalLobby != null || GuideRefusesOpen(MapleSurvivalDialogController.Name)) return;
        if (mapleSurvivalMovie != null) { mapleSurvivalMovie.Host.Unload(); mapleSurvivalMovie.QueueFree(); mapleSurvivalMovie = null; }
        var survival = Survival;
        if (mapleSurvivalLobby == null || mapleSurvivalLobby.Survival != survival)
        {
            var c = mapleSurvivalLobby = new MapleSurvivalDialogController(survival)
            {
                CommonByKey = key => hudModel?.Tables?.Common(key) ?? "",
                SystemNotice = text => { if (!string.IsNullOrEmpty(text)) ChatLog.ShowSystemNotice?.Invoke(text, 2, true); },
                Table = () => hudModel?.Tables?.MapleSurvival,
                FeatureEnabled = id => hudModel?.IsFeatureEnabled(id) == true,
                SeasonRewardUrl = () => hudModel?.Tables?.MapleSurvivalSeasonRewardUrl ?? "",
                // OpenMapleSurvivalRanking: UIGameRankingDialog::SelectCategory(type, sub), then OpenDialog(0x4f24).
                OpenRanking = (type, sub) => { EnsureGameRanking().SelectCategory(type, sub); OpenGameRanking(null); },
            };
            c.Unloaded += () =>
            {
                if (mapleSurvivalLobby != c) return;
                mapleSurvivalMovie?.Host.Unload();
                mapleSurvivalMovie?.QueueFree();
                mapleSurvivalMovie = null;
            };
        }
        mapleSurvivalMovie = new MovieDialog(assets, mapleSurvivalLobby, hudModel, ScreenMode.PixelSize(GetWindow()));
        uiRoot.AddChild(mapleSurvivalMovie);
    }
}
