using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The team PvP dialogs on their movies (needs MS2_DATA): the score dialog 0x4ed3 (UIPvPTeamScoreDialog), the flag gauge
/// 0x4ed4 (UIPvPTeamFlagGagueDialog) and the result dialog 0x4ed2 (UIPvPTeamResultDialog).</summary>
[DataFixture]
public class PvpTeamDialogTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static readonly PerDataSet<GameTables> tablesBySet = new();

    static void Setup()
    {
        var d = DataSets.Dir();
        packs ??= TestData.Packs(d);
        src ??= TestData.Movies(packs);
        tables ??= GameTables.Shared(packs, "en");
    }

    static (UiHost Host, Runtime Run) Load(UiController c)
    {
        Setup();
        var (rt, p) = src.Open(c.Movie, r => r.Budget = 20_000_000, c.Libraries);
        p.StageW = 1920; p.StageH = 1080;
        var h = new UiHost(p, c, new UiModel(tables)) { ClientStageW = 1920, ClientStageH = 1080 };
        Assert.That(h.Load(), Is.True, c.Movie + " load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 3; i++) p.Tick();
        return (h, rt);
    }

    static byte[] Bytes(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }

    /// <summary>SetMyTeam without a local PC returns before m_nMyTeam is written (uipvpteamresultdialog.cpp:159-161).</summary>
    [Test]
    public void SetMyTeamWithoutALocalPcKeepsTheTeam()
    {
        int? point = PvpTeamTables.BlueTeam;
        var c = new PvPTeamResultDialogController(new PvpTeamTables(), null) { OwnPvpPoint = () => point };
        c.SetMyTeam();
        Assert.That(c.MyTeam, Is.EqualTo(2));
        point = null;
        c.SetMyTeam();
        Assert.That(c.MyTeam, Is.EqualTo(2), "no local PC: unchanged");
        point = 0;
        c.SetMyTeam();
        Assert.That(c.MyTeam, Is.EqualTo(0), "a point that is no team");
    }

    /// <summary>The movie functions each dialog calls are the movie's own.</summary>
    [Test, GameData]
    public void TheMoviesHaveTheFunctionsTheDialogsCall()
    {
        var teams = new PvpTeamTables();
        foreach (var (c, names) in new (UiController, string[])[]
        {
            (new PvPTeamScoreDialogController(teams), new[] { "updateScore" }),
            (new PvPTeamFlagGagueDialogController(), new[] { "setRedTeamGaguePercent", "setArrow" }),
            (new PvPTeamResultDialogController(teams, tables ?? SetupTables()) { OwnCharacterId = () => 1 },
                new[] { "SetMyTeam", "AddOrUpdateTeamMember", "UpdateScore", "showLastResult" }),
        })
        {
            var (h, rt) = Load(c);
            foreach (var n in names) Assert.That(h.Has(h.Entity, n), Is.True, c.Movie + "." + n);
            Assert.That(rt.Errors, Is.Empty, c.Movie);
        }
    }

    static GameTables SetupTables() { Setup(); return tables; }

    /// <summary>The score dialog shows the held scores at its open and on each 0x6c; OnShowResult asks for the result dialog's
    /// toggle; it is not closable.</summary>
    [Test, GameData]
    public void TheScoreDialogShowsTheScoresAndTogglesTheResult()
    {
        var teams = new PvpTeamTables();
        teams.SetScores(2, 1);
        int toggled = 0;
        var c = new PvPTeamScoreDialogController(teams) { ToggleResult = () => toggled++ };
        var (h, rt) = Load(c);
        Assert.That(c.LastScores, Is.EqualTo(((int, int)?)(2, 1)));
        teams.SetScores(4, 3);
        c.UpdateScore();
        Assert.That(c.LastScores, Is.EqualTo(((int, int)?)(4, 3)));
        Assert.That(c.OnCallback("OnShowResult", Array.Empty<object>()), Is.True);
        Assert.That(toggled, Is.EqualTo(1));
        Assert.That(c.NotClosable, Is.True);
        Assert.That(rt.Errors, Is.Empty);
        Assert.That(c.OnCallback("onclose", Array.Empty<object>()), Is.True);
        Assert.That(c.IsClosed, Is.True);
    }

    /// <summary>The gauge takes the percent + 1 clamped to 1..101, points the arrow up / down against the last percent, and hides two
    /// seconds after the last one (the next percent shows it again with no arrow).</summary>
    [Test, GameData]
    public void TheFlagGaugeMovesTheArrowAndHidesAfterTwoSeconds()
    {
        uint now = 1000;
        var c = new PvPTeamFlagGagueDialogController { NowMs = () => now };
        c.SetRedTeamGaugePercent(40);                     // kept before the movie
        var (h, rt) = Load(c);
        Assert.That((c.Shown, c.LastPercent, c.LastArrow), Is.EqualTo((true, 41, (int?)PvPTeamFlagGagueDialogController.ArrowNone)));
        c.SetRedTeamGaugePercent(60);
        Assert.That((c.LastPercent, c.LastArrow), Is.EqualTo((61, (int?)PvPTeamFlagGagueDialogController.ArrowUp)));
        c.SetRedTeamGaugePercent(500);
        Assert.That((c.LastPercent, c.LastArrow), Is.EqualTo((101, (int?)PvPTeamFlagGagueDialogController.ArrowUp)));
        c.SetRedTeamGaugePercent(-9);
        Assert.That((c.LastPercent, c.LastArrow), Is.EqualTo((1, (int?)PvPTeamFlagGagueDialogController.ArrowDown)));
        now += 2000;
        c.Update();
        Assert.That(c.Shown, Is.True, "not past two seconds");
        now += 1;
        c.Update();
        Assert.That((c.Shown, c.LastPercent), Is.EqualTo((false, -1)));
        c.SetRedTeamGaugePercent(10);
        Assert.That((c.Shown, c.LastArrow), Is.EqualTo((true, (int?)PvPTeamFlagGagueDialogController.ArrowNone)));
        Assert.That(rt.Errors, Is.Empty);
    }

    /// <summary>The result dialog's open sends the own team, both teams' rows (kill = win, death = lose, steal = kill, isMe, isOffline)
    /// and the scores; a won result binds the reward item with the count and plays the win sound, a lost one the lose sound; the
    /// close with a result sends Pvp 0x6e once and unbinds the reward.</summary>
    [Test, GameData]
    public void TheResultDialogShowsTheTeamsAndSendsTheCloseOnce()
    {
        Setup();
        var field = new Dictionary<long, (string, int, int)>
        {
            [1] = ("pc1", 10, PvpTeamTables.RedTeam), [2] = ("pc2", 20, PvpTeamTables.BlueTeam), [3] = ("pc3", 30, PvpTeamTables.RedTeam),
        };
        var teams = new PvpTeamTables { FieldPc = id => field.TryGetValue(id, out var pc) ? pc : null };
        teams.Apply(new PvpTeamMemberRecord(1, 2, 3, 4));
        teams.Apply(new PvpTeamMemberRecord(2, 5, 6, 7));
        teams.Apply(new PvpTeamMemberRecord(3, 0, 0, 0));
        teams.MarkOffline(3);
        teams.SetScores(9, 8);
        var sent = new List<IOutPacket>();
        var sounds = new List<string>();
        var c = new PvPTeamResultDialogController(teams, tables)
        {
            OwnCharacterId = () => 1, OwnPvpPoint = () => PvpTeamTables.RedTeam, Send = sent.Add, Sound = sounds.Add,
        };
        c.SetMyTeam();
        c.SetResult(PvpTeamTables.RedTeam, 5);            // before the movie: kept
        var (h, rt) = Load(c);
        Assert.That(c.MyTeam, Is.EqualTo(1));
        var rows = c.SentRows.Select(r => (r.Red, r.Row["charName"], r.Row["kill"], r.Row["death"], r.Row["steal"], r.Row["isMe"], r.Row["isOffline"])).ToArray();
        Assert.That(rows, Is.EqualTo(new (bool, object, object, object, object, object, object)[]
        {
            (true, "pc1", 2, 3, 4, true, false), (true, "pc3", 0, 0, 0, false, true), (false, "pc2", 5, 6, 7, false, false),
        }));
        Assert.That(sounds, Is.EqualTo(new[] { PvPTeamResultDialogController.WinSound }));
        string key = PvPTeamResultDialogController.Name + "_" + tables.PvpBtiRewardItem;
        Assert.That(h.Model.ItemSlots.ContainsKey(key), Is.True, "reward slot");
        var reward = h.Model.ItemSlots[key].Item;
        Assert.That(reward.Count, Is.EqualTo(Math.Min(5u, reward.Data.SlotMax)), "the count clamped to the slot maximum");
        Assert.That(c.LastRewardText, Is.Not.Empty);
        c.SetResult(PvpTeamTables.BlueTeam, 1);
        Assert.That(sounds.Last(), Is.EqualTo(PvPTeamResultDialogController.LoseSound));
        Assert.That(rt.Errors, Is.Empty);
        c.Close();
        c.Close();
        Assert.That(sent.Select(Bytes), Is.EqualTo(new[] { Bytes(new PvpRequest(0x6e)) }));
        Assert.That(h.Model.ItemSlots.ContainsKey(key), Is.False, "unbound at the close");
    }
}
