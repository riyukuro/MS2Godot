using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>Every test has its own key layers (<see cref="KeyLayerResetAttribute"/>): a test that shows a modal and ends
/// without hiding it leaves nothing to the next test, and a test never sees another's layers.</summary>
[TestFixture]
public class KeyLayerResetTests
{
    [Test, Order(1)]
    public void ATestThatLeavesALayerHeld()
    {
        KeyInput.MoveAndAttack(false, 0x5151);
        Assert.That((KeyInput.Shared.MoveHeld, KeyInput.Shared.AttackHeld), Is.EqualTo((true, true)));
    }

    [Test, Order(2)]
    public void TheNextTestStartsWithNoLayer()
    {
        Assert.That((KeyInput.Shared.MoveHeld, KeyInput.Shared.AttackHeld, KeyInput.Shared.SkillBlocked), Is.EqualTo((false, false, false)));
        Assert.That(KeyInput.ActionKeyMode, Is.EqualTo(1));
    }

    [Test, Order(3)]
    public void ATestHasItsOwnLayersNotTheProcesss()
    {
        Assert.That(KeyInput.InScope, Is.True);
        var own = KeyInput.Shared;
        KeyInput.EndScope();
        try { Assert.That(KeyInput.Shared, Is.Not.SameAs(own)); }
        finally { KeyInput.Shared = own; KeyInput.BeginScope(); }
    }

    [Test, Order(4)]
    public async Task TheLayersFollowTheTestAcrossAnAwait()
    {
        var mine = KeyInput.Shared;
        mine.Attack(false, 0x5152);
        await Task.Run(() => { });
        await Task.Yield();
        Assert.That(KeyInput.Shared, Is.SameAs(mine));
        Assert.That(KeyInput.Shared.AttackHeld, Is.True);
    }

    [Test, Order(5)]
    public void LayersHeldOnAnotherThreadsScopeAreNotSeen()
    {
        var other = new Thread(() => { KeyInput.BeginScope(); KeyInput.MoveAndAttack(false, 0x5153); });
        other.Start();
        other.Join();
        Assert.That((KeyInput.Shared.MoveHeld, KeyInput.Shared.AttackHeld), Is.EqualTo((false, false)));
    }

    /// <summary>Layers shared by threads (two fixtures' one-time setups showing dialogs at once) stay whole: every block and
    /// release of distinct layers from 8 threads leaves no channel held and nothing for a release to give back.</summary>
    [Test]
    public void ManyThreadsOnOneInstanceLeaveItWhole()
    {
        var k = new KeyInputLayers();
        var threads = Enumerable.Range(0, 8).Select(t => new Thread(() =>
        {
            for (int i = 0; i < 20000; i++)
            {
                int layer = t * 100000 + i;
                k.MoveAndAttack(false, layer);
                k.Skill(false, layer);
                k.MoveAndAttack(true, layer);
                k.Skill(true, layer);
            }
        })).ToList();
        threads.ForEach(t => t.Start());
        threads.ForEach(t => t.Join());
        Assert.That((k.MoveHeld, k.AttackHeld, k.SkillBlocked, k.ActionKeyMode), Is.EqualTo((false, false, false, 1)));
        k.Move(false, 1);
        k.Move(true, 1);
        Assert.That(k.MoveHeld, Is.False, "the count and the set agree");
    }
}
