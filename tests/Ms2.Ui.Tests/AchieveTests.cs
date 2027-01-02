using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Quest;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>CAchieveManager's trophy tally (AchieveBook) over the Achieve packet, and CAchieveData's load (needs MS2_DATA).</summary>
[DataFixture]
public class AchieveTests
{
    static AchieveProgress P(byte state, int cur, long count, params (int Grade, long Value)[] values) =>
        new(state, 0, cur, 1, false, count, values.ToDictionary(v => v.Grade, v => v.Value));

    static Dictionary<int, AchieveData> Table() => new()
    {
        // type 2 category 1 / 2 / 3; type 1; a trophy whose grade 1 has no condition
        [21100001] = new(21100001, 2, 1, 1, new Dictionary<int, int> { [1] = 41, [2] = 41, [3] = 41 }),
        [22200002] = new(22200002, 2, 2, 1, new Dictionary<int, int> { [1] = 95, [2] = 95 }),
        [23300003] = new(23300003, 2, 3, 1, new Dictionary<int, int> { [1] = 70 }),
        [11100004] = new(11100004, 1, 1, 1, new Dictionary<int, int> { [1] = 41 }),
        [21100005] = new(21100005, 2, 1, 1, new Dictionary<int, int> { [1] = 0 }),
    };

    static AchieveMessage Rows(params (int, int, AchieveProgress)[] rows) => new AchieveMessage.Rows(rows);

    [Test]
    public void TallyCountsTheReachedGradesOfType2TrophiesByCategory()
    {
        var book = new AchieveBook(Table());
        Assert.That(book.Apply(new AchieveMessage.Reload()), Is.False);
        Assert.That(book.Has(21100001) && book.Has(11100004), Is.True);
        Assert.That(book.Has(21100005), Is.False, "a grade without a condition type: CAchieve::Init fails");
        Assert.That(book.Sum, Is.EqualTo(0u));

        book.Apply(Rows(
            (21100001, 1, P(2, 3, 2, (1, 100), (2, 200))),             // grades 1, 2 reached (3 has no value)
            (22200002, 9, P(3, 2, 2, (1, 1), (2, 1))),                 // grade 9 missing: Init takes the lowest
            (23300003, 1, P(2, 1, 0, (1, 1))),                         // not started: mode 1 tallies it anyway
            (11100004, 1, P(3, 1, 1, (1, 1))),                         // type 1: no tally
            (21100005, 1, P(3, 1, 1, (1, 1))),                         // dropped
            (99999999, 1, P(3, 1, 1, (1, 1)))));                       // no data: dropped
        Assert.That(book.Tally, Is.EqualTo(new[] { 2, 2, 1 }));
        Assert.That(book.Sum, Is.EqualTo(5u));
        Assert.That(book.Has(99999999), Is.False);

        // mode 2: the same grade and state: no rebuild; a new grade: RebuildTally over the started trophies only
        Assert.That(book.Apply(new AchieveMessage.Update(21100001, P(2, 3, 2, (1, 100), (2, 200), (3, 300)))), Is.True);
        Assert.That(book.Sum, Is.EqualTo(5u), "same grade and state: the tally is not rebuilt");
        Assert.That(book.Apply(new AchieveMessage.Update(22200002, P(3, 3, 3, (1, 1), (2, 1), (3, 1)))), Is.True);
        Assert.That(book.Tally, Is.EqualTo(new[] { 3, 3, 0 }), "rebuilt: the unstarted category-3 trophy no longer counts");
        Assert.That(book.Apply(new AchieveMessage.Update(11100004, P(3, 1, 1))), Is.True);
        Assert.That(book.Apply(new AchieveMessage.Update(12345678, P(3, 1, 1))), Is.False, "a trophy the player lacks");
    }

    [Test]
    public void RewardTotalSumsTheReachedGradesWithoutCopyingTheBook()
    {
        // 2000 trophies of two types, each grade with a typed reward; every third one reached at grade 2 of state 2
        // (one grade counted), every fifth at state 3 (both counted)
        var t = new Dictionary<int, AchieveData>();
        for (int i = 0; i < 2000; i++)
        {
            int id = (i % 2 == 0 ? 21100000 : 11100000) + i;
            var grades = new Dictionary<int, AchieveGrade>
            {
                [1] = new(1, new QuestCondition { Type = 1 }, new AchieveReward { Type = 1 }),
                [2] = new(2, new QuestCondition { Type = 1 }, new AchieveReward { Type = 1 }),
            };
            t[id] = new AchieveData(id, i % 2 == 0 ? 2 : 1, 1, 1, new Dictionary<int, int> { [1] = 41, [2] = 41 }) { MaxGrade = 2, Grades = grades };
        }
        var book = new AchieveBook(t);
        book.Apply(new AchieveMessage.Reload());
        var rows = t.Keys.Select((id, i) => i % 5 == 0 ? (id, 1, P(3, 2, 2, (1, 1), (2, 1))) : i % 3 == 0 ? (id, 1, P(2, 2, 1, (1, 1))) : (id, 1, P(1, 1, 0)))
            .ToArray();
        book.Apply(Rows(rows));

        foreach (int type in new[] { 0, 1, 2 })
        {
            int expected = book.GetList(type, 0, false, true).Sum(a => a.RewardCount);
            Assert.That(expected, Is.GreaterThan(0));
            Assert.That(book.GetRewardTotal(type), Is.EqualTo(expected), $"type {type}");
        }

        book.GetRewardTotal(0);
        long perCall = Alloc.Least(() => { for (int i = 0; i < 100; i++) book.GetRewardTotal(0); }) / 100;
        Assert.That(perCall, Is.LessThan(1024), "the game menu badge asks per Achieve packet: no list of the book per call");
    }

    /// <summary>A trophy's grades, counting how often one is read.</summary>
    sealed class CountedGrades(Dictionary<int, AchieveGrade> grades) : IReadOnlyDictionary<int, AchieveGrade>
    {
        public int Reads;
        public AchieveGrade this[int key] { get { Reads++; return grades[key]; } }
        public bool TryGetValue(int key, out AchieveGrade value) { Reads++; return grades.TryGetValue(key, out value); }
        public bool ContainsKey(int key) => grades.ContainsKey(key);
        public int Count => grades.Count;
        public IEnumerable<int> Keys => grades.Keys;
        public IEnumerable<AchieveGrade> Values => grades.Values;
        public IEnumerator<KeyValuePair<int, AchieveGrade>> GetEnumerator() => grades.GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [Test, NonParallelizable]
    public void TheRewardTotalFollowsEachTrophyAndReadsOnlyTheOneThatChanged()
    {
        var t = new Dictionary<int, AchieveData>();
        var counted = new List<CountedGrades>();
        for (int i = 0; i < 600; i++)
        {
            int type = new[] { 1, 2, 8 }[i % 3], id = type * 10000000 + 1100000 + i;
            var grades = Enumerable.Range(1, 4).ToDictionary(g => g, g => new AchieveGrade(g, new QuestCondition { Type = 1 }, new AchieveReward { Type = g == 3 ? 0 : 1 }));
            counted.Add(new CountedGrades(grades));
            t[id] = new AchieveData(id, type, 1, 1, Enumerable.Range(1, 4).ToDictionary(g => g, _ => 41)) { MaxGrade = 4, Grades = counted[^1] };
        }
        var ids = t.Keys.ToArray();
        var book = new AchieveBook(t);
        var random = new Random(3);
        void SameAsTheWalk(string after)
        {
            foreach (int type in new[] { 0, 1, 2, 8, 9 })
                Assert.That(book.GetRewardTotal(type), Is.EqualTo(book.GetList(type, 0, false, true).Sum(a => a.RewardCount)), $"{after}, type {type}");
        }
        AchieveProgress Any()
        {
            int cur = random.Next(1, 5);
            return P((byte)random.Next(1, 4), cur, 1) with { StartGrade = random.Next(1, cur + 2) };
        }
        book.Apply(new AchieveMessage.Reload());
        Assert.That(book.GetRewardTotal(0), Is.Zero);
        book.Apply(Rows(ids.Take(400).Select(id => (id, 1, Any())).ToArray()));
        SameAsTheWalk("the list");
        Assert.That(book.GetRewardTotal(0), Is.GreaterThan(0));
        book.Apply(Rows(ids.Skip(200).Select(id => (id, 1, Any())).ToArray()));
        SameAsTheWalk("a second list over the first");
        for (int k = 0; k < 300; k++)
        {
            book.Apply(new AchieveMessage.Update(ids[random.Next(ids.Length)], Any()));
            if (k % 20 == 0) SameAsTheWalk($"update {k}");
        }
        SameAsTheWalk("the updates");

        foreach (var c in counted) c.Reads = 0;
        book.Apply(new AchieveMessage.Update(ids[5], P(3, 4, 1)));
        int total = book.GetRewardTotal(0);
        Assert.That(counted.Sum(c => c.Reads), Is.LessThanOrEqualTo(8), "the changed trophy's grades, before and after");
        Assert.That(total, Is.GreaterThan(0));

        book.Apply(new AchieveMessage.Reload());
        SameAsTheWalk("a reload");
        Assert.That(book.GetRewardTotal(0), Is.Zero);
    }

        [Test]
    public void HasCompletedOfTypeSkipsAccountTrophiesAndFiltersByType()
    {
        var t = Table();
        t[21100001] = t[21100001] with { Account = true, MaxGrade = 3 };
        t[22200002] = t[22200002] with { MaxGrade = 2 };
        t[11100004] = t[11100004] with { MaxGrade = 1 };
        var book = new AchieveBook(t);
        book.Apply(Rows(
            (21100001, 1, P(2, 3, 2, (1, 100), (2, 200))),             // completed, but an account trophy
            (22200002, 1, P(2, 1, 1, (1, 1))),                         // type 2, not completed
            (11100004, 1, P(3, 1, 1, (1, 1)))));                       // type 1, one grade: completed at state 3
        Assert.That(book.Find(21100001)!.IsCompleted && book.Find(11100004)!.IsCompleted, Is.True);
        Assert.That(book.HasCompletedOfType(2), Is.False, "the account trophy is skipped");
        Assert.That(book.HasCompletedOfType(1), Is.True);
        Assert.That(book.HasCompletedOfType(null), Is.True, "no type: any");
        book.Apply(new AchieveMessage.Update(22200002, P(3, 2, 2, (1, 1), (2, 1))));
        Assert.That(book.HasCompletedOfType(2), Is.True);
    }

    [Test]
    [GameData]
    public void DataLoadsTheAchieveFiles()
    {
        var d = DataSets.Dir();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var table = AchieveData.LoadAll(new PackSet(d));
        TestContext.Progress.WriteLine($"achieve data: {table.Count} trophies in {sw.ElapsedMilliseconds} ms");
        Assert.That(table, Has.Count.GreaterThan(1000));
        var a = table[21100001];                                       // <achieves id="21100001"> grade 1: job_change
        Assert.That((a.Type, a.Category, a.FirstGrade, a.GradeConditions[1]), Is.EqualTo((2, 1, 1, 71)));
        Assert.That(table.Values.Count(t => t.Type == 2), Is.GreaterThan(500));
    }
}
