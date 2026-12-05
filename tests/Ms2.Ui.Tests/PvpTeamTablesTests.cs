using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The team PvP member tables (Unk_PvpEntryBlock, unit_14101b7f0_pvpteammembertables.cpp) and the routing of Pvp 0x6b-0x71
/// to the team dialogs (Unk_PvpEntryBlock::OnMessage @0x14101b830), without movies.</summary>
public class PvpTeamTablesTests
{
    /// <summary>A field of PCs: id -> (name, sub job, PvP point).</summary>
    static PvpTeamTables Tables(Dictionary<long, (string, int, int)> field)
    {
        var t = new PvpTeamTables();
        t.FieldPc = id => field.TryGetValue(id, out var pc) ? pc : null;
        return t;
    }

    /// <summary>0x6d puts the record on the table of the PC's point (win, lose and kill as read); a new row sorts by name, a record on
    /// an existing row does not move it; a PC not in the field changes nothing; 0x6c sets both scores.</summary>
    [Test]
    public void RecordsGoToTheTeamOfThePcsPoint()
    {
        var field = new Dictionary<long, (string, int, int)>
        {
            [1] = ("Delta", 10, PvpTeamTables.RedTeam), [2] = ("Alpha", 20, PvpTeamTables.RedTeam), [3] = ("Bravo", 30, PvpTeamTables.BlueTeam),
        };
        var t = Tables(field);
        Assert.That(t.Apply(new PvpTeamMemberRecord(1, 4, 5, 6)), Is.True);
        Assert.That(t.Apply(new PvpTeamMemberRecord(2, 1, 2, 3)), Is.True);
        Assert.That(t.Apply(new PvpTeamMemberRecord(3, 7, 8, 9)), Is.True);
        Assert.That(t.Apply(new PvpTeamMemberRecord(99, 1, 1, 1)), Is.False, "no PC in the field");
        var red = t.Rows(PvpTeamTables.RedTeam);
        Assert.That(red.Select(r => r.Name), Is.EqualTo(new[] { "Alpha", "Delta" }));
        Assert.That((red[1].Win, red[1].Lose, red[1].Kill, red[1].Job), Is.EqualTo((4, 5, 6, 10)));
        Assert.That(t.Rows(PvpTeamTables.BlueTeam).Single().Name, Is.EqualTo("Bravo"));
        Assert.That(t.Rows(0), Is.Empty);
        // the name taken when the row was made stays; the values change, the order does not
        field[2] = ("Zulu", 20, PvpTeamTables.RedTeam);
        Assert.That(t.Apply(new PvpTeamMemberRecord(2, 9, 9, 9)), Is.True);
        Assert.That(red.Select(r => (r.Name, r.Win)), Is.EqualTo(new[] { ("Alpha", 9), ("Delta", 4) }));
        Assert.That(t.Apply(new PvpTeamScores(3, 7)), Is.True);
        Assert.That(t.Scores, Is.EqualTo((3, 7)));
    }

    /// <summary>A PC leaving marks its row offline and sorts it after the online rows; the
    /// manager's Clear (Pvp 'f') empties both tables and the scores.</summary>
    [Test]
    public void ALeavingPcGoesOfflineAndClearEmptiesTheTables()
    {
        var field = new Dictionary<long, (string, int, int)>
        {
            [1] = ("A", 1, PvpTeamTables.BlueTeam), [2] = ("B", 1, PvpTeamTables.BlueTeam), [3] = ("C", 1, PvpTeamTables.BlueTeam),
        };
        var m = new PvpManager(new PvpRankingList());
        m.Teams.FieldPc = id => field.TryGetValue(id, out var pc) ? pc : null;
        foreach (long id in new long[] { 3, 1, 2 }) m.Teams.Apply(new PvpTeamMemberRecord(id, 0, 0, 0));
        m.Teams.MarkOffline(1);
        m.Teams.MarkOffline(2);
        var blue = m.Teams.Rows(PvpTeamTables.BlueTeam);
        Assert.That(blue.Select(r => (r.Name, r.Online)).First(), Is.EqualTo(("C", true)));
        Assert.That(blue.Skip(1).Select(r => (r.Name, r.Online)), Is.EquivalentTo(new[] { ("A", false), ("B", false) }));
        m.Teams.SetScores(5, 6);
        m.Clear();
        Assert.That(m.Teams.Rows(PvpTeamTables.BlueTeam), Is.Empty);
        Assert.That(m.Teams.Scores, Is.EqualTo((0, 0)));
    }

    /// <summary>0x70 makes common 0xb1a(0xb15 / 0xb16, 0xb17 + outcome) for kind 1 / 2 and outcome 0-2 only; 0x71 kind 1 / 2 makes
    /// 0xb1b / 0xb1c(name); 0x6f hands the gauge the value / 10; 0x6e closes the score dialog and the timer, then opens the result
    /// dialog; 0x6b resets a made result dialog.</summary>
    [Test]
    public void TeamMessagesReachTheirDialogs()
    {
        var teams = new PvpTeamTables();
        var result = new PvPTeamResultDialogController(teams, null);
        var gauge = new PvPTeamFlagGagueDialogController();
        var notices = new List<string>();
        var calls = new List<string>();
        var d = new PvpTeamDialogs
        {
            Common = id => id switch { PvpTeamDialogs.NoticeLine => "{0}|{1}", PvpTeamDialogs.FlagNoticeA => "A:{0}", PvpTeamDialogs.FlagNoticeB => "B:{0}", _ => id.ToString("x") },
            Notice = notices.Add,
            ResultDialog = open => { if (open) calls.Add("open result"); return result; },
            CloseScoreAndTimer = () => calls.Add("close score"),
            FlagGauge = () => gauge,
        };
        d.OnTeam(new PvpTeamNotice(1, 2));
        d.OnTeam(new PvpTeamNotice(2, 0));
        d.OnTeam(new PvpTeamNotice(3, 0));
        d.OnTeam(new PvpTeamNotice(1, 3));
        d.OnTeam(new PvpTeamFlagNotice("x", 1));
        d.OnTeam(new PvpTeamFlagNotice("y", 2));
        d.OnTeam(new PvpTeamFlagNotice("z", 3));
        Assert.That(notices, Is.EqualTo(new[] { "b15|b19", "b16|b17", "A:x", "B:y" }));
        d.OnTeam(new PvpTeamFlagGauge(0, 555));
        Assert.That(gauge.LastPercent, Is.EqualTo(56), "555 / 10 + 1, kept before the movie");
        d.OnTeam(new PvpTeamResult(PvpTeamTables.BlueTeam, 3));
        Assert.That(calls, Is.EqualTo(new[] { "close score", "open result" }));
        Assert.That((result.WinTeam, result.Count), Is.EqualTo((2, 3)));
        d.OnTeam(new PvpTeamReset());
        Assert.That((result.WinTeam, result.Count, result.MyTeam), Is.EqualTo((0, -1, 0)));
    }
}
