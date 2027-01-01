using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Ms2.Quest;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>The windows of the field and team battles, as the engine draws them.</summary>
public partial class HudScene
{
    /// <summary>A battle's window is on the display until its close. The handler goes with it: some of the controllers stay for the next open.</summary>
    void ShowPvpDialog(UiController c, Func<MovieDialog> shown, Action dropped)
    {
        Action closed = null;
        closed = () =>
        {
            if (formChanges) return;
            c.Unloaded -= closed;
            if (shown() is not { } m || m.Host.Controller != c) return;
            m.Host.Unload();
            m.QueueFree();
            dropped();
        };
        c.Unloaded += closed;
        uiRoot.AddChild(shown());
    }

    // ---- their code: a battle's window comes up by itself in the middle of it, and its first open spent most of its time compiling

    static readonly Task[] battleCode = new Task[2];
    /// <summary>Whether a worker still compiles the battles' windows. For the check.</summary>
    internal static bool BattleCodeWorking => Array.Exists(battleCode, static t => t is { IsCompleted: false });

    /// <summary>Compiles the windows a player gets, the phone's or the desktop's, once and on a worker.</summary>
    void CompileBattleWindows()
    {
        if (Settings.OriginalInventory) return;
        bool phone = PhoneUi.Chosen(GetWindow());
        battleCode[phone ? 1 : 0] ??= Task.Run(phone ? CompileBattlePages : CompileBattlePanels);
    }

    static void CompileBattles() => CodeAhead.Compile(typeof(PvPRankingDialogController), typeof(PvPResultDialogController), typeof(PvPTeamScoreDialogController),
        typeof(PvPTeamResultDialogController), typeof(PvPGuildTeamDialogController), typeof(PvPGuildTeamResultDialogController), typeof(WorldChampionRewardDialogController),
        typeof(PvpRankingView), typeof(PvpResultView), typeof(PvpTeamScoreView), typeof(PvpTeamResultView), typeof(PvpGuildTeamView), typeof(PvpGuildResultView), typeof(WorldChampionView),
        typeof(PvpRows), typeof(PvpRowView), typeof(PvpJobs), typeof(PvpGuildJobs), typeof(PvpGuildFighter), typeof(WindowView), typeof(List<QuestRewards.RewardItem>),
        typeof(PvpFieldDialogs), typeof(PvpTeamDialogs),
        // the two that are parts of the screen in both forms
        typeof(PvPTeamFlagGagueDialogController), typeof(NativePvpFlagGauge), typeof(PvpFlagGaugeCanvas), typeof(PrizeMoneyDialogController), typeof(NativePrizeMoney), typeof(PrizeMoneyCanvas));

    static void CompileBattlePanels()
    {
        CompileBattles();
        CodeAhead.Compile(typeof(PvpRankingWindow), typeof(PvpRankingWindowHost), typeof(PvpRankingCanvas), typeof(PvpResultWindow), typeof(PvpResultWindowHost), typeof(PvpResultCanvas),
            typeof(PvpTeamScoreWindow), typeof(PvpTeamScoreWindowHost), typeof(PvpTeamScoreCanvas), typeof(PvpTeamResultWindow), typeof(PvpTeamResultWindowHost), typeof(PvpTeamResultCanvas),
            typeof(PvpGuildTeamWindow), typeof(PvpGuildTeamWindowHost), typeof(PvpGuildTeamCanvas), typeof(PvpGuildResultWindow), typeof(PvpGuildResultWindowHost), typeof(PvpGuildResultCanvas),
            typeof(WorldChampionWindow), typeof(WorldChampionWindowHost), typeof(WorldChampionCanvas),
            typeof(PvpListCanvas), typeof(PlacedCanvas), typeof(GuildCanvasBase), typeof(NativeWindowCanvas), typeof(List<Place>), typeof(PlacedWindow), typeof(PlacedWindowHost), typeof(NativeWindowHost), typeof(PlaceList), typeof(RowList), typeof(NativeWindowArt));
    }

    static void CompileBattlePages()
    {
        CompileBattles();
        CodeAhead.Compile(typeof(PhonePvpRankingCard), typeof(PhonePvpResultWindow), typeof(PhonePvpTeamScoreCard), typeof(PhonePvpTeamResultWindow), typeof(PhonePvpGuildTeamCard), typeof(PhonePvpGuildTeamHost),
            typeof(PhonePvpGuildResultWindow), typeof(PhoneWorldChampionWindow), typeof(PhoneCardWindow), typeof(PhoneProgressWindow), typeof(PhoneProgressHost), typeof(PhonePageCanvas));
    }

    // ---- the ranking beside a battle, and its whole list

    ProgressLook pvpRankingLook, pvpResultLook;

    ProgressLook PvpRankingLook() => pvpRankingLook ??= new(PvpRankingCanvas.Movie, PvpRankingCanvas.Ask)
    {
        Shown = () => RankingDialog != null ? rankingMovie : null, IsNative = () => rankingDialog?.Native != null,
        Again = () => rankingMovie = OtherForm(rankingMovie, NewPvpRankingView),
    };

    PvPRankingDialogController HostPvpRanking(PvPRankingDialogController c)
    {
        rankingDialog = c;
        rankingMovie = NewPvpRankingView();
        ShowPvpDialog(c, () => rankingMovie, () => rankingMovie = null);
        return c;
    }

    MovieDialog NewPvpRankingView()
    {
        var c = rankingDialog;
        var view = new PvpRankingView();
        return NewViewOf(PvpRankingLook(), c, view, v => c.Native = v, () => c.Native, PhonePvpRankingCard.LayoutWidth,
            released =>
            {
                var h = new PvpRankingWindowHost(c, view, released);
                return (h, (art, image, missing) => new PvpRankingCanvas(h, assets, art, image, missing));
            },
            kit => new PhonePvpRankingCard(kit, view));
    }

    ProgressLook PvpResultLook() => pvpResultLook ??= new(PvpResultCanvas.Movie, PvpResultCanvas.Ask)
    {
        Shown = () => ResultDialog != null ? resultMovie : null, IsNative = () => resultDialog?.Native != null,
        Again = () => resultMovie = OtherForm(resultMovie, NewPvpResultView),
    };

    PvPResultDialogController HostPvpResult(PvPResultDialogController c)
    {
        resultDialog = c;
        resultMovie = NewPvpResultView();
        ShowPvpDialog(c, () => resultMovie, () => resultMovie = null);
        return c;
    }

    MovieDialog NewPvpResultView()
    {
        var c = resultDialog;
        var view = new PvpResultView();
        return NewViewOf(PvpResultLook(), c, view, v => c.Native = v, () => c.Native, PhonePvpResultWindow.LayoutWidth,
            released =>
            {
                var h = new PvpResultWindowHost(c, view, released);
                return (h, (art, image, missing) => new PvpResultCanvas(h, assets, art, image, missing));
            },
            kit => new PhonePvpResultWindow(kit, view));
    }

    // ---- the team battle: its scores, its result and the flag's gauge

    ProgressLook teamScoreLook, teamResultLook;

    ProgressLook TeamScoreLook() => teamScoreLook ??= new(PvpTeamScoreCanvas.Movie, PvpTeamScoreCanvas.Ask)
    {
        Shown = () => TeamScoreDialog != null ? teamScoreMovie : null, IsNative = () => teamScore?.Native != null,
        Again = () => teamScoreMovie = OtherForm(teamScoreMovie, NewTeamScoreView),
    };

    PvPTeamScoreDialogController HostTeamScore(PvPTeamScoreDialogController c)
    {
        teamScore = c;
        if (teamScoreMovie != null) return c;
        teamScoreMovie = NewTeamScoreView();
        ShowPvpDialog(c, () => teamScoreMovie, () => teamScoreMovie = null);
        return c;
    }

    MovieDialog NewTeamScoreView()
    {
        var c = teamScore;
        var view = new PvpTeamScoreView();
        return NewViewOf(TeamScoreLook(), c, view, v => c.Native = v, () => c.Native, PhonePvpTeamScoreCard.LayoutWidth,
            released =>
            {
                var h = new PvpTeamScoreWindowHost(c, view, released);
                return (h, (art, image, missing) => new PvpTeamScoreCanvas(h, assets, art, image, missing));
            },
            kit => new PhonePvpTeamScoreCard(kit, view));
    }

    ProgressLook TeamResultLook() => teamResultLook ??= new(PvpTeamResultCanvas.Movie, PvpTeamResultCanvas.Ask)
    {
        Shown = () => TeamResultDialog != null ? teamResultMovie : null, IsNative = () => teamResult?.Native != null,
        Again = () => teamResultMovie = OtherForm(teamResultMovie, NewTeamResultView),
    };

    PvPTeamResultDialogController HostTeamResult(PvPTeamResultDialogController c)
    {
        teamResult = c;
        if (teamResultMovie != null) return c;
        teamResultMovie = NewTeamResultView();
        ShowPvpDialog(c, () => teamResultMovie, () => teamResultMovie = null);
        return c;
    }

    MovieDialog NewTeamResultView()
    {
        var c = teamResult;
        var view = new PvpTeamResultView();
        return NewViewOf(TeamResultLook(), c, view, v => c.Native = v, () => c.Native, PhonePvpTeamResultWindow.LayoutWidth,
            released =>
            {
                var h = new PvpTeamResultWindowHost(c, view, released);
                return (h, (art, image, missing) => new PvpTeamResultCanvas(h, assets, art, image, missing));
            },
            kit => new PhonePvpTeamResultWindow(kit, view));
    }

    ProgressLook guildResultLook;
    ProgressLook GuildResultLook() => guildResultLook ??= new(PvpGuildResultCanvas.Movie, PvpGuildResultCanvas.Ask)
    {
        Shown = () => GuildTeamResultDialog != null ? guildTeamResultMovie : null, IsNative = () => guildTeamResult?.Native != null,
        Again = () => { guildTeamResult.Keep(); guildTeamResultMovie = OtherForm(guildTeamResultMovie, NewGuildResultView); },
    };

    PvPGuildTeamDialogController HostGuildTeam(PvPGuildTeamDialogController c)
    {
        guildTeam = c;
        if (guildTeamMovie != null) return c;
        guildTeamMovie = NewGuildTeamView();
        ShowPvpDialog(c, () => guildTeamMovie, () => guildTeamMovie = null);
        return c;
    }

    ProgressLook guildTeamLook;
    ProgressLook GuildTeamLook() => guildTeamLook ??= new(PvpGuildTeamCanvas.Movie, PvpGuildTeamCanvas.Ask)
    {
        Shown = () => GuildTeamDialog != null ? guildTeamMovie : null, IsNative = () => guildTeam?.Native != null,
        Again = () => { guildTeam.Keep(); guildTeamMovie = OtherForm(guildTeamMovie, NewGuildTeamView); },
    };

    MovieDialog NewGuildTeamView()
    {
        var c = guildTeam;
        var view = new PvpGuildTeamView();
        c.Native = null;
        _ = ProgressLooks;
        return NewProgressView(GuildTeamLook(), c, PhonePvpGuildTeamCard.LayoutWidth,
            () =>
            {
                var h = new PvpGuildTeamWindowHost(c, view, () => { if (c.Native == view) c.Native = null; });
                c.Native = view;
                return (h, (art, image, missing) => new PvpGuildTeamCanvas(h, assets, art, image, missing));
            },
            kit =>
            {
                var card = new PhonePvpGuildTeamCard(kit, view);
                return (new PhonePvpGuildTeamHost(c, card), card);
            });
    }

    PvPGuildTeamResultDialogController HostGuildTeamResult(PvPGuildTeamResultDialogController c)
    {
        guildTeamResult = c;
        if (guildTeamResultMovie != null) return c;
        guildTeamResultMovie = NewGuildResultView();
        ShowPvpDialog(c, () => guildTeamResultMovie, () => guildTeamResultMovie = null);
        return c;
    }

    MovieDialog NewGuildResultView()
    {
        var c = guildTeamResult;
        var view = new PvpGuildResultView();
        return NewViewOf(GuildResultLook(), c, view, v => c.Native = v, () => c.Native, PhonePvpGuildResultWindow.LayoutWidth,
            released =>
            {
                var h = new PvpGuildResultWindowHost(c, view, released);
                return (h, (art, image, missing) => new PvpGuildResultCanvas(h, assets, art, image, missing));
            },
            kit => new PhonePvpGuildResultWindow(kit, view));
    }

    ProgressLook worldChampionLook;
    ProgressLook WorldChampionLook() => worldChampionLook ??= new(WorldChampionCanvas.Movie, WorldChampionCanvas.Ask)
    {
        Shown = () => WorldChampionDialog != null ? worldChampionMovie : null, IsNative = () => worldChampion?.Native != null,
        Again = () => { worldChampion.Keep(); worldChampionMovie = OtherForm(worldChampionMovie, NewWorldChampionView); },
    };

    MovieDialog NewWorldChampionView()
    {
        var c = worldChampion;
        var view = new WorldChampionView();
        return NewViewOf(WorldChampionLook(), c, view, v => c.Native = v, () => c.Native, PhoneWorldChampionWindow.LayoutWidth,
            released =>
            {
                var h = new WorldChampionWindowHost(c, view, released);
                return (h, (art, image, missing) => new WorldChampionCanvas(h, assets, art, image, missing));
            },
            kit => new PhoneWorldChampionWindow(kit, view));
    }

    PartView<PvPTeamFlagGagueDialogController, NativePvpFlagGauge> flagGaugeView;
    PartView<PvPTeamFlagGagueDialogController, NativePvpFlagGauge> FlagGaugeView => flagGaugeView ??= new()
    {
        Hud = this, Model = () => hudModel, Art = new(PvpFlagGaugeCanvas.Movie, PvpFlagGaugeCanvas.Ask),
        Host = NativePvpFlagGauge.NewHost, Part = static c => c.Bar, Ticked = () => TickPhoneTimer(PhoneTop.Flag, teamFlagGaugeMovie, teamFlagGauge, NativePvpFlagGauge.Room),
        Draws = (part, art, image, missing) => new PvpFlagGaugeCanvas(part, assets, art, image, missing),
        Switches = static c => c.Keep(), Open = () => (teamFlagGauge, teamFlagGaugeMovie), Keep = m => teamFlagGaugeMovie = m,
    };

    PvPTeamFlagGagueDialogController HostTeamFlagGauge(PvPTeamFlagGagueDialogController c)
    {
        teamFlagGauge = c;
        if (teamFlagGaugeMovie != null) return c;
        teamFlagGaugeMovie = FlagGaugeView.New(c);
        ShowPvpDialog(c, () => teamFlagGaugeMovie, () => teamFlagGaugeMovie = null);
        return c;
    }

    PartView<PrizeMoneyDialogController, NativePrizeMoney> prizeMoneyView;
    PartView<PrizeMoneyDialogController, NativePrizeMoney> PrizeMoneyView => prizeMoneyView ??= new()
    {
        Hud = this, Model = () => hudModel, Art = new(PrizeMoneyCanvas.Movie, PrizeMoneyCanvas.Ask),
        Host = NativePrizeMoney.NewHost, Part = static c => c.Panel, Ticked = () => TickPhoneTimer(PhoneTop.Prize, prizeMoneyMovie, prizeMoney, NativePrizeMoney.Room),
        Draws = (part, art, image, missing) => new PrizeMoneyCanvas(part, assets, art, image, missing),
        Open = () => (prizeMoney, prizeMoneyMovie), Keep = m => prizeMoneyMovie = m,
    };

    /// <summary>OpenDialog of the prizes: shown unless they are, or the guide refuses them.</summary>
    void OpenPrizeMoney()
    {
        if (PrizeMoneyDialog != null || GuideRefusesOpen(prizeMoney.TypeName)) return;
        FreeMovie(ref prizeMoneyMovie);
        prizeMoneyMovie = PrizeMoneyView.New(prizeMoney);
        uiRoot.AddChild(prizeMoneyMovie);
    }
}
