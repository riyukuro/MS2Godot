using System.Numerics;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// PCBase::vfunc_63 (@0x14166ce00, pcbase.cpp:1248) on the own pc's press paths: a held state flag (PCBase m_unk_158) refuses
/// a clicked keyed quick slot's press (its key is read through Unk_PCMove::FUN_141683ef0, unit_141682f80.cpp:507) and stops
/// the own skill state's swing cancel (StateSkill::FUN_1417ed7f0, stateskill.cpp:1515).
/// </summary>
[NonParallelizable]   // sets process-wide hooks the product reads (InputBlock.OwnStateFlags, InputBlock.OwnStunned)
public class CanActGateTests
{
    Func<uint> savedFlags;
    Func<bool> savedStunned;
    uint flags;

    [SetUp]
    public void SetUp()
    {
        savedFlags = InputBlock.OwnStateFlags;
        savedStunned = InputBlock.OwnStunned;
        flags = 0;
        InputBlock.OwnStateFlags = () => flags;
        InputBlock.OwnStunned = () => false;
    }

    [TearDown]
    public void TearDown()
    {
        InputBlock.OwnStateFlags = savedFlags;
        InputBlock.OwnStunned = savedStunned;
    }

    [Test]
    public void AClickedKeyedSlotIsRefusedWhileTheOwnPcHoldsAStateFlag()
    {
        // SkillSlot::vfunc_13 queues the slot's key; WorldService::FUN_141bcd960 injects it as a press, read through
        // WasKeyPressed -> FUN_141683ef0: vfunc_63 (:507) then the stun (:509-511)
        Assert.That(InputBlock.ClickedKeyBlocked, Is.False, "no flag");
        flags = KeyInputLayers.MoveStateFlag;   // a message box or a modal dialog holds the move layer
        Assert.That(InputBlock.ClickedKeyBlocked, Is.True, "the move layer's flag 0x20");
        flags = AutoFindTaxiStation.StateFlag;
        Assert.That(InputBlock.ClickedKeyBlocked, Is.True, "the auto find camera's flag");
        flags = 0;
        InputBlock.OwnStunned = () => true;
        Assert.That(InputBlock.ClickedKeyBlocked, Is.True, "a stun");
    }

    [Test]
    public void TheSwingCancelKeepsTheAttackWhileTheOwnPcHoldsAStateFlag()
    {
        // FUN_1417ed7f0 (:1515): vfunc_63 0 returns before the push, the jump and the exit; with the flag gone the kept move
        // leaves for the walk once an exit flag is up and the key is let go (:1541-1560)
        var c = default(SkillSwingCancel);
        var window = new SkillFollow.Window { InputCombo = true };
        SwingInput In(Vector2 held) => new() { CanAct = InputBlock.OwnCanAct, Held = held, Pressed = held, KeyIsDown = true };
        Assert.That(c.Step(window, In(new Vector2(0, 1))), Is.EqualTo(SwingExit.None), "kept in the window");
        flags = KeyInputLayers.MoveStateFlag;
        window.Combo = true;
        Assert.That(c.Step(window, In(Vector2.Zero)), Is.EqualTo(SwingExit.None), "a flag held: no exit with the kept move");
        Assert.That(c.Step(window, In(new Vector2(1, 0))), Is.EqualTo(SwingExit.None));
        Assert.That(c.Push, Is.EqualTo(new Vector2(0, 1)), "nothing kept while the flag is held");
        flags = 0;
        Assert.That(c.Step(window, In(Vector2.Zero)), Is.EqualTo(SwingExit.Walk), "the flag gone: the kept move leaves");
    }
}
