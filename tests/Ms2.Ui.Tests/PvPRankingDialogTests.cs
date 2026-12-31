using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Quest;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>UIPvPRankingDialog (0x4e9a) and UIPvPResultDialog (0x4e9b) on their movies (needs MS2_DATA): the top three and own
/// rows, the result rows with the reward counts of both PvP modes, the last result line, the rows a move updates and the close's
/// Pvp 0x68.</summary>
[DataFixture]
public class PvPRankingDialogTests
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

    /// <summary>A field of PCs: ids 1..n are in the field (online) unless listed offline; their sub job is 10 times the id.</summary>
    sealed class Field
    {
        public readonly HashSet<long> Offline = new();
        public int Mode = 2;
        public long? Own = 4;
        public readonly PvpRankingList List = new();
        public Field()
        {
            List.FieldPcName = id => Offline.Contains(id) ? null : "pc" + id;
            List.OwnMode = () => Mode;
        }
        public int? SubJob(long id) => Offline.Contains(id) ? null : (int)id * 10;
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

    static PvPRankingDialogController Ranking(Field f, Action showResult = null)
    {
        var c = new PvPRankingDialogController(f.List) { OwnCharacterId = () => f.Own, FieldPcSubJob = f.SubJob };
        if (showResult != null) c.ShowResult = showResult;
        return c;
    }

    static PvPResultDialogController Result(Field f, List<IOutPacket> sent = null)
    {
        Setup();
        return new PvPResultDialogController(f.List, tables)
        {
            OwnCharacterId = () => f.Own,
            FieldPcSubJob = f.SubJob,
            OwnPvpMode = () => f.Mode,
            Send = p => sent?.Add(p),
        };
    }

    /// <summary>Rows 1..n: the score falls with the id; the ids in <paramref name="damaged"/> get damage (HasRank).</summary>
    static void Fill(Field f, int n, params long[] damaged)
    {
        for (long id = 1; id <= n; id++) f.List.SetScore(id, 1000 - (int)id, (int)id + 1, 1, 0);
        foreach (long id in damaged) f.List.SetDamage(id, 500);
    }

    static string Text(UiHost h, object clip, string path)
    {
        object o = clip;
        foreach (var part in path.Split('.')) o = h.Get(o, part);
        return Rt.ToString(o);
    }

    static byte[] Bytes(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }

    /// <summary>FUN_1413432b0: ranks 1 to 3 go to updateMember (rank text "-" without HasRank, the online flag unread), the own rank
    /// to updateMe; a row whose PC is not in the field has no job. The movie shows the names, scores and rank texts.</summary>
    [Test, GameData]
    public void TheRankingShowsTheTopThreeAndTheOwnRow()
    {
        var f = new Field { Mode = 5 };                 // one punch keeps offline rows in score order
        f.Offline.Add(3);
        Fill(f, 5, 1, 3);
        var c = Ranking(f);
        var (h, rt) = Load(c);
        Assert.That(rt.Errors, Is.Empty);
        Assert.That(c.MemberRows.Select(r => r["rank"]), Is.EqualTo(new object[] { 1, 2, 3 }));
        var byId = new[] { f.List.At(1), f.List.At(2), f.List.At(3) };
        for (int i = 0; i < 3; i++)
        {
            var row = c.MemberRows[i];
            Assert.That(row["charName"], Is.EqualTo(byId[i].Name));
            Assert.That(row["score"], Is.EqualTo(byId[i].Score));
            Assert.That(row["rankText"], Is.EqualTo(byId[i].HasRank ? (i + 1).ToString() : "-"));
            Assert.That(row.ContainsKey("job"), Is.EqualTo(!f.Offline.Contains(byId[i].CharacterId)), "job only for a PC in the field");
        }
        // the offline row with damage keeps its rank text in the ranking (only the result dialog reads the online flag)
        Assert.That(f.List.RankOf(3), Is.EqualTo(3));
        Assert.That(c.MemberRows[2]["rankText"], Is.EqualTo("3"));
        Assert.That(c.MemberRows[2].ContainsKey("job"), Is.False);
        Assert.That(c.MemberRows[1]["rankText"], Is.EqualTo("-"), "rank 2 without damage");
        Assert.That(c.MeRow["rank"], Is.EqualTo(f.List.RankOf(4)));
        Assert.That(c.MeRow["rankText"], Is.EqualTo("-"), "own row without damage");
        var ctx = h.Child("m_context");
        Assert.That(Text(h, ctx, "m_firstRank.m_current.m_charName.text"), Is.EqualTo(f.List.At(1).Name));
        Assert.That(Text(h, ctx, "m_firstRank.m_current.m_rankText.text"), Is.EqualTo("1"));
        Assert.That(Text(h, ctx, "m_myRank.m_charName.text"), Is.EqualTo(f.List.At(f.List.RankOf(4)).Name));
        Assert.That(Text(h, ctx, "m_myRank.m_rankText.text"), Is.EqualTo("-"));
    }

    /// <summary>The refresh needs a local PC; a ranking of fewer than three rows sends only the rows it has, and an unranked own PC no
    /// updateMe.</summary>
    [Test, GameData]
    public void TheRankingNeedsTheLocalPcAndSkipsMissingRows()
    {
        var f = new Field { Own = null };
        Fill(f, 2, 1);
        var c = Ranking(f);
        Load(c);
        Assert.That(c.MemberRows, Is.Empty);
        Assert.That(c.MeRow, Is.Null);
        f.Own = 9;
        c.Refresh();
        Assert.That(c.MemberRows.Count, Is.EqualTo(2));
        Assert.That(c.MeRow, Is.Null, "own PC without a row");
    }

    /// <summary>Deviation from the client: a rank clip with no row and the own clip of an unranked PC are hidden instead of showing
    /// the movie's default name and score, and come back once the server sends the row.</summary>
    [Test, GameData]
    public void TheRankingHidesTheRowsTheServerDidNotSend()
    {
        var f = new Field { Own = 9 };
        Fill(f, 1, 1);
        var c = Ranking(f);
        var (h, rt) = Load(c);
        Assert.That(rt.Errors, Is.Empty);
        var ctx = h.Child("m_context");
        bool Shown(string clip) => Rt.ToBoolean(h.Get(h.Child(clip, ctx), "visible"));
        Assert.That(Shown("m_firstRank"), Is.True);
        Assert.That(Shown("m_secondRank"), Is.False, "rank 2 not sent");
        Assert.That(Shown("m_thirdRank"), Is.False, "rank 3 not sent");
        Assert.That(Shown("m_myRank"), Is.False, "own PC without a row");
        Fill(f, 3);
        f.List.SetScore(9, 1, 0, 1, 0);
        c.Refresh();
        Assert.That(new[] { "m_firstRank", "m_secondRank", "m_thirdRank", "m_myRank" }.Select(Shown), Is.All.True);
        Assert.That(Text(h, ctx, "m_secondRank.m_current.m_charName.text"), Is.EqualTo(f.List.At(2).Name));
        Assert.That(Text(h, ctx, "m_myRank.m_charName.text"), Is.EqualTo(f.List.At(f.List.RankOf(9)).Name));
        Assert.That(rt.Errors, Is.Empty);
    }

    /// <summary>vfunc_28: the movie's result button (onShowResult) asks for the result dialog; OnClose closes; the ranking is not
    /// closable and has no tween.</summary>
    [Test, GameData]
    public void TheResultButtonAsksForTheResultDialog()
    {
        var f = new Field();
        int asked = 0;
        var c = Ranking(f, () => asked++);
        var (h, rt) = Load(c);
        h.Invoke(h.Entity, "onShowResult", (object)null);
        Assert.That(asked, Is.EqualTo(1));
        Assert.That(rt.Errors, Is.Empty);
        Assert.That(c.NotClosable, Is.True);
        Assert.That(c.OnCallback("OnClose", Array.Empty<object>()), Is.True);
    }

    /// <summary>FUN_141344210 on each mode: an online ranked row at 1 to 10 gets the mode's count (free for all adds the rate per
    /// kill), a ranked row past 10 gets 0, an unranked online row the tenth count, an offline row 0 with "-"; isMe, job, damage and
    /// the reward icon are set. The open (FUN_141344780) sends every rank.</summary>
    [TestCase(2), TestCase(5)]
    [GameData]
    public void TheResultRowsCarryTheRewardCountsOfTheMode(int mode)
    {
        var f = new Field { Mode = mode };
        f.Offline.Add(2);
        var damaged = Enumerable.Range(1, 12).Select(i => (long)i).Where(i => i != 4).ToArray();
        Fill(f, 12, damaged);
        var c = Result(f);
        c.ApplyOwnPvpInfo();
        var (h, rt) = Load(c);
        Assert.That(rt.Errors, Is.Empty);
        var t = tables;
        TestContext.Progress.WriteLine($"pvp constants ({DataSets.Name}): ffa item {t.PvpFfaRewardItem} rate {t.PvpFfaAdditionRewardRate} counts [{string.Join(",", t.PvpFfaRewardCounts)}]; one punch item {t.PvpOnePunchRewardItem} counts [{string.Join(",", t.PvpOnePunchRewardCounts)}]");
        Assert.That(c.Mode, Is.EqualTo(mode));
        Assert.That(c.RewardItem, Is.EqualTo(mode == 5 ? t.PvpOnePunchRewardItem : t.PvpFfaRewardItem));
        Assert.That(c.SentRows.Select(r => r["rank"]), Is.EqualTo(Enumerable.Range(1, 12).Cast<object>()));
        int[] counts = mode == 5 ? t.PvpOnePunchRewardCounts : t.PvpFfaRewardCounts;
        // free for all has counts on both data sets; one punch only where the data sets them (all 0 otherwise, the Define default)
        if (mode == 2) Assert.That(counts.Any(n => n != 0), Is.True, "the data has free for all reward counts");
        string icon = Item.Create(t.Items, c.RewardItem, 1)?.IconPath ?? "";
        foreach (var row in c.SentRows)
        {
            int rank = (int)row["rank"];
            var e = f.List.At(rank);
            int expect = !e.Online ? 0
                : e.HasRank ? (rank <= 10 ? counts[rank - 1] + (mode == 2 ? t.PvpFfaAdditionRewardRate * e.Kill : 0) : 0)
                : counts[9];
            Assert.That(row["rewardCount"], Is.EqualTo(expect), "rank " + rank);
            Assert.That(row["rankText"], Is.EqualTo(e.HasRank && e.Online ? rank.ToString() : "-"), "rank " + rank);
            Assert.That(row["isOffline"], Is.EqualTo(!e.Online));
            Assert.That(row["isMe"], Is.EqualTo(e.CharacterId == 4));
            Assert.That(row["job"], Is.EqualTo(e.Online ? (int)e.CharacterId * 10 : 0));
            Assert.That(row["damage"], Is.EqualTo((double)(long)e.Damage));
            Assert.That(row["rewardIcon"], Is.EqualTo(icon));
        }
        var off = c.SentRows.Single(r => (bool)r["isOffline"]);
        Assert.That(off["rewardCount"], Is.EqualTo(0));
        var unranked = c.SentRows.Single(r => (bool)r["isMe"]);
        Assert.That(unranked["rewardCount"], Is.EqualTo(counts[9]));
        var past10 = c.SentRows.Single(r => (int)r["rank"] == 11);
        Assert.That(f.List.At(11).HasRank, Is.True);
        Assert.That(past10["rewardCount"], Is.EqualTo(0));
        Assert.That(Rt.ToInt32(h.Get(h.Get(h.Child("m_list"), "dataProvider"), "length")), Is.EqualTo(12));
    }

    /// <summary>SetLastResult: a rank above 0 shows the reward line (common 0x401 with the reward item's name and the row's count, not the rank) without
    /// a runtime error for the movie's missing setRewardText; rank 0 hides the line; the rank is kept before the movie loads and shown
    /// by the open.</summary>
    [Test, GameData]
    public void TheLastResultShowsTheRewardLine()
    {
        var f = new Field();
        Fill(f, 3, 1, 2, 3);
        var c = Result(f);
        c.SetLastResult(2);
        var (h, rt) = Load(c);
        Assert.That(rt.Errors, Is.Empty);
        var t = tables;
        string line = ClientFormat.Format(t.Common(PvPResultDialogController.RewardTextId), t.StringTableText(1, c.RewardItem), (int)c.SentRows[1]["rewardCount"]);
        Assert.That(line, Is.Not.Empty);
        Assert.That((int)c.SentRows[1]["rewardCount"], Is.GreaterThan(2));
        Assert.That(c.LastResultText, Is.EqualTo(line));
        var msg = h.Child("m_rewardMessage");
        Assert.That(Rt.ToBoolean(h.Get(msg, "visible")), Is.True);
        Assert.That(Text(h, msg, "m_rewardText.text"), Is.EqualTo(line));
        c.SetLastResult(PvPResultDialogController.RewardRanks + 1);      // no reward: no line that says "x0"
        Assert.That(c.LastResultText, Is.Empty);
        c.SetLastResult(0);
        Assert.That(c.LastResultText, Is.Empty);
        Assert.That(Rt.ToBoolean(h.Get(msg, "visible")), Is.False);
        Assert.That(rt.Errors, Is.Empty);
    }

    /// <summary>FUN_141343c10: the ranks from the lower to the higher of the two that have a row.</summary>
    [Test, GameData]
    public void AMoveUpdatesTheRanksBetweenItsTwoRanks()
    {
        var f = new Field();
        Fill(f, 6, 1, 2, 3, 4, 5, 6);
        var c = Result(f);
        Load(c);
        int before = c.SentRows.Count;
        c.UpdateRows(5, 2);
        Assert.That(c.SentRows.Skip(before).Select(r => r["rank"]), Is.EqualTo(new object[] { 2, 3, 4, 5 }));
        before = c.SentRows.Count;
        c.UpdateRows(0, 9);
        Assert.That(c.SentRows.Skip(before).Select(r => r["rank"]), Is.EqualTo(new object[] { 1, 2, 3, 4, 5, 6 }), "ranks without a row skipped");
    }

    /// <summary>vfunc_67: the close sends Pvp 0x68 only while a last rank is set (0 counts), and the rank goes back to -1; the
    /// movie's close button runs it.</summary>
    [Test, GameData]
    public void TheCloseSendsTheResultSeenOnce()
    {
        var f = new Field();
        var sent = new List<IOutPacket>();
        var c = Result(f, sent);
        var (h, _) = Load(c);
        c.Close();
        Assert.That(sent, Is.Empty, "no last rank");
        (h, _) = Load(c);
        c.SetLastResult(0);
        h.Invoke(h.Entity, "onClose", (object)null);
        Assert.That(sent.Count, Is.EqualTo(1));
        Assert.That(sent[0].Op, Is.EqualTo(Ms2.Net.Outbound.Pvp));
        Assert.That(Bytes(sent[0]), Is.EqualTo(new byte[] { 0x68 }));
        Assert.That(c.LastRank, Is.EqualTo(-1));
        c.Close();
        Assert.That(sent.Count, Is.EqualTo(1));
    }

    /// <summary>FUN_1413440a0: without PvP info the ctor's mode 2 and item 90000006 stay.</summary>
    [Test, GameData]
    public void WithoutPvpInfoTheDefaultsStay()
    {
        Setup();
        var f = new Field();
        var c = new PvPResultDialogController(f.List, tables) { OwnPvpMode = () => null };
        c.ApplyOwnPvpInfo();
        Assert.That((c.Mode, c.RewardItem), Is.EqualTo((2, 90000006)));
    }
}
