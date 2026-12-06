using System;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// The rankings window 0x4f24 (UIGameRankingDialog): the game menu entry and its key (CUIService::ToggleDialog(0x4f24)), and the
/// ranking buttons of the rank duel and guild windows, which pick the category on the dialog object (SelectCategory(type, 0))
/// before OpenDialog. The client keeps the dialog object after its close, so the controller is made once and its movie loaded per
/// open.
/// </summary>
public partial class HudScene
{
    GameRankingDialogController gameRanking;
    MovieDialog gameRankingMovie;

    /// <summary>The rankings window while it is open, for checks.</summary>
    public GameRankingDialogController GameRankingDialog => gameRanking is { IsClosed: false } && gameRankingMovie != null ? gameRanking : null;

    GameRankingDialogController EnsureGameRanking()
    {
        if (gameRanking != null) return gameRanking;
        var c = new GameRankingDialogController
        {
            Tables = hudModel.Tables,
            FeatureEnabled = hudModel.IsFeatureEnabled,
            Notice = SystemNoticeText,
            Now = GuildServerTime,
            DateText = unix => Ms2.Ui.MailTexts.DateString(unix, ClientLanguageIndex()),   // FUN_14083bdc0 with GetLanguage()
            MemberPopup = (x, y, account, character, name) =>
                EnsurePopupMenu().OpenForRankingMember(x, y, account, character, name, hudModel.HasLocalPlayer ? hudModel.Player : null),
        };
        // STILL-OPEN: ArcadeOpen (CGameEventValueArcadeOpen::Get, uigamerankingdialog.cpp:705) stays at its default false until the
        // GameEvent decoder reads the ArcadeOpen event, so the isEventArcade rows get no tab; UgcRecommender (web data) is not wired.
        // STILL-OPEN: the home visit (FUN_1418fde20 kind 0x11) is not in this HUD; when it is ported it keeps the client's gate,
        // onMoveHome acts only when FUN_1418fd330(character id) != 0 (uigamerankingdialog.cpp:340).
        c.HomeVisitRequested += (account, character, name) => GD.Print($"ranking: home visit of {name} ({character}) is not in this HUD");
        c.Unloaded += () => { gameRankingMovie?.Host.Unload(); gameRankingMovie?.QueueFree(); gameRankingMovie = null; };
        return gameRanking = c;
    }

    /// <summary>CUIService::ToggleDialog(0x4f24).</summary>
    void ToggleGameRanking()
    {
        if (GameRankingDialog != null) { gameRanking.Close(); return; }
        OpenGameRanking(null);
    }

    /// <summary>SelectCategory(type, 0) on the dialog object when a type is given (FUN_140e2dfc0), then OpenDialog(0x4f24): the
    /// can-open test (vfunc_73) and the movie. An open window keeps its category (the client's OpenDialog of an open dialog
    /// does not load it again).</summary>
    void OpenGameRanking(int? type)
    {
        var c = EnsureGameRanking();
        if (type is { } t) c.SelectCategory(t, 0);
        if (GameRankingDialog != null) return;
        if (!c.CanOpen() || GuideRefusesOpen(c.TypeName)) return;
        if (gameRankingMovie != null) { gameRankingMovie.Host.Unload(); gameRankingMovie.QueueFree(); gameRankingMovie = null; }
        gameRankingMovie = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        uiRoot.AddChild(gameRankingMovie);
    }
}
