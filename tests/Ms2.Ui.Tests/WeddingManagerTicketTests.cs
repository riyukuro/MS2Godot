using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>WeddingManager's hall tickets (weddingmanager.cpp): the own ticket and invited list (mode 1), the invitation tickets (0x17-0x19),
/// the reservation answers (0xF, 0x13, 0x16), CanInvite and ShowError's key table.</summary>
public class WeddingManagerTicketTests
{
    const long Now = 1_780_000_000;

    static WeddingHallTicket Ticket(long sn, long time) => new(sn, 2, 3, time, false, 5, 6, "Gro", "Bri", default, 0);

    [Test]
    public void TheTicketListSetsTheOwnTicketAndTheInvitedPairs()
    {
        var m = new WeddingManagerState();
        Assert.That(m.GetTicket(Now), Is.SameAs(WeddingManagerState.Empty));
        var p = new WeddingPacket(1) { Ticket = Ticket(7, Now + 3600), Invited = new[] { new KeyValuePair<long, long>(1, 2), new KeyValuePair<long, long>(3, 4) } };
        Assert.That(m.OnPacket(p), Is.True);
        Assert.That(m.GetTicket(Now).HallSn, Is.EqualTo(7));
        Assert.That(m.GetInvitedCount(), Is.EqualTo(2));
        // a second list replaces both
        m.OnPacket(new WeddingPacket(1) { Ticket = Ticket(8, Now + 10) });
        Assert.That((m.OwnTicket.HallSn, m.GetInvitedCount()), Is.EqualTo((8L, 0)));
    }

    [Test]
    public void ATicketInThePastIsTheEmptyOne()
    {
        var m = new WeddingManagerState();
        m.OnPacket(new WeddingPacket(1) { Ticket = Ticket(7, Now - 1) });
        Assert.That(m.GetTicket(Now), Is.SameAs(WeddingManagerState.Empty), "GetTicket hides a ticket whose time has passed");
        Assert.That(m.OwnTicket.HallSn, Is.EqualTo(7), "the ticket itself stays until a packet resets it");
    }

    [Test]
    public void ReserveOkAndChangeOkReplaceTheTicketAndCancelOkResetsIt()
    {
        var m = new WeddingManagerState();
        var seen = new List<byte>();
        m.Applied += p => seen.Add(p.Mode);
        m.OnPacket(new WeddingPacket(0xF) { Ticket = Ticket(1, Now + 10) });
        Assert.That(m.OwnTicket.HallSn, Is.EqualTo(1));
        m.OnPacket(new WeddingPacket(0x16) { Ticket = Ticket(2, Now + 20) });
        Assert.That(m.OwnTicket.HallSn, Is.EqualTo(2));
        m.OnPacket(new WeddingPacket(0x13));
        Assert.That(m.OwnTicket, Is.SameAs(WeddingManagerState.Empty));
        Assert.That(seen, Is.EqualTo(new byte[] { 0xF, 0x16, 0x13 }), "the scene shows the notices from Applied");
    }

    [Test]
    public void InvitationTicketsAddRemoveAndClear()
    {
        var m = new WeddingManagerState();
        m.OnPacket(new WeddingPacket(0x18) { Id = 5, Ticket = Ticket(5, Now) });
        m.OnPacket(new WeddingPacket(0x18) { Id = 3, Ticket = Ticket(3, Now) });
        Assert.That(m.Tickets.Keys, Is.EqualTo(new ulong[] { 3, 5 }), "sorted by the wedding sn");
        Assert.That(m.TakeTicketsDirty(), Is.True);
        Assert.That(m.TakeTicketsDirty(), Is.False);
        m.OnPacket(new WeddingPacket(0x19) { Id = 3 });
        Assert.That(m.Tickets.Keys, Is.EqualTo(new ulong[] { 5 }));
        m.OnPacket(new WeddingPacket(0x17));
        Assert.That(m.Tickets, Is.Empty);
    }

    [Test]
    public void AnInvitationWithoutAServerChannelIsDroppedOutsideTheWeddingTown()
    {
        var m = new WeddingManagerState { FieldId = () => 2000063, NoServerChannel = () => true };
        Assert.That(m.OnPacket(new WeddingPacket(0x18) { Id = 5, Ticket = Ticket(5, Now) }), Is.True);
        Assert.That(m.Tickets, Is.Empty);
        m.FieldId = () => WeddingManagerState.WeddingTownField;
        m.OnPacket(new WeddingPacket(0x18) { Id = 5, Ticket = Ticket(5, Now) });
        Assert.That(m.Tickets.Keys, Is.EqualTo(new ulong[] { 5 }), "the wedding town takes it even without a channel");
    }

    [Test]
    public void OnlyTheErrorsAndTheReservationResultsOfModeTwoAreApplied()
    {
        var m = new WeddingManagerState();
        Assert.That(m.OnPacket(new WeddingPacket(2) { Result = 0x25 }), Is.True);
        Assert.That(m.OnPacket(new WeddingPacket(2) { Result = 0x10 }), Is.True);
        Assert.That(m.OnPacket(new WeddingPacket(2) { Result = 5 }), Is.False);
    }

    [Test]
    public void CanInviteHoldsTheMaximumAndTheInvitedPairs()
    {
        var m = new WeddingManagerState { InvitationMaxCount = () => 3 };
        m.OnPacket(new WeddingPacket(1) { Ticket = Ticket(1, Now + 5), Invited = new[] { new KeyValuePair<long, long>(1, 2) } });
        Assert.That(m.CanInvite(9, 9, 1), Is.EqualTo(0));
        Assert.That(m.CanInvite(9, 9, 3), Is.EqualTo(0x33), "3 more on top of 1 invited is over 3");
        Assert.That(m.CanInvite(1, 2, 1), Is.EqualTo(0x28), "already invited");
    }

    [Test]
    public void EveryErrorCodeTheClientListsHasAKeyAndTheRestFallBack()
    {
        foreach (int code in Enumerable.Range(0x13, 0x40 - 0x13 + 1))
            Assert.That(WeddingManagerState.ErrorKey(code), Is.Not.Null.And.StartsWith("s_wedding_"), $"code {code:X}");
        Assert.That(WeddingManagerState.ErrorKey(0x99), Is.Null, "an unlisted code is s_wedding_result_err_system with the number");
        Assert.That(WeddingManagerState.ErrorKey(0x22), Is.EqualTo("s_wedding_result_err_same_field"));
    }
}
