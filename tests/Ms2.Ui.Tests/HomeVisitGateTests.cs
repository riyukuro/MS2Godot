using System.Collections.Generic;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>FUN_1418fd330 (uicommon.cpp:384-422) and UIGameRankingDialog onMoveHome kind 0x11 (uigamerankingdialog.cpp:335-349,1384-1394).</summary>
public class HomeVisitGateTests
{
    static HomeVisitState Ready(long ownChar = 100) => new(
        HasLocalPlayer: true,
        OwnCharId: ownChar,
        IsDead: false,
        InHomeField: false,
        IsPlotMode1: false,
        FieldHomeReturnable: true,
        HoldsLift: false,
        CurStateId: 1,
        CurSubState: 1);

    [Test]
    public void CanVisitEnforcesClientPreconditionsInOrder()
    {
        // Silent refusals: no local player or visiting self
        Assert.That(HomeVisitGate.CanVisit(Ready() with { HasLocalPlayer = false }, 200), Is.EqualTo(-1));
        Assert.That(HomeVisitGate.CanVisit(Ready(ownChar: 200), 200), Is.EqualTo(-1));

        // Dead -> 0x87a (even before field returnable check)
        Assert.That(HomeVisitGate.CanVisit(Ready() with { IsDead = true, FieldHomeReturnable = false }, 200),
            Is.EqualTo(HomeVisitGate.DeadTextId));

        // Field not returnable outside home -> 0x87d
        Assert.That(HomeVisitGate.CanVisit(Ready() with { FieldHomeReturnable = false }, 200),
            Is.EqualTo(HomeVisitGate.DisableMapTextId));

        // In home field with plot mode != 1 bypasses FieldHomeReturnable == false
        Assert.That(HomeVisitGate.CanVisit(Ready() with { InHomeField = true, IsPlotMode1 = false, FieldHomeReturnable = false }, 200),
            Is.EqualTo(0));

        // In home field with plot mode == 1 falls back to FieldHomeReturnable
        Assert.That(HomeVisitGate.CanVisit(Ready() with { InHomeField = true, IsPlotMode1 = true, FieldHomeReturnable = false }, 200),
            Is.EqualTo(HomeVisitGate.DisableMapTextId));
        Assert.That(HomeVisitGate.CanVisit(Ready() with { InHomeField = true, IsPlotMode1 = true, FieldHomeReturnable = true }, 200),
            Is.EqualTo(0));

        // Holding cube craft lift (PC::FUN_141659690) -> 0x87b
        Assert.That(HomeVisitGate.CanVisit(Ready() with { HoldsLift = true }, 200),
            Is.EqualTo(HomeVisitGate.CommonFailTextId));

        // Disallowed state (e.g., walking 2, jumping 6, skill 0x10) -> 0x87b
        foreach (int bad in new[] { 2, 5, 6, 0x10, 0x20, 0x3f })
            Assert.That(HomeVisitGate.CanVisit(Ready() with { CurStateId = bad }, 200),
                Is.EqualTo(HomeVisitGate.CommonFailTextId), $"state 0x{bad:x} must refuse");

        // Allowed states (MyPC::FUN_141527160(0x27): 1, 0xb, 0xf, 0x21, 0x3a)
        foreach (int ok in new[] { 1, 0xb, 0xf, 0x21, 0x3a })
            Assert.That(HomeVisitGate.CanVisit(Ready() with { CurStateId = ok }, 200),
                Is.EqualTo(0), $"state 0x{ok:x} must allow");
    }

    [Test]
    public void TryRequestRankingVisitPostsNoticeOnRefusalAndSendsMoveOnYesOnly()
    {
        var notices = new List<string>();
        var boxes = new List<MessageBoxData>();
        var moved = new List<long>();
        static string Common(int id) => id == HomeVisitGate.ConfirmTextId ? "Visit {0}?" : $"err_{id:x}";

        // Silent self-refusal produces neither notice nor box
        Assert.That(HomeVisitGate.TryRequestRankingVisit(
            Ready(ownChar: 55), 9001, 55, "Self", Common, notices.Add, moved.Add, boxes.Add), Is.Null);
        Assert.That((notices.Count, boxes.Count, moved.Count), Is.EqualTo((0, 0, 0)));

        // Dead refusal posts 0x87a notice and no box
        Assert.That(HomeVisitGate.TryRequestRankingVisit(
            Ready() with { IsDead = true }, 9001, 77, "Alice", Common, notices.Add, moved.Add, boxes.Add), Is.Null);
        Assert.That(notices, Is.EqualTo(new[] { "err_87a" }));
        Assert.That(boxes, Is.Empty);

        // Allowed opens type-1 confirm box formatted with name; No sends nothing, Yes sends account id
        var box = HomeVisitGate.TryRequestRankingVisit(
            Ready(), 9001, 77, "Alice", Common, notices.Add, moved.Add, boxes.Add);
        Assert.That(box, Is.Not.Null);
        Assert.That(box.Type, Is.EqualTo(1));
        Assert.That(box.Msg, Is.EqualTo("Visit Alice?"));
        Assert.That(boxes.Count, Is.EqualTo(1));

        Assert.That(box.Callback(1, box), Is.True);
        Assert.That(moved, Is.Empty);

        Assert.That(box.Callback(0, box), Is.True);
        Assert.That(moved, Is.EqualTo(new[] { 9001L }));
    }
}
