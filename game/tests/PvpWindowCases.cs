using System.Collections.Generic;
using System.Linq;
using Ms2.Ui.Items;
using System.Threading.Tasks;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Skills;

namespace Ms2Godot.Tests;

/// <summary>The first three of a battle and the own place, beside the fight.</summary>
sealed class PvpRankingCase : TableCase
{
    public override string MovieField => "rankingMovie";
    public override string ControllerField => "rankingDialog";
    public override IEnumerable<int> Labelled => [(int)PvpRankingSpot.Results];
    public override bool EscapeCloses => false;
    PvPRankingDialogController C => (PvPRankingDialogController)D.Controller;
    PvpRankingList list;

    public override void Prepare() => list = PvpStock.Ranking(6);
    public override void Open() => D.Call("HostPvpRanking", PvpStock.RankingOf(list));

    public override async Task Pictures()
    {
        await Wait("first");
        PvpStock.Hit(list, PvpStock.Me, 250, 40, 3, 5_000_000); C.Refresh(); await Wait("leads");
        PvpStock.Hit(list, PvpStock.Other + 1, 300, 41, 3, 6_000_000); C.Refresh(); await Wait("passed");
        list.Clear(); C.Refresh(); await Wait("nobody");
        PvpStock.Hit(list, PvpStock.Me, 0, 0, 0, 0); C.Refresh(); await Wait("alone");
    }
    async Task Wait(string name) { await D.Seconds(1.5); await D.Look(name); }
}

/// <summary>Everybody of a battle, and at its end the reward.</summary>
sealed class PvpResultCase : TableCase
{
    public override string MovieField => "resultMovie";
    public override string ControllerField => "resultDialog";
    public override IEnumerable<int> Labelled => [(int)PvpResultSpot.Leave];
    /// <summary>The original shows no bar beside more than ten.</summary>
    public override Godot.Rect2? Unlike => new((float)PvpResultWindow.BarX, (float)PvpResultWindow.ListY, (float)PvpResultWindow.BarWide, (float)PvpResultWindow.ListHigh);
    /// <summary>The first three's numbers stand on their medals: the search for drawn pixels finds the medal beside the number.</summary>
    public override System.Text.RegularExpressions.Regex Beside { get; } = new("^result / row [0-2]: \"[123]\" is drawn at ");
    PvPResultDialogController C => (PvPResultDialogController)D.Controller;
    PvpRankingList list;

    public override void Prepare()
    {
        Item.Create(Model.Tables.Items, PvPResultDialogController.DefaultRewardItem, 1);
        Model.Tables.StringTableText(1, PvPResultDialogController.DefaultRewardItem);
        list = PvpStock.Ranking(6);
    }
    public override void Open() => D.Call("HostPvpResult", PvpStock.ResultOf(list, Model));

    public override async Task Pictures()
    {
        await Wait("first");
        C.SetLastResult(list.RankOf(PvpStock.Me)); await Wait("end");
        for (int i = 6; i < 14; i++) { var (from, to) = PvpStock.Hit(list, PvpStock.Other + i, 90 - 7 * i, 20 - i, i, 44_444); C.UpdateRows(from, to); }
        C.UpdateRows(1, list.Count); await Wait("many");
        C.SetLastResult(list.RankOf(PvpStock.Me)); await Wait("many-end");
    }
    async Task Wait(string name) { await D.Seconds(1); await D.Look(name); }
}

/// <summary>The scores of the two teams over the fight.</summary>
sealed class PvpTeamScoreCase : TableCase
{
    public override string MovieField => "teamScoreMovie";
    public override string ControllerField => "teamScore";
    public override IEnumerable<int> Labelled => [(int)PvpTeamScoreSpot.Result];
    public override bool EscapeCloses => false;
    PvPTeamScoreDialogController C => (PvPTeamScoreDialogController)D.Controller;
    PvpTeamTables teams;
    PvPTeamScoreDialogController c;

    public override void Prepare() { teams = PvpStock.Teams(4); teams.SetScores(0, 0); c = PvpStock.ScoreOf(teams); }
    public override void Open() => D.Call("HostTeamScore", c);

    public override async Task Pictures()
    {
        await Wait("none");
        teams.SetScores(34, 128); C.UpdateScore(); await Wait("scores");
        teams.SetScores(2000, 5000); C.UpdateScore(); await Wait("part");
        teams.SetScores(12345, 99999); C.UpdateScore(); await Wait("large");
    }
    async Task Wait(string name) { await D.Seconds(0.6); await D.Look(name); }
}

/// <summary>Both teams of a battle, and at its end who won and the reward.</summary>
sealed class PvpTeamResultCase : TableCase
{
    public override string MovieField => "teamResultMovie";
    public override string ControllerField => "teamResult";
    public override bool OwnMiddle => true;
    /// <summary>The original stands left of the middle, as wide as a reward line that does not show; both stand at the same height.</summary>
    public override bool OwnHeight => false;
    public override IEnumerable<int> Labelled => [(int)PvpTeamResultSpot.Leave];
    PvPTeamResultDialogController C => (PvPTeamResultDialogController)D.Controller;
    PvpTeamTables teams;
    PvPTeamResultDialogController c;

    public override void Prepare()
    {
        Item.Create(Model.Tables.Items, Model.Tables.PvpBtiRewardItem, 1);
        Model.Tables.StringTableText(1, Model.Tables.PvpBtiRewardItem);
        teams = PvpStock.Teams(4);
        c = PvpStock.TeamResultOf(teams, Model);
    }
    public override void Open() => D.Call("HostTeamResult", c);

    public override async Task Pictures()
    {
        await Wait("first");
        C.SetMyTeam(); await Wait("own");
        C.SetResult(PvpTeamTables.RedTeam, 12); await Wait("won");
        C.SetResult(PvpTeamTables.BlueTeam, 3); await Wait("lost");
        C.SetResult(0, 0); await Wait("even");
        C.SetResult(PvpTeamTables.RedTeam, 0); await Wait("nothing");
    }
    async Task Wait(string name) { await D.Seconds(2); await D.Look(name); }
}

sealed class PvpGuildResultCase : TableCase
{
    public override string MovieField => "guildTeamResultMovie";
    public override string ControllerField => "guildTeamResult";
    /// <summary>The movie's field ends before the draw's last word, and shows one digit of a longer score.</summary>
    public override IEnumerable<Godot.Rect2> CutTexts => C.Mode == 1 ? [new(257, 554, 462, 30)] : [];
    public override IEnumerable<int> Labelled => [(int)PvpGuildResultSpot.Leave];
    PvPGuildTeamResultDialogController C => (PvPGuildTeamResultDialogController)D.Controller;
    PvPGuildTeamResultDialogController c;

    public override void Prepare()
    {
        c = PvpStock.GuildResultOf(Model);
        c.SetGuildBattleResult(PvpStock.Battle(true, 5));
    }
    public override void Open() => D.Call("HostGuildTeamResult", c);

    public override async Task Pictures()
    {
        await Wait("won");
        C.SetGuildBattleResult(PvpStock.Battle(false, 1)); C.Show();
        await D.Look("again");      // does a new result play the motion anew
        await Wait("lost");
        C.SetGuildBattleResult(PvpStock.Battle(true, 0, "WWWWWWWWWWWW", "WWWWWWWWWWWW")); C.Show(); await Wait("wide");
        C.SetVsGameResult(PvpStock.Game(120, 7)); C.Show(); await Wait("game won");
        C.SetVsGameResult(PvpStock.Game(3, 3)); C.Show(); await Wait("game even");
    }
    async Task Wait(string name) { await D.Seconds(2.5); await D.Look(name); }
}

/// <summary>The two guilds, the round, its time and the fighters over a guild battle.</summary>
sealed class PvpGuildTeamCase : TableCase
{
    public override string MovieField => "guildTeamMovie";
    public override string ControllerField => "guildTeam";
    public override bool EscapeCloses => false;
    /// <summary>The movie counts the hidden part of its bars, and stands left of the screen's middle by it; ours stands in the middle.</summary>
    public override bool OwnMiddle => true;
    public override bool OwnHeight => false;
    /// <summary>A phone's card has nothing to press while the own character fights; the watched one's dark sign stands on a yellow card, whose
    /// edge the search for drawn pixels takes for the sign's.</summary>
    public override System.Text.RegularExpressions.Regex Beside { get; } = new("^(window: nothing to measure$|nothing can be pressed$|card / fighter \\d job: its picture .* is drawn at )");
    PvpStock.Battlefield b;

    public override void Prepare() { b = new(); b.Round(1, 125); }
    public override void Open() => D.Call("HostGuildTeam", b.C);

    public override async Task Pictures()
    {
        await Wait("first");
        if (System.Array.IndexOf(Godot.OS.GetCmdlineUserArgs(), "--trace") >= 0) { await Traces(); return; }
        if (System.Array.IndexOf(Godot.OS.GetCmdlineUserArgs(), "--motions") >= 0) { await Motions(); return; }
        if (System.Array.IndexOf(Godot.OS.GetCmdlineUserArgs(), "--jobs") >= 0) { await Jobs(); return; }
        b.Left(124); await Burst("turn", 24);
        b.Round(1, 120, 0, 0); await Wait("six");
        b.Hit(0, 50_000); b.Hit(1, 20_000); b.Hit(2, 5_000); b.Hit(3, 0); b.Hit(4, 100_000);
        await Burst("hit", 40);
        await Wait("hits");
        int[] shares = { 49, 45, 40, 35, 30, 26 };
        for (int i = 0; i < 6; i++) b.Hit(i, shares[i] * 1000L);
        await Wait("shares");
        foreach (int s in new[] { 60, 31, 30, 29, 11, 10, 9, 5, 0 }) { b.Left(s); await Wait("left " + s); }
        b.Now = b.C.EndTime + 5; b.C.Update(); await Wait("over");
        b.Round(2, 90, 1, 12, 4); await Wait("two a side");
        b.Round(3, 0, 1, 12); await Wait("waits");
        b.Playing = true; b.Round(3, 300, 999, 12); await Wait("plays");
        b.Playing = false; b.Round(4, 300, 1, 1); await Wait("watches");
        if (!D.Original) { b.C.Native.Observe(b.C.Native.Fighters[1].Name); await Wait("one watched"); b.C.Native.Observe(b.C.Native.Fighters[1].Name); }
        if (!D.Original) return;
        await Press("camera", 122, 27); await Press("camera again", 122, 27);
        await Press("name", 305, 27); await Press("their name", 740, 27); await Press("mark", 50, 50);
        await D.RightPress(); await D.Seconds(0.3); Godot.GD.Print("press right: ", string.Join("; ", b.Said));
        await D.On(305, 27); b.Said.Clear(); await D.RightPress(); await D.Seconds(0.3); Godot.GD.Print("press name right: ", string.Join("; ", b.Said));
    }
    /// <summary>Every job's sign, on the own character's row.</summary>
    async Task Jobs()
    {
        b.Playing = true;
        foreach (int job in PvpJobs.All.Append(10)) { b.Job = job; b.Round(3, 300, 0, 0); await D.Seconds(0.3); await D.Look("job " + job, measure: false, aside: false); }
    }
    /// <summary>The motions frame by frame (run with the engine's --fixed-fps 60, so one picture is one sixtieth).</summary>
    async Task Motions()
    {
        b.Round(1, 120, 0, 0); await D.Seconds(2);
        b.Left(119); await Burst("turn", 30);
        b.Hit(0, 50_000); b.Hit(1, 60_000); b.Hit(2, 20_000); b.Hit(4, 0); b.Hit(5, 60_000); await Burst("hit", 90);
        await D.Seconds(2);
        b.Hit(0, 80_000); b.Hit(1, 40_000); b.Hit(2, 100_000); b.Hit(4, 100_000); await Burst("heal", 10);
        b.Hit(1, 30_000); await Burst("again", 80);
        b.Left(30); await Burst("red", 90);
    }
    /// <summary>The places and sizes of the bars' clips in the running original, frame by frame with the real time: only what changes.</summary>
    async Task Trace(string name, double seconds, params string[] clips)
    {
        var host = b.C.Host;
        var what = new List<(string Name, object Clip)>();
        foreach (string path in clips)
        {
            object at = host.Entity;
            foreach (string step in path.Split('/')) at = host.Child(step, at);
            Add(path, at, 0);
        }
        var rows = new List<(double Ms, string[] Values)>();
        double from = Godot.Time.GetTicksUsec() / 1000.0;
        for (double now = 0; now < seconds * 1000; now = Godot.Time.GetTicksUsec() / 1000.0 - from)
        {
            rows.Add((now, what.ConvertAll(w => string.Join(",", System.Array.ConvertAll(Members, m => System.FormattableString.Invariant($"{host.Get(w.Clip, m):0.###}")))).ToArray()));
            await D.ToSignal(D.GetTree(), Godot.SceneTree.SignalName.ProcessFrame);
        }
        for (int i = 0; i < what.Count; i++)
        {
            string last = null, line = "";
            foreach (var (ms, values) in rows) if (values[i] != last) { last = values[i]; line += System.FormattableString.Invariant($" {ms:0}:{last}"); }
            if (rows.Exists(r => r.Values[i] != rows[0].Values[i]) || name.StartsWith("light, ") && what[i].Name.EndsWith("Effect")) Godot.GD.Print("trace ", name, " ", what[i].Name, line);
        }

        void Add(string path, object clip, int deep)
        {
            if (clip == null) return;
            what.Add((path, clip));
            if (deep < 3 && clip is Ms2.Avm2.Flash.AsContainer c) foreach (var k in c.Children) Add(path + "/" + host.Get(k, "name"), k, deep + 1);
        }
    }
    static readonly string[] Members = { "x", "y", "scaleX", "scaleY", "alpha", "visible" };
    async Task Bars(string name) => await Trace(name, 2, "m_pvpGuildTeamComponent/m_leftPlayer1", "m_pvpGuildTeamComponent/m_leftPlayer2", "m_pvpGuildTeamComponent/m_rightPlayer2");
    async Task Traces()
    {
        const string Low = "m_pvpGuildTeamComponent/m_rightPlayer3";
        async Task Light(string name, Action does) { does(); await Trace("light, " + name, 1.5, Low); }
        await Light("open", () => { });
        for (int i = 2; i < 6; i++) await Light("round " + i, () => b.Round(i, 120, 0, 0));
        await Light("own fight", () => { b.Playing = true; b.Round(6, 120, 0, 0); });
        await Light("hit", () => b.Hit(5, 20_000));
        await Light("hit again", () => b.Hit(5, 15_000));
        await Light("the same life", () => b.Hit(5, 15_000));
        await Light("heals a little", () => b.Hit(5, 22_000));
        await Light("round after it", () => b.Round(7, 120, 0, 0));
        await Light("full", () => b.Hit(5, 100_000));
        await Light("low again", () => b.Hit(5, 10_000));
        await Light("full, then a round", () => { b.Hit(5, 100_000); b.Round(8, 120, 0, 0); });
        await Light("lower, then a round", () => { b.Hit(5, 12_000); b.Round(9, 120, 0, 0); });
        await Light("nobody", () => b.Round(10, 0));
        await Light("somebody", () => b.Round(11, 120));
        await Light("dead", () => b.Hit(5, 0));
        await Light("round with the dead", () => b.Round(12, 120));
        b.Playing = false;
        b.Round(1, 120, 0, 0); await D.Seconds(2);
        b.Hit(0, 50_000); b.Hit(1, 60_000); b.Hit(4, 0); await Bars("hit");
        b.Hit(0, 80_000); b.Hit(1, 40_000); b.Hit(4, 100_000); await Bars("heal");
        b.Hit(0, 60_000); b.Hit(4, 80_000); await D.Seconds(0.15); b.Hit(0, 20_000); b.Hit(4, 90_000); await Bars("again");
        b.Hit(0, 60_000); b.Hit(4, 40_000); await D.Seconds(0.45); b.Hit(0, 30_000); b.Hit(4, 10_000); await Bars("late");
        b.Hit(0, 25_300); b.Hit(1, 25_700); b.Hit(4, 24_900); await Bars("limit");
        b.Left(30); await Trace("red", 3.5, "m_pvpGuildTeamComponent/m_combatTimer");
        b.Left(29); await Trace("red again", 2.5, "m_pvpGuildTeamComponent/m_combatTimer");
    }
    async Task Burst(string name, int frames)
    {
        if (ProgressWindowCheck.Arg("--shot-dir") is not { } dir) return;
        var all = new List<Godot.Image>();
        var when = new List<ulong>();
        for (int i = 0; i < frames; i++) { when.Add(Godot.Time.GetTicksMsec()); await D.ToSignal(Godot.RenderingServer.Singleton, Godot.RenderingServer.SignalName.FramePostDraw); all.Add(D.GetViewport().GetTexture().GetImage().GetRegion(new(0, 0, (int)D.GetViewport().GetVisibleRect().Size.X, 200))); }
        Godot.GD.Print("burst ", name, " ms: ", string.Join(" ", when.ConvertAll(t => (t - when[0]).ToString())));
        for (int i = 0; i < frames; i++) all[i].SavePng(System.IO.Path.Combine(dir, $"guildteam-{name}{i:00}.png"));
    }
    async Task Press(string what, double x, double y)
    {
        b.Said.Clear(); await D.On(x, y, true); await D.Look("press " + what, measure: false, aside: false);
        Godot.GD.Print("press ", what, ": ", string.Join("; ", b.Said));
    }
    async Task Wait(string name) { await D.Seconds(1.5); await D.Look(name); }
}

/// <summary>The rewards of the world champion's season.</summary>
sealed class WorldChampionCase : TableCase
{
    public override string MovieField => "worldChampionMovie";
    public override string ControllerField => "worldChampion";
    /// <summary>Only the Korean data has the event and its texts.</summary>
    public override string OwnWord => "$s_world_champion_title";
    public override IEnumerable<int> Labelled => [(int)WorldChampionSpot.Go];
    WorldChampionRewardDialogController C => (WorldChampionRewardDialogController)D.Controller;

    public override void Prepare() => D.Call("EnsureWorldChampion");
    public override void Open() => ((WorldChampionRewardDialogController)D.Call("EnsureWorldChampion")).OnPacket(PvpStock.Season(Model, 25, 4));

    public override async Task Pictures()
    {
        await Wait("first");
        C.OnStepClick(1); await Wait("step done");
        C.OnStepClick(9); await Wait("step to come");
        C.OnNextPageClick(); await Wait("second page");
        C.OnNextPageClick(); await Wait("last page");
        C.OnPacket(PvpStock.Season(Model, 25, 26)); await Wait("all done");
        C.OnPacket(PvpStock.Season(Model, 3, 1)); await Wait("three steps");
    }
    async Task Wait(string name) { await D.Seconds(0.6); await D.Look(name); }
}
