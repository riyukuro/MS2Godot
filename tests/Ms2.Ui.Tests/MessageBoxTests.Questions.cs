using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Pad;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The questions the windows ask, each asked by a press in its own window and answered in the real box.</summary>
public partial class MessageBoxTests
{
    public enum Asks { ClubLeave, AllianceTakeAll, AttendancePay, Divorce, DivorceWish, Invitations, ServerWindow }

    /// <summary>The press that asks, and how much was sent.</summary>
    static (Action Ask, Func<int> Sent) Question(Asks of, bool phone)
    {
        switch (of)
        {
            case Asks.ClubLeave:
            {
                var r = new ClubWindowTests.Rig(phone);
                (r.C.ShowBox, r.C.QuestionStands) = (MessageBoxQueue.Show, MessageBoxQueue.Contains);
                return (() => r.Press(ClubDeed.Leave), () => r.Sent.Count);
            }
            case Asks.AllianceTakeAll:
            {
                var r = new AllianceQuestWindowTests.Rig(phone);
                if (!r.View.CanTakeAll) { r.Dispose(); Assert.Ignore("no quest here is taken with others"); }
                (r.C.ShowBox, r.C.Question.Stands) = (MessageBoxQueue.Show, MessageBoxQueue.Contains);
                return (() => r.Press(AllianceSpot.TakeAll), () => r.Sent.Count);
            }
            case Asks.AttendancePay:
            {
                var r = new AttendGiftWindowTests.Rig(phone);
                (r.C.ShowBox, r.C.QuestionStands) = (MessageBoxQueue.Show, MessageBoxQueue.Contains);
                return (r.Pay, () => r.Count<AttendanceEarlyParticipation>());
            }
            case Asks.Divorce:
            {
                var r = new WeddingWindowTests.Rig(phone, state: 4);
                (r.C.ShowBox, r.C.QuestionStands) = (MessageBoxQueue.Show, MessageBoxQueue.Contains);
                return (r.Divorce, () => r.Sent.Count);
            }
            case Asks.DivorceWish:
            {
                var sent = new List<IOutPacket>();
                var manager = new WeddingManagerState();
                var flow = new WeddingFlowController { Manager = manager, CharacterId = () => 10, Send = sent.Add };
                manager.Applied += m => flow.HandlePacket(m);
                return (() => manager.OnPacket(new WeddingPacket(0x08)), () => sent.Count);
            }
            case Asks.Invitations:
            {
                var r = new WeddingInvitationWindowTests.Rig(phone);
                (r.C.ShowBox, r.C.QuestionStands) = (MessageBoxQueue.Show, MessageBoxQueue.Contains);
                r.C.SetGuests(WeddingInvitationWindowTests.Rig.People(2));
                r.Hand.Run(0.5);
                return (r.Send, () => r.Sent.Count);
            }
            default:
            {
                var r = new ServerWindowTests.Rig(phone, ServerWindowTests.Full);
                (r.C.ShowBox, r.C.QuestionStands) = (MessageBoxQueue.Show, MessageBoxQueue.Contains);
                r.Tab(1);
                return (() => r.Press("shop/tea", "buy"), () => r.Sent.Count);
            }
        }
    }

    /// <summary>The second press of a double click, a second Enter or a second press of the pad's button does not answer the question the
    /// first one opened, however late it comes within the grace; the first press after it does, once.</summary>
    [Test, GameData]
    public void AWindowsQuestionIsAnsweredByNoPressOfTheDoubleClickThatAskedIt([Values] Asks of, [Values] bool phone, [Values("click", "enter", "pad")] string how)
    {
        var s = Drawn(phone ? Pixel : null);
        long now = 1000;
        (s.Boxes.NowMs, s.Boxes.PlayerInputNow) = (() => now, () => true);
        var (ask, sent) = Question(of, phone);
        int before = sent();
        ask();
        var box = MessageBoxQueue.Current();
        Assert.That(box, Is.Not.Null, "it asks");
        Assert.That(s.Boxes.DrawnNative, Is.True);
        int asked = sent();
        Assert.That(asked, Is.EqualTo(before), "and sends nothing yet");
        var pad = PadOn(s);         // the box stands there at once: the clock of the grace is the test's own
        if (how == "pad") { pad.Move(-1, 0); Assert.That(((BoxSpot)pad.At.Kind, pad.At.Index), Is.EqualTo((BoxSpot.Button, 0))); }
        foreach (int after in new[] { 0, 60, 120, MessageBoxController.DefaultInputGraceMs - 1 })
        {
            now = 1000 + after;
            Press();
            Assert.That((MessageBoxQueue.Current(), sent()), Is.EqualTo((box, asked)), after + " ms after it was asked");
        }
        now = 1000 + MessageBoxController.DefaultInputGraceMs;
        Press();
        Assert.That((MessageBoxQueue.Current(), sent()), Is.EqualTo(((MessageBoxData)null, asked + 1)), "a quick yes counts");
        Press();
        Assert.That(sent(), Is.EqualTo(asked + 1));

        void Press()
        {
            if (how == "pad") { Wait(pad); pad.Act(PadAct.Confirm); }
            else if (how == "enter") s.Boxes.ProcessKey("enter");
            else if (!s.Boxes.InputGuarded && MessageBoxQueue.Current() != null) s.Click(BoxItem.Button, 0);     // the host's mouse path asks this before it hands a press on
        }
    }
}
