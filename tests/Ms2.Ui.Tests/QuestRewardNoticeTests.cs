using Ms2.Net.Packets;
using Ms2.Quest;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// CQuest::ShowRewards (@0x1416c7310, questmanager_1.cpp:318-386), run by CQuest::DecodeStart (reward 0) and CQuest::Complete
/// (reward 1): the reward notify's exp, meso and item toasts and the event bonus chat line, over every quest of MS2_DATA
/// (KMS2_DEV or KMS2) and MS2_GMS2_DATA (GMS2), wired to the quest book as the HUD does.
/// </summary>
[NonParallelizable]
[DataFixture]
public class QuestRewardNoticeTests
{
    sealed class State : IQuestState
    {
        public IReadOnlyList<Ms2.Quest.QuestRecord> Records => new List<Ms2.Quest.QuestRecord>();
        public Ms2.Quest.QuestRecord Get(int questId) => null;
        public bool CanStart(int questId) => false;
        public int PlayerLevel => 50;
        public long CharacterId => 1;
        public bool NpcFieldOpen(int npcId, int fieldId) => false;
    }

    sealed class Rig
    {
        public readonly QuestBook Book = new();
        public readonly QuestNotices Notices;
        public readonly List<string> Log = new();
        public Rig(QuestTable table)
        {
            var state = new State();
            Notices = new QuestNotices(table, Book, () => state)
            {
                Line = (s, k) => Log.Add("line " + k + " " + s),
                CommonById = id => "common" + id,
                PlayerLevel = () => 50,
                JobGroup = () => 7,
                ItemFitsJob = (id, job) => id % 2 == 0 && job == 7,           // some choice items fit, some do not
                ShowExpToast = (e, b) => Log.Add($"exp {e} {b}"),
                ShowMoneyToast = (m, b) => Log.Add($"money {m} {b}"),
                ShowItemToast = (i, c) => Log.Add($"item {i} {c}"),
            };
            Book.Started += Notices.Started;
            Book.Rewarded += id => Notices.ShowRewards(id, 1);
        }
        public void Start(QuestData d) => Book.Apply(new QuestMessage.Start(d.Id, 1, false, new long[d.Conditions.Count]));
        public void Complete(int id) => Book.Apply(new QuestMessage.Complete(id, 1, 2));
    }

    static QuestTable Table(string region) => QuestTable.Load(TestData.Packs(DataSets.Dir()), new[] { "en" }, region, _ => true);

    /// <summary>What the client's ShowRewards(1) shows for a quest: exp, meso, the choice items that fit, in that order.</summary>
    static List<string> ExpectedComplete(QuestTable table, QuestData d, int hotTime, int saIgnore = 10)
    {
        var want = new List<string>();
        var ctx = new QuestRewards.Context(50, 0);
        long exp = table.Rewards.Exp(d, ctx);
        if (exp != 0)
        {
            long extra = d.Level >= saIgnore ? (long)((float)exp * (1.0f + hotTime / 1000.0f) - (float)exp) : 0;
            want.Add($"exp {exp} {extra}");
        }
        long meso = table.Rewards.Meso(d, ctx);
        if (meso != 0) want.Add($"money {meso} 0");
        foreach (var item in d.Complete.ChoiceRewards)
            if (item.ItemId != 0 && item.ItemId % 2 == 0) want.Add($"item {item.ItemId} {item.Count}");
        return want;
    }

    [DataCase("MS2_DATA", "KR")]
    [DataCase("MS2_GMS2_DATA", "NA")]
    [GameData]
    public void EveryQuestAcceptShowsItsAcceptItemsOnly(string variable, string region)
    {
        var table = Table(region);
        int withItems = 0;
        var problems = new List<string>();
        foreach (var d in table.Quests)
        {
            var r = new Rig(table);
            r.Start(d);
            var want = d.AcceptRewards.Select(i => $"item {i.ItemId} {i.Count}").ToList();   // no exp, meso, line or filter on accept
            if (want.Count != 0) withItems++;
            if (!r.Log.SequenceEqual(want)) problems.Add($"{d.Id}: {string.Join("|", r.Log)} != {string.Join("|", want)}");
        }
        Assert.That(problems, Is.Empty, string.Join("\n", problems.Take(20)));
        Assert.That(withItems, Is.GreaterThan(0), "the data has quests with accept items");
    }

    [DataCase("MS2_DATA", "KR")]
    [DataCase("MS2_GMS2_DATA", "NA")]
    [GameData]
    public void EveryQuestCompleteShowsExpMesoAndTheFittingChoiceItems(string variable, string region)
    {
        var table = Table(region);
        int exps = 0, mesos = 0, items = 0, filtered = 0;
        var problems = new List<string>();
        foreach (var d in table.Quests)
        {
            var r = new Rig(table);
            r.Notices.HotTimeTotal = all => 100;                 // the quest exp ability's 10 percent
            r.Start(d);
            r.Log.Clear();
            r.Complete(d.Id);
            var want = ExpectedComplete(table, d, 100);
            exps += want.Count(w => w.StartsWith("exp")); mesos += want.Count(w => w.StartsWith("money")); items += want.Count(w => w.StartsWith("item"));
            filtered += d.Complete.ChoiceRewards.Count(i => i.ItemId % 2 != 0);
            if (!r.Log.SequenceEqual(want)) problems.Add($"{d.Id}: {string.Join("|", r.Log)} != {string.Join("|", want)}");
        }
        Assert.That(problems, Is.Empty, string.Join("\n", problems.Take(20)));
        Assert.That(exps, Is.GreaterThan(0));
        Assert.That(mesos, Is.GreaterThan(0));
        Assert.That(items, Is.GreaterThan(0));
        Assert.That(filtered, Is.GreaterThan(0), "the job filter dropped some choice items");
    }

    [DataCase("MS2_DATA", "KR")]
    [DataCase("MS2_GMS2_DATA", "NA")]
    [GameData]
    public void TheEventRatesRaiseTheToastsAndAddTheBonusLine(string variable, string region)
    {
        var table = Table(region);
        var d = table.Quests.First(q => table.Rewards.Exp(q, new QuestRewards.Context(50, 0)) != 0 && table.Rewards.Meso(q, new QuestRewards.Context(50, 0)) != 0);
        var plain = new Rig(table);
        plain.Start(d); plain.Log.Clear(); plain.Complete(d.Id);
        Assert.That(plain.Log.Any(l => l.StartsWith("line ")), Is.False, "no event: no bonus line");

        var r = new Rig(table);
        r.Notices.AdditionalRate = (type, sub, i) => type == d.Type && sub == d.Repeat && i == 0 ? 5000u : i == 1 ? 10000u : 0;
        r.Start(d); r.Log.Clear(); r.Complete(d.Id);
        long exp = table.Rewards.Exp(d, new QuestRewards.Context(50, 0)), meso = table.Rewards.Meso(d, new QuestRewards.Context(50, 0));
        Assert.That(r.Log, Does.Contain($"exp {(long)((float)exp * 1.5f)} 0"));
        Assert.That(r.Log, Does.Contain($"money {(long)((float)meso * 2.0f)} 0").Or.Contain($"money {meso} 0"),
            "the meso rate is read only for the quest's own key");
        Assert.That(r.Log.Last(), Is.EqualTo($"line {QuestNotices.SystemLine} {table.Common(QuestNotices.AdditionalRewardKey)}"));

        // an accept shows no bonus line even with an event (only reward 1 adds it)
        var a = new Rig(table);
        a.Notices.AdditionalRate = (_, _, _) => 5000;
        a.Start(d);
        Assert.That(a.Log.Any(l => l.StartsWith("line ")), Is.False);

        // an item rate of a complete's toast sets the flag
        var item = table.Quests.FirstOrDefault(q => q.Complete.ChoiceRewards.Any(c => c.ItemId != 0 && c.ItemId % 2 == 0));
        if (item != null)
        {
            var i = new Rig(table);
            int wanted = item.Complete.ChoiceRewards.First(c => c.ItemId != 0 && c.ItemId % 2 == 0).ItemId;
            i.Notices.AdditionalItemRate = (_, _, id) => id == wanted ? 1u : 0;
            i.Start(item); i.Log.Clear(); i.Complete(item.Id);
            Assert.That(i.Log.Last(), Does.StartWith($"line {QuestNotices.SystemLine} "));
        }
    }

    [DataCase("MS2_DATA", "KR")]
    [DataCase("MS2_GMS2_DATA", "NA")]
    [GameData]
    public void TheHotTimeBonusIsForQuestsFromTheIgnoreLevelUp(string variable, string region)
    {
        var table = Table(region);
        int low = 0, high = 0, big = 0;
        foreach (var d in table.Quests)
        {
            if (table.Rewards.Exp(d, new QuestRewards.Context(50, 0)) == 0) continue;
            var r = new Rig(table);
            r.Notices.HotTimeTotal = all => 250;
            r.Start(d); r.Log.Clear(); r.Complete(d.Id);
            string toast = r.Log.First(l => l.StartsWith("exp "));
            long extra = long.Parse(toast.Split(' ')[2]), exp = long.Parse(toast.Split(' ')[1]);
            if (d.Level < 10) { low++; Assert.That(extra, Is.EqualTo(0), $"quest {d.Id} level {d.Level}"); }
            else
            {
                high++;
                Assert.That(extra, Is.EqualTo((long)((float)exp * 1.25f - (float)exp)), $"quest {d.Id} level {d.Level}");   // a tiny exp rounds the extra to 0
                if (extra > 0) big++;
            }
        }
        Assert.That(big, Is.GreaterThan(0));
        TestContext.Out.WriteLine($"{low} quests under the ignore level, {high} from it");
    }

    [DataCase("MS2_DATA", "KR")]
    [GameData]
    public void WithoutThePlayerOrTheQuestNothingIsShown(string variable, string region)
    {
        var table = Table(region);
        var d = table.Quests.First(q => table.Rewards.Exp(q, new QuestRewards.Context(50, 0)) != 0);
        var r = new Rig(table);
        r.Notices.HasLocalPlayer = () => false;
        r.Start(d); r.Complete(d.Id);
        Assert.That(r.Log, Is.Empty);
        r.Notices.HasLocalPlayer = () => true;
        r.Notices.ShowRewards(-12345, 1);                        // no data: the client returns
        Assert.That(r.Log, Is.Empty);
        // no reward notify: no toasts, the bonus line stays
        r.Notices.HasRewardNotify = () => false;
        r.Notices.AdditionalRate = (_, _, _) => 1;
        r.Notices.ShowRewards(d.Id, 1);
        Assert.That(r.Log.Count, Is.EqualTo(1));
        Assert.That(r.Log[0], Does.StartWith("line "));
    }
}
