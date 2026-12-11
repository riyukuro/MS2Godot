using Ms2.Net.Packets;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>&lt;Basic immediateActiveRequireSkill&gt; with &lt;Condition usedSkillIDs&gt; (AdditionalCli::FUN_14096db40,
/// additionalcli_1.cpp:674-698): on the own player the effect is disabled as soon as the player leaves the skill state or uses
/// another skill; a keep condition 99 one stops its effects; the list's sums keep it until the next change.</summary>
[DataFixture]
public class BuffRequireSkillTests
{
    sealed class Service : IBuffMotionEffects
    {
        public readonly List<string> Calls = new();
        int next = 1;
        public int Keep(string effect, int ownerId, int casterId) { Calls.Add($"keep {effect}"); return next++; }
        public void Insert(string effect, int ownerId, int casterId) => Calls.Add($"insert {effect}");
        public void Stop(int id) => Calls.Add($"stop {id}");
        public bool OwnerShown(int ownerId) => true;
    }

    // 10300221's shape: no keep condition, a skill disable list
    static readonly AdditionalLevelData Lock = new()
    {
        Level = 1, ImmediateActiveRequireSkill = true, UsedSkillIds = new uint[] { 10300221 }, SkillUseDisableIds = new uint[] { 10300011 },
    };
    // 11000193's shape: keep condition 99 with a keep effect
    static readonly AdditionalLevelData Kept = new()
    {
        Level = 1, KeepCondition = 99, ImmediateActiveRequireSkill = true, UsedSkillIds = new uint[] { 11000192 },
        KeepEffect = "keep.xml", StopEffect = "stop.xml",
    };
    static readonly AdditionalLevelData NoSkills = new() { Level = 1, ImmediateActiveRequireSkill = true, SkillUseDisableIds = new uint[] { 10300011 } };
    static readonly AdditionalLevelData Other = new() { Level = 1 };

    static AdditionalLevelData Level(uint id, ushort level) => id switch { 1 => Lock, 2 => Kept, 3 => NoSkills, _ => Other };

    static BuffPacket Add(int key, uint id) => new(BuffPacket.Add, 5, key, 5, 0, new BuffState(0, 1000, id, 1, 1, 1), 0);

    static (AdditionalBuffList list, Service fx) Make(Func<uint> skill, bool mine = true)
    {
        var fx = new Service();
        var list = new AdditionalBuffList(Level) { Effects = fx, OwnerIsMyPc = mine, CurrentSkillId = skill };
        return (list, fx);
    }

    [Test]
    public void TheEffectStaysWhileItsSkillRunsAndIsDisabledOnceItEnds()
    {
        uint skill = 10300221;
        var (list, _) = Make(() => skill);
        list.Apply(Add(10, 1));
        list.SumIfDirty();
        list.UpdateEffects();
        Assert.That(list.Find(10).Enabled, Is.EqualTo(1), "the skill still runs");
        skill = 0;                                   // the state left StateSkill
        list.UpdateEffects();
        Assert.That(list.Find(10).Enabled, Is.EqualTo(0));
        Assert.That(list.HasEnabledWithId(1), Is.False, "the live walks see it at once");
    }

    [Test]
    public void AnotherSkillDisablesItToo()
    {
        var (list, _) = Make(() => 10300011);
        list.Apply(Add(10, 1));
        list.UpdateEffects();
        Assert.That(list.Find(10).Enabled, Is.EqualTo(0));
    }

    [Test]
    public void TheSumsKeepTheDisabledEffectUntilTheListChanges()
    {
        uint skill = 10300221;
        var (list, _) = Make(() => skill);
        list.Apply(Add(10, 1));
        list.SumIfDirty();
        list.UpdateEffects();
        skill = 0;
        list.UpdateEffects();
        list.SumIfDirty();
        Assert.That(list.IsSkillUseDisabled(10300011), Is.True, "FUN_14096db40 does not set m_bDirty: the sum is not redone");
        list.Apply(Add(11, 9));                      // any change sets m_bDirty
        list.SumIfDirty();
        Assert.That(list.IsSkillUseDisabled(10300011), Is.False);
    }

    [Test]
    public void AKeepCondition99EffectStopsItsEffectsOnce()
    {
        uint skill = 11000192;
        var (list, fx) = Make(() => skill);
        list.Apply(Add(10, 2));
        list.UpdateEffects();
        Assert.That(fx.Calls, Is.EqualTo(new[] { "keep keep.xml" }));
        fx.Calls.Clear();
        skill = 0;
        list.UpdateEffects();
        list.UpdateEffects();
        Assert.That(fx.Calls, Is.EqualTo(new[] { "stop 1", "insert stop.xml" }));
        Assert.That(list.Find(10).IsActive, Is.False);
    }

    [Test]
    public void OnlyTheOwnPlayersListWithUsedSkillsIsTested()
    {
        var (other, _) = Make(() => 0, mine: false);
        other.Apply(Add(10, 1));
        other.UpdateEffects();
        Assert.That(other.Find(10).Enabled, Is.EqualTo(1), "not MyPC");
        var (own, _) = Make(() => 0);
        own.Apply(Add(10, 3));
        own.UpdateEffects();
        Assert.That(own.Find(10).Enabled, Is.EqualTo(1), "an empty usedSkillIDs set returns early");
    }

    [Test]
    public void TheBasicFlagAndTheUsedSkillsAreRead()
    {
        var kms = AdditionalLevelData.Load(System.Xml.Linq.XElement.Parse(
            "<level level=\"1\"><Basic immediateActiveRequireSkill=\"1\"/><Condition usedSkillIDs=\"10300231,10300221\"/></level>"), null);
        Assert.That(kms.ImmediateActiveRequireSkill, Is.True);
        Assert.That(kms.UsedSkillIds, Is.EqualTo(new uint[] { 10300221, 10300231 }));
        var gms2 = AdditionalLevelData.Load(System.Xml.Linq.XElement.Parse(
            "<level level=\"1\"><Basic immediateActiveRequireSkill=\"1\"/><beginCondition><requireSkillCodes code=\"10300291\"/><requireSkillCodes code=\"10300221\"/></beginCondition></level>"), null);
        Assert.That(gms2.UsedSkillIds, Is.EqualTo(new uint[] { 10300221, 10300291 }));
        var none = AdditionalLevelData.Load(System.Xml.Linq.XElement.Parse("<level level=\"1\"><Condition/></level>"), null);
        Assert.That(none.ImmediateActiveRequireSkill, Is.False);
        Assert.That(none.UsedSkillIds, Is.Null);
    }

    /// <summary>The whole list: every level with the flag is read, every used skill id is a real skill (never 0, which
    /// GetCurrentSkillId gives outside StateSkill), and the 10300221 row disables at once.</summary>
    [Test]
    [GameData]
    public void EveryRequireSkillLevelIsReadWithRealSkills()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var table = GameTables.NewAdditionalTable(packs);
        var skills = GameTables.Shared(packs, "en").Skills;
        int flagged = 0, tested = 0, kc99 = 0;
        var ids = new SortedSet<uint>();
        var notSkills = new List<string>();
        foreach (var d in table.LoadAll())
            foreach (var l in d.Levels)
            {
                if (l.UsedSkillIds != null) Assert.That(l.UsedSkillIds, Has.None.EqualTo(0u), $"{d.Id} level {l.Level}");
                if (!l.ImmediateActiveRequireSkill) continue;
                flagged++;
                ids.Add(d.Id);
                if (l.UsedSkillIds is not { Length: > 0 }) continue;
                tested++;
                if (l.IsKeepCondition99) kc99++;
                // every used skill of a flagged level is a skill of the data: a misread id would disable the effect always
                foreach (var s in l.UsedSkillIds)
                    if (skills.GetSkillData(s) == null) notSkills.Add($"{d.Id} level {l.Level}: {s}");
            }
        TestContext.Out.WriteLine($"immediateActiveRequireSkill: {ids.Count} ids, {flagged} levels, {tested} with used skills ({kc99} keep condition 99): {string.Join(",", ids)}");
        Assert.That(notSkills, Is.Empty, string.Join("\n", notSkills.Take(30)));
        Assert.That(flagged, Is.GreaterThanOrEqualTo(26), "the job effects with the flag");
        Assert.That(tested, Is.GreaterThan(0));
        var row = table.GetLevel(10300221, 1);
        Assert.That(row.ImmediateActiveRequireSkill, Is.True);
        Assert.That(row.UsedSkillIds, Is.EqualTo(new uint[] { 10300221 }));
        var list = new AdditionalBuffList(table.GetLevel) { OwnerIsMyPc = true, CurrentSkillId = () => 0 };
        list.Apply(Add(10, 10300221));
        list.UpdateEffects();
        Assert.That(list.Find(10).Enabled, Is.EqualTo(0));
    }
}
