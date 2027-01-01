using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Avm2;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Skills;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>A window of a battle: every play begins with the same fighters.</summary>
public abstract class PvpBehaviour<T> : PlacedBehaviour where T : UiController
{
    protected abstract string ControllerField { get; }
    protected abstract string MovieField { get; }
    protected T C => Field<T>(ControllerField);
    protected UiModel Model => Field<UiModel>("hudModel");
    public override MovieDialog Dialog => Field<MovieDialog>(MovieField);
    public override IEnumerable<object> Askers => new object[] { C };
    public override ICollection<string> Ignored => new[] { "Unloaded" };
    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtOnce(); }
}

/// <summary>The first ones of a battle: the ranks change under the mouse, and the button opens the table.</summary>
public sealed class PvpRankingBehaviour : PvpBehaviour<PvPRankingDialogController>
{
    PvpRankingList list;
    protected override string ControllerField => "rankingDialog";
    protected override string MovieField => "rankingMovie";
    protected override Type Spots => typeof(PvpRankingSpot);
    public override void Fresh() => list = PvpStock.Ranking(6);
    public override void Open() => Call("HostPvpRanking", PvpStock.RankingOf(list));

    public override void Server(string what)
    {
        switch (what)
        {
            case "leads": PvpStock.Hit(list, PvpStock.Me, 250, 40, 3, 5_000_000); break;
            case "passed": PvpStock.Hit(list, PvpStock.Other + 1, 300, 41, 3, 6_000_000); break;
            case "nobody": list.Clear(); break;
            case "alone": list.Clear(); PvpStock.Hit(list, PvpStock.Me, 0, 0, 0, 0); break;
            default: base.Server(what); return;
        }
        C?.Refresh();
    }

    public override IEnumerable<(string, string)> State()
    {
        if (C != null) yield return ("rows", string.Join(" | ", C.MemberRows));
    }

    public override string[] Script => new[]
    {
        "over results; out; press results; out; release; click results; server leads; click results; server passed; out",
        "server nobody; over results; click results; server alone; out; reopen; click results",
        "pull title by 40,60; click results; reopen",
    };
    public override string Wander(Random r) => Pick(r, "over any results", "click any results", "out", "server leads", "server passed", "server nobody", "server alone", "reopen");
}

/// <summary>Everybody of a battle, and at its end the reward.</summary>
public sealed class PvpResultBehaviour : PvpBehaviour<PvPResultDialogController>
{
    PvpRankingList list;
    protected override string ControllerField => "resultDialog";
    protected override string MovieField => "resultMovie";
    protected override Type Spots => typeof(PvpResultSpot);
    public override void Fresh() => list = PvpStock.Ranking(6);
    public override void Open() => Call("HostPvpResult", PvpStock.ResultOf(list, Model));

    public override void Server(string what)
    {
        if (C is not { IsClosed: false } c) return;
        switch (what)
        {
            case "end": c.SetLastResult(list.RankOf(PvpStock.Me)); break;
            case "leads": { var (from, to) = PvpStock.Hit(list, PvpStock.Me, 250, 40, 3, 5_000_000); c.UpdateRows(from, to); break; }
            case "more": { var (from, to) = PvpStock.Hit(list, PvpStock.Other + 6, 48, 14, 6, 44_444); c.UpdateRows(from, to); break; }
            default: base.Server(what); break;
        }
    }

    public override IEnumerable<(string, string)> State()
    {
        if (C == null) yield break;
        yield return ("last rank", C.LastRank.ToString());
        yield return ("reward", C.RewardItem.ToString());
    }

    public override string[] Script => new[]
    {
        "over leave; out; press leave; out; release; server leads; server more; server end; out; click leave; reopen",
        "click leave; reopen; server end; click leave; reopen; server end; reopen",
    };
    public override string Wander(Random r) => Pick(r, "over any leave", "out", "server leads", "server more", "server end", "reopen", "click any leave", "click any close");
}

/// <summary>The scores of the two teams over the fight.</summary>
public sealed class PvpTeamScoreBehaviour : PvpBehaviour<PvPTeamScoreDialogController>
{
    PvpTeamTables teams;
    protected override string ControllerField => "teamScore";
    protected override string MovieField => "teamScoreMovie";
    protected override Type Spots => typeof(PvpTeamScoreSpot);
    public override void Fresh() { teams = PvpStock.Teams(4); teams.SetScores(0, 0); }
    public override void Open() => Call("HostTeamScore", PvpStock.ScoreOf(teams));

    public override void Server(string what)
    {
        switch (what)
        {
            case "scores": teams.SetScores(34, 128); break;
            case "part": teams.SetScores(2000, 5000); break;
            case "large": teams.SetScores(12345, 99999); break;
            case "none": teams.SetScores(0, 0); break;
            default: base.Server(what); return;
        }
        C?.UpdateScore();
    }

    public override IEnumerable<(string, string)> State() { yield return ("scores", $"{teams.Scores.Red} {teams.Scores.Blue}"); }

    public override string[] Script => new[]
    {
        "over result; out; press result; out; release; click result; server scores; click result; server part; server large; out",
        "server large; server none; server part; reopen; click result",
    };
    public override string Wander(Random r) => Pick(r, "over any result", "click any result", "out", "server scores", "server part", "server large", "server none", "reopen");
}

/// <summary>Both teams of a battle, and at its end who won and the reward.</summary>
public sealed class PvpTeamResultBehaviour : PvpBehaviour<PvPTeamResultDialogController>
{
    PvpTeamTables teams;
    protected override string ControllerField => "teamResult";
    protected override string MovieField => "teamResultMovie";
    protected override Type Spots => typeof(PvpTeamResultSpot);
    public override void Fresh() => teams = PvpStock.Teams(4);
    public override void Open() => Call("HostTeamResult", PvpStock.TeamResultOf(teams, Model));

    public override void Server(string what)
    {
        if (C is not { IsClosed: false } c) return;
        if (what.Split(' ') is [var end, var count])        // the reward's count makes its line longer or shorter
        {
            c.SetResult(end == "won" ? PvpTeamTables.RedTeam : PvpTeamTables.BlueTeam, int.Parse(count, System.Globalization.CultureInfo.InvariantCulture));
            return;
        }
        switch (what)
        {
            case "own": c.SetMyTeam(); break;
            case "won": c.SetResult(PvpTeamTables.RedTeam, 12); break;
            case "lost": c.SetResult(PvpTeamTables.BlueTeam, 3); break;
            case "even": c.SetResult(0, 0); break;
            case "nothing": c.SetResult(PvpTeamTables.RedTeam, 0); break;
            default: base.Server(what); break;
        }
    }

    public override IEnumerable<(string, string)> State()
    {
        if (C != null) yield return ("result", $"{C.MyTeam} {C.WinTeam} {C.Count}");
    }

    public override string[] Script => new[]
    {
        "over leave; out; server own; press leave; out; release; server won; over any item; out; click leave; reopen",
        "server own; server lost; over any item; reopen; server own; server even; click leave; reopen; click leave; reopen",
        "server own; server nothing; out; click leave; reopen",
        "server own; " + string.Join("; out; ", new[] { "won 1", "won 7", "won 40", "won 123", "won 1111", "won 7777", "lost 1", "lost 12", "lost 444", "lost 7777" }.Select(static x => $"server {x}; over any item")),
    };
    public override string Wander(Random r) => Pick(r, "over any leave", "over any item", "out", "server own", "server won", "server lost", "server even", "server nothing", "reopen", "click any leave", "click any close");
}

/// <summary>Which guild won, the time and the reward.</summary>
public sealed class PvpGuildResultBehaviour : PvpBehaviour<PvPGuildTeamResultDialogController>
{
    PvPGuildTeamResultDialogController c;
    protected override string ControllerField => "guildTeamResult";
    protected override string MovieField => "guildTeamResultMovie";
    protected override Type Spots => typeof(PvpGuildResultSpot);
    public override void Fresh()
    {
        c = PvpStock.GuildResultOf(Model);
        c.SetGuildBattleResult(PvpStock.Battle(true, 5));
    }
    public override void Open()
    {
        if (c.IsClosed) Fresh();
        Call("HostGuildTeamResult", c);
    }

    public override void Server(string what)
    {
        if (C is not { IsClosed: false } r) return;
        switch (what)
        {
            case "lost": r.SetGuildBattleResult(PvpStock.Battle(false, 1)); break;
            case "game": r.SetVsGameResult(PvpStock.Game(9, 7)); break;
            case "game lost": r.SetVsGameResult(PvpStock.Game(2, 7)); break;
            default: base.Server(what); return;
        }
        r.Show();
    }

    public override IEnumerable<(string, string)> State()
    {
        if (C != null) yield return ("result", $"{C.Mode} {C.RewardItemId} {C.Swap} {C.OwnIsA}");
    }

    public override string[] Script => new[]
    {
        "over leave; out; press leave; out; release; server lost; out; click leave; reopen",
        "server game; out; server game lost; out; click leave; reopen",
    };
    public override string Wander(Random r) => Pick(r, "over any leave", "out", "server lost", "server game", "server game lost", "reopen", "click any leave");
}

/// <summary>The two guilds, the round, its time and the fighters over a guild battle.</summary>
public sealed class PvpGuildTeamBehaviour : PvpBehaviour<PvPGuildTeamDialogController>
{
    PvpStock.Battlefield b;
    protected override string ControllerField => "guildTeam";
    protected override string MovieField => "guildTeamMovie";
    protected override Type Spots => typeof(PvpGuildTeamSpot);
    /// <summary>The light over what a low bar has lost goes round and round, from any place in its round; it shines a little past its row.</summary>
    public override IEnumerable<WindowPart> Parts => Enumerable.Range(0, 2 * PvpGuildTeamView.Side).Where(b.Low).Select(i =>
    {
        var (x, y) = PvpGuildTeamWindow.RowOf(i);
        return new WindowPart("light", i, new Rect2(new Vector2((float)x, (float)y) + Corner, new Vector2(320, 34)).Grow(4), Runs: true);
    }).Concat(base.Parts);
    public override void Fresh() { b = new(); b.Round(1, 125); }
    public override void Open()
    {
        if (b.C.IsClosed) Fresh();
        Call("HostGuildTeam", b.C);
    }

    public override void Server(string what)
    {
        switch (what)
        {
            case "hit": b.Hit(0, 50_000); b.Hit(4, 20_000); break;
            case "falls": b.Hit(2, 0); b.Hit(3, 5_000); break;
            case "heals": for (int i = 0; i < 6; i++) b.Hit(i, 100_000); break;
            case "clock": b.Left(61); break;
            case "hurry": b.Left(20); break;
            case "over": b.Now = b.C.EndTime + 5; b.C.Update(); break;
            case "two": b.Round(2, 90, 1, 12, 4); break;
            case "waits": b.Round(3, 0, 1, 12); break;
            case "plays": b.Playing = true; b.Round(3, 300, 2, 12); break;
            case "watches": b.Playing = false; b.Round(4, 300, 2, 13); break;
            default: base.Server(what); break;
        }
    }

    public override IEnumerable<(string, string)> State() { yield return ("said", string.Join("; ", b.Said.Select(s => s.StartsWith("menu") ? string.Join(' ', s.Split(' ').Take(2)) : s))); }

    public override string[] Script => new[]
    {
        "over camera 0; out; click camera 0; out; click camera 4; out; click camera 4; out; press camera 1; out; release",
        "server hit; server falls; server heals; server clock; over camera 3; server two; out; server waits; server watches; click camera 1; out",
        "server plays; over any camera 1; click any camera 1; out; server watches; click camera 5; server over; out; reopen",
    };
    public override string Wander(Random r) => Pick(r, "over any camera", "click any camera " + r.Next(6), "out", "server hit", "server falls", "server heals", "server clock", "server two", "server waits", "server plays", "server watches");
}

/// <summary>The rewards of the world champion's season: the steps and their pages, and the way to its field.</summary>
public sealed class WorldChampionBehaviour : PvpBehaviour<WorldChampionRewardDialogController>
{
    protected override string ControllerField => "worldChampion";
    protected override string MovieField => "worldChampionMovie";
    protected override Type Spots => typeof(WorldChampionSpot);
    /// <summary>The light of the step that is on goes round, and stands out over the step.</summary>
    public override IEnumerable<WindowPart> Parts => base.Parts.Prepend(new("steps", -1, new Rect2(new Vector2(20, 62) + Corner, new Vector2(840, 74)), Runs: true));
    protected override string NameOf(int part) => part switch
    {
        (int)WorldChampionSpot.PageBack => "page back",
        (int)WorldChampionSpot.PageOn => "page on",
        _ => base.NameOf(part),
    };
    WorldChampionRewardDialogController Made => (WorldChampionRewardDialogController)Call("EnsureWorldChampion");
    public override void Fresh() { }
    /// <summary>The season's packet opens the window through the controller's own request.</summary>
    public override ICollection<string> Ignored => new[] { "Unloaded", "Open" };
    public override void Open() => Made.OnPacket(PvpStock.Season(Model, 25, 4));

    public override void Server(string what)
    {
        switch (what)
        {
            case "next": Made.OnPacket(PvpStock.Season(Model, 25, 5)); break;
            case "done": Made.OnPacket(PvpStock.Season(Model, 25, 26)); break;
            case "three": Made.OnPacket(PvpStock.Season(Model, 3, 1)); break;
            default: base.Server(what); break;
        }
    }

    public override IEnumerable<(string, string)> State()
    {
        if (C is not { IsLoaded: true } c) yield break;
        yield return ("season", $"{c.Season} {c.Field}");
        // the movie keeps its slots and hides the ones it has no item for, or all of them with their area
        bool Seen(object thing) => Rt.ToBoolean(c.Host.Get(thing, "visible"));
        int items = c.Native?.Items.Count ?? c.ItemSlots.Count(s => Seen(s) && Seen(c.Host.Get(s, "parent")));
        yield return ("items", items.ToString());
    }

    public override string[] Script => new[]
    {
        "over step 1; out; press step 1; out; release; click step 1; over item 0; out; click step 6; over any item 1; click step 3; out",
        "over page on; click page on; out; click any step 2; click page on; click page back; click page back; out; reopen",
        "over go; out; press go; out; release; click go; out; reopen",
        "server next; click any step 2; server done; out; server three; click any step 1; click close; reopen",
        "pull title by 60,40; click step 2; out; reopen",
    };
    public override string Wander(Random r) => Pick(r, "over any step " + r.Next(11), "click any step " + r.Next(11), "over any item " + r.Next(3), "click any page on", "click any page back", "over any go", "out", "server next", "server done", "server three", "reopen", "click any close");
}

/// <summary>The gauge of the flag that two teams hold: it goes by itself two seconds after the last share.</summary>
public sealed class TeamFlagBehaviour : FieldShowBehaviour
{
    uint now;
    PvPTeamFlagGagueDialogController C => Field<PvPTeamFlagGagueDialogController>("teamFlagGauge");
    protected override string MovieField => "teamFlagGaugeMovie";
    protected override UiController Shows => C;
    public override ICollection<string> Ignored => new[] { "NowMs", "Unloaded" };

    public override void Open()
    {
        now = 0;
        Call("HostTeamFlagGauge", new PvPTeamFlagGagueDialogController { NowMs = () => now });
        C.SetRedTeamGaugePercent(49);
    }
    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtSceneLeave(); }

    public override void Server(string what)
    {
        switch (what)
        {
            case "more": C.SetRedTeamGaugePercent(C.LastPercent + 9); break;
            case "less": C.SetRedTeamGaugePercent(C.LastPercent - 21); break;
            case "same": C.SetRedTeamGaugePercent(C.LastPercent - 1); break;
            case "none": C.SetRedTeamGaugePercent(0); break;
            case "all": C.SetRedTeamGaugePercent(100); break;
            case "nothing more": now += 2100; break;
            default: base.Server(what); break;
        }
    }

    public override Rect2 Area => new(-4, -12, 246, 48);
    /// <summary>The lights of its two halves and of its mark run for as long as it stands.</summary>
    public override IEnumerable<WindowPart> Parts { get { yield return new("banner", -1, Area, Runs: true); } }
    public override IEnumerable<(string, string)> State()
    {
        yield return ("shown", (C?.Shown ?? false).ToString());
        yield return ("share", (C?.LastPercent ?? -1).ToString());
        yield return ("arrow", (C?.LastArrow ?? -1).ToString());
    }

    public override string[] Script => new[]
    {
        "over banner; click banner; out; server more; server less; server same; server none; server all",
        "server more; server nothing more; server less; server more; reopen; server less",
    };
    public override string Wander(Random r) => Pick(r, "over banner", "click banner", "out", "server more", "server less", "server same", "server nothing more");
}

/// <summary>The box with a tournament's prizes, which stands until its map is left.</summary>
public sealed class PrizeMoneyBehaviour : FieldShowBehaviour
{
    PrizeMoneyDialogController C => Field<PrizeMoneyDialogController>("prizeMoney");
    protected override string MovieField => "prizeMoneyMovie";
    protected override UiController Shows => C;
    public override ICollection<string> Ignored => new[] { "Unloaded" };

    public override void Open() => Prize(1_250_000, 125_000);
    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtSceneLeave(); }
    void Prize(long total, long each) => Call("OnUgcOxStage", new UgcOxStage(UgcOxStage.First, 1, 1, 1, total, each));

    public override void Server(string what)
    {
        switch (what)
        {
            case "more": Prize(2_400_000_000, 240_000_000); break;
            case "none": Prize(0, 0); break;
            default: base.Server(what); break;
        }
    }

    public override Rect2 Area => new(0, 0, 362, 126);
    public override IEnumerable<(string, string)> State()
    {
        yield return ("total", (C?.Total ?? -1).ToString());
        yield return ("each", (C?.PerWinner ?? -1).ToString());
    }

    public override string[] Script => new[]
    {
        "over banner; click banner; out; server more; server none; over banner",
        "pull banner by 60,40; out; server more; pull banner by -200,30; reopen",
    };
    public override string Wander(Random r) => Pick(r, "over banner", "click banner", "out", "server more", "server none", "pull banner by 30,20", "reopen");
}
