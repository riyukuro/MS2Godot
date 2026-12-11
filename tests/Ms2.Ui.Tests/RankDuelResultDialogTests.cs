using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Quest;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>UIPvPRankDuelResultDialog (uipvprankduelresultdialog.cpp, 0x4f05) on its movie on each data set, and Pvp 0x12 through
/// <see cref="PvpFieldDialogs.OnRankDuel"/> (pvprankduelcomponent.cpp:280-286): both sides by the winner and the own side, the rating
/// line forms, the own reward line and icon, the profiles of field PCs only, the result kept until the load, and the close's Pvp 0x68.</summary>
[DataFixture]
public class RankDuelResultDialogTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static readonly PerDataSet<GameTables> tablesBySet = new();

    const long Me = 1001, Other = 2002;
    const uint Gold = 16765440, White = 16777215;

    static void Setup()
    {
        packs ??= TestData.Packs(DataSets.Dir());
        src ??= TestData.Movies(packs);
        tables ??= GameTables.Shared(packs, "en");
    }

    sealed class Env
    {
        public PvPRankDuelResultDialogController C;
        public Runtime Run;
        public long? Own = Me;
        public readonly List<IOutPacket> Sent = new();
        public readonly List<string> Sounds = new();
        public readonly List<long> ProfileAsks = new();
        public readonly HashSet<long> InField = new() { Me, Other };
        public object Child(params string[] path)
        {
            object o = C.Host.Entity;
            foreach (var n in path) o = C.Host.Child(n, o);
            return o;
        }
        public object Get(object o, string member) => C.Host.Get(o, member);
        public string Text(params string[] path) => Rt.ToString(Get(Child(path), "text"));
        public double Color(params string[] path) => Rt.ToNumber(Get(Child(path), "textColor"));
        public string Label(string name) => ((AsMovieClip)Child(name)).currentLabel;
        public bool Visible(string name) => Rt.ToBoolean(Get(Child(name), "visible"));
    }

    static Env New()
    {
        Setup();
        var e = new Env();
        e.C = new PvPRankDuelResultDialogController(tables)
        {
            OwnCharacterId = () => e.Own,
            ProfileUrl = id => { e.ProfileAsks.Add(id); return e.InField.Contains(id) ? $"profile/{id}.png" : null; },
            Send = e.Sent.Add,
            Sound = e.Sounds.Add,
        };
        return e;
    }

    static Env Load(Env e)
    {
        var c = e.C;
        var (rt, p) = src.Open(c.Movie, r => r.Budget = 20_000_000, c.Libraries);
        p.StageW = 1920; p.StageH = 1080;
        e.Run = rt;
        var h = new UiHost(p, c, new UiModel(tables)) { ClientStageW = 1920, ClientStageH = 1080 };
        Assert.That(h.Load(), Is.True, c.Movie + " load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 3; i++) p.Tick();
        return e;
    }

    static Env Open() => Load(New());

    static PvpRankDuelResult Result(long winner, PvpDuelSide left, PvpDuelSide right) => new(winner, left, right);
    static PvpDuelSide Side(string name, long id, int score, int rating, int change, int reward) => new(name, id, score, rating, change, reward);

    static string Fmt(int id, params object[] args) => ClientFormat.Format(tables.Common(id), args);
    static bool HasRewardItem => Item.Create(tables.Items, PvPRankDuelResultDialogController.RewardItem, 1) != null;

    /// <summary>FUN_140f91120: the winner's side gets the win frames, the own side the gold score and name, the other white; the
    /// score, name and rating line fill each side; the own side's reward goes to the reward line with the reward item's name.</summary>
    [Test, GameData]
    public void TheResultFillsBothSidesByTheWinnerAndTheOwnSide()
    {
        var e = Open();
        e.C.SetResult(Result(Me, Side("Left", Me, 3, 1520, 20, 7), Side("Right", Other, 1, 1480, -20, 2)));
        Assert.That(e.Run.Errors, Is.Empty);
        Assert.That((e.Label("m_leftResult"), e.Label("m_leftGuildMark"), e.Label("m_rightResult"), e.Label("m_rightGuildMark")),
            Is.EqualTo(("win", "win", "lose", "lose")));
        Assert.That((e.Text("m_leftGuildScore", "m_msg"), e.Text("m_leftGuildName", "m_msg")), Is.EqualTo(("3", "Left")));
        Assert.That((e.Text("m_rightGuildScore", "m_msg"), e.Text("m_rightGuildName", "m_msg")), Is.EqualTo(("1", "Right")));
        Assert.That((e.Color("m_leftGuildScore", "m_msg"), e.Color("m_leftGuildName", "m_msg")), Is.EqualTo(((double)Gold, (double)Gold)));
        Assert.That((e.Color("m_rightGuildScore", "m_msg"), e.Color("m_rightGuildName", "m_msg")), Is.EqualTo(((double)White, (double)White)));
        Assert.That(e.C.LastRatingTexts, Is.EqualTo((Fmt(0x3ff, 1520, 20), "1480" + Fmt(0x400, -20))));
        string reward = ClientFormat.Format(tables.Common(0x401), tables.StringTableText(1, 90000006), 7);
        TestContext.Out.WriteLine($"{DataSets.Name}: rating '{e.C.LastRatingTexts.Left}' / '{e.C.LastRatingTexts.Right}', reward '{reward}', item {HasRewardItem}");
        Assert.That(tables.Common(0x401), Is.Not.Empty, "common 0x401");
        Assert.That(e.C.LastRewardText, Is.EqualTo(reward));
        Assert.That(e.Visible("m_reward"), Is.True);
        Assert.That(e.Text("m_reward", "m_rewardText"), Is.EqualTo(reward));
        Assert.That(e.Sounds, Is.EqualTo(HasRewardItem ? Array.Empty<string>() : new[] { "guildBattle_Reward" }),
            "guildBattle_Reward plays only without the reward item");
    }

    /// <summary>The own side on the right as the loser: the frames and colours follow the sides, the reward is the right one's.</summary>
    [Test, GameData]
    public void TheOwnSideOnTheRightLosing()
    {
        var e = Open();
        e.C.SetResult(Result(Other, Side("Left", Other, 5, 1600, 15, 9), Side("Right", Me, 2, 1400, -15, 4)));
        Assert.That((e.Label("m_leftResult"), e.Label("m_rightResult")), Is.EqualTo(("win", "lose")));
        Assert.That((e.Color("m_leftGuildScore", "m_msg"), e.Color("m_rightGuildName", "m_msg")), Is.EqualTo(((double)White, (double)Gold)));
        Assert.That(e.C.LastRewardText, Is.EqualTo(ClientFormat.Format(tables.Common(0x401), tables.StringTableText(1, 90000006), 4)));
    }

    /// <summary>The rating line: a change of 0 is the rating alone, above 0 common 0x3ff, below 0 the rating and common 0x400.</summary>
    [Test, GameData]
    public void TheRatingLineForms()
    {
        var e = Open();
        e.C.SetResult(Result(Me, Side("A", Me, 0, 1500, 0, 0), Side("B", Other, 0, 1300, -7, 0)));
        Assert.That(e.C.LastRatingTexts, Is.EqualTo(("1500", "1300" + Fmt(0x400, -7))));
        e.C.SetResult(Result(Me, Side("A", Me, 0, 1500, 12, 0), Side("B", Other, 0, 1300, 0, 0)));
        Assert.That(e.C.LastRatingTexts, Is.EqualTo((Fmt(0x3ff, 1500, 12), "1300")));
    }

    /// <summary>A reward of 0, or a viewer on neither side, empties the reward line and the movie hides it.</summary>
    [Test, GameData]
    public void TheRewardLineIsEmptyForNoRewardAndForAViewer()
    {
        var e = Open();
        e.C.SetResult(Result(Me, Side("A", Me, 1, 1500, 5, 0), Side("B", Other, 0, 1300, -5, 3)));
        Assert.That((e.C.LastRewardText, e.Visible("m_reward")), Is.EqualTo(("", false)));
        e.Own = 3003;
        e.C.SetResult(Result(Me, Side("A", Me, 1, 1500, 5, 6), Side("B", Other, 0, 1300, -5, 3)));
        Assert.That((e.C.LastRewardText, e.Visible("m_reward")), Is.EqualTo(("", false)));
        Assert.That((e.Color("m_leftGuildName", "m_msg"), e.Color("m_rightGuildName", "m_msg")), Is.EqualTo(((double)White, (double)White)));
    }

    /// <summary>No winner or no local PC shows nothing; the profiles are asked only for non-zero ids, and only field PCs are sent.</summary>
    [Test, GameData]
    public void NoWinnerOrNoOwnPcShowsNothingAndProfilesNeedTheId()
    {
        var e = Open();
        string before = e.Text("m_leftGuildName", "m_msg");
        e.C.SetResult(Result(0, Side("A", Me, 4, 1500, 5, 1), Side("B", Other, 0, 1300, -5, 1)));
        Assert.That((e.Text("m_leftGuildName", "m_msg"), e.C.LastRewardText, e.ProfileAsks.Count), Is.EqualTo((before, (string)null, 0)), "no winner");
        e.Own = null;
        e.C.SetResult(Result(Me, Side("A", Me, 4, 1500, 5, 1), Side("B", Other, 0, 1300, -5, 1)));
        Assert.That((e.Text("m_leftGuildName", "m_msg"), e.ProfileAsks.Count), Is.EqualTo((before, 0)), "no local PC");
        e.Own = Me;
        e.InField.Remove(Other);
        e.C.SetResult(Result(Me, Side("A", Me, 4, 1500, 5, 1), Side("B", 0, 0, 1300, -5, 1)));
        Assert.That(e.ProfileAsks, Is.EqualTo(new[] { Me }), "character id 0 is not asked");
        Assert.That(e.Run.Errors, Is.Empty);
    }

    /// <summary>A result given before the movie loads is kept and shown by OnLoadComplete.</summary>
    [Test, GameData]
    public void AResultBeforeTheLoadIsShownAtTheLoad()
    {
        var e = New();
        e.C.SetResult(Result(Me, Side("Early", Me, 2, 1500, 9, 0), Side("Late", Other, 1, 1300, -9, 0)));
        Load(e);
        Assert.That((e.Text("m_leftGuildName", "m_msg"), e.Label("m_leftResult")), Is.EqualTo(("Early", "win")));
    }

    /// <summary>vfunc_67: every close sends Pvp 0x68, the movie's close button (OnCloseDialog) and OnClose alike.</summary>
    [Test, GameData]
    public void EveryCloseSendsPvp0x68()
    {
        var e = Open();
        Assert.That(e.C.OnCallback("OnClose", Array.Empty<object>()), Is.True);
        Assert.That(e.Sent.Select(p => ((PvpRequest)p).Mode), Is.EqualTo(new byte[] { 0x68 }));
        var f = Open();
        f.C.SetResult(Result(Me, Side("A", Me, 1, 1500, 5, 0), Side("B", Other, 0, 1300, -5, 0)));
        f.C.Host.Player.External(f.C.Host.Id, new object[] { "OnCloseDialog" });
        Assert.That(f.Sent.Select(p => ((PvpRequest)p).Mode), Is.EqualTo(new byte[] { 0x68 }));
    }

    /// <summary>Pvp 0x12 asks for the result dialog opened (when closed) and gives it the result.</summary>
    [Test]
    public void Pvp0x12OpensTheResultDialogWithTheResult()
    {
        var asks = new List<bool>();
        var c = new PvPRankDuelResultDialogController(null);
        var d = new PvpFieldDialogs(new PvpManager(new PvpRankingList())) { RankDuelResultDialog = open => { asks.Add(open); return c; } };
        var r = Result(Me, Side("A", Me, 1, 1500, 5, 0), Side("B", Other, 0, 1300, -5, 0));
        d.OnRankDuel(r);
        Assert.That((asks.Single(), c.Result), Is.EqualTo((true, r)));
    }
}
