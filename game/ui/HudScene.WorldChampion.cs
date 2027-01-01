using System;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// The world champion reward dialog 0x4f68 (UIWorldChampionRewardDialog) and the UGC OX prize money dialog 0x4f46
/// (UIPrizeMoneyDialog). The client keeps both dialog objects after their close (the world champion one reads its packet while
/// closed), so each controller is made once and its movie loaded per open. The game menu's world_champion entry and the world
/// map's boss button call SendWorldChampionMode8; HomeAction kind 10's stage packets open the prize dialog
/// (FUN_140e00b40, unit_140dfef30_ugcoxevent.cpp:533: OpenDialog(0x4f46) when it is not open, then SetPrizeMoney).
/// </summary>
public partial class HudScene
{
    WorldChampionRewardDialogController worldChampion;
    MovieDialog worldChampionMovie;
    PrizeMoneyDialogController prizeMoney;
    MovieDialog prizeMoneyMovie;
    Action unwatchWorldChampion;

    /// <summary>The world champion reward dialog while it is open, for checks.</summary>
    public WorldChampionRewardDialogController WorldChampionDialog =>
        worldChampion is { IsClosed: false } && worldChampionMovie != null ? worldChampion : null;
    /// <summary>The prize money dialog while it is open, for checks.</summary>
    public PrizeMoneyDialogController PrizeMoneyDialog => prizeMoney is { IsClosed: false } && prizeMoneyMovie != null ? prizeMoney : null;

    void WatchWorldChampion()
    {
        UnwatchWorldChampion();
        if (Net.LiveSession.Instance is not { } live) return;
        Action<WorldChampionMessage> onWc = m => EnsureWorldChampion().OnPacket(m);
        Action<UgcOxStage> onStage = OnUgcOxStage;
        live.WorldChampionReceived += onWc;
        live.UgcOxStageReceived += onStage;
        unwatchWorldChampion = () =>
        {
            live.WorldChampionReceived -= onWc;
            live.UgcOxStageReceived -= onStage;
            FreeMovie(ref worldChampionMovie);
            FreeMovie(ref prizeMoneyMovie);
            worldChampion = null;
            prizeMoney = null;
        };
    }

    void UnwatchWorldChampion()
    {
        unwatchWorldChampion?.Invoke();
        unwatchWorldChampion = null;
    }

    static void FreeMovie(ref MovieDialog m)
    {
        if (m != null) { m.Host.Unload(); m.QueueFree(); }
        m = null;
    }

    WorldChampionRewardDialogController EnsureWorldChampion()
    {
        if (worldChampion != null) return worldChampion;
        var c = new WorldChampionRewardDialogController
        {
            Model = hudModel,
            Send = p =>
            {
                if (Net.LiveSession.Instance is { } live && p is WorldChampionRequest r) live.SendWorldChampion(r);
                else GD.Print($"world champion: offline, not sent: {p}");
            },
            LocalLevel = () => hudModel.HasLocalPlayer ? (ushort)hudModel.Player.Level : null,
            CurrentField = () => hudModel.Field.MapId,
            MapName = id => hudModel.Tables?.MapName(id) ?? "",
            SystemNotice = SystemNoticeText,
            OkBox = text => MessageBoxQueue.ShowWithCallback(text, 0, (_, _) => true),
        };
        c.Open = OpenWorldChampion;
        c.Unloaded += () => { if (!formChanges) FreeMovie(ref worldChampionMovie); };
        return worldChampion = c;
    }

    /// <summary>OpenDialog: the window for the dialog object unless the guide refuses it.</summary>
    void OpenWorldChampion()
    {
        if (GuideRefusesOpen(worldChampion.TypeName)) return;
        FreeMovie(ref worldChampionMovie);
        worldChampionMovie = NewWorldChampionView();
        uiRoot.AddChild(worldChampionMovie);
    }

    /// <summary>OpenDialog: the movie loaded for the dialog object unless the guide refuses it.</summary>
    void OpenMovie(UiController c, ref MovieDialog movie)
    {
        if (GuideRefusesOpen(c.TypeName)) return;
        FreeMovie(ref movie);
        movie = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        uiRoot.AddChild(movie);
    }

    /// <summary>UIGameMenuDialog::SendWorldChampionMode8 (FindDialog(0x4f68), then its SendWorldChampionMode8) and the world
    /// map's boss button.</summary>
    void WorldChampionMode8() => EnsureWorldChampion().SendMode8();

    /// <summary>HomeAction kind 10's stage: the prize dialog opened when it is not, then its amounts.</summary>
    void OnUgcOxStage(UgcOxStage s)
    {
        if (prizeMoney == null)
        {
            var c = new PrizeMoneyDialogController();
            c.Unloaded += () => { if (!formChanges) FreeMovie(ref prizeMoneyMovie); };
            prizeMoney = c;
        }
        OpenPrizeMoney();
        prizeMoney.SetPrizeMoney(s.Prize1, s.Prize2);
        if (Net.LiveSession.LiveCheck) GD.Print($"live: prize money {s.Prize1} {s.Prize2} open {PrizeMoneyDialog != null}");
        if (Net.LiveSession.Instance is { } live) OnUgcOxStageViews(live, s);
    }
}
