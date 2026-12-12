using System;
using System.Collections.Generic;
using Godot;

namespace Ms2Godot.Ui;

/// <summary>
/// MS2_FIRSTUSE=&lt;tsv&gt; with MS2_FIRSTUSE_STEPS=windows (first-use stutter census, <see cref="FirstUseCensus"/>): on the offline
/// field with the HUD, after 300 settle frames, each of <see cref="FirstUseWindows"/> opens for 60 frames and closes for 60
/// (the first open of the run), then the list goes through once more (the repeat open); the run quits after it. Each frame's
/// step label names the window and the round. MS2_FIRSTUSE_STEPS=idle only records the field's own load and 600 frames of play.
/// A window that throws on open is logged and skipped. Without MS2_FIRSTUSE_STEPS the scene runs as it is, and the census
/// records whatever the run does.
/// </summary>
public partial class HudScene
{
    static readonly string FirstUseMode = FirstUseCensus.Enabled ? TestHooks.Env(Hook.FIRSTUSE_STEPS) : null;
    const int FirstUseSettle = 300, FirstUsePer = 120, FirstUseOpen = 60;
    int firstUseFrame;
    List<(string Name, Action Open)> firstUseList;

    List<(string Name, Action Open)> FirstUseWindows() => new()
    {
        ("inventory", ToggleInventory), ("myinfo", ToggleMyInfo), ("skill", ToggleSkillBook), ("quest", ToggleQuestLog),
        ("worldmap", ToggleWorldMap), ("shop", OpenShop), ("options", () => OpenGameOption(0)), ("achieve", ToggleAchieve),
        ("closet", ToggleCloset), ("ability", ToggleCharacterAbility), ("community", ToggleCommunity),
        ("dailymission", ToggleDailyMission), ("fishingbook", ToggleFishingBook), ("cashshop", ToggleCashShop),
        ("blackmarket", ToggleBlackMarket), ("club", ToggleClub), ("changejob", ToggleChangeJob),
        ("gameranking", ToggleGameRanking), ("fame", ToggleFamePointBoard), ("emoticon", ToggleChatEmoticon),
    };

    void FirstUseStep()
    {
        if (FirstUseMode == null) return;
        int f = firstUseFrame++;
        if (f < FirstUseSettle) { FirstUseCensus.Step = "settle"; return; }
        if (FirstUseMode == "idle")
        {
            FirstUseCensus.Step = "idle";
            if (f == FirstUseSettle + 600) GetTree().Quit(0);
            return;
        }
        var list = firstUseList ??= FirstUseWindows();
        int t = f - FirstUseSettle, i = t / FirstUsePer, s = t % FirstUsePer;
        if (i >= list.Count * 2) { FirstUseCensus.Step = "end"; if (s == 10) GetTree().Quit(0); return; }
        var (name, open) = list[i % list.Count];
        string round = i < list.Count ? "first" : "repeat";
        if (s == 0)
        {
            FirstUseCensus.Step = $"open:{name}:{round}";
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            try { open(); } catch (Exception e) { GD.Print($"first use: {name} threw {e.GetType().Name}: {e.Message}"); }
            GD.Print($"first use: {name} {round} open {System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds:F1} ms");
        }
        else if (s == FirstUseOpen)
        {
            FirstUseCensus.Step = $"close:{name}:{round}";
            try { CloseAllDialogs(); skillBook?.Close(); } catch (Exception e) { GD.Print($"first use: closing {name} threw {e.GetType().Name}"); }
        }
        else if (s == FirstUseOpen + 30) FirstUseCensus.Step = $"idle:{name}:{round}";
    }
}
