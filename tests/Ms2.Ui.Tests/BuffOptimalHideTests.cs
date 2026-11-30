using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The optimal hide test of an effect's own effects (NoticeMessage::CanShow with the target's m_b31 =
/// IgnoreOptimalHideStartEffect, additionalcli_1.cpp:348-660; the caster's vfunc_25 for the start and invoke effects,
/// :450, :639): a hidden owner's effect makes the parts without ignoreOptimize no more, unless the level sets the flag.</summary>
public class BuffOptimalHideTests
{
    /// <summary>Plays each effect through <see cref="EffectPart.SkippedFor"/> over one plain part and one that ignores the optimizer.</summary>
    sealed class Service : IBuffMotionEffects
    {
        public readonly HashSet<int> Hidden = new();
        public readonly List<string> Made = new();
        int next = 1;
        public int Keep(string effect, int ownerId, int casterId) => Keep(effect, ownerId, casterId, false);
        public int Keep(string effect, int ownerId, int casterId, bool ownerHidden) => Play("keep", effect, ownerHidden) ? next++ : 0;
        public void Insert(string effect, int ownerId, int casterId) => Insert(effect, ownerId, casterId, false);
        public void Insert(string effect, int ownerId, int casterId, bool ownerHidden) => Play("insert", effect, ownerHidden);
        public void Stop(int id) { }
        public bool OwnerShown(int ownerId) => true;
        public bool OptimalHidden(int objectId) => Hidden.Contains(objectId);

        bool Play(string what, string effect, bool ownerHidden)
        {
            var owner = EffectOwner.OfKind(3) with { OptimalHidden = ownerHidden };
            var parts = new[] { new EffectPart { FilePath = effect + ".plain" }, new EffectPart { FilePath = effect + ".ignoring", IgnoreOptimize = true } };
            bool any = false;
            foreach (var p in parts.Where(p => !p.SkippedFor(owner))) { Made.Add($"{what} {p.FilePath}"); any = true; }
            return any;
        }
    }

    static AdditionalLevelData Level(bool ignore) => new()
    {
        Level = 1, StartEffect = "start", KeepEffect = "keep", StopEffect = "stop", InvokeEffect = "invoke", InvokeEvent = 1,
        IgnoreOptimalHideStartEffect = ignore,
    };

    static (AdditionalBuffList list, Service fx) Make(bool ignore)
    {
        var fx = new Service();
        return (new AdditionalBuffList((_, _) => Level(ignore)) { Effects = fx }, fx);
    }

    static BuffPacket Add(int key) => new(BuffPacket.Add, 5, key, 7, 0, new BuffState(0, 1000, 1, 1, 1, 1), 0);

    static string[] Cycle(bool ignore, bool ownerHidden)
    {
        var (list, fx) = Make(ignore);
        if (ownerHidden) fx.Hidden.Add(5);
        list.Apply(Add(10));
        list.UpdateEffects();
        list.PlayInvokeEffectsByEvent(1);
        list.Apply(new BuffPacket(BuffPacket.Remove, 5, 10, 7, 0, null, 0));
        return fx.Made.ToArray();
    }

    [Test]
    public void AVisibleOwnerGetsEveryPart()
    {
        Assert.That(Cycle(false, false), Does.Contain("keep keep.plain").And.Contain("insert start.plain").And.Contain("insert invoke.plain").And.Contain("insert stop.plain"));
    }

    [Test]
    public void AHiddenOwnerGetsOnlyThePartsThatIgnoreTheOptimizer()
    {
        var made = Cycle(false, true);
        Assert.That(made, Is.Not.Empty);
        Assert.That(made, Has.None.EndsWith(".plain"));
        Assert.That(made, Does.Contain("keep keep.ignoring").And.Contain("insert stop.ignoring"));
    }

    [Test]
    public void AnEffectWithTheFlagMakesEveryPartForAHiddenOwner()
    {
        Assert.That(Cycle(true, true), Is.EqualTo(Cycle(true, false)));
        Assert.That(Cycle(true, true), Does.Contain("keep keep.plain").And.Contain("insert stop.plain"));
    }

    [Test]
    public void AHiddenCasterPlaysNeitherTheStartNorTheInvokeEffect()
    {
        var (list, fx) = Make(false);
        fx.Hidden.Add(7);   // the caster
        list.Apply(Add(10));
        list.UpdateEffects();
        list.PlayInvokeEffectsByEvent(1);
        Assert.That(fx.Made, Has.None.Contain("start").And.None.Contain("invoke"));
        Assert.That(fx.Made, Does.Contain("keep keep.plain"), "the keep effect has no caster test");
    }
}
