using Ms2.Ui.Extended;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>Where the HUD asks for what only an extended server has. Each hook does nothing for a feature that is off.</summary>
public partial class HudScene
{
    static readonly ExtendedSession offlineExtended = new();
    /// <summary>What the server has sent; without a session an empty one, which the offline shots fill.</summary>
    static ExtendedSession ExtendedState => Net.LiveSession.Instance?.Extended ?? offlineExtended;

    /// <summary>A click on a game menu entry of that server; false for another entry.</summary>
    bool ExtendedMenuAction(GameMenuDef def)
    {
        if (ServerMenuAction(def)) return true;
        if (def.Action != ExtendedMenu.ToggleFieldRewards) return false;
        ToggleFieldRewards();
        return true;
    }

    /// <summary>The windows' looks, of which the pictures are made ahead: only what the data has.</summary>
    System.Collections.Generic.IEnumerable<ProgressLook> ExtendedLooks()
    {
        if (FieldRewardsThere) yield return FieldRewardsLook();
        if (Native.WantedBoardCanvas.In(assets)) yield return WantedBoardLook();
        if (ExtendedHost.DataCountsFights) yield return DamageCountLook();
        yield return ServerWindowLook();
    }

    /// <summary>The HUD is there: what the server opens by itself has its window.</summary>
    void EnterExtended()
    {
        EnterGameAsks();
        EnterWantedBoard();
        EnterSnapshotMeter();
        EnterServerWindows();
    }

    void TickExtended()
    {
        TickGameAsks();
        TickFieldRewards();
        TickWantedBoard();
        TickSnapshotMeter();
        TickRestartNotice();
        TickRatesNotice();
        TickServerWindows();
    }

    /// <summary>The HUD goes: the session no longer calls the windows.</summary>
    void LeaveExtended()
    {
        fieldRewards?.Unwatch();
        LeaveWantedBoard();
        CloseDamageCountMovie();
        LeaveServerWindows();
        LeaveGameAsks();
        LeaveRestart();
        LeaveRates();
    }

    /// <summary>The settings files were taken over from another installation.</summary>
    static void ExtendedAfterImport() => ExtendedHost.ReloadChoices();

    void ExtendedShot(string name)
    {
        if (name == "fieldrewards") FieldRewardsShot();
        if (name == "wantedboard") WantedBoardShot();
        if (name == "damagecount") DamageCountShot();
        if (name == "serverwindow") ServerWindowShot();
        if (name == "servernotice") ServerNoticeShot();
        if (name == "restartnotice") RestartNoticeShot();
        if (name.StartsWith("rates", System.StringComparison.Ordinal)) RatesShot(name);
    }
}
