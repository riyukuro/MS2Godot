using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Quest;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>UIRankPvPDialog (uirankpvpdialog.cpp, 0x4f04) on its movie on each data set, and the rank duel modes of
/// CPvpRankDuelComponent::OnMessage (pvprankduelcomponent.cpp:234-423) that reach it through <see cref="PvpFieldDialogs.OnRankDuel"/>:
/// the pages and rows of the open, the gauge and texts over every grade of pvpRankingDuelMode.xml, the history rows, the register /
/// unregister refusals and sends, the observe option, the grade button, the grade tooltip, and the match, fail and observe boxes.</summary>
[DataFixture]
public class RankDuelLobbyTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static readonly PerDataSet<GameTables> tablesBySet = new();
    static RankingArenaDataTable grades { get => gradesBySet.Value; set => gradesBySet.Value = value; }
    static readonly PerDataSet<RankingArenaDataTable> gradesBySet = new();

    static void Setup()
    {
        var d = DataSets.Dir();
        packs ??= TestData.Packs(d);
        src ??= TestData.Movies(packs);
        tables ??= GameTables.Shared(packs, "en");
        grades ??= new RankingArenaDataTable(packs);
    }

    sealed class Env
    {
        public RankPvPDialogController C;
        public PvpManager Pvp;
        public Runtime Run;
        public readonly List<IOutPacket> Sent = new();
        public readonly List<MessageBoxData> Boxes = new();
        public readonly List<string> Notices = new(), Web = new();
        public readonly List<int> Shop = new(), Ranking = new();
        public readonly HashSet<int> Features = new() { 8, 0x12, 0x25 };
        public bool HasPc = true, Buff, Dead, Observe;
        public int Level = 60, Saves;
        public string Locale = "KR";
        public uint Now = 10_000;
        public object Child(string name) => C.Host.Child(name);
        public object Page(string page, string name) => C.Host.Child(name, Child(page));
        public object Get(object o, string member) => C.Host.Get(o, member);
        public bool Visible(object o) => Rt.ToBoolean(Get(o, "visible"));
        public string Text(object o) => Rt.ToString(Get(o, "text"));
        public void Click(object o) => C.Host.Invoke(o, "dispatchEvent",
            C.Host.RT.Construct(C.Host.RT.GetClass("scaleform.clik.events.ButtonEvent"), new object[] { "buttonClick" }));
    }

    static Env Open(Action<Env> before = null)
    {
        Setup();
        var t = tables;
        var e = new Env();
        var pvp = e.Pvp = new PvpManager(new PvpRankingList());
        pvp.RankDuel.Grades = () => grades;
        pvp.RankDuel.Send = e.Sent.Add;
        pvp.RankDuel.TickMs = () => e.Now;
        before?.Invoke(e);
        var c = e.C = new RankPvPDialogController(pvp)
        {
            Common = id => t.Common(id),
            CommonByKey = key => t.Common(key),
            ShowBox = e.Boxes.Add,
            Notice = e.Notices.Add,
            HasOwnPc = () => e.HasPc,
            HasPenaltyBuff = () => e.Buff,
            OwnLevel = () => e.Level,
            OwnDead = () => e.HasPc ? e.Dead : null,
            FeatureEnabled = e.Features.Contains,
            Locale = () => e.Locale,
            ObserveFlag = () => e.Observe,
            SetObserveFlag = on => { e.Observe = on; e.Saves++; },
            ToggleShopTab = e.Shop.Add,
            OpenRanking = e.Ranking.Add,
            NavigateWeb = e.Web.Add,
        };
        var (rt, p) = src.Open(c.Movie, r => r.Budget = 20_000_000, c.Libraries);
        p.StageW = 1920; p.StageH = 1080;
        e.Run = rt;
        var h = new UiHost(p, c, new UiModel(t)) { ClientStageW = 1920, ClientStageH = 1080 };
        Assert.That(h.Load(), Is.True, c.Movie + " load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 3; i++) p.Tick();
        return e;
    }

    static byte Mode(IOutPacket p) => ((PvpRequest)p).Mode;
    static string Fmt(string key, params object[] args) => ClientFormat.Format(tables.Common(key), args);

    /// <summary>OnLoadComplete (@0x140f92120): the register page and its menu selected, register shown and unregister hidden, the web
    /// guide hidden, the twelve history rows by job group stacked from row 1 by the row 1 to row 10 step, the observe check box by the
    /// option, the gauge width kept.</summary>
    [Test, GameData]
    public void TheOpenShowsTheRegisterPageAndStacksTheRows()
    {
        var e = Open(x => x.Observe = true);
        var c = e.C;
        Assert.That(e.Run.Errors, Is.Empty);
        Assert.That(c.FindEntity(), Is.Not.Null, "the PvpRankDialog movie clip");
        Assert.That((e.Visible(e.Child("m_registerPage")), e.Visible(e.Child("m_statisticsPage"))), Is.EqualTo((true, false)));
        Assert.That((Rt.ToBoolean(e.Get(e.Child("m_registMenu"), "selected")), Rt.ToBoolean(e.Get(e.Child("m_statisticsMenu"), "selected"))),
            Is.EqualTo((true, false)));
        Assert.That(e.Visible(e.Child("m_webGuideButton")), Is.False);
        Assert.That((e.Visible(e.Page("m_registerPage", "m_register")), e.Visible(e.Page("m_registerPage", "m_unregister"))), Is.EqualTo((true, false)));
        Assert.That(Rt.ToBoolean(e.Get(e.Page("m_registerPage", "m_observeCheck"), "selected")), Is.True, "the observe option");
        Assert.That(c.GaugeWidth, Is.GreaterThan(0));
        Assert.That(c.HistoryRows.Keys, Is.EqualTo(RankPvPDialogController.HistoryKeys));
        var ys = c.HistoryRows.Values.Select(r => Rt.ToNumber(e.Get(r, "y"))).ToArray();
        TestContext.Out.WriteLine($"{DataSets.Name}: gauge width {c.GaugeWidth}, rows y {string.Join(" ", ys)}");
        double step = ys[1] - ys[0];
        Assert.That(step, Is.GreaterThan(0));
        for (int i = 1; i < ys.Length; i++) Assert.That(ys[i] - ys[i - 1], Is.EqualTo(step), "row " + RankPvPDialogController.HistoryKeys[i]);
        e.C.SelectTab(1);
        Assert.That((e.Visible(e.Child("m_registerPage")), e.Visible(e.Child("m_statisticsPage"))), Is.EqualTo((false, true)));
        e.Click(e.Child("m_registMenu"));
        Assert.That(e.Visible(e.Child("m_registerPage")), Is.True, "the menu button's click");
    }

    /// <summary>Outside the KR locale row 1 hides, and rows 90 / 100 / 110 hide without features 8 / 0x12 / 0x25; the visible rows
    /// close up from row 1's place.</summary>
    [Test, GameData]
    public void TheLocaleAndFeaturesHideRowsAndTheRestCloseUp()
    {
        var all = Open();
        double y1 = Rt.ToNumber(all.Get(all.C.HistoryRows[1], "y")), y10 = Rt.ToNumber(all.Get(all.C.HistoryRows[10], "y"));
        var e = Open(x => { x.Locale = "NA"; x.Features.Remove(0x12); });
        var rows = e.C.HistoryRows;
        Assert.That((e.Visible(rows[1]), e.Visible(rows[100]), e.Visible(rows[90]), e.Visible(rows[110])), Is.EqualTo((false, false, true, true)));
        int step = (int)(y10 - y1);
        var shown = rows.Where(r => e.Visible(r.Value)).Select(r => r.Key).ToArray();
        Assert.That(shown, Is.EqualTo(new[] { 10, 20, 30, 40, 50, 60, 70, 80, 90, 110 }));
        for (int i = 0; i < shown.Length; i++)
            Assert.That(Rt.ToNumber(e.Get(rows[shown[i]], "y")), Is.EqualTo((int)y1 + i * step), "row " + shown[i]);
    }

    /// <summary>UpdateOwnRecord (@0x140f94490) over every grade of pvpRankingDuelMode.xml: at each grade's rating the mark goes to
    /// "_{grade}", the text is "{gauge} / {weeklyRewardMax}" (red over the max), the gauge width is the kept width times the share,
    /// capped; the rating, best rating and season wins by their strings.</summary>
    [Test, GameData]
    public void TheOwnRecordFollowsEveryGradeOfTheTable()
    {
        var e = Open();
        Assert.That(grades.Loaded, Is.True, RankingArenaDataTable.File);
        var page = "m_registerPage";
        var seen = new List<string>();
        for (int i = 1; i < 8; i++)
        {
            var g = grades.GetGrade(i);
            Assert.That(g.Id, Is.EqualTo(i), "grade row " + i);
            foreach (int gauge in new[] { 0, g.WeeklyRewardMax / 2, g.WeeklyRewardMax + 1 })
            {
                e.Pvp.Apply(new PvpRankDuelOwnRecord(0, g.GradeRating, g.GradeRating + 5, gauge));
                e.C.UpdateOwnRecord();
                Assert.That(e.Run.Errors, Is.Empty);
                Assert.That(e.Get(e.Page(page, "m_rankMark"), "currentLabel"), Is.EqualTo("_" + i), $"grade {i} mark");
                Assert.That(e.Text(e.Page(page, "m_rewardText")), Is.EqualTo($"{gauge} / {g.WeeklyRewardMax}"));
                Assert.That(Rt.ToNumber(e.Get(e.Page(page, "m_rewardText"), "textColor")), Is.EqualTo(gauge > g.WeeklyRewardMax ? 0xc00000 : 0));
                int width = RankPvPDialogController.GaugeWidthOf(e.C.GaugeWidth, gauge, g.WeeklyRewardMax);
                Assert.That(width, Is.LessThanOrEqualTo(e.C.GaugeWidth));
                if (g.WeeklyRewardMax > 0) Assert.That(Rt.ToNumber(e.Get(e.Page(page, "m_gauge"), "width")), Is.EqualTo(width).Within(0.05));
                Assert.That(e.Text(e.Page(page, "m_rating")), Is.EqualTo(Fmt("s_rank_duel_ui_rating", g.GradeRating)));
                Assert.That(e.Text(e.Page(page, "m_seasonBestRating")), Is.EqualTo(Fmt("s_rank_duel_ui_rating", g.GradeRating + 5)));
            }
            seen.Add($"{i}:{g.GradeRating}/{g.WeeklyRewardMax}");
        }
        TestContext.Out.WriteLine($"{DataSets.Name}: grades {string.Join(" ", seen)}");
    }

    /// <summary>The gauge width's float arithmetic: truncated, capped at the width; a zero max gives int.MinValue.</summary>
    [Test]
    public void TheGaugeWidthIsTruncatedAndCapped()
    {
        Assert.That(RankPvPDialogController.GaugeWidthOf(200, 1, 3), Is.EqualTo(66));
        Assert.That(RankPvPDialogController.GaugeWidthOf(200, 5, 3), Is.EqualTo(200));
        Assert.That(RankPvPDialogController.GaugeWidthOf(200, 0, 0), Is.EqualTo(int.MinValue));
        Assert.That(RankPvPDialogController.GaugeWidthOf(200, 4, 0), Is.EqualTo(int.MinValue));
    }

    /// <summary>UpdateHistoryRows (@0x140f94840): the total line, each row's job icon and name, "-" for a group without games, the
    /// win count and the rate coloured 0xa2ed at 60 and over and 0xc00000 at 40 and under.</summary>
    [Test, GameData]
    public void TheHistoryRowsShowTheRecordsAndRates()
    {
        var e = Open();
        e.Pvp.Apply(new PvpRankDuelRecords(new[] { new PvpDuelRecord(10, 3, 1), new PvpDuelRecord(20, 1, 3), new PvpDuelRecord(30, 2, 2) }));
        e.C.UpdateHistoryRows();
        Assert.That(e.Run.Errors, Is.Empty);
        Assert.That(e.Text(e.Page("m_statisticsPage", "m_totalHistory")), Is.EqualTo(Fmt("s_rank_duel_ui_total_history", 12, 6, 6)));
        var h = e.C.Host;
        string RowText(int key, string name) => e.Text(h.Child(name, e.C.HistoryRows[key]));
        int RowColor(int key) => (int)Rt.ToNumber(e.Get(h.Child("winRate", e.C.HistoryRows[key]), "textColor"));
        Assert.That((RowText(10, "winCount"), RowText(10, "winRate"), RowColor(10)),
            Is.EqualTo((Fmt("s_rank_duel_ui_win_count", 3), Fmt("s_rank_duel_ui_win_rate", 75), 0xa2ed)));
        Assert.That((RowText(20, "winRate"), RowColor(20)), Is.EqualTo((Fmt("s_rank_duel_ui_win_rate", 25), 0xc00000)));
        Assert.That((RowText(30, "winRate"), RowColor(30)), Is.EqualTo((Fmt("s_rank_duel_ui_win_rate", 50), 0)));
        Assert.That((RowText(40, "winCount"), RowText(40, "winRate")), Is.EqualTo(("-", "-")));
        foreach (int key in RankPvPDialogController.HistoryKeys)
        {
            Assert.That(RowText(key, "jobName"), Is.EqualTo(tables.StringTableText(0x4d, key)), "job " + key);
            Assert.That(e.Get(h.Child("jobIcon", e.C.HistoryRows[key]), "currentLabel"),
                Is.EqualTo("_" + tables.Skills.Jobs.GetSubJob1(key)), "job icon " + key);
        }
    }

    /// <summary>FUN_140f95750 (@0x140f95750) and SendPVPMode15 (@0x140f95460): registered: box 0x428; no PC: nothing; the penalty
    /// buff: 0x429; under level 50: 0x42a; else Pvp 0xe once a second. Unregister needs state 1.</summary>
    [Test, GameData]
    public void RegisterRefusesThenSendsAndUnregisterNeedsTheRegistration()
    {
        var e = Open();
        string Box(int id) => tables.Common(id);
        e.Pvp.Apply(new PvpRankDuelRegistered());
        Assert.That(e.C.Register(), Is.False);
        e.Pvp.Apply(new PvpRankDuelUnregistered());
        e.HasPc = false;
        Assert.That(e.C.Register(), Is.False);
        e.HasPc = true; e.Buff = true;
        Assert.That(e.C.Register(), Is.False);
        e.Buff = false; e.Level = 49;
        Assert.That(e.C.Register(), Is.False);
        e.Level = 50;
        e.C.OnUnregister();
        Assert.That(e.Boxes.Select(b => b.Msg), Is.EqualTo(new[] { Box(0x428), Box(0x429), Box(0x42a), Box(0x428) }));
        Assert.That(e.Sent, Is.Empty);
        e.Click(e.Page("m_registerPage", "m_register"));
        Assert.That(e.Sent.Select(Mode), Is.EqualTo(new byte[] { 0xe }), "the register button's click");
        e.Pvp.Apply(new PvpRankDuelRegistered());
        e.Click(e.Page("m_registerPage", "m_unregister"));
        Assert.That(e.Sent.Select(Mode), Is.EqualTo(new byte[] { 0xe, 0xf }));
    }

    /// <summary>FUN_140f95260: with the observe option on the register click asks first (type 1, rankArenaRegister); its yes registers
    /// and closes the box.</summary>
    [Test, GameData]
    public void RegisterWhileObservingAsksFirst()
    {
        var e = Open(x => x.Observe = true);
        e.C.OnRegister();
        Assert.That(e.Sent, Is.Empty);
        var box = e.Boxes.Single();
        Assert.That((box.Type, box.Msg, box.Extra, box.Listener, box.NoInputBlock, box.Modaless, box.EnterAllowed),
            Is.EqualTo((1, tables.Common("s_rank_duel_ui_regist_on_observe"), "rankArenaRegister", (IMessageBoxListener)e.C, true, true, false)));
        Assert.That(e.C.OnMessageBox(null, 1, "rankArenaRegister"), Is.False, "no");
        Assert.That(e.C.OnMessageBox(null, 0, "rankArenaRegister"), Is.True);
        Assert.That(e.Sent.Select(Mode), Is.EqualTo(new byte[] { 0xe }));
    }

    /// <summary>OnMessage (@0x140f93ec0): the join or observe yes asks RequestCancelMatch; a dead or missing PC gets the cant_move
    /// notice and the box stays (not handled); the join box's timer also sends.</summary>
    [Test, GameData]
    public void TheJoinAnswerNeedsALivingPc()
    {
        var e = Open();
        e.Dead = true;
        Assert.That(e.C.OnMessageBox(null, 0, "rankArenaJoin"), Is.False);
        Assert.That(e.Notices, Is.EqualTo(new[] { tables.Common(0x279), tables.Common("s_rank_duel_ui_error_cant_move") }));
        e.Dead = false;
        Assert.That(e.C.OnMessageBox(null, 0, "rankArenaObserve"), Is.True);
        Assert.That(e.Sent.Select(Mode), Is.EqualTo(new byte[] { 0x10 }));
        e.Now += 1000;
        e.C.OnTimerComplete(null, "rankArenaObserve");
        Assert.That(e.Sent.Count, Is.EqualTo(1), "the observe box's timer only closes it");
        e.C.OnTimerComplete(null, "rankArenaJoin");
        Assert.That(e.Sent.Select(Mode), Is.EqualTo(new byte[] { 0x10, 0x10 }));
    }

    /// <summary>FUN_140f95630: the check box's state into the option (saved), the notify box when on; FUN_140f95550: the ranking
    /// dialog (category 4) with feature 0x3f, else the rank page with 0x3b; FUN_140f95220: shop tab 3.</summary>
    [Test, GameData]
    public void TheObserveCheckGradeAndShopButtons()
    {
        var e = Open();
        var check = e.Page("m_registerPage", "m_observeCheck");
        e.C.Host.Set(check, "selected", true);
        e.Click(check);
        Assert.That((e.Observe, e.Saves), Is.EqualTo((true, 1)));
        Assert.That(e.Boxes.Single().Msg, Is.EqualTo(tables.Common("s_rank_duel_ui_observe_notify")));
        e.C.Host.Set(check, "selected", false);
        e.Click(check);
        Assert.That((e.Observe, e.Saves, e.Boxes.Count), Is.EqualTo((false, 2, 1)));
        e.Click(e.Page("m_registerPage", "m_showGrade"));
        Assert.That((e.Ranking.Count, e.Web.Count), Is.EqualTo((0, 0)), "neither feature");
        e.Features.Add(0x3b);
        e.Click(e.Page("m_registerPage", "m_showGrade"));
        e.Features.Add(0x3f);
        e.Click(e.Page("m_registerPage", "m_showGrade"));
        Assert.That((e.Web.Single(), e.Ranking.Single()), Is.EqualTo(("maview:/Rank/PVP", 4)));
        e.Click(e.Child("m_shopButton"));
        Assert.That(e.Shop, Is.EqualTo(new[] { 3 }));
    }

    /// <summary>getTooltip "gradeTooltip" (@0x140f94120): the champion ship tooltip, align 7, every grade's name and rating.</summary>
    [Test, GameData]
    public void TheGradeTooltipListsEveryGrade()
    {
        var e = Open();
        var t = e.C.GetTooltip(new object[] { "gradeTooltip" });
        Assert.That(t["tooltip"], Is.EqualTo("guild_champion_ship_tooltip"));
        Assert.That(t["tooltipAlign"], Is.EqualTo(7));
        for (int i = 1; i < 8; i++)
        {
            Assert.That(t["rankName" + i], Is.EqualTo(tables.StringTableText(0x22, i)).And.Not.Empty, "grade " + i);
            Assert.That(t["score" + i], Is.EqualTo(ClientFormat.Format(tables.Common(0x3f7), grades.GetGrade(i).GradeRating)));
        }
        Assert.That(e.C.GetTooltip(new object[] { "other" }), Is.Null);
    }

    static (PvpFieldDialogs d, List<string> sounds) Dialogs(Env e)
    {
        var sounds = new List<string>();
        var d = new PvpFieldDialogs(e.Pvp)
        {
            Common = id => tables.Common(id),
            CommonByKey = key => tables.Common(key),
            ShowBox = e.Boxes.Add,
            Sound = sounds.Add,
            RankDuelDialog = () => e.C,
            ObserveFlag = () => e.Observe,
        };
        return (d, sounds);
    }

    /// <summary>OnMessage 0xe / 0xf / 0x16 / 0x17 (pvprankduelcomponent.cpp:236-256, 290-322): the lobby's buttons, record and rows
    /// follow the state and records; 0xe plays guildBattle_Apply.</summary>
    [Test, GameData]
    public void TheRegistrationAndRecordModesRefreshTheLobby()
    {
        var e = Open();
        var (d, sounds) = Dialogs(e);
        var reg = e.Page("m_registerPage", "m_register");
        var unreg = e.Page("m_registerPage", "m_unregister");
        foreach (var m in new PvpMessage[] { new PvpRankDuelRegistered() }) { e.Pvp.Apply(m); d.OnRankDuel(m); }
        Assert.That((e.Visible(reg), e.Visible(unreg), sounds.Single()), Is.EqualTo((false, true, "guildBattle_Apply")));
        var un = new PvpRankDuelUnregistered();
        e.Pvp.Apply(un); d.OnRankDuel(un);
        Assert.That((e.Visible(reg), e.Visible(unreg)), Is.EqualTo((true, false)));
        var own = new PvpRankDuelOwnRecord(0, 1234, 1500, 7);
        e.Pvp.Apply(own); d.OnRankDuel(own);
        Assert.That(e.Text(e.Page("m_registerPage", "m_rating")), Is.EqualTo(Fmt("s_rank_duel_ui_rating", 1234)));
        var recs = new PvpRankDuelRecords(new[] { new PvpDuelRecord(10, 4, 0) });
        e.Pvp.Apply(recs); d.OnRankDuel(recs);
        Assert.That(e.Text(e.Page("m_registerPage", "m_seasonWinCount")), Is.EqualTo(Fmt("s_rank_duel_ui_win_count", 4)));
        Assert.That(e.Text(e.C.Host.Child("winRate", e.C.HistoryRows[10])), Is.EqualTo(Fmt("s_rank_duel_ui_win_rate", 100)));
    }

    /// <summary>OnMessage 0x10 (:257-289): matched with the lobby open shows the join box (type 0, the lobby listening, rankArenaJoin,
    /// 15 seconds of common 0x2b8, no input block, modaless, Enter and Escape not answering it, the one immediately-join button) and
    /// plays MatchingSuccess; without the lobby only the sound; failed shows matching_fail and plays MatchingFail.</summary>
    [Test, GameData]
    public void TheMatchShowsTheJoinBoxOnlyWithTheLobbyOpen()
    {
        var e = Open();
        var (d, sounds) = Dialogs(e);
        var m = new PvpRankDuelMatch(true);
        e.Pvp.Apply(m); d.OnRankDuel(m);
        var box = e.Boxes.Single();
        Assert.That((box.Type, box.Msg, box.Extra, box.Listener, box.Btn0, box.Btn1),
            Is.EqualTo((0, tables.Common("s_rank_duel_matching_complete"), "rankArenaJoin", (IMessageBoxListener)e.C, tables.Common("s_rank_duel_immediately_join"), "")));
        Assert.That((box.HasTimer, box.Timer.Sec, box.NoInputBlock, box.Modaless, box.EnterAllowed, box.NoEscape), Is.EqualTo((true, 15, true, true, false, true)));
        Assert.That(e.Visible(e.Page("m_registerPage", "m_register")), Is.True, "matched (state 2) shows register");
        Assert.That(d.LastRankDuelBox, Is.SameAs(box));
        d.RankDuelDialog = () => null;
        d.OnRankDuel(m);
        Assert.That(e.Boxes.Count, Is.EqualTo(1), "no lobby, no box");
        var fail = new PvpRankDuelMatch(false);
        e.Pvp.Apply(fail); d.OnRankDuel(fail);
        Assert.That(e.Boxes.Last().Msg, Is.EqualTo(tables.Common("s_rank_duel_matching_fail")));
        Assert.That(sounds, Is.EqualTo(new[] { "guildBattle_MatchingSuccess", "guildBattle_MatchingSuccess", "guildBattle_MatchingFail" }));
    }

    /// <summary>OnMessage 0x19 (:323-342): only while idle, with the observe option and the lobby open: the observe box (type 1,
    /// rankArenaObserve, 15 seconds, no input block, modaless, Enter not answering it).</summary>
    [Test, GameData]
    public void TheObserveOfferNeedsIdleTheOptionAndTheLobby()
    {
        var e = Open();
        var (d, _) = Dialogs(e);
        var m = new PvpRankDuelObserve();
        d.OnRankDuel(m);
        Assert.That(e.Boxes, Is.Empty, "option off");
        e.Observe = true;
        e.Pvp.Apply(new PvpRankDuelRegistered());
        d.OnRankDuel(m);
        Assert.That(e.Boxes, Is.Empty, "registered");
        e.Pvp.Apply(new PvpRankDuelUnregistered());
        d.RankDuelDialog = () => null;
        d.OnRankDuel(m);
        Assert.That(e.Boxes, Is.Empty, "no lobby");
        d.RankDuelDialog = () => e.C;
        d.OnRankDuel(m);
        var box = e.Boxes.Single();
        Assert.That((box.Type, box.Msg, box.Extra, box.Listener, box.HasTimer, box.Timer.Sec, box.NoInputBlock, box.Modaless, box.EnterAllowed, box.NoEscape),
            Is.EqualTo((1, tables.Common("s_rank_duel_matching_complete_to_observe"), "rankArenaObserve", (IMessageBoxListener)e.C, true, 15, true, true, false, false)));
    }
}
