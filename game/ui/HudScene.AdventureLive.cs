using System;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// The scripted live run's hooks for the adventure level dialogs (0x4f67 and the older 0x4f87), the daily mission tabs and the
/// level-up package (0x4f2f): each goes through the dialog's own callbacks, as the movie raises them.
/// </summary>
public partial class HudScene
{
    bool AdventureLevelUp => adventureLevelMovie != null && adventureLevel?.IsClosed == false;

    /// <summary>The open adventure dialog's kind, the player's adventure level and the levels the guide offers.</summary>
    public string AdventureStateScripted()
    {
        if (!AdventureLevelUp) return "not open";
        var pc = hudModel.Player;
        int active = 0, inactive = 0;
        foreach (uint level in adventureLevel.Table.Levels)
        {
            string st = AdventureLevelController.GuideState(pc, level);
            if (st == "active") active++; else if (st == "inactive") inactive++;
        }
        return $"{adventureLevel.TypeName} ({adventureLevel.Movie}), adventure level {pc.AdventureLevel}, {adventureLevel.Table.Levels.Count} guide levels, {active} claimable, {inactive} claimed, missions {pc.AdventureMissions.Count}";
    }

    /// <summary>The <paramref name="nth"/> claimable level's reward asked through onReceiveItem (the window's button; the client sends
    /// nothing for a level whose reward is a stat point); that level, 0 without one.</summary>
    public uint AdventureClaimScripted(int nth)
    {
        if (!AdventureLevelUp) return 0;
        foreach (uint level in adventureLevel.Table.Levels)
            if (AdventureLevelController.GuideState(hudModel.Player, level) == "active" && nth-- == 0)
            {
                adventureLevel.OnCallback("onReceiveItem", new object[] { level });
                return level;
            }
        return 0;
    }

    public int AdventureClaimedScripted() => hudModel.Player.AdventureClaimed.Count;

    public bool AdventureCloseScripted()
    {
        if (!AdventureLevelUp) return false;
        adventureLevel.Close();
        return true;
    }

    /// <summary>The daily mission window's tab (onChangeIndex, the movie's tab buttons): the group it shows and how many rows it lists.</summary>
    public string DailyTabScripted(int tab)
    {
        if (!DailyMissionOpen) return "not open";
        dailyMission.OnCallback("onChangeIndex", new object[] { tab });
        var live = QuestLogSource();
        int rows = 0;
        if (live?.State != null) foreach (var _ in DailyMissionController.RecommendedRows(questTable, live.State, dailyMission.Group)) rows++;
        return $"tab {tab}: group {dailyMission.Group}, {rows} quest rows";
    }

    /// <summary>The window point on the daily mission tab bar's <paramref name="i"/>th of six equal buttons (the bar's centre, spread
    /// over its 99 px pitch at the 1280x720 window), null while the window is shut.</summary>
    public Vector2? DailyTabPointScripted(int i)
    {
        if (!DailyMissionOpen || dailyMissionMovie.Host.Child("m_groupTab") is not Ms2.Avm2.Flash.AsDisplayObject bar) return null;
        return WindowPoint(dailyMissionMovie, bar) is { } c ? new Vector2(c.X + (i - 2.5f) * 99f, c.Y) : null;
    }

    public string DailyGroupScripted()
    {
        if (!DailyMissionOpen) return "not open";
        var live = QuestLogSource();
        int rows = 0;
        if (live?.State != null) foreach (var _ in DailyMissionController.RecommendedRows(questTable, live.State, dailyMission.Group)) rows++;
        return $"group {dailyMission.Group}, {rows} quest rows";
    }

    /// <summary>The level-up package window's state: the package, its quest ids and the menu entry's count.</summary>
    public string LevelUpPackageStateScripted()
    {
        var live = Ms2Godot.Net.LiveSession.Instance;
        if (live == null) return "no live session";
        var r = live.LevelUpPackage;
        return $"package {r.Package}, quests [{string.Join(",", r.Ids)}], open {LevelUpPackageOpen}, complete {LevelUpPackageNotifyCount()}, menu entry open {LevelUpPackageController.HasOpenPackageQuest(r, QuestLogSource()?.State)}";
    }

    /// <summary>The open window's reward button for a package quest (onReceiveItem): the quest asked, 0 when the window is shut.</summary>
    public int LevelUpPackageClaimScripted()
    {
        if (!LevelUpPackageOpen || Ms2Godot.Net.LiveSession.Instance is not { } live) return 0;
        foreach (uint qid in live.LevelUpPackage.Ids)
            if (QuestLogSource()?.State?.Get((int)qid) is { State: 1 or 2 })
            {
                levelUpPackage.OnCallback("onReceiveItem", new object[] { qid });
                return (int)qid;
            }
        return 0;
    }

    public bool LevelUpPackageMenuScripted() { LevelUpPackageMenu(); return LevelUpPackageOpen; }
}
