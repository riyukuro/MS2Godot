using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The job pick page (uicharactercreateselectdialog) run by its own ActionScript with UICharacterCreateSelectDialog's
/// C++ side (needs MS2_DATA).</summary>
[DataFixture]
public class CharacterCreateSelectTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static readonly PerDataSet<GameTables> tablesBySet = new();

    static PackSet Packs()
    {
        if (packs == null)
        {
            var d = DataSets.Dir();
            packs = TestData.Packs(d);
            src = TestData.Movies(packs);
            tables = GameTables.Shared(packs, "en");
        }
        return packs;
    }

    static (UiHost, CharacterCreateSelectController) Load(int keepJob)
    {
        var c = new CharacterCreateSelectController { KeepJob = keepJob };
        c.Load(Packs(), "en");
        var (rt, p) = src.Open(c.Movie, r => r.Budget = 20_000_000);
        p.StageW = 1280; p.StageH = 720;
        var h = new UiHost(p, c, new UiModel(tables));
        Assert.That(h.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
        Tick(h, 60);
        foreach (var e in rt.Errors) TestContext.WriteLine("  error: " + e);
        return (h, c);
    }

    static void Tick(UiHost h, int n) { for (int i = 0; i < n; i++) h.Player.Tick(); }

    [Test]
    [GameData]
    public void TheDisplayRowIsTheHighestEnabledFeature()
    {
        var c = new CharacterCreateSelectController();
        c.Load(Packs(), "en");
        if (LobbyFeatures.LocaleOf(Packs()) == "KR")
        {
            // the restored client's job page: twelve tabs, only the beginner tab
            // disabled, a random start among six jobs
            Assert.That(c.Jobs.Select(j => j.JobCode), Is.EqualTo(new[] { 10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 110, 1 }));
            Assert.That(c.Jobs.Where(j => !j.Enabled).Select(j => j.JobCode), Is.EqualTo(new[] { 1 }));
            Assert.That(c.RandomJobs, Is.EqualTo(new[] { 10, 20, 30, 40, 50, 80 }));
            Assert.That(c.SelectJob, Is.EqualTo(10));
        }
        else
        {
            // GMS2 (NA): the locale="NA" group wins over the one without a locale, and its Striker row is the highest: eleven
            // tabs, none disabled, the striker selected; its random list is spelt "frandomselectJobCode", so there is none
            Assert.That(LobbyFeatures.LocaleOf(Packs()), Is.EqualTo("NA"));
            Assert.That(c.Jobs.Select(j => j.JobCode), Is.EqualTo(new[] { 10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 110 }));
            Assert.That(c.Jobs.Where(j => !j.Enabled), Is.Empty);
            Assert.That(c.RandomJobs, Is.Empty);
            Assert.That(c.SelectJob, Is.EqualTo(100));
        }
        Assert.That(c.Jobs.All(j => j.Movie.EndsWith(".usm") && j.Name.Length > 0 && j.Desc.Length > 0), Is.True);
    }

    [Test]
    [GameData]
    public void EveryJobTabHasItsNameAndDescription()
    {
        var c = new CharacterCreateSelectController();
        c.Load(Packs(), "en");
        Assert.That(c.Jobs, Is.Not.Empty);
        Assert.That(c.Jobs.Where(j => j.Name.Length == 0).Select(j => j.JobCode), Is.Empty, "tabs without a job name");
    }

    [Test]
    [GameData]
    public void TabChangeThenCreateSelectsTheJobAfterThePopdown()
    {
        var (h, c) = Load(30);
        Assert.That(c.ShownJob, Is.EqualTo(30));
        var content = h.Get(h.Entity, "m_content");
        Assert.That(Rt.ToString(h.Get(h.Get(h.Get(content, "m_jobInfo"), "m_name"), "text")), Is.EqualTo(c.Jobs[2].Name));
        // the knight tab: arrTab index 0, the first renderer of m_tab (more than six tabs: even indices on the top bar)
        var b = ((AsDisplayObject)h.Invoke(h.Get(content, "m_tab"), "getButtonAt", 0)).GetBounds(null);
        h.Player.Click(b.X + b.W / 2, b.Y + b.H / 2);
        Tick(h, 5);
        Assert.That(c.ShownJob, Is.EqualTo(10));
        int picked = 0;
        c.SelectCreateJob += j => picked = j;
        h.Invoke(content, "onClickCreate", (object)null);
        Tick(h, 120);
        Assert.That(picked, Is.EqualTo(10), "calls: " + string.Join(", ", h.Calls));
    }

    [Test]
    [GameData]
    public void PrevClosesWithoutAJob()
    {
        var (h, c) = Load(30);
        bool closed = false; int picked = 0;
        c.Closed += () => closed = true;
        c.SelectCreateJob += j => picked = j;
        h.Invoke(h.Entity, "onClickPrev", (object)null);
        Tick(h, 120);
        Assert.That(closed, Is.True);
        Assert.That(picked, Is.EqualTo(0));
    }
}
