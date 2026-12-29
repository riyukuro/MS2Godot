using System;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>The windows of the fights between players, as the engine draws them.</summary>
public partial class HudScene
{
    ProgressLook arenaLook;

    ProgressLook ArenaLook() => arenaLook ??= new(ArenaCanvas.Movie, ArenaCanvas.Ask)
    {
        Shown = () => ArenaDialog != null ? arenaMovie : null, IsNative = () => arenaDialog?.Native != null,
        Again = () => arenaMovie = OtherForm(arenaMovie, NewArenaView),
    };

    IndividualPvPDialogController HostArena(IndividualPvPDialogController c)
    {
        arenaDialog = c;
        arenaMovie = NewArenaView();
        DropWhenClosed(c, () => arenaDialog, () => arenaMovie, () => arenaMovie = null);
        uiRoot.AddChild(arenaMovie);
        return c;
    }

    MovieDialog NewArenaView()
    {
        var c = arenaDialog;
        var view = new ArenaView();
        return NewViewOf(ArenaLook(), c, view, v => c.Native = v, () => c.Native, PhoneArenaWindow.LayoutWidth,
            released =>
            {
                var h = new ArenaWindowHost(c, view, released);
                return (h, (art, image, missing) => new ArenaCanvas(h, assets, art, image, missing));
            },
            kit => new PhoneArenaWindow(kit, view));
    }

    // ---- the ranked fights between two players

    ProgressLook rankDuelLook;

    ProgressLook RankDuelLook() => rankDuelLook ??= new(RankDuelCanvas.Movie, RankDuelCanvas.Ask)
    {
        Shown = () => RankDuelDialog != null ? rankDuelMovie : null, IsNative = () => rankDuelDialog?.Native != null,
        Again = () => rankDuelMovie = OtherForm(rankDuelMovie, NewRankDuelView),
    };

    RankPvPDialogController HostRankDuel(RankPvPDialogController c)
    {
        rankDuelDialog = c;
        rankDuelMovie = NewRankDuelView();
        DropWhenClosed(c, () => rankDuelDialog, () => rankDuelMovie, () => rankDuelMovie = null);
        uiRoot.AddChild(rankDuelMovie);
        return c;
    }

    MovieDialog NewRankDuelView()
    {
        var c = rankDuelDialog;
        var view = new RankDuelView();
        return NewViewOf(RankDuelLook(), c, view, v => c.Native = v, () => c.Native, PhoneRankDuelWindow.LayoutWidth,
            released =>
            {
                var h = new RankDuelWindowHost(c, view, released);
                return (h, (art, image, missing) => new RankDuelCanvas(h, assets, art, image, missing));
            },
            kit => new PhoneRankDuelWindow(kit, view));
    }

    // ---- a ranked fight's end

    ProgressLook duelResultLook;

    ProgressLook DuelResultLook() => duelResultLook ??= new(DuelResultCanvas.Movie, DuelResultCanvas.Ask)
    {
        Shown = () => RankDuelResultDialog != null ? rankDuelResultMovie : null, IsNative = () => rankDuelResultDialog?.Native != null,
        Again = () => rankDuelResultMovie = OtherForm(rankDuelResultMovie, NewDuelResultView),
    };

    PvPRankDuelResultDialogController HostDuelResult(PvPRankDuelResultDialogController c)
    {
        rankDuelResultDialog = c;
        rankDuelResultMovie = NewDuelResultView();
        DropWhenClosed(c, () => rankDuelResultDialog, () => rankDuelResultMovie, () => rankDuelResultMovie = null);
        uiRoot.AddChild(rankDuelResultMovie);
        return c;
    }

    MovieDialog NewDuelResultView()
    {
        var c = rankDuelResultDialog;
        var view = new DuelResultView();
        return NewViewOf(DuelResultLook(), c, view, v => c.Native = v, () => c.Native, PhoneDuelResultWindow.LayoutWidth,
            released =>
            {
                var h = new DuelResultWindowHost(c, view, released);
                return (h, (art, image, missing) => new DuelResultCanvas(h, assets, art, image, missing));
            },
            kit => new PhoneDuelResultWindow(kit, view));
    }

    /// <summary>The window of a fight is freed when it closes, in whichever form it is then.</summary>
    void DropWhenClosed(UiController c, Func<UiController> open, Func<MovieDialog> shown, Action dropped) => c.Unloaded += () =>
    {
        if (formChanges || open() != c || shown() is not { } m) return;
        m.Host.Unload();
        m.QueueFree();
        dropped();
    };
}
