using Ms2.Net.Packets;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The buff body alpha (AdditionalCliList::ComputeAlphaBlending / FUN_140972770, additionalcli_2.cpp:495, :1019): the
/// &lt;Motion alphaBlending&gt; of the held effects, the faded-out hostile pc, hide reason 3, the shadow, on a recording body.</summary>
[DataFixture]
public class BuffAlphaTests
{
    sealed class Body : IBuffBody
    {
        public bool IsPc { get; set; } = true;
        public bool IsLocalPlayer { get; set; }
        public bool IsDead { get; set; }
        public bool HiddenFromLocal { get; set; }
        public readonly List<string> Calls = new();
        public void SetShadow(bool on) => Calls.Add($"shadow {on}");
        public readonly List<bool> Tag = new();
        public void SetListHidden(bool hidden) => Tag.Add(hidden);
        public void SetHideReason3(bool on) => Calls.Add($"hide3 {on}");
        public void SetAlpha(float alpha) => Calls.Add($"alpha {alpha}");
        public void RemoveTracked() => Calls.Add("untrack");
        public void SetScale(float multiplier, float dt) { }
        public IEnumerable<string> NoShadow => Calls.Where(c => !c.StartsWith("shadow"));
    }

    static readonly AdditionalLevelData Plain = new() { Level = 1 };
    static readonly AdditionalLevelData Half = new() { Level = 1, AlphaBlending = 0.5f };
    static readonly AdditionalLevelData Stealth = new() { Level = 1, AlphaBlending = 0f, Hide = 1 };
    static readonly AdditionalLevelData Dim = new() { Level = 1, AlphaBlending = 0.5f, Hide = 1 };
    static AdditionalLevelData Level(uint id, ushort level) => id switch { 1 => Plain, 2 => Half, 3 => Stealth, 4 => Dim, _ => null };

    static BuffPacket Add(int key, uint id, byte enabled = 1) =>
        new(BuffPacket.Add, 5, key, 7, 0, new BuffState(0, 1000, id, 1, 1, enabled), 0);

    static (AdditionalBuffList, Body) List(Body b = null)
    {
        b ??= new Body();
        return (new AdditionalBuffList(Level) { Body = b }, b);
    }

    [Test]
    public void ABuffAlphaDimsTheBodyOnceAndRestoresIt()
    {
        var (list, body) = List();
        list.UpdateBody();
        Assert.That(body.NoShadow, Is.Empty, "no buff, alpha 1, as m_fAlpha starts: nothing is set");
        list.Apply(Add(1, 2));
        list.UpdateBody();
        list.UpdateBody();
        Assert.That(list.Alpha, Is.EqualTo(0.5f));
        Assert.That(body.NoShadow, Is.EqualTo(new[] { "untrack", "hide3 False", "alpha 0.5" }), "set once, on the change");
        list.Apply(new BuffPacket(BuffPacket.Remove, 5, 1, 7, 0, null, null));
        list.UpdateBody();
        Assert.That(list.Alpha, Is.EqualTo(1f));
        Assert.That(body.Calls, Does.Contain("shadow True"));
        Assert.That(body.NoShadow.TakeLast(3), Is.EqualTo(new[] { "untrack", "hide3 False", "alpha 1" }), "the body alpha back to 1");
    }

    [Test]
    public void TheLastAlphaThatIsNotOneWinsAndADisabledOrSuspendedEffectCountsNot()
    {
        var (list, body) = List();
        list.Apply(Add(1, 2));
        Assert.That(list.SumAlphaBlending, Is.EqualTo(0.5f));
        list.Apply(Add(2, 1));
        Assert.That(list.SumAlphaBlending, Is.EqualTo(0.5f), "an alpha of 1 never overwrites");
        list.Find(1).Suspended = true;
        Assert.That(list.SumAlphaBlending, Is.EqualTo(1f), "suspended");
        list.Find(1).Suspended = false;
        list.Find(1).Enabled = 0;
        Assert.That(list.SumAlphaBlending, Is.EqualTo(1f), "disabled");
    }

    [Test]
    public void AFullyFadedOwnerGetsHideReason3AndNoShadowAndAClearedOneRestoresBoth()
    {
        var (list, body) = List(new Body { IsLocalPlayer = true });
        list.Apply(Add(1, 3));
        list.UpdateBody();
        Assert.That(body.Calls, Is.EqualTo(new[] { "shadow False", "hide3 True" }));
        body.Calls.Clear();
        list.Apply(new BuffPacket(BuffPacket.Remove, 5, 1, 7, 0, null, null));
        list.UpdateBody();
        Assert.That(body.Calls, Is.EqualTo(new[] { "shadow True", "untrack", "hide3 False", "alpha 1" }));
    }

    [Test]
    public void AHiddenHalfAlphaPcIsGoneForAHostileOrPvpLocalPlayerAndDimForAFriendlyOne()
    {
        var friendly = new Body();
        var (l1, _) = List(friendly);
        l1.Apply(Add(1, 4));
        Assert.That(l1.ComputeAlphaBlending(), Is.EqualTo(0.5f));

        var hostile = new Body { HiddenFromLocal = true };
        var (l2, _) = List(hostile);
        l2.Apply(Add(1, 4));
        Assert.That(l2.ComputeAlphaBlending(), Is.EqualTo(0f), "IsHidden and PC::vfunc_122 / HasPoint");
        l2.UpdateBody();
        Assert.That(hostile.Calls.Last(), Is.EqualTo("hide3 True"));

        var own = new Body { IsLocalPlayer = true, HiddenFromLocal = true };
        var (l3, _) = List(own);
        l3.Apply(Add(1, 4));
        Assert.That(l3.ComputeAlphaBlending(), Is.EqualTo(0.5f), "the local player is never faded out by it");

        var notHidden = new Body { HiddenFromLocal = true };
        var (l4, _) = List(notHidden);
        l4.Apply(Add(1, 2));
        Assert.That(l4.ComputeAlphaBlending(), Is.EqualTo(0.5f), "no hide: dim only");

        var npc = new Body { IsPc = false, HiddenFromLocal = true };
        var (l5, _) = List(npc);
        l5.Apply(Add(1, 4));
        Assert.That(l5.ComputeAlphaBlending(), Is.EqualTo(0.5f), "an npc is no PC");
    }

    [Test]
    public void ADeadPcOrOwnPcIsLeftAloneButADeadNpcIsNot()
    {
        var (list, body) = List(new Body { IsDead = true });
        list.Apply(Add(1, 2));
        list.UpdateBody();
        Assert.That(body.Calls, Is.Empty);
        var (l2, npc) = List(new Body { IsDead = true, IsPc = false });
        l2.Apply(Add(1, 2));
        l2.UpdateBody();
        Assert.That(npc.NoShadow, Is.EqualTo(new[] { "untrack", "hide3 False", "alpha 0.5" }));
    }

    [Test]
    public void ApplyAlphaBlendingSetsTheBodyAgainForAnyAlphaButOne()
    {
        var (list, body) = List();
        list.ApplyAlphaBlending();
        Assert.That(body.NoShadow, Is.Empty);
        list.Apply(Add(1, 2));
        list.ApplyAlphaBlending();
        list.ApplyAlphaBlending();
        Assert.That(body.NoShadow, Is.EqualTo(new[] { "alpha 0.5", "alpha 0.5" }), "each call, as a rebuilt body needs it");
    }

    /// <summary>Effects with an alphaBlending of 0 (60051001, 49100029, 60081001) or a fraction (10300081 is 0.5, 49100024 0.6,
    /// 50001202 0.65) in the KMS data; the GMS2 files of the same ids and 100000010.</summary>
    static readonly uint[] AlphaIds = { 60051001, 49100029, 60081001, 49288001, 50011031, 10300081, 49100024, 50001202, 81000121, 100000010 };

    /// <summary>The data's alpha rows are read: an effect with a 0 and rows with a fraction exist in each data set.</summary>
    [Test]
    [GameData]
    public void TheDataSetsAlphaBlendingRowsAreRead()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var table = GameTables.NewAdditionalTable(packs);
        var seen = new SortedSet<float>();
        foreach (var id in AlphaIds)
            for (ushort lv = 1; lv <= 30; lv++)
                if (table.GetLevel(id, lv) is { } l) seen.Add(l.AlphaBlending);
        TestContext.Out.WriteLine("alphaBlending values: " + string.Join(", ", seen));
        Assert.That(seen, Does.Contain(0f), "an effect that fades the owner out");
        Assert.That(seen.Any(v => v > 0f && v < 1f), Is.True, "and one that dims it");
        Assert.That(seen, Does.Contain(1f));
    }

    [Test]
    public void TheNameTagFollowsTheListsHiddenFlagOnceEachWay()
    {
        var (list, body) = List(new Body { IsDead = true });
        list.UpdateBody();
        Assert.That(body.Tag, Is.Empty, "nothing hidden at the start");
        list.Apply(Add(1, 4));
        list.UpdateBody();
        list.UpdateBody();
        Assert.That(body.Tag, Is.EqualTo(new[] { true }), "read before the dead owner's early return, set once");
        list.Apply(new BuffPacket(BuffPacket.Remove, 5, 1, 7, 0, null, null));
        list.UpdateBody();
        Assert.That(body.Tag, Is.EqualTo(new[] { true, false }));
    }

    [Test]
    public void TheShadowIsSetOnlyWhenItChangesAndAgainAfterTheOwnerWasDead()
    {
        // vfunc_31 each frame in the client (additionalcli_2.cpp:513-516); the port calls the body only on a change, and anew
        // after the dead frames that skipped it (the death and the revival set the shadow themselves)
        var (list, body) = List(new Body { IsLocalPlayer = true });
        for (int i = 0; i < 5; i++) list.UpdateBody();
        Assert.That(body.Calls, Is.EqualTo(new[] { "shadow True" }), "one call for five frames with nothing changed");
        list.Apply(Add(1, 3));
        for (int i = 0; i < 3; i++) list.UpdateBody();
        Assert.That(body.Calls.Count(c => c == "shadow False"), Is.EqualTo(1));
        body.IsDead = true;
        list.UpdateBody();
        body.IsDead = false;
        body.Calls.Clear();
        list.UpdateBody();
        Assert.That(body.Calls, Is.EqualTo(new[] { "shadow False" }), "given again after the dead frames");
    }
}
