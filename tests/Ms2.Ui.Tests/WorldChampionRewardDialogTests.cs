using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Quest;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The world champion season window 0x4f68 (UIWorldChampionRewardDialog, uiworldchampionrewarddialog.cpp) and the
/// prize money box 0x4f46 (UIPrizeMoneyDialog, uiprizemoneydialog.cpp) on their movies (needs MS2_DATA).</summary>
[DataFixture]
public class WorldChampionRewardDialogTests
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

    sealed class Calls
    {
        public readonly List<IOutPacket> Sent = new();
        public readonly List<string> Ok = new(), Notice = new();
        public readonly List<MessageBoxData> YesNo = new();
        public int Opens;
    }

    static WorldChampionRewardDialogController Make(Calls k, int currentField = 0, ushort? level = 50)
    {
        Setup();
        return new WorldChampionRewardDialogController
        {
            Model = new UiModel(tables),
            Send = k.Sent.Add,
            Open = () => k.Opens++,
            LocalLevel = () => level,
            CurrentField = () => currentField,
            MapName = id => "map" + id,
            SystemNotice = k.Notice.Add,
            OkBox = k.Ok.Add,
            ShowBox = k.YesNo.Add,
            QuestionStands = k.YesNo.Contains,
        };
    }

    static WorldChampionSeason Season(byte maxStep, byte step, params uint[] rewards)
        => new(3, 1_700_000_000, 1_700_600_000, maxStep, step, 2000062, rewards);

    static string Common(string key) => tables.Common(key) ?? "";
    static object C(UiHost h, string n, object p = null) => h.Child(n, p) ?? h.FindNamed(n, (p ?? h.Entity) as AsDisplayObject);
    static object Slot(UiHost h, int i) => C(h, "m_stepSlot" + i);
    static object Button(UiHost h, int i) => C(h, "m_levelButton", Slot(h, i));
    static bool Visible(UiHost h, object o) => Rt.ToBoolean(h.Get(o, "visible"));

    /// <summary>The children and functions the window reads are the movie's own, and its item slot class exists.</summary>
    [Test, GameData]
    public void TheMovieHasTheChildrenTheDialogUses()
    {
        var c = Make(new Calls());
        var (h, rt) = Load(c);
        for (int i = 0; i < WorldChampionRewardDialogController.StepsPerPage; i++)
        {
            Assert.That(Slot(h, i), Is.Not.Null, "m_stepSlot" + i);
            Assert.That(Button(h, i), Is.Not.Null, "m_levelButton of " + i);
            Assert.That(h.Has(Slot(h, i), "gotoAndStop"), Is.True);
        }
        foreach (var n in new[] { "m_prevPage", "m_nextPage", "m_moveFieldButton", "m_rewardTitle", "m_rewardItemArea", "m_curSeason", "m_clearIcon", "m_closeButton" })
            Assert.That(C(h, n), Is.Not.Null, n);
        Assert.That(h.RT.GetClass("export_slot"), Is.Not.Null, "export_slot");
        Assert.That(rt.Errors, Is.Empty);
    }

    /// <summary>Mode 8 while closed keeps the season and opens the window; the load shows the season's steps on the current
    /// step's page, the current step selected, the frames finish/process/hold around it, and the steps past the last hidden.</summary>
    [Test, GameData]
    public void ASeasonOpensTheWindowAndTheLoadShowsItsSteps()
    {
        var k = new Calls();
        var c = Make(k);
        c.OnPacket(Season(12, 4, 1, 2, 3));
        Assert.That(k.Opens, Is.EqualTo(1));
        Assert.That((c.Season, c.MaxStep, c.Step, c.Selected, c.Page, c.MaxPage), Is.EqualTo((3u, (byte)12, (byte)4, (byte)4, (byte)0, (byte)1)));
        var (h, rt) = Load(c);
        Assert.That(c.IsLoaded, Is.True);
        for (int i = 0; i < 10; i++)
        {
            Assert.That(Visible(h, Slot(h, i)), Is.True, "slot " + i);
            Assert.That(Rt.ToBoolean(h.Get(Button(h, i), "selected")), Is.EqualTo(i == 3), "selected " + i);
            Assert.That((string)h.Get(Button(h, i), "label"), Is.EqualTo(ClientFormat.Format(Common("s_world_champion_step_button"), i + 1)));
        }
        Assert.That(c.StepFrame(3), Is.EqualTo("finish"));
        Assert.That(c.StepFrame(4), Is.EqualTo("process"));
        Assert.That(c.StepFrame(5), Is.EqualTo("hold"));
        if (Common("s_world_champion_season_info") != "")
            Assert.That((string)h.Get(C(h, "m_curSeason"), "htmlText"), Is.Not.Empty);

        // the next page: steps 11 and 12, the rest hidden; past the last page nothing moves
        h.Invoke(C(h, "m_nextPage"), "dispatchEvent", h.RT.Construct(h.RT.GetClass("scaleform.clik.events.ButtonEvent"), new object[] { "buttonClick" }));
        Assert.That(c.Page, Is.EqualTo(1));
        Assert.That(Visible(h, Slot(h, 0)) && Visible(h, Slot(h, 1)), Is.True);
        Assert.That(Visible(h, Slot(h, 2)), Is.False);
        c.OnNextPageClick();
        Assert.That(c.Page, Is.EqualTo(1));
        c.OnPrevPageClick();
        c.OnPrevPageClick();
        Assert.That(c.Page, Is.EqualTo(0));
        Assert.That(rt.Errors, Is.Empty);
    }

    /// <summary>A step click selects page * 10 + its index; a step past the reward ids shows the clear title and icon with the
    /// item area hidden.</summary>
    [Test, GameData]
    public void AStepPastTheRewardsShowsTheClearState()
    {
        var k = new Calls();
        var c = Make(k);
        c.OnPacket(Season(5, 1, 1, 2));
        var (h, rt) = Load(c);
        h.Invoke(Button(h, 4), "dispatchEvent", h.RT.Construct(h.RT.GetClass("scaleform.clik.events.ButtonEvent"), new object[] { "buttonClick" }));
        Assert.That(c.Selected, Is.EqualTo(5));
        Assert.That((string)h.Get(C(h, "m_rewardTitle"), "text"), Is.EqualTo(Common("s_world_champion_clear_title")));
        Assert.That(Visible(h, C(h, "m_rewardItemArea")), Is.False);
        Assert.That(Visible(h, C(h, "m_clearIcon")), Is.True);
        c.OnStepClick(2);
        Assert.That((string)h.Get(C(h, "m_rewardTitle"), "text"), Is.EqualTo(ClientFormat.Format(Common("s_world_champion_reward_title"), 2)));
        Assert.That(Visible(h, C(h, "m_rewardItemArea")), Is.True);
        Assert.That(Visible(h, C(h, "m_clearIcon")), Is.False);
        Assert.That(rt.Errors, Is.Empty);
    }

    /// <summary>The selected step's reward items fill export_slot slots in the area, 70 apart.</summary>
    [Test, GameData]
    public void TheStepRewardFillsTheItemSlots()
    {
        Setup();
        uint id = 0;
        int count = 0;
        // the season reward rows (rewardcontent ids 20000001..), else any id with items
        foreach (uint candidate in Enumerable.Range(20000001, 16).Select(x => (uint)x))
        {
            var r = new Ms2.Quest.QuestRewards.RewardResult();
            if (tables.RewardContents?.GetReward(candidate, 50, r) == true && r.Items.Count > 0) { id = candidate; count = r.Items.Count; break; }
        }
        // GMS2 keeps the season rows for locale KR only: any reward id whose items need no percent roll
        if (id == 0 && tables.RewardContents is { } all)
            foreach (uint candidate in all.RewardIds.OrderBy(x => x))
            {
                var r = new Ms2.Quest.QuestRewards.RewardResult();
                if (all.GetReward(candidate, 50, r) && r.Items.Count > 0 && r.Items.All(x => x.Prob == 0)) { id = candidate; count = r.Items.Count; break; }
            }
        Assert.That(id, Is.Not.Zero, "a reward row with items in this data");
        var k = new Calls();
        var c = Make(k);
        c.OnPacket(Season(3, 1, id));
        var (h, rt) = Load(c);
        Assert.That(c.ItemSlots.Count, Is.EqualTo(count));
        for (int i = 0; i < count; i++)
        {
            Assert.That(Rt.ToNumber(h.Get(c.ItemSlots[i], "x")), Is.EqualTo(i * WorldChampionRewardDialogController.SlotStep));
            Assert.That(Visible(h, c.ItemSlots[i]), Is.True);
        }
        Assert.That(rt.Errors, Is.Empty);
    }

    /// <summary>The move button: on the season's field the OK box; elsewhere the yes/no box naming the field, yes sending mode 9
    /// and no sending nothing.</summary>
    [Test, GameData]
    public void TheMoveButtonAsksAndSendsModeNine()
    {
        var k = new Calls();
        var c = Make(k, currentField: 2000062);
        c.OnPacket(Season(3, 1));
        var (h, _) = Load(c);
        h.Invoke(C(h, "m_moveFieldButton"), "dispatchEvent", h.RT.Construct(h.RT.GetClass("scaleform.clik.events.ButtonEvent"), new object[] { "buttonClick" }));
        Assert.That(k.Ok, Is.EqualTo(new[] { Common("s_world_champion_msg_current_field") }));
        Assert.That(k.YesNo, Is.Empty);

        var k2 = new Calls();
        var c2 = Make(k2, currentField: 1);
        c2.OnPacket(Season(3, 1));
        Load(c2);
        c2.OnMoveFieldClick();
        Assert.That(k2.YesNo.Count, Is.EqualTo(1));
        Assert.That(k2.YesNo[0].Msg, Is.EqualTo(ClientFormat.Format(Common("s_world_champion_msg_move_field"), "map2000062")));
        c2.OnMoveFieldClick();
        Assert.That(k2.YesNo.Count, Is.EqualTo(1), "a second press while the question stands");
        k2.YesNo[0].InvokeCallback(1, k2.YesNo[0]);
        Assert.That(k2.Sent, Is.Empty);
        c2.OnMoveFieldClick();
        Assert.That(k2.YesNo.Count, Is.EqualTo(2), "asked again after a no");
        k2.YesNo.RemoveAt(1);   // a map change drops the box unanswered
        c2.OnMoveFieldClick();
        Assert.That(k2.YesNo.Count, Is.EqualTo(2), "asked again after a dropped question");
        k2.YesNo[1].InvokeCallback(0, k2.YesNo[1]);
        k2.YesNo[1].InvokeCallback(0, k2.YesNo[1]);
        Assert.That(k2.Sent.Cast<WorldChampionRequest>().Select(x => x.Mode), Is.EqualTo(new byte[] { WorldChampionRequest.Move }));
    }

    /// <summary>SendWorldChampionMode8: closed it sends mode 8, open it closes; modes 10 and 11 give the next season box and the
    /// no season notice.</summary>
    [Test, GameData]
    public void TheMenuEntryTogglesAndTheOtherModesTellThePlayer()
    {
        var k = new Calls();
        var c = Make(k);
        c.SendMode8();
        Assert.That(k.Sent.Cast<WorldChampionRequest>().Select(x => x.Mode), Is.EqualTo(new byte[] { WorldChampionRequest.Open }));
        c.OnPacket(Season(3, 1));
        var (h, _) = Load(c);
        c.SendMode8();
        for (int i = 0; i < 600 && !c.IsClosed; i++) h.Player.Tick();   // the close tween (SetTweenEnabled(1))
        Assert.That(c.IsLoaded, Is.False);
        Assert.That(k.Sent.Count, Is.EqualTo(1));

        c.OnPacket(new WorldChampionNextSeason(1_700_000_000));
        Assert.That(k.Ok.Count, Is.EqualTo(1));
        if (Common("s_world_champion_msg_next_season") != "") Assert.That(k.Ok[0], Is.Not.Empty);
        c.OnPacket(new WorldChampionOther(WorldChampionMessage.NoSeasonMode));
        Assert.That(k.Notice, Is.EqualTo(new[] { Common("s_world_champion_msg_not_found_season") }));
    }

    /// <summary>The prize money box: setPrizeMoney is the movie's; the amounts set before the load show at the load as grouped
    /// numbers, and a later set updates them.</summary>
    [Test, GameData]
    public void ThePrizeMoneyBoxShowsBothAmounts()
    {
        var c = new PrizeMoneyDialogController();
        c.SetPrizeMoney(1234567, 89000);
        var (h, rt) = Load(c);
        Assert.That(h.Has(h.Entity, "setPrizeMoney"), Is.True);
        var panel = C(h, "m_panel");
        Assert.That(panel, Is.Not.Null);
        object total = C(h, "m_prizeMoneyTotal", panel), each = C(h, "m_prizeMoneyPerWinner", panel);
        Assert.That((string)h.Get(total, "text"), Is.EqualTo(AchieveTexts.Group(1234567)));
        Assert.That((string)h.Get(each, "text"), Is.EqualTo(AchieveTexts.Group(89000)));
        c.SetPrizeMoney(10, 5);
        Assert.That((string)h.Get(total, "text"), Is.EqualTo(AchieveTexts.Group(10)));
        Assert.That((string)h.Get(each, "text"), Is.EqualTo(AchieveTexts.Group(5)));
        Assert.That(rt.Errors, Is.Empty);
    }
}
