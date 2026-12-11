using System;
using Ms2.Net.Packets;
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
    Action unwatchMapleSurvivalParty;
    MapleSurvivalPassDialogController mapleSurvivalPass;   // the pass window's C++ side (0x4fc1), kept between opens
    MovieDialog mapleSurvivalPassMovie;

    /// <summary>The manager the windows read: the session's, else an offline one.</summary>
    MapleSurvivalManager Survival => Net.LiveSession.Instance?.MapleSurvival ?? (offlineSurvival ??= HostSurvival(new MapleSurvivalManager()));

    /// <summary>The lobby while open, for checks.</summary>
    public MapleSurvivalDialogController MapleSurvivalLobby => mapleSurvivalLobby != null && !mapleSurvivalLobby.IsClosed && mapleSurvivalMovie != null ? mapleSurvivalLobby : null;

    /// <summary>The pass window while open, for checks.</summary>
    public MapleSurvivalPassDialogController MapleSurvivalPass => mapleSurvivalPass != null && !mapleSurvivalPass.IsClosed && mapleSurvivalPassMovie != null ? mapleSurvivalPass : null;

    /// <summary>The manager's host calls: the strings, ShowSystemNotice(text, 2, 1), the system sounds and the pass mode feature.
    /// The HUD model is made after the session is watched, so each is looked up when used.</summary>
    MapleSurvivalManager HostSurvival(MapleSurvivalManager m)
    {
        m.CommonByKey = key => hudModel?.Tables?.Common(key) ?? "";
        m.Common = id => hudModel?.Tables?.Common(id) ?? "";
        m.SystemLine = text => { if (!string.IsNullOrEmpty(text)) ChatLog.ShowSystemNotice?.Invoke(text, 2, true); };
        m.SystemNotice = (text, kind) => { if (!string.IsNullOrEmpty(text)) ChatLog.ShowSystemNotice?.Invoke(text, kind, true); };
        m.Sound = key => FieldAudio.Instance?.PlayUi(key);
        m.PassMode = () => hudModel?.IsFeatureEnabled(MapleSurvivalManager.PassModeFeature) == true;
        // the squad register reads the party (CPartyManager) at the click: in a party, the chief, the member count, the squad flag
        m.Party = () => partyBook is not { } book ? default
            : new MapleSurvivalManager.SquadParty(book.IsInParty, book.IsLeader(Net.LiveSession.Instance?.CharacterId ?? 0), book.Members.Count, book.SurvivalSquadRegistered);
        return m;
    }

    /// <summary>The pass window's refresh on the party book's messages; once per scene, after <see cref="WatchParty"/> (which is what
    /// sets <c>partyBook</c>: the book is not known when <see cref="WatchMapleSurvival"/> runs from BuildHud).</summary>
    void WatchMapleSurvivalParty()
    {
        if (partyBook == null || unwatchMapleSurvivalParty != null) return;
        unwatchMapleSurvivalParty = MapleSurvivalPassDialogController.FollowParty(partyBook, () => MapleSurvivalPass);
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
        Action passState = () => MapleSurvivalPass?.RefreshState();
        Action passSeason = () => MapleSurvivalPass?.RefreshSeason();
        Action passRecord = () => MapleSurvivalPass?.RefreshRecord();
        Action passSkins = () => MapleSurvivalPass?.RefreshSkins();
        m.StateChanged += passState;
        m.PassSeasonChanged += passSeason;
        m.RecordChanged += passRecord;
        m.SkinsChanged += passSkins;
        WatchSurvivalGame(m);
        unwatchMapleSurvival = () =>
        {
            UnwatchSurvivalGame();
            m.StateChanged -= onState;
            m.LobbySeasonChanged -= onSeason;
            m.StateChanged -= passState;
            m.PassSeasonChanged -= passSeason;
            m.RecordChanged -= passRecord;
            m.SkinsChanged -= passSkins;
            if (mapleSurvivalPassMovie != null) { mapleSurvivalPassMovie.Host.Unload(); mapleSurvivalPassMovie.QueueFree(); mapleSurvivalPassMovie = null; }
            mapleSurvivalPass = null;
            if (mapleSurvivalMovie != null) { mapleSurvivalMovie.Host.Unload(); mapleSurvivalMovie.QueueFree(); mapleSurvivalMovie = null; }
            mapleSurvivalLobby = null;
        };
    }

    void UnwatchMapleSurvival()
    {
        unwatchMapleSurvivalParty?.Invoke();
        unwatchMapleSurvivalParty = null;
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

    void ToggleMapleSurvivalPass()
    {
        if (MapleSurvivalPass is { } open) { open.Close(); return; }
        OpenMapleSurvivalPass();
    }

    /// <summary>OpenDialog(0x4fc1): the pass window over the same manager (game menu entry 50 with the pass mode feature 160).</summary>
    void OpenMapleSurvivalPass()
    {
        if (MapleSurvivalPass != null || GuideRefusesOpen(MapleSurvivalPassDialogController.Name)) return;
        if (mapleSurvivalPassMovie != null) { mapleSurvivalPassMovie.Host.Unload(); mapleSurvivalPassMovie.QueueFree(); mapleSurvivalPassMovie = null; }
        var survival = Survival;
        if (mapleSurvivalPass == null || mapleSurvivalPass.Survival != survival)
        {
            var c = mapleSurvivalPass = new MapleSurvivalPassDialogController(survival)
            {
                CommonByKey = key => hudModel?.Tables?.Common(key) ?? "",
                SystemNotice = (text, kind) => { if (!string.IsNullOrEmpty(text)) ChatLog.ShowSystemNotice?.Invoke(text, kind, true); },
                Table = () => hudModel?.Tables?.MapleSurvival,
                FeatureEnabled = id => hudModel?.IsFeatureEnabled(id) == true,
                SeasonRewardUrl = () => hudModel?.Tables?.MapleSurvivalSeasonRewardUrl ?? "",
                OpenRanking = (type, sub) => { EnsureGameRanking().SelectCategory(type, sub); OpenGameRanking(null); },
                // UIMapleSurvivalSkinDialog and the pass bundle window are not ported (STILL-OPEN): the click is answered with a line, once
                OpenSkinWindow = slot => NotApplied.Print($"UIMapleSurvivalSkinDialog (slot {slot}) is not ported (STILL-OPEN)"),
            };
            c.Unloaded += () =>
            {
                if (mapleSurvivalPass != c) return;
                mapleSurvivalPassMovie?.Host.Unload();
                mapleSurvivalPassMovie?.QueueFree();
                mapleSurvivalPassMovie = null;
            };
        }
        mapleSurvivalPassMovie = new MovieDialog(assets, mapleSurvivalPass, hudModel, ScreenMode.PixelSize(GetWindow()));
        uiRoot.AddChild(mapleSurvivalPassMovie);
    }
}
