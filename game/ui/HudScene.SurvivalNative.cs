using System;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>What stands on the screen during a survival round, and over a watched player, as the engine draws it.</summary>
public partial class HudScene
{
    PartView<StormBarController, NativeStormBar> stormBarView;
    PartView<StormBarController, NativeStormBar> StormBarView => stormBarView ??= new()
    {
        Hud = this, Model = () => hudModel, Art = new(StormBarCanvas.Movie, StormBarCanvas.Ask),
        Host = NativeStormBar.NewHost, Part = static c => c.Bar, Ticked = () => TickPhoneTimer(PhoneTop.Storm, stormBarMovie, stormBar, NativeStormBar.Room),
        Draws = (part, art, image, missing) => new StormBarCanvas(part, assets, art, image, missing),
        Open = () => (stormBar, stormBarMovie), Keep = m => stormBarMovie = m,
    };

    PartView<SurvivalKillLogDialogController, NativeKillLog> killLogView;
    PartView<SurvivalKillLogDialogController, NativeKillLog> KillLogView => killLogView ??= new()
    {
        Hud = this, Model = () => hudModel, Art = new(KillLogCanvas.Movie, KillLogCanvas.Ask),
        Host = NativeKillLog.NewHost, Part = static c => c.Log,
        Draws = (part, art, image, missing) => new KillLogCanvas(part, assets, art, image, missing),
        Open = () => (survivalKillLog, survivalKillLogMovie), Keep = m => survivalKillLogMovie = m,
    };

    // ---- the lobby

    ProgressLook survivalLobbyLook;

    ProgressLook SurvivalLobbyLook() => survivalLobbyLook ??= new(SurvivalLobbyCanvas.Movie, SurvivalLobbyCanvas.Ask)
    {
        Shown = () => MapleSurvivalLobby != null ? mapleSurvivalMovie : null, IsNative = () => mapleSurvivalLobby?.Native != null,
        Again = () => mapleSurvivalMovie = OtherForm(mapleSurvivalMovie, NewSurvivalLobbyView),
    };

    MovieDialog NewSurvivalLobbyView()
    {
        var c = mapleSurvivalLobby;
        var view = new SurvivalLobbyView();
        return NewViewOf(SurvivalLobbyLook(), c, view, v => c.Native = v, () => c.Native, PhoneSurvivalLobbyWindow.LayoutWidth,
            released =>
            {
                var h = new SurvivalLobbyWindowHost(c, view, released);
                return (h, (art, image, missing) => new SurvivalLobbyCanvas(h, assets, art, image, missing));
            },
            kit => new PhoneSurvivalLobbyWindow(kit, view));
    }

    // ---- the end of a round

    ProgressLook survivalResultLook;

    ProgressLook SurvivalResultLook() => survivalResultLook ??= new(SurvivalResultCanvas.Movie, SurvivalResultCanvas.Ask)
    {
        Shown = () => survivalResult is { IsClosed: false } ? survivalResultMovie : null, IsNative = () => survivalResult?.Native != null,
        Again = () =>
        {
            survivalResultMovie = OtherForm(survivalResultMovie, NewSurvivalResultView);
            if (survivalResult.Delayed) survivalResultMovie.Visible = false;
        },
    };

    MovieDialog NewSurvivalResultView()
    {
        var c = survivalResult;
        var view = new SurvivalResultView();
        return NewViewOf(SurvivalResultLook(), c, view, v => c.Native = v, () => c.Native, PhoneSurvivalResultWindow.LayoutWidth,
            released =>
            {
                var h = new SurvivalResultWindowHost(c, view, released);
                return (h, (art, image, missing) => new SurvivalResultCanvas(h, assets, art, image, missing));
            },
            kit => new PhoneSurvivalResultWindow(kit, view));
    }

    // ---- over a watched player

    ProgressLook watchLook, survivalWatchLook;

    ProgressLook WatchLook() => watchLook ??= new(WatchCanvas.Party.Movie, static p => WatchCanvas.Ask(p, WatchCanvas.Party))
    {
        Shown = () => observeDialog is { IsClosed: false } ? observeMovie : null, IsNative = () => observeDialog?.Native != null,
        Again = () => observeMovie = OtherForm(observeMovie, NewWatchView),
    };

    MovieDialog NewWatchView()
    {
        var c = observeDialog;
        var view = new WatchView("$s_observe_observing_target", "$s_observe_quit_observe");
        return NewViewOf(WatchLook(), c, view, v => c.Native = v, () => c.Native, PhoneWatchWindow.LayoutWidth,
            released => WatchOf(WatchCanvas.Party, WatchWindow.OfParty(view), released), kit => new PhoneWatchWindow(kit, view));
    }

    ProgressLook SurvivalWatchLook() => survivalWatchLook ??= new(WatchCanvas.Survival.Movie, static p => WatchCanvas.Ask(p, WatchCanvas.Survival))
    {
        Shown = () => SurvivalObserver != null ? survivalObserverMovie : null, IsNative = () => survivalObserver?.Native != null,
        Again = () => survivalObserverMovie = OtherForm(survivalObserverMovie, NewSurvivalWatchView),
    };

    MovieDialog NewSurvivalWatchView()
    {
        var c = survivalObserver;
        var view = new WatchView("$s_survival_observe_observing_target", "$s_survival_observe_quit_observe");
        return NewViewOf(SurvivalWatchLook(), c, view, v => c.Native = v, () => c.Native, PhoneWatchWindow.LayoutWidth,
            released => WatchOf(WatchCanvas.Survival, WatchWindow.OfSurvival(view), released), kit => new PhoneWatchWindow(kit, view));
    }

    (NativeWindowHost, Func<NativeWindowArt, Func<string, Godot.Texture2D>, Action<string>, INativeContent>) WatchOf(WatchCanvas.Names names, WatchWindow window, Action released)
    {
        var h = new WatchWindowHost(names.Movie, window, released);
        return (h, (art, image, missing) => new WatchCanvas(h, names, assets, art, image, missing));
    }
}
